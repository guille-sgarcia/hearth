using System;
using System.Collections.Generic;

namespace Hearth.Audio;

/// <summary>High-level prosodic intent derived from conversation topic, tone, mood, and reaction.</summary>
public enum ProsodyKind
{
    Neutral,
    Question,
    Angry,
    Sad,
    Cheerful,
    Tender,
    Gossip,
    Surprised,
    Awkward,
}

/// <summary>Non-verbal voice reaction kinds tied to acts, conversation beats, and emotions.</summary>
public enum VoiceReactionKind
{
    Laugh,
    Giggle,
    Sigh,
    Gasp,
    Sob,
    Yawn,
    Hum,
    Grumble,
    BabyCry,
    BabyCoo,
}

/// <summary>A consonant or vowel segment within a planned syllable.</summary>
public enum ConsonantKind
{
    None,
    // Voiced & voiceless plosives
    P, B, T, D, K, G,
    // Fricatives
    S, Sh, F, V, H,
    // Nasals
    M, N,
    // Liquids & glides
    L, R, W, Y,
}

/// <summary>One syllable in an invented-language utterance with its onset, vowel nucleus, optional coda, timing, and pitch targets.</summary>
public readonly record struct SyllableSpec(
    ConsonantKind Onset,
    string Vowel,
    string? GlideVowel,
    ConsonantKind Coda,
    float DurationSec,
    float PauseAfterSec,
    float PitchStartMul,
    float PitchPeakMul,
    float PitchEndMul,
    float Loudness,
    float BreathAdd,
    float Tension);

/// <summary>A complete planned phrase in Hearth's invented spoken language.</summary>
public sealed record UtterancePlan(
    ProsodyKind Prosody,
    SyllableSpec[] Syllables,
    float GainMul,
    float BreathMul,
    float TensionMul,
    float RateMul)
{
    public float TotalDurationSec
    {
        get
        {
            float sum = 0;
            foreach (var s in Syllables) sum += s.DurationSec + s.PauseAfterSec;
            return sum;
        }
    }
}

/// <summary>
/// Hearth's invented spoken language ("Hearthish"): warm, sonorant-rich phonotactics (CV, CVN, V,
/// occasional diphthongs) with realistic prosodic contours driven by conversation topic, tone,
/// emotion, and reaction. Godot-free so every prosody rule is tested.
/// </summary>
public static class SpeechLanguage
{
    // Warm, natural-sounding consonant pools weighted toward sonorants (m, n, l, r, v, w) and soft stops.
    static readonly ConsonantKind[] WarmOnsets =
    {
        ConsonantKind.M, ConsonantKind.N, ConsonantKind.L, ConsonantKind.R,
        ConsonantKind.V, ConsonantKind.W, ConsonantKind.Y, ConsonantKind.H,
        ConsonantKind.B, ConsonantKind.D, ConsonantKind.G,
        ConsonantKind.P, ConsonantKind.T, ConsonantKind.K,
        ConsonantKind.S, ConsonantKind.F, ConsonantKind.Sh,
        ConsonantKind.None, ConsonantKind.None,
    };

    static readonly ConsonantKind[] CrispOnsets =
    {
        ConsonantKind.K, ConsonantKind.T, ConsonantKind.P, ConsonantKind.D,
        ConsonantKind.G, ConsonantKind.B, ConsonantKind.S, ConsonantKind.Sh,
        ConsonantKind.R, ConsonantKind.N, ConsonantKind.M, ConsonantKind.F,
    };

    static readonly ConsonantKind[] SoftCodas =
    {
        ConsonantKind.None, ConsonantKind.None, ConsonantKind.None, ConsonantKind.None,
        ConsonantKind.N, ConsonantKind.M, ConsonantKind.L, ConsonantKind.R, ConsonantKind.S,
    };

    static readonly string[] WarmVowels = { "a", "o", "e", "u", "i", "aw", "uh", "a", "e", "o" };
    static readonly string[] BrightVowels = { "i", "e", "a", "ae", "o", "e", "i", "a" };
    static readonly string[] DarkVowels = { "o", "u", "aw", "uh", "a", "o", "uh" };

    /// <summary>
    /// Map the sim's conversation topic, tone, emotion, and listener reaction to a prosodic contour.
    /// </summary>
    public static ProsodyKind ClassifyProsody(
        string? topic,
        string? tone,
        string? emotion,
        double emotionStrength,
        string? reaction,
        bool isSpeaker,
        uint seed)
    {
        // Strong conversation tone overrides first.
        if (tone is "fight" or "breakup") return ProsodyKind.Angry;
        if (tone is "apology") return ProsodyKind.Sad;
        if (tone is "fond" or "kiss" or "partner" or "movein" or "confide") return ProsodyKind.Tender;

        // Listener backchannel reaction prosody.
        if (!isSpeaker && !string.IsNullOrEmpty(reaction))
        {
            return reaction switch
            {
                "offends" => ProsodyKind.Angry,
                "awkward" => ProsodyKind.Awkward,
                "flat" => ProsodyKind.Sad,
                "lands" => topic switch
                {
                    "joke" or "tease" => ProsodyKind.Cheerful,
                    "gossip" => ProsodyKind.Surprised,
                    "flirt" or "deep" or "memory" => ProsodyKind.Tender,
                    _ => ProsodyKind.Cheerful,
                },
                _ => ProsodyKind.Neutral,
            };
        }

        // Strong speaker emotion.
        if (emotionStrength >= 0.45)
        {
            switch (emotion)
            {
                case "angry": return ProsodyKind.Angry;
                case "sad" or "lonely": return ProsodyKind.Sad;
                case "flirty": return ProsodyKind.Tender;
                case "cheerful" or "happy":
                    if (topic is "joke" or "tease" or "hobby" or "event" or "small_talk" or null) return ProsodyKind.Cheerful;
                    break;
                case "tense" or "uneasy":
                    if (topic is "complain") return ProsodyKind.Angry;
                    break;
            }
        }

        // Topic-driven conversational prosody (questions rise!).
        return topic switch
        {
            "complain" => emotion is "sad" or "tired" or "lonely" ? ProsodyKind.Sad : ProsodyKind.Angry,
            "flirt" or "deep" or "memory" => ProsodyKind.Tender,
            "gossip" => (seed & 3) == 0 ? ProsodyKind.Question : ProsodyKind.Gossip,
            "joke" or "tease" => ProsodyKind.Cheerful,
            "weather" or "event" => (seed & 1) == 0 ? ProsodyKind.Question : ProsodyKind.Neutral,
            "small_talk" or "hobby" or "work" => (seed % 3) == 0 ? ProsodyKind.Question : ProsodyKind.Neutral,
            _ => (seed % 4) == 0 ? ProsodyKind.Question : ProsodyKind.Neutral,
        };
    }

    /// <summary>
    /// Plan a multi-syllable utterance in Hearthish with realistic lexical stress, word pauses,
    /// and an emotion-matched F0 contour.
    /// </summary>
    public static UtterancePlan Plan(ProsodyKind prosody, uint seed, bool shortBackchannel = false)
    {
        var rng = new XorShift(seed == 0 ? 0xA341316Cu : seed);

        int count = shortBackchannel
            ? prosody switch
            {
                ProsodyKind.Angry => rng.Range(2, 3),
                ProsodyKind.Sad => rng.Range(2, 3),
                _ => rng.Range(2, 4),
            }
            : prosody switch
            {
                ProsodyKind.Angry => rng.Range(3, 6),      // short, punchy, urgent
                ProsodyKind.Sad => rng.Range(4, 7),        // unhurried, trailing off
                ProsodyKind.Question => rng.Range(5, 8),   // conversational question phrase
                ProsodyKind.Cheerful => rng.Range(5, 9),   // lively, melodic
                ProsodyKind.Tender => rng.Range(4, 7),     // warm, unhurried
                ProsodyKind.Gossip => rng.Range(6, 9),     // quick hushed bursts
                ProsodyKind.Surprised => rng.Range(2, 4),  // brief exclamation
                ProsodyKind.Awkward => rng.Range(3, 5),    // hesitant, halting
                _ => rng.Range(5, 8),
            };

        float rateMul = prosody switch
        {
            ProsodyKind.Angry => 1.24f,
            ProsodyKind.Gossip => 1.18f,
            ProsodyKind.Cheerful => 1.10f,
            ProsodyKind.Surprised => 1.12f,
            ProsodyKind.Sad => 0.78f,
            ProsodyKind.Tender => 0.86f,
            ProsodyKind.Awkward => 0.88f,
            _ => 1.00f,
        };

        float gainMul = prosody switch
        {
            ProsodyKind.Angry => 1.25f,
            ProsodyKind.Cheerful => 1.06f,
            ProsodyKind.Surprised => 1.10f,
            ProsodyKind.Sad => 0.76f,
            ProsodyKind.Tender => 0.84f,
            ProsodyKind.Gossip => 0.74f,
            ProsodyKind.Awkward => 0.85f,
            _ => 0.96f,
        };

        float breathMul = prosody switch
        {
            ProsodyKind.Gossip => 2.10f,
            ProsodyKind.Tender => 1.55f,
            ProsodyKind.Sad => 1.50f,
            ProsodyKind.Awkward => 1.25f,
            ProsodyKind.Angry => 0.65f,
            _ => 1.00f,
        };

        float tensionMul = prosody switch
        {
            ProsodyKind.Angry => 1.45f,
            ProsodyKind.Surprised => 1.20f,
            ProsodyKind.Cheerful => 1.08f,
            ProsodyKind.Sad => 0.65f,
            ProsodyKind.Tender => 0.72f,
            ProsodyKind.Gossip => 0.80f,
            _ => 1.00f,
        };

        var vowelPool = prosody switch
        {
            ProsodyKind.Cheerful or ProsodyKind.Surprised => BrightVowels,
            ProsodyKind.Sad or ProsodyKind.Tender => DarkVowels,
            _ => WarmVowels,
        };

        var onsetPool = prosody == ProsodyKind.Angry ? CrispOnsets : WarmOnsets;
        var list = new List<SyllableSpec>(count);

        // Word boundaries every 2-3 syllables give natural human cadence instead of a monotone stream.
        int wordLeft = rng.Range(1, 3);
        string prevVowel = "";

        for (int i = 0; i < count; i++)
        {
            float frac = count <= 1 ? 1f : (float)i / (count - 1);
            bool last = i == count - 1;
            bool first = i == 0;
            bool stressed = (wordLeft == 1 && !last) || (first && count <= 3) || (last && prosody is ProsodyKind.Question or ProsodyKind.Angry);

            var onset = onsetPool[rng.NextInt(onsetPool.Length)];
            // Avoid starting the very first syllable with harsh fricative if tender/sad.
            if (first && prosody is ProsodyKind.Tender or ProsodyKind.Sad && onset is ConsonantKind.S or ConsonantKind.Sh or ConsonantKind.K)
                onset = ConsonantKind.M;

            string vowel = vowelPool[rng.NextInt(vowelPool.Length)];
            if (vowel == prevVowel && rng.NextFloat() < 0.7f)
                vowel = vowelPool[rng.NextInt(vowelPool.Length)];
            prevVowel = vowel;

            // Occasional melodic diphthong on stressed or final syllables.
            string? glide = null;
            if ((stressed || last) && rng.NextFloat() < 0.22f)
            {
                glide = vowel switch
                {
                    "a" => rng.NextFloat() < 0.5f ? "i" : "u",
                    "e" => "i",
                    "o" => "u",
                    "aw" => "i",
                    _ => null,
                };
            }

            var coda = (last || wordLeft <= 1) && rng.NextFloat() < 0.42f
                ? SoftCodas[rng.NextInt(SoftCodas.Length)]
                : ConsonantKind.None;

            float baseDur = stressed ? rng.RangeF(0.165f, 0.215f) : rng.RangeF(0.115f, 0.155f);
            if (last) baseDur *= prosody switch
            {
                ProsodyKind.Sad => 1.38f,
                ProsodyKind.Tender => 1.30f,
                ProsodyKind.Question => 1.24f,
                ProsodyKind.Angry => 0.92f, // angry clips short
                _ => 1.22f,
            };
            float dur = baseDur / rateMul;

            float pause = 0f;
            if (!last)
            {
                wordLeft--;
                if (wordLeft <= 0)
                {
                    wordLeft = rng.Range(2, 4);
                    pause = prosody switch
                    {
                        ProsodyKind.Awkward => rng.RangeF(0.12f, 0.24f),
                        ProsodyKind.Sad => rng.RangeF(0.08f, 0.16f),
                        ProsodyKind.Angry => rng.RangeF(0.03f, 0.06f),
                        ProsodyKind.Gossip => rng.RangeF(0.03f, 0.07f),
                        _ => rng.RangeF(0.05f, 0.11f),
                    };
                }
                else
                {
                    pause = 0.012f;
                }
            }

            // Compute prosodic pitch curve (multiplier on speaker's BaseF0).
            var (pStart, pPeak, pEnd) = PitchShape(prosody, frac, stressed, last, rng.NextFloat());

            float loud = stressed ? 1.0f : 0.78f;
            if (last && prosody == ProsodyKind.Sad) loud *= 0.70f;
            if (last && prosody == ProsodyKind.Angry) loud *= 1.12f;
            if (prosody == ProsodyKind.Awkward && i == 0) loud *= 0.85f;

            float breathAdd = last && prosody is ProsodyKind.Sad or ProsodyKind.Tender ? 0.08f : 0f;
            float tension = stressed ? 1.08f : 0.94f;

            list.Add(new SyllableSpec(onset, vowel, glide, coda, dur, pause, pStart, pPeak, pEnd, loud, breathAdd, tension));
        }

        return new UtterancePlan(prosody, list.ToArray(), gainMul, breathMul, tensionMul, rateMul);
    }

    static (float Start, float Peak, float End) PitchShape(ProsodyKind prosody, float frac, bool stressed, bool last, float jitter)
    {
        float j = (jitter - 0.5f) * 0.05f;
        switch (prosody)
        {
            case ProsodyKind.Question:
                // Conversational slightly level body, then clear rising terminal inflection on final 1-2 syllables!
                if (last)
                    return (0.98f + j, 1.16f + j, 1.38f + j);
                if (frac > 0.72f)
                    return (0.96f + j, 1.04f + j, 1.08f + j);
                return stressed
                    ? (1.02f + j, 1.09f + j, 1.01f + j)
                    : (0.97f + j, 1.00f + j, 0.96f + j);

            case ProsodyKind.Angry:
                // Elevated tense pitch with sharp emphatic downward punches on stressed syllables.
                if (last)
                    return (1.26f + j, 1.30f + j, 1.04f + j);
                return stressed
                    ? (1.24f + j, 1.34f + j, 1.14f + j)
                    : (1.14f + j, 1.18f + j, 1.10f + j);

            case ProsodyKind.Sad:
                // Continuous gentle downward declination, narrow range, soft falling tail.
                float dec = 1.02f - 0.24f * frac;
                if (last)
                    return (dec + 0.01f, dec - 0.02f, MathF.Max(0.70f, dec - 0.11f));
                return (dec + 0.03f + j * 0.4f, dec + 0.01f + j * 0.4f, dec - 0.03f + j * 0.4f);

            case ProsodyKind.Cheerful:
                // Bouncy melodic contour with playful peaks and warm lifted ending.
                float wave = 1.08f + 0.08f * MathF.Sin(frac * MathF.PI * 2.2f);
                if (last)
                    return (1.08f + j, 1.22f + j, 1.14f + j);
                return stressed
                    ? (wave + j, wave + 0.14f + j, wave + 0.03f + j)
                    : (wave - 0.04f + j, wave + 0.02f + j, wave - 0.05f + j);

            case ProsodyKind.Tender:
                // Warm, smooth, slightly lower relaxed arc with gentle falling-rising warmth.
                float warm = 0.97f - 0.06f * frac;
                if (last)
                    return (warm + 0.03f, warm + 0.06f, warm - 0.04f);
                return stressed
                    ? (warm + j * 0.5f, warm + 0.07f + j * 0.5f, warm + 0.01f)
                    : (warm - 0.02f, warm + 0.01f, warm - 0.02f);

            case ProsodyKind.Gossip:
                // Quick hushed cadence with intrigued little upward hook at the end.
                if (last)
                    return (1.00f + j, 1.12f + j, 1.18f + j);
                return stressed
                    ? (1.03f + j, 1.11f + j, 1.02f + j)
                    : (0.97f + j, 1.01f + j, 0.98f + j);

            case ProsodyKind.Surprised:
                // Quick bright upward leap, gentle settle.
                if (last)
                    return (1.14f + j, 1.32f + j, 1.24f + j);
                return (1.05f + j, 1.26f + j, 1.16f + j);

            case ProsodyKind.Awkward:
                // Hesitant narrow pitch with slightly uncertain wavering tail.
                if (last)
                    return (0.96f + j, 1.02f + j, 0.94f + j);
                return (0.94f + j, 0.99f + j, 0.93f + j);

            default: // Neutral conversational declination (gentle natural fall at end of statement)
                float baseLine = 1.06f - 0.14f * frac;
                if (last)
                    return (baseLine + 0.02f + j, baseLine - 0.01f + j, MathF.Max(0.82f, baseLine - 0.09f + j));
                return stressed
                    ? (baseLine + j, baseLine + 0.09f + j, baseLine + 0.01f + j)
                    : (baseLine - 0.02f + j, baseLine + 0.02f + j, baseLine - 0.03f + j);
        }
    }

    internal struct XorShift
    {
        uint _s;
        public XorShift(uint seed) { _s = seed == 0 ? 1u : seed; }
        public uint Next()
        {
            uint x = _s;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _s = x;
            return x;
        }
        public float NextFloat() => (Next() & 0xFFFFFF) / 16777216f;
        public int NextInt(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(Next() % (uint)maxExclusive);
        public int Range(int minInclusive, int maxInclusive) => minInclusive + NextInt(maxInclusive - minInclusive + 1);
        public float RangeF(float min, float max) => min + (max - min) * NextFloat();
    }
}
