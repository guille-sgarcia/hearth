using System;
using System.Globalization;

namespace Hearth.People;

/// <summary>
/// How far people are drawn from life: 0 the life-size realists, 1 mildly stylised (what the game ships with),
/// 2 strongly. One number of the machine's, not of the world's: no look, save or sim rule reads it. Everything that
/// differs between the steps asks <see cref="Of"/> here, so the whole look is tuned in one place.
/// <para>Set with <c>--style=0|1|2</c>, or kept in <c>user://people-style.txt</c>. It is read once, before the first figure
/// is cut: a figure's meshes hold it.</para>
/// </summary>
public static class Style
{
    static int? _step;
    /// <summary>Opt-in art experiment. Like Step, fixed before cutting the first figure; never serialized.</summary>
    public static bool Sculpt { get; internal set; } = typeof(Style).Assembly.GetName().Name == "Hearth"
        && Array.Exists(Godot.OS.GetCmdlineUserArgs(), arg => arg == "--faces=sculpt");

    /// <summary>0, 1 or 2.</summary>
    public static int Step
    {
        get => _step ??= Read();
        set => _step = Math.Clamp(value, 0, 2);
    }

    /// <summary>This step's number out of the three.</summary>
    public static float Of(float life, float mild, float strong) => Step switch { 0 => life, 1 => mild, _ => strong };
    public static double Of(double life, double mild, double strong) => Step switch { 0 => life, 1 => mild, _ => strong };

    /// <summary>The head beside life's: a little larger, so a face reads from across a room.</summary>
    public static float Head => Of(1f, 1.145f, 1.26f);
    /// <summary>The eyes' openings beside life's.</summary>
    public static float Eyes(bool feminine) => Sculpt ? Of(1f, feminine ? 1.21f : 1.17f, 1.29f)
        : feminine ? Of(1f, 1.36f, 1.6f) : Of(1f, 1.28f, 1.52f);
    /// <summary>The coloured ring beside life's 11.8 mm.</summary>
    public static float Iris => Sculpt ? Of(1.14f, 1.53f, 1.78f) : Of(1f, 1.36f, 1.66f);

    /// <summary>What each step adds to a face and a body, as targets: (mild, strong), on top of the slight house face.</summary>
    static readonly (string Target, double Mild, double Strong)[] Both =
    [
        // The eyes stand open and clear of the brow, not sunk under it; the lid still rests on the iris, or they stare.
        ("eye-height1-incr", 0.10, 0.2), ("eye-height2-incr", 0.06, 0.15), ("eye-height3-incr", 0.14, 0.25), ("eye-push1-out", 0.12, 0.2), ("eye-bag-decr", 0.45, 0.8),
        ("eyebrows-height-up", 0.30, 0.5), ("forehead-trans-forward", 0.15, 0.3), ("eye-eyefold-angle-up", 0.12, 0.2),
        // A smaller, softer nose; a jaw that tapers; cheeks held high.
        ("nose-scale-vert-decr", 0.25, 0.5), ("nose-volume-decr", 0.25, 0.5), ("nose-point-up", 0.15, 0.3), ("nose-hump-decr", 0.2, 0.4),
        ("cheek-trans-up", 0.45, 0.7), ("head-fat-decr", 0.45, 0.6), ("chin-jaw-drop-decr", 0.3, 0.5),
        // A mouth that lies back in the face and is wide enough to smile with.
        ("mouth-angles-up", 0.30, 0.4), ("mouth-depth-backward", 0.55, 0.7), ("mouth-scale-horiz-incr", 0.45, 0.6),
    ];
    static readonly (string Target, double Mild, double Strong)[] Feminine =
    [
        ("eye-corner2-up", 0.15, 0.3), ("chin-width-decr", 0.45, 0.65), ("chin-bones-decr", 0.45, 0.7), ("head-oval", 0.25, 0.35), ("head-invertedtriangular", 0.25, 0.4),
        ("nose-scale-horiz-decr", 0.2, 0.4), ("nose-point-width-decr", 0.2, 0.35), ("lowerlip-volume-decr", 0.15, 0.1),
        ("shoulder-dist-decr", 0.1, 0.2),
    ];
    static readonly (string Target, double Mild, double Strong)[] Masculine =
    [
        ("eyebrows-trans-backward", 0.45, 0.7), ("chin-prominent-incr", 0.15, 0.3), ("nose-width1-decr", 0.2, 0.4), ("head-invertedtriangular", 0.2, 0.3), ("chin-width-decr", 0.15, 0.2),
        ("upperlip-volume-incr", 0.15, 0.2), ("upperarm-shoulder-muscle-decr", 0.45, 0.45),
    ];

    /// <summary>A small child's features, at full childhood: little of a nose or a chin, round cheeks, a high round brow.</summary>
    public static (string Target, double Much)[] Childlike => Step == 0 ? [] :
        Sculpt ? [("neck-circ-decr", 0.4), ("ear-scale-decr", 0.2)] :
    [
        ("nose-scale-horiz-decr", 0.2), ("nose-scale-depth-decr", 0.2), ("nose-point-up", 0.25), ("nose-hump-decr", 0.3),
        ("chin-height-decr", 0.45), ("chin-prominent-decr", 0.35), ("chin-width-decr", 0.45), ("chin-bones-decr", 0.6), ("cheek-volume-incr", 0.55), ("cheek-bones-decr", 0.5), ("head-round", 0.5),
        ("eyebrows-trans-backward", 0.5), ("forehead-trans-forward", 0.35), ("mouth-scale-horiz-decr", 0.35), ("mouth-trans-up", 0.2), ("neck-circ-decr", 0.4), ("eye-bag-decr", 0.4), ("ear-scale-decr", 0.2),
    ];

    /// <summary>This step's targets for a body <paramref name="male"/> of the way to the masculine frame.</summary>
    public static System.Collections.Generic.IEnumerable<(string Target, double Much)> Targets(double male)
    {
        if (Step == 0) yield break;
        if (Sculpt)
        {
            yield return ("shoulder-dist-decr", Of(0, 0.1, 0.2) * (1 - male));
            yield return ("upperarm-shoulder-muscle-decr", 0.45 * male);
            yield return ("eye-bag-decr", 0.45);
            yield return ("eye-height1-incr", 0.15);
            yield return ("eye-height2-incr", 0.24 + 0.14 * male);
            yield return ("eye-height3-incr", 0.18);
            yield return ("eyebrows-trans-backward", 0.42 * male);
            yield return ("eye-corner2-up", 0.22 * (1 - male));
            yield break;
        }
        foreach (var (t, mild, strong) in Both) yield return (t, Of(0, mild, strong));
        foreach (var (t, mild, strong) in Feminine) yield return (t, Of(0, mild, strong) * (1 - male));
        foreach (var (t, mild, strong) in Masculine) yield return (t, Of(0, mild, strong) * male);
    }

    static int Read()
    {
        // (The motion tools and the tests build this file into their own, and have no engine to ask: one call into it ends them.)
        if (typeof(Style).Assembly.GetName().Name != "Hearth") return 1;
        foreach (var arg in Godot.OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--style=") && int.TryParse(arg[8..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int asked)) return Math.Clamp(asked, 0, 2);
        const string kept = "user://people-style.txt";
        if (Godot.FileAccess.FileExists(kept) && int.TryParse(Godot.FileAccess.GetFileAsString(kept).Trim(), out int n)) return Math.Clamp(n, 0, 2);
        return 1;
    }
}
