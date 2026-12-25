using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Build;

/// <summary>
/// The lighter copies of the home set (<c>models/props/home</c>). A piece is authored in up to ten materials, each a
/// draw of its own, and another in every shadow map. One copy of it, made once for a model and finish, carries its
/// colours in its corners: it is drawn past <see cref="Far"/> metres, with fewer triangles the further off it is, and
/// it throws the near piece's shadow.
/// </summary>
public static class HomeCopies
{
    /// <summary>Metres from the camera at which the copy takes over.</summary>
    public const float Far = 12f;
    const float Margin = 0.6f;

    static readonly Dictionary<string, ArrayMesh?> Made = new();
    static StandardMaterial3D? _painted;

    static StandardMaterial3D Painted => _painted ??= new StandardMaterial3D { ResourceName = "home_copy", VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.7f };

    public static bool Has(string stem) => stem.StartsWith("home/");

    /// <summary>Give a placed piece (tinted already) its copy.</summary>
    public static void Add(Node3D node, string stem, string? finish)
    {
        var meshes = BuildKit.Meshes(node).Where((m) => m.Mesh != null).ToList();
        var key = $"{stem}|{finish}";
        if (!Made.TryGetValue(key, out var copy)) Made[key] = copy = Join(node, meshes);
        if (copy == null) return;
        foreach (var mesh in meshes)
        {
            mesh.VisibilityRangeEnd = Far;
            mesh.VisibilityRangeEndMargin = Margin;
            mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        node.AddChild(new MeshInstance3D { Name = "Far", Mesh = copy, VisibilityRangeBegin = Far, VisibilityRangeBeginMargin = Margin, LodBias = 0.35f });
        // (In full: a coarser one would throw its shadow on the piece itself.)
        node.AddChild(new MeshInstance3D { Name = "Shade", Mesh = copy, VisibilityRangeEnd = Far, VisibilityRangeEndMargin = Margin, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly, LodBias = 64 });
    }

    /// <summary>
    /// Every mesh under <paramref name="root"/> as one, in root's frame: the plain surfaces in one with their colours in the
    /// corners, a lit one (a lamp's shade) kept in its own material, glass left out.
    /// </summary>
    static ArrayMesh? Join(Node3D root, List<MeshInstance3D> meshes)
    {
        var plain = new Gathered();
        var lit = new Dictionary<Material, Gathered>();
        foreach (var mesh in meshes)
        {
            var at = Under(mesh, root);
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if ((mesh.GetSurfaceOverrideMaterial(i) ?? mesh.Mesh.SurfaceGetMaterial(i)) is not BaseMaterial3D material) continue;
                if (material.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) continue;
                var into = plain;
                if (material.EmissionEnabled && !lit.TryGetValue(material, out into!)) lit[material] = into = new Gathered();
                into.Add(mesh.Mesh.SurfaceGetArrays(i), at, material.AlbedoColor);
            }
        }
        var made = new List<(Gathered, Material)>();
        if (plain.Index.Count > 0) made.Add((plain, Painted));
        foreach (var (material, part) in lit) made.Add((part, material));
        return made.Count > 0 ? Lighter(made) : null;
    }

    public static Transform3D Under(Node3D mesh, Node3D root)
    {
        var at = Transform3D.Identity;
        for (Node? n = mesh; n != null && n != root; n = n.GetParent())
            if (n is Node3D n3) at = n3.Transform * at;
        return at;
    }

    /// <summary>The surfaces as one mesh, with coarser versions for further off.</summary>
    public static ArrayMesh Lighter(List<(Gathered Part, Material Material)> surfaces)
    {
        using var importer = new ImporterMesh();
        foreach (var (part, material) in surfaces) importer.AddSurface(Mesh.PrimitiveType.Triangles, part.Arrays(), null, null, material);
        importer.GenerateLods(60, 25, new Godot.Collections.Array());
        return importer.GetMesh();
    }

    /// <summary>Triangles gathered from several meshes.</summary>
    public sealed class Gathered
    {
        public readonly List<Vector3> At = new(), Normal = new();
        public readonly List<Color> Tint = new();
        public readonly List<int> Index = new();

        public void Add(Godot.Collections.Array arrays, Transform3D by, Color tint)
        {
            var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            var first = At.Count;
            var turn = by.Basis.Inverse().Transposed();
            for (var i = 0; i < at.Length; i++)
            {
                At.Add(by * at[i]);
                Normal.Add((turn * normal[i]).Normalized());
                Tint.Add(tint);
            }
            if (index.Length == 0) for (var i = 0; i < at.Length; i++) Index.Add(first + i);
            else foreach (var i in index) Index.Add(first + i);
        }

        public Godot.Collections.Array Arrays()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = At.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = Normal.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = Tint.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = Index.ToArray();
            return arrays;
        }
    }
}
