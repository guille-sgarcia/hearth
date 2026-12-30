using System;
using System.Text.Json;

namespace Hearth.Audio;

/// <summary>How loud each bed and the music are at a moment (linear gains 0..1), and how muffled the outside is.</summary>
public readonly record struct AmbienceMix(float Birds, float Crickets, float Wind, float Rain, float Room, float MusicDay, float MusicNight, float MuffleHz);

/// <summary>
/// Layered day-and-mood music mix (linear gains 0..1): morning, evening, and night each split into
/// a harmonic bed and a sparse melody layer that breathes in and out, plus trouble and tenderness
/// mood overlays that crossfade with what is happening on the lane.
/// </summary>
public readonly record struct MusicMix(
    float MorningBed, float MorningMelody,
    float EveningBed, float EveningMelody,
    float NightBed, float NightMelody,
    float Trouble, float Tenderness);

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

    /// <summary>Hard cap on simultaneous speaking/reacting voices so crowded rooms stay warm and legible.</summary>
    public const int MaxSimultaneousVoices = 3;

    /// <summary>Hard cap on simultaneous ongoing activity sounds so busy houses stay cozy, never cluttered.</summary>
    public const int MaxSimultaneousActivities = 4;

    /// <summary>Gentle crowd attenuation (dB) when multiple ongoing activities sound together.</summary>
    public static float CrowdDuckDb(int activeCount) => activeCount switch
    {
        <= 2 => 0f,
        3 => -1.5f,
        4 => -3.0f,
        _ => -4.5f,
    };

    /// <summary>
    /// Phase-locked playback offset (seconds) for any music layer from one shared transport clock so
    /// paired bed and melody tracks always lock onto the exact same beat.
    /// </summary>
    public static float SharedMusicOffset(double musicClockSec, double streamLengthSec)
    {
        if (streamLengthSec <= 0.01 || !double.IsFinite(musicClockSec)) return 0f;
        double mod = musicClockSec % streamLengthSec;
        if (mod < 0) mod += streamLengthSec;
        return (float)mod;
    }

    /// <summary>
    /// Shortest signed circular phase error (seconds, in [-length/2, +length/2]) of a looping track at
    /// <paramref name="actualPos"/> relative to <paramref name="targetPos"/>. Positive means ahead of clock.
    /// </summary>
    public static double MusicPhaseError(double actualPos, double targetPos, double streamLengthSec)
    {
        if (streamLengthSec <= 0.01) return 0;
        double diff = (actualPos - targetPos) % streamLengthSec;
        if (diff > streamLengthSec * 0.5) diff -= streamLengthSec;
        else if (diff < -streamLengthSec * 0.5) diff += streamLengthSec;
        return diff;
    }

    /// <summary>
    /// Gentle drift-correction servo for paired looping music layers:
    /// deadband within 12 ms (PitchScale = 1), tiny inaudible pitch nudge (±0.5% max, &lt; 9 cents) for
    /// 12–220 ms drift, or hard resync seek if drift exceeds 220 ms (e.g. after audio device hiccup).
    /// </summary>
    public static float MusicDriftPitchScale(double actualPos, double targetPos, double streamLengthSec, out bool shouldSeek)
    {
        double err = MusicPhaseError(actualPos, targetPos, streamLengthSec);
        double abs = Math.Abs(err);
        if (abs > 0.22)
        {
            shouldSeek = true;
            return 1.0f;
        }
        shouldSeek = false;
        if (abs <= 0.012) return 1.0f;
        // Ahead (err > 0) -> slow down slightly (< 1); behind (err < 0) -> speed up slightly (> 1).
        return (float)Math.Clamp(1.0 - err * 0.035, 0.995, 1.005);
    }

    /// <summary>How the simulation clock is currently advancing relative to normal 1x play.</summary>
    public enum PlaybackPace { Paused, Normal, Fast, Skip }

    /// <summary>
    /// Classify simulation playback speed so soundscape fades voices/activities on pause, suppresses
    /// skipped events during fast-forward (3x/6x) or time-skips, and scales timers cleanly at normal pace.
    /// </summary>
    public static PlaybackPace ClassifyPace(double timeScale, double pace, double simMinuteDelta, double defaultTimeScale = 1.5)
    {
        if (timeScale <= 0 || pace <= 0) return PlaybackPace.Paused;
        if (simMinuteDelta > 5.0 || simMinuteDelta < -0.01) return PlaybackPace.Skip;
        double speed = (timeScale * pace) / Math.Max(0.1, defaultTimeScale);
        if (speed > 1.8) return PlaybackPace.Fast;
        return PlaybackPace.Normal;
    }

    /// <summary>
    /// How loud a person's voice or vocal reaction is at <paramref name="distance"/> metres from the listener:
    /// clear near the camera, tapering smoothly across the house/street, silent past <paramref name="far"/>.
    /// </summary>
    public static float VoiceGain(float distance, bool own = false, float far = 18f)
    {
        if (distance >= far) return 0;
        float d = MathF.Max(0, distance);
        float fall = 1f / (1f + MathF.Max(0, d - 2.2f) * 0.28f);
        float edge = 1f - Smooth(far * 0.68f, far, d);
        return Math.Clamp((own ? 1.0f : 0.88f) * fall * edge, 0f, 1f);
    }

    /// <summary>
    /// How loud an activity sound (cooking, guitar, shower, knock, etc.) is at <paramref name="distance"/> metres.
    /// </summary>
    public static float ActivityGain(float distance, float far = 18f)
    {
        if (distance >= far) return 0;
        float d = MathF.Max(0, distance);
        float fall = 1f / (1f + MathF.Max(0, d - 1.8f) * 0.34f);
        float edge = 1f - Smooth(far * 0.65f, far, d);
        return Math.Clamp(fall * edge, 0f, 1f);
    }

    /// <summary>
    /// Time-of-day and mood crossfade weights for the layered score:
    /// Morning (5:00-17:30), Evening (15:30-22:30), Night (21:00-7:00), normalized so the three
    /// base beds always sum to 1 across the 24-hour boundary, plus <paramref name="trouble"/> (0..1)
    /// and <paramref name="tenderness"/> (0..1) overlays and a slow <paramref name="breathSeconds"/>
    /// melodic rest cycle so the score feels sparse and never repetitive.
    /// </summary>
    public static MusicMix MusicLayers(float hour, float trouble, float tenderness, double breathSeconds = 0)
    {
        hour = ((hour % 24) + 24) % 24;
        trouble = Math.Clamp(trouble, 0, 1);
        tenderness = Math.Clamp(tenderness, 0, 1);

        // Smooth partition of the 24-hour day into Morning, Evening, Night (always sums to 1).
        float dawn = Smooth(5.0f, 7.0f, hour);          // 0 -> 1 between 5 and 7
        float toEvening = Smooth(15.5f, 18.0f, hour);   // 0 -> 1 between 15:30 and 18:00
        float toNight = Smooth(20.5f, 22.5f, hour);     // 0 -> 1 between 20:30 and 22:30

        float morning = dawn * (1f - toEvening);
        float evening = dawn * toEvening * (1f - toNight);
        float night = Math.Clamp(1f - morning - evening, 0f, 1f);

        // Trouble takes harmonic precedence over tenderness so contrasting mood layers don't clash.
        float tender = tenderness * (1f - trouble * 0.85f);

        // Slow multi-minute breathing on melody layers (never drops completely dead, gently swells & rests).
        float breathM = 0.62f + 0.38f * MathF.Sin((float)(breathSeconds * 2 * Math.PI / 137.0) + 0.4f);
        float breathE = 0.60f + 0.40f * MathF.Sin((float)(breathSeconds * 2 * Math.PI / 163.0) + 1.9f);
        float breathN = 0.55f + 0.45f * MathF.Sin((float)(breathSeconds * 2 * Math.PI / 191.0) + 3.1f);

        // When trouble rises, duck bright day/evening melodies so the dark layer speaks cleanly.
        float moodDuck = 1f - 0.55f * trouble - 0.25f * tender;
        float bedDuck = 1f - 0.28f * trouble - 0.15f * tender;

        return new MusicMix(
            MorningBed: Math.Clamp(morning * bedDuck, 0, 1),
            MorningMelody: Math.Clamp(morning * breathM * moodDuck, 0, 1),
            EveningBed: Math.Clamp(evening * bedDuck, 0, 1),
            EveningMelody: Math.Clamp(evening * breathE * moodDuck, 0, 1),
            NightBed: Math.Clamp(night * bedDuck, 0, 1),
            NightMelody: Math.Clamp(night * breathN * moodDuck, 0, 1),
            Trouble: Math.Clamp(trouble * 0.85f, 0, 1),
            Tenderness: Math.Clamp(tender * 0.80f, 0, 1));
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

    /// <summary>Read settings; anything missing or out of range falls back to the default (old saves load cleanly).</summary>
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
