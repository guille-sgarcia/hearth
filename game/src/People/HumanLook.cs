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
        ("jaw", [O("chin-width-incr", 1, 0.7), O("chin-width-decr", -1, 0.3), O("chin-bones-incr", 1, 0.5), O("chin-bones-decr", -1, 0.3), O("head-square", 1, 0.32), O("head-oval", -1, 0.4)]),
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

    /// <summary>The targets the face sliders lean on: held where several lean on one (<see cref="Individual.Hold"/>).</summary>
    static readonly string[] FaceTargets = Leaned();
    static string[] Leaned()
    {
        var names = new HashSet<string>(); var face = new HashSet<string>(Hearth.Core.Sim.Look.ShapeKeys.FACE_KEYS);
        foreach (var (key, drives) in SliderTargets)
            if (face.Contains(key)) foreach (var d in drives) { if (d.Lo is null) names.Add(d.Stem); else { names.Add($"{d.Stem}-{d.Lo}"); names.Add($"{d.Stem}-{d.Hi}"); } }
        return [.. names];
    }

    static readonly HashSet<string> FeminineOnly = ["breastLift", "breastSpacing", "breastShape"];

    /// <summary>
    /// Face targets every person of a frame carries, under the face sliders (HOUSE_FACE): what is left of
    /// the drawn house face is a light hint of it, and the head brought to average breadth and length.
    /// </summary>
    public static readonly Dictionary<string, double> HouseFaceFeminine = new()
    {
        ["eye-corner2-up"] = 0.198, ["eye-bag-decr"] = 0.264, ["nose-scale-vert-decr"] = 0.198, ["mouth-trans-up"] = 0.099, ["cheek-volume-incr"] = 0.132,
        ["nose-volume-decr"] = 0.099, ["nose-point-width-decr"] = 0.132, ["nose-nostrils-width-decr"] = 0.099, ["nose-flaring-decr"] = 0.099, ["nose-hump-decr"] = 0.132,
        ["nose-point-up"] = 0.099, ["upperlip-volume-incr"] = 0.165, ["lowerlip-volume-incr"] = 0.247, ["lowerlip-height-incr"] = 0.099, ["cupidsbow-incr"] = 0.198,
        ["mouth-scale-horiz-incr"] = 0.25, ["mouth-angles-up"] = 0.35, ["chin-width-decr"] = 0.066, ["chin-height-decr"] = 0.132, ["head-scale-horiz-decr"] = 0.05,
        ["chin-prominent-incr"] = 0.066, ["cheek-inner-incr"] = 0.132, ["cheek-bones-incr"] = 0.05, ["head-fat-decr"] = 0.066, ["head-oval"] = 0.198,
        ["head-scale-depth-decr"] = 0.35,
    };
    public static readonly Dictionary<string, double> HouseFaceMasculine = new()
    {
        ["eye-corner2-up"] = 0.062, ["eye-eyefold-angle-up"] = 0.05, ["eye-bag-decr"] = 0.2, ["nose-point-width-decr"] = 0.25, ["nose-volume-decr"] = 0.15,
        ["nose-scale-horiz-decr"] = 0.125, ["nose-nostrils-width-decr"] = 0.125, ["nose-base-up"] = 0.075, ["nose-hump-decr"] = 0.075, ["nose-flaring-decr"] = 0.15,
        ["nose-width1-decr"] = 0.15, ["head-scale-vert-decr"] = 0.1, ["forehead-temple-incr"] = 0.125, ["cheek-bones-incr"] = 0.025, ["head-oval"] = 0.087,
        ["head-invertedtriangular"] = 0.15, ["chin-bones-incr"] = 0.075, ["chin-prominent-incr"] = 0.15, ["mouth-trans-up"] = 0.075, ["chin-height-decr"] = 0.15,
        ["chin-jaw-drop-decr"] = 0.25, ["cheek-inner-decr"] = 0.2, ["cheek-volume-decr"] = 0.212, ["cheek-trans-up"] = 0.1, ["head-fat-decr"] = 0.175,
        ["eyebrows-trans-forward"] = 0.037, ["eyebrows-height-up"] = 0.15, ["upperlip-volume-incr"] = 0.125, ["upperlip-height-incr"] = 0.075, ["lowerlip-volume-incr"] = 0.212,
        ["lowerlip-height-incr"] = 0.075, ["cupidsbow-incr"] = 0.175, ["mouth-scale-horiz-incr"] = 0.2, ["mouth-angles-up"] = 0.6, ["head-scale-depth-decr"] = 0.7,
        ["head-scale-horiz-incr"] = 0.15, ["eye-trans-in"] = 0.25,
    };
    /// <summary>Hearth's house body over MakeHuman's average (HOUSE_BODY).</summary>
    public static readonly Dictionary<string, double> HouseBodyFeminine = new()
    {
        ["upperleg-height-incr"] = 0.15, ["lowerleg-height-incr"] = 0.15, ["waist-circ-decr"] = 0.2,
    };
    public static readonly Dictionary<string, double> HouseBodyMasculine = new()
    {
        ["shoulder-dist-incr"] = 0.1, ["waist-circ-decr"] = 0.1,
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
        // (A sculpted head is shaped once, by hand: none of the piles of targets that made the generated one.)
        if (!Sculpt.On) foreach (var (k, v) in HouseFaceFeminine) Put(k, female * v);
        if (!Sculpt.On) foreach (var (k, v) in HouseFaceMasculine) Put(k, male * v);
        foreach (var (k, v) in HouseBodyFeminine) Put(k, female * v);
        foreach (var (k, v) in HouseBodyMasculine) Put(k, male * v);
        foreach (var (k, v) in Style.Targets(male)) if (!Sculpt.On || k.StartsWith("shoulder") || k.StartsWith("upperarm")) Put(k, v);
        if (!Sculpt.On) foreach (var (k, v) in Style.Childlike) Put(k, v * Growth.Youth(look));
        double chest = 2 * look.Chest - 1;
        Put(chest < 0 ? "pectoral-decr" : "pectoral-incr", male * Math.Abs(chest));
        foreach (var (key, drives) in SliderTargets)
        {
            var value = look.Slider(key);
            if (value is not double s || !double.IsFinite(s)) continue;
            // (A sculpted child has a child's features already: of these sliders only what is this child's own counts.)
            if (Sculpt.On && Growth.Youth(look) is > 0 and var young)
                foreach (var (face, to) in Hearth.Core.Sim.Look.YoungLook.FACE)
                    if (face == key) { double rest = ShapeKeys.Unipolar.Contains(key) ? 0 : 0.5; s = rest + s - (rest + (to - rest) * young * Hearth.Core.Sim.Look.YoungLook.FACE_SHARE); }
            double v = ShapeKeys.Unipolar.Contains(key) ? Math.Clamp(s, 0, 1) : 2 * Math.Clamp(s, 0, 1) - 1;
            v = Individual.Pull(key, v);
            // (The sculpted nose is a small one already: taken all the way down, nothing of its tip was left.)
            if (Sculpt.On && key == "noseSize" && v < 0) v *= 0.4;
            double k = FeminineOnly.Contains(key) ? female : 1;
            foreach (var d in drives)
            {
                if (d.Lo is not null) Put($"{d.Stem}-{(v < 0 ? d.Lo : d.Hi)}", Math.Abs(v) * d.K * k);
                else if (Math.Sign(v) == d.Side) Put(d.Stem, Math.Abs(v) * d.K * k);
            }
        }
        if (look.Slider("aged") is { } aged && aged > 0) foreach (var (name, much) in Individual.Years) Put(name, much * Math.Clamp(aged, 0, 1));
        foreach (var name in FaceTargets) if (out_.TryGetValue(name, out var w) && w > 0.9) out_[name] = Individual.Hold(w);
        Put("expr-jaw", -(0.12 + 0.13 * male));
        return out_;
    }
}
