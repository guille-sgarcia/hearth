using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Who comes to a hearing. It is held at the station at ten; those who loved the one it was done to, and those who stand by the one
/// it is about, come if they are free, and sit on the public bench. What they take home from it, they truly heard there.
/// </summary>
static class Hearings
{
    const double SEATS = 5;
    /// <summary>Minutes before it that people set out: it is a long lane.</summary>
    const double SETS_OUT = 115;

    /// <summary>After breakfast: who sets out. Nobody is taken from work for it, nor from a child.</summary>
    static void Call(World world, Case item, Hearing hearing)
    {
        hearing.Goers = new();
        foreach (var row in world.Agents.Where((agent) => agent.Life != null && Grown.Is(agent) && agent.Role != "player" && agent.Id != hearing.Who && Autonomy.Full(agent) && !Law.Kept(world, agent.Id))
            .Select((agent) => (Who: agent, How: Math.Max(Near(world, agent, hearing.Who), item.Victim == null ? 0 : agent.Id == item.Victim ? 200 : Near(world, agent, item.Victim))))
            .Where((row) => row.How >= 45).OrderByDescending((row) => row.How).ThenBy((row) => row.Who.Id, StringComparer.Ordinal))
        {
            if (hearing.Goers.Count >= SEATS) break;
            if (Commute.Today(world, row.Who) is { } job && job.Start < hearing.At % 1440 + 60 && job.End > 9 * 60) continue;
            if (Family.InfantsAt(world, row.Who.HouseholdId).Any() && Family.GrownAt(world, row.Who.HouseholdId).Count < 2) continue;
            hearing.Goers.Add(new JailVisit { Who = row.Who.Id, Until = hearing.At + 40 });
        }
    }

    static double Near(World world, Agent agent, string id) => agent.Memory.FindLast((memory) => memory.Kind == "grief" && memory.About == id) is { } grief ? 45 + (grief.Weight ?? 0) * 0.4 : Crime.Find(world, id) == null ? 0 : Family.Fondness(world, agent, id);

    /// <summary>On the public bench and beside it, all of them inside.</summary>
    internal static Spot Seat(World world, int n)
    {
        var bench = Station.Bench(world);
        var (dx, dz) = (n % SEATS) switch { 0 => (0.0, 0.0), 1 => (0.9, 0.0), 2 => (0.0, 0.8), 3 => (0.9, 0.8), _ => (0.0, -0.8) };
        return new Spot(bench.X + dx, bench.Z + dz);
    }

    internal static void Minute(World world, CrimeState state, double now)
    {
        foreach (var item in state.Cases)
        {
            if (item.State != "charged" || item.Hearing is not { Guilty: null } hearing || now < hearing.At - SETS_OUT || now > hearing.At + 40) continue;
            if (hearing.Goers == null)
            {
                Call(world, item, hearing);
                if (world.Agents.Find((agent) => agent.Role == "player") is { } me && me.Id != hearing.Who && !Law.Kept(world, me.Id)) Actions.Notify(world, $"{Family.NameOf(world, hearing.Who)} is heard at ten, at the station. Anybody may come");
            }
            for (var n = 0; n < hearing.Goers!.Count; n++)
            {
                var goer = hearing.Goers[n];
                if (Crime.Find(world, goer.Who) is not { } who || who.Role == "player" || now - goer.Sent < 5 || !Plots.Free(world, who)) continue;
                var seat = Seat(world, n);
                if (Math.Abs(who.X - seat.X) + Math.Abs(who.Z - seat.Z) < 2) continue;
                goer.Sent = now;
                if (who.Action != null) Actions.StopAction(world, who);
                Actions.QueueWalk(world, who, seat.X, seat.Z, 0);
            }
        }
    }

    internal static bool Holds(CrimeState state, Agent agent, double now) => agent.Role != "player" && agent.Needs.Hunger >= 18 && agent.Needs.Energy >= 14
        && state.Cases.Exists((item) => item.State == "charged" && item.Hearing is { Guilty: null, Goers: { } goers } hearing && now <= hearing.At + 40 && goers.Exists((goer) => goer.Sent > 0 && goer.Who == agent.Id));

    /// <summary>It has been decided. Whoever truly sat there heard it.</summary>
    internal static void Held(World world, Case item, Hearing hearing, bool guilty)
    {
        hearing.Came = world.Agents.Where((agent) => agent.Life != null && Grown.Is(agent) && agent.Id != hearing.Who && !Law.Kept(world, agent.Id) && Trail.PlaceOf(agent) == Station.Id && agent.Action?.Type != "shift").Select((agent) => agent.Id).ToList();
        var name = Family.NameOf(world, hearing.Who);
        foreach (var id in hearing.Came)
        {
            var who = Crime.Find(world, id)!;
            var stands = Near(world, who, hearing.Who) >= 45;
            Life.Remember(world, who, (Crime.IsDark(item.Kind) ? "dark_" : "jail_") + "hearing", guilty ? $"I was there when they found it was {name}" : $"I was there when they let {name} go", null, guilty == stands ? -0.45 : 0.2, 52);
            Life.AddMoodlet(world, who, (Crime.IsDark(item.Kind) ? "dark:" : "jail:") + "hearing", guilty == stands ? "It went the wrong way" : "It was good to be there", guilty == stands ? -6 : 3, guilty == stands ? "sad" : "content", 720);
        }
        hearing.Goers = null;
    }
}
