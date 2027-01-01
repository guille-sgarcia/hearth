using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// Keeps the number of distinct standard-material shaders down. Every combination of features a
/// <see cref="BaseMaterial3D"/> turns on (its cull mode and texture filter included) is its own shader,
/// and every shader is compiled into a set of pipelines per vertex format and pass, plus specialized
/// ones in the background. Pipelines cost driver memory and compile hitches on any GPU, and several
/// megabytes each on a software one. The lane, the kit, the shells and the props come from different
/// exporters with needless differences, so this evens them out:
/// <list type="bullet">
/// <item>The texture filter only matters with a texture: untextured materials take the default filter,
/// textured ones the anisotropic one.</item>
/// <item>Opaque single-sided materials become double-sided like the rest of the lane (most of it is
/// already), which looks the same on closed meshes.</item>
/// </list>
/// <see cref="Watch"/> applies it to every mesh that enters the tree.
/// </summary>
public static class MaterialVariants
{
    static readonly HashSet<ulong> Seen = new();

    /// <summary>Normalize every mesh that enters <paramref name="tree"/> from now on.</summary>
    public static void Watch(SceneTree tree) => tree.NodeAdded += (node) =>
    {
        if (node is MeshInstance3D mesh) Normalize(mesh);
    };

    /// <summary>Normalize this mesh's surface materials and overrides.</summary>
    public static void Normalize(MeshInstance3D mesh)
    {
        if (mesh.MaterialOverride is BaseMaterial3D over) Normalize(over);
        if (mesh.Mesh is not { } m) return;
        for (var i = 0; i < m.GetSurfaceCount(); i++)
        {
            if (m.SurfaceGetMaterial(i) is BaseMaterial3D own) Normalize(own);
            if (i < mesh.GetSurfaceOverrideMaterialCount() && mesh.GetSurfaceOverrideMaterial(i) is BaseMaterial3D set) Normalize(set);
        }
    }

    /// <summary>Normalize one material (once; call again with <paramref name="force"/> after changing it).</summary>
    public static void Normalize(BaseMaterial3D mat, bool force = false)
    {
        if (!Seen.Add(mat.GetInstanceId()) && !force) return;
        var filter = Textured(mat) ? BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic : BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps;
        var filtered = mat.TextureFilter is BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps or BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic && mat.TextureFilter != filter;
        var faces = mat.CullMode == BaseMaterial3D.CullModeEnum.Back && mat.Transparency == BaseMaterial3D.TransparencyEnum.Disabled && !mat.NoDepthTest;
        if (filtered || faces) Play.Preparing.Keep(mat);
        if (filtered) mat.TextureFilter = filter;
        if (faces) mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
    }

    static bool Textured(BaseMaterial3D m)
    {
        for (var i = 0; i < (int)BaseMaterial3D.TextureParam.Max; i++)
            if (m.GetTexture((BaseMaterial3D.TextureParam)i) != null) return true;
        return false;
    }
}
