using System.Text.Json;
using Godot;
using Hearth.Core.Menu;
using Hearth.Core.View;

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

    /// <summary>What the first start's test was made on (<see cref="FirstPicture"/>); null once the player has chosen.</summary>
    public PictureChoice.Trial? Trial { get; private set; }
    /// <summary>There is a file and it reads. (One another program holds counts as read: it is neither tested nor written over.)</summary>
    bool _settled;

    /// <summary>The card, the window and the power as they are now.</summary>
    public static PictureChoice.Trial Here(Viewport viewport)
    {
        var size = viewport.GetWindow().Size;
        return new(RenderingServer.GetVideoAdapterName(), size.X, size.Y, Power.OnBattery());
    }

    /// <summary>Nothing readable is settled on, or the start's own choice was made for another card, size or power.</summary>
    public bool WantsTest(Viewport viewport) => !_settled || PictureChoice.Again(Trial, Here(viewport));

    /// <summary>(Medium until something is settled on.)</summary>
    public PictureQuality Quality { get; set; } = PictureQuality.Medium;
    public bool AlwaysShowCabOccupants { get; set; }
    public static bool ShowCabOccupants { get; private set; }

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
            if (file is null) return new PictureSettings { _settled = true };
            if (JsonSerializer.Deserialize<Stored>(file.GetAsText(), Json) is not { } read) return new PictureSettings();
            var settings = new PictureSettings { _settled = System.Enum.TryParse<PictureQuality>(read.Quality, true, out var q) && System.Enum.IsDefined(q) };
            if (settings._settled) settings.Quality = q;
            if (read.Scale is > 0.25f and <= 2f) settings.Scale = read.Scale;
            settings.Auto = read.Auto;
            settings.AlwaysShowCabOccupants = read.AlwaysShowCabOccupants;
            if (read.Card is { Length: > 0 }) settings.Trial = new(read.Card, read.Width, read.Height, read.Battery);
            return settings;
        }
        catch (System.Exception)
        {
            return new PictureSettings();
        }
    }

    /// <summary>Keep them: as the player's own choice, or (<paramref name="trial"/>) as the start's, made on that machine.</summary>
    public void Save(PictureChoice.Trial? trial = null)
    {
        (Trial, _settled) = (trial, true);
        var kept = new Stored { Quality = Quality.ToString().ToLowerInvariant(), Scale = Scale, Auto = Auto, AlwaysShowCabOccupants = AlwaysShowCabOccupants, Card = trial?.Card, Width = trial?.Width ?? 0, Height = trial?.Height ?? 0, Battery = trial?.Battery ?? false };
        try { SafeFile.Write(ProjectSettings.GlobalizePath(Path), JsonSerializer.SerializeToUtf8Bytes(kept, Json)); }
        catch (System.Exception error) when (error is System.IO.IOException or System.UnauthorizedAccessException) { GD.PushWarning($"The picture settings could not be kept: {error.Message}"); }
    }

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    sealed class Stored
    {
        public string Quality { get; set; } = "medium";
        public float? Scale { get; set; }
        public bool Auto { get; set; } = true;
        public bool AlwaysShowCabOccupants { get; set; }
        public string? Card { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool Battery { get; set; }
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

    /// <summary>Tell the engine what is coming, before the first mesh is loaded (<see cref="PictureRecipe.Announce"/>).</summary>
    public void Announce() => PictureRecipe.Of(Quality).Announce();

    /// <summary>Put the preset on the picture.</summary>
    public void Apply(Viewport viewport, Environment env, DirectionalLight3D? sun)
    {
        Applied = Quality;
        ShowCabOccupants = Quality.ShowsCabOccupants(AlwaysShowCabOccupants);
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
