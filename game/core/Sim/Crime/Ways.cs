using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// A way it is done, as a story card: a title and a line, never how. What matters to the game is where it can be, whether
/// there is something to get first (or it is a thing of their <paramref name="Own"/>), how likely it is to go through, and what it tends to leave behind.
/// </summary>
public sealed record Way(string Id, string Name, string Line, string[] Places, string? Thing, double Odds, bool Struggle, bool Unseen, bool Own = false)
{
    public static readonly Way[] All =
    {
        new("cup", "A bitter cup", "Something in a cup, handed over with a smile", new[] { "home" }, "a little brown bottle", 0.25, false, true),
        new("candlestick", "The heavy candlestick", "The oldest one in the book", new[] { "home" }, "a heavy candlestick", 0.3, true, false, Own: true),
        new("dark", "A shove in the dark", "A dark corner, and nobody about", new[] { "out" }, null, 0.22, true, true),
        new("stairs", "A fall", "People do fall", new[] { "home" }, null, 0.2, true, false),
    };

    public static Way? Of(string? id) => Array.Find(All, (way) => way.Id == id);

    /// <summary>What a resident would come to, by their nature.</summary>
    internal static Way For(World world, Agent agent, Agent target, Plan plan)
    {
        var hot = Disposition.Has(agent, "hot-headed");
        var quiet = Disposition.Has(agent, "loner") || Disposition.Has(agent, "bookish") || Disposition.Has(agent, "anxious");
        // (With others in the house, they are more often alone out of doors.)
        var company = Family.GrownAt(world, target.HouseholdId).Count > 1;
        double Pull(Way way) => Life.Hash(world, plan.Id, way.Id) + (way.Id switch { "candlestick" or "stairs" => hot ? 0.5 : 0, "cup" => quiet ? 0.5 : hot ? -0.4 : 0.1, _ => (agent.Traits.NightOwl ? 0.4 : 0.1) + (company ? 0.7 : 0) });
        // Never in a house with a child in it.
        var young = world.Agents.Exists((other) => other.HouseholdId == target.HouseholdId && !Grown.Is(other)) || Family.InfantsAt(world, target.HouseholdId).Any();
        return All.Where((way) => !young || way.Places[0] == "out").OrderByDescending(Pull).First();
    }
}
