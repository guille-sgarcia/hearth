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
    /// <summary>Where the worker's time went (for the bench).</summary>
    public string Stages { get; private set; } = "";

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
        // (Read on the main thread: the kept arrays, and what each follower binds to if that is known.)
        var meshes = new List<Source>();
        if (fig.Body.Mesh is ArrayMesh bm) meshes.Add(new Source(fig.Body, bm, true, MeshSource.Of(bm), MeshSource.PackedOf(bm)));
        foreach (var mi in followers) if (mi.Mesh is ArrayMesh m && m.GetSurfaceCount() > 0) meshes.Add(new Source(mi, m, false, MeshSource.Of(m), MeshSource.PackedOf(m)));
        var binding = fig.LiveBinding();
        LiveShape? self = null;
        var task = Beside.Run(Task.Run(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double tBind = 0;
            float[] End(double value)
            {
                var j = JsonNode.Parse(built.ToJson())!.AsObject();
                j[key] = value;
                return PersonShape.ShapedPositions(Appearance.FromJson(j.ToJsonString()), lift);
            }
            var endsTask = Task.WhenAll(Task.Run(() => End(0)), Task.Run(() => End(1)));
            // While the ends are shaped: each follower's binding to the body (kept from the warm-up, or made now).
            var bound = binding.Result;
            // (And, for a play figure, its packed arrays opened and bound: neither waits on the renderer.)
            int welded = asset.Welded;
            var grid = new Lazy<Nearest>(() => new Nearest(P, welded));
            var opened = new Opened?[meshes.Count];
            Parallel.For(0, meshes.Count, i => { if (meshes[i].Kept is not null || meshes[i].Packed is not null) opened[i] = Open(meshes[i]); });
            for (int i = 0; i < meshes.Count; i++) opened[i] ??= Open(meshes[i]);
            double tBound = clock.Elapsed.TotalMilliseconds;
            var ends = endsTask.Result;
            double tEnds = clock.Elapsed.TotalMilliseconds;
            var (lo, hi) = (ends[0], ends[1]);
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
            var output = new (MeshInstance3D, ArrayMesh, int)[meshes.Count];
            Parallel.For(0, meshes.Count, i => output[i] = (meshes[i].Mi, Morph(meshes[i], opened[i]!), meshes[i].Mesh.GetBlendShapeCount()));
            if (self != null)
            {
                self.PrepareMs = clock.Elapsed.TotalMilliseconds;
                self.Stages = $"arrays open and bound at {tBound:0} (the longest binding {tBind:0}), ends at {tEnds:0}, written at {clock.Elapsed.TotalMilliseconds:0}";
            }
            return new List<(MeshInstance3D, ArrayMesh, int)>(output);

            // Each surface's arrays, blend shapes and the body point each vertex follows.
            Opened Open(Source src)
            {
                var list = new Opened();
                var follows = !src.Body && src.Packed is { } pack ? Task.Run(pack.Follows) : null;
                for (int s = 0; s < src.Mesh.GetSurfaceCount(); s++)
                {
                    // (Kept arrays are used as they are: the copy takes the same ones, plus two shapes.)
                    var (arrays, kept) = src.Kept ?? src.Packed?.Open() ?? (src.Mesh.SurfaceGetArrays(s), (Godot.Collections.Array)src.Mesh.SurfaceGetBlendShapeArrays(s));
                    int[]? to = src.Body ? null : bound.GetValueOrDefault(src.Mesh) ?? follows?.Result;
                    if (!src.Body)
                    {
                        var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                        if (to == null || to.Length != verts.Length) { long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); to = grid.Value.All(verts); tBind = Math.Max(tBind, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds); }
                    }
                    list.Add((arrays, kept, to));
                }
                return list;
            }

            ArrayMesh Morph(Source src, Opened surfaces)
            {
                var mesh = src.Mesh;
                var copy = new ArrayMesh { BlendShapeMode = mesh.BlendShapeMode };
                int names = mesh.GetBlendShapeCount();
                for (int i = 0; i < names; i++) copy.AddBlendShape(mesh.GetBlendShapeName(i));
                copy.AddBlendShape("live-lo");
                copy.AddBlendShape("live-hi");
                for (int s = 0; s < surfaces.Count; s++)
                {
                    var (arrays, had, to) = surfaces[s];
                    var normals = arrays[(int)Mesh.ArrayType.Normal];
                    int count = src.Body ? remap.Length : to!.Length;
                    var shapes = new Godot.Collections.Array<Godot.Collections.Array>();
                    foreach (var sh in had) shapes.Add(sh.AsGodotArray());
                    var a = new Vector3[count];
                    var b = new Vector3[count];
                    for (int r = 0; r < count; r++)
                    {
                        int v = src.Body ? remap[r] : to![r];
                        if (v < 0) continue;
                        a[r] = dLo[v];
                        b[r] = dHi[v];
                    }
                    foreach (var d in new[] { a, b })
                    {
                        var shape = new Godot.Collections.Array();
                        shape.Resize((int)Mesh.ArrayType.Max);
                        shape[(int)Mesh.ArrayType.Vertex] = d;
                        if (normals.VariantType != Variant.Type.Nil) shape[(int)Mesh.ArrayType.Normal] = normals;
                        shapes.Add(shape);
                    }
                    Mesh.ArrayFormat format = 0;
                    if (arrays[(int)Mesh.ArrayType.Custom0].VariantType != Variant.Type.Nil) format |= BodyMesh.RestFormat;
                    if (arrays[(int)Mesh.ArrayType.Custom1].VariantType != Variant.Type.Nil) format |= BodyMesh.InkFormat;
                    copy.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(s), arrays, shapes, null, format);
                    if (mesh.SurfaceGetMaterial(s) is { } m) copy.SurfaceSetMaterial(s, m);
                    // (Opened for this morph alone: freed now, not at the next full collection.)
                    if (src.Packed is not null && src.Kept is null) { arrays.Dispose(); foreach (var sh in had) sh.AsGodotArray().Dispose(); had.Dispose(); }
                }
                return copy;
            }
        }));
        self = new LiveShape(key, at, task);
        return self;
    }

    /// <summary>What the last <see cref="BindFollowers"/> did (for the bench).</summary>
    public static string LastBind { get; private set; } = "";

    sealed class Opened : List<(Godot.Collections.Array Arrays, Godot.Collections.Array Shapes, int[]? To)>;

    readonly record struct Source(MeshInstance3D Mi, ArrayMesh Mesh, bool Body, (Godot.Collections.Array Arrays, Godot.Collections.Array Shapes)? Kept, PackedMesh? Packed);

    /// <summary>
    /// Each follower mesh's body point (welded index) per vertex, made on a worker from the kept arrays:
    /// what a morph of any key needs besides the key's two ends. A figure starts it once it is on show.
    /// </summary>
    public static Task<Dictionary<ArrayMesh, int[]>> BindFollowers(ShapedPerson person, IEnumerable<MeshInstance3D> followers)
    {
        var P = person.Human.Positions;
        int welded = person.Human.Asset.Welded;
        var verts = new List<(ArrayMesh, Godot.Collections.Array)>();
        foreach (var mi in followers)
            if (mi.Mesh is ArrayMesh m && MeshSource.Of(m) is { } kept) verts.Add((m, kept.Arrays));
        return Beside.Run(Task.Run(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var output = new Dictionary<ArrayMesh, int[]>(ReferenceEqualityComparer.Instance);
            if (verts.Count == 0) return output;
            var grid = new Nearest(P, welded);
            int points = 0;
            foreach (var (mesh, arrays) in verts)
            {
                var vs = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                points += vs.Length;
                output[mesh] = grid.All(vs);
            }
            LastBind = $"{points} points bound in {clock.Elapsed.TotalMilliseconds:0} ms";
            return output;
        }));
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

    /// <summary>
    /// The nearest body point to a point: the body's points sorted into a flat grid of cells (one array,
    /// offsets per cell), searched ring by ring outward until a ring can hold nothing nearer.
    /// </summary>
    public sealed class Nearest
    {
        readonly float[] _p;
        readonly float _size;
        readonly int _nx, _ny, _nz;
        readonly Vector3 _min;
        readonly int[] _start, _points;

        public Nearest(float[] p, int count, float size = 0.02f)
        {
            _p = p;
            _size = size;
            var lo = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            var hi = -lo;
            for (int v = 0; v < count; v++)
            {
                var q = new Vector3(p[v * 3], p[v * 3 + 1], p[v * 3 + 2]);
                lo = lo.Min(q); hi = hi.Max(q);
            }
            if (count == 0) lo = hi = Vector3.Zero;
            _min = lo;
            _nx = (int)((hi.X - lo.X) / size) + 1; _ny = (int)((hi.Y - lo.Y) / size) + 1; _nz = (int)((hi.Z - lo.Z) / size) + 1;
            var cellOf = new int[count];
            _start = new int[_nx * _ny * _nz + 1];
            for (int v = 0; v < count; v++)
            {
                int c = Index(Clamp((int)((p[v * 3] - lo.X) / size), _nx), Clamp((int)((p[v * 3 + 1] - lo.Y) / size), _ny), Clamp((int)((p[v * 3 + 2] - lo.Z) / size), _nz));
                cellOf[v] = c;
                _start[c + 1]++;
            }
            for (int c = 0; c < _start.Length - 1; c++) _start[c + 1] += _start[c];
            _points = new int[count];
            var fill = (int[])_start.Clone();
            for (int v = 0; v < count; v++) _points[fill[cellOf[v]]++] = v;
        }

        static int Clamp(int i, int n) => i < 0 ? 0 : i >= n ? n - 1 : i;
        int Index(int x, int y, int z) => (x * _ny + y) * _nz + z;

        public int Of(Vector3 q)
        {
            int cx = (int)MathF.Floor((q.X - _min.X) / _size), cy = (int)MathF.Floor((q.Y - _min.Y) / _size), cz = (int)MathF.Floor((q.Z - _min.Z) / _size);
            // (A point outside the grid starts from the nearest cell inside it.)
            int sx = Clamp(cx, _nx), sy = Clamp(cy, _ny), sz = Clamp(cz, _nz);
            int best = -1;
            float bestD = float.PositiveInfinity;
            int maxRing = Math.Max(_nx, Math.Max(_ny, _nz));
            for (int ring = 0; ring <= maxRing; ring++)
            {
                // Everything in rings beyond this one is at least (ring - outside) cells away.
                float reach = (ring - 1) * _size;
                if (best >= 0 && reach > 0 && reach * reach > bestD) break;
                for (int x = sx - ring; x <= sx + ring; x++)
                {
                    if (x < 0 || x >= _nx) continue;
                    bool edgeX = x == sx - ring || x == sx + ring;
                    for (int y = sy - ring; y <= sy + ring; y++)
                    {
                        if (y < 0 || y >= _ny) continue;
                        bool edgeY = edgeX || y == sy - ring || y == sy + ring;
                        int step = edgeY ? 1 : 2 * ring;
                        for (int z = sz - ring; z <= sz + ring; z += Math.Max(1, step))
                        {
                            if (z < 0 || z >= _nz) continue;
                            int c = Index(x, y, z);
                            for (int i = _start[c]; i < _start[c + 1]; i++)
                            {
                                int v = _points[i];
                                float dx = _p[v * 3] - q.X, dy = _p[v * 3 + 1] - q.Y, dz = _p[v * 3 + 2] - q.Z;
                                float d = dx * dx + dy * dy + dz * dz;
                                if (d < bestD) { bestD = d; best = v; }
                            }
                        }
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// The body point each of these points follows, across the cores. Points in the same 4 mm cube share
        /// one (the nearest to its middle): hair and cloth crowd many points into each, and a shape key
        /// moves the body too smoothly for a millimetre or two to show.
        /// </summary>
        public int[] All(Vector3[] points)
        {
            const float cube = 0.004f;
            var output = new int[points.Length];
            // Each point's cube as one number; the points in cube order, so each cube is searched for once.
            var keys = new long[points.Length];
            var order = new int[points.Length];
            System.Threading.Tasks.Parallel.For(0, (points.Length + 8191) / 8192, chunk =>
            {
                for (int i = chunk * 8192; i < Math.Min(points.Length, (chunk + 1) * 8192); i++)
                {
                    var (x, y, z) = ((long)MathF.Floor(points[i].X / cube) + 4096, (long)MathF.Floor(points[i].Y / cube) + 4096, (long)MathF.Floor(points[i].Z / cube) + 4096);
                    keys[i] = x << 40 | y << 20 | z;
                    order[i] = i;
                }
            });
            Array.Sort(keys, order);
            System.Threading.Tasks.Parallel.For(0, (points.Length + 4095) / 4096, chunk =>
            {
                long at = -1; int v = -1;
                for (int i = chunk * 4096; i < Math.Min(points.Length, (chunk + 1) * 4096); i++)
                {
                    if (keys[i] != at)
                    {
                        at = keys[i];
                        v = Of(new Vector3(((at >> 40) - 4095.5f) * cube, ((at >> 20 & 0xfffff) - 4095.5f) * cube, ((at & 0xfffff) - 4095.5f) * cube));
                    }
                    output[order[i]] = v;
                }
            });
            return output;
        }
    }
}
