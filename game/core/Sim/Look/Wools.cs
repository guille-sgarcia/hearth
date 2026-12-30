using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim.Look;

/// <summary>One of the interface's wool colours: whose a label or a thread is.</summary>
/// <param name="Name">"berry"; what a save keeps.</param>
/// <param name="Hex">The cloth.</param>
/// <param name="Pale">Its words are ink, not cream, and it is not washed out further when it hangs over the world.</param>
public sealed record Wool(string Name, string Hex, bool Pale = false);

/// <summary>
/// Everyone's wool (docs/swarm/hud/final/design.md section 2). The people the lane begins with have one of their own;
/// anyone else gets the wool nearest in hue to their top that nobody in their household has, and keeps it
/// (<see cref="Agent.Wool"/>). The hues of the interface's red, orange and butter are left out on purpose.
/// </summary>
public static class Wools
{
    public static readonly Wool[] ALL =
    {
        new("berry", "#9b3570"), new("heather", "#7a559b"), new("iris", "#5a55a8"), new("ink", "#35437e"),
        new("slate", "#4a5a7c"), new("lake", "#22647f"), new("teal", "#2b6d67"), new("fern", "#4a7350"),
        new("moss", "#5c7030"), new("citron", "#c6c04a", true), new("orchid", "#dc9ac8", true), new("mist", "#9cc3d6", true),
    };

    static readonly Dictionary<string, string> FIRST = new()
    {
        ["mira"] = "berry", ["maren"] = "heather", ["adele"] = "ink", ["hugo"] = "slate", ["jonah"] = "lake",
        ["tess"] = "teal", ["nia"] = "fern", ["soren"] = "moss", ["ren"] = "citron",
    };

    /// <summary>The wool of this name, or null.</summary>
    public static Wool? Of(string? name) => name == null ? null : Array.Find(ALL, (w) => w.Name == name);

    /// <summary>This person's wool; whoever has none yet is given one, which goes into the save.</summary>
    public static Wool For(World world, Agent agent)
    {
        if (Of(agent.Wool) is { } has) return has;
        var taken = world.Agents.Where((a) => a != agent && a.HouseholdId == agent.HouseholdId)
            .Select((a) => Of(a.Wool)?.Name ?? FIRST.GetValueOrDefault(a.Id)).OfType<string>().ToHashSet();
        var own = FIRST.GetValueOrDefault(agent.Id);
        var chosen = own != null && !taken.Contains(own) ? Of(own)! : Nearest(agent.Appearance.Top, taken);
        agent.Wool = chosen.Name;
        return chosen;
    }

    /// <summary>The free wool nearest in hue to a colour. (A grey has no hue: the nearest in lightness, then.)</summary>
    public static Wool Nearest(string hex, IReadOnlySet<string> taken)
    {
        var (hue, colour, light) = Read(hex);
        var free = ALL.Where((w) => !taken.Contains(w.Name)).DefaultIfEmpty(ALL[0]);
        return free.OrderBy((w) =>
        {
            var (h, _, l) = Read(w.Hex);
            var turn = Math.Abs(h - hue);
            return colour < 0.08 ? Math.Abs(l - light) * 360 : Math.Min(turn, 360 - turn) + Math.Abs(l - light) * 20;
        }).First();
    }

    /// <summary>Hue 0..360, chroma and lightness 0..1 of "#rrggbb"; anything else reads as a middle grey.</summary>
    static (double Hue, double Chroma, double Light) Read(string hex)
    {
        if (hex is not { Length: 7 } || hex[0] != '#' || !int.TryParse(hex[1..], System.Globalization.NumberStyles.HexNumber, null, out var all)) return (0, 0, 0.5);
        double r = (all >> 16 & 255) / 255.0, g = (all >> 8 & 255) / 255.0, b = (all & 255) / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), c = max - min;
        var hue = c == 0 ? 0 : max == r ? 60 * ((g - b) / c) : max == g ? 60 * ((b - r) / c + 2) : 60 * ((r - g) / c + 4);
        return ((hue + 360) % 360, c, (max + min) / 2);
    }
}
