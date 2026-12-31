using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The cases both sides measure on (docs/swarm/crime-trial.md). Each is a whole lane saved at the hour the police were told of a
/// real deed, with what truly happened beside it. Load <see cref="Real.Save"/> as often as wanted, and work it any way.
/// </summary>
public static class NaturalCases
{
    /// <param name="Way">The way it was done; <paramref name="Care"/>: how well thought through, 0..1; <paramref name="Cold"/>: it does nothing to them.</param>
    /// <param name="Best">The most that can be proved against the doer from what truly is there at that hour, and <paramref name="Innocent"/>: against the likeliest other.</param>
    public sealed record Real(string Save, string CaseId, string Kind, string Doer, string? Victim, string Way, double Care, bool Cold, string Hour, string Place, string Nature, double Best, double Innocent);

    public static Real Take(World world, Plan plan)
    {
        var item = Crime.CaseOf(world, plan.CaseId)!;
        var text = SaveFormat.SaveWorld(world, "x");
        return new(text, item.Id, item.Kind, item.Doer!, item.Victim, plan.Way!, Plots.Care(world, plan), item.Guilt == null, Time.FormatClock(item.At % 1440), Hearth.Core.Sim.Layout.ChunkById(item.Place)?.Kind ?? "out", string.Join("+", Crime.Find(world, item.Doer)?.Life?.Traits ?? new()), Most(SaveFormat.LoadWorld(text), item.Id, item.Doer!), Likeliest(SaveFormat.LoadWorld(text), item.Id, item.Doer!));
    }

    /// <summary>The most anybody could prove from what truly is there now: every clue found, read and told.</summary>
    public static double Most(World world, string caseId, string doer)
    {
        foreach (var clue in world.Life!.Crime!.Clues) if (clue.CaseId == caseId && clue.State == "there") (clue.State, clue.Read) = ("found", true);
        if (Environment.GetEnvironmentVariable("HEARTH_TRIAL_WHY") == "1" && Law.Weigh(world, Crime.CaseOf(world, caseId)!, doer) is { Holds: false } thin)
            Console.WriteLine($"OUT why {Crime.CaseOf(world, caseId)!.Kind} {thin.Total} motive {thin.Motive:0.00} chance {thin.Chance:0.00} means {thin.Means:0.00} vouched {thin.Vouched}: {string.Join("; ", world.Life.Crime.Clues.Where((clue) => clue.CaseId == caseId).Select((clue) => $"{clue.Kind}/{clue.Shows}{(clue.Points == doer ? "" : clue.Fits != null ? "~" : "!")}{(clue.State == "found" ? "" : ":" + clue.State)}"))}");
        return Law.Weigh(world, Crime.CaseOf(world, caseId)!, doer).Total;
    }

    /// <summary>The most that could stand against anybody who did not do it.</summary>
    public static double Likeliest(World world, string caseId, string doer)
    {
        foreach (var clue in world.Life!.Crime!.Clues) if (clue.CaseId == caseId && clue.State == "there") (clue.State, clue.Read) = ("found", true);
        var item = Crime.CaseOf(world, caseId)!;
        return world.Agents.Where((agent) => agent.Id != doer && agent.Id != item.Victim).Max((agent) => Law.Weigh(world, item, agent.Id).Total);
    }

    public static IEnumerable<Real> Hard(int from, int count)
    {
        var got = 0;
        for (var n = from; got < count && n < from + 900; n++)
        {
            var (world, plan) = CrimeDeedTests.Eve(id: $"p{n}");
            for (var i = 0; i < 4; i++)
            {
                world.Clock.Minute += 1;
                Trail.Minute(world, Crime.StateOf(world), Life.Now(world));
                Plots.Minute(world, Crime.StateOf(world), Life.Now(world));
            }
            if (plan.End is not ("killing" or "attempt")) continue;
            CrimePathTests.Play(world, 1, () => Crime.CaseOf(world, plan.CaseId)!.State != "hidden");
            got++;
            yield return Take(world, plan);
        }
    }

    public static IEnumerable<Real> Natural(double seed, int count)
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var (got, next) = (0, 0.0);
        var taken = new HashSet<string>();
        // (Some days of ordinary life first, so that there are friendships, rows and habits.)
        while (got < count && world.Clock.Day < 45)
        {
            SimLoop.Simulate(world, 1);
            if (Life.Now(world) < next || world.Clock.Day < 7) continue;
            next = Life.Now(world) + 20;
            var state = world.Life!.Crime!;
            var now = Life.Now(world);
            state.Calm = 0;
            foreach (var plan in state.Plans.Where((plan) => plan.State == "over" && plan.CaseId != null && !taken.Contains(plan.Id)).ToList())
            {
                if (Crime.CaseOf(world, plan.CaseId) is not { } item) { taken.Add(plan.Id); continue; }
                if (item.State == "hidden") continue;
                taken.Add(plan.Id);
                got++;
                yield return Take(world, plan);
                (item.State, item.Closed) = ("closed", now);
            }
            foreach (var plan in state.Plans.Where((plan) => plan.State is "planning" or "ready"))
            {
                (plan.Next, plan.Doubt) = (0, Math.Min(plan.Doubt, 25));
                if (Brooding.GrudgeOf(world, plan.Who, plan.Target) is { } hot) hot.Heat = 90;
            }
            if (Plots.Active(state) || state.Bodies.Count > 0) continue;
            var grown = world.Agents.Where((agent) => Grown.Is(agent) && agent.Role != "player").OrderBy((agent) => Life.Hash(world, agent.Id, "trial", Math.Floor(now))).ToList();
            var doer = grown.FirstOrDefault((agent) => Brooding.Temper(agent, "feud") > 0.3);
            var target = grown.FirstOrDefault((agent) => agent != doer && !Plots.OnlyCarer(world, agent) && Family.Relation(world, agent.Id, doer?.Id ?? "") == "");
            if (doer == null || target == null || grown.Count < 7) { if (grown.Count < 7) yield break; continue; }
            // A feud as feuds are: some of the lane has seen them have words.
            CrimeMotiveTests.Feud(world, doer.Id, target.Id, 12);
            foreach (var other in grown.Skip(2).Where((agent) => agent != doer && agent != target && Life.Hash(world, agent.Id, "row", Math.Floor(now)) < 0.2))
            {
                var row = Life.Remember(world, other, "saw_row", $"Saw {Life.First(doer)} have a row with {Life.First(target)}", doer.Id, -0.4, 46);
                row.Participants = new() { other.Id, doer.Id, target.Id };
            }
            // One victim in four has another enemy, who has nothing to do with it.
            if (Life.Hash(world, target.Id, "other", Math.Floor(now)) < 0.25 && grown.Skip(1).FirstOrDefault((agent) => agent != doer && agent != target && Family.Relation(world, agent.Id, target.Id) == "") is { } rival)
            {
                CrimeMotiveTests.Feud(world, rival.Id, target.Id, 8);
                foreach (var other in grown.Where((agent) => agent != rival && agent != target && Life.Hash(world, agent.Id, "row2", Math.Floor(now)) < 0.2))
                {
                    var row = Life.Remember(world, other, "saw_row", $"Saw {Life.First(rival)} have a row with {Life.First(target)}", rival.Id, -0.4, 46);
                    row.Participants = new() { other.Id, rival.Id, target.Id };
                }
            }
            state.Grudges.RemoveAll((row) => row.Who == doer.Id && row.Target == target.Id);
            state.Grudges.Add(new Grudge { Who = doer.Id, Target = target.Id, Kind = "feud", Text = "a long feud", Heat = 90, Since = now, Eased = now });
            Plots.Begin(world, doer, target);
        }
    }

    /// <summary>
    /// The staged pair of the police trial (Maren against Hugo, a feud of three weeks, everything planned): one hard kind of case.
    /// Null when that seed comes to nothing.
    /// </summary>
    public static Real? Pair(int seed)
    {
        BuildLife.ResetPublished();
        var world = CrimePathTests.Bad("everyone", seed, "grudge-holder", (seed % 3) switch { 0 => "hot-headed", 1 => "jealous", _ => "loner" });
        var plan = CrimePathTests.Begin(world);
        CrimePathTests.Play(world, 22, () => plan.CaseId is { } id ? Crime.File(world, id) != null : plan.State == "over");
        return plan.CaseId is { } known && Crime.File(world, known) != null ? Take(world, plan) : null;
    }
}
