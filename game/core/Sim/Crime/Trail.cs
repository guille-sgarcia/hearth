using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The lane's own record of who was where: a place and from when to when, by the minute. It is kept only while something may
/// come to need it, and only for a day and a half. What a case keeps of it (<see cref="Case.Stays"/>) is what witnesses go by.
/// </summary>
public static class Trail
{
    const double KEEP = 36 * 60;

    static bool Wanted(World world, CrimeState state) => Crime.Petty(world) || state.Bodies.Count > 0 || state.Plans.Exists((plan) => plan.State != "over")
        // (Who came in late that evening is asked an hour after it.)
        || state.Cases.Exists((item) => item.Kind is "killing" or "attempt" && item.Evening != true && Life.Now(world) - item.At < 180);

    /// <summary>The chunk somebody is in; what lies between the houses is the lane.</summary>
    public static string PlaceOf(Agent agent) => Layout.ChunkContaining(agent.X, agent.Z)?.Id ?? "cinder-street";

    /// <summary>Under the open sky: in no house, no workplace, and not at the station.</summary>
    internal static bool Outdoors(double x, double z) => Layout.InsideClosedHouse(x, z) == null && Workplaces.InsideWorkplace(x, z) == null && Layout.InsidePavilion(x, z) == null && Layout.ChunkContaining(x, z)?.Id != Station.Id;

    internal static void Minute(World world, CrimeState state, double now)
    {
        if (!Wanted(world, state))
        {
            if (state.Trail.Count > 0) state.Trail.Clear();
            return;
        }
        foreach (var agent in world.Agents)
        {
            var place = PlaceOf(agent);
            var last = state.Trail.FindLast((stay) => stay.Who == agent.Id);
            if (last != null && last.Place == place && now - last.Until <= 90) last.Until = now;
            else state.Trail.Add(new Stay { Who = agent.Id, Place = place, From = now, Until = now });
        }
        if (Math.Floor(now) % 60 == 0) state.Trail.RemoveAll((stay) => stay.Until < now - KEEP);
    }

    /// <summary>What a case keeps: everybody's whereabouts from some hours before it until now.</summary>
    internal static List<Stay> Around(CrimeState state, double at, double before = 300) =>
        state.Trail.Where((stay) => stay.Until >= at - before).Select((stay) => new Stay { Who = stay.Who, Place = stay.Place, From = stay.From, Until = stay.Until }).ToList();
}
