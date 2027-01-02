using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.View;

namespace Hearth.View;

/// <summary>
/// Puts the hard edges back on the lane file's meshes (<see cref="Creases"/>) as the lane loads. Without it every
/// wall, sill, slab and roof was lit as one swollen shape, and read as metal.
/// </summary>
public static class CrispMeshes
{
    static readonly Dictionary<ulong, Mesh> Made = new();

    /// <summary>Faces of walls and roofs meet at an edge however little they turn; turned legs and pots stay round.</summary>
    static float Angle(LaneMaterials.Surface surface) => surface switch
    {
        LaneMaterials.Surface.Roof or LaneMaterials.Surface.Siding or LaneMaterials.Surface.Plaster => 14f,
        _ => 46f,
    };

    /// <summary>Whether a surface is one whose edges matter (leaves are soft clumps, and stay so).</summary>
    static bool Wants(LaneMaterials.Surface surface) => surface is not LaneMaterials.Surface.Foliage;

    public static void Fix(MeshInstance3D node)
    {
        if (node.Mesh is not ArrayMesh mesh || node.Skin != null) return;
        // (A kit model standing in for a piece of the file has its edges as it was made, and its copy for afar too.)
        if (Hearth.Build.HomeCopies.IsCopy(node) || !node.VisibilityParent.IsEmpty) return;
        var id = mesh.GetInstanceId();
        if (Made.TryGetValue(id, out var known)) { node.Mesh = known; return; }
        var count = mesh.GetSurfaceCount();
        var arrays = new Godot.Collections.Array[count];
        var changed = false;
        for (var i = 0; i < count; i++)
        {
            arrays[i] = mesh.SurfaceGetArrays(i);
            if (mesh.SurfaceGetPrimitiveType(i) != Mesh.PrimitiveType.Triangles) return;
            var surface = LaneMaterials.Classify(mesh.SurfaceGetMaterial(i)?.ResourceName ?? "");
            if (Wants(surface) && Split(arrays[i], Angle(surface)) is { } better) { arrays[i] = better; changed = true; }
        }
        if (!changed) { Made[id] = mesh; return; }
        var made = new ArrayMesh { ResourceName = mesh.ResourceName };
        for (var i = 0; i < count; i++)
        {
            made.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays[i]);
            made.SurfaceSetMaterial(i, mesh.SurfaceGetMaterial(i));
            made.SurfaceSetName(i, mesh.SurfaceGetName(i));
        }
        Made[id] = made;
        node.Mesh = made;
    }

    static Godot.Collections.Array? Split(Godot.Collections.Array arrays, float angle)
    {
        var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        if (at.Length == 0 || normal.Length != at.Length) return null;
        if (index.Length == 0) index = Enumerable.Range(0, at.Length).ToArray();
        static System.Numerics.Vector3 N(Vector3 v) => new(v.X, v.Y, v.Z);
        if (Creases.Split(System.Array.ConvertAll(at, N), System.Array.ConvertAll(normal, N), index, angle) is not { } cut) return null;
        T[] Take<T>(T[] from, int each = 1)
        {
            var to = new T[cut.From.Length * each];
            for (var i = 0; i < cut.From.Length; i++) System.Array.Copy(from, cut.From[i] * each, to, i * each, each);
            return to;
        }
        var made = new Godot.Collections.Array();
        made.Resize((int)Mesh.ArrayType.Max);
        made[(int)Mesh.ArrayType.Vertex] = Take(at);
        made[(int)Mesh.ArrayType.Normal] = System.Array.ConvertAll(cut.Normal, (n) => new Vector3(n.X, n.Y, n.Z));
        made[(int)Mesh.ArrayType.Index] = cut.Index;
        if (arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array() is { Length: > 0 } uv) made[(int)Mesh.ArrayType.TexUV] = Take(uv);
        if (arrays[(int)Mesh.ArrayType.Color].AsColorArray() is { Length: > 0 } colour) made[(int)Mesh.ArrayType.Color] = Take(colour);
        if (arrays[(int)Mesh.ArrayType.Tangent].AsFloat32Array() is { Length: > 0 } tangent) made[(int)Mesh.ArrayType.Tangent] = Take(tangent, 4);
        return made;
    }
}
