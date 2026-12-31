using System;
using System.Globalization;

namespace Hearth.People;

/// <summary>
/// How far people are drawn from life: 0 the life-size realists, 1 mildly stylised (what the game ships with),
/// 2 strongly. One number of the machine's, not of the world's: no look, save or sim rule reads it. Everything that
/// differs between the steps asks <see cref="Of"/> here, so the whole look is tuned in one place.
/// <para>Set with <c>--style=0|1|2</c>, or kept in <c>user://people-style.txt</c>, or changed in play. A figure's meshes hold it, so
/// it is part of what a figure is: whoever cuts one does it in <see cref="For"/>, and whoever keeps one keeps it by its step.</para>
/// </summary>
public static class Style
{
    static int? _step;

    /// <summary>0, 1 or 2.</summary>
    public static int Step
    {
        get => _cutting.Value is > 0 and var cut ? cut - 1 : _step ??= Read();
        set => _step = Math.Clamp(value, 0, 2);
    }
    // (One more than the step being cut on this thread and whatever it sets to work; 0: none, the setting's own.)
    static readonly System.Threading.AsyncLocal<int> _cutting = new();

    /// <summary>Cut at this step whatever the setting is moved to meanwhile: half a figure at one and half at another is nobody.</summary>
    public static IDisposable For(int step) => new Cutting(step);
    sealed class Cutting : IDisposable
    {
        readonly int _was = _cutting.Value;
        public Cutting(int step) => _cutting.Value = Math.Clamp(step, 0, 2) + 1;
        public void Dispose() => _cutting.Value = _was;
    }

    /// <summary>This step's number out of the three.</summary>
    public static float Of(float life, float mild, float strong) => Step switch { 0 => life, 1 => mild, _ => strong };
    public static double Of(double life, double mild, double strong) => Step switch { 0 => life, 1 => mild, _ => strong };

    /// <summary>The head beside life's: a little larger, so a face reads from across a room.</summary>
    public static float Head => Of(1f, 1.10f, 1.2f) * PlayLook.Head;
    /// <summary>The coloured ring beside life's 11.8 mm.</summary>
    public const float Iris = 1.17f;

    /// <summary>This step's targets for a body <paramref name="male"/> of the way to the masculine frame. (A face is shaped once, by hand: <see cref="Sculpt"/>.)</summary>
    public static System.Collections.Generic.IEnumerable<(string Target, double Much)> Targets(double male)
    {
        if (Step == 0) yield break;
        yield return ("shoulder-dist-decr", Of(0, 0.1, 0.2) * (1 - male));
        yield return ("upperarm-shoulder-muscle-decr", 0.45 * male);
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
