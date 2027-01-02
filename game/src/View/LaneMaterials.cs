using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// The city's surfaces, made physically sensible for Godot's renderer. The
/// Blender export names every material after what it is (<c>Siding_ash-house</c>,
/// <c>Glass_birch-house</c>, <c>Foliage_2</c>, <c>AshLawn</c>), so each is tuned by
/// its name: glass clear and smooth, leaves lit through from behind, boards, tiles,
/// slabs and lawns given a finish (<see cref="FinishShader"/>), metals and timbers with sane roughness. Outdoor surfaces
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
    /// <summary>What each of the lane's materials is drawn with, where that is not itself, and the way back.</summary>
    readonly Dictionary<Material, Material> _drawn = new();
    static readonly Dictionary<ulong, StandardMaterial3D> Sources = new();
    float _wet = -1;

    /// <summary>The one material the lane's plain surfaces share once they are batched (<see cref="LaneBatches"/>).</summary>
    public LanePaint Paint { get; } = new();

    /// <summary>What a surface looks like dry, and what the wet does to it.</summary>
    public readonly record struct Look(Surface Kind, Color Albedo, float Roughness, float Metallic, float Specular, float Darken, float WetRoughness, float SnowHold, Finish Finish = Finish.Plain);

    /// <summary>How a lane material looks (tuned, dry, out of season).</summary>
    public Look LookOf(StandardMaterial3D mat)
    {
        var kind = _seen.TryGetValue(mat, out var known) ? known : Surface.Other;
        var outdoor = _outdoor.Find((o) => o.Material == mat);
        var look = outdoor != null
            ? new Look(kind, outdoor.Albedo, outdoor.Roughness, mat.Metallic, mat.MetallicSpecular, outdoor.Darken, outdoor.WetRoughness, HoldOf(mat, kind))
            : new Look(kind, mat.AlbedoColor, mat.Roughness, mat.Metallic, mat.MetallicSpecular, 0f, 1f, HoldOf(mat, kind));
        return _finished.TryGetValue(mat, out var made) ? look with { Finish = made.Finish, Albedo = made.Paint } : look;
    }

    /// <summary>The finish on a material and the paint under it (the middle colour of its texture, where the file painted one).</summary>
    readonly Dictionary<StandardMaterial3D, (Finish Finish, Color Paint)> _finished = new();

    /// <summary>What this material's surfaces are drawn with: the finish or the glass that stands in for it, or itself.</summary>
    public Material Drawn(StandardMaterial3D mat) => _drawn.TryGetValue(mat, out var made) ? made : mat;

    /// <summary>The file's own material behind one the look draws with (or the material itself).</summary>
    public static StandardMaterial3D? Authored(Material? mat) =>
        mat is StandardMaterial3D own ? own : mat != null && Sources.TryGetValue(mat.GetInstanceId(), out var source) ? source : null;

    /// <summary>What a lane material is, or null for one that is not the lane's.</summary>
    public Surface? KindOf(StandardMaterial3D mat) => _seen.TryGetValue(mat, out var kind) ? kind : null;

    /// <summary>The panes of the lane's houses and workplaces, all one glass.</summary>
    public WindowGlass Glass { get; }

    /// <summary>The ground under the lane, once the view has laid it.</summary>
    public Land? Land { get; set; }
    public Tufts? Tufts { get; set; }
    public Flora.FloraView? Flora { get; set; }

    public LaneMaterials(LaneIndex lane)
    {
        Glass = new WindowGlass(lane);
        foreach (var (mesh, kind) in lane.Meshes)
        {
            if (mesh.Mesh is null) continue;
            CrispMeshes.Fix(mesh);
            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(i) is not { } worn || Authored(worn) is not { } mat) continue;
                if (!_seen.TryGetValue(mat, out var surface))
                {
                    surface = Classify(mat.ResourceName);
                    _seen[mat] = surface;
                    // The file's plain colours were written down as linear light but picked as they look on a screen, so a
                    // bottle-green door came out sea-foam and every wood was pale: read them as they were picked.
                    // (Not the kit's pieces that stand in for the file's, whose colours are right: their far copies are of them as they are.)
                    if (mat.AlbedoTexture is null && !FromKit(mesh)) mat.AlbedoColor = mat.AlbedoColor.SrgbToLinear();
                    Tune(mat, surface);
                    MaterialVariants.Normalize(mat, force: true);
                    Hearth.Play.ShaderGather.Passing(mat, mat.ResourceName);
                    Dress(mat, surface);
                }
                if (_drawn.TryGetValue(mat, out var made)) mesh.Mesh.SurfaceSetMaterial(i, made);
                if (surface is Surface.Glass or Surface.Lawn) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            if (kind is "ground" or "floor" or "ceiling") mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            FadeSmall(mesh, kind);
        }
    }

    /// <summary>Whether this is a building-kit piece put in the lane (<see cref="LaneFurniture.Sort"/>).</summary>
    static bool FromKit(Node mesh)
    {
        for (var at = mesh; at != null; at = at.GetParent())
            if (at.SceneFilePath.StartsWith(Hearth.Build.BuildKit.Folder)) return true;
        return false;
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

    /// <summary>Hand a surface over to what draws it: a finish of the lane's paint, or the glass.</summary>
    void Dress(StandardMaterial3D mat, Surface surface)
    {
        Material? made = null;
        if (surface == Surface.Glass) made = Glass.Of(mat);
        else
        {
            var paint = mat.AlbedoTexture is { } sheet ? MiddleOf(sheet) * mat.AlbedoColor : mat.AlbedoColor;
            var finish = FinishShader.Of(mat.ResourceName, surface, paint);
            if (finish == Finish.Plain) return;
            // Cream only on the lane's bare lining. Household colours and papers
            // have their own albedo and take their warmth from the room light.
            if (finish == Finish.Room) paint *= mat.ResourceName.StartsWith("Inside")
                ? new Color(0.91f, 0.81f, 0.69f) : new Color(0.93f, 0.90f, 0.85f);
            if (finish == Finish.Lawn) paint = paint.Lerp(new Color("#6f8a45"), 0.6f);
            _finished[mat] = (finish, paint);
            made = Paint.Lone(LookOf(mat), mat.ResourceName);
        }
        _drawn[mat] = made;
        Sources[made.GetInstanceId()] = mat;
    }

    /// <summary>The colour a painted sheet mostly is: the mean of its lighter half (the darker is the shadow drawn between the boards).</summary>
    static Color MiddleOf(Texture2D sheet)
    {
        using var image = sheet.GetImage();
        if (image is null || image.IsEmpty()) return Colors.White;
        if (image.IsCompressed()) image.Decompress();
        image.Convert(Image.Format.Rgb8);
        var data = image.GetData();
        var (width, height) = (image.GetWidth(), image.GetHeight());
        var pixels = new List<(int Light, int At)>();
        for (var i = 0; i + 2 < width * height * 3; i += 3 * 7) pixels.Add((data[i] * 3 + data[i + 1] * 6 + data[i + 2], i));
        pixels.Sort();
        double r = 0, g = 0, b = 0;
        var n = 0;
        for (var i = pixels.Count / 2; i < pixels.Count; i++, n++) { r += data[pixels[i].At]; g += data[pixels[i].At + 1]; b += data[pixels[i].At + 2]; }
        return n == 0 ? Colors.White : new Color((float)(r / n / 255), (float)(g / n / 255), (float)(b / n / 255));
    }

    void Tune(StandardMaterial3D mat, Surface surface)
    {
        if (mat.ResourceName == "Appliance") mat.AlbedoColor = new Color("#f7fdff");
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
                // (The grass on it is the finish's.)
                mat.Roughness = 0.97f;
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
        // (The street's own sheets are not drawn: Land takes the snow itself.)
        foreach (var (mat, kind) in _seen)
            if (mat.ResourceName is not ("Ground" or "Field") && HoldOf(mat, kind) is > 0f and var hold) yield return (Drawn(mat), hold);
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
        Land?.SetWetness(wet);
        Tufts?.SetWetness(wet);
        foreach (var o in _outdoor)
        {
            var dark = 1f - o.Darken * wet;
            var tint = o.Kind == Surface.Foliage ? _leafTint : o.Kind == Surface.Lawn ? _lawnTint : Colors.White;
            o.Material.AlbedoColor = new Color(o.Albedo.R * dark * tint.R, o.Albedo.G * dark * tint.G, o.Albedo.B * dark * tint.B, o.Albedo.A);
            o.Material.Roughness = Mathf.Lerp(o.Roughness, Mathf.Min(o.Roughness, o.WetRoughness), wet);
        }
    }

    /// <summary>Rooms behind the panes at night: a warm glow on the house windows, none by day.</summary>
    public void SetWindowGlow(float dark) => Glass.SetGlow(dark);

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
}
