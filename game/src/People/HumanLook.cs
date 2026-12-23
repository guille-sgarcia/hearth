using System;
using System.Collections.Generic;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// Appearance -> MakeHuman target weights (port of <c>lookWeights</c> and its tables in
/// src/view/figure/human.ts): MakeHuman's macro maths for gender, weight, muscle and breasts,
/// Hearth's house face and body, and every shape slider as targets.
/// </summary>
public static class HumanLook
{
    /// <summary>A slider's targets: a bipolar pair (from 2s-1), or one target on one side.</summary>
    public readonly record struct Drive(string Stem, string? Lo, string? Hi, int Side, double K)
    {
        public static Drive Pair(string stem, string lo, string hi, double k) => new(stem, lo, hi, 0, k);
        public static Drive One(string name, int side, double k) => new(name, null, null, side, k);
    }

    static Drive P(string s, string lo, string hi, double k) => Drive.Pair(s, lo, hi, k);
    static Drive O(string s, int side, double k) => Drive.One(s, side, k);

    /// <summary>MakeHuman gender for each frame (0 female, 1 male).</summary>
    public static double FrameGender(string frame) => frame == "masculine" ? 1 : 0;

    /// <summary>Hearth's weight and muscle sliders default to 0.4; that is MakeHuman's average (0.5).</summary>
    public static double MacroValue(double slider) => slider >= 0.4 ? 0.5 + (slider - 0.4) * (0.5 / 0.6) : 0.5 * slider / 0.4;

    static (double min, double average, double max) Levels(double value)
    {
        double max = Math.Max(0, 2 * value - 1), min = Math.Max(0, 1 - 2 * value);
        return (min, 1 - max - min, max);
    }

    // The table, in the same order and with the same numbers as SLIDER_TARGETS (see the notes there).
    public static readonly (string key, Drive[] drives)[] SliderTargets =
    [
        ("shoulders", [P("shoulder-dist", "decr", "incr", 1)]),
        ("waist", [P("waist-circ", "decr", "incr", 1)]),
        ("hips", [P("hips-circ", "decr", "incr", 1), P("hip-scale-horiz", "decr", "incr", 0.5)]),
        ("legs", [P("upperleg-height", "decr", "incr", 0.2), P("lowerleg-height", "decr", "incr", 0.2)]),
        ("headSize", [P("head-scale-horiz", "decr", "incr", 0.35), P("head-scale-vert", "decr", "incr", 0.35), P("head-scale-depth", "decr", "incr", 0.35)]),
        ("jaw", [O("chin-width-incr", 1, 0.7), O("chin-width-decr", -1, 0.3), O("chin-bones-incr", 1, 0.5), O("chin-bones-decr", -1, 0.3), O("head-square", 1, 0.6), O("head-oval", -1, 0.4)]),
        ("chin", [O("chin-prominent-incr", 1, 0.6), O("chin-prominent-decr", -1, 0.3), O("chin-height-incr", 1, 0.6), O("chin-height-decr", -1, 0.3)]),
        ("cheeks", [O("cheek-bones-decr", -1, 1), O("cheek-bones-incr", 1, 0.4), O("cheek-volume-incr", 1, 0.6), O("cheek-volume-decr", -1, 0.4)]),
        ("eyeSize", [P("eye-scale", "decr", "incr", 0.8)]),
        ("eyeSpacing", [P("eye-trans", "in", "out", 0.7)]),
        ("eyeTilt", [P("eye-eyefold-angle", "down", "up", 1), P("eye-corner2", "down", "up", 0.5)]),
        ("browArch", [P("eyebrows-angle", "down", "up", 0.6)]),
        ("noseSize", [P("nose-scale-vert", "decr", "incr", 0.8), P("nose-scale-depth", "decr", "incr", 0.7), P("nose-volume", "decr", "incr", 0.4)]),
        ("noseWidth", [P("nose-scale-horiz", "decr", "incr", 0.7), P("nose-nostrils-width", "decr", "incr", 0.5)]),
        ("lips", [P("upperlip-volume", "decr", "incr", 0.8), P("lowerlip-volume", "decr", "incr", 0.7), P("cupidsbow", "decr", "incr", 0.5)]),
        ("mouthWidth", [P("mouth-scale-horiz", "decr", "incr", 0.6)]),
        ("smile", [P("mouth-angles", "down", "up", 0.7)]),
        ("ears", [P("ear-scale", "decr", "incr", 0.8)]),
        ("neckWidth", [P("neck-circ", "decr", "incr", 0.6), P("neck-scale-horiz", "decr", "incr", 0.3)]),
        ("doubleChin", [P("neck-double", "decr", "incr", 0.8)]),
        ("torsoLength", [P("waisttohip", "decr", "incr", 0.5)]),
        ("vShape", [P("torso-vshape", "decr", "incr", 0.6), O("dorsi-incr", 1, 0.4)]),
        ("ribcage", [P("underbust-circ", "decr", "incr", 0.6)]),
        ("belly", [O("stomach-pregnant-decr", -1, 0.6), O("stomach-tone-incr", -1, 0.5), O("stomach-pregnant-incr", 1, 0.35), O("stomach-tone-decr", 1, 0.6)]),
        ("buttocks", [P("buttocks-volume", "decr", "incr", 0.8)]),
        ("waistHeight", [P("hip-waist", "down", "up", 0.6)]),
        ("breastLift", [P("breast-trans", "down", "up", 0.7)]),
        ("breastSpacing", [P("breast-dist", "decr", "incr", 0.7)]),
        ("breastShape", [P("breast-point", "decr", "incr", 0.7), P("breast-volume-vert", "down", "up", 0.35)]),
        ("upperArmFat", [P("upperarm-fat", "decr", "incr", 0.9)]),
        ("upperArmMuscle", [P("upperarm-muscle", "decr", "incr", 0.9), O("upperarm-shoulder-muscle-decr", -1, 0.45), O("upperarm-shoulder-muscle-incr", 1, 0.63)]),
        ("forearmFat", [P("lowerarm-fat", "decr", "incr", 0.8)]),
        ("forearmMuscle", [P("lowerarm-muscle", "decr", "incr", 0.8)]),
        ("thighFat", [P("upperleg-fat", "decr", "incr", 0.9)]),
        ("thighMuscle", [P("upperleg-muscle", "decr", "incr", 0.9)]),
        ("calfFat", [P("lowerleg-fat", "decr", "incr", 0.9)]),
        ("calfMuscle", [P("lowerleg-muscle", "decr", "incr", 0.9)]),
        ("handSize", [P("hand-scale", "decr", "incr", 0.5)]),
        ("footSize", [P("foot-scale", "decr", "incr", 0.5)]),
        ("temples", [P("forehead-temple", "decr", "incr", 0.6)]),
        ("faceFat", [P("head-fat", "decr", "incr", 0.6)]),
        ("cheekHeight", [P("cheek-trans", "down", "up", 0.7)]),
        ("cheekHollow", [P("cheek-inner", "decr", "incr", 0.6)]),
        ("browHeight", [P("eyebrows-height", "down", "up", 0.6)]),
        ("browDepth", [P("eyebrows-trans", "backward", "forward", 0.6)]),
        ("lidHeight", [P("eye-height1", "decr", "incr", 0.6), P("eye-height2", "decr", "incr", 0.3)]),
        ("lidFold", [P("eye-eyefold", "down", "up", 0.7)]),
        ("eyeInner", [P("eye-epicanthus", "in", "out", 0.7), P("eye-corner1", "down", "up", 0.4)]),
        ("underEye", [P("eye-bag", "decr", "incr", 0.7), P("eye-bag-height", "decr", "incr", 0.3)]),
        ("noseProjection", [P("nose-trans-depth", "backward", "forward", 0.5)]),
        ("bridgeWidth", [P("nose-width1", "decr", "incr", 0.7), P("nose-width2", "decr", "incr", 0.5)]),
        ("bridgeProfile", [P("nose-hump", "decr", "incr", 0.6), P("nose-curve", "concave", "convex", 0.3)]),
        ("tipLift", [O("nose-point-down", -1, 0.35), O("nose-point-up", 1, 0.7)]),
        ("tipWidth", [P("nose-point-width", "decr", "incr", 0.7), P("nose-volume", "decr", "incr", 0.3)]),
        ("nostrilFlare", [P("nose-flaring", "decr", "incr", 0.7)]),
        ("mouthHeight", [P("mouth-trans", "down", "up", 0.5)]),
        ("mouthDepth", [P("mouth-depth", "backward", "forward", 0.5)]),
        ("upperLip", [P("upperlip-volume", "decr", "incr", 0.8), P("upperlip-height", "decr", "incr", 0.4)]),
        ("lowerLip", [P("lowerlip-volume", "decr", "incr", 0.8), P("lowerlip-height", "decr", "incr", 0.4)]),
        ("bowShape", [P("cupidsbow", "decr", "incr", 0.7), P("cupidsbow-width", "decr", "incr", 0.4)]),
        ("philtrum", [P("philtrum-volume", "decr", "incr", 0.8)]),
        ("chinWidth", [P("chin-width", "decr", "incr", 0.6)]),
        ("chinLength", [P("chin-height", "decr", "incr", 0.6)]),
        ("jawAngle", [P("chin-bones", "decr", "incr", 0.6)]),
        ("jawLine", [P("chin-jaw-drop", "decr", "incr", 0.7)]),
        ("underbite", [P("chin-prognathism", "decr", "incr", 0.5)]),
        ("outlineOval", [O("head-oval", 1, 0.6)]),
        ("outlineRound", [O("head-round", 1, 0.6)]),
        ("outlineSquare", [O("head-square", 1, 0.6)]),
        ("outlineDiamond", [O("head-diamond", 1, 0.6)]),
        ("outlineHeart", [O("head-invertedtriangular", 1, 0.6)]),
        ("foreheadHeight", [O("forehead-scale-vert-decr", -1, 0.6), O("forehead-scale-vert-incr", 1, 0.35)]),
        ("foreheadSlope", [P("forehead-trans", "backward", "forward", 0.6)]),
        ("skullBack", [P("head-back-scale-depth", "decr", "incr", 0.5)]),
        ("eyeHeight", [P("eye-trans-vert", "down", "up", 0.5)]),
        ("eyeDepth", [P("eye-push1", "in", "out", 0.6)]),
        ("noseHeight", [P("nose-trans-vert", "down", "up", 0.4)]),
        ("nostrilTilt", [P("nose-nostrils-angle", "down", "up", 0.6)]),
        ("earHeight", [P("ear-trans-vert", "down", "up", 0.5)]),
        ("earAngle", [P("ear-wing", "decr", "incr", 0.7)]),
        ("earTilt", [P("ear-rot", "backward", "forward", 0.5)]),
        ("earLobe", [P("ear-lobe", "decr", "incr", 0.8)]),
        ("dimples", [O("dimples-in", 1, 1)]),
        ("chinCleft", [O("chin-cleft-incr", 1, 1)]),
        ("earPoint", [O("ear-shape-pointed", 1, 1)]),
        ("outlineLong", [O("head-rectangular", 1, 0.6)]),
        ("outlineTriangle", [O("head-triangular", 1, 0.6)]),
    ];

    static readonly HashSet<string> FeminineOnly = ["breastLift", "breastSpacing", "breastShape"];

    /// <summary>Face targets every person of a frame carries, under the face sliders (HOUSE_FACE).</summary>
    public static readonly Dictionary<string, double> HouseFaceFeminine = new()
    {
        ["eye-scale-incr"] = 0.5, ["eye-height1-decr"] = 0.9, ["eye-height2-decr"] = 0.32, ["eye-height3-decr"] = 0.35,
        ["eye-corner2-up"] = 0.6, ["eye-bag-decr"] = 0.8, ["nose-scale-vert-decr"] = 0.6, ["mouth-trans-up"] = 0.3,
        ["cheek-volume-incr"] = 0.4, ["nose-volume-decr"] = 0.3, ["nose-point-width-decr"] = 0.4, ["nose-nostrils-width-decr"] = 0.3,
        ["nose-flaring-decr"] = 0.3, ["nose-hump-decr"] = 0.4, ["nose-point-up"] = 0.3, ["upperlip-volume-incr"] = 0.5,
        ["lowerlip-volume-incr"] = 0.75, ["lowerlip-height-incr"] = 0.3, ["cupidsbow-incr"] = 0.6, ["mouth-scale-horiz-incr"] = 0.15,
        ["mouth-angles-up"] = 0.8, ["chin-width-decr"] = 0.2, ["chin-height-decr"] = 0.4, ["head-scale-horiz-decr"] = 0.15,
        ["chin-prominent-incr"] = 0.2, ["mouth-depth-backward"] = 0.7, ["mouth-scale-depth-decr"] = 0.8, ["cheek-inner-incr"] = 0.4,
        ["cheek-bones-incr"] = 0.15, ["head-fat-decr"] = 0.2, ["head-oval"] = 0.6,
    };
    public static readonly Dictionary<string, double> HouseFaceMasculine = new()
    {
        ["eye-scale-incr"] = 1, ["eye-height2-incr"] = 0.2, ["eye-height1-decr"] = 0.8, ["eye-height3-decr"] = 0.45,
        ["eye-corner2-up"] = 0.25, ["eye-eyefold-angle-up"] = 0.2, ["eye-bag-decr"] = 0.8, ["nose-point-width-decr"] = 1,
        ["nose-volume-decr"] = 0.6, ["nose-scale-horiz-decr"] = 0.5, ["nose-nostrils-width-decr"] = 0.5, ["nose-base-up"] = 0.3,
        ["nose-hump-decr"] = 0.3, ["nose-flaring-decr"] = 0.6, ["nose-width1-decr"] = 0.6, ["head-scale-horiz-decr"] = 0.1,
        ["head-scale-vert-decr"] = 0.45, ["forehead-temple-incr"] = 0.5, ["cheek-bones-incr"] = 0.1, ["head-oval"] = 0.35,
        ["head-invertedtriangular"] = 0.6, ["chin-bones-incr"] = 0.3, ["chin-prominent-incr"] = 0.6, ["mouth-depth-backward"] = 0.3,
        ["mouth-trans-up"] = 0.3, ["chin-height-decr"] = 0.6, ["chin-jaw-drop-decr"] = 1, ["cheek-inner-decr"] = 0.8,
        ["cheek-volume-decr"] = 0.85, ["cheek-trans-up"] = 0.4, ["head-fat-decr"] = 0.7, ["eyebrows-trans-forward"] = 0.15,
        ["eyebrows-height-up"] = 0.6, ["upperlip-volume-incr"] = 0.5, ["upperlip-height-incr"] = 0.3, ["lowerlip-volume-incr"] = 0.85,
        ["lowerlip-height-incr"] = 0.3, ["cupidsbow-incr"] = 0.7, ["mouth-scale-horiz-incr"] = 0.3, ["mouth-angles-up"] = 0.5,
    };
    /// <summary>Hearth's house body over MakeHuman's average (HOUSE_BODY).</summary>
    public static readonly Dictionary<string, double> HouseBodyFeminine = new()
    {
        ["upperleg-height-incr"] = 0.95, ["lowerleg-height-incr"] = 0.95, ["waist-circ-decr"] = 0.3, ["hips-circ-incr"] = 0.12,
    };
    public static readonly Dictionary<string, double> HouseBodyMasculine = new()
    {
        ["shoulder-dist-incr"] = 0.6, ["upperleg-height-incr"] = 0.35, ["lowerleg-height-incr"] = 0.3, ["waist-circ-decr"] = 0.15,
    };

    static readonly string[] Lvl = ["min", "average", "max"];

    /// <summary>Weight of every shape target (and the closed rest mouth) for a look.</summary>
    public static Dictionary<string, double> Weights(Appearance look)
    {
        // (Insertion order matters only for float summation order; a list of names keeps it as in TS.)
        var out_ = new Dictionary<string, double>();
        void Put(string name, double w) { if (w != 0) out_[name] = (out_.TryGetValue(name, out var o) ? o : 0) + w; }
        // (Before thirteen a boy's and a girl's body and face are much alike: both sit near the middle.)
        double male = Growth.Frame(look, FrameGender(look.Frame));
        double female = 1 - male;
        var muscle = Levels(Math.Max(MacroValue(look.Muscle), 0.25 + 0.625 * look.Muscle));
        var weight = Levels(MacroValue(look.Weight));
        double heft = (look.Weight - 0.4) / (look.Weight >= 0.4 ? 0.6 : 0.4);
        Put(heft >= 0 ? "waist-circ-incr" : "waist-circ-decr", Math.Abs(heft) * (heft >= 0 ? 0.8 : 0.4));
        double[] mu = [muscle.min, muscle.average, muscle.max], we = [weight.min, weight.average, weight.max];
        foreach (var (g, gw) in new[] { ("female", female), ("male", male) })
        {
            Put($"race-{g}", gw);
            for (int m = 0; m < 3; m++)
                for (int w = 0; w < 3; w++)
                {
                    if (m == 1 && w == 1) continue;
                    Put($"universal-{g}-{Lvl[m]}muscle-{Lvl[w]}weight", gw * mu[m] * we[w]);
                }
        }
        var cup = Levels(look.Chest);
        double[] cu = [cup.min, cup.max];
        string[] cn = ["min", "max"];
        for (int m = 0; m < 3; m++)
            for (int w = 0; w < 3; w++)
                for (int c = 0; c < 2; c++) Put($"breast-{Lvl[m]}muscle-{Lvl[w]}weight-{cn[c]}cup", female * mu[m] * we[w] * cu[c]);
        foreach (var (k, v) in HouseFaceFeminine) Put(k, female * v);
        foreach (var (k, v) in HouseFaceMasculine) Put(k, male * v);
        foreach (var (k, v) in HouseBodyFeminine) Put(k, female * v);
        foreach (var (k, v) in HouseBodyMasculine) Put(k, male * v);
        double chest = 2 * look.Chest - 1;
        Put(chest < 0 ? "pectoral-decr" : "pectoral-incr", male * Math.Abs(chest));
        foreach (var (key, drives) in SliderTargets)
        {
            var value = look.Slider(key);
            if (value is not double s || !double.IsFinite(s)) continue;
            double v = ShapeKeys.Unipolar.Contains(key) ? Math.Clamp(s, 0, 1) : 2 * Math.Clamp(s, 0, 1) - 1;
            double k = FeminineOnly.Contains(key) ? female : 1;
            foreach (var d in drives)
            {
                if (d.Lo is not null) Put($"{d.Stem}-{(v < 0 ? d.Lo : d.Hi)}", Math.Abs(v) * d.K * k);
                else if (Math.Sign(v) == d.Side) Put(d.Stem, Math.Abs(v) * d.K * k);
            }
        }
        Put("expr-jaw", -(0.12 + 0.13 * male));
        return out_;
    }
}
