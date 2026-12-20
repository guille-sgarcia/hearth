using System;
using System.Collections.Generic;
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
                d = HumanMorph.MoveDeltas(move, asset, m.Weights);
                for (int k = 0; k < d.Length; k++) d[k] *= person.Gain[k / 3];
                deltas[i] = d;
                var moved = new float[P.Length];
                for (int k = 0; k < moved.Length; k++) moved[k] = P[k] + d[k];
                dn = HumanMorph.MoveNormals(m, move, d, moved);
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
        }
        var index = new List<int>(asset.Index.Length);
        for (int t = 0; t < asset.Index.Length; t += 3)
        {
            if (keepTriangle is not null && !keepTriangle(t / 3)) continue;
            // (three.js winds counter-clockwise for the front; Godot's front faces are clockwise.)
            index.Add(asset.Index[t]); index.Add(asset.Index[t + 2]); index.Add(asset.Index[t + 1]);
        }
        using var lap = Prof.Lap("body: upload");
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = prep.Normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = ToColors(cols);
        arrays[(int)Mesh.ArrayType.Custom1] = inks;
        arrays[(int)Mesh.ArrayType.Bones] = bones;
        arrays[(int)Mesh.ArrayType.Weights] = weights;
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        // (The rest's fourth value carries how much a point is the face: the painting is laid there.)
        var rest = RestOf(verts);
        var faceSkin = asset.FaceSkin();
        for (int r = 0; r < n; r++) rest[r * 4 + 3] = verts[r].Z > person.EyeL.Z - 0.07f ? faceSkin[remap[r]] : 0;
        arrays[(int)Mesh.ArrayType.Custom0] = rest;

        var mesh = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Relative };
        var shapes = new Godot.Collections.Array<Godot.Collections.Array>();
        var made = new List<Godot.Collections.Array>();
        int faces = HumanMorph.MoveNames.Length;
        for (int i = 0; i < prep.ShapeVerts.Length; i++)
        {
            var shape = new Godot.Collections.Array();
            made.Add(shape);
            shape.Resize((int)Mesh.ArrayType.Max);
            shape[(int)Mesh.ArrayType.Vertex] = prep.ShapeVerts[i];
            shape[(int)Mesh.ArrayType.Normal] = prep.ShapeNormals[i];
            shapes.Add(shape);
            mesh.AddBlendShape(i < faces ? HumanMorph.MoveNames[i] : "hand-" + HandShapes[i - faces]);
        }
        moves = prep.Moves;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, shapes, null, RestFormat | InkFormat);
        // The mesh has its own copy now: unless a creator build keeps them, free the native arrays at once
        // rather than at the next full GC.
        if (!MeshSource.Note(mesh, arrays, shapes)) Release(arrays, shapes, made);
        return mesh;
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
        Godot.Collections.Array<Godot.Collections.Array>? shapes = null, string[]? shapeNames = null, float[]? tangents = null, float[]? inks = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        if (colors is not null) arrays[(int)Mesh.ArrayType.Color] = colors;
        if (uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        if (tangents is not null) arrays[(int)Mesh.ArrayType.Tangent] = tangents;
        arrays[(int)Mesh.ArrayType.Bones] = bones;
        arrays[(int)Mesh.ArrayType.Weights] = weights;
        arrays[(int)Mesh.ArrayType.Index] = index;
        arrays[(int)Mesh.ArrayType.Custom0] = RestOf(verts);
        if (inks is not null) arrays[(int)Mesh.ArrayType.Custom1] = inks;
        var mesh = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Relative };
        if (shapeNames is not null) foreach (var s in shapeNames) mesh.AddBlendShape(s);
        shapes ??= new Godot.Collections.Array<Godot.Collections.Array>();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, shapes, null, inks is null ? RestFormat : RestFormat | InkFormat);
        // (The shapes are the caller's, made for this mesh: freed with the arrays unless kept.)
        if (!MeshSource.Note(mesh, arrays, shapes)) Release(arrays, shapes, null);
        return mesh;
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
/// The arrays a figure's one-surface meshes were made from, kept beside them while a build runs in a
/// <see cref="Keeping"/> scope (the creator's figures). A live morph copies a mesh with two more blend
/// shapes; read back from the renderer, its arrays cost seconds on a worker (a GPU read that waits on
/// the render thread), kept they cost nothing. Play's figures do not keep them (memory).
/// </summary>
public static class MeshSource
{
    [ThreadStatic] static bool _keep;
    const string Meta = "hearth_source";

    public readonly struct Scope : IDisposable
    {
        readonly bool _was;
        public Scope(bool was) { _was = was; }
        public void Dispose() => _keep = _was;
    }

    /// <summary>Keep the arrays of meshes made on this thread until the scope ends.</summary>
    public static Scope Keeping()
    {
        var scope = new Scope(_keep);
        _keep = true;
        return scope;
    }

    /// <summary>Keeps the arrays on the mesh when in a <see cref="Keeping"/> scope; true if it kept them.</summary>
    public static bool Note(ArrayMesh mesh, Godot.Collections.Array arrays, Godot.Collections.Array<Godot.Collections.Array> shapes)
    {
        if (!_keep) return false;
        mesh.SetMeta(Meta, new Godot.Collections.Array { arrays, shapes });
        return true;
    }

    /// <summary>The kept arrays and blend shapes of a one-surface mesh, or null (read it back from the renderer).</summary>
    public static (Godot.Collections.Array Arrays, Godot.Collections.Array Shapes)? Of(ArrayMesh mesh)
    {
        if (mesh.GetSurfaceCount() != 1 || !mesh.HasMeta(Meta)) return null;
        var pair = mesh.GetMeta(Meta).AsGodotArray();
        return (pair[0].AsGodotArray(), pair[1].AsGodotArray());
    }
}
