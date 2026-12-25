using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace Hearth.People;

/// <summary>
/// One skinned surface as plain arrays: what a figure's mesh is made from, whatever cut it. From it come the
/// surface's LODs, its lighter copies for figures seen from far (<see cref="Lighter"/>), and the figure cache's file
/// (<see cref="FigureCache"/>). Colours and weights are held as the renderer holds them, so a mesh made again from
/// here is the same mesh.
/// </summary>
public sealed class FigureMesh
{
    public Vector3[] Verts = [];
    public Vector3[] Normals = [];
    public uint[]? Colors;
    public Vector2[]? Uvs;
    public float[]? Tangents;
    public ushort[] Bones = [];
    public ushort[] Weights = [];
    /// <summary>The rest position's fourth value, where it is not 1 (the body: how much a point is the face).</summary>
    public float[]? RestW;
    /// <summary>The rest positions, where they are not the vertices themselves.</summary>
    public Vector3[]? Rest;
    public float[]? Inks;
    public int[] Index = [];
    /// <summary>Coarser index lists over the same vertices, each with its error in body metres.</summary>
    public (float Error, int[] Index)[] Lods = [];
    /// <summary>How far each of those is off in shape alone, in body metres (what a shadow goes by).</summary>
    public float[] Sizes = [];
    /// <summary>Tried already (a mesh that cannot be made coarser was tried again on every load).</summary>
    bool _stepped;
    /// <summary>Positions, normals and bones are all there is: what only throws a shadow.</summary>
    public bool Bare;
    /// <summary>Left out of the figure's shadow: something else covers for it (a beard).</summary>
    public bool NoShade;
    /// <summary>How far level <paramref name="i"/> is out in shape alone, where only its error is known: hair's is held three times stricter.</summary>
    public float SizeOf(int i) => i < Sizes.Length ? Sizes[i] : Lods[i].Error / (Tangents is null ? 1 : 3);
    /// <summary>Blend shapes, only where they move a point: which, by how much, and the normal there.</summary>
    public (string Name, int[] At, Vector3[] Offsets, Vector3[] Normals)[] Shapes = [];

    static readonly ConditionalWeakTable<ArrayMesh, FigureMesh> _of = new();
    /// <summary>The arrays a figure's mesh was made from, while the mesh lives and someone asked for them to be kept (<see cref="Keep"/>).</summary>
    public static FigureMesh? Of(ArrayMesh mesh) => _of.TryGetValue(mesh, out var d) ? d : null;
    public static void Drop(ArrayMesh mesh) => _of.Remove(mesh);

    /// <summary>Off: every figure at its full cut at any distance (<c>--figure-lods=off</c>, for comparing).</summary>
    public static bool NoLods;
    /// <summary>Surfaces with fewer triangles than this are drawn as they are.</summary>
    const int Few = 600;

    static readonly bool Headless = DisplayServer.GetName() == "headless";

    public int Triangles => Index.Length / 3;

    // (The renderer cuts these off, not rounds them: a quarter of a step more lands on the same step again.)
    static uint Pack(Color c) => (uint)Unit(c.R) | (uint)Unit(c.G) << 8 | (uint)Unit(c.B) << 16 | (uint)Unit(c.A) << 24;
    static int Unit(float v) => (int)Math.Clamp(v * 255f, 0, 255);
    static Color Unpack(uint c) => new(((c & 255) + 0.25f) / 255f, ((c >> 8 & 255) + 0.25f) / 255f, ((c >> 16 & 255) + 0.25f) / 255f, ((c >> 24) + 0.25f) / 255f);

    public static FigureMesh From(Vector3[] verts, Vector3[] normals, Color[]? colors, Vector2[]? uvs, float[]? tangents, int[] bones, float[] weights, int[] index, float[]? rest, float[]? inks)
    {
        var d = new FigureMesh { Verts = verts, Normals = normals, Uvs = uvs, Tangents = tangents, Inks = inks, Index = index };
        if (colors is not null) { d.Colors = new uint[colors.Length]; for (int i = 0; i < colors.Length; i++) d.Colors[i] = Pack(colors[i]); }
        d.Bones = new ushort[bones.Length];
        for (int i = 0; i < bones.Length; i++) d.Bones[i] = checked((ushort)bones[i]);
        d.Weights = new ushort[weights.Length];
        for (int i = 0; i < weights.Length; i++) d.Weights[i] = (ushort)Math.Clamp(weights[i] * 65535f, 0, 65535);
        if (rest is not null)
        {
            bool moved = false, faced = false;
            for (int i = 0; i < verts.Length && !(moved && faced); i++)
            {
                moved |= rest[i * 4] != verts[i].X || rest[i * 4 + 1] != verts[i].Y || rest[i * 4 + 2] != verts[i].Z;
                faced |= rest[i * 4 + 3] != 1;
            }
            if (moved) { d.Rest = new Vector3[verts.Length]; for (int i = 0; i < verts.Length; i++) d.Rest[i] = new Vector3(rest[i * 4], rest[i * 4 + 1], rest[i * 4 + 2]); }
            if (faced) { d.RestW = new float[verts.Length]; for (int i = 0; i < verts.Length; i++) d.RestW[i] = rest[i * 4 + 3]; }
        }
        return d;
    }

    /// <summary>Take a blend shape in, as whole streams (offsets, and the normals it ends with).</summary>
    public void AddShape(string name, Vector3[] offsets, Vector3[] normals)
    {
        var at = new List<int>(); var o = new List<Vector3>(); var n = new List<Vector3>();
        for (int i = 0; i < offsets.Length; i++)
            if (offsets[i] != Vector3.Zero || normals[i] != Normals[i]) { at.Add(i); o.Add(offsets[i]); n.Add(normals[i]); }
        Array.Resize(ref Shapes, Shapes.Length + 1);
        Shapes[^1] = (name, at.ToArray(), o.ToArray(), n.ToArray());
    }

    /// <summary>
    /// Coarser index lists for the surface. They use its own vertices, so bones, weights, blend shapes and the shaders'
    /// streams carry over untouched, and the renderer steps down only where the error is under a pixel.
    /// </summary>
    public void MakeLods()
    {
        if (NoLods || _stepped || Lods.Length > 0 || Triangles < Few) return;
        _stepped = true;
        using var lap = Prof.Lap("lods");
        var made = new List<(float, int[])>();
        var sizes = new List<float>();
        float paint = Painted();
        foreach (var (size, index) in Coarser())
        {
            float error = size;
            // (A body in pieces a hand across is no body, at any distance.)
            if (error > 0.06f) break;
            // What a surface shows is more than its shape: a print is painted on the vertices, so a triangle too wide for it
            // smears it, and hair lies so close over the scalp that a flatter cut lets it through.
            error = Math.Max(Tangents is null ? error : error * 3, paint * Edge(index));
            if (error > 0.06f) break;
            if (made.Count > 0) error = Math.Max(error, made[^1].Item1 * 1.01f);
            made.Add((error, index));
            sizes.Add(size);
        }
        Lods = made.ToArray();
        Sizes = sizes.ToArray();
        if (Field.Check) GD.Print($"Lods: {Verts.Length} vertices, {Triangles} triangles, paint {paint:0.00}, {string.Join(" ", made.ConvertAll(m => $"{m.Item1 * 1000:0.0}mm:{m.Item2.Length / 3}"))}; {Shapes.Length} shapes, inks {Inks is not null}, tangents {Tangents is not null}");
    }

    static readonly long[] _tally = new long[5];
    /// <summary>What the figures' surfaces hold on the card, about, in megabytes.</summary>
    public static string Held => $"figures' surfaces: vertices {_tally[0] >> 20} MB, skinned copies {_tally[1] >> 20} MB, blend shapes {_tally[2] >> 20} MB, triangles {_tally[3] >> 20} MB, LODs {_tally[4] >> 20} MB";

    void Tally()
    {
        long n = Verts.Length, wide = n > 65536 ? 4 : 2, coarse = 0;
        foreach (var (_, index) in Lods) coarse += index.Length;
        System.Threading.Interlocked.Add(ref _tally[0], n * (20 + 16 + (Colors is null ? 0 : 4) + (Uvs is null ? 0 : 8) + (Tangents is null ? 16 : 0) + (Inks is null ? 0 : 4)));
        System.Threading.Interlocked.Add(ref _tally[1], n * 20);
        System.Threading.Interlocked.Add(ref _tally[2], n * 20 * Shapes.Length);
        System.Threading.Interlocked.Add(ref _tally[3], Index.Length * wide);
        System.Threading.Interlocked.Add(ref _tally[4], coarse * wide);
    }

    /// <summary>A surface of more triangles than this is made coarser in parts, side by side.</summary>
    const int Many = 60000;

    /// <summary>
    /// The surface at half its triangles, a quarter and so on, each with its error in metres. A head of hair is hundreds of
    /// locks that touch nothing: they are shared out over the cores and each share's levels joined to the others'.
    /// </summary>
    List<(float Error, int[] Index)> Coarser()
    {
        if (Triangles < Many || Parts() is not { Count: > 1 } parts) return Coarser(Verts, Normals, Uvs, Index);
        var of = new List<(float Error, int[] Index)>[parts.Count];
        System.Threading.Tasks.Parallel.For(0, parts.Count, p =>
        {
            Quiet.Here();
            var part = parts[p];
            var map = new Dictionary<int, int>();
            var from = new List<int>();
            var own = new int[part.Count];
            for (int i = 0; i < own.Length; i++)
            {
                if (!map.TryGetValue(part[i], out int v)) { map[part[i]] = v = from.Count; from.Add(part[i]); }
                own[i] = v;
            }
            T[] Pick<T>(T[] all) { var o = new T[from.Count]; for (int i = 0; i < o.Length; i++) o[i] = all[from[i]]; return o; }
            of[p] = Coarser(Pick(Verts), Pick(Normals), Uvs is null ? null : Pick(Uvs), own);
            foreach (var (_, index) in of[p]) for (int i = 0; i < index.Length; i++) index[i] = from[index[i]];
            // (What cannot be made coarser goes along as it is.)
            if (of[p].Count == 0) of[p].Add((0, part.ToArray()));
        });
        int levels = 0;
        foreach (var one in of) levels = Math.Max(levels, one.Count);
        var output = new List<(float, int[])>();
        for (int l = 0; l < levels; l++)
        {
            float error = 0;
            var index = new List<int>();
            foreach (var one in of) { var (e, i) = one[Math.Min(l, one.Count - 1)]; error = Math.Max(error, e); index.AddRange(i); }
            output.Add((error, index.ToArray()));
        }
        return output;
    }

    static List<(float Error, int[] Index)> Coarser(Vector3[] verts, Vector3[] normals, Vector2[]? uvs, int[] index)
    {
        using var bare = new Godot.Collections.Array();
        bare.Resize((int)Mesh.ArrayType.Max);
        bare[(int)Mesh.ArrayType.Vertex] = verts;
        bare[(int)Mesh.ArrayType.Normal] = normals;
        if (uvs is not null) bare[(int)Mesh.ArrayType.TexUV] = uvs;
        bare[(int)Mesh.ArrayType.Index] = index;
        using var importer = new ImporterMesh();
        importer.AddSurface(Mesh.PrimitiveType.Triangles, bare);
        using var bones = new Godot.Collections.Array();
        importer.GenerateLods(60, 25, bones);
        var output = new List<(float, int[])>();
        for (int i = 0; i < importer.GetSurfaceLodCount(0); i++)
        {
            var coarse = importer.GetSurfaceLodIndices(0, i);
            if (coarse.Length > 0) output.Add((importer.GetSurfaceLodSize(0, i), coarse));
        }
        return output;
    }

    /// <summary>The triangles in up to a core's worth of even shares, no two of which touch anywhere.</summary>
    List<List<int>> Parts()
    {
        var over = new int[Verts.Length];
        for (int i = 0; i < over.Length; i++) over[i] = i;
        int Find(int i) { while (over[i] != i) i = over[i] = over[over[i]]; return i; }
        // (Corners in the same place are one corner: a seam is not a gap.)
        var at = new Dictionary<Vector3, int>(Verts.Length);
        for (int i = 0; i < Verts.Length; i++) if (!at.TryAdd(Verts[i], i)) over[i] = Find(at[Verts[i]]);
        for (int i = 0; i < Index.Length; i += 3)
        {
            int a = Find(Index[i]);
            over[Find(Index[i + 1])] = a;
            over[Find(Index[i + 2])] = a;
        }
        var count = new Dictionary<int, int>();
        for (int i = 0; i < Index.Length; i += 3) { int r = Find(Index[i]); count[r] = count.GetValueOrDefault(r) + 3; }
        var pieces = new List<KeyValuePair<int, int>>(count);
        pieces.Sort((p, q) => q.Value != p.Value ? q.Value.CompareTo(p.Value) : p.Key.CompareTo(q.Key));
        var shares = new int[Math.Min(8, pieces.Count)];
        var share = new Dictionary<int, int>();
        foreach (var (root, size) in pieces)
        {
            int least = Array.IndexOf(shares, System.Linq.Enumerable.Min(shares));
            share[root] = least;
            shares[least] += size;
        }
        var parts = new List<List<int>>();
        foreach (var size in shares) parts.Add(new List<int>(size));
        for (int i = 0; i < Index.Length; i += 3) { var p = parts[share[Find(Index[i])]]; p.Add(Index[i]); p.Add(Index[i + 1]); p.Add(Index[i + 2]); }
        return parts;
    }

    /// <summary>The mean length of a triangle's side, in metres.</summary>
    float Edge(int[] index)
    {
        double sum = 0;
        for (int i = 0; i < index.Length; i += 3) sum += Verts[index[i]].DistanceTo(Verts[index[i + 1]]) + Verts[index[i + 1]].DistanceTo(Verts[index[i + 2]]) + Verts[index[i + 2]].DistanceTo(Verts[index[i]]);
        return (float)(sum / index.Length);
    }

    /// <summary>
    /// How much the paint on the vertices depends on having them all, 0 to 1: how far the paint jumps along a side, at the
    /// busiest few. Shading that turns slowly is 0, a small print 1.
    /// </summary>
    float Painted()
    {
        if (Colors is null && Inks is null) return 0;
        var jumps = new int[256];
        int count = 0;
        void Side(int a, int b)
        {
            float most = 0;
            if (Colors is not null)
                for (int s = 0; s < 32; s += 8) most = Math.Max(most, Math.Abs((int)(Colors[a] >> s & 255) - (int)(Colors[b] >> s & 255)));
            if (Inks is not null)
                for (int k = 0; k < 4; k++) most = Math.Max(most, 255 * Math.Abs(Inks[a * 4 + k] - Inks[b * 4 + k]));
            jumps[(int)Math.Min(255, most)]++;
            count++;
        }
        for (int i = 0; i < Index.Length; i += 3) { Side(Index[i], Index[i + 1]); Side(Index[i + 1], Index[i + 2]); }
        float Busiest(int oneIn)
        {
            int left = count / oneIn, at = 255;
            while (at > 0 && (left -= jumps[at]) >= 0) at--;
            return Mathf.SmoothStep(20f, 90f, at);
        }
        // (A row of buttons is little of a shirt, but it is what the eye finds.)
        return Math.Max(Busiest(50), 0.5f * Busiest(400));
    }

    Godot.Collections.Array Arrays()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = Verts;
        arrays[(int)Mesh.ArrayType.Normal] = Normals;
        if (Uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = Uvs;
        arrays[(int)Mesh.ArrayType.Bones] = Array.ConvertAll(Bones, b => (int)b);
        arrays[(int)Mesh.ArrayType.Weights] = Array.ConvertAll(Weights, w => (w + 0.25f) / 65535f);
        arrays[(int)Mesh.ArrayType.Index] = Index;
        if (Colors is not null) arrays[(int)Mesh.ArrayType.Color] = Array.ConvertAll(Colors, Unpack);
        if (Tangents is not null) arrays[(int)Mesh.ArrayType.Tangent] = Tangents;
        if (Inks is not null) arrays[(int)Mesh.ArrayType.Custom1] = Inks;
        var rest = BodyMesh.RestOf(Rest ?? Verts);
        if (RestW is not null) for (int i = 0; i < RestW.Length; i++) rest[i * 4 + 3] = RestW[i];
        arrays[(int)Mesh.ArrayType.Custom0] = rest;
        return arrays;
    }

    /// <summary>The mesh itself (any thread), its LODs in it.</summary>
    /// <param name="keep">Remember this data by the mesh (<see cref="Of"/>).</param>
    public ArrayMesh Make(bool keep = false) => Fill(new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Relative }, keep);

    /// <summary>Set to hold every mesh laid out here against the engine's own (<c>ArrivalCheck --surfaces</c>): what differs is printed.</summary>
    public static bool CheckSurfaces;

    /// <summary>The same, into an empty mesh someone already holds.</summary>
    public ArrayMesh Fill(ArrayMesh mesh, bool keep = false)
    {
        Quiet.Here();
        MakeLods();
        using (Prof.Lap("mesh upload"))
        {
            // (The renderer takes surfaces from any thread; the stand-in for it with no display does not.)
            if (Headless) System.Threading.Monitor.Enter(_of);
            try { if (!FigureSurface.Fill(mesh, this)) GD.PushError($"A figure's mesh of {Verts.Length} vertices was not taken"); }
            finally { if (Headless) System.Threading.Monitor.Exit(_of); }
        }
        if (CheckSurfaces && !Bare) GD.Print($"Surface: {Verts.Length} vertices, {Lods.Length} LODs, {Shapes.Length} shapes: {(FigureSurface.Differs(this, mesh, Engines()) is { Length: > 0 } off ? off : "same as the engine's")}");
        Tally();
        MeshSource.Note(mesh, this);
        if (keep) _of.AddOrUpdate(mesh, this);
        return mesh;
    }

    /// <summary>The arrays and blend shapes as Godot takes them.</summary>
    public (Godot.Collections.Array Arrays, Godot.Collections.Array<Godot.Collections.Array> Shapes) Plain()
    {
        var shapes = new Godot.Collections.Array<Godot.Collections.Array>();
        for (int i = 0; i < Shapes.Length; i++)
        {
            var (o, n) = Whole(i);
            var shape = new Godot.Collections.Array();
            shape.Resize((int)Mesh.ArrayType.Max);
            shape[(int)Mesh.ArrayType.Vertex] = o;
            shape[(int)Mesh.ArrayType.Normal] = n;
            shapes.Add(shape);
        }
        return (Arrays(), shapes);
    }

    /// <summary>A blend shape's offsets and normals at every vertex.</summary>
    public (Vector3[] Offsets, Vector3[] Normals) Whole(int shape)
    {
        var (_, at, offsets, normals) = Shapes[shape];
        var o = new Vector3[Verts.Length]; var n = (Vector3[])Normals.Clone();
        for (int i = 0; i < at.Length; i++) { o[at[i]] = offsets[i]; n[at[i]] = normals[i]; }
        return (o, n);
    }

    /// <summary>The mesh made the engine's own way, to hold <see cref="FigureSurface"/> against.</summary>
    ArrayMesh Engines()
    {
        var mesh = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Relative };
        foreach (var shape in Shapes) mesh.AddBlendShape(shape.Name);
        var (arrays, shapes) = Plain();
        Godot.Collections.Dictionary? lods = null;
        if (Lods.Length > 0)
        {
            lods = new();
            foreach (var (error, index) in Lods) lods[error] = index;
        }
        var format = BodyMesh.RestFormat;
        if (Tangents is not null) { arrays[(int)Mesh.ArrayType.Custom0] = default; format = 0; }
        if (Inks is not null)
        {
            var bytes = new byte[Inks.Length];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)Math.Clamp(Inks[i] * 255f + 0.5f, 0, 255);
            arrays[(int)Mesh.ArrayType.Custom1] = bytes;
            format |= (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Mesh.ArrayFormat.FormatCustom1Shift);
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, shapes, lods, format);
        return mesh;
    }

    /// <summary>
    /// The surface as its LOD of at most <paramref name="error"/> metres draws it, with only the vertices that LOD uses:
    /// the renderer skins every vertex of a mesh whichever LOD it draws, so a figure across the street costs its near
    /// cut's skinning until it is swapped for this. The coarser LODs come along. Null when it would save little.
    /// </summary>
    /// <param name="shapes">Which blend shapes to keep.</param>
    public FigureMesh? Lighter(float error, Func<string, bool> shapes)
    {
        // (Hair's errors are held to three times stricter than its shape's: at a swap's distance half of that does.)
        if (Tangents is not null) error *= 1.5f;
        int use = -1;
        for (int i = 0; i < Lods.Length; i++) if (Lods[i].Error <= error) use = i;
        if (use < 0) return null;
        var map = new int[Verts.Length];
        Array.Fill(map, -1);
        var from = new List<int>();
        int[] Take(int[] index)
        {
            var o = new int[index.Length];
            for (int i = 0; i < o.Length; i++)
            {
                int v = index[i];
                if (map[v] < 0) { map[v] = from.Count; from.Add(v); }
                o[i] = map[v];
            }
            return o;
        }
        var main = Take(Lods[use].Index);
        var lods = new List<(float, int[])>();
        for (int i = use + 1; i < Lods.Length; i++) lods.Add((Lods[i].Error, Take(Lods[i].Index)));
        if (from.Count > Verts.Length * 0.7f) return null;
        T[] Pick<T>(T[] all, int stride = 1)
        {
            var o = new T[from.Count * stride];
            for (int i = 0; i < from.Count; i++) for (int k = 0; k < stride; k++) o[i * stride + k] = all[from[i] * stride + k];
            return o;
        }
        var d = new FigureMesh
        {
            Verts = Pick(Verts), Normals = Pick(Normals), Colors = Colors is null ? null : Pick(Colors), Uvs = Uvs is null ? null : Pick(Uvs),
            Tangents = Tangents is null ? null : Pick(Tangents, 4), Bones = Pick(Bones, 4), Weights = Pick(Weights, 4), Rest = Rest is null ? null : Pick(Rest),
            RestW = RestW is null ? null : Pick(RestW), Inks = Inks is null ? null : Pick(Inks, 4), Index = main, Lods = lods.ToArray(),
        };
        var kept = new List<(string, int[], Vector3[], Vector3[])>();
        foreach (var (name, at, offsets, normals) in Shapes)
        {
            if (!shapes(name)) continue;
            var a = new List<int>(); var o = new List<Vector3>(); var n = new List<Vector3>();
            for (int i = 0; i < at.Length; i++) if (map[at[i]] >= 0) { a.Add(map[at[i]]); o.Add(offsets[i]); n.Add(normals[i]); }
            kept.Add((name, a.ToArray(), o.ToArray(), n.ToArray()));
        }
        d.Shapes = kept.ToArray();
        return d;
    }
}
