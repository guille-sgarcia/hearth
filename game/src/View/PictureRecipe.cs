using System;
using System.Globalization;
using Godot;

namespace Hearth.View;

/// <summary>
/// What a picture preset is made of, as plain numbers. <see cref="PictureSettings"/> puts one on the picture; the bench
/// changes them one by one (<c>--bench-tries</c>) to see what each costs and how it looks. The costs in docs/speed.md
/// are where these numbers come from.
/// </summary>
public sealed record PictureRecipe
{
    /// <summary>The share of the window's width and height the lane is drawn at.</summary>
    public float Scale { get; init; } = 1;
    /// <summary>Samples a pixel: 1, 2 or 4.</summary>
    public int Msaa { get; init; } = 1;
    /// <summary>Leaves and hairs cut clean however many samples there are (<see cref="People.Surfaces.CutOut"/>): cheaper, a little harder at the edges.</summary>
    public bool CleanCuts { get; init; }
    /// <summary>Smoothing over the finished picture: 0 none, 1 FXAA, 2 SMAA.</summary>
    public int Smooth { get; init; }
    /// <summary>Texture filtering at a slant: 1, 2, 4, 8 or 16.</summary>
    public int Aniso { get; init; } = 1;
    /// <summary>How far off, in pixels, a lighter mesh may be from the full one.</summary>
    public float Lod { get; init; } = 1;
    /// <summary>What the surfaces' and the sky's shaders work out: 0, 1 or 2 (<see cref="FinishShader.SetDetail"/>).</summary>
    public int Detail { get; init; } = 2;

    /// <summary>Bounced light (SDFGI).</summary>
    public bool Bounce { get; init; }
    public int Cascades { get; init; } = 3;
    /// <summary>Trace four rays per probe instead of sixteen. Keep the same temporal accumulation.</summary>
    public bool FourRays { get; init; }
    /// <summary>
    /// Over how many frames the bounced light is averaged: 5, 10, 15, 20, 25 or 30. That many pass before it has caught up with a
    /// jump of the clock. (Changing it starts the light again from darkness.)
    /// </summary>
    public int BounceFrames { get; init; } = 10;
    /// <summary>The bounced light worked out for one pixel in four.</summary>
    public bool HalfBounce { get; init; } = true;
    /// <summary>The share of the sky's ambient light the shade takes. (Less where nothing darkens the rooms.)</summary>
    public float Ambient { get; init; } = 1;

    public bool Ssao { get; init; }
    public bool Ssil { get; init; }
    public bool Ssr { get; init; }
    public bool Fog { get; init; }
    /// <summary>The lit mist's grid, cells a side. (The engine has one for the whole game, so every recipe says its own.)</summary>
    public int FogGrid { get; init; } = 64;
    public bool Glow { get; init; } = true;
    /// <summary>The sky's light and reflections, points a side.</summary>
    public int Radiance { get; init; } = 128;

    /// <summary>The sun's shadow map, points a side, and how it is shared out: 1, 2 or 4 parts.</summary>
    public int Shadow { get; init; } = 2048;
    public int Splits { get; init; } = 1;
    /// <summary>The share of the reach that the first part has.</summary>
    public float First { get; init; } = 0.1f;
    /// <summary>Each part of it melts into the next (both are read where they meet).</summary>
    public bool Blend { get; init; }
    public float ShadowReach { get; init; } = 50;
    /// <summary>Shadows that widen away from what throws them, as the real sun's do: many more reads a pixel, and speckled when few.</summary>
    public bool WideShadows { get; init; }
    /// <summary>The shadows' filter: 0 hard to 5 the softest.</summary>
    public int ShadowFilter { get; init; } = 2;
    public float Bias { get; init; } = 0.1f;
    public float NormalBias { get; init; } = 2f;
    public bool DeepShadow { get; init; }
    /// <summary>The rooms' lamps keep a faint glow by day.</summary>
    public bool DayLamps { get; init; }
    /// <summary>The lamps' shadow map.</summary>
    public int LampShadow { get; init; } = 1024;

    public static PictureRecipe Of(PictureQuality quality)
    {
        var (maps, first, blend) = quality.SunShadows();
        return Preset(quality) with { Smooth = quality.UsesFxaa() ? 1 : 0, Splits = maps, First = first, Blend = blend };
    }

    static PictureRecipe Preset(PictureQuality quality) => quality switch
    {
        // (Four fifths of the size with two samples a pixel looks as full size with four did, at little over half the cost.)
        PictureQuality.High => new()
        {
            Scale = 0.8f, Msaa = 2, CleanCuts = true, Aniso = 8, Lod = 1, Detail = 2, Bounce = true, Cascades = 4, HalfBounce = false, Ssao = true, Ssil = true, Ssr = true, Fog = true, Radiance = 256,
            Shadow = 4096, ShadowReach = 70, WideShadows = true, ShadowFilter = 4, DeepShadow = true, LampShadow = 4096, DayLamps = true,
        },
        // (Bounced light at half size saves a millisecond, and leaves crumbs of light along sills and rails.)
        PictureQuality.Medium => new()
        {
            Scale = 0.67f, Aniso = 4, Lod = 1.5f, Detail = 1, Bounce = true, Cascades = 2, FourRays = true, HalfBounce = false, Ssao = true, Fog = true, FogGrid = 32, Shadow = 2048, ShadowFilter = 3, LampShadow = 2048,
        },
        // (Fine shadows on Low too: coarser ones, or few reads of wide ones, left dots all over people.)
        _ => new()
        {
            Scale = 0.75f, Lod = 2.5f, Detail = 0, Ambient = 0.3f, Shadow = 4096, ShadowFilter = 3,
        },
    };

    /// <summary>
    /// This recipe with some of it changed: "splits=2,ssao=0", names as the properties are spelt, in any case; "preset=low"
    /// starts from that preset. An unknown name throws.
    /// </summary>
    public PictureRecipe With(string changes)
    {
        var made = this with { };
        foreach (var change in changes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (change.Split('=') is not [var name, var value]) throw new ArgumentException($"Not a change to the picture: {change}");
            if (name == "preset" && PictureSettings.TryParse(value, out var preset)) { made = Of(preset); continue; }
            var property = typeof(PictureRecipe).GetProperty(name, System.Reflection.BindingFlags.IgnoreCase | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                ?? throw new ArgumentException($"The picture has no {name}");
            object to = property.PropertyType == typeof(bool) ? value is "1" or "true" or "on" : Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture);
            property.SetValue(made, to);
        }
        return made;
    }

    Viewport.Msaa Samples => Msaa switch { >= 4 => Viewport.Msaa.Msaa4X, >= 2 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Disabled };

    /// <summary>
    /// Tell the engine how many samples a pixel will have, before the first mesh is loaded. It makes the card's shaders ready ahead for the number
    /// in the project's settings, whatever the window has (Godot 4.7, <c>RenderForwardClustered::update</c>): with another one there, all it made was for
    /// a picture nobody sees, and the right ones were made while the first pictures waited. The same goes for the depth of the shadow maps.
    /// </summary>
    public void Announce()
    {
        ProjectSettings.SetSetting("rendering/anti_aliasing/quality/msaa_3d", (int)Samples);
        ProjectSettings.SetSetting("rendering/lights_and_shadows/directional_shadow/16_bits", !DeepShadow);
        ProjectSettings.SetSetting("rendering/lights_and_shadows/positional_shadow/atlas_16_bits", !DeepShadow);
    }

    /// <summary>Put it on the picture: the environment's effects, the viewport's smoothing and the shadow maps. (Not the scale: <see cref="PictureSettings.SetScale"/>.)</summary>
    public void Apply(Viewport viewport, Godot.Environment env, DirectionalLight3D? sun)
    {
        FinishShader.SetDetail(Detail);
        People.Surfaces.CutOut.Spread(Msaa > 1 && !CleanCuts);
        env.SdfgiEnabled = Bounce;
        env.SdfgiCascades = Cascades;
        // The ray budget is global, so High must restore it after a change of preset.
        RenderingServer.EnvironmentSetSdfgiRayCount(FourRays
            ? RenderingServer.EnvironmentSdfgiRayCount.Count4
            : RenderingServer.EnvironmentSdfgiRayCount.Count16);
        RenderingServer.EnvironmentSetSdfgiFramesToConverge((RenderingServer.EnvironmentSdfgiFramesToConverge)Math.Clamp(BounceFrames / 5 - 1, 0, 5));
        env.SsilEnabled = Ssil;
        env.SsrEnabled = Ssr;
        env.SsaoEnabled = Ssao;
        env.VolumetricFogEnabled = Fog && Mist.Can;
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(FogGrid, FogGrid);
        env.GlowEnabled = Glow;
        if (env.Sky is { } sky) sky.RadianceSize = Radiance switch { >= 256 => Sky.RadianceSizeEnum.Size256, >= 128 => Sky.RadianceSizeEnum.Size128, _ => Sky.RadianceSizeEnum.Size64 };

        viewport.Msaa3D = Samples;
        Announce();
        viewport.ScreenSpaceAA = Smooth switch { >= 2 => Viewport.ScreenSpaceAAEnum.Smaa, 1 => Viewport.ScreenSpaceAAEnum.Fxaa, _ => Viewport.ScreenSpaceAAEnum.Disabled };
        viewport.AnisotropicFilteringLevel = Aniso switch
        {
            >= 16 => Viewport.AnisotropicFiltering.Anisotropy16X, >= 8 => Viewport.AnisotropicFiltering.Anisotropy8X, >= 4 => Viewport.AnisotropicFiltering.Anisotropy4X,
            >= 2 => Viewport.AnisotropicFiltering.Anisotropy2X, _ => Viewport.AnisotropicFiltering.Disabled,
        };
        viewport.MeshLodThreshold = Lod;
        RenderingServer.GISetUseHalfResolution(HalfBounce);
        viewport.PositionalShadowAtlasSize = LampShadow;
        viewport.PositionalShadowAtlas16Bits = !DeepShadow;
        RenderingServer.DirectionalShadowAtlasSetSize(Shadow, !DeepShadow);
        var filter = (RenderingServer.ShadowQuality)Math.Clamp(ShadowFilter, 0, 5);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(filter);
        RenderingServer.PositionalSoftShadowFilterSetQuality(filter);
        if (sun is null) return;
        // (Only what changes: given the same mode again, the engine draws the shadows anew.)
        var mode = Splits switch { >= 4 => DirectionalLight3D.ShadowMode.Parallel4Splits, >= 2 => DirectionalLight3D.ShadowMode.Parallel2Splits, _ => DirectionalLight3D.ShadowMode.Orthogonal };
        if (sun.DirectionalShadowMode != mode) sun.DirectionalShadowMode = mode;
        if (sun.DirectionalShadowSplit1 != First) sun.DirectionalShadowSplit1 = First;
        if (sun.DirectionalShadowBlendSplits != Blend) sun.DirectionalShadowBlendSplits = Blend;
        sun.ShadowBias = Bias;
        sun.ShadowNormalBias = NormalBias;
        sun.DirectionalShadowMaxDistance = ShadowReach;
    }
}
