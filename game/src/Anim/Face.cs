using System;
using System.Collections.Generic;

namespace Hearth.Anim;

/// <summary>
/// A face and the body language that goes with it, as the view plays them: the six face moves the body
/// mesh has (jaw, smile, frown, brow up, brow down, pucker), how far the lids hang, how restless the
/// eyes are, and how the body carries itself (head down, shoulders slumped, energy in the gestures).
/// </summary>
public readonly record struct Expression(
    float Smile = 0, float Frown = 0, float BrowUp = 0, float BrowDown = 0, float Pucker = 0, float Jaw = 0,
    float Lids = 0, float Saccades = 1, float Droop = 0, float Slump = 0, float Energy = 1)
{
    public static readonly Expression Neutral = new();

    public static Expression Lerp(in Expression a, in Expression b, float t) => new(
        a.Smile + (b.Smile - a.Smile) * t, a.Frown + (b.Frown - a.Frown) * t, a.BrowUp + (b.BrowUp - a.BrowUp) * t,
        a.BrowDown + (b.BrowDown - a.BrowDown) * t, a.Pucker + (b.Pucker - a.Pucker) * t, a.Jaw + (b.Jaw - a.Jaw) * t,
        a.Lids + (b.Lids - a.Lids) * t, a.Saccades + (b.Saccades - a.Saccades) * t, a.Droop + (b.Droop - a.Droop) * t,
        a.Slump + (b.Slump - a.Slump) * t, a.Energy + (b.Energy - a.Energy) * t);

    /// <summary>A brief reaction laid over a mood: each move taken toward the reaction by <paramref name="w"/>, where the reaction asks more.</summary>
    public Expression Over(in Expression r, float w) => new(
        Toward(Smile, r.Smile, w), Toward(Frown, r.Frown, w), Toward(BrowUp, r.BrowUp, w), Toward(BrowDown, r.BrowDown, w),
        Toward(Pucker, r.Pucker, w), Toward(Jaw, r.Jaw, w), Lids + (r.Lids - Lids) * w, Saccades, Droop + (r.Droop - Droop) * w,
        Slump + (r.Slump - Slump) * w, Energy + (r.Energy - Energy) * w);

    static float Toward(float a, float b, float w) => a + (b - a) * w;
}

/// <summary>
/// The sim's emotion read as a face (read-only). The sim names one emotion and its strength
/// (<c>Needs.ReadEmotion</c>: content, cheerful, hungry, tired, bored, grubby, lonely, restless, uneasy);
/// each has a face at full strength, and a weaker one is that face part way from neutral.
/// A name the table does not know reads as neutral, so new sim emotions plug in by adding a row.
/// </summary>
public static class FaceMap
{
    static readonly Dictionary<string, Expression> _table = new()
    {
        ["content"] = new(Smile: 0.32f, BrowUp: 0.05f, Energy: 1),
        ["cheerful"] = new(Smile: 0.85f, BrowUp: 0.26f, Jaw: 0.12f, Saccades: 1.2f, Energy: 1.3f, Slump: -0.4f),
        ["happy"] = new(Smile: 0.6f, BrowUp: 0.18f, Energy: 1.2f, Slump: -0.3f),
        ["flirty"] = new(Smile: 0.45f, BrowUp: 0.3f, Lids: 0.22f, Saccades: 0.8f, Energy: 1.1f, Slump: -0.3f),
        ["hungry"] = new(Frown: 0.3f, BrowDown: 0.18f, Pucker: 0.1f, Saccades: 1.3f, Slump: 0.2f, Energy: 0.85f),
        ["tired"] = new(Frown: 0.12f, BrowUp: 0.12f, Lids: 0.42f, Saccades: 0.5f, Droop: 0.55f, Slump: 0.8f, Energy: 0.55f),
        ["bored"] = new(Frown: 0.18f, Pucker: 0.12f, Lids: 0.25f, Saccades: 1.4f, Droop: 0.25f, Slump: 0.5f, Energy: 0.6f),
        ["grubby"] = new(Frown: 0.35f, BrowDown: 0.25f, Pucker: 0.08f, Slump: 0.2f, Energy: 0.8f),
        ["lonely"] = new(Frown: 0.45f, BrowUp: 0.35f, Lids: 0.12f, Saccades: 0.7f, Droop: 0.6f, Slump: 0.6f, Energy: 0.6f),
        ["sad"] = new(Frown: 0.6f, BrowUp: 0.4f, Lids: 0.15f, Saccades: 0.6f, Droop: 0.7f, Slump: 0.7f, Energy: 0.5f),
        ["restless"] = new(Frown: 0.15f, BrowDown: 0.3f, Saccades: 1.8f, Energy: 1.25f),
        ["uneasy"] = new(Frown: 0.25f, BrowUp: 0.2f, BrowDown: 0.15f, Pucker: 0.18f, Saccades: 1.6f, Slump: 0.25f, Energy: 0.9f),
        ["tense"] = new(Frown: 0.3f, BrowDown: 0.4f, Pucker: 0.2f, Saccades: 1.5f, Slump: -0.1f, Energy: 1.1f),
        ["angry"] = new(Frown: 0.55f, BrowDown: 0.8f, Pucker: 0.1f, Saccades: 0.8f, Slump: -0.3f, Energy: 1.4f),
        ["asleep"] = new(Lids: 1, Saccades: 0, Energy: 0),
    };

    /// <summary>The faces by emotion name (read-only).</summary>
    public static IReadOnlyDictionary<string, Expression> Table => _table;

    /// <summary>The face for an emotion at a strength 0..1 (content shows a little even at 0).</summary>
    public static Expression For(string? emotion, float strength)
    {
        if (emotion is null || !_table.TryGetValue(emotion, out var full)) return Expression.Neutral;
        float s = Math.Clamp(strength, 0, 1);
        // A mild content is still a soft face; a mild need shows from a third of its full face.
        float floor = emotion is "content" or "cheerful" ? 0.45f : 0.3f;
        return Expression.Lerp(Expression.Neutral, full, floor + (1 - floor) * s);
    }

    /// <summary>
    /// The strength the view gives an emotion the snapshot names without one: how far the need behind it
    /// has fallen below 62 (as <c>Needs.ReadEmotion</c> measures it), or a content's margin above it.
    /// </summary>
    public static float StrengthFrom(string emotion, float hunger, float energy, float social, float purpose, float fun, float hygiene, float comfort)
    {
        float need = emotion switch
        {
            "hungry" => hunger, "tired" => energy, "bored" => fun, "grubby" => hygiene,
            "lonely" => social, "restless" => purpose, "uneasy" => comfort,
            _ => float.NaN,
        };
        if (float.IsNaN(need))
        {
            float worst = MathF.Min(MathF.Min(MathF.Min(hunger, energy), MathF.Min(fun, hygiene)), comfort);
            return Math.Clamp((worst - 62) / 38, 0, 1);
        }
        return Math.Clamp((62 - need) / 40, 0, 1);
    }

    /// <summary>A beaming smile after something good between people (a memory with a warm slant).</summary>
    public static readonly Expression Delight = new(Smile: 0.95f, BrowUp: 0.35f, Jaw: 0.12f, Lids: 0.08f, Energy: 1.4f, Slump: -0.5f);
    /// <summary>A hurt look after something bad between people.</summary>
    public static readonly Expression Hurt = new(Frown: 0.7f, BrowUp: 0.45f, BrowDown: 0.1f, Pucker: 0.15f, Droop: 0.5f, Slump: 0.4f, Energy: 0.6f);

    /// <summary>The reaction to a fresh memory with this slant (-1..1), and how strongly.</summary>
    public static (Expression Face, float Weight) Reaction(float slant)
    {
        if (slant > 0.05f) return (Delight, Math.Clamp(slant * 1.6f, 0.35f, 1));
        if (slant < -0.05f) return (Hurt, Math.Clamp(-slant * 1.6f, 0.35f, 1));
        return (Expression.Neutral, 0);
    }

    /// <summary>A reaction's weight <paramref name="t"/> seconds after it began: up fast, held, then gone by <paramref name="hold"/>.</summary>
    public static float ReactionEnvelope(float t, float hold = 3.5f)
    {
        if (t < 0 || t > hold) return 0;
        float up = Math.Clamp(t / 0.35f, 0, 1);
        float down = Math.Clamp((hold - t) / 1.2f, 0, 1);
        return MathF.Min(up * up * (3 - 2 * up), down * down * (3 - 2 * down));
    }
}

/// <summary>
/// Lip movement for talk and voice reactions: follows the sound's live loudness and vowel shape when
/// driven by <see cref="Drive"/>, and falls back to seeded syllable phrases when silent or unlinked.
/// </summary>
public sealed class Babble
{
    readonly Random _rng;
    float _left, _phraseLeft, _pause;
    (float Jaw, float Round, float Wide) _from, _to;
    float _len = 0.18f;

    // Live audio-driven mouth input (from VoiceSynth's 50 Hz loudness & vowel envelope).
    float _driveHold;
    float _driveLoud, _driveRound, _driveWide;
    float _smoothJaw, _smoothRound, _smoothWide;

    public Babble(int seed)
    {
        _rng = new Random(seed);
        _phraseLeft = 3 + _rng.Next(6);
        Next();
    }

    /// <summary>
    /// Feed the current voice audio loudness (0..1) and optional vowel lip shape (round 0..1, wide 0..1;
    /// pass negative to reuse the current syllable's shape). Holds briefly so brief frame jitter never flickers.
    /// </summary>
    public void Drive(float loudness, float round = -1f, float wide = -1f, float holdSec = 0.12f)
    {
        _driveLoud = Math.Clamp(loudness, 0f, 1f);
        if (round >= 0f) _driveRound = Math.Clamp(round, 0f, 1f);
        if (wide >= 0f) _driveWide = Math.Clamp(wide, 0f, 1f);
        _driveHold = MathF.Max(0f, holdSec);
    }

    /// <summary>True while live voice audio is driving this mouth.</summary>
    public bool HasDrive => _driveHold > 0f;

    /// <summary>Current audio-driven loudness (0 when not driven).</summary>
    public float DrivenLoudness => _driveHold > 0f ? _driveLoud : 0f;

    static readonly (float Jaw, float Round, float Wide)[] Vowels =
    [
        (0.62f, 0.0f, 0.1f),   // ah
        (0.38f, 0.0f, 0.45f),  // eh
        (0.22f, 0.0f, 0.6f),   // ee
        (0.45f, 0.65f, 0.0f),  // oh
        (0.25f, 0.85f, 0.0f),  // oo
        (0.08f, 0.1f, 0.15f),  // m / b (lips meet)
    ];

    void Next()
    {
        _from = _to;
        if (_phraseLeft <= 0)
        {
            _pause = 0.25f + (float)_rng.NextDouble() * 0.6f;
            _phraseLeft = 3 + _rng.Next(7);
            _to = (0, 0, 0);
            _len = _pause;
        }
        else
        {
            _pause = 0;
            _phraseLeft--;
            var v = Vowels[_rng.Next(Vowels.Length)];
            float loud = 0.75f + (float)_rng.NextDouble() * 0.35f;
            _to = (v.Jaw * loud, v.Round, v.Wide);
            _len = 0.11f + (float)_rng.NextDouble() * 0.13f;
        }
        _left = _len;
    }

    /// <summary>The mouth now: jaw open 0..1, lips rounded 0..1, lips wide 0..1.</summary>
    public (float Jaw, float Round, float Wide) Step(float dt)
    {
        if (_driveHold > 0f)
        {
            _driveHold = MathF.Max(0f, _driveHold - MathF.Max(0f, dt));
            float targetJaw = Math.Clamp(_driveLoud * 0.82f, 0f, 1f);
            float targetRound = _driveRound * MathF.Min(1f, _driveLoud * 1.4f);
            float targetWide = _driveWide * MathF.Min(1f, _driveLoud * 1.4f);
            float k = dt <= 0f ? 1f : 1f - MathF.Exp(-dt * 26f);
            _smoothJaw += (targetJaw - _smoothJaw) * k;
            _smoothRound += (targetRound - _smoothRound) * k;
            _smoothWide += (targetWide - _smoothWide) * k;
            return (Math.Clamp(_smoothJaw, 0f, 1f), Math.Clamp(_smoothRound, 0f, 1f), Math.Clamp(_smoothWide, 0f, 1f));
        }

        _left -= dt;
        int guard = 0;
        while (_left <= 0 && guard++ < 64) { float over = -_left; Next(); _left -= over; }
        float u = 1 - Math.Clamp(_left / _len, 0, 1);
        // Each syllable opens to its vowel then closes part way toward the next consonant.
        float open = _pause > 0 ? 1 - u : MathF.Sin(MathF.PI * MathF.Min(1, u * 1.15f));
        float e = u * u * (3 - 2 * u);
        var shape = _pause > 0 ? (Jaw: _from.Jaw * open, Round: _from.Round * open, Wide: _from.Wide * open)
            : (Jaw: _to.Jaw * open, Round: _from.Round + (_to.Round - _from.Round) * e, Wide: _from.Wide + (_to.Wide - _from.Wide) * e);
        return (Math.Clamp(shape.Jaw, 0, 1), Math.Clamp(shape.Round, 0, 1), Math.Clamp(shape.Wide, 0, 1));
    }

    public bool Pausing => _driveHold > 0f ? _driveLoud < 0.08f : _pause > 0;
}

/// <summary>
/// Who holds the floor in a two-way talk at a moment. Time runs in slots of a few seconds; a hash of
/// the pair and the slot picks the speaker, so both people agree without talking to each other.
/// </summary>
public static class Turns
{
    public const float Slot = 2.6f;

    public static bool Speaks(string me, string other, double seconds)
    {
        if (string.IsNullOrEmpty(other)) return true;
        bool first = string.CompareOrdinal(me, other) < 0;
        long slot = (long)Math.Floor(seconds / Slot);
        uint h = Hash(first ? me + "|" + other : other + "|" + me, slot);
        bool firstSpeaks = (h & 1) == 0;
        return firstSpeaks == first;
    }

    static uint Hash(string s, long slot)
    {
        uint h = 2166136261;
        foreach (char c in s) { h ^= c; h *= 16777619; }
        h ^= (uint)slot; h *= 16777619;
        h ^= (uint)(slot >> 32); h *= 16777619;
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        return h;
    }
}
