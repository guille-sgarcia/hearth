using System;

namespace Hearth.Audio;

/// <summary>
/// A vowel's acoustic target in the adult-male baseline vocal tract (Hz), anchored to published
/// averages from Hillenbrand et al. (1995) and Peterson &amp; Barney (1952), together with its
/// visible lip shape for <see cref="Hearth.Anim.Babble"/>.
/// </summary>
public readonly record struct VowelTarget(
    string Symbol,
    float F1, float F2, float F3, float F4,
    float B1, float B2, float B3, float B4,
    float Jaw, float Round, float Wide);

/// <summary>
/// One person's lifelong voice parameters: fundamental frequency, vocal tract length scaling
/// (applied to formants F1-F4 with anatomical non-uniformity per Fant 1966), glottal warmth,
/// breathiness, natural micro-perturbation (jitter/shimmer), and speaking pace.
/// Derived deterministically from id, age/life-stage, frame, and body build so it stays steady
/// for life across saves, outfits, and moods.
/// </summary>
public readonly record struct VoiceProfile(
    float BaseF0,
    float FormantScale,
    float F1Scale,
    float OpenQuotient,
    float SpectralTilt,
    float Breathiness,
    float Jitter,
    float Shimmer,
    float Rate,
    float Warmth,
    float VibratoDepth,
    float VibratoRate,
    uint Seed);

/// <summary>
/// Deterministic voice identity and published vowel formant table (Godot-free).
/// </summary>
public static class VoiceIdentity
{
    /// <summary>
    /// Eight warm vowels anchored to Hillenbrand et al. (1995) / Peterson &amp; Barney (1952) adult male
    /// formant frequencies (Hz) with realistic Klatt (1980) / Hawks &amp; Miller (1995) bandwidths.
    /// </summary>
    public static readonly VowelTarget[] Vowels =
    {
        // Symbol  F1    F2     F3     F4     B1   B2    B3    B4    Jaw    Round  Wide
        new("i",  342, 2322, 3000, 3650,  60,  90, 140, 220, 0.24f, 0.00f, 0.65f), // heed
        new("e",  476, 2089, 2691, 3550,  68,  95, 145, 220, 0.42f, 0.00f, 0.48f), // head / hayed
        new("ae", 588, 1952, 2601, 3550,  78, 105, 150, 220, 0.58f, 0.00f, 0.36f), // had
        new("a",  768, 1333, 2522, 3500,  85, 100, 150, 220, 0.72f, 0.05f, 0.12f), // hod
        new("aw", 652,  997, 2538, 3450,  80,  92, 145, 220, 0.62f, 0.45f, 0.00f), // hawed
        new("o",  497,  910, 2459, 3400,  72,  88, 140, 220, 0.46f, 0.70f, 0.00f), // hoed
        new("u",  378,  997, 2343, 3350,  65,  88, 140, 220, 0.26f, 0.88f, 0.00f), // who'd
        new("uh", 550, 1350, 2480, 3500,  75,  95, 145, 220, 0.48f, 0.12f, 0.10f), // hud / schwa
    };

    public static VowelTarget Vowel(string symbol)
    {
        foreach (var v in Vowels) if (v.Symbol == symbol) return v;
        return Vowels[7];
    }

    /// <summary>
    /// Stable cache key over every attribute that shapes a person's voice (life stage, frame, and all
    /// five body build sliders). If any of these changes (aging up, makeover), the cached profile refreshes.
    /// </summary>
    public static string KeyOf(
        string? lifeStage,
        string? frame,
        double height = 0.5,
        double weight = 0.4,
        double muscle = 0.4,
        double chest = 0.5,
        double shoulders = 0.5) =>
        $"{(lifeStage ?? "adult").ToLowerInvariant()}|{(frame ?? "feminine").ToLowerInvariant()}|{(int)Math.Round(Math.Clamp(height, 0, 1) * 1000)}|{(int)Math.Round(Math.Clamp(weight, 0, 1) * 1000)}|{(int)Math.Round(Math.Clamp(muscle, 0, 1) * 1000)}|{(int)Math.Round(Math.Clamp(chest, 0, 1) * 1000)}|{(int)Math.Round(Math.Clamp(shoulders, 0, 1) * 1000)}";

    /// <summary>
    /// Compute a person's steady voice profile from their permanent traits: id, life stage
    /// ("infant", "child", "teen", "young", "adult", "elder"), frame ("masculine" or "feminine"),
    /// and body build sliders (0..1, 0.5 mid).
    /// </summary>
    public static VoiceProfile For(
        string id,
        string? lifeStage,
        string? frame,
        double height = 0.5,
        double weight = 0.4,
        double muscle = 0.4,
        double chest = 0.5,
        double shoulders = 0.5)
    {
        uint h0 = Hash(id ?? "person", 0x9E3779B9u);
        uint h1 = Hash(id ?? "person", 0x85EBCA6Bu);
        uint h2 = Hash(id ?? "person", 0xC2B2AE35u);
        uint h3 = Hash(id ?? "person", 0x27D4EB2Fu);

        // Deterministic personal traits in [-1, 1], independent of life stage or clothing.
        float pPitch = UnitSigned(h0);
        float pTract = UnitSigned(h1);
        float pBreath = UnitSigned(h2);
        float pRate = UnitSigned(h3);

        bool masc = string.Equals(frame, "masculine", StringComparison.OrdinalIgnoreCase);
        float ht = (float)Math.Clamp(height, 0, 1) - 0.5f;
        float wt = (float)Math.Clamp(weight, 0, 1) - 0.5f;
        float mu = (float)Math.Clamp(muscle, 0, 1) - 0.5f;
        float ch = (float)Math.Clamp(chest, 0, 1) - 0.5f;
        float sh = (float)Math.Clamp(shoulders, 0, 1) - 0.5f;

        // Larger frame/height/chest -> longer vocal tract & slightly deeper fundamental.
        float size = ht * 0.50f + ch * 0.22f + sh * 0.16f + wt * 0.08f + mu * 0.04f;
        float stage = NormalizeStage(lifeStage);

        float baseF0;
        float tractScale;
        float f1Scale;
        float breath;
        float jitter;
        float shimmer;
        float rate;
        float openQ;
        float tilt;
        float vibDepth;
        float vibRate;

        switch (stage)
        {
            case 0: // infant (< 2 yr)
                baseF0 = 415f * (1f + pPitch * 0.08f);
                tractScale = 1.72f * (1f + pTract * 0.04f);
                f1Scale = tractScale * 1.02f;
                breath = 0.09f;
                jitter = 0.008f;
                shimmer = 0.025f;
                rate = 0.95f;
                openQ = 0.62f;
                tilt = 0.35f;
                vibDepth = 0.012f;
                vibRate = 6.2f;
                break;

            case 1: // child
                baseF0 = (masc ? 255f : 272f) * (1f - size * 0.06f + pPitch * 0.08f);
                tractScale = (masc ? 1.38f : 1.43f) * (1f - size * 0.05f + pTract * 0.035f);
                f1Scale = tractScale * 1.03f;
                breath = 0.08f + 0.03f * pBreath;
                jitter = 0.005f;
                shimmer = 0.018f;
                rate = 1.06f + 0.07f * pRate;
                openQ = 0.64f;
                tilt = 0.40f;
                vibDepth = 0.006f;
                vibRate = 5.6f;
                break;

            case 2: // teen
                baseF0 = (masc ? 136f : 216f) * (1f - size * 0.09f + pPitch * 0.09f);
                tractScale = (masc ? 1.05f : 1.21f) * (1f - size * 0.06f + pTract * 0.035f);
                f1Scale = tractScale * (masc ? 1.01f : 1.04f);
                breath = (masc ? 0.075f : 0.105f) + 0.035f * pBreath;
                jitter = 0.006f;
                shimmer = 0.020f;
                rate = 1.04f + 0.08f * pRate;
                openQ = masc ? 0.56f : 0.64f;
                tilt = masc ? 0.34f : 0.44f;
                vibDepth = 0.007f;
                vibRate = 5.4f;
                break;

            case 3: // young adult
                baseF0 = (masc ? 118f : 208f) * (1f - size * 0.10f + pPitch * 0.10f);
                tractScale = (masc ? 1.00f : 1.18f) * (1f - size * 0.07f + pTract * 0.035f);
                f1Scale = tractScale * (masc ? 1.00f : 1.04f);
                breath = (masc ? 0.065f : 0.095f) + 0.035f * pBreath;
                jitter = 0.005f;
                shimmer = 0.018f;
                rate = 1.02f + 0.08f * pRate;
                openQ = masc ? 0.55f : 0.63f;
                tilt = masc ? 0.33f : 0.42f;
                vibDepth = 0.008f;
                vibRate = 5.3f;
                break;

            case 5: // elder (natural aging: slower, subtle vocal tremor, slightly breathier)
                baseF0 = (masc ? 123f : 186f) * (1f - size * 0.10f + pPitch * 0.10f);
                tractScale = (masc ? 0.99f : 1.15f) * (1f - size * 0.07f + pTract * 0.035f);
                f1Scale = tractScale * (masc ? 0.99f : 1.03f);
                breath = (masc ? 0.105f : 0.125f) + 0.04f * pBreath;
                jitter = 0.012f;
                shimmer = 0.032f;
                rate = 0.88f + 0.07f * pRate;
                openQ = masc ? 0.60f : 0.66f;
                tilt = masc ? 0.42f : 0.48f;
                vibDepth = 0.016f;
                vibRate = 4.9f;
                break;

            default: // adult
                baseF0 = (masc ? 114f : 202f) * (1f - size * 0.10f + pPitch * 0.10f);
                tractScale = (masc ? 1.00f : 1.17f) * (1f - size * 0.07f + pTract * 0.035f);
                f1Scale = tractScale * (masc ? 1.00f : 1.04f);
                breath = (masc ? 0.068f : 0.095f) + 0.035f * pBreath;
                jitter = 0.0055f;
                shimmer = 0.020f;
                rate = 0.98f + 0.08f * pRate;
                openQ = masc ? 0.55f : 0.63f;
                tilt = masc ? 0.34f : 0.42f;
                vibDepth = 0.009f;
                vibRate = 5.2f;
                break;
        }

        // Fuller chest/weight gives warmer low-mid resonance.
        float warmth = Math.Clamp(0.55f + wt * 0.22f + ch * 0.18f + (masc ? 0.08f : -0.04f), 0.25f, 0.95f);

        return new VoiceProfile(
            BaseF0: Math.Clamp(baseF0, 78f, 480f),
            FormantScale: Math.Clamp(tractScale, 0.86f, 1.85f),
            F1Scale: Math.Clamp(f1Scale, 0.86f, 1.90f),
            OpenQuotient: Math.Clamp(openQ, 0.42f, 0.78f),
            SpectralTilt: Math.Clamp(tilt, 0.18f, 0.65f),
            Breathiness: Math.Clamp(breath, 0.03f, 0.25f),
            Jitter: jitter,
            Shimmer: shimmer,
            Rate: Math.Clamp(rate, 0.75f, 1.25f),
            Warmth: warmth,
            VibratoDepth: vibDepth,
            VibratoRate: vibRate,
            Seed: h0);
    }

    static float NormalizeStage(string? stage) => (stage ?? "adult").ToLowerInvariant() switch
    {
        "infant" or "baby" => 0,
        "child" or "toddler" => 1,
        "teen" => 2,
        "young" => 3,
        "elder" => 5,
        _ => 4,
    };

    static float UnitSigned(uint h) => (h & 0xFFFF) / 32767.5f - 1f;

    public static uint Hash(string s, uint salt)
    {
        uint h = 2166136261u ^ salt;
        foreach (char c in s)
        {
            h ^= c;
            h *= 16777619u;
        }
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return h;
    }
}
