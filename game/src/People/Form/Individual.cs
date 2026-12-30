using System;
using System.Collections.Generic;
using Hearth.People.LookData;
using CoreKeys = Hearth.Core.Sim.Look.ShapeKeys;

namespace Hearth.People;

/// <summary>
/// What makes a face one person's: how far each feature's slider moves it, the small unevenness every
/// face has between its sides, and the features of the town's first residents, whose looks name only a
/// few and left the rest at the average.
/// </summary>
public static class Individual
{
    static readonly HashSet<string> Face = new(CoreKeys.FACE_KEYS);

    /// <summary>
    /// A face slider's pull, from -1 to 1 for its two ends. Steep round the middle, where nearly every
    /// face's sliders are, and easing toward the ends, so ordinary people differ as people do and the
    /// ends of a slider stay believable. Body sliders are as they were.
    /// </summary>
    public static double Pull(string key, double v) => !Face.Contains(key) || CoreKeys.UNIPOLAR.Contains(key) || key is "headSize" or "eyeSize" ? v : Sculpt.On ? v * 1.5 / (1 + 0.5 * Math.Abs(v)) : v * 2.5 / (1 + 1.2 * Math.Abs(v));

    /// <summary>The most a face target is taken, however many sliders lean on it.</summary>
    public static double Hold(double weight) => weight <= 0.9 ? weight : 0.9 + (weight - 0.9) * 0.45;

    // ------------------------------------------------------------ the two sides of a face

    static readonly (string Target, double Much)[] Sides =
    [
        ("eyebrows-height-up", 0.34), ("eyebrows-angle-up", 0.22), ("eye-height2-decr", 0.16), ("eye-eyefold-down", 0.3), ("eye-corner2-down", 0.2), ("eye-bag-incr", 0.25),
        ("mouth-angles-up", 0.26), ("cheek-volume-incr", 0.28), ("cheek-bones-incr", 0.18), ("nose-nostrils-width-incr", 0.22), ("nose-flaring-incr", 0.2),
        ("chin-bones-incr", 0.22), ("ear-trans-vert-up", 0.35), ("ear-wing-incr", 0.4), ("upperlip-height-incr", 0.2),
    ];
    // (Only what is seldom dragged weighs in, and gently: the unevenness drifts by a hair as a face is shaped, never jumps.)
    static readonly string[] From = ["jaw", "chin", "cheeks", "eyeSpacing", "eyeTilt", "browArch", "noseSize", "noseWidth", "lips", "mouthWidth", "ears", "noseHeight", "tipWidth", "chinWidth", "faceFat", "browHeight"];

    /// <summary>A person's own number from -1 to 1 for the n-th question, changing smoothly with their face.</summary>
    static double Own(Appearance look, int n)
    {
        double t = n * 2.399963 + 0.7;
        for (int j = 0; j < From.Length; j++) t += ((look.Slider(From[j]) ?? 0.5) - 0.5) * 5 * Math.Sin(n * 12.9898 + j * 78.233);
        return Math.Sin(t);
    }

    /// <summary>Make a shaped face a little uneven, in place: each side its own, by a millimetre or so.</summary>
    public static void Uneven(Appearance look, HumanAsset asset, float[] positions, float[] joints)
    {
        int eye = asset.Joint["eyeL"] * 3; float eyeY = joints[eye + 1], eyeZ = joints[eye + 2];
        for (int i = 0; i < Sides.Length; i++)
        {
            double own = Own(look, i);
            var tg = asset.Targets[asset.TargetByName[Sides[i].Target]];
            float k = (float)(Math.Abs(own) * Sides[i].Much * (Sculpt.On ? 0.45 * (1 - 0.8 * Growth.Youth(look)) : 1) * tg.Scale), side = own < 0 ? -1 : 1;
            for (int e = tg.Offset; e < tg.Offset + tg.Count; e++)
            {
                int v = asset.TargetIndex[e] * 3, d = e * 3;
                float s = Math.Clamp(positions[v] * side / 0.012f, 0, 1); if (s <= 0) continue;
                s = s * s * (3 - 2 * s) * k;
                positions[v] += asset.TargetDelta[d] * s; positions[v + 1] += asset.TargetDelta[d + 1] * s; positions[v + 2] += asset.TargetDelta[d + 2] * s;
            }
        }
        // The nose and the jaw a shade off the middle line.
        var skin = asset.FaceSkin();
        float nose = (float)Own(look, 31) * 0.0011f, jaw = (float)Own(look, 32) * 0.0014f;
        for (int v = 0; v < asset.Welded; v++)
        {
            int i = v * 3; if (skin[v] <= 0 || positions[i + 2] < eyeZ - 0.06f) continue;
            float down = eyeY - positions[i + 1], out_ = Math.Clamp((positions[i + 2] - eyeZ - 0.012f) / 0.02f, 0, 1), x = positions[i];
            float atNose = MathF.Exp(-(down - 0.04f) * (down - 0.04f) / 0.0003f) * out_ * MathF.Exp(-x * x / 0.0004f);
            float atJaw = Math.Clamp((down - 0.075f) / 0.035f, 0, 1);
            positions[i] += (nose * atNose + jaw * atJaw * atJaw) * skin[v];
        }
    }

    // ------------------------------------------------------------ the first residents

    static readonly string[] Fine =
    [
        "temples", "faceFat", "cheekHeight", "cheekHollow", "browHeight", "browDepth", "lidHeight", "lidFold", "eyeInner", "underEye",
        "noseProjection", "bridgeWidth", "bridgeProfile", "tipLift", "tipWidth", "nostrilFlare", "mouthHeight", "mouthDepth", "upperLip", "lowerLip", "bowShape", "philtrum",
        "chinWidth", "chinLength", "jawAngle", "jawLine", "foreheadHeight", "foreheadSlope", "skullBack", "eyeHeight", "eyeDepth", "noseHeight", "nostrilTilt", "earHeight", "earAngle", "earTilt", "earLobe",
        "headSize", "eyeSpacing", "eyeTilt", "noseSize", "noseWidth", "mouthWidth", "chin", "cheeks", "ears",
    ];

    static uint Hash(string s) { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12; h *= 0x297a2d39; return h ^ (h >> 15); }

    /// <summary>
    /// The town's first residents, by id: every face feature their look leaves exactly at the average is
    /// given a value of their own. What a look does name is kept, and so is the look itself: nothing is
    /// written to the world. Anyone else is returned as they are.
    /// </summary>
    public static Appearance Known(Appearance look, string? id, string? stage = null)
    {
        double aged = stage switch { "adult" => 0.22, "elder" => 0.8, _ => 0 };
        bool first = id is not null && First.Contains(id);
        if (!first && aged == 0) return look;
        var own = look.Clone();
        if (aged > 0) own.SetExtra("aged", aged);
        if (!first) return own;
        if (Sculpt.On) { own.SetExtra("head", id!); return own; }
        foreach (var key in Fine)
        {
            if (Math.Abs((look.Slider(key) ?? 0.5) - 0.5) > 1e-9) continue;
            double u = (Hash(id + key) & 0xffff) / 65536.0 + 1e-5, w = (Hash(key + id + "2") & 0xffff) / 65536.0;
            double v = Math.Clamp(0.5 + Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * w) * 0.13, 0.18, 0.82);
            if (typeof(Appearance).GetProperty(char.ToUpperInvariant(key[0]) + key[1..]) is { } p && p.PropertyType == typeof(double)) p.SetValue(own, v);
            else own.SetExtra(key, v);
        }
        return own;
    }

    /// <summary>What years do to a face and a body, as targets at full age: flesh lower and thinner, bone nearer the skin.</summary>
    public static readonly (string Target, double Much)[] Years =
    [
        ("eye-bag-incr", 0.6), ("eye-eyefold-down", 0.45), ("eye-height2-decr", 0.2), ("cheek-trans-down", 0.6), ("cheek-inner-decr", 0.45), ("cheek-volume-decr", 0.35), ("chin-jaw-drop-incr", 0.5),
        ("neck-double-incr", 0.25), ("ear-lobe-incr", 0.6), ("ear-scale-incr", 0.25), ("nose-point-down", 0.25), ("nose-volume-incr", 0.2), ("upperlip-volume-decr", 0.6), ("lowerlip-volume-decr", 0.4),
        ("mouth-angles-down", 0.3), ("forehead-temple-decr", 0.3), ("eyebrows-height-down", 0.25), ("stomach-tone-decr", 0.4), ("upperarm-muscle-decr", 0.35), ("lowerleg-muscle-decr", 0.3), ("upperleg-muscle-decr", 0.3), ("buttocks-volume-decr", 0.3),
    ];

    static readonly HashSet<string> First = ["mira", "jonah", "adele", "ren", "nia", "soren", "maren", "tess", "hugo"];
}
