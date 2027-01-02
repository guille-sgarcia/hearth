namespace Hearth.View;

/// <summary>The picture presets shared by the settings panel and the renderer.</summary>
public enum PictureQuality { Low, Medium, High }

public static class PictureFiltering
{
    /// <summary>Drawing the people in nearby cabs costs extra figure builds and animation.</summary>
    public static bool ShowsCabOccupants(this PictureQuality quality, bool alwaysShow) => quality == PictureQuality.High || alwaysShow;

    /// <summary>High takes several samples a pixel. The other presets smooth the final picture in a single pass.</summary>
    public static bool UsesFxaa(this PictureQuality quality) => quality is PictureQuality.Low or PictureQuality.Medium;

    /// <summary>Number of sun shadow maps, first boundary as a share of reach, and whether to blend.</summary>
    public static (int Maps, float First, bool Blend) SunShadows(this PictureQuality quality) => quality switch
    {
        PictureQuality.Low => (2, 0.1f, false),
        PictureQuality.Medium => (2, 0.3f, false), // 15 m of 50 m keeps nearby feet in the first map.
        _ => (4, 0.1f, true),
    };
}
