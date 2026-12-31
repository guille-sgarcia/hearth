using System;
using System.Collections.Generic;
using Hearth.Core.Sim.Look;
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
    public static double Pull(string key, double v) => !Face.Contains(key) || CoreKeys.UNIPOLAR.Contains(key) || key is "headSize" or "eyeSize" ? v : v * 1.35 / (1 + 0.35 * Math.Abs(v));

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
            float k = (float)(Math.Abs(own) * Sides[i].Much * 0.45 * (1 - 0.8 * Growth.Youth(look)) * tg.Scale), side = own < 0 ? -1 : 1;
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

    /// <summary>
    /// A look with what goes by who they are: a first resident's own head where the look names none (<see cref="Heads"/>), and their years.
    /// What a look does name is kept, and so is the look itself: nothing is written to the world.
    /// </summary>
    public static Appearance Known(Appearance look, string? id, string? stage = null)
    {
        // ("adult:52": the stage, and the years where they are known.)
        var part = stage?.Split(':') ?? [];
        double aged = part.Length == 2 && double.TryParse(part[1], System.Globalization.CultureInfo.InvariantCulture, out var years) ? Aged(years) : stage switch { "adult" => 0.22, "elder" => 0.8, _ => 0 };
        bool headless = Heads.Read(look.Text(Heads.KEY)) is null && id is not null;
        if (!headless && aged == 0) return look;
        var own = look.Clone();
        if (aged > 0) own.SetExtra("aged", aged);
        if (headless) own.SetExtra(Heads.KEY, Heads.FIRST.Contains(id!) ? id! : Heads.Of(id!, look.Feminine ? "feminine" : "masculine"));
        return own;
    }

    /// <summary>How far the years show, 0 to 1: hardly at thirty, plainly at fifty, wholly at eighty-five.</summary>
    public static double Aged(double years)
    {
        (double At, double Much)[] by = [(26, 0), (36, 0.16), (44, 0.34), (52, 0.56), (64, 0.74), (76, 0.9), (86, 1)];
        for (int i = 1; i < by.Length; i++) if (years < by[i].At) return Math.Max(0, by[i - 1].Much + (by[i].Much - by[i - 1].Much) * (years - by[i - 1].At) / (by[i].At - by[i - 1].At));
        return 1;
    }

    /// <summary>
    /// The colour brows and a beard grow in under hair of this colour (linear): the hair's own, a little darker. Hair no one is born with
    /// is a dye, and the brows and beard under it are brown.
    /// </summary>
    public static Rgb Undyed(Rgb hair)
    {
        float most = MathF.Max(hair.R, MathF.Max(hair.G, hair.B)), least = MathF.Min(hair.R, MathF.Min(hair.G, hair.B));
        if (most <= 0.02f || (most - least) / most < 0.2f || (hair.R >= hair.G && hair.G >= hair.B * 1.02f)) return hair;
        float light = Math.Clamp(0.3f * hair.R + 0.6f * hair.G + 0.1f * hair.B, 0.018f, 0.10f);
        return new Rgb(light * 1.35f, light * 0.86f, light * 0.58f);
    }

    /// <summary>What years do to a face and a body, as targets at full age: flesh lower, and a little thinner: the lines are the skin's (<see cref="SkinRelief"/>), and the cheeks stay cheeks.</summary>
    public static readonly (string Target, double Much)[] Years =
    [
        ("eye-bag-incr", 0.45), ("eye-eyefold-down", 0.45), ("eye-height2-decr", 0.05), ("cheek-trans-down", 0.45), ("cheek-inner-decr", 0.12), ("cheek-volume-decr", 0.05), ("chin-jaw-drop-incr", 0.35),
        ("neck-double-incr", 0.25), ("ear-lobe-incr", 0.6), ("ear-scale-incr", 0.25), ("nose-point-down", 0.25), ("nose-volume-incr", 0.2), ("upperlip-volume-decr", 0.35), ("lowerlip-volume-decr", 0.2),
        ("mouth-angles-down", 0.12), ("forehead-temple-decr", 0.3), ("eyebrows-height-down", 0.25), ("stomach-tone-decr", 0.4), ("upperarm-muscle-decr", 0.35), ("lowerleg-muscle-decr", 0.3), ("upperleg-muscle-decr", 0.3), ("buttocks-volume-decr", 0.3),
    ];
}
