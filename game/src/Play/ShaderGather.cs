using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Godot;

namespace Hearth.Play;

/// <summary>
/// Writes down the shaders the running game draws with, one material a file, so that an export can compile them ahead of time. Nearly all of
/// Hearth's materials are made in code, or changed after loading (<see cref="View.MaterialVariants"/>), and Godot's shader baker sees only
/// materials that are saved: without this it bakes the engine's own shaders and none of the lane's. The script step <c>gather FOLDER</c>
/// (<c>game/tools/gather-shaders.sh</c>) adds to the folder what stands in the scene at that moment.
/// <para>Beside each material (<c>.tres</c>) go the meshes it is drawn on, a triangle each for every layout of vertices (<c>.res</c>): what the
/// card must be told is made for a shader and a layout together, and <see cref="Preparing"/> has it made by loading them.</para>
/// <para>A file says how a surface is shaded, not what it looks like: colours and pictures are left out. One missing file is no fault in the
/// game: that shader is then compiled on the player's machine, as all of them were.</para>
/// </summary>
public static class ShaderGather
{
    /// <summary>Where the export takes them from.</summary>
    public const string Folder = "res://warm";

    /// <summary>Whether somebody gathers in this run (<c>--gathering</c>): only then are passing forms kept.</summary>
    static readonly bool Gathering = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--gathering") >= 0;
    static readonly Dictionary<string, (Material Bare, string Whose)> Passed = new();

    /// <summary>
    /// A form this material has only for a moment, before its settings change or another takes its place. It stands in no scene to be found, but a mesh that wears it
    /// has the engine translate its shader all the same. Call it just before the change.
    /// </summary>
    public static void Passing(Material material, string whose)
    {
        if (Gathering && Bare(material) is var (bare, key)) lock (Passed) Passed.TryAdd(key, (bare, whose));
    }

    /// <summary>Every material under <paramref name="root"/>, hidden ones too, into <paramref name="folder"/>; how many files are new.</summary>
    public static int Into(string folder, Node root)
    {
        DirAccess.MakeDirRecursiveAbsolute(folder);
        return Look(folder, root, null);
    }

    /// <summary>
    /// What stands in the scene and is not in <see cref="Folder"/>: made or changed since somebody last ran <c>game/tools/gather-shaders.sh</c>. Such a
    /// shader is compiled at every player's first start. Works in an exported game too; null when that has no such folder at all.
    /// </summary>
    public static List<string>? Missing(Node root)
    {
        if (ResourceLoader.ListDirectory(Folder).Length == 0) return null;
        var missing = new List<string>();
        Look(Folder, root, missing);
        return missing;
    }

    /// <param name="missing">Null: write what is not there yet. Else write nothing, and name it here.</param>
    static int Look(string folder, Node root, List<string>? missing)
    {
        // (An export keeps them in another form under the same name, which only the loader finds.)
        bool There(string path) => missing == null ? FileAccess.FileExists(path) : ResourceLoader.Exists(path);
        var seen = new HashSet<(string, string)>();
        var made = 0;
        folder = folder.TrimEnd('/');
        var at = root;
        // (Most are made in code and have no name: whose they are tells where to look.)
        string Called(Material material)
        {
            var owner = at;
            while (owner != null && owner.GetType().Namespace?.StartsWith("Hearth") != true) owner = owner.GetParent();
            return $"{(material.ResourceName is { Length: > 0 } name ? name : material.GetClass())} of {owner?.GetType().Name ?? at.Name}";
        }
        var paths = new Dictionary<ulong, string?>();
        string? Add(Material? material)
        {
            if (material == null) return null;
            if (paths.TryGetValue(material.GetInstanceId(), out var known)) return known;
            if (material.NextPass != null) Add(material.NextPass);
            string? path = null;
            if (Bare(material) is var (bare, key))
            {
                path = $"{folder}/{Name(key)}.tres";
                if (!There(path))
                {
                    if (missing != null) missing.Add($"{Called(material)} ({Name(key)})");
                    else if (ResourceSaver.Save(bare, path) == Error.Ok) made++;
                    else GD.PushError($"Shaders: {path} could not be written");
                }
            }
            return paths[material.GetInstanceId()] = path;
        }
        void On(Mesh mesh, int surface, Material? material)
        {
            for (; material != null; material = material.NextPass)
            {
                if (Add(material) is not { } shade) continue;
                var layout = $"{(mesh is ArrayMesh own ? (ulong)own.SurfaceGetFormat(surface) : 0)} {(mesh is ArrayMesh or ImmediateMesh ? "" : "plain")} {(mesh is ArrayMesh kind ? kind.SurfaceGetPrimitiveType(surface) : 0)} {mesh is ArrayMesh { } shaped && shaped.GetBlendShapeCount() > 0}";
                if (!seen.Add((shade, layout))) continue;
                var path = $"{folder}/{Name(shade + layout)}.res";
                if (There(path)) continue;
                if (missing != null)
                {
                    // (Named once: a shader that is not there has none of its layouts there.)
                    if (ResourceLoader.Exists(shade)) missing.Add($"{Called(material)} on another layout of vertices ({Name(shade + layout)})");
                    continue;
                }
                if (Triangle(mesh, surface) is not { } one) continue;
                one.SurfaceSetMaterial(0, GD.Load<Material>(shade));
                if (ResourceSaver.Save(one, path) == Error.Ok) made++;
                else GD.PushError($"Shaders: {path} could not be written");
            }
        }
        void Mesh(Mesh? mesh, GeometryInstance3D by)
        {
            for (var i = 0; i < (mesh?.GetSurfaceCount() ?? 0); i++)
            {
                On(mesh!, i, by.MaterialOverride ?? (by is MeshInstance3D one && i < one.GetSurfaceOverrideMaterialCount() ? one.GetSurfaceOverrideMaterial(i) : null) ?? mesh!.SurfaceGetMaterial(i));
                On(mesh!, i, by.MaterialOverlay);
            }
        }
        void Visit(Node node)
        {
            at = node;
            switch (node)
            {
                case GeometryInstance3D shape:
                    Add(shape.MaterialOverride);
                    Add(shape.MaterialOverlay);
                    switch (shape)
                    {
                        case MeshInstance3D one: Mesh(one.Mesh, shape); break;
                        case MultiMeshInstance3D many: Mesh(many.Multimesh?.Mesh, shape); break;
                        case GpuParticles3D drops:
                            Add(drops.ProcessMaterial);
                            for (var i = 0; i < drops.DrawPasses; i++) Mesh(drops.GetDrawPassMesh(i), shape);
                            break;
                        case CpuParticles3D drops: Mesh(drops.Mesh, shape); break;
                        case Label3D text: Add(Painted(text)); break;
                    }
                    break;
                case WorldEnvironment world: Add(world.Environment?.Sky?.SkyMaterial); break;
                case FogVolume fog: Add(fog.Material); break;
                case CanvasItem item: Add(item.Material); break;
            }
            foreach (var child in node.GetChildren(true)) Visit(child);
        }
        Visit(root);
        // (Without a layout: nothing is drawn with them, so nothing is made ready for them at a start.)
        lock (Passed)
            foreach (var (key, (bare, whose)) in Passed)
            {
                var path = $"{folder}/{Name(key)}.tres";
                if (There(path)) continue;
                if (missing != null) missing.Add($"{bare.GetClass()} for a moment in {whose} ({Name(key)})");
                else if (ResourceSaver.Save(bare, path) == Error.Ok) made++;
                else GD.PushError($"Shaders: {path} could not be written");
            }
        return made;
    }

    /// <summary>What the engine itself paints such a text with (`BaseMaterial3D::get_material_for_2d`): it hands that material to nobody, and a like one has the same shader.</summary>
    static StandardMaterial3D Painted(Label3D text) => new()
    {
        ResourceName = "Letters",
        ShadingMode = text.Shaded ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = text.AlphaCut switch
        {
            Label3D.AlphaCutMode.Discard => BaseMaterial3D.TransparencyEnum.AlphaScissor,
            Label3D.AlphaCutMode.OpaquePrepass => BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass,
            Label3D.AlphaCutMode.Hash => BaseMaterial3D.TransparencyEnum.AlphaHash,
            _ => BaseMaterial3D.TransparencyEnum.Alpha,
        },
        CullMode = text.DoubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
        VertexColorIsSrgb = true,
        VertexColorUseAsAlbedo = true,
        NoDepthTest = text.NoDepthTest,
        FixedSize = text.FixedSize,
        TextureRepeat = false,
        AlphaAntialiasingMode = text.AlphaAntialiasingMode,
        TextureFilter = text.TextureFilter,
        BillboardKeepScale = text.Billboard != BaseMaterial3D.BillboardModeEnum.Disabled,
        BillboardMode = text.Billboard,
    };

    static string Name(string key) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();

    /// <summary>One triangle whose vertices are laid out as this surface's are (null: it could not be made so).</summary>
    static ArrayMesh? Triangle(Mesh mesh, int surface)
    {
        var full = mesh.SurfaceGetArrays(surface);
        var count = full[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array().Length;
        if (count < 3) return null;
        var one = new ArrayMesh();
        var format = mesh is ArrayMesh own ? own.SurfaceGetFormat(surface) : 0;
        var shapes = new Godot.Collections.Array<Godot.Collections.Array>();
        if (mesh is ArrayMesh shaped && shaped.GetBlendShapeCount() > 0)
        {
            one.BlendShapeMode = shaped.BlendShapeMode;
            one.AddBlendShape("a");
            shapes.Add(Cut(shaped.SurfaceGetBlendShapeArrays(surface)[0], count));
        }
        // (What each kind of array holds is seen from the arrays themselves; the rest of the format says how it is packed.)
        one.AddSurfaceFromArrays(mesh is ArrayMesh kind ? kind.SurfaceGetPrimitiveType(surface) : Godot.Mesh.PrimitiveType.Triangles, Cut(full, count), shapes, null, (Godot.Mesh.ArrayFormat)((ulong)format & ~((1ul << (int)Godot.Mesh.ArrayType.Max) - 1)));
        if (one.GetSurfaceCount() == 0) return null;
        if (format != 0 && one.SurfaceGetFormat(0) != format) GD.PushWarning($"Shaders: a layout came out as {(ulong)one.SurfaceGetFormat(0):x}, not {(ulong)format:x}");
        return one;
    }

    /// <summary>The first three vertices of these arrays.</summary>
    static Godot.Collections.Array Cut(Godot.Collections.Array full, int count)
    {
        var cut = new Godot.Collections.Array();
        cut.Resize((int)Godot.Mesh.ArrayType.Max);
        for (var i = 0; i < full.Count && i < cut.Count; i++)
        {
            if (i == (int)Godot.Mesh.ArrayType.Index) { if (full[i].VariantType != Variant.Type.Nil && full[i].AsInt32Array().Length > 0) cut[i] = new[] { 0, 1, 2 }; continue; }
            cut[i] = full[i].VariantType switch
            {
                Variant.Type.PackedVector3Array => full[i].AsVector3Array()[..3],
                Variant.Type.PackedVector2Array => full[i].AsVector2Array()[..3],
                Variant.Type.PackedColorArray => full[i].AsColorArray()[..3],
                Variant.Type.PackedFloat32Array => full[i].AsFloat32Array() is var f ? f[..(f.Length / count * 3)] : default(Variant),
                Variant.Type.PackedInt32Array => full[i].AsInt32Array() is var n ? n[..(n.Length / count * 3)] : default(Variant),
                Variant.Type.PackedByteArray => full[i].AsByteArray() is var b ? b[..(b.Length / count * 3)] : default(Variant),
                _ => default,
            };
        }
        return cut;
    }

    /// <summary>The same shader with nothing of the look, and what tells it from the others; null when it has none.</summary>
    static (Material, string)? Bare(Material material)
    {
        switch (material)
        {
            case ShaderMaterial { Shader.Code: { Length: > 0 } code }:
                return (new ShaderMaterial { Shader = new Shader { Code = code } }, code);
            case ShaderMaterial: return null;
            case BaseMaterial3D full:
                var bare = (BaseMaterial3D)full.Duplicate();
                bare.NextPass = null;
                bare.ResourceName = "";
                foreach (var note in bare.GetMetaList()) bare.RemoveMeta(note);
                // (Its shader is chosen by its switches; whether a picture is there makes no difference.)
                for (var i = 0; i < (int)BaseMaterial3D.TextureParam.Max; i++) bare.SetTexture((BaseMaterial3D.TextureParam)i, null);
                return (bare, $"{bare.GetClass()} {Switches(bare)}");
            // (A sky's or a particle's shader does depend on which pictures and curves it has: as it is.)
            default:
                var own = (Material)material.Duplicate();
                own.NextPass = null;
                return (own, $"{own.GetClass()} {Switches(own)}");
        }
    }

    static string Switches(Material material) => string.Join(' ', material.GetPropertyList()
        .Where((one) => ((PropertyUsageFlags)one["usage"].AsInt64()).HasFlag(PropertyUsageFlags.Storage))
        .Select((one) => (Name: one["name"].AsString(), Type: (Variant.Type)one["type"].AsInt64()))
        .Where((one) => one.Type is Variant.Type.Bool or Variant.Type.Int or Variant.Type.Object && one.Name is not ("render_priority" or "resource_local_to_scene" or "script" or "next_pass"))
        .Select((one) => $"{one.Name}={(one.Type == Variant.Type.Object ? material.Get(one.Name).AsGodotObject() != null : material.Get(one.Name))}"));
}
