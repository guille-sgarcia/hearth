using System;
using System.Text.Json;

namespace Hearth.Audio;

/// <summary>How loud each bed and the music are at a moment (linear gains 0..1), and how muffled the outside is.</summary>
public readonly record struct AmbienceMix(float Birds, float Crickets, float Wind, float Rain, float Room, float MusicDay, float MusicNight, float MuffleHz);

/// <summary>
/// The soundscape's rules, Godot-free so they are tested: birds at dawn and through the day, crickets
/// at night, wind with the wind's strength, rain with the rain, a room's hush indoors where the outside
/// is heard through the walls, and the music turning from its day tune to its night tune with the light.
/// </summary>
public static class SoundRules
{
    static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>1 in daylight, 0 at night, easing through dawn (5-7) and dusk (18.5-20.5).</summary>
    public static float Daylight(float hour)
    {
        hour = ((hour % 24) + 24) % 24;
        return Smooth(5, 7, hour) * (1 - Smooth(18.5f, 20.5f, hour));
    }

    /// <summary>Birdsong through the day: loudest at the dawn chorus, quieter at midday, a little again before dusk.</summary>
    public static float Birdsong(float hour)
    {
        hour = ((hour % 24) + 24) % 24;
        float day = Smooth(4.8f, 6, hour) * (1 - Smooth(19.3f, 20.6f, hour));
        float dawn = MathF.Exp(-MathF.Pow((hour - 6.8f) / 1.4f, 2));
        float evening = MathF.Exp(-MathF.Pow((hour - 18.2f) / 1.2f, 2));
        return Math.Clamp(day * (0.5f + 0.5f * dawn + 0.3f * evening), 0, 1);
    }

    /// <summary>Crickets: from dusk to before dawn.</summary>
    public static float Crickets(float hour)
    {
        hour = ((hour % 24) + 24) % 24;
        return Math.Max(Smooth(19.5f, 21.5f, hour), 1 - Smooth(3.5f, 5.5f, hour));
    }

    /// <summary>How hard it rains for a kind of weather (the sim's name): 0..1.</summary>
    public static float RainOf(string weather) => weather switch { "rain" => 0.7f, "storm" => 1, _ => 0 };

    /// <summary>
    /// The mix at <paramref name="hour"/> with <paramref name="rain"/> (0..1), a wind of <paramref name="wind"/> m/s,
    /// and the listener <paramref name="indoors"/> (0 out in the street, 1 inside a closed house).
    /// </summary>
    public static AmbienceMix Mix(float hour, float rain, float wind, float indoors)
    {
        rain = Math.Clamp(rain, 0, 1);
        indoors = Math.Clamp(indoors, 0, 1);
        float gale = Math.Clamp((wind - 4) / 6, 0, 1);
        float birds = Birdsong(hour) * (1 - 0.85f * rain) * (1 - 0.7f * gale);
        float crickets = Crickets(hour) * (1 - 0.9f * rain) * (1 - 0.6f * gale);
        // Always a little air moving; more with the wind, most in a storm.
        float air = 0.12f + 0.88f * MathF.Pow(Math.Clamp(wind / 8, 0, 1), 0.8f);
        // Through the walls the outside is quieter as well as muffled.
        float through = 1 - 0.5f * indoors;
        float day = Daylight(hour);
        return new AmbienceMix(
            Birds: birds * through,
            Crickets: crickets * through,
            Wind: air * (1 - 0.35f * indoors) * through,
            Rain: rain * (1 - 0.2f * indoors),
            Room: 0.55f * indoors,
            MusicDay: day,
            MusicNight: 1 - day,
            MuffleHz: Muffle(indoors));
    }

    /// <summary>The low-pass the outside is heard through: open air at 0, a closed house at 1 (log-spaced).</summary>
    public static float Muffle(float indoors) => MathF.Exp(MathF.Log(20000) + (MathF.Log(900) - MathF.Log(20000)) * Math.Clamp(indoors, 0, 1));

    /// <summary>Linear gain to decibels (silence is -80).</summary>
    public static float Db(float linear) => linear <= 1e-4f ? -80 : 20 * MathF.Log10(linear);

    /// <summary>
    /// What a step sounds like on a surface, from where the foot is (a closed house or an upper story)
    /// and the name of the ground's material.
    /// </summary>
    public static string Surface(bool indoors, string? material)
    {
        if (indoors) return "floor";
        var m = material ?? "";
        bool Has(string part) => m.Contains(part, StringComparison.OrdinalIgnoreCase);
        if (Has("Lawn") || Has("Grass") || Has("Field") || Has("Garden") || Has("Soil")) return "grass";
        if (Has("Floor") || Has("Wood") || Has("Deck") || Has("Porch") || Has("Inside") || Has("Rug")) return "floor";
        return "street";
    }

    /// <summary>
    /// How loud a footstep is: the played person's own a little louder, others falling off past a few
    /// metres from the listener, nothing past <paramref name="far"/>.
    /// </summary>
    public static float StepGain(float distance, bool own, float far = 16)
    {
        if (distance >= far) return 0;
        float fall = 1 / (1 + MathF.Max(0, distance - 2) * 0.35f);
        float edge = 1 - Smooth(far * 0.7f, far, distance);
        return (own ? 0.9f : 0.6f) * fall * edge;
    }
}

/// <summary>The player's volumes, 0..1 each, kept in <c>user://sound.json</c>. Quiet by default.</summary>
public sealed class SoundSettings
{
    public float Master { get; set; } = 0.8f;
    public float Music { get; set; } = 0.4f;
    public float Ambience { get; set; } = 0.6f;
    public float Voice { get; set; } = 0.75f;
    public float Activity { get; set; } = 0.65f;
    public float Effects { get; set; } = 0.7f;
    public float Interface { get; set; } = 0.5f;

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Read settings; anything missing or out of range falls back to the default.</summary>
    public static SoundSettings FromJson(string? text)
    {
        var d = new SoundSettings();
        if (string.IsNullOrWhiteSpace(text)) return d;
        try
        {
            var s = JsonSerializer.Deserialize<SoundSettings>(text, Json) ?? d;
            static float Ok(float v, float fallback) => float.IsFinite(v) && v >= 0 && v <= 1 ? v : fallback;
            s.Master = Ok(s.Master, d.Master);
            s.Music = Ok(s.Music, d.Music);
            s.Ambience = Ok(s.Ambience, d.Ambience);
            s.Voice = Ok(s.Voice, d.Voice);
            s.Activity = Ok(s.Activity, d.Activity);
            s.Effects = Ok(s.Effects, d.Effects);
            s.Interface = Ok(s.Interface, d.Interface);
            return s;
        }
        catch (JsonException)
        {
            return d;
        }
    }

    /// <summary>The bus volume (dB) for a slider: a perceptual curve, so the middle of the slider sounds like the middle.</summary>
    public static float BusDb(float slider) => SoundRules.Db(slider * slider);
}
