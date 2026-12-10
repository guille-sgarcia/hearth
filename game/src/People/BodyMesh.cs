using System;
using System.Collections.Generic;
using Godot;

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

    /// <summary>
    /// The body mesh. <paramref name="keep"/> (per render triangle) drops skin hidden under cloth;
    /// <paramref name="colors"/> is the painted skin per welded vertex.
    /// </summary>
    public static ArrayMesh Build(ShapedPerson person, Color[] colors, Func<int, bool>? keepTriangle, out Dictionary<HumanMove, float[]> moves)
    {
        var m = person.Human;
        var asset = m.Asset;
        int n = asset.Remap.Length;
        var remap = asset.Remap;
        var verts = new Vector3[n];
        var normals = new Vector3[n];
        var uvs = new Vector2[n];
        var cols = new Color[n];
        var bones = new int[n * 4];
        var weights = new float[n * 4];
        var P = m.Positions; var N = m.Normals;
        for (int r = 0; r < n; r++)
        {
            int v = remap[r];
            verts[r] = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            normals[r] = new Vector3(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]);
            uvs[r] = new Vector2(asset.Uvs[r * 2], 1 - asset.Uvs[r * 2 + 1]);
            cols[r] = colors[v];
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
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.Bones] = bones;
        arrays[(int)Mesh.ArrayType.Weights] = weights;
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = RestOf(verts);

        var mesh = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Relative };
        var shapes = new Godot.Collections.Array<Godot.Collections.Array>();
        moves = new Dictionary<HumanMove, float[]>();
        for (int i = 0; i < HumanMorph.MoveNames.Length; i++)
        {
            var move = (HumanMove)i;
            var d = HumanMorph.MoveDeltas(move, asset, m.Weights);
            for (int k = 0; k < d.Length; k++) d[k] *= person.Gain[k / 3];
            moves[move] = d;
            var moved = new float[P.Length];
            for (int k = 0; k < moved.Length; k++) moved[k] = P[k] + d[k];
            var mn = HumanMorph.MoveNormals(m, move, d, moved);
            var sv = new Vector3[n];
            var sn = new Vector3[n];
            for (int r = 0; r < n; r++)
            {
                int v = remap[r];
                sv[r] = new Vector3(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
                sn[r] = new Vector3(mn[v * 3], mn[v * 3 + 1], mn[v * 3 + 2]);
            }
            var shape = new Godot.Collections.Array();
            shape.Resize((int)Mesh.ArrayType.Max);
            shape[(int)Mesh.ArrayType.Vertex] = sv;
            shape[(int)Mesh.ArrayType.Normal] = sn;
            shapes.Add(shape);
            mesh.AddBlendShape(HumanMorph.MoveNames[i]);
        }
        // The hand shapes (hand-{open,flat,grip}{L,R}), baked the same for everyone; the normals' change
        // is taken between plain normals of the moved and the rest hand (handMorph in human.ts).
        var plain = HumanMorph.WeldedNormals(asset, P);
        foreach (var shapeName in HandShapes)
        {
            var d = HumanMorph.HandDeltas(asset, shapeName[..^1], shapeName[^1..]);
            var moved = new float[P.Length];
            for (int k = 0; k < moved.Length; k++) moved[k] = P[k] + d[k];
            var hn = HumanMorph.WeldedNormals(asset, moved);
            var sv = new Vector3[n];
            var sn = new Vector3[n];
            for (int r = 0; r < n; r++)
            {
                int v = remap[r];
                sv[r] = new Vector3(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
                var dn = new Vector3(hn[v * 3] - plain[v * 3], hn[v * 3 + 1] - plain[v * 3 + 1], hn[v * 3 + 2] - plain[v * 3 + 2]);
                sn[r] = (normals[r] + dn).Normalized();
            }
            var shape = new Godot.Collections.Array();
            shape.Resize((int)Mesh.ArrayType.Max);
            shape[(int)Mesh.ArrayType.Vertex] = sv;
            shape[(int)Mesh.ArrayType.Normal] = sn;
            shapes.Add(shape);
            mesh.AddBlendShape("hand-" + shapeName);
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, shapes, null, RestFormat);
        return mesh;
    }

    /// <summary>The surface format flag for the rest position carried in CUSTOM0 (RGBA float).</summary>
    public static readonly Mesh.ArrayFormat RestFormat = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);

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
        Godot.Collections.Array<Godot.Collections.Array>? shapes = null, string[]? shapeNames = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        if (colors is not null) arrays[(int)Mesh.ArrayType.Color] = colors;
        if (uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Bones] = bones;
        arrays[(int)Mesh.ArrayType.Weights] = weights;
        arrays[(int)Mesh.ArrayType.Index] = index;
        arrays[(int)Mesh.ArrayType.Custom0] = RestOf(verts);
        var mesh = new ArrayMesh { BlendShapeMode = Mesh.BlendShapeMode.Relative };
        if (shapeNames is not null) foreach (var s in shapeNames) mesh.AddBlendShape(s);
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, shapes ?? new Godot.Collections.Array<Godot.Collections.Array>(), null, RestFormat);
        return mesh;
    }
}
