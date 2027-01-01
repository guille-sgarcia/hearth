using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hearth.Core.Building;
using Godot;

namespace Hearth.View;

/// <summary>A piece of ground as numbers: made on any thread, turned into a mesh on the main one.</summary>
public sealed class LawnMesh
{
    readonly List<Vector3> _at = new(), _normal = new();
    readonly List<Vector2> _uv = new();
    readonly List<int> _index = new();
    (Vector3[] At, Vector3[] Normal, Vector2[] Uv, int[] Index)? _packed;

    public int Add(Vector3 at, Vector3 normal, float coast)
    {
        _at.Add(at);
        _normal.Add(normal);
        // (The shader knows the coast by it. A hollow in the lawn is still grass.)
        _uv.Add(new Vector2(coast, 0));
        return _at.Count - 1;
    }

    public void Face(int a, int b, int c) { _index.Add(a); _index.Add(b); _index.Add(c); }
    public void Quad(int a, int b, int c, int d) { Face(a, b, c); Face(a, c, d); }

    public LawnMesh Pack()
    {
        _packed ??= (_at.ToArray(), _normal.ToArray(), _uv.ToArray(), _index.ToArray());
        return this;
    }

    public ArrayMesh Commit(Material material)
    {
        var mesh = new ArrayMesh();
        var (at, normal, uv, index) = Pack()._packed!.Value;
        if (index.Length == 0) return mesh;
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at;
        arrays[(int)Mesh.ArrayType.Normal] = normal;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = index;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}

/// <summary>
/// Hills and hollows. The lawn is then drawn in tiles of 12.5 m where it is shaped, and in its plain squares elsewhere.
/// An edit is worked out beside the main thread (the heights, and the corners of the tiles it touches); the main thread hands those tiles to the
/// card, a little each frame, and when all are there they, the grass and the bushes change together in one.
/// </summary>
public sealed partial class Land
{
    const float Side = 12.5f;
    /// <summary>So long a frame may take over new tiles (ms). One is always taken.</summary>
    const double Share = 2;

    sealed record Tile(List<FieldTerrain> Patches, LawnMesh Mesh);
    /// <summary>One shape of the ground, worked out: never changed again.</summary>
    sealed record Shaping(IReadOnlyList<FieldTerrain> Patches, LawnHeights Heights, Dictionary<(float X, float Z), Tile> Tiles, LawnMesh Plain);

    readonly List<(float X, float Z, float Right, float Bottom)> _squares;
    IReadOnlyList<FieldTerrain> _wanted = Array.Empty<FieldTerrain>();
    Tufts? _tufts;
    Flora.FloraView? _flora;

    Shaping? _shown, _coming;
    Task<Shaping>? _working;
    MeshInstance3D? _plain, _nextPlain;
    readonly Dictionary<Tile, MeshInstance3D> _drawn = new();
    Queue<Tile> _toDraw = new();

    static bool Same(IReadOnlyList<FieldTerrain> a, IReadOnlyList<FieldTerrain> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!a[i].SameShape(b[i])) return false;
        return true;
    }

    public override void _Process(double delta)
    {
        if (_working is { } work)
        {
            if (!work.IsCompleted) return;
            _working = null;
            if (work.IsFaulted) GD.PushError($"Land: {work.Exception}");
            // (Another edit meanwhile: what is ready of this one would be seen for a frame and gone.)
            else if (ReferenceEquals(work.Result.Patches, _wanted)) Begin(work.Result);
            if (work.IsFaulted) { SetProcess(false); return; }
        }
        if (_coming is { } coming)
        {
            if (!ReferenceEquals(coming.Patches, _wanted)) Drop();
            else
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (_toDraw.TryDequeue(out var tile))
                {
                    _drawn[tile] = Part(tile.Mesh);
                    if (clock.Elapsed.TotalMilliseconds > Share) return;
                }
                Show(coming);
                return;
            }
        }
        if (_wanted.Count == 0 || _shown != null && ReferenceEquals(_shown.Patches, _wanted) || WayOut.Closing) { SetProcess(false); return; }
        var (patches, before, squares) = (_wanted, _shown, _squares);
        _working = Beside.Run(Task.Run(() => Work(patches, before, squares)));
    }

    void Begin(Shaping next)
    {
        _coming = next;
        _toDraw = new(next.Tiles.Values.Where(tile => !_drawn.ContainsKey(tile)));
        _nextPlain = Part(next.Plain);
    }

    /// <summary>A part that waits unseen for the rest.</summary>
    MeshInstance3D Part(LawnMesh mesh)
    {
        var part = new MeshInstance3D { Mesh = mesh.Commit(_material), CastShadow = CastShadow, GIMode = GIMode, Layers = Layers, Visible = false };
        AddChild(part);
        return part;
    }

    void Show(Shaping next)
    {
        next.Heights.Upload();
        _plain?.QueueFree();
        (_plain, _nextPlain) = (_nextPlain, null);
        _plain!.Visible = true;
        var tiles = next.Tiles.Values.ToHashSet();
        foreach (var (tile, node) in _drawn.ToList())
        {
            node.Visible = tiles.Contains(tile);
            if (node.Visible) continue;
            node.QueueFree();
            _drawn.Remove(tile);
        }
        Mesh = _country;
        (_shown, _coming) = (next, null);
        _tufts?.Shape(next.Heights);
        _flora?.Shape(next.Heights);
        SetProcess(false);
    }

    /// <summary>What was coming is not wanted any more.</summary>
    void Drop()
    {
        _nextPlain?.QueueFree();
        _nextPlain = null;
        var kept = _shown?.Tiles.Values.ToHashSet();
        foreach (var (tile, node) in _drawn.ToList())
        {
            if (kept?.Contains(tile) == true) continue;
            node.QueueFree();
            _drawn.Remove(tile);
        }
        _toDraw.Clear();
        _coming = null;
    }

    void Flatten()
    {
        _shown = null;
        Drop();
        _plain?.QueueFree();
        _plain = null;
        Mesh = _level;
        _tufts?.Shape(null);
        _flora?.Shape(null);
        // (What is still being worked out finds nothing wanted.)
        SetProcess(_working != null);
    }

    /// <summary>Beside the main thread: numbers only, and nothing here is anybody else's to change.</summary>
    static Shaping Work(IReadOnlyList<FieldTerrain> patches, Shaping? before, List<(float X, float Z, float Right, float Bottom)> squares)
    {
        var heights = new LawnHeights(patches, before?.Heights);
        var tiles = new Dictionary<(float, float), Tile>();
        var plain = new LawnMesh();
        var corners = new Dictionary<(float, float), int>();
        int Flat(float x, float z) => corners.TryGetValue((x, z), out var id) ? id : corners[(x, z)] = plain.Add(new(x, 0, z), Vector3.Up, 0);
        // (A step further: where a tile ends, its light is that of the ground beyond it too.)
        List<FieldTerrain> In(float x, float z, float right, float bottom) => patches.Where(p =>
            p.X + p.Radius + TerrainGrid.Step > x && p.X - p.Radius - TerrainGrid.Step < right && p.Z + p.Radius + TerrainGrid.Step > z && p.Z - p.Radius - TerrainGrid.Step < bottom).ToList();
        foreach (var square in squares)
        {
            var whole = In(square.X, square.Z, square.Right, square.Bottom).Count == 0;
            float wide = whole ? square.Right - square.X : Side, deep = whole ? square.Bottom - square.Z : Side;
            for (var x = square.X; x < square.Right; x += wide)
                for (var z = square.Z; z < square.Bottom; z += deep)
                {
                    float right = Mathf.Min(x + wide, square.Right), bottom = Mathf.Min(z + deep, square.Bottom);
                    var local = whole ? null : In(x, z, right, bottom);
                    if (local is not { Count: > 0 })
                    {
                        plain.Quad(Flat(x, z), Flat(right, z), Flat(right, bottom), Flat(x, bottom));
                        continue;
                    }
                    tiles[(x, z)] = before != null && before.Tiles.TryGetValue((x, z), out var old) && Same(old.Patches, local) ? old : new(local, Shaped(local, heights, x, z, right, bottom));
                }
        }
        plain.Pack();
        return new(patches, heights, tiles, plain);
    }

    static LawnMesh Shaped(List<FieldTerrain> local, LawnHeights lawn, float x, float z, float right, float bottom)
    {
        var mesh = new LawnMesh();
        var vertices = new Dictionary<(float, float), int>();
        int Vertex(Vec3 point)
        {
            var (px, pz) = ((float)point.X, (float)point.Z);
            if (vertices.TryGetValue((px, pz), out var id)) return id;
            const float step = (float)TerrainGrid.Step;
            return vertices[(px, pz)] = mesh.Add(new(px, (float)point.Y, pz),
                new Vector3(lawn.At(px - step, pz) - lawn.At(px + step, pz), 2 * step, lawn.At(px, pz - step) - lawn.At(px, pz + step)).Normalized(), 0);
        }
        TerrainGrid.Surface(local, x, z, right, bottom, (a, b, c) => mesh.Face(Vertex(a), Vertex(b), Vertex(c)));
        return mesh.Pack();
    }
}
