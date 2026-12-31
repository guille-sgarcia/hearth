using System.Text.Json;
using Godot;

namespace Hearth.View;

/// <summary>
/// Picture settings: one preset that sets global illumination, screen-space
/// light and reflections, volumetric fog, shadow sizes, anti-aliasing and the
/// render scale. Kept in <c>user://picture.json</c> between sessions, as the web
/// build kept them in local storage.
/// </summary>
public sealed class PictureSettings
{
    public const string Path = "user://picture.json";

    /// <summary>The preset last put on the picture.</summary>
    public static PictureQuality? Applied { get; private set; }

    public PictureQuality Quality { get; set; } = PictureQuality.High;
    /// <summary>3D render scale (1 is full resolution). Null takes the preset's.</summary>
    public float? Scale { get; set; }

    /// <summary>With no scale of its own: let the scale follow the frame rate (<see cref="FrameKeeper"/>). Off, the preset's scale holds.</summary>
    public bool Auto { get; set; } = true;

    /// <summary>Settings kept from the last session; defaults where there are none or they do not read.</summary>
    public static PictureSettings Load()
    {
        try
        {
            if (!FileAccess.FileExists(Path)) return new PictureSettings();
            using var file = FileAccess.Open(Path, FileAccess.ModeFlags.Read);
            var read = JsonSerializer.Deserialize<Stored>(file.GetAsText(), Json);
            var settings = new PictureSettings();
            if (read is null) return settings;
            if (System.Enum.TryParse<PictureQuality>(read.Quality, true, out var q)) settings.Quality = q;
            if (read.Scale is > 0.25f and <= 2f) settings.Scale = read.Scale;
            settings.Auto = read.Auto;
            return settings;
        }
        catch (System.Exception)
        {
            return new PictureSettings();
        }
    }

    public void Save()
    {
        using var file = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
        file?.StoreString(JsonSerializer.Serialize(new Stored { Quality = Quality.ToString().ToLowerInvariant(), Scale = Scale, Auto = Auto }, Json));
    }

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    sealed class Stored
    {
        public string Quality { get; set; } = "high";
        public float? Scale { get; set; }
        public bool Auto { get; set; } = true;
    }

    /// <summary>
    /// How much of the sky's ambient light the picture takes (<c>Atmosphere</c> multiplies by it).
    /// Low has no SDFGI and no SSAO to shade the rooms, so the sky's full ambient lit every surface
    /// alike and the picture went flat and milky (the washed-out play stills): it takes less.
    /// </summary>
    public static float AmbientScale { get; private set; } = 1f;
    const float LowAmbient = 0.3f;

    /// <summary>The applied preset's own render scale.</summary>
    public static float PresetScale { get; private set; } = 1;
    /// <summary>How often settings were applied: each time the scale starts again from the preset's.</summary>
    public static int Times { get; private set; }
    /// <summary>The applied settings let the scale follow the frame rate.</summary>
    public static bool Following { get; private set; }

    /// <summary>Draw the scene at a share of the window's resolution; below full it is scaled up along its edges, not blurred up.</summary>
    public static void SetScale(Viewport viewport, float scale)
    {
        viewport.Scaling3DMode = scale < 0.99f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        viewport.FsrSharpness = 0.3f;
        viewport.Scaling3DScale = scale;
    }

    /// <summary>Reads "low", "medium" or "high".</summary>
    public static bool TryParse(string text, out PictureQuality quality) =>
        System.Enum.TryParse(text.Trim(), true, out quality);

    /// <summary>
    /// Tell the engine how many samples a pixel will have and how deep the shadow maps are, before the first mesh is loaded. It makes the card's
    /// shaders ready ahead for what the project's settings say, whatever the window has (Godot 4.7, <c>RenderForwardClustered::update</c>): with
    /// something else there, all it made was for a picture nobody sees, and the right ones were made while the first pictures waited.
    /// </summary>
    public void Announce()
    {
        ProjectSettings.SetSetting("rendering/anti_aliasing/quality/msaa_3d", (int)(Quality.UsesFxaa() ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa4X));
        ProjectSettings.SetSetting("rendering/lights_and_shadows/directional_shadow/16_bits", Quality != PictureQuality.High);
        ProjectSettings.SetSetting("rendering/lights_and_shadows/positional_shadow/atlas_16_bits", Quality != PictureQuality.High);
    }

    /// <summary>
    /// Put the preset on the picture: the environment's effects, the viewport's anti-aliasing and
    /// scale, and the shadow maps' sizes and filtering.
    /// </summary>
    public void Apply(Viewport viewport, Environment env, DirectionalLight3D? sun)
    {
        var q = Quality;
        Applied = q;
        FinishShader.SetDetail(q);
        AmbientScale = q == PictureQuality.Low ? LowAmbient : 1f;
        env.SdfgiEnabled = q != PictureQuality.Low;
        env.SdfgiCascades = q == PictureQuality.High ? 4 : 3;
        env.SsilEnabled = q == PictureQuality.High;
        env.SsrEnabled = q == PictureQuality.High;
        env.SsaoEnabled = q != PictureQuality.Low;
        env.VolumetricFogEnabled = q != PictureQuality.Low;
        // The froxel grid is global. Restore the full volume when leaving Medium.
        int fogSize = q == PictureQuality.Medium ? 32 : 64;
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(fogSize, fogSize);
        env.GlowEnabled = true;
        // The sky's light and reflections are drawn over and over as the clouds go by: from a quarter of the points below High.
        if (env.Sky is { } sky) sky.RadianceSize = q == PictureQuality.High ? Sky.RadianceSizeEnum.Size256 : Sky.RadianceSizeEnum.Size128;

        bool fxaa = q.UsesFxaa();
        viewport.Msaa3D = fxaa ? Viewport.Msaa.Disabled : Viewport.Msaa.Msaa4X;
        Announce();
        viewport.ScreenSpaceAA = fxaa ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        // Anisotropic filtering: 16x on High as the project default, 4x on Medium, none on Low. (On a
        // software renderer each level's sampling code is compiled per texture and sampler, so this is
        // also one of Low's bigger memory savings there.)
        viewport.AnisotropicFilteringLevel = q switch
        {
            PictureQuality.High => Viewport.AnisotropicFiltering.Anisotropy16X,
            PictureQuality.Medium => Viewport.AnisotropicFiltering.Anisotropy4X,
            _ => Viewport.AnisotropicFiltering.Disabled,
        };
        // How far off, in pixels, a lighter mesh may be from the full one.
        viewport.MeshLodThreshold = q switch { PictureQuality.High => 1f, PictureQuality.Medium => 1.5f, _ => 2.5f };
        PresetScale = q == PictureQuality.Low ? 0.75f : 1f;
        Following = Scale is null && Auto;
        Times++;
        SetScale(viewport, Scale ?? PresetScale);
        // The bounced light at half the picture's resolution on Medium: it is soft, and the most of what it costs.
        RenderingServer.GISetUseHalfResolution(q != PictureQuality.High);
        viewport.PositionalShadowAtlasSize = q switch { PictureQuality.High => 4096, PictureQuality.Medium => 2048, _ => 1024 };
        viewport.PositionalShadowAtlas16Bits = q != PictureQuality.High;

        // Keep one atlas size for the entire preset, including the switch from sun to moon.
        var directional = q == PictureQuality.High ? 4096 : 2048;
        RenderingServer.DirectionalShadowAtlasSetSize(directional, q != PictureQuality.High);
        var filter = q switch
        {
            PictureQuality.High => RenderingServer.ShadowQuality.SoftHigh,
            PictureQuality.Medium => RenderingServer.ShadowQuality.SoftMedium,
            _ => RenderingServer.ShadowQuality.SoftLow,
        };
        RenderingServer.DirectionalSoftShadowFilterSetQuality(filter);
        RenderingServer.PositionalSoftShadowFilterSetQuality(filter);
        if (sun is not null)
        {
            // Low's small atlas undivided: halved between near and far it was so coarse that shadows had teeth, and the sun got
            // in under worktops and along the foot of the walls as rows of dashes. The finer texels bear a closer bias too.
            var low = q == PictureQuality.Low;
            var shadows = q.SunShadows();
            var mode = shadows.Maps switch
            {
                1 => DirectionalLight3D.ShadowMode.Orthogonal,
                2 => DirectionalLight3D.ShadowMode.Parallel2Splits,
                _ => DirectionalLight3D.ShadowMode.Parallel4Splits,
            };
            if (sun.DirectionalShadowMode != mode) sun.DirectionalShadowMode = mode;
            if (sun.DirectionalShadowSplit1 != shadows.First) sun.DirectionalShadowSplit1 = shadows.First;
            if (sun.DirectionalShadowBlendSplits != shadows.Blend) sun.DirectionalShadowBlendSplits = shadows.Blend;
            sun.ShadowBias = low ? 0.05f : 0.1f;
            sun.ShadowNormalBias = low ? 0.5f : 2f;
            sun.DirectionalShadowMaxDistance = q == PictureQuality.High ? 70f : 50f;
        }
    }
}
