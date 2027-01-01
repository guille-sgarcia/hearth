using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Core.Menu;

/// <summary>Someone who can be played first.</summary>
/// <param name="Line">"29 · works at the Harbor".</param>
public sealed record StartPerson(string Id, string Name, string Line, Appearance Look, bool Grown, string Wool = "");

/// <summary>A household to begin with: who lives there and what they have.</summary>
public sealed record StartHome(string Id, string Name, string Tenure, double Marks, List<StartPerson> People);

/// <summary>A new game from the title screen: the households to choose from, and the lane begun with one of them.</summary>
public static class NewGames
{
    public static List<StartHome> Homes(World world) => world.Households
        .Select((home) =>
        {
            var people = home.MemberIds.Select((id) => world.Agents.FirstOrDefault((agent) => agent.Id == id)).Where((agent) => agent != null).Select((agent) => agent!).ToList();
            var purse = world.Economy?.Households.FirstOrDefault((one) => one.Id == home.Id);
            return new StartHome(home.Id, home.Name, home.Tenure == "own" ? "Their own home" : "Rented", Math.Floor(purse?.Marks ?? people.Sum((agent) => agent.Money)),
                people.OrderBy((agent) => Grown.Is(agent) ? 0 : 1).Select((agent) => new StartPerson(agent.Id, agent.Name, Line(agent), agent.Appearance, Grown.Is(agent), Hearth.Core.Sim.Look.Wools.For(world, agent).Name)).ToList());
        })
        .Where((home) => home.People.Count > 0)
        .ToList();

    static string Line(Agent agent)
    {
        var years = $"{(long)Math.Floor(Aging.YearsOf(agent))}";
        var site = Jobs.JobFor(agent.Id) is { } job ? Workplaces.WORK_SITES.FirstOrDefault((one) => one.Id == job.WorkplaceId) : null;
        return site != null ? $"{years} · {site.Name}" : years;
    }

    /// <summary>
    /// The lane on its first morning, played from this household, by this member of it (null or unknown: its first).
    /// The people and the houses are the seed's; <paramref name="chance"/> (0..1) sets the days' own luck, so two games
    /// on the same lane go different ways. Null leaves the seed's.
    /// </summary>
    public static World Begin(double seed, string? householdId, string? agentId = null, double? chance = null)
    {
        var world = Worlds.CreateFurnishedLane(seed);
        if (chance is { } luck && double.IsFinite(luck)) world.Rng = Math.Floor(Math.Clamp(luck, 0, 1) * 2147483646) + 1;
        if (householdId != null) Households.SwitchHousehold(world, householdId);
        var player = world.Agents.FirstOrDefault((agent) => agent.Role == "player");
        var asked = world.Agents.FirstOrDefault((agent) => agent.Id == agentId);
        if (player != null && asked != null && asked != player && asked.HouseholdId == player.HouseholdId)
        {
            player.Role = "resident";
            if (player.Action?.Type == "go" && player.Action.Next?.Type == "idle") player.Action = null;
            if (asked.Action?.Type == "go") Actions.CancelAction(world, asked);
            asked.Role = "player";
        }
        Guide.Begin(world);
        return world;
    }
}
