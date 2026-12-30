using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The one trial of both sides, crime and police: real cases, worked in different ways on copies of the same lane.
/// <c>HEARTH_TRIAL="natural|hard seed count"</c>, or <c>"pair seed,seed,.."</c>. "natural": lanes where people live as they do and plans go their course (only the
/// waiting between the steps is cut short), so places, ways and hours are mixed. "hard": the staged evening of
/// <see cref="CrimeDeedTests"/>, indoors, nobody about, nothing bought. The ways of working are <see cref="Sleuth"/>'s, by a
/// player's person in the police; "town" is the constable as he is in the game, and "resident" a detective of the lane
/// left to it (<see cref="Investigation"/>).
/// </summary>
[Collection("Walk field")]
public class InvestigationTrial
{
    const double DAYS = 14;

    static void Out(string text) => Console.WriteLine("OUT " + text);

    /// <summary>One copy of the lane, worked one way for a fortnight. What came of it: "right", "wrong", "righted" or "none", and after how many days.</summary>
    static (string End, double Days, double Best, string Charged) Work(NaturalCases.Real real, string how)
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
            if (officer == null) return ("none", DAYS, 0, "0/0");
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
        int Wrong() => state.Custody.Where((row) => row.CaseId == item.Id && row.Who != real.Doer).Select((row) => row.Who).Distinct().Count();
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
        var charged = $"{Wrong()}/{state.Custody.Where((row) => row.CaseId == item.Id).Select((row) => row.Who).Distinct().Count()}";
        var best = NaturalCases.Most(world, item.Id, real.Doer);
        return (solved >= 0 ? wrong ? "righted" : "right" : wrong ? "wrong" : "none", solved >= 0 ? solved : DAYS, best, charged);
    }

    [Fact]
    public void Trial()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_TRIAL") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        try
        {
            var cases = parts[0] switch
            {
                "hard" => NaturalCases.Hard(int.Parse(parts[1]), int.Parse(parts[2])),
                "pair" => parts[1].Split(',').Select((seed) => NaturalCases.Pair(int.Parse(seed))).OfType<NaturalCases.Real>(),
                _ => NaturalCases.Natural(double.Parse(parts[1]), int.Parse(parts[2])),
            };
            foreach (var real in cases)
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
