using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// The city's surfaces, made physically sensible for Godot's renderer. The
/// Blender export names every material after what it is (<c>Siding_ash-house</c>,
/// <c>Glass_birch-house</c>, <c>Foliage_2</c>, <c>AshLawn</c>), so each is tuned by
/// its name: glass clear and smooth, leaves lit through from behind, lawns with
/// a fine grass grain, metals and timbers with sane roughness. Outdoor surfaces
/// darken and shine when it rains (<see cref="SetWetness"/>). Small things fade
/// out with distance.
/// </summary>
public sealed class LaneMaterials
{
    /// <summary>What a material is, read from its name.</summary>
    public enum Surface { Other, Glass, Foliage, Lawn, Ground, Path, Siding, Plaster, Roof, Metal, Wood, Fabric, Interior, Water, Glow }

    sealed class Outdoor
    {
        public required StandardMaterial3D Material;
        public Color Albedo;
        public float Roughness;
        public float Darken;
        /// <summary>The smoothest it gets when soaked.</summary>
        public float WetRoughness;
        public Surface Kind;
    }

    readonly Dictionary<StandardMaterial3D, Surface> _seen = new();
    readonly List<Outdoor> _outdoor = new();
    readonly List<StandardMaterial3D> _windows = new();
    float _wet = -1;

    /// <summary>The one material the lane's plain surfaces share once they are batched (<see cref="LaneBatches"/>).</summary>
    public LanePaint Paint { get; } = new();

    /// <summary>What a surface looks like dry, and what the wet does to it.</summary>
    public readonly record struct Look(Surface Kind, Color Albedo, float Roughness, float Metallic, float Specular, float Darken, float WetRoughness, float SnowHold);

    /// <summary>How a lane material looks (tuned, dry, out of season).</summary>
    public Look LookOf(StandardMaterial3D mat)
    {
        var kind = _seen.TryGetValue(mat, out var known) ? known : Surface.Other;
        var outdoor = _outdoor.Find((o) => o.Material == mat);
        return outdoor != null
            ? new Look(kind, outdoor.Albedo, outdoor.Roughness, mat.Metallic, mat.MetallicSpecular, outdoor.Darken, outdoor.WetRoughness, HoldOf(mat, kind))
            : new Look(kind, mat.AlbedoColor, mat.Roughness, mat.Metallic, mat.MetallicSpecular, 0f, 1f, HoldOf(mat, kind));
    }

    /// <summary>What a lane material is, or null for one that is not the lane's.</summary>
    public Surface? KindOf(StandardMaterial3D mat) => _seen.TryGetValue(mat, out var kind) ? kind : null;

    /// <summary>Window glass of the houses: it glows a little at night, as a lit room seen from the street.</summary>
    public IReadOnlyList<StandardMaterial3D> Windows => _windows;

    public LaneMaterials(LaneIndex lane)
    {
        var grain = GrassGrain();
        foreach (var (mesh, kind) in lane.Meshes)
        {
            if (mesh.Mesh is null) continue;
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not StandardMaterial3D mat) continue;
                if (!_seen.TryGetValue(mat, out var surface))
                {
                    surface = Classify(mat.ResourceName);
                    _seen[mat] = surface;
                    Tune(mat, surface, grain);
                    MaterialVariants.Normalize(mat, force: true);
                }
                if (surface == Surface.Glass) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            if (kind is "ground" or "floor" or "ceiling") mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            FadeSmall(mesh, kind);
        }
    }

    /// <summary>Sort a material by its exported name.</summary>
    public static Surface Classify(string name)
    {
        bool Has(string part) => name.Contains(part, System.StringComparison.OrdinalIgnoreCase);
        if (Has("Glass") || Has("Clerestory")) return Surface.Glass;
        if (Has("Glow") || Has("LampShade")) return Surface.Glow;
        if (Has("Water") || Has("Liquor")) return Surface.Water;
        if (Has("Foliage") || Has("Leaf") || Has("Hedge") || Has("Houseplant") || Has("Bloom") || Has("Fruit")) return Surface.Foliage;
        if (Has("Lawn") || name == "Field") return Surface.Lawn;
        if (name == "Ground" || Has("Road") || Has("Asphalt")) return Surface.Ground;
        if (Has("Path") || Has("Curb") || Has("Paving")) return Surface.Path;
        if (Has("Siding") || Has("Board") || Has("Lap") || Has("Gable") || Has("Base_") || Has("BaseLip") || Has("Chimney")) return Surface.Siding;
        if (Has("Plaster")) return Surface.Plaster;
        if (Has("Roof") || Has("Gutter")) return Surface.Roof;
        if (Has("Metal") || Has("Iron") || Has("Brass")) return Surface.Metal;
        if (Has("Inside") || Has("Ceiling") || Has("Floor") || Has("Rug")) return Surface.Interior;
        if (Has("Wood") || Has("Bark") || Has("Desk") || Has("Door") || Has("Jamb") || Has("Crate")) return Surface.Wood;
        if (Has("Cloth") || Has("Duvet") || Has("Linen") || Has("Curtain") || Has("Awning") || Has("Stripe") || Has("Flag")) return Surface.Fabric;
        return Surface.Other;
    }

    void Tune(StandardMaterial3D mat, Surface surface, Texture2D grain)
    {
        switch (surface)
        {
            case Surface.Glass:
                // Clear float glass: smooth, a faint tint, seen through (and lit from within at night).
                mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                mat.AlbedoColor = new Color(mat.AlbedoColor.R, mat.AlbedoColor.G, mat.AlbedoColor.B, Mathf.Clamp(mat.AlbedoColor.A, 0.12f, 0.3f));
                mat.Roughness = 0.04f;
                mat.Metallic = 0f;
                mat.MetallicSpecular = 0.7f;
                mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                mat.EmissionEnabled = true;
                mat.Emission = new Color("#ffc98a");
                mat.EmissionEnergyMultiplier = 0f;
                _windows.Add(mat);
                break;
            case Surface.Foliage:
                // Leaves: matte, and the sun through them from behind.
                mat.Roughness = 0.78f;
                mat.Metallic = 0f;
                mat.BacklightEnabled = true;
                mat.Backlight = mat.AlbedoColor.Darkened(0.25f) * 0.6f;
                // (No subsurface scattering: the backlight carries it, and SSS adds a screen pass and its buffers.)
                mat.SpecularMode = BaseMaterial3D.SpecularModeEnum.SchlickGgx;
                AddOutdoor(mat, 0.12f, 0.5f);
                break;
            case Surface.Lawn:
                // Untextured lawns get a fine grass grain in world space, so close up they are not flat paint.
                mat.Roughness = 0.97f;
                mat.Uv1Triplanar = true;
                mat.Uv1WorldTriplanar = true;
                mat.Uv1Scale = new Vector3(0.5f, 0.5f, 0.5f);
                mat.AlbedoTexture = grain;
                mat.NormalEnabled = true;
                mat.NormalTexture = GrassNormal();
                mat.NormalScale = 0.35f;
                AddOutdoor(mat, 0.15f, 0.45f);
                break;
            case Surface.Ground:
                mat.Roughness = Mathf.Max(mat.Roughness, 0.9f);
                AddOutdoor(mat, 0.28f);
                break;
            case Surface.Path:
                mat.Roughness = Mathf.Clamp(mat.Roughness, 0.75f, 0.92f);
                AddOutdoor(mat, 0.3f);
                break;
            case Surface.Siding:
                mat.Roughness = Mathf.Clamp(mat.Roughness, 0.6f, 0.85f);
                mat.Metallic = 0f;
                if (mat.NormalTexture is not null) mat.NormalScale = 0.8f;
                AddOutdoor(mat, 0.18f);
                break;
            case Surface.Plaster:
                mat.Roughness = Mathf.Max(mat.Roughness, 0.88f);
                AddOutdoor(mat, 0.15f);
                break;
            case Surface.Roof:
                mat.Roughness = Mathf.Clamp(mat.Roughness, 0.45f, 0.85f);
                AddOutdoor(mat, 0.25f);
                break;
            case Surface.Metal:
                mat.Metallic = Mathf.Max(mat.Metallic, 0.6f);
                mat.Roughness = Mathf.Clamp(mat.Roughness, 0.25f, 0.5f);
                break;
            case Surface.Wood:
                mat.Metallic = 0f;
                mat.Roughness = Mathf.Clamp(mat.Roughness, 0.45f, 0.8f);
                break;
            case Surface.Fabric:
                mat.Metallic = 0f;
                mat.Roughness = Mathf.Max(mat.Roughness, 0.8f);
                mat.SpecularMode = BaseMaterial3D.SpecularModeEnum.SchlickGgx;
                mat.MetallicSpecular = 0.3f;
                break;
            case Surface.Interior:
                mat.Metallic = 0f;
                // Floors keep a soft sheen; walls and ceilings are flat paint.
                if (!mat.ResourceName.Contains("Floor")) mat.Roughness = Mathf.Max(mat.Roughness, 0.9f);
                break;
            case Surface.Water:
                mat.Roughness = 0.03f;
                mat.Metallic = 0f;
                mat.MetallicSpecular = 0.8f;
                break;
            case Surface.Glow:
                if (mat.EmissionEnabled && mat.EmissionEnergyMultiplier <= 0) mat.EmissionEnergyMultiplier = 1.5f;
                break;
        }
    }

    void AddOutdoor(StandardMaterial3D mat, float darken, float wetRoughness = -1) =>
        _outdoor.Add(new Outdoor
        {
            Material = mat,
            Albedo = mat.AlbedoColor,
            Roughness = mat.Roughness,
            Darken = darken,
            WetRoughness = wetRoughness >= 0 ? wetRoughness : 0.18f + darken * 0.6f,
            Kind = Classify(mat.ResourceName),
        });

    /// <summary>
    /// Rain on the street: 0 dry to 1 soaked. Outdoor surfaces darken (water fills their
    /// pores) and their roughness drops toward a wet sheen; leaves only darken a little.
    /// </summary>
    public void SetWetness(float wet)
    {
        wet = Mathf.Clamp(wet, 0f, 1f);
        if (Mathf.Abs(wet - _wet) < 0.004f) return;
        _wet = wet;
        Recolor();
    }

    Color _leafTint = Colors.White, _lawnTint = Colors.White;

    /// <summary>
    /// The season on the leaves and lawns (<see cref="SeasonLook"/>): a multiply on their own colour,
    /// white for none. Kept with the wet, which darkens on top of it.
    /// </summary>
    public void SetSeasonTint(Color leaves, Color lawns)
    {
        if (leaves.IsEqualApprox(_leafTint) && lawns.IsEqualApprox(_lawnTint)) return;
        _leafTint = leaves;
        _lawnTint = lawns;
        Recolor();
    }

    /// <summary>
    /// The materials that take snow on top (<see cref="SeasonLook"/>): lawns, ground, paths and roofs, with
    /// how much of the cover each keeps (the road and paths are walked and driven into slush).
    /// </summary>
    public IEnumerable<(Material Material, float Hold)> SnowCatchers()
    {
        foreach (var (mat, kind) in _seen)
            if (HoldOf(mat, kind) is > 0f and var hold) yield return (mat, hold);
        foreach (var made in Paint.Catchers()) yield return made;
    }

    static float HoldOf(StandardMaterial3D mat, Surface kind) => kind switch
    {
        Surface.Lawn or Surface.Roof => 1f,
        Surface.Ground => IsRoad(mat) ? 0.6f : 1f,
        Surface.Path => 0.8f,
        _ => 0f,
    };

    // ("Ground" is the lane's street: the asphalt and its painted lines are one textured material.)
    static bool IsRoad(Material mat) => mat.ResourceName == "Ground" || mat.ResourceName.Contains("Road", System.StringComparison.OrdinalIgnoreCase) || mat.ResourceName.Contains("Asphalt", System.StringComparison.OrdinalIgnoreCase);

    void Recolor()
    {
        var wet = Mathf.Max(0f, _wet);
        Paint.Recolor(wet, _leafTint, _lawnTint);
        foreach (var o in _outdoor)
        {
            var dark = 1f - o.Darken * wet;
            var tint = o.Kind == Surface.Foliage ? _leafTint : o.Kind == Surface.Lawn ? _lawnTint : Colors.White;
            o.Material.AlbedoColor = new Color(o.Albedo.R * dark * tint.R, o.Albedo.G * dark * tint.G, o.Albedo.B * dark * tint.B, o.Albedo.A);
            o.Material.Roughness = Mathf.Lerp(o.Roughness, Mathf.Min(o.Roughness, o.WetRoughness), wet);
        }
    }

    /// <summary>Rooms behind the panes at night: a warm glow on the house windows, none by day.</summary>
    public void SetWindowGlow(float dark)
    {
        foreach (var mat in _windows) mat.EmissionEnergyMultiplier = dark * 0.35f;
    }

    /// <summary>
    /// Small pieces (furniture, dressing, props under a metre and a half) fade out past
    /// 70 m: at the far end of the lane they are a few pixels, and the GPU keeps the time.
    /// </summary>
    static void FadeSmall(MeshInstance3D mesh, string kind)
    {
        if (kind is "wall" or "roof" or "ground" or "floor" or "ceiling" or "chunk" or "tree") return;
        var size = mesh.GetAabb().Size * mesh.GlobalBasis.Scale.Abs();
        if (size.Length() > 1.5f) return;
        mesh.VisibilityRangeEnd = 70f;
        mesh.VisibilityRangeEndMargin = 8f;
        mesh.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
    }

    static Texture2D? _grain;
    static Texture2D? _grassNormal;

    /// <summary>A pale, fine noise the lawn colour multiplies: blades and clumps without a texture file.</summary>
    static Texture2D GrassGrain()
    {
        if (_grain is not null) return _grain;
        var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.09f, Seed = 7 };
        var ramp = new Gradient();
        ramp.SetColor(0, new Color(0.78f, 0.8f, 0.74f));
        ramp.SetColor(1, new Color(1.08f, 1.06f, 1f));
        _grain = new NoiseTexture2D { Noise = noise, Width = 256, Height = 256, Seamless = true, ColorRamp = ramp, GenerateMipmaps = true };
        return _grain;
    }

    static Texture2D GrassNormal()
    {
        if (_grassNormal is not null) return _grassNormal;
        var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.2f, Seed = 11, FractalOctaves = 3 };
        _grassNormal = new NoiseTexture2D { Noise = noise, Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 4f, GenerateMipmaps = true };
        return _grassNormal;
    }
}
