using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Hearth.Core.Sim.Look;

/// <summary>A linear RGB colour (no Godot): the figure's palette entries and the material parameters.</summary>
public readonly record struct Rgb(float R, float G, float B)
{
    public static Rgb operator *(Rgb c, float k) => new(c.R * k, c.G * k, c.B * k);
    public static Rgb operator *(Rgb a, Rgb b) => new(a.R * b.R, a.G * b.G, a.B * b.B);
    public static Rgb operator +(Rgb a, Rgb b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
    public Rgb Lerp(Rgb to, float t) => new(R + (to.R - R) * t, G + (to.G - G) * t, B + (to.B - B) * t);
    /// <summary>As Godot's Color.Luminance.</summary>
    public float Luminance => 0.2126f * R + 0.7152f * G + 0.0722f * B;
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(1, 1, 1);
}

/// <summary>
/// A painted colour that stays recolourable: a fixed part plus weights on up to four palette slots.
/// Paint code combines inks as it would colours (scale, lerp, add), and the mesh keeps the fixed part
/// as its vertex colour and the weights in a custom channel; the material holds the palette. A colour
/// edit then changes four material parameters instead of every vertex.
/// </summary>
public readonly struct PaintInk : IEquatable<PaintInk>
{
    public const int SLOTS = 4;
    public readonly Rgb Fixed;
    public readonly float W0, W1, W2, W3;

    public PaintInk(Rgb fixedPart, float w0 = 0, float w1 = 0, float w2 = 0, float w3 = 0)
    {
        Fixed = fixedPart;
        W0 = w0; W1 = w1; W2 = w2; W3 = w3;
    }

    /// <summary>All of one palette slot.</summary>
    public static PaintInk Slot(int slot) => slot switch
    {
        0 => new PaintInk(Rgb.Black, 1),
        1 => new PaintInk(Rgb.Black, 0, 1),
        2 => new PaintInk(Rgb.Black, 0, 0, 1),
        3 => new PaintInk(Rgb.Black, 0, 0, 0, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };

    /// <summary>A colour no palette edit changes.</summary>
    public static PaintInk Const(Rgb c) => new(c);
    public static PaintInk Const(float r, float g, float b) => new(new Rgb(r, g, b));
    public static readonly PaintInk White = Const(Rgb.White);

    public float Weight(int slot) => slot switch { 0 => W0, 1 => W1, 2 => W2, 3 => W3, _ => 0 };

    public static PaintInk operator *(PaintInk a, float k) => new(a.Fixed * k, a.W0 * k, a.W1 * k, a.W2 * k, a.W3 * k);
    public static PaintInk operator +(PaintInk a, PaintInk b) => new(a.Fixed + b.Fixed, a.W0 + b.W0, a.W1 + b.W1, a.W2 + b.W2, a.W3 + b.W3);
    public PaintInk Lerp(PaintInk to, float t) => this * (1 - t) + to * t;

    /// <summary>The colour with this palette (missing slots count as black).</summary>
    public Rgb Eval(IReadOnlyList<Rgb> palette)
    {
        var c = Fixed;
        for (var i = 0; i < SLOTS && i < palette.Count; i++)
        {
            var w = Weight(i);
            if (w != 0) c += palette[i] * w;
        }
        return c;
    }

    /// <summary>
    /// Pack into a vertex's colour (the fixed part, alpha 1) and its custom channel (the four weights),
    /// as the cloth and skin shaders read them: albedo = COLOR.rgb + Σ CUSTOM1[i] × palette[i].
    /// </summary>
    public void Pack(float[] colors, float[] weights, int vertex)
    {
        colors[vertex * 4] = Fixed.R; colors[vertex * 4 + 1] = Fixed.G; colors[vertex * 4 + 2] = Fixed.B; colors[vertex * 4 + 3] = 1;
        weights[vertex * 4] = W0; weights[vertex * 4 + 1] = W1; weights[vertex * 4 + 2] = W2; weights[vertex * 4 + 3] = W3;
    }

    public static PaintInk Unpack(float[] colors, float[] weights, int vertex) =>
        new(new Rgb(colors[vertex * 4], colors[vertex * 4 + 1], colors[vertex * 4 + 2]), weights[vertex * 4], weights[vertex * 4 + 1], weights[vertex * 4 + 2], weights[vertex * 4 + 3]);

    public bool Equals(PaintInk o) => Fixed == o.Fixed && W0 == o.W0 && W1 == o.W1 && W2 == o.W2 && W3 == o.W3;
    public override bool Equals(object? obj) => obj is PaintInk o && Equals(o);
    public override int GetHashCode() => HashCode.Combine(Fixed, W0, W1, W2, W3);
    public override string ToString() => FormattableString.Invariant($"{Fixed} + [{W0}, {W1}, {W2}, {W3}]");
}

/// <summary>The skin material's parameters: the palette (skin, the sockets' shade of it, the lips) and its finish.</summary>
public sealed record SkinParams(Rgb Skin, Rgb Socket, Rgb Lip, float Roughness, float Specular, float Freckles, float Regions = 1, float Sheen = 1)
{
    /// <summary>The skin shader's palette slots, in order.</summary>
    public IReadOnlyList<Rgb> Palette => new[] { Skin, Socket, Lip, Rgb.Black };
}

/// <summary>Which painted parts of a figure a look change touches. All false = nothing drawn changed.</summary>
public sealed record PaintChange(bool Skin, bool Face, bool Eyes, bool Hair, bool Cloth, bool Shoes)
{
    public bool Any => Skin || Face || Eyes || Hair || Cloth || Shoes;
    public static readonly PaintChange NONE = new(false, false, false, false, false, false);
}

/// <summary>
/// An edit a figure on show can take without being cut again: a repaint, a new height (its world
/// scale) and at most one shape key moved (a live morph while a slider or a sculpt drag runs).
/// </summary>
public sealed record LiveEdit(PaintChange Paint, bool Height, string? Shape)
{
    public bool Any => Paint.Any || Height || Shape != null;
}

/// <summary>
/// Keeps the face's painted light and shade (FacePaint's multiplier) from lifting deep skin as a whole:
/// its light planes are strong so they read at all, and laid on together they left the face lighter
/// than the neck. Over the face's middle, the mean of what the shader multiplies by is brought back
/// toward 1 by <paramref name="depth"/> (0 fair: untouched, 1 deepest: no lighter than the skin),
/// keeping every plane's contrast. <paramref name="mul"/> is RGB per pixel, 1 leaves skin as it is.
/// </summary>
public static class FaceBalance
{
    /// <summary>The shader's gain on the painted multiplier (c *= 1 + (mul - 1) × Gain).</summary>
    public const float Gain = 1.2f;

    public static float MeanLift(float[] mul, int size, Func<int, int, float> weight)
    {
        double sum = 0, total = 0;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float w = weight(x, y);
                if (w <= 0) continue;
                int i = (y * size + x) * 3;
                float luma = 0.2126f * mul[i] + 0.7152f * mul[i + 1] + 0.0722f * mul[i + 2];
                sum += (1 + (luma - 1) * Gain) * w;
                total += w;
            }
        return total > 0 ? (float)(sum / total) : 1;
    }

    /// <summary>Balance in place; returns the mean lift it found.</summary>
    public static float Balance(float[] mul, int size, Func<int, int, float> weight, float depth)
    {
        float mean = MeanLift(mul, size, weight);
        float k = Math.Clamp(depth * 1.6f, 0, 1);
        if (mean <= 1 || k <= 0) return mean;
        float target = 1 + (mean - 1) * (1 - k);
        float scale = target / mean;
        for (int i = 0; i < mul.Length; i++)
        {
            float m = 1 + (mul[i] - 1) * Gain;
            mul[i] = 1 + (m * scale - 1) / Gain;
        }
        return mean;
    }
}

/// <summary>How the play view shows a resident's new look (<see cref="LookRoute.Of"/>).</summary>
public enum LookRouteKind
{
    /// <summary>Nothing the figure shows changed.</summary>
    Same,
    /// <summary>Paint and height only: set on the figure in place, nothing is cut.</summary>
    InPlace,
    /// <summary>One shape key moved: morph the figure on show at once, then cut it exactly behind it.</summary>
    MorphThenCut,
    /// <summary>A new cut, style or frame, or several shape keys: only a new figure shows it.</summary>
    Cut,
}

/// <summary>
/// The play view's choice for a look change on a figure already in the world: the creator's fast
/// path (palette, height, a live morph) where it can take the change, a new figure where it cannot.
/// </summary>
public static class LookRoute
{
    public static LookRouteKind Of(IReadOnlyDictionary<string, string> shown, IReadOnlyDictionary<string, string> next)
    {
        var live = LookPalette.Live(shown, next);
        if (live == null) return LookRouteKind.Cut;
        if (!live.Any) return LookRouteKind.Same;
        return live.Shape != null ? LookRouteKind.MorphThenCut : LookRouteKind.InPlace;
    }
}

/// <summary>
/// The look → material parameters mapping for the figure's recolourable surfaces (skin, lips, hair,
/// cloth, shoes), and which look changes are paint only (no new mesh). People calls these, so the
/// built figure and a recoloured one agree to the float.
/// </summary>
public static class LookPalette
{
    /// <summary>Cloth palette slots.</summary>
    public const int TOP = 0, BOTTOM = 1, ACCENT = 2;
    /// <summary>Skin palette slots.</summary>
    public const int SKIN = 0, SOCKET = 1, LIP = 2;

    /// <summary>"#rrggbb" as 0..1 sRGB (magenta for anything else, as the figure draws it).</summary>
    public static Rgb Srgb(string? hex)
    {
        if (hex != null && hex.Length == 7 && hex[0] == '#' && int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            return new Rgb(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
        return new Rgb(1, 0, 1);
    }

    static float ToLinear(float c) => c < 0.04045f ? c * (1.0f / 12.92f) : MathF.Pow((c + 0.055f) * (float)(1.0 / (1.0 + 0.055)), 2.4f);

    /// <summary>"#rrggbb" as linear RGB (Godot's SrgbToLinear).</summary>
    public static Rgb Linear(string? hex)
    {
        var s = Srgb(hex);
        return new Rgb(ToLinear(s.R), ToLinear(s.G), ToLinear(s.B));
    }

    static (float h, float s, float l) Hsl(Rgb c)
    {
        float max = MathF.Max(c.R, MathF.Max(c.G, c.B)), min = MathF.Min(c.R, MathF.Min(c.G, c.B));
        float l = (max + min) / 2, h = 0, s = 0;
        if (max != min)
        {
            float d = max - min;
            s = l <= 0.5f ? d / (max + min) : d / (2 - max - min);
            if (max == c.R) h = (c.G - c.B) / d + (c.G < c.B ? 6 : 0);
            else if (max == c.G) h = (c.B - c.R) / d + 2;
            else h = (c.R - c.G) / d + 4;
            h /= 6;
        }
        return (h, s, l);
    }

    static Rgb FromHsl(float h, float s, float l)
    {
        h = ((h % 1) + 1) % 1; s = Math.Clamp(s, 0, 1); l = Math.Clamp(l, 0, 1);
        if (s == 0) return new Rgb(l, l, l);
        float p = l <= 0.5f ? l * (1 + s) : l + s - l * s, q = 2 * l - p;
        float Hue(float t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1f / 6) return q + (p - q) * 6 * t;
            if (t < 0.5f) return p;
            if (t < 2f / 3) return q + (p - q) * 6 * (2f / 3 - t);
            return q;
        }
        return new Rgb(Hue(h + 1f / 3), Hue(h), Hue(h - 1f / 3));
    }

    /// <summary>The skin's colour as drawn (skinTone in materials.ts), linear.</summary>
    public static Rgb SkinTone(string hex)
    {
        var c = Linear(hex);
        var (h, s, l) = Hsl(c);
        float fair = Math.Clamp((l - 0.62f) / 0.22f, 0, 1);
        float deep = Math.Clamp((0.3f - l) / 0.25f, 0, 1);
        c = FromHsl(h + 0.006f * deep, MathF.Min(1, s * (1 + 1.2f * fair) * (1 + 0.08f * deep)), l * (1 - 0.07f * fair) * (1 + 0.95f * deep));
        float light = Math.Clamp((l - 0.3f) / 0.3f, 0, 1);
        return new Rgb(c.R, c.G * (1 - 0.17f * light), c.B * (1 - 0.3f * light));
    }

    /// <summary>The shade the eye sockets take of the skin.</summary>
    public static readonly Rgb SOCKET_SHADE = new(0.62f * 0.5f, 0.42f * 0.5f, 0.4f * 0.5f);
    static readonly Rgb LIP_NATURAL = new(0.42f, 0.11f, 0.1f);

    /// <summary>The lips' red over this skin: the skin warmed toward a natural red, then the lip colour laid on by the tint.</summary>
    public static Rgb Lip(Rgb skin, string lipHex, double lipTint, bool feminine)
    {
        var natural = skin.Lerp(LIP_NATURAL, feminine ? 0.28f : 0.18f) * 0.92f;
        var tint = Linear(lipHex);
        return natural.Lerp(tint * 0.95f, (float)(feminine ? 0.25 + 0.7 * lipTint : 0.6 * lipTint));
    }

    public static SkinParams Skin(string skinHex, string lipHex, double lipTint, bool feminine, double freckles)
    {
        var skin = SkinTone(skinHex);
        float l = Linear(skinHex).Luminance;
        float deep = Math.Clamp((0.13f - l) / 0.1f, 0, 1);
        // Deep skin is a touch glossier than fair skin, not much: more read as a sheen lighter than the neck.
        // For the same reason its face keeps less of the oilier T and drier cheeks against the body
        // (Regions scales those roughness differences): on deep skin they showed as a shinier face.
        return new SkinParams(skin, skin * SOCKET_SHADE, Lip(skin, lipHex, lipTint, feminine), 0.62f - 0.05f * deep, 0.35f + 0.08f * deep, (float)freckles,
            1 - 0.7f * Math.Clamp((0.2f - l) / 0.14f, 0, 1),
            // The lights' highlight adds the same white to every skin: fair skin hides it, on deep skin it
            // was a pale forehead and pale rims on the lower lids. So the deeper the skin, the less of it.
            1 - 0.72f * Math.Clamp((0.22f - l) / 0.17f, 0, 1));
    }

    public static SkinParams Skin(Appearance look) => Skin(look.Skin, look.LipColor, look.LipTint, look.Frame != "masculine", look.Freckles);

    /// <summary>The cloth palette: top, bottom, accent (slots TOP, BOTTOM, ACCENT), linear.</summary>
    public static Rgb[] Cloth(string top, string bottom, string accent) => new[] { Linear(top), Linear(bottom), Linear(accent), Rgb.Black };

    public static Rgb[] Cloth(Appearance look) => Cloth(look.Top, look.Bottom, look.TopAccent);

    public static Rgb Hair(string hex) => Linear(hex);

    /// <summary>A shoe part's colour: <paramref name="tone"/> ≥ 0 is the shoe colour scaled; the laces (tone -2) are dark on a pale shoe, else white; otherwise fixed.</summary>
    public static Rgb ShoePart(Rgb shoe, float tone, Rgb fixedColour)
    {
        if (tone >= 0) return shoe * tone;
        if (tone == LACES) return shoe.R + shoe.G + shoe.B > 1.5f ? shoe * 0.45f : SHOE_WHITE;
        return fixedColour;
    }

    public const float LACES = -2;
    public static readonly Rgb SHOE_WHITE = Linear("#f3f0ea");

    // ---- what a change touches

    static readonly HashSet<string> SKIN_KEYS = new() { "skin", "lipColor", "lipTint", "freckles" };
    static readonly HashSet<string> FACE_KEYS = new() { "skin", "hairColor" };
    static readonly HashSet<string> CLOTH_KEYS = new() { "top", "bottom", "topAccent", "hatColor", "hatAccent" };
    /// <summary>Render keys that only paint (nothing the mesh is cut or shaped from). The rest of their stages are drawn nowhere yet.</summary>
    public static readonly IReadOnlySet<string> PAINT_KEYS = BuildPaintKeys();

    static HashSet<string> BuildPaintKeys()
    {
        var keys = new HashSet<string>(Stages.KeysAt("colour", "facePaint", "skinPaint", "eyes"));
        keys.Add("hairColor");
        return keys;
    }

    /// <summary>
    /// What a change from look <paramref name="a"/> to <paramref name="b"/> repaints, or null when it
    /// changes anything a mesh is built from (a rebuild). Values compare as their text.
    /// </summary>
    public static PaintChange? Change(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
    {
        bool skin = false, face = false, eyes = false, hair = false, cloth = false, shoes = false;
        foreach (var key in a.Keys.Union(b.Keys))
        {
            a.TryGetValue(key, out var x);
            b.TryGetValue(key, out var y);
            if (x == y) continue;
            if (!PAINT_KEYS.Contains(key)) return null;
            if (SKIN_KEYS.Contains(key)) skin = true;
            var stage = Stages.KEY_STAGE.Get(key);
            if (stage == "facePaint" || FACE_KEYS.Contains(key)) face = true;
            if (stage == "eyes") eyes = true;
            if (key == "hairColor") hair = true;
            if (CLOTH_KEYS.Contains(key)) cloth = true;
            if (key == "shoes") shoes = true;
        }
        return new PaintChange(skin, face, eyes, hair, cloth, shoes);
    }

    /// <summary>The body shape keys a live morph can follow (height is a world scale, not a morph).</summary>
    public static readonly IReadOnlySet<string> SHAPE_KEYS = new HashSet<string>(LookData.SHAPE_KEYS.Select((k) => k.Key).Where((k) => k != "height"));

    /// <summary>
    /// What a change from <paramref name="a"/> to <paramref name="b"/> asks of a figure on show: paint,
    /// height and one shape key, or null when a new figure must be cut (two shape keys, a new cut,
    /// style or frame).
    /// </summary>
    public static LiveEdit? Live(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
    {
        var paintA = new Dictionary<string, string>();
        var paintB = new Dictionary<string, string>();
        bool height = false;
        string? shape = null;
        foreach (var key in a.Keys.Union(b.Keys))
        {
            a.TryGetValue(key, out var x);
            b.TryGetValue(key, out var y);
            if (x == y) continue;
            if (PAINT_KEYS.Contains(key)) { if (x != null) paintA[key] = x; if (y != null) paintB[key] = y; continue; }
            if (key == "height" && x != null && y != null) { height = true; continue; }
            if (SHAPE_KEYS.Contains(key) && shape == null && x != null && y != null) { shape = key; continue; }
            return null;
        }
        return new LiveEdit(Change(paintA, paintB) ?? PaintChange.NONE, height, shape);
    }

    /// <summary>A render map as text values (numbers in invariant form), for <see cref="Change"/>.</summary>
    public static Dictionary<string, string> Flat(IEnumerable<KeyValuePair<string, object>> render)
    {
        var output = new Dictionary<string, string>();
        foreach (var (key, value) in render)
        {
            output[key] = value switch
            {
                double d => d.ToString("R", CultureInfo.InvariantCulture),
                float f => ((double)f).ToString("R", CultureInfo.InvariantCulture),
                null => "",
                _ => value.ToString() ?? "",
            };
        }
        return output;
    }
}
