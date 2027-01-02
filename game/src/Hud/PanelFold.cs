using System.Collections.Generic;

namespace Hearth.Hud;

/// <summary>
/// Whether a workplace's board stands open. By itself it does while something there waits for the player: the morning's routine, or a
/// case. What the player says holds against that: folded, it stays folded until there is something new.
/// </summary>
public sealed class PanelFold
{
    readonly HashSet<string> seen = new();
    bool? said;
    bool needed;

    /// <summary>The player opens or folds it.</summary>
    public void Say(bool open) => said = open;

    /// <param name="need">The routine there still wants doing.</param>
    /// <param name="waiting">What waits, by name; empty when the player is somewhere else.</param>
    public bool Open(bool need, IReadOnlyList<string> waiting)
    {
        var news = need && !needed;
        needed = need;
        foreach (var one in waiting) news |= seen.Add(one);
        if (news) said = null;
        return said ?? (need || waiting.Count > 0);
    }
}
