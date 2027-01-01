using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// The two halves of a wall the cutaway takes down (<see cref="Slice"/>): what stays standing, with a flat top, and what
/// folds away over it. Squashing the whole wall instead left its windows in the stub as slots and its boards as dashes.
/// </summary>
public sealed class StubMeshes
{
    /// <summary>The top of every stub. One colour for all: where two walls meet, their tops lie in one plane.</summary>
    static readonly Color TopColor = new("#cbbcaa");

    public sealed class Halves
    {
        public required Mesh Whole { get; init; }
        public required ArrayMesh Below { get; init; }
        public required ArrayMesh Above { get; init; }
        public required float Height { get; init; }
        /// <summary>What the two take of the graphics card's memory, before its own packing.</summary>
        public long Bytes { get; init; }
    }

    /// <summary>One surface's arrays, out of the engine's hands.</summary>
    sealed class Plain
    {
        public required Vector3[] At;
        public required int[] Index;
        public Vector3[] Normal = System.Array.Empty<Vector3>();
        public Vector2[] Uv = System.Array.Empty<Vector2>(), Uv2 = System.Array.Empty<Vector2>();
        public Color[] Color = System.Array.Empty<Color>();
        public float[] Tangent = System.Array.Empty<float>();
        public long Bytes => At.Length * 12L + Normal.Length * 12L + (Uv.Length + Uv2.Length) * 8L + Color.Length * 16L + Tangent.Length * 4L + Index.Length * 4L;
    }

    /// <summary>A mesh cut, as numbers: each surface's two parts and the top.</summary>
    sealed record Numbers((Plain Below, Plain Above)[] Parts, Vector3[] Top);

    sealed class Work
    {
        public required Mesh Whole;
        public required float Height;
        public Task<Numbers?>? Cutting;
        public Halves? Made;
        public bool Done;
    }

    readonly Dictionary<(ulong, float), Work> _lane = new();
    readonly Queue<Work> _waiting = new();
    double _making, _longest;
    readonly StandardMaterial3D _top = new() { ResourceName = "StubTop", AlbedoColor = TopColor, Roughness = .9f, MetallicSpecular = .3f };

    /// <summary>Walls that were not cut ahead, and were cut in the frame they came down in.</summary>
    public int Late { get; private set; }

    // (By the millimetre: the same wall always comes down to the same height, give or take the arithmetic.)
    static float Round(float height) => Mathf.Round(height * 1000) / 1000;

    /// <summary>
    /// Cut these walls ahead: their arrays are read now, as the lane is loaded (reading them back waits for the graphics
    /// card, which in play takes as long as the picture does), the numbers are worked out beside the main thread, and the
    /// meshes are made a few a frame (<see cref="Finish"/>).
    /// </summary>
    public void Ahead(IEnumerable<(Mesh Whole, float Height)> walls)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var jobs = new List<(Plain[] From, float Height, TaskCompletionSource<Numbers?> Done)>();
        foreach (var (whole, at) in walls)
        {
            var height = Round(at);
            var key = (whole.GetInstanceId(), height);
            if (_lane.ContainsKey(key) || !Crosses(whole, height)) continue;
            var done = new TaskCompletionSource<Numbers?>();
            var work = new Work { Whole = whole, Height = height, Cutting = done.Task };
            _lane[key] = work;
            _waiting.Enqueue(work);
            jobs.Add((Read(whole, null), height, done));
        }
        if (jobs.Count == 0) return;
        GD.Print($"Stubs: {jobs.Count} walls read in {clock.Elapsed.TotalMilliseconds:0} ms");
        People.Quiet.Pool();
        Beside.Run(Task.Run(() =>
        {
            foreach (var (from, height, done) in jobs)
            {
                if (WayOut.Closing) { done.TrySetResult(null); continue; }
                try { done.TrySetResult(Cut(from, height)); }
                catch (System.Exception e) { done.TrySetException(e); }
            }
        }));
    }

    /// <summary>Make the meshes of what has been cut meanwhile, until this frame's share of time is used.</summary>
    public void Finish(double milliseconds)
    {
        if (_waiting.Count == 0) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (_waiting.Count > 0 && _waiting.Peek() is var work && (work.Done || work.Cutting!.IsCompleted) && clock.Elapsed.TotalMilliseconds < milliseconds)
            Complete(_waiting.Dequeue());
        _making += clock.Elapsed.TotalMilliseconds;
        _longest = System.Math.Max(_longest, clock.Elapsed.TotalMilliseconds);
        if (_waiting.Count > 0) return;
        long bytes = 0;
        foreach (var work in _lane.Values) bytes += work.Made?.Bytes ?? 0;
        GD.Print($"Stubs: made in {_making:0} ms, at most {_longest:0.0} in a frame, {bytes / 1e6:0.0} MB");
    }

    static void Settle(Work work, Halves? made)
    {
        work.Made = made;
        work.Done = true;
        work.Cutting = null;
    }

    Halves? Complete(Work work)
    {
        if (!work.Done) Settle(work, work.Cutting!.Result is { } numbers ? Build(work.Whole, work.Height, numbers) : null);
        return work.Made;
    }

    /// <summary>A mesh of the lane cut at a height of its own frame, made once; null where the height does not go through it.</summary>
    public Halves? Of(Mesh whole, float height)
    {
        height = Round(height);
        var key = (whole.GetInstanceId(), height);
        if (_lane.TryGetValue(key, out var work)) return Complete(work);
        if (Crosses(whole, height)) { Late++; GD.Print($"Stubs: {Late} cut late"); }
        work = new Work { Whole = whole, Height = height };
        Settle(work, Once(whole, height, null));
        _lane[key] = work;
        return work.Made;
    }

    /// <summary>The same for paper or paint laid on a wall, which is new with every change to the house: whoever asks keeps it. Its arrays, where they are at hand.</summary>
    public Halves? Once(Mesh whole, float height, Godot.Collections.Array? arrays)
    {
        height = Round(height);
        return Crosses(whole, height) && Cut(Read(whole, arrays), height) is { } numbers ? Build(whole, height, numbers) : null;
    }

    static bool Crosses(Mesh whole, float height)
    {
        var box = whole.GetAabb();
        return height > box.Position.Y + .001f && height < box.End.Y - .001f;
    }

    static Plain[] Read(Mesh whole, Godot.Collections.Array? known)
    {
        var from = new Plain[whole.GetSurfaceCount()];
        for (var s = 0; s < from.Length; s++)
        {
            var arrays = known != null && known.Count == from.Length ? known[s].AsGodotArray() : whole.SurfaceGetArrays(s);
            var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            from[s] = new()
            {
                At = at,
                Index = index.Length > 0 ? index : Enumerable.Range(0, at.Length).ToArray(),
                Normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array(),
                Uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array(),
                Uv2 = arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array(),
                Color = arrays[(int)Mesh.ArrayType.Color].AsColorArray(),
                Tangent = arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array(),
            };
        }
        return from;
    }

    /// <summary>The numbers of a cut: nothing of the engine's in here, it runs beside the main thread.</summary>
    static Numbers? Cut(Plain[] from, float height)
    {
        var parts = new (Plain Below, Plain Above)[from.Length];
        var top = new List<Vector3>();
        for (var s = 0; s < from.Length; s++)
        {
            var one = from[s];
            if (one.At.Length == 0) return null;
            if (Slice.At(System.Array.ConvertAll(one.At, (v) => new System.Numerics.Vector3(v.X, v.Y, v.Z)), one.Index, height) is not { } cut)
            {
                // (All on one side. The other half keeps the surface's number, for what is worn over it: one triangle without a size, in the cut.)
                var first = one.Index[0];
                var none = Part(one, new Slice.Half(new[] { new Slice.Mix(first, first, 0) }, new[] { 0, 0, 0 }));
                none.At[0].Y = height;
                parts[s] = one.At[first].Y > height ? (none, one) : (one, none);
                continue;
            }
            parts[s] = (Part(one, cut.Below), Part(one, cut.Above));
            top.AddRange(cut.Top.Select((p) => new Vector3(p.X, p.Y, p.Z)));
        }
        // (The engine sees the side a face turns clockwise on.)
        for (var f = 0; f < top.Count; f += 3)
            if ((top[f + 1] - top[f]).Cross(top[f + 2] - top[f]).Y > 0) (top[f + 1], top[f + 2]) = (top[f + 2], top[f + 1]);
        return new(parts, top.ToArray());
    }

    /// <summary>The corners of a half with all they carry; a new corner has what lies between its two.</summary>
    static Plain Part(Plain whole, Slice.Half half)
    {
        T[] Mixed<T>(T[] from, System.Func<T, T, float, T> between) =>
            from.Length == 0 ? from : System.Array.ConvertAll(half.Corners, (c) => between(from[c.A], from[c.B], c.T));
        return new()
        {
            At = Mixed(whole.At, (a, b, t) => a.Lerp(b, t)),
            Index = half.Index,
            Normal = Mixed(whole.Normal, (a, b, t) => a.Lerp(b, t).Normalized()),
            Uv = Mixed(whole.Uv, (a, b, t) => a.Lerp(b, t)),
            Uv2 = Mixed(whole.Uv2, (a, b, t) => a.Lerp(b, t)),
            Color = Mixed(whole.Color, (a, b, t) => a.Lerp(b, t)),
            Tangent = whole.Tangent.Length == 0 ? whole.Tangent : half.Corners.SelectMany((c) => Enumerable.Range(c.A * 4, 4).Select((i) => whole.Tangent[i])).ToArray(),
        };
    }

    Halves Build(Mesh whole, float height, Numbers numbers)
    {
        var (below, above) = (new ArrayMesh(), new ArrayMesh());
        for (var s = 0; s < numbers.Parts.Length; s++)
        {
            // (In the whole wall's own layout: another one is another pipeline, made in the frame it is first drawn.)
            var flags = whole is ArrayMesh own ? own.SurfaceGetFormat(s) & Mesh.ArrayFormat.FlagCompressAttributes : 0;
            var material = whole.SurfaceGetMaterial(s);
            foreach (var (mesh, part) in new[] { (below, numbers.Parts[s].Below), (above, numbers.Parts[s].Above) })
            {
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, Arrays(part), null, null, flags);
                mesh.SurfaceSetMaterial(s, material);
            }
        }
        if (numbers.Top.Length > 0)
        {
            below.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, Arrays(new() { At = numbers.Top, Index = Enumerable.Range(0, numbers.Top.Length).ToArray(), Normal = System.Array.ConvertAll(numbers.Top, (_) => Vector3.Up) }));
            below.SurfaceSetMaterial(below.GetSurfaceCount() - 1, _top);
        }
        long bytes = numbers.Top.Length * 28L;
        foreach (var (one, other) in numbers.Parts) bytes += one.Bytes + other.Bytes;
        return new() { Whole = whole, Below = below, Above = above, Height = height, Bytes = bytes };
    }

    static Godot.Collections.Array Arrays(Plain part)
    {
        var made = new Godot.Collections.Array();
        made.Resize((int)Mesh.ArrayType.Max);
        made[(int)Mesh.ArrayType.Vertex] = part.At;
        made[(int)Mesh.ArrayType.Index] = part.Index;
        if (part.Normal.Length > 0) made[(int)Mesh.ArrayType.Normal] = part.Normal;
        if (part.Uv.Length > 0) made[(int)Mesh.ArrayType.TexUV] = part.Uv;
        if (part.Uv2.Length > 0) made[(int)Mesh.ArrayType.TexUV2] = part.Uv2;
        if (part.Color.Length > 0) made[(int)Mesh.ArrayType.Color] = part.Color;
        if (part.Tangent.Length > 0) made[(int)Mesh.ArrayType.Tangent] = part.Tangent;
        return made;
    }
}

/// <summary>One wall on its way between standing and its stub: the part below the cut stays as it is, the part above folds down to it.</summary>
public sealed class FoldingWall
{
    const string WholeMesh = "hearth_whole";
    /// <summary>On paper laid on a wall: its surfaces' arrays, so that they need not be read back from the graphics card to cut it.</summary>
    public const string ArraysOf = "hearth_arrays";

    readonly StubMeshes _meshes;
    readonly MeshInstance3D _wall;
    readonly List<(MeshInstance3D Node, StubMeshes.Halves Cut, MeshInstance3D Upper)> _cut = new();
    readonly List<(Node3D Node, Transform3D Hung, bool Shown)> _hung = new();
    /// <summary>What a click or a child's way meets of the wall: pressed down into what is left of it, and always there.</summary>
    readonly List<(Node3D Node, Transform3D Hung)> _solid = new();
    /// <summary>The papers' halves, kept from one time down to the next, until there is other paper.</summary>
    List<StubMeshes.Halves> _papers = new();
    float _foot, _head;
    bool _settled;
    float _height;
    int _children;
    bool _down;

    public FoldingWall(StubMeshes meshes, MeshInstance3D wall) { _meshes = meshes; _wall = wall; }

    /// <summary>1: the wall stands whole. 0: only its stub is there.</summary>
    public float Rise { get; private set; } = 1;

    /// <summary>A wall's mesh as it is when the wall stands, whatever is left of it now.</summary>
    public static Mesh? MeshOf(MeshInstance3D wall) => wall.HasMeta(WholeMesh) ? wall.GetMeta(WholeMesh).As<Mesh>() : wall.Mesh;

    /// <summary>Ease towards standing (1) or the stub (0), cut at a height of the wall's own frame. True once there.</summary>
    public bool To(float goal, float step, float height)
    {
        // (New paint, a new window or a new leaf on it: what was cut is out of date.)
        if (_settled && goal <= 0 && height == _height && _wall.GetChildCount() == _children && !Stale()) return true;
        if (_down && (height != _height || _wall.GetChildCount() != _children || Stale())) Mend();
        if (!_down && goal < 1) Part(height);
        Rise += (goal - Rise) * step;
        var there = Mathf.Abs(goal - Rise) < .012f;
        if (there) Rise = goal;
        if (!_down) return there;
        if (there && goal >= 1) { Mend(); return true; }
        var fold = new Transform3D(Basis.FromScale(new Vector3(1, Mathf.Max(Rise, .001f), 1)), new Vector3(0, _height * (1 - Rise), 0));
        foreach (var (_, _, upper) in _cut)
        {
            upper.Transform = fold;
            upper.Visible = Rise > 0;
        }
        // (Ivy and the like goes down with the part it hangs on, and is gone with it.)
        foreach (var (node, rest, shown) in _hung)
        {
            if (!GodotObject.IsInstanceValid(node)) continue;
            node.Transform = fold * rest;
            node.Visible = shown && Rise > 0;
        }
        var left = Mathf.Lerp((_height - _foot) / Mathf.Max(_head - _foot, .001f), 1, Rise);
        var pressed = new Transform3D(Basis.FromScale(new Vector3(1, left, 1)), new Vector3(0, _foot * (1 - left), 0));
        foreach (var (node, rest) in _solid) if (GodotObject.IsInstanceValid(node)) node.Transform = pressed * rest;
        _settled = there && goal <= 0;
        return there;
    }

    bool Stale()
    {
        foreach (var (node, cut, _) in _cut) if (!GodotObject.IsInstanceValid(node) || node.Mesh != cut.Below) return true;
        return false;
    }

    /// <summary>Put the halves in place of the wall, and of the paper and paint laid on it in its own frame.</summary>
    void Part(float height)
    {
        (_down, _height) = (true, height);
        var box = _wall.Mesh?.GetAabb() ?? default;
        (_foot, _head) = (box.Position.Y, box.End.Y);
        var before = _papers;
        _papers = new();
        if (_wall.Mesh is { } own && _meshes.Of(own, _height) is { } halves) Halve(_wall, halves);
        foreach (var child in _wall.GetChildren().OfType<Node3D>().ToList())
        {
            if (_cut.Exists((c) => c.Upper == child)) continue;
            if (child is CollisionObject3D) { _solid.Add((child, child.Transform)); continue; }
            if (child is MeshInstance3D { Mesh: { } sheet } paper && paper.Transform.IsEqualApprox(Transform3D.Identity) && !paper.Name.ToString().StartsWith("Climber"))
            {
                var known = before.Find((h) => h.Whole == sheet && Mathf.Abs(h.Height - height) < .001f)
                    ?? _meshes.Once(sheet, height, paper.HasMeta(ArraysOf) ? paper.GetMeta(ArraysOf).AsGodotArray() : null);
                if (known != null) { _papers.Add(known); Halve(paper, known); continue; }
                if (sheet.GetAabb().End.Y <= height) continue;
            }
            _hung.Add((child, child.Transform, child.Visible));
        }
        _children = _wall.GetChildCount();
    }

    void Halve(MeshInstance3D node, StubMeshes.Halves cut)
    {
        var upper = new MeshInstance3D
        {
            Name = "Folding", Mesh = cut.Above, MaterialOverride = node.MaterialOverride, CastShadow = node.CastShadow, GIMode = node.GIMode, Layers = node.Layers == 0 ? 1 : node.Layers,
            VisibilityRangeEnd = node.VisibilityRangeEnd, VisibilityRangeEndMargin = node.VisibilityRangeEndMargin, VisibilityRangeFadeMode = node.VisibilityRangeFadeMode,
        };
        for (var i = 0; i < Mathf.Min(cut.Above.GetSurfaceCount(), node.GetSurfaceOverrideMaterialCount()); i++)
            if (node.GetSurfaceOverrideMaterial(i) is { } worn) upper.SetSurfaceOverrideMaterial(i, worn);
        node.SetMeta(WholeMesh, cut.Whole);
        node.Mesh = cut.Below;
        node.AddChild(upper);
        _cut.Add((node, cut, upper));
    }

    /// <summary>The wall as it was.</summary>
    void Mend()
    {
        foreach (var (node, cut, upper) in _cut)
        {
            if (GodotObject.IsInstanceValid(upper)) { upper.GetParent().RemoveChild(upper); upper.QueueFree(); }
            if (!GodotObject.IsInstanceValid(node)) continue;
            if (node.Mesh == cut.Below) node.Mesh = cut.Whole;
            node.RemoveMeta(WholeMesh);
        }
        foreach (var (node, rest, shown) in _hung)
        {
            if (!GodotObject.IsInstanceValid(node)) continue;
            node.Transform = rest;
            node.Visible = shown;
        }
        foreach (var (node, rest) in _solid) if (GodotObject.IsInstanceValid(node)) node.Transform = rest;
        _cut.Clear();
        _hung.Clear();
        _solid.Clear();
        (_down, _settled) = (false, false);
    }
}
