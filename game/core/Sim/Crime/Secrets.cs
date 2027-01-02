using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// What is on somebody's conscience, or was told to them to keep: theirs alone. They feel it, it weighs on their mood, and the one
/// who plays them can read it; nothing else says it aloud, writes it down or gives it as a reason. Whatever reads a memory or a
/// mood of somebody to show it or tell it to another asks here, and nowhere else is it decided (docs/swarm/crime-secrets.md).
/// </summary>
public static class Secrets
{
    /// <summary>Memories of this kind are nobody else's.</summary>
    static bool Kept(string? kind) => kind is "dark_did" or "dark_heart" or "dark_page" or "dark_hush" or "dark_told" or "dark_slip" or "petty_did" or "petty_caught";

    /// <summary>
    /// Moods that come of the same things. (That somebody cannot stop thinking of a wrong done to them is no secret: it is how a
    /// feud shows. What they mean to do about it is one.)
    /// </summary>
    static bool KeptMood(string? id) => id is "dark:thoughts" or "dark:guilt" or "dark:hush" or "dark:told" or "dark:relief" or "dark:friend" or "dark:word";

    public static bool Is(Memory? memory) => memory != null && Kept(memory.Told ?? memory.Kind);

    /// <summary>A mood out of <see cref="AgentLife.Shown"/> or <see cref="AgentLife.Moodlets"/>: by itself, or the memory it comes from.</summary>
    public static bool Is(Agent owner, Moodlet mood) => KeptMood(mood.Id) || mood.Source == "memory" && owner.Memory.Exists((memory) => (memory.Id ?? memory.Text) == mood.Id && Is(memory));

    /// <summary>May the one who plays read this of that person? Their own person's conscience is theirs to know.</summary>
    internal static bool From(World world, string? owner, Memory? memory) => Is(memory) && !world.Agents.Exists((agent) => agent.Id == owner && agent.Role == "player");

    /// <summary>The strongest mood of the sign asked for that others may know of.</summary>
    public static Moodlet? Open(Agent agent, bool? good = null)
    {
        foreach (var mood in agent.Life?.Shown ?? new()) if ((good == null || mood.Value > 0 == good) && !Is(agent, mood)) return mood;
        return null;
    }
}
