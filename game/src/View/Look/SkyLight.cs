using Godot;

namespace Hearth.View;

/// <summary>
/// The light of an hour and a weather, all of it in linear colours: the sky's, the sun's, the clouds', the haze's, and how
/// wide the lens stands open. Keyed on the sun's height over the horizon (its sine), so any season's day runs through the
/// same dawn, morning, noon, golden hour, dusk and night, and eased between the keys, so nothing jumps.
/// </summary>
public readonly record struct SkyLight(
    Color Zenith, Color Horizon, Color Sunward, Color Sun, float SunEnergy, float Ambient, float Exposure,
    Color CloudLit, Color CloudShade, Color Haze, float Night)
{
    readonly record struct Key(float Up, string Zenith, string Horizon, string Sunward, string Sun, float SunEnergy, float Ambient, float Exposure, float Sky, string Lit, string Shade);

    static readonly Key[] Keys =
    {
        // Full night: ink blue with a paler rim over the sea, never black.
        new(-0.30f, "#0a1230", "#1f2f55", "#243560", "#ff8a4a", 0f, 0.85f, 1.55f, 0.55f, "#3c4a6e", "#151d38"),
        // The last of dusk: violet above, a rose band where the sun went.
        new(-0.09f, "#27356d", "#7d6a92", "#e0815f", "#ff7238", 0f, 0.95f, 1.35f, 0.62f, "#c77f86", "#3b3f69"),
        // On the horizon.
        new(0.02f, "#3f62a8", "#d3a08f", "#ffa257", "#ff7a34", 0.9f, 0.95f, 1.15f, 0.80f, "#ffb58a", "#6f6b95"),
        // Golden hour.
        new(0.20f, "#3a74c2", "#d9cdbd", "#ffd08c", "#ffae62", 3.3f, 0.95f, 1.18f, 1.0f, "#ffe2b8", "#9c98b4"),
        // Morning and afternoon.
        new(0.50f, "#2872cf", "#aed0ec", "#efe2c6", "#ffdcab", 2.8f, 0.85f, 0.90f, 1.0f, "#fff4e2", "#a3b2c8"),
        // Noon.
        new(0.90f, "#1f6bd0", "#a3cdf0", "#c9e0ee", "#ffeccd", 2.7f, 0.85f, 0.86f, 1.0f, "#ffffff", "#a9bace"),
    };

    static Color C(string hex) => new Color(hex).SrgbToLinear();

    static Color Scale(Color c, float k) => new(c.R * k, c.G * k, c.B * k);

    /// <summary>The clear sky with the sun this high (the sine of its height).</summary>
    public static SkyLight Clear(float up)
    {
        var i = 0;
        while (i < Keys.Length - 2 && up > Keys[i + 1].Up) i++;
        var (a, b) = (Keys[i], Keys[i + 1]);
        var t = Mathf.Clamp((up - a.Up) / (b.Up - a.Up), 0f, 1f);
        t = t * t * (3 - 2 * t);
        Color Mix(string x, string y) => C(x).Lerp(C(y), t);
        float Of(float x, float y) => Mathf.Lerp(x, y, t);
        var sky = Of(a.Sky, b.Sky);
        var horizon = Scale(Mix(a.Horizon, b.Horizon), sky);
        var sunward = Scale(Mix(a.Sunward, b.Sunward), sky);
        return new SkyLight(Scale(Mix(a.Zenith, b.Zenith), sky), horizon, sunward, Mix(a.Sun, b.Sun), Of(a.SunEnergy, b.SunEnergy), Of(a.Ambient, b.Ambient), Of(a.Exposure, b.Exposure),
            Scale(Mix(a.Lit, b.Lit), sky), Scale(Mix(a.Shade, b.Shade), sky), horizon.Lerp(sunward, 0.35f), 1 - Mathf.SmoothStep(-0.20f, -0.05f, up));
    }

    /// <summary>
    /// The sky under a weather: how far it goes to grey, that grey (dark under a storm, white in fog), and the share of sun let through.
    /// </summary>
    public readonly record struct Cover(float Grey, Color Above, Color Along, float Sun, float Ambient, float Exposure)
    {
        public Cover Toward(Cover to, float t) => new(Mathf.Lerp(Grey, to.Grey, t), Above.Lerp(to.Above, t), Along.Lerp(to.Along, t), Mathf.Lerp(Sun, to.Sun, t), Mathf.Lerp(Ambient, to.Ambient, t), Mathf.Lerp(Exposure, to.Exposure, t));
    }

    public static Cover CoverOf(WeatherKind kind) => kind switch
    {
        WeatherKind.Cloudy => new(0.72f, C("#8397ad"), C("#ccd5dc"), 0.42f, 1.0f, 1.02f),
        WeatherKind.Rain => new(0.94f, C("#74859a"), C("#aab6bf"), 0.16f, 1.45f, 1.3f),
        WeatherKind.Storm => new(0.97f, C("#465363"), C("#828e97"), 0.07f, 1.4f, 1.25f),
        WeatherKind.Fog => new(0.93f, C("#aebac3"), C("#ced5d8"), 0.20f, 1.0f, 0.98f),
        WeatherKind.Snow => new(0.90f, C("#98a5b4"), C("#d5dbe2"), 0.30f, 0.85f, 0.92f),
        _ => new(0f, C("#8397ad"), C("#ccd5dc"), 1f, 1f, 1f),
    };

    public SkyLight Under(Cover cover)
    {
        // The grey takes the hour's light: at dusk it keeps a trace of the band's colour, at night it is nearly dark.
        var level = Mathf.Clamp(Horizon.R * 0.25f + Horizon.G * 0.6f + Horizon.B * 0.15f, 0, 1) / 0.66f;
        Color Grey(Color c, Color own) => Scale(c, level).Lerp(Scale(own, 0.6f), 0.18f * (1 - Mathf.Min(level, 1)) + 0.04f);
        var above = Zenith.Lerp(Grey(cover.Above, Zenith), cover.Grey);
        var along = Horizon.Lerp(Grey(cover.Along, Horizon), cover.Grey);
        var sunward = Sunward.Lerp(Grey(cover.Along, Sunward), cover.Grey);
        var pale = new Color(0.86f, 0.9f, 0.95f);
        return this with
        {
            Zenith = above,
            Horizon = along,
            Sunward = sunward,
            Sun = Sun.Lerp(pale, cover.Grey * 0.55f),
            SunEnergy = SunEnergy * cover.Sun,
            Ambient = Ambient * cover.Ambient,
            Exposure = Exposure * cover.Exposure,
            CloudLit = CloudLit.Lerp(Scale(along, 1.06f), cover.Grey),
            CloudShade = CloudShade.Lerp(Scale(above, 0.86f), cover.Grey),
            Haze = Haze.Lerp(along, cover.Grey),
        };
    }
}
