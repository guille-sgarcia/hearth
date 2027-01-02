using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Hearth.View;

/// <summary>
/// Draws the lane's still geometry in a few large pieces instead of some two thousand small ones. Every structure's
/// meshes are merged by material into batches (its <em>shell</em>: what the cutaway moves; its <em>body</em>:
/// floors and the rest, with editable furnishings separate), the street into stretches of road, and each batch throws its shadow from one mesh of
/// bare positions. Plain painted surfaces share one material (<see cref="LanePaint"/>).
/// <para>The lane's own nodes stay as they are, in the tree and <c>Visible</c>, so picking, collision, the cutaway,
/// built-in furniture editing and the global illumination's picture of the lane all still work on them. While a batch
/// stands in for them they are only taken off the render layers. As soon as one of a batch's nodes is hidden, moved,
/// cut or tinted, the batch steps aside and its nodes draw themselves again, in the same frame.</para>
/// <para>The merging runs on worker threads after the first frame, and a batch takes over when it is ready.</para>
/// </summary>
public sealed partial class LaneBatches : Node3D
{
    /// <summary>The batches off: every node draws itself (<c>--batches=off</c>, for comparing the picture).</summary>
    public static bool Off;

    // Compatibility can lose the finish, roughness and metal values in CUSTOM0/1.
    // Merge by the original material there, as for textured meshes.
    readonly bool _compatibility = RenderingServer.GetCurrentRenderingMethod() == "gl_compatibility";

    /// <summary>How long a stretch of the street is one batch, in metres.</summary>
    const float Stretch = 32f;
    /// <summary>A closed house's furniture throws no shadow of its own from further than this: it is only seen through the windows.</summary>
    const float InsideShadows = 16f;

    /// <summary>One surface's triangles in the batch's space.</summary>
    sealed class Piece
    {
        public required Vector3[] At;
        public required Vector3[] Normal;
        public float[]? Tangent;
        public Vector2[]? Uv;
        public required int[] Index;
        public required Transform3D Xf;
        public required bool Shadow;
        public required object Key;
        public LaneMaterials.Look Look;
        public StandardMaterial3D? Own;
        public bool Closed;
    }

    sealed class Batch
    {
        public required string Name;
        public required string Structure;
        public required bool Shell;
        public required bool Furniture;
        public required bool Inside;
        public readonly List<MeshInstance3D> Nodes = new();
        public readonly List<uint> Layers = new();
        public readonly List<MeshInstance3D> Drawn = new();
        public MeshInstance3D? Shadow;
        public Vector3 Origin;
        public Aabb Box;
        /// <summary>One wall of a shell that is a batch too: it stands while that one has stepped aside.</summary>
        public Batch? Of;
        public bool Ready;
        /// <summary>The batch draws; its nodes do not.</summary>
        public bool Standing;
        /// <summary>One of its nodes was shown or hidden since it was last looked at.</summary>
        public bool Stale = true;
    }

    readonly LaneIndex _lane;
    readonly LaneMaterials _materials;
    readonly WallCutaway _cutaway;
    readonly List<Batch> _batches = new();
    readonly Queue<Batch> _finished = new();
    readonly object _lock = new();
    readonly HashSet<string> _never = new();
    /// <summary>Batches at work on a worker, and those still to be started.</summary>
    int _flying;
    readonly List<Batch> _waiting = new();
    bool _told;

    /// <summary>All the batches are made.</summary>
    public bool Done => Off || (_begun && _flying == 0 && !_waiting.Exists(Whole));

    public LaneBatches(LaneIndex lane, LaneMaterials materials, WallCutaway cutaway)
    {
        _lane = lane;
        _materials = materials;
        _cutaway = cutaway;
        Name = "LaneBatches";
    }

    readonly List<Node3D> _loose = new();

    /// <summary>Something still that stands on the lane from another file, to be batched with it (before the second frame).</summary>
    public void Also(Node3D root) => _loose.Add(root);

    /// <summary>
    /// The shared materials the lane's surfaces will need, made before anything asks which materials take snow
    /// (<see cref="SeasonLook"/>).
    /// </summary>
    public void Prime()
    {
        if (Off) return;
        foreach (var (mesh, _) in _lane.Meshes)
            for (var i = 0; mesh.Mesh != null && i < mesh.Mesh.GetSurfaceCount(); i++) Prime(mesh, i);
    }

    void Prime(MeshInstance3D mesh, int surface)
    {
        if (_compatibility || Material(mesh, surface) is not { } mat || _materials.LookOf(mat) is var look && !LanePaint.Plain(mat, look)) return;
        _materials.Paint.Of(SortOf(look, false));
        _materials.Paint.Of(SortOf(look, true));
    }

    bool _begun;

    /// <summary>Sort the lane into batches, once everything on it is in its place. The nodes draw themselves until each is ready.</summary>
    void Begin()
    {
        _begun = true;
        if (Off) return;
        var shell = new HashSet<MeshInstance3D>(_lane.Walls);
        shell.UnionWith(_lane.Roofs);
        shell.UnionWith(_lane.Dressings);
        shell.UnionWith(_lane.Canopies);
        foreach (var s in _lane.Structures.Values) shell.UnionWith(s.Jambs);
        shell.UnionWith(_cutaway.Hung);
        var moving = new HashSet<Node>(_lane.Doors);
        var furnishings = new HashSet<Node>(BuiltinDrawing.Furniture(_lane));
        var byKey = new Dictionary<(string, bool, int), Batch>();

        void Add(MeshInstance3D mesh, string structure, bool ofShell, bool inside)
        {
            if (mesh.Mesh is null || mesh.Skin != null || mesh.Layers == 0) return;
            // (What the cutaway has put away for now belongs too: its batch is merged once it is back.)
            if (!mesh.IsVisibleInTree() && !(ofShell && _cutaway.Took(mesh))) return;
            if (mesh.MaterialOverride != null && mesh.MaterialOverride is not StandardMaterial3D) return;
            if (!Batchable(mesh) || HasCopy(mesh, structure)) return;
            // A retint or a move invalidates only furnishings. A floor covered by a new
            // finish can disappear independently of the rest of the building, too.
            var furniture = inside && Under(mesh, furnishings);
            var cell = furniture ? 1 : inside && HearthMeta.Kind(mesh) == "floor" ? 2 : 0;
            var box = LaneIndex.WorldBox(mesh);
            if (structure is "" or "cinder-street")
            {
                // (The road and the fields are single sheets the length of the lane: they are one draw as they are.)
                if (Mathf.Max(box.Size.X, box.Size.Z) > Stretch) return;
                structure = "cinder-street";
                cell = Mathf.FloorToInt(box.GetCenter().X / Stretch);
            }
            if (!byKey.TryGetValue((structure, ofShell, cell), out var batch))
            {
                var part = structure == "cinder-street" ? $"body_{cell}" :
                    furniture ? "furniture" : ofShell ? "shell" : cell == 2 ? "floor" : "body";
                batch = new Batch { Name = $"{structure}_{part}", Structure = structure, Shell = ofShell,
                    Furniture = furniture, Inside = inside && !ofShell, Box = box };
                byKey[(structure, ofShell, cell)] = batch;
                _batches.Add(batch);
            }
            batch.Box = batch.Box.Merge(box);
            batch.Nodes.Add(mesh);
        }

        foreach (var (mesh, _) in _lane.Meshes)
        {
            if (Under(mesh, moving)) continue;
            var structure = StructureOf(mesh);
            var house = _lane.Structures.TryGetValue(structure, out var s) && s.Kind is StructureKind.House or StructureKind.Workplace;
            Add(mesh, structure, shell.Contains(mesh), house);
        }
        foreach (var piece in _lane.Pieces.Values) if (GodotObject.IsInstanceValid(piece) && !_lane.City.IsAncestorOf(piece)) _loose.Add(piece);
        foreach (var root in _loose)
        {
            var structure = HearthMeta.Structure(root);
            foreach (var node in root.FindChildren("*", "MeshInstance3D", true, false))
                Add((MeshInstance3D)node, structure, HearthMeta.Kind(root) == "front", _lane.Structures.ContainsKey(structure));
        }

        AddClubWalls();
        _batches.RemoveAll((b) => b.Nodes.Count < 2);
        foreach (var batch in _batches)
        {
            var mine = batch;
            foreach (var node in batch.Nodes)
            {
                batch.Layers.Add(node.Layers);
                node.VisibilityChanged += () => mine.Stale = true;
                node.TreeExiting += () => mine.Stale = true;
            }
        }
        foreach (var batch in _batches)
            foreach (var node in batch.Nodes)
                for (var i = 0; i < node.Mesh.GetSurfaceCount(); i++) Prime(node, i);
        _waiting.AddRange(_batches);
        GD.Print($"Lane batches: {_batches.Sum((b) => b.Nodes.Count)} meshes into {_batches.Count}");
    }

    static StandardMaterial3D? Material(MeshInstance3D mesh, int surface) =>
        LaneMaterials.Authored(mesh.MaterialOverride ?? mesh.GetSurfaceOverrideMaterial(surface) ?? mesh.Mesh.SurfaceGetMaterial(surface));

    static LanePaint.Sort SortOf(LaneMaterials.Look look, bool twoSided) => new(twoSided, look.Kind == LaneMaterials.Surface.Foliage, look.SnowHold);

    /// <summary>A mesh a batch can stand in for: plain triangles in standard materials that nothing changes as it runs.</summary>
    bool Batchable(MeshInstance3D mesh)
    {
        var count = mesh.Mesh.GetSurfaceCount();
        if (count == 0) return false;
        for (var i = 0; i < count; i++)
        {
            if (Material(mesh, i) is not { } mat) return false;
            if (mesh.Mesh is ArrayMesh array && array.SurfaceGetPrimitiveType(i) != Mesh.PrimitiveType.Triangles) return false;
            // (A lamp's glow is turned on its material, which the batch draws with too.)
            if (mat.VertexColorUseAsAlbedo) return false;
        }
        return true;
    }

    string StructureOf(Node node)
    {
        for (Node? at = node; at != null && at != _lane.City; at = at.GetParent())
        {
            if (HearthMeta.Structure(at) is { Length: > 0 } id) return id;
            if (HearthMeta.Kind(at) == "chunk" && HearthMeta.Str(at, "hearth_chunk") is { Length: > 0 } chunk) return chunk;
        }
        return "";
    }

    static bool Under(Node node, HashSet<Node> roots)
    {
        for (Node? at = node; at != null; at = at.GetParent()) if (roots.Contains(at)) return true;
        return false;
    }

    // ---- merging

    static readonly bool Headless = DisplayServer.GetName() == "headless";
    /// <summary>Frames shown so far (frames run, with no display to show them on).</summary>
    public static ulong Frames() => Headless ? Engine.GetProcessFrames() : (ulong)Engine.GetFramesDrawn();

    /// <summary>Read one batch's meshes on the main thread and hand them to a worker.</summary>
    void Start(Batch batch)
    {
        _flying++;
        batch.Box = LaneIndex.WorldBox(batch.Nodes[0]);
        foreach (var node in batch.Nodes) batch.Box = batch.Box.Merge(LaneIndex.WorldBox(node));
        batch.Origin = batch.Box.GetCenter() with { Y = 0 };
        var pieces = new List<Piece>();
        var toLocal = new Transform3D(Basis.Identity, -batch.Origin);
        foreach (var node in batch.Nodes)
        {
            var xf = toLocal * node.GlobalTransform;
            var shadow = node.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off;
            for (var i = 0; i < node.Mesh.GetSurfaceCount(); i++)
            {
                var mat = Material(node, i)!;
                using var arrays = node.Mesh.SurfaceGetArrays(i);
                var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                if (at.Length == 0) continue;
                var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                if (index.Length == 0) index = Enumerable.Range(0, at.Length).ToArray();
                var look = _materials.LookOf(mat);
                var plain = !_compatibility && LanePaint.Plain(mat, look);
                var textured = !plain && !mat.Uv1Triplanar;
                pieces.Add(new Piece
                {
                    At = at,
                    Normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array(),
                    Uv = textured && arrays[(int)Mesh.ArrayType.TexUV] is { VariantType: not Variant.Type.Nil } uv ? uv.AsVector2Array() : null,
                    Tangent = textured && mat.NormalEnabled && arrays[(int)Mesh.ArrayType.Tangent] is { VariantType: not Variant.Type.Nil } tangent ? tangent.AsFloat32Array() : null,
                    Index = index,
                    Xf = xf,
                    Shadow = shadow && mat.Transparency == BaseMaterial3D.TransparencyEnum.Disabled,
                    Look = look,
                    Own = plain ? null : mat,
                    Key = plain ? SortOf(look, false) : _materials.Drawn(mat),
                });
            }
        }
        People.Quiet.Pool();
        Beside.Run(Task.Run(() =>
        {
            if (WayOut.Closing) return;
            try { Merge(batch, pieces); }
            catch (Exception error) { GD.PushWarning($"Lane batch {batch.Name}: {error.Message}"); batch.Nodes.Clear(); }
            lock (_lock) _finished.Enqueue(batch);
        }));
    }

    readonly Dictionary<Batch, (List<(ImporterMesh Mesh, bool Glass)> Drawn, ImporterMesh? Shadow)> _made = new();

    void Merge(Batch batch, List<Piece> pieces)
    {
        foreach (var piece in pieces) if (piece.Own == null) piece.Closed = Closed(piece);
        var opaque = new ImporterMesh();
        var glass = new ImporterMesh();
        foreach (var group in pieces.GroupBy((p) => p.Key is LanePaint.Sort sort ? (object)(sort with { TwoSided = !p.Closed }) : p.Key))
        {
            var clear = group.First().Own is { Transparency: not BaseMaterial3D.TransparencyEnum.Disabled };
            Join(clear ? glass : opaque, group.ToList(), group.Key is LanePaint.Sort sort ? _materials.Paint.Of(sort) : (Material)group.Key, group.Key is LanePaint.Sort);
        }
        var drawn = new List<(ImporterMesh, bool)>();
        if (opaque.GetSurfaceCount() > 0) { opaque.GenerateLods(60, 25, new Godot.Collections.Array()); drawn.Add((opaque, false)); }
        if (glass.GetSurfaceCount() > 0) drawn.Add((glass, true));
        var shades = pieces.Where((p) => p.Shadow).ToList();
        var shadow = shades.Count > 0 ? Silhouette(shades) : null;
        lock (_made) _made[batch] = (drawn, shadow);
    }

    /// <summary>
    /// Whether a surface is closed: every edge has a face on either side of it, wound the same way out. Its back faces are
    /// then never seen, and need not be drawn.
    /// </summary>
    static bool Closed(Piece piece)
    {
        var ids = new Dictionary<Vector3I, int>();
        var weld = new int[piece.At.Length];
        for (var i = 0; i < weld.Length; i++)
        {
            var p = piece.At[i] * 20000f;
            var key = new Vector3I(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y), Mathf.RoundToInt(p.Z));
            if (!ids.TryGetValue(key, out var id)) ids[key] = id = ids.Count;
            weld[i] = id;
        }
        var edges = new Dictionary<(int, int), int>();
        // Each body apart: a mesh of several boards can have some turned inside out, which only show by their back faces.
        var over = Enumerable.Range(0, ids.Count).ToArray();
        int Find(int i) { while (over[i] != i) i = over[i] = over[over[i]]; return i; }
        var volume = new double[ids.Count];
        for (var t = 0; t + 2 < piece.Index.Length; t += 3)
        {
            int a = weld[piece.Index[t]], b = weld[piece.Index[t + 1]], c = weld[piece.Index[t + 2]];
            if (a == b || b == c || c == a) continue;
            foreach (var (from, to) in new[] { (a, b), (b, c), (c, a) }) edges[(from, to)] = edges.GetValueOrDefault((from, to)) + 1;
            over[Find(b)] = Find(a);
            over[Find(c)] = Find(a);
            volume[a] += piece.At[piece.Index[t]].Dot(piece.At[piece.Index[t + 1]].Cross(piece.At[piece.Index[t + 2]]));
        }
        foreach (var ((from, to), count) in edges) if (count != edges.GetValueOrDefault((to, from))) return false;
        // (Godot's front faces are wound clockwise: a body turned the right way out has a negative volume here.)
        for (var i = 0; i < volume.Length; i++) if (Find(i) is var root && root != i) volume[root] += volume[i];
        foreach (var ((from, _), _) in edges) if (volume[Find(from)] >= 0) return false;
        return edges.Count > 0;
    }

    static void Join(ImporterMesh into, List<Piece> pieces, Material material, bool painted)
    {
        var count = pieces.Sum((p) => p.At.Length);
        var at = new Vector3[count];
        var normal = new Vector3[count];
        var uv = pieces.Any((p) => p.Uv != null) ? new Vector2[count] : null;
        var tangent = pieces.Any((p) => p.Tangent != null) ? new float[count * 4] : null;
        var colour = painted ? new Color[count] : null;
        var custom0 = painted ? new byte[count * 4] : null;
        var custom1 = painted ? new byte[count * 4] : null;
        var index = new int[pieces.Sum((p) => p.Index.Length)];
        int v = 0, n = 0;
        foreach (var piece in pieces)
        {
            var turn = piece.Xf.Basis.Inverse().Transposed();
            var (tint, bytes0, bytes1) = painted ? LanePaint.Encode(piece.Look) : default;
            for (var i = 0; i < piece.At.Length; i++)
            {
                at[v + i] = piece.Xf * piece.At[i];
                normal[v + i] = i < piece.Normal.Length ? (turn * piece.Normal[i]).Normalized() : Vector3.Up;
                if (uv != null && piece.Uv != null) uv[v + i] = piece.Uv[i];
                if (tangent != null && piece.Tangent != null)
                {
                    var t = (piece.Xf.Basis * new Vector3(piece.Tangent[i * 4], piece.Tangent[i * 4 + 1], piece.Tangent[i * 4 + 2])).Normalized();
                    (tangent[(v + i) * 4], tangent[(v + i) * 4 + 1], tangent[(v + i) * 4 + 2], tangent[(v + i) * 4 + 3]) = (t.X, t.Y, t.Z, piece.Tangent[i * 4 + 3]);
                }
                if (!painted) continue;
                colour![v + i] = tint;
                Array.Copy(bytes0, 0, custom0!, (v + i) * 4, 4);
                Array.Copy(bytes1, 0, custom1!, (v + i) * 4, 4);
            }
            Wind(piece, index, ref n, v);
            v += piece.At.Length;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at;
        arrays[(int)Mesh.ArrayType.Normal] = normal;
        if (uv != null) arrays[(int)Mesh.ArrayType.TexUV] = uv;
        if (tangent != null) arrays[(int)Mesh.ArrayType.Tangent] = tangent;
        ulong flags = 0;
        if (painted)
        {
            arrays[(int)Mesh.ArrayType.Color] = colour!;
            arrays[(int)Mesh.ArrayType.Custom0] = custom0!;
            arrays[(int)Mesh.ArrayType.Custom1] = custom1!;
            flags = ((ulong)Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Mesh.ArrayFormat.FormatCustom0Shift) | ((ulong)Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Mesh.ArrayFormat.FormatCustom1Shift);
        }
        arrays[(int)Mesh.ArrayType.Index] = index;
        into.AddSurface(Mesh.PrimitiveType.Triangles, arrays, null, null, material, material.ResourceName, flags);
    }

    /// <summary>The piece's indices, turned round if its node mirrors it.</summary>
    static void Wind(Piece piece, int[] index, ref int n, int from)
    {
        var mirrored = piece.Xf.Basis.Determinant() < 0;
        for (var t = 0; t + 2 < piece.Index.Length; t += 3)
        {
            index[n++] = from + piece.Index[t];
            index[n++] = from + piece.Index[mirrored ? t + 2 : t + 1];
            index[n++] = from + piece.Index[mirrored ? t + 1 : t + 2];
        }
    }

    static readonly StandardMaterial3D ShadowMaterial = new() { ResourceName = "LaneShadow", CullMode = BaseMaterial3D.CullModeEnum.Disabled };

    // Rigid textured pieces keep their own visible materials and UVs. All the
    // opaque parts can share one shadow surface, even between differently dyed copies.
    static readonly Dictionary<string, ArrayMesh> Shadows = new();
    internal static void ShadowOf(Node3D root, string stem, List<MeshInstance3D> meshes)
    {
        if (meshes.Any(m => m.CastShadow != GeometryInstance3D.ShadowCastingSetting.On)) return;
        if (!Shadows.TryGetValue(stem, out var shadow))
        {
            var parts = new List<Piece>();
            foreach (var mesh in meshes)
            {
                var faces = mesh.Mesh.GetFaces();
                if (faces.Length == 0) return;
                parts.Add(new Piece
                {
                    At = faces, Index = Enumerable.Range(0, faces.Length).ToArray(), Normal = [],
                    Xf = Build.HomeCopies.Under(mesh, root), Shadow = true, Key = ShadowMaterial,
                });
            }
            using var shape = Silhouette(parts);
            Shadows[stem] = shadow = shape.GetMesh();
        }
        foreach (var mesh in meshes) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        root.AddChild(new MeshInstance3D
        {
            Name = "Shade", Mesh = shadow, GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
        });
    }

    /// <summary>What a batch's shadow is thrown from: its corners alone, each once, in one surface.</summary>
    static ImporterMesh Silhouette(List<Piece> pieces)
    {
        var points = new List<Vector3>();
        var known = new Dictionary<Vector3, int>();
        var index = new List<int>();
        foreach (var piece in pieces)
        {
            var map = new int[piece.At.Length];
            for (var i = 0; i < map.Length; i++)
            {
                var p = piece.Xf * piece.At[i];
                if (!known.TryGetValue(p, out var id)) { known[p] = id = points.Count; points.Add(p); }
                map[i] = id;
            }
            var turned = new int[piece.Index.Length];
            var n = 0;
            Wind(piece, turned, ref n, 0);
            for (var i = 0; i + 2 < n; i += 3)
            {
                int a = map[turned[i]], b = map[turned[i + 1]], c = map[turned[i + 2]];
                if (a == b || b == c || c == a) continue;
                index.Add(a);
                index.Add(b);
                index.Add(c);
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ImporterMesh();
        mesh.AddSurface(Mesh.PrimitiveType.Triangles, arrays, null, null, ShadowMaterial, "shadow");
        return mesh;
    }

    // ---- standing in

    void Finish(Batch batch)
    {
        _flying--;
        if (batch.Nodes.Count == 0) return;
        (List<(ImporterMesh Mesh, bool Glass)> Drawn, ImporterMesh? Shadow) made;
        lock (_made) { made = _made[batch]; _made.Remove(batch); }
        foreach (var (mesh, glass) in made.Drawn)
        {
            // It is lit by the bounced light but adds nothing to it: the lane's own nodes still do that.
            var node = new MeshInstance3D { Name = batch.Name + (glass ? "_glass" : ""), Mesh = mesh.GetMesh(), Position = batch.Origin, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Dynamic, Visible = false };
            AddChild(node);
            batch.Drawn.Add(node);
        }
        if (made.Shadow is { } shape)
        {
            batch.Shadow = new MeshInstance3D { Name = batch.Name + "_shadow", Mesh = shape.GetMesh(), Position = batch.Origin, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly, GIMode = GeometryInstance3D.GIModeEnum.Dynamic, Visible = false };
            AddChild(batch.Shadow);
        }
        batch.Ready = true;
        batch.Stale = true;
    }

    /// <summary>This structure's furnishings draw themselves from now on (its drawing was changed: a moved or re-tinted piece).</summary>
    public void Leave(string structure)
    {
        if (_never.Add(structure)) foreach (var batch in _batches) if (batch.Furniture && batch.Structure == structure) batch.Stale = true;
    }

    /// <summary>This structure is as the file has it again.</summary>
    public void Rejoin(string structure)
    {
        if (_never.Remove(structure)) foreach (var batch in _batches) if (batch.Furniture && batch.Structure == structure) batch.Stale = true;
    }

    /// <summary>Whether everything a batch stands for is drawn just as it was merged.</summary>
    bool Whole(Batch batch)
    {
        if (batch.Furniture && _never.Contains(batch.Structure)) return false;
        foreach (var node in batch.Nodes) if (batch.Shell && !_cutaway.AtRest(node)) return false;
        foreach (var node in batch.Nodes) if (!GodotObject.IsInstanceValid(node) || !node.IsVisibleInTree()) return false;
        return true;
    }

    /// <summary>
    /// While the loading page waits for pipelines, work on the batches already
    /// chosen by the lane. Leave visibility to the next cutaway update.
    /// </summary>
    internal void PrepareNext()
    {
        if (_begun && !Off && (_waiting.Count > 0 || _flying > 0)) MergeNext(2);
    }

    void MergeNext(int limit)
    {
        // Merged only as the file has it: a house whose walls are down waits until they are up again.
        if (_flying < limit && _waiting.FindIndex(Whole) is >= 0 and var next)
        {
            var batch = _waiting[next];
            _waiting.RemoveAt(next);
            Start(batch);
        }
        Batch? ready = null;
        lock (_lock) if (_finished.Count > 0) ready = _finished.Dequeue();
        if (ready != null) Finish(ready);
    }

    /// <summary>
    /// After the cutaway has had its say this frame: each batch stands in for its nodes, or steps aside for them.
    /// <paramref name="near"/> and <paramref name="viewed"/> are the structures the cutaway may be working on.
    /// A call also takes the merging one step on, unless <paramref name="merge"/> is off (a frame with enough to do already).
    /// </summary>
    public void Update(Vector3 eye, string? viewed, string? near, bool merge = true)
    {
        if (!_begun && Frames() > 1) Begin();
        if (merge && (_waiting.Count > 0 || _flying > 0)) MergeNext(int.MaxValue);
        // (Not before its own are merged: what is hidden then is left out of them.)
        if (_clubReady |= _begun && _batches.TrueForAll((b) => b.Ready || b.Structure != Hearth.Core.Sim.Club.ID)) ClubRooms(eye, viewed == Hearth.Core.Sim.Club.ID);
        foreach (var batch in _batches)
        {
            if (!batch.Ready) continue;
            // (After the batch it is a part of, which comes before it: never both.)
            if (batch.Of is { } all)
            {
                Stand(batch, all.Ready && !all.Standing && batch.Structure == viewed && Whole(batch));
                if (batch.Shadow is { } shade && shade.Visible != batch.Standing) shade.Visible = batch.Standing;
                continue;
            }
            if (batch.Stale || (batch.Shell && (!batch.Standing || batch.Structure == viewed || batch.Structure == near)))
            {
                batch.Stale = false;
                var whole = Whole(batch);
                if (whole && !batch.Standing) foreach (var part in _batches) if (part.Of == batch) Stand(part, false);
                Stand(batch, whole);
            }
            if (batch.Inside && batch.Structure == Hearth.Core.Sim.Club.ID && batch.Standing)
            {
                var seen = batch.Structure == viewed || batch.Box.Grow(ClubShell.RoomsFrom).HasPoint(eye);
                foreach (var node in batch.Drawn) if (node.Visible != seen) node.Visible = seen;
            }
            if (batch.Shadow == null) continue;
            // (Nobody makes out through the Bellows' panes what a machine's shadow does.)
            var casts = batch.Standing && (!batch.Inside || batch.Structure == viewed || batch.Structure != Hearth.Core.Sim.Club.ID && batch.Box.Grow(InsideShadows).HasPoint(eye));
            if (batch.Shadow.Visible != casts) batch.Shadow.Visible = casts;
        }
        if (merge && !Off && !_told && Done && (_told = true)) GD.Print($"Lane batches: ready; {_waiting.Count} waiting for their walls; {_batches.Sum((b) => b.Drawn.Sum((d) => d.Mesh.GetSurfaceCount()))} surfaces drawn, {_batches.Count((b) => b.Shadow != null)} shadows, {_batches.Count((b) => b.Standing)} standing");
    }

    /// <summary>For a debugging run: each batch that has stepped aside, and the first of its nodes that is not as it was merged.</summary>
    public string Aside() => string.Join("; ", _batches.Where((b) => !b.Standing).Select((b) =>
        $"{b.Name} ({(b.Ready ? b.Nodes.Find((n) => !GodotObject.IsInstanceValid(n) || !n.IsVisibleInTree() || (b.Shell && !_cutaway.AtRest(n)))?.Name ?? "left" : "not ready")})"));

    static void Stand(Batch batch, bool standing)
    {
        if (batch.Standing == standing) return;
        batch.Standing = standing;
        foreach (var node in batch.Drawn) node.Visible = standing;
        for (var i = 0; i < batch.Nodes.Count; i++)
            if (GodotObject.IsInstanceValid(batch.Nodes[i]) && batch.Nodes[i].IsInsideTree()) RenderLayers.Set(batch.Nodes[i], standing ? 0 : batch.Layers[i]);
    }
}
