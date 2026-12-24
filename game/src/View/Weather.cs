using Godot;

namespace Hearth.View;

/// <summary>The sky's kinds, as in <c>src/sim/weather.ts</c>.</summary>
public enum WeatherKind { Clear, Cloudy, Rain, Storm, Fog, Snow }

/// <summary>
/// How each kind of weather looks: the share of sun it lets through, fog
/// distances, exposure, cloud cover and how wet it leaves the street. A port of
/// the weather table, <c>skyLook</c> and <c>cloudCover</c>; the sim decides which
/// weather it is, this only says what that looks like.
/// </summary>
public readonly record struct WeatherLook(
    float Sun,
    float Gloom,
    bool Wet,
    bool Storm,
    float FogNear,
    float FogFar,
    float Exposure,
    float Cloud,
    float CloudDark)
{
    public static WeatherLook Of(WeatherKind kind) => kind switch
    {
        WeatherKind.Cloudy => new(0.74f, 0.12f, false, false, 48, 120, 0.92f, 0.68f, 0.2f),
        WeatherKind.Rain => new(0.46f, 0.28f, true, false, 26, 76, 0.8f, 0.9f, 0.6f),
        WeatherKind.Storm => new(0.3f, 0.45f, true, true, 26, 76, 0.7f, 1f, 1f),
        WeatherKind.Fog => new(0.58f, 0.16f, false, false, 8, 42, 0.88f, 0.82f, 0.1f),
        // Snow: a soft white-grey sky, the distance closing in a little, nothing wet underfoot. (Closer in, at the web
        // build's 22 and 70 m, the fog was the very grey of the snow and the far lawns went into the sky.)
        WeatherKind.Snow => new(0.6f, 0.18f, false, false, 34, 105, 0.95f, 0.92f, 0.3f),
        _ => new(1f, 0f, false, false, 48, 120, 1f, 0.32f, 0f),
    };

    /// <summary>Reads "clear", "cloudy", "fog", "rain", "storm" or "snow" (the <c>--weather=</c> flag).</summary>
    public static bool TryParse(string text, out WeatherKind kind)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "clear": kind = WeatherKind.Clear; return true;
            case "cloudy": kind = WeatherKind.Cloudy; return true;
            case "fog": kind = WeatherKind.Fog; return true;
            case "rain": kind = WeatherKind.Rain; return true;
            case "storm": kind = WeatherKind.Storm; return true;
            case "snow": kind = WeatherKind.Snow; return true;
            default: kind = WeatherKind.Clear; return false;
        }
    }
}

/// <summary>Lamps by the clock: the sim's <c>darkness</c>, read off the drawn sun.</summary>
public static class LampClock
{
    /// <summary>
    /// 0 at noon, 1 in full night, from the sun's height over the horizon (the sky
    /// <see cref="Atmosphere"/> draws), with the web build's ramp: lamps come up as the
    /// sun nears the horizon and are full once it is a little below.
    /// </summary>
    public static float Darkness(float hour)
    {
        var y = Atmosphere.SunDirection(hour).Y;
        return 1f - Mathf.Clamp((y + 0.08f) / 0.55f, 0f, 1f);
    }
}
