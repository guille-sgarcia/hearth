using System.Text.Json;
using Godot;

namespace Hearth.View;

/// <summary>The picture presets (the web build's Picture panel, <c>graphics.ts</c>).</summary>
public enum PictureQuality { Low, Medium, High }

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

    /// <summary>The player, or the first start's test (<see cref="FirstPicture"/>), has settled on something.</summary>
    public static bool Kept => FileAccess.FileExists(Path);

    /// <summary>(Medium until something is settled on.)</summary>
    public PictureQuality Quality { get; set; } = PictureQuality.Medium;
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
        public string Quality { get; set; } = "medium";
        public float? Scale { get; set; }
        public bool Auto { get; set; } = true;
    }

    /// <summary>What is on the picture now.</summary>
    public static PictureRecipe Recipe { get; private set; } = PictureRecipe.Of(PictureQuality.High);

    /// <summary>
    /// How much of the sky's ambient light the picture takes (<c>Atmosphere</c> multiplies by it).
    /// Low has no SDFGI and no SSAO to shade the rooms, so the sky's full ambient lit every surface
    /// alike and the picture went flat and milky (the washed-out play stills): it takes less.
    /// </summary>
    public static float AmbientScale => Recipe.Ambient;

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

    /// <summary>Put the preset on the picture.</summary>
    public void Apply(Viewport viewport, Environment env, DirectionalLight3D? sun)
    {
        Applied = Quality;
        Put(PictureRecipe.Of(Quality), viewport, env, sun);
        Following = Scale is null && Auto;
        SetScale(viewport, Scale ?? PresetScale);
    }

    /// <summary>Put any recipe on the picture, at its own scale (the bench tries them).</summary>
    public static void Put(PictureRecipe recipe, Viewport viewport, Environment env, DirectionalLight3D? sun)
    {
        Recipe = recipe;
        recipe.Apply(viewport, env, sun);
        PresetScale = recipe.Scale;
        Following = false;
        Times++;
        SetScale(viewport, recipe.Scale);
    }
}
