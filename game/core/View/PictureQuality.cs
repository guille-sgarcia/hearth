namespace Hearth.View;

/// <summary>The picture presets shared by the settings panel and the renderer.</summary>
public enum PictureQuality { Low, Medium, High }

public static class PictureFiltering
{
    /// <summary>High uses 4× MSAA. The other presets smooth the final picture in a single pass.</summary>
    public static bool UsesFxaa(this PictureQuality quality) => quality is PictureQuality.Low or PictureQuality.Medium;
}
