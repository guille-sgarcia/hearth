using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// A live morph for one shape key on a figure on show (the creator's slider and sculpt drags). The body
/// is shaped once at the key's two ends on a worker; the figure's meshes then take two blend shapes
/// (toward 0 and toward 1 from the value it was cut at), and a drag only sets their weights. Clothes,
/// hair and lashes follow the body point nearest each of their points. It is a preview: the figure is
/// cut properly once the drag rests, but nothing is rebuilt while it runs.
/// </summary>
public sealed class LiveShape
{
    public readonly string Key;
    /// <summary>The key's value the figure was cut at.</summary>
    public readonly double Base;
    readonly Task<List<(MeshInstance3D Mesh, ArrayMesh Copy, int Lo)>> _ends;
    readonly List<(MeshInstance3D Mesh, int Lo)> _morphed = new();
    bool _attached;

    public bool Ready => _ends.IsCompletedSuccessfully;
    public bool Failed => _ends.IsFaulted || _ends.IsCanceled;
    public bool Attached => _attached;

    /// <summary>Milliseconds the two ends and the morphed meshes took on the worker (for the bench).</summary>
    public double PrepareMs { get; private set; }
    /// <summary>Milliseconds the morphed meshes took to put on, on the main thread.</summary>
    public double AttachMs { get; private set; }

    LiveShape(string key, double at, Task<List<(MeshInstance3D, ArrayMesh, int)>> ends)
    {
        Key = key;
        Base = at;
        _ends = ends;
    }

    /// <summary>
    /// Start the morph of <paramref name="key"/> for this figure: the body is shaped at the key's ends
    /// and morphed copies of its meshes are made on a worker; <see cref="Attach"/> then only swaps them in.
    /// </summary>
    public static LiveShape Begin(Figure fig, string key, IEnumerable<MeshInstance3D> followers)
    {
        var built = fig.Person.Look;
        var json = JsonNode.Parse(built.ToJson())!.AsObject();
        double at = json[key]?.GetValue<double>() ?? 0.5;
        float lift = fig.Person.Lift;
        var P = fig.Person.Human.Positions;
        var asset = fig.Person.Human.Asset;
        var meshes = new List<(MeshInstance3D Mi, ArrayMesh Mesh, bool Body)>();
        if (fig.Body.Mesh is ArrayMesh bm) meshes.Add((fig.Body, bm, true));
        foreach (var mi in followers) if (mi.Mesh is ArrayMesh m && m.GetSurfaceCount() > 0) meshes.Add((mi, m, false));
        LiveShape? self = null;
        var task = Task.Run(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            float[] End(double value)
            {
                var j = JsonNode.Parse(built.ToJson())!.AsObject();
                j[key] = value;
                return PersonShape.Shape(Appearance.FromJson(j.ToJsonString()), lift).Human.Positions;
            }
            var ends = Task.WhenAll(Task.Run(() => End(0)), Task.Run(() => End(1))).Result;
            var (lo, hi) = (ends[0], ends[1]);
            int welded = asset.Welded;
            var dLo = new Vector3[welded];
            var dHi = new Vector3[welded];
            for (int v = 0; v < welded; v++)
            {
                var p = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
                dLo[v] = new Vector3(lo[v * 3], lo[v * 3 + 1], lo[v * 3 + 2]) - p;
                dHi[v] = new Vector3(hi[v * 3], hi[v * 3 + 1], hi[v * 3 + 2]) - p;
            }
            // The body's render points are its welded points, remapped; everything else follows the nearest body point.
            var remap = asset.Remap;
            var grid = new Nearest(P, welded, 0.02f);
            var output = new List<(MeshInstance3D, ArrayMesh, int)>();
            foreach (var (mi, mesh, body) in meshes) output.Add((mi, Morph(mesh, body ? (r) => remap[r] : null), mesh.GetBlendShapeCount()));
            if (self != null) self.PrepareMs = clock.Elapsed.TotalMilliseconds;
            return output;

            ArrayMesh Morph(ArrayMesh mesh, Func<int, int>? bodyPoint)
            {
                var copy = new ArrayMesh { BlendShapeMode = mesh.BlendShapeMode };
                int names = mesh.GetBlendShapeCount();
                for (int i = 0; i < names; i++) copy.AddBlendShape(mesh.GetBlendShapeName(i));
                copy.AddBlendShape("live-lo");
                copy.AddBlendShape("live-hi");
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var arrays = mesh.SurfaceGetArrays(s);
                    var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                    var shapes = mesh.SurfaceGetBlendShapeArrays(s);
                    var a = new Vector3[verts.Length];
                    var b = new Vector3[verts.Length];
                    for (int r = 0; r < verts.Length; r++)
                    {
                        int v = bodyPoint?.Invoke(r) ?? grid.Of(verts[r]);
                        if (v < 0) continue;
                        a[r] = dLo[v];
                        b[r] = dHi[v];
                    }
                    foreach (var d in new[] { a, b })
                    {
                        var shape = new Godot.Collections.Array();
                        shape.Resize((int)Mesh.ArrayType.Max);
                        shape[(int)Mesh.ArrayType.Vertex] = d;
                        if (normals.Length > 0) shape[(int)Mesh.ArrayType.Normal] = normals;
                        shapes.Add(shape);
                    }
                    Mesh.ArrayFormat format = 0;
                    if (arrays[(int)Mesh.ArrayType.Custom0].VariantType != Variant.Type.Nil) format |= BodyMesh.RestFormat;
                    if (arrays[(int)Mesh.ArrayType.Custom1].VariantType != Variant.Type.Nil) format |= BodyMesh.InkFormat;
                    copy.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(s), arrays, shapes, null, format);
                    if (mesh.SurfaceGetMaterial(s) is { } m) copy.SurfaceSetMaterial(s, m);
                }
                return copy;
            }
        });
        self = new LiveShape(key, at, task);
        return self;
    }

    /// <summary>The two blend weights (toward 0, toward 1) for a value of the key.</summary>
    public static (float Lo, float Hi) Weights(double at, double value)
    {
        if (value < at) return (at <= 1e-6 ? 0 : (float)Math.Clamp((at - value) / at, 0, 1), 0);
        return (0, at >= 1 - 1e-6 ? 0 : (float)Math.Clamp((value - at) / (1 - at), 0, 1));
    }

    /// <summary>Put the morphed meshes on the figure (main thread, once they are ready).</summary>
    public void Attach()
    {
        if (_attached || !Ready) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var (mi, copy, names) in _ends.Result)
        {
            if (!GodotObject.IsInstanceValid(mi)) continue;
            // (Blend weights already set, the face's moves, carry over.)
            var kept = new float[names];
            for (int i = 0; i < names; i++) kept[i] = (float)mi.GetBlendShapeValue(i);
            mi.Mesh = copy;
            for (int i = 0; i < names; i++) mi.SetBlendShapeValue(i, kept[i]);
            _morphed.Add((mi, names));
        }
        _attached = true;
        AttachMs = clock.Elapsed.TotalMilliseconds;
    }

    /// <summary>Morph to this value of the key.</summary>
    public void Set(double value)
    {
        var (lo, hi) = Weights(Base, value);
        foreach (var (mi, at) in _morphed)
        {
            if (!GodotObject.IsInstanceValid(mi)) continue;
            mi.SetBlendShapeValue(at, lo);
            mi.SetBlendShapeValue(at + 1, hi);
        }
    }

    /// <summary>A coarse grid over the body's points for the nearest one to a point.</summary>
    sealed class Nearest
    {
        readonly Dictionary<(int, int, int), List<int>> _cells = new();
        readonly float[] _p;
        readonly float _size;

        public Nearest(float[] p, int count, float size)
        {
            _p = p;
            _size = size;
            for (int v = 0; v < count; v++)
            {
                var c = Cell(p[v * 3], p[v * 3 + 1], p[v * 3 + 2]);
                if (!_cells.TryGetValue(c, out var list)) _cells[c] = list = new List<int>();
                list.Add(v);
            }
        }

        (int, int, int) Cell(float x, float y, float z) => ((int)MathF.Floor(x / _size), (int)MathF.Floor(y / _size), (int)MathF.Floor(z / _size));

        public int Of(Vector3 q)
        {
            var (cx, cy, cz) = Cell(q.X, q.Y, q.Z);
            int best = -1;
            float bestD = float.PositiveInfinity;
            for (int ring = 0; ring <= 6 && (best < 0 || ring <= 1); ring++)
                for (int x = cx - ring; x <= cx + ring; x++)
                    for (int y = cy - ring; y <= cy + ring; y++)
                        for (int z = cz - ring; z <= cz + ring; z++)
                        {
                            if (Math.Max(Math.Abs(x - cx), Math.Max(Math.Abs(y - cy), Math.Abs(z - cz))) != ring) continue;
                            if (!_cells.TryGetValue((x, y, z), out var list)) continue;
                            foreach (int v in list)
                            {
                                float dx = _p[v * 3] - q.X, dy = _p[v * 3 + 1] - q.Y, dz = _p[v * 3 + 2] - q.Z;
                                float d = dx * dx + dy * dy + dz * dz;
                                if (d < bestD) { bestD = d; best = v; }
                            }
                        }
            return best;
        }
    }
}
