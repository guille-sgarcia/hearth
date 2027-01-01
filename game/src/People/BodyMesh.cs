using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Sim.Look;

namespace Hearth.People;

/// <summary>
/// The skinned body (humanGeometry and humanBones in human.ts) as Godot resources: a
/// <see cref="Skeleton3D"/> of Hearth's 17 translation-only bones at the person's joints, and
/// an <see cref="ArrayMesh"/> with four bone weights per vertex and the six face moves and the
/// blink as relative blend shapes (Godot takes a relative shape's arrays as offsets from the base).
/// </summary>
public static class BodyMesh
{
    /// <summary>Build the skeleton: rest = the joint less its parent's joint, rest rotation identity.</summary>
    public static Skeleton3D Skeleton(Vector3[] joints)
    {
        var sk = new Skeleton3D { Name = "Skeleton" };
        for (int b = 0; b < Bone.Count; b++)
        {
            sk.AddBone(Bone.Names[b]);
            int p = Bone.Parent[b];
            if (p >= 0) sk.SetBoneParent(b, p);
            var local = p < 0 ? joints[b] : joints[b] - joints[p];
            sk.SetBoneRest(b, new Transform3D(Basis.Identity, local));
        }
        sk.ResetBonePoses();
        return sk;
    }

    /// <summary>A skin binding the mesh's rest (body space) to the skeleton's rest.</summary>
    public static Skin Bind(Vector3[] joints)
    {
        var skin = new Skin();
        for (int b = 0; b < Bone.Count; b++) skin.AddNamedBind(Bone.Names[b], new Transform3D(Basis.Identity, -joints[b]));
        return skin;
    }

    /// <summary>The body's blend shapes (face moves, then hand shapes) worked out off the main thread.</summary>
    public sealed class Prepared
    {
        public required Dictionary<HumanMove, float[]> Moves;
        public required Vector3[][] ShapeVerts, ShapeNormals;
        public required Vector3[] Normals;
    }

    /// <summary>
    /// Lips do not part right up to the corners: what lies about a corner goes with it as the jaw drops. (Parted to the very end, a man's straight mouth was
    /// open there by a square slit, and one saw into the throat through it: a black dot at either end.) The upper lip follows its corners down in one bow
    /// from the middle, and the cheek beside a corner shares in it: flat all along and then steep the lip looked strained, and a crease ran out over the cheek.
    /// </summary>
    static void CloseCorners(HumanAsset asset, float[] P, float[] d)
    {
        static float Soft(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
        float middle = 0; var loop = asset.Landmarks["lipLoop"]; foreach (var v in loop) middle += P[v * 3] / loop.Length;
        var (start, list) = asset.Neighbours();
        foreach (var c in asset.Landmarks["mouthCorners"])
        {
            var at = new Vector3(P[c * 3], P[c * 3 + 1], P[c * 3 + 2]); float half = at.X - middle, was = MathF.Min(d[c * 3 + 1], -1e-5f);
            var goes = new Vector3(d[c * 3], d[c * 3 + 1], d[c * 3 + 2]) * Drop; var beside = new List<(int V, float W)>();
            for (int v = 0; v < P.Length / 3; v++)
            {
                var off = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) - at; float side = 1 + off.X / half; // (0 in the middle, 1 at the corner)
                if (side < 0 || side > 1.9f || MathF.Abs(off.Y) > 0.034f || off.Z < -0.034f) continue;
                // (What the jaw takes along is the lower lip and what is under it; the rest is above the line between the two.)
                float lower = Soft(d[v * 3 + 1] / was * 1.6f - 0.3f), beyond = 1 - Soft((side - 1) * MathF.Abs(half) / 0.020f), up = 1 - Soft((MathF.Abs(off.Y) - 0.004f) / 0.026f);
                float above = MathF.Pow(MathF.Min(side, 1), 2.2f) * beyond * up, under = 1 - Soft((off.Length() - 0.002f) / 0.017f), w = Mathf.Lerp(above, under, lower);
                for (int k = 0; k < 3; k++) d[v * 3 + k] = Mathf.Lerp(d[v * 3 + k], goes[k], w);
                float cheek = Soft((side - 0.94f) / 0.14f) * (1 - Soft((off.Length() - 0.010f) / 0.016f)); if (cheek > 0) beside.Add((v, cheek * 0.7f));
            }
            var step = new Vector3[beside.Count];
            for (int round = 0; round < 24; round++)
            {
                for (int i = 0; i < step.Length; i++)
                {
                    var (v, w) = beside[i]; int a = start[v], b = start[v + 1]; var sum = Vector3.Zero; for (int n = a; n < b; n++) { int u = list[n] * 3; sum += new Vector3(d[u], d[u + 1], d[u + 2]); }
                    step[i] = (sum / (b - a) - new Vector3(d[v * 3], d[v * 3 + 1], d[v * 3 + 2])) * w;
                }
                for (int i = 0; i < step.Length; i++) { int v = beside[i].V * 3; d[v] += step[i].X; d[v + 1] += step[i].Y; d[v + 2] += step[i].Z; }
            }
        }
    }
    /// <summary>
    /// The line between the lips ends softly in the cheek: past the red it went on for some millimetres as a dark thread. Only how the skin there is shaded; the lips keep
    /// their own line.
    /// </summary>
    static void SoftCorners(HumanAsset asset, float[] P, float[] N)
    {
        static float Soft(float x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
        float middle = 0; var loop = asset.Landmarks["lipLoop"]; foreach (var v in loop) middle += P[v * 3] / loop.Length;
        var (start, list) = asset.Neighbours(); var skin = asset.FaceSkin(); var inside = new HashSet<int>(); foreach (var v in asset.Landmarks["mouthInterior"]) inside.Add(v);
        foreach (var c in asset.Landmarks["mouthCorners"])
        {
            var at = new Vector3(P[c * 3], P[c * 3 + 1], P[c * 3 + 2]); float half = at.X - middle; var near = new List<(int V, float W)>();
            for (int v = 0; v < P.Length / 3; v++)
            {
                if (inside.Contains(v) || skin[v] <= 0 && v != c) continue;
                var off = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) - at; float far = off.Length(); if (far > 0.014f) continue;
                float w = Soft((1 + off.X / half - 0.82f) / 0.16f) * (1 - Soft((far - 0.006f) / 0.008f)); if (w > 0) near.Add((v, w * 0.8f));
            }
            var step = new Vector3[near.Count];
            for (int round = 0; round < 16; round++)
            {
                for (int i = 0; i < step.Length; i++)
                {
                    var (v, w) = near[i]; var own = new Vector3(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]); var sum = Vector3.Zero;
                    for (int n = start[v]; n < start[v + 1]; n++) { int u = list[n]; if (!inside.Contains(u) && (skin[u] > 0 || u == c)) sum += new Vector3(N[u * 3], N[u * 3 + 1], N[u * 3 + 2]); }
                    step[i] = sum.LengthSquared() < 1e-6f ? own : own.Lerp(sum.Normalized(), w).Normalized();
                }
                for (int i = 0; i < step.Length; i++) { int v = near[i].V * 3; (N[v], N[v + 1], N[v + 2]) = (step[i].X, step[i].Y, step[i].Z); }
            }
        }
    }
    /// <summary>How far the corners of the mouth go of what the jaw alone would take them.</summary>
    const float Drop = 0.7f;

    /// <summary>The blend shapes' arrays, each on its own core (pure: safe on any thread).</summary>
    public static Prepared Prepare(ShapedPerson person)
    {
        using var lap = Prof.Lap("body: shapes");
        var m = person.Human;
        var asset = m.Asset;
        int n = asset.Remap.Length;
        var remap = asset.Remap;
        var P = m.Positions; var N = m.Normals;
        var normals = new Vector3[n];
        N = (float[])N.Clone(); SoftCorners(asset, P, N);
        for (int r = 0; r < n; r++) { int v = remap[r]; normals[r] = new Vector3(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]); }
        int faces = HumanMorph.MoveNames.Length, total = faces + HandShapes.Length;
        var sv = new Vector3[total][]; var sn = new Vector3[total][];
        var deltas = new float[faces][];
        var plainReady = new Lazy<float[]>(() => HumanMorph.WeldedNormals(asset, P));
        System.Threading.Tasks.Parallel.For(0, total, i =>
        {
            float[] d, dn;
            if (i < faces)
            {
                var move = (HumanMove)i;
                bool blink = move == HumanMove.Blink;
                d = blink ? Sculpt.Blink(person) : move is HumanMove.Smile or HumanMove.Grin ? Sculpt.Smile(person, move == HumanMove.Grin) : HumanMorph.MoveDeltas(move, asset, m.Weights);
                if (!blink) for (int k = 0; k < d.Length; k++) d[k] *= person.Gain[k / 3];
                if (move == HumanMove.Jaw) CloseCorners(asset, P, d);
                deltas[i] = d;
                var moved = new float[P.Length];
                for (int k = 0; k < moved.Length; k++) moved[k] = P[k] + d[k];
                dn = HumanMorph.MoveNormals(m, move, d, moved); if (!blink) SoftCorners(asset, P, dn);
                var a = new Vector3[n]; var b = new Vector3[n];
                for (int r = 0; r < n; r++)
                {
                    int v = remap[r];
                    a[r] = new Vector3(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
                    b[r] = new Vector3(dn[v * 3], dn[v * 3 + 1], dn[v * 3 + 2]);
                }
                sv[i] = a; sn[i] = b;
                return;
            }
            // The hand shapes (hand-{open,flat,grip}{L,R}), baked the same for everyone; the normals' change
            // is taken between plain normals of the moved and the rest hand (handMorph in human.ts).
            var name = HandShapes[i - faces];
            d = HumanMorph.HandDeltas(asset, name[..^1], name[^1..]);
            for (int k = 0; k < d.Length; k++) d[k] *= person.Gain[k / 3];
            if (name[..^1] == "flat") HumanMorph.Straighten(person, d, name[^1..] == "L" ? 1 : -1);
            var movedH = new float[P.Length];
            for (int k = 0; k < movedH.Length; k++) movedH[k] = P[k] + d[k];
            var hn = HumanMorph.WeldedNormals(asset, movedH);
            var flat = plainReady.Value;
            var av = new Vector3[n]; var an = new Vector3[n];
            for (int r = 0; r < n; r++)
            {
                int v = remap[r];
                av[r] = new Vector3(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
                var dv = new Vector3(hn[v * 3] - flat[v * 3], hn[v * 3 + 1] - flat[v * 3 + 1], hn[v * 3 + 2] - flat[v * 3 + 2]);
                an[r] = (normals[r] + dv).Normalized();
            }
            sv[i] = av; sn[i] = an;
        });
        var moves = new Dictionary<HumanMove, float[]>();
        for (int i = 0; i < faces; i++) moves[(HumanMove)i] = deltas[i];
        return new Prepared { Moves = moves, ShapeVerts = sv, ShapeNormals = sn, Normals = normals };
    }

    /// <summary>
    /// The body mesh. <paramref name="keepTriangle"/> (per render triangle) drops skin hidden under cloth;
    /// <paramref name="colors"/> is the painted skin per welded vertex, as inks on the skin palette.
    /// </summary>
    public static ArrayMesh Build(ShapedPerson person, PaintInk[] colors, Func<int, bool>? keepTriangle, out Dictionary<HumanMove, float[]> moves, Prepared? prep = null)
    {
        prep ??= Prepare(person);
        var m = person.Human;
        var asset = m.Asset;
        int n = asset.Remap.Length;
        var remap = asset.Remap;
        var verts = new Vector3[n];
        var uvs = new Vector2[n];
        var cols = new float[n * 4];
        var inks = new float[n * 4];
        var bones = new int[n * 4];
        var weights = new float[n * 4];
        var P = m.Positions;
        for (int r = 0; r < n; r++)
        {
            int v = remap[r];
            verts[r] = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            uvs[r] = new Vector2(asset.Uvs[r * 2], 1 - asset.Uvs[r * 2 + 1]);
            colors[v].Pack(cols, inks, r);
            for (int k = 0; k < 4; k++)
            {
                bones[r * 4 + k] = asset.SkinIndex[v * 4 + k];
                weights[r * 4 + k] = asset.SkinWeight[v * 4 + k] / 255f;
            }
            HalfJoints.Share(bones, weights, r * 4);
        }
        var index = new List<int>(asset.Index.Length);
        for (int t = 0; t < asset.Index.Length; t += 3)
        {
            if (keepTriangle is not null && !keepTriangle(t / 3)) continue;
            // (three.js winds counter-clockwise for the front; Godot's front faces are clockwise.)
            index.Add(asset.Index[t]); index.Add(asset.Index[t + 2]); index.Add(asset.Index[t + 1]);
        }
        using var lap = Prof.Lap("body: upload");
        // (The rest's fourth value carries how much a point is the face: the painting is laid there.)
        var rest = RestOf(verts);
        var faceSkin = asset.FaceSkin();
        for (int r = 0; r < n; r++) rest[r * 4 + 3] = verts[r].Z > person.EyeL.Z - 0.07f ? faceSkin[remap[r]] : 0;
        var data = FigureMesh.From(verts, prep.Normals, ToColors(cols), uvs, null, bones, weights, index.ToArray(), rest, inks);
        int faces = HumanMorph.MoveNames.Length;
        for (int i = 0; i < prep.ShapeVerts.Length; i++)
            data.AddShape(i < faces ? HumanMorph.MoveNames[i] : "hand-" + HandShapes[i - faces], prep.ShapeVerts[i], prep.ShapeNormals[i]);
        moves = prep.Moves;
        return data.Make(keep: true);
    }

    /// <summary>The surface format flag for the rest position carried in CUSTOM0 (RGBA float).</summary>
    public static readonly Mesh.ArrayFormat RestFormat = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);

    /// <summary>The surface format flag for the palette weights carried in CUSTOM1 (RGBA float; <see cref="PaintInk"/>).</summary>
    public static readonly Mesh.ArrayFormat InkFormat = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift);

    static Color[] ToColors(float[] c)
    {
        var output = new Color[c.Length / 4];
        for (int i = 0; i < output.Length; i++) output[i] = new Color(c[i * 4], c[i * 4 + 1], c[i * 4 + 2], c[i * 4 + 3]);
        return output;
    }

    /// <summary>Inks as a mesh's colours and CUSTOM1 weights.</summary>
    public static (Color[] Colors, float[] Weights) Pack(PaintInk[] inks)
    {
        var c = new float[inks.Length * 4]; var w = new float[inks.Length * 4];
        for (int i = 0; i < inks.Length; i++) inks[i].Pack(c, w, i);
        return (ToColors(c), w);
    }

    /// <summary>The rest positions as a CUSTOM0 stream: the shaders draw pores, weave and grain from them, so the pattern rides the skin.</summary>
    public static float[] RestOf(Vector3[] verts)
    {
        var c = new float[verts.Length * 4];
        for (int i = 0; i < verts.Length; i++) { c[i * 4] = verts[i].X; c[i * 4 + 1] = verts[i].Y; c[i * 4 + 2] = verts[i].Z; c[i * 4 + 3] = 1; }
        return c;
    }

    /// <summary>The baked hand shapes, as blend shapes after the face moves.</summary>
    public static readonly string[] HandShapes = ["openL", "flatL", "gripL", "openR", "flatR", "gripR"];

    /// <summary>A plain skinned mesh in body space: every vertex given its four bones and weights.</summary>
    public static ArrayMesh Skinned(Vector3[] verts, Vector3[] normals, Color[]? colors, int[] index, int[] bones, float[] weights, Vector2[]? uvs = null,
        Godot.Collections.Array<Godot.Collections.Array>? shapes = null, string[]? shapeNames = null, float[]? tangents = null, float[]? inks = null, (float Error, int[] Index)[]? lods = null, float[]? lodSizes = null, bool noShade = false)
    {
        var data = FigureMesh.From(verts, normals, colors, uvs, tangents, bones, weights, index, null, inks);
        if (lods is not null && !FigureMesh.NoLods) { data.Lods = lods; if (lodSizes is not null) data.Sizes = lodSizes; }
        data.NoShade = noShade;
        // (The shapes are the caller's, made for this mesh: freed once read.)
        if (shapes is not null)
        {
            for (int i = 0; i < shapes.Count; i++)
            {
                data.AddShape(shapeNames![i], shapes[i][(int)Mesh.ArrayType.Vertex].AsVector3Array(), shapes[i][(int)Mesh.ArrayType.Normal].AsVector3Array());
                shapes[i].Dispose();
            }
            ((Godot.Collections.Array)shapes).Dispose();
        }
        return data.Make(keep: true);
    }

    /// <summary>
    /// Frees a surface's Godot arrays once the mesh holds its copy. Left to the finalizer, each figure's
    /// native copies of its vertex streams outlived the build until the next full collection.
    /// </summary>
    public static void Release(Godot.Collections.Array arrays, Godot.Collections.Array<Godot.Collections.Array>? shapes, List<Godot.Collections.Array>? made)
    {
        arrays.Dispose();
        if (shapes is not null)
        {
            if (made is null) foreach (var shape in shapes) shape.Dispose();
            ((Godot.Collections.Array)shapes).Dispose();
        }
        if (made is not null) foreach (var shape in made) shape.Dispose();
    }
}

/// <summary>
/// The arrays a figure's one-surface meshes were made from, for a live morph: it copies a mesh with two
/// more blend shapes, and read back from the renderer the arrays cost seconds on a worker (a GPU read
/// that waits on the render thread). A build in a <see cref="Keeping"/> scope (the creator's one figure)
/// keeps them as they are; one in a <see cref="Packing"/> scope (the residents) keeps them packed
/// (<see cref="PackedMesh"/>), a small fraction of the size and tens of milliseconds to open.
/// </summary>
public static class MeshSource
{
    enum Keep { No, Whole, Packed }
    // (Flows into the tasks a build starts: its meshes are made side by side.)
    static readonly System.Threading.AsyncLocal<Keep> _now = new();
    static Keep _keep { get => _now.Value; set => _now.Value = value; }
    const string Meta = "hearth_source";
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ArrayMesh, PackedMesh> _packed = new();

    public readonly struct Scope : IDisposable
    {
        readonly int _was;
        internal Scope(int was) { _was = was; }
        public void Dispose() => _keep = (Keep)_was;
    }

    static Scope Open(Keep how)
    {
        var scope = new Scope((int)_keep);
        _keep = how;
        return scope;
    }

    /// <summary>Keep the arrays of meshes made on this thread until the scope ends.</summary>
    public static Scope Keeping() => Open(Keep.Whole);

    /// <summary>Keep the arrays of meshes made on this thread packed, until the scope ends.</summary>
    public static Scope Packing() => Open(Keep.Packed);

    /// <summary>Keep nothing for a while, whatever is asked round this.</summary>
    public static Scope Plain() => Open(Keep.No);
    public static bool IsPacking => _keep == Keep.Packed;

    /// <summary>Takes note of what a new mesh was made from, as the scope asks.</summary>
    public static void Note(ArrayMesh mesh, FigureMesh from)
    {
        if (_keep == Keep.Packed)
        {
            using var lap = Prof.Lap("pack");
            _packed.AddOrUpdate(mesh, new PackedMesh(from));
        }
        if (_keep != Keep.Whole) return;
        var (arrays, shapes) = from.Plain();
        mesh.SetMeta(Meta, new Godot.Collections.Array { arrays, shapes });
    }

    /// <summary>The kept arrays and blend shapes of a one-surface mesh, or null (see <see cref="PackedOf"/>).</summary>
    public static (Godot.Collections.Array Arrays, Godot.Collections.Array Shapes)? Of(ArrayMesh mesh)
    {
        if (mesh.GetSurfaceCount() != 1 || !mesh.HasMeta(Meta)) return null;
        var pair = mesh.GetMeta(Meta).AsGodotArray();
        return (pair[0].AsGodotArray(), pair[1].AsGodotArray());
    }

    /// <summary>Lay a mesh's packed arrays with it (the figure cache read both).</summary>
    public static void Lay(ArrayMesh mesh, PackedMesh packed) => _packed.AddOrUpdate(mesh, packed);

    /// <summary>What is packed with a mesh, whether or not its surface is made yet.</summary>
    public static PackedMesh? LaidWith(ArrayMesh mesh) => _packed.TryGetValue(mesh, out var p) ? p : null;

    /// <summary>The packed arrays of a mesh, or null (read it back from the renderer).</summary>
    public static PackedMesh? PackedOf(ArrayMesh mesh) => mesh.GetSurfaceCount() == 1 && _packed.TryGetValue(mesh, out var p) ? p : null;
}

/// <summary>A one-surface mesh's arrays and blend shapes, packed (<see cref="StreamPack"/>).</summary>
public sealed class PackedMesh
{
    // (Positions to 16 bits; directions, weights and colours to about a thousandth of their range.)
    const int Fine = 65535, Coarse = 1023;
    static readonly (Mesh.ArrayType Type, int Stride, int Levels)[] Streams =
    [
        (Mesh.ArrayType.Vertex, 3, Fine), (Mesh.ArrayType.Normal, 3, Coarse), (Mesh.ArrayType.Tangent, 4, Coarse), (Mesh.ArrayType.Color, 4, Coarse),
        (Mesh.ArrayType.TexUV, 2, Fine), (Mesh.ArrayType.Custom0, 4, Fine), (Mesh.ArrayType.Custom1, 4, Coarse),
        (Mesh.ArrayType.Bones, 4, 0), (Mesh.ArrayType.Weights, 4, Coarse), (Mesh.ArrayType.Index, 3, 0),
    ];

    readonly StreamPack.Packed?[] _streams = new StreamPack.Packed?[Streams.Length];
    readonly (StreamPack.Packed Offsets, StreamPack.Packed Normals)[] _shapes;
    /// <summary>The rest positions are the mesh's own (every piece but the body, whose fourth value is the face).</summary>
    readonly bool _restIsVertex;

    /// <summary>Bytes held.</summary>
    public int Size { get; private set; }

    StreamPack.Packed? _follows;
    Vector3[]? _points;

    /// <summary>
    /// For clothes, hair and lashes, once the figure is built: the body point each vertex follows in a
    /// morph (<see cref="LiveShape"/>), found now on the builder's thread and packed with the rest.
    /// </summary>
    public void Bind(LiveShape.Nearest body)
    {
        if (_points is not { } points) return;
        _points = null;
        _follows = StreamPack.Ints(body.All(points), 1);
        Size += _follows.Size;
    }

    /// <summary>Lets go of what <see cref="Bind"/> needs, for a mesh that is not bound (the body).</summary>
    public void Settle() => _points = null;

    /// <summary>The body point each vertex follows, or null if it was not bound.</summary>
    public int[]? Follows() => _follows is { } f ? StreamPack.Ints(f) : null;

    static ReadOnlySpan<float> F<T>(T[] a) where T : struct => MemoryMarshal.Cast<T, float>(a);

    public PackedMesh(FigureMesh from)
    {
        int count = from.Verts.Length;
        var floats = new float[Streams.Length][]; var ints = new int[Streams.Length][];
        floats[0] = F(from.Verts).ToArray();
        floats[1] = F(from.Normals).ToArray();
        floats[2] = from.Tangents!;
        if (from.Colors is { } colors)
        {
            var c = floats[3] = new float[count * 4];
            for (int i = 0; i < count; i++) for (int k = 0; k < 4; k++) c[i * 4 + k] = ((colors[i] >> k * 8 & 255) + 0.25f) / 255f;
        }
        if (from.Uvs is { } uvs) floats[4] = F(uvs).ToArray();
        _restIsVertex = from.Rest is null && from.RestW is null;
        if (!_restIsVertex)
        {
            floats[5] = BodyMesh.RestOf(from.Rest ?? from.Verts);
            if (from.RestW is { } w) for (int i = 0; i < count; i++) floats[5][i * 4 + 3] = w[i];
        }
        floats[6] = from.Inks!;
        ints[7] = Array.ConvertAll(from.Bones, b => (int)b);
        floats[8] = Array.ConvertAll(from.Weights, w => (w + 0.25f) / 65535f);
        ints[9] = from.Index;
        _points = from.Verts;
        var made = new (float[] Offsets, float[] Normals)[from.Shapes.Length];
        for (int i = 0; i < made.Length; i++) { var (o, n) = from.Whole(i); made[i] = (F(o).ToArray(), F(n).ToArray()); }
        _shapes = new (StreamPack.Packed, StreamPack.Packed)[made.Length];
        var own = floats[1];
        Parallel.For(0, Streams.Length + made.Length, i =>
        {
            if (i >= Streams.Length)
            {
                // (A shape's normals are mostly the mesh's own: only where they differ is kept.)
                var (o, n) = made[i - Streams.Length];
                for (int k = 0; k < n.Length; k++) n[k] -= own[k];
                _shapes[i - Streams.Length] = (StreamPack.Floats(o, 3), StreamPack.Floats(n, 3, 2047));
            }
            else if (ints[i] is { } whole) _streams[i] = StreamPack.Ints(whole, Streams[i].Stride);
            // (The normals are in the shapes' loop too: read only.)
            else if (floats[i] is { } f) _streams[i] = StreamPack.Floats(f, Streams[i].Stride, Streams[i].Levels);
        });
        foreach (var p in _streams) Size += p?.Size ?? 0;
        foreach (var (o, n) in _shapes) Size += o.Size + n.Size;
    }

    /// <summary>The arrays and blend shapes again, as Godot takes them (any thread).</summary>
    public (Godot.Collections.Array Arrays, Godot.Collections.Array Shapes) Open()
    {
        var output = new object?[Streams.Length];
        var shapes = new (Vector3[] Offsets, Vector3[] Normals)[_shapes.Length];
        Parallel.For(0, Streams.Length + shapes.Length, i =>
        {
            if (i >= Streams.Length) { shapes[i - Streams.Length] = (Take<Vector3>(_shapes[i - Streams.Length].Offsets), Take<Vector3>(_shapes[i - Streams.Length].Normals)); return; }
            if (_streams[i] is not { } p) return;
            output[i] = Streams[i].Type switch
            {
                Mesh.ArrayType.Vertex or Mesh.ArrayType.Normal => Take<Vector3>(p),
                Mesh.ArrayType.TexUV => Take<Vector2>(p),
                Mesh.ArrayType.Color => Take<Color>(p),
                Mesh.ArrayType.Bones or Mesh.ArrayType.Index => StreamPack.Ints(p),
                _ => StreamPack.Floats(p),
            };
        });
        var verts = (Vector3[])output[0]!; var own = (Vector3[])output[1]!;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        for (int i = 0; i < Streams.Length; i++)
            switch (output[i])
            {
                case Vector3[] a: arrays[(int)Streams[i].Type] = a; break;
                case Vector2[] a: arrays[(int)Streams[i].Type] = a; break;
                case Color[] a: arrays[(int)Streams[i].Type] = a; break;
                case int[] a: arrays[(int)Streams[i].Type] = a; break;
                case float[] a: arrays[(int)Streams[i].Type] = a; break;
            }
        if (_restIsVertex) arrays[(int)Mesh.ArrayType.Custom0] = BodyMesh.RestOf(verts);
        var all = new Godot.Collections.Array();
        foreach (var (o, n) in shapes)
        {
            for (int v = 0; v < n.Length; v++) n[v] += own[v];
            var shape = new Godot.Collections.Array();
            shape.Resize((int)Mesh.ArrayType.Max);
            shape[(int)Mesh.ArrayType.Vertex] = o;
            shape[(int)Mesh.ArrayType.Normal] = n;
            all.Add(shape);
        }
        return (arrays, all);
    }

    static T[] Take<T>(StreamPack.Packed p) where T : struct
    {
        var f = StreamPack.Floats(p);
        return MemoryMarshal.Cast<float, T>(f).ToArray();
    }
}
