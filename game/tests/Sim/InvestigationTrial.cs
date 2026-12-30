using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The one trial of both sides, crime and police: real cases, worked in different ways on copies of the same lane.
/// <c>HEARTH_TRIAL="natural|hard seed count"</c>. "natural": lanes where people live as they do and plans go their course (only the
/// waiting between the steps is cut short), so places, ways and hours are mixed. "hard": the staged evening of
/// <see cref="CrimeDeedTests"/>, indoors, nobody about, nothing bought. The ways of working are <see cref="Sleuth"/>'s, by a
/// player's person in the police; "town" is the constable as he is in the game, and "resident" a detective of the lane
/// left to it (<see cref="Investigation"/>).
/// </summary>
[Collection("Walk field")]
public class InvestigationTrial
{
    const double DAYS = 14;

    sealed record Real(string Save, string CaseId, string Kind, string Doer, string? Victim, string Way, double Care, bool Cold, string Hour, string Place, string Nature, double Best, double Innocent);

    static void Out(string text) => Console.WriteLine("OUT " + text);

    static Real Take(World world, Plan plan)
    {
        var item = Crime.CaseOf(world, plan.CaseId)!;
        var text = SaveFormat.SaveWorld(world, "x");
        return new(text, item.Id, item.Kind, item.Doer!, item.Victim, plan.Way!, Plots.Care(world, plan), item.Guilt == null, Time.FormatClock(item.At % 1440), Hearth.Core.Sim.Layout.ChunkById(item.Place)?.Kind ?? "out", string.Join("+", Crime.Find(world, item.Doer)?.Life?.Traits ?? new()), Most(SaveFormat.LoadWorld(text), item.Id, item.Doer!), Likeliest(SaveFormat.LoadWorld(text), item.Id, item.Doer!));
    }

    /// <summary>The most anybody could prove from what truly is there now: every clue found, read and told.</summary>
    static double Most(World world, string caseId, string doer)
    {
        foreach (var clue in world.Life!.Crime!.Clues) if (clue.CaseId == caseId && clue.State == "there") (clue.State, clue.Read) = ("found", true);
        if (Environment.GetEnvironmentVariable("HEARTH_TRIAL_WHY") == "1" && Law.Weigh(world, Crime.CaseOf(world, caseId)!, doer) is { Holds: false } thin)
            Out($"why {Crime.CaseOf(world, caseId)!.Kind} {thin.Total} motive {thin.Motive:0.00} chance {thin.Chance:0.00} means {thin.Means:0.00} vouched {thin.Vouched}: {string.Join("; ", world.Life.Crime.Clues.Where((clue) => clue.CaseId == caseId).Select((clue) => $"{clue.Kind}/{clue.Shows}{(clue.Points == doer ? "" : clue.Fits != null ? "~" : "!")}{(clue.State == "found" ? "" : ":" + clue.State)}"))}");
        return Law.Weigh(world, Crime.CaseOf(world, caseId)!, doer).Total;
    }

    /// <summary>The most that could stand against anybody who did not do it.</summary>
    static double Likeliest(World world, string caseId, string doer)
    {
        foreach (var clue in world.Life!.Crime!.Clues) if (clue.CaseId == caseId && clue.State == "there") (clue.State, clue.Read) = ("found", true);
        var item = Crime.CaseOf(world, caseId)!;
        return world.Agents.Where((agent) => agent.Id != doer && agent.Id != item.Victim).Max((agent) => Law.Weigh(world, item, agent.Id).Total);
    }

    static IEnumerable<Real> Hard(int from, int count)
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

    static IEnumerable<Real> Natural(double seed, int count)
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

    /// <summary>One copy of the lane, worked one way for a fortnight. What came of it: "right", "wrong", "righted" or "none", and after how many days.</summary>
    static (string End, double Days, double Best, int Charged) Work(Real real, string how)
    {
        BuildLife.ResetPublished();
        var world = SaveFormat.LoadWorld(real.Save);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var state = world.Life!.Crime!;
        state.Calm = double.MaxValue;
        var start = Life.Now(world);
        var style = how switch { "careful" => Sleuth.Careful, "hasty" => Sleuth.Hasty, _ => null };
        string? by = null;
        if (how != "town")
        {
            var officer = world.Agents.Where((agent) => Grown.Is(agent) && agent.Id != real.Doer && agent.Id != real.Victim && Crime.MayLead(world, real.CaseId, agent.Id) == null && !Disposition.Has(agent, "loner")).OrderBy((agent) => Life.Hash(world, agent.Id, "officer")).FirstOrDefault();
            if (officer == null) return ("none", DAYS, 0, 0);
            by = officer.Id;
            foreach (var agent in world.Agents) agent.Role = agent == officer && style != null ? "player" : "resident";
            world.Town!.Costs = true;
            PoliceDay.Register(world);
            Careers.TakeOn(world, officer, Careers.Police);
            for (var i = 0; i < 3; i++) Careers.StepUp(world, officer);
            Skills.Practice(officer, "logic", 60);
            Skills.Practice(officer, "charisma", 45);
            if (style != null) Crime.Lead(world, real.CaseId, by);
        }
        var item = Crime.CaseOf(world, real.CaseId)!;
        var wrong = false;
        // Everybody who was arrested for it and had not done it.
        int Charged() => state.Custody.Where((row) => row.CaseId == item.Id && row.Who != real.Doer).Select((row) => row.Who).Distinct().Count();
        double solved = -1, slot = -1;
        while (Life.Now(world) - start < DAYS * 1440)
        {
            SimLoop.Simulate(world, 2);
            if (item.State == "solved" && item.Hearing?.Who == real.Doer) { solved = (Life.Now(world) - start) / 1440; break; }
            wrong |= item.State == "solved" && item.Hearing?.Who != real.Doer;
            if (style == null || world.Clock.Minute is < 9 * 60 or >= 17 * 60) continue;
            // So many things in a day's work.
            var at = Math.Floor((world.Clock.Minute - 540) / (480.0 / style.PerDay)) + world.Clock.Day * 100;
            if (at == slot) continue;
            slot = at;
            for (var n = 0; n < 8 && Casework.Next(world, item.Id, style, by!) is { } lead; n++)
            {
                Casework.Do(world, item.Id, lead, style, by!);
                if (!Casework.Free(lead)) break;
            }
        }
        var charged = Charged();
        var best = Most(world, item.Id, real.Doer);
        return (solved >= 0 ? wrong ? "righted" : "right" : wrong ? "wrong" : "none", solved >= 0 ? solved : DAYS, best, charged);
    }

    [Fact]
    public void Trial()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_TRIAL") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        try
        {
            foreach (var real in parts[0] == "hard" ? Hard(int.Parse(parts[1]), int.Parse(parts[2])) : Natural(double.Parse(parts[1]), int.Parse(parts[2])))
            {
                var line = $"trial {parts[0]} {real.Kind} {real.Way} care {real.Care:0.00} {(real.Cold ? "cold" : "warm")} {real.Hour} {real.Place} {real.Nature} most {real.Best:0} {real.Innocent:0}";
                // (With HEARTH_TRIAL_WHY, only what there is to go by, and what is missing.)
                foreach (var how in Environment.GetEnvironmentVariable("HEARTH_TRIAL_WHY") == "1" ? Array.Empty<string>() : new[] { "careful", "town", "hasty", "resident" })
                {
                    var (end, days, best, charged) = Work(real, how);
                    line += $" | {how} {end} {days:0.0} {best:0} {charged}";
                }
                Out(line);
            }
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
