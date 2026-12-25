using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;

namespace Hearth.Hud;

public sealed record HudSkill(string Id, string Label, int Level, double Part, string Now, string Next, double Marks, string Why);
public sealed record HudGood(string Id, string Label, string Note, double Marks);
public sealed record HudRepair(string Id, string Label, string Note, bool Taken);

/// <summary>The played person's work, skills and trade as the panel shows them (core/Sim/Work).</summary>
public sealed record HudWork(string Title, string Place, string Hours, int Rung, int Rungs, string Standing, string Boss, string Crew, string Today, string Way, bool Working, string Raise,
    List<WorkNeed> Needs, List<WorkOpening> Openings, List<HudSkill> Skills, List<HudGood> Goods, bool Stall, List<HudRepair> Repairs, string Table, int Heads, List<string> Worn, WorkAsk? Ask);

public static class WorkCapture
{
    static string Hour(double minute) => Time.FormatClock(minute);

    static string Liking(string who, double value) => value switch
    {
        <= -40 => $"{who} cannot stand them", <= -10 => $"{who} is not pleased with them", < 10 => $"{who} has no view of them yet", < 32 => $"{who} thinks well of them", < 65 => $"{who} relies on them", _ => $"{who} would be lost without them",
    };

    static string StandingWord(double standing, double warned) =>
        warned >= 2 ? "Last warning" : warned >= 1 ? "Warned" : standing switch { < 0 => "Shaky", < 3 => "Fair", < 6 => "Good", _ => "Very good" };

    public static HudWork? Of(World world, Agent agent)
    {
        if (!Careers.On(world) || agent.Life == null || LifeStages.Young(LifeStages.StageOf(agent))) return null;
        var book = agent.Life.Work;
        var job = Careers.JobOf(world, agent.Id);
        var career = job == null ? null : Hearth.Core.Economy.Catalog.CAREERS.FirstOrDefault((item) => item.Id == job.CareerId);
        var crew = job == null ? null : Careers.CrewOf(job.CareerId);
        var rung = (int)Math.Max(0, Life.JobStep(world, agent.Id));
        var skills = Hearth.Core.Sim.Skills.IDS.Select((id) =>
        {
            var points = Skills.Points(agent, id);
            var level = Skills.Level(agent, id);
            var perks = Crafts.Perks(id);
            var next = perks.FirstOrDefault((perk) => perk.Level > level);
            return new HudSkill(id, Skills.Label(id), level, level >= 5 ? 1 : points % 20 / 20, string.Join(". ", perks.Where((perk) => perk.Level <= level).Select((perk) => perk.Line)),
                next == null ? "" : $"Level {next.Level}: {next.Line}", Crafts.LessonMarks(agent, id), Crafts.LessonWhy(world, agent, id));
        }).OrderByDescending((skill) => skill.Level + skill.Part).ToList();
        var score = Careers.Going(agent);
        var last = book?.Shifts.LastOrDefault();
        return new HudWork(
            job == null ? "Out of work" : Careers.StepAt(job.CareerId, rung)!.Title,
            job == null ? "" : Life.WorkName(job.CareerId),
            career == null ? "" : $"{Hour(career.ShiftStartSeconds / 60)} to {Hour(career.ShiftEndSeconds / 60)} · {JsNumber.Format(Careers.HourPay(world, agent))} an hour",
            rung, job == null ? 0 : Careers.Rungs(job.CareerId), StandingWord(agent.Life.Standing, book?.Warned ?? 0),
            crew == null ? "" : Liking(crew.Boss, book?.Boss ?? 0), crew == null ? "" : Liking(crew.Mate, book?.Crew ?? 0),
            score is { } going ? $"Today is going {(going < 0.35 ? "badly" : going < 0.5 ? "so-so" : going < 0.68 ? "well" : "very well")}" : last != null ? $"The last day was {Careers.ScoreWord(last.Score)}" : "",
            book?.Way ?? "steady", score != null, job == null || rung + 1 >= Careers.Rungs(job.CareerId) ? "" : $"To be {Careers.StepAt(job.CareerId, rung + 1)!.Title.ToLowerInvariant()}, at {JsNumber.Format(Careers.StepAt(job.CareerId, rung + 1)!.Marks)} an hour",
            Careers.NextNeeds(world, agent), Careers.Openings(world, agent), skills,
            Selling.Goods(world, agent.HouseholdId).Select((made) => new HudGood(made.Id, made.Label, $"{char.ToUpperInvariant(Selling.Word(made.Quality)[0])}{Selling.Word(made.Quality)[1..]}. {JsNumber.Format(Selling.Price(world, agent, made))} at the Saturday market", Selling.DealerPrice(world, agent, made))).ToList(),
            Selling.AtStall(world, agent),
            Selling.Asked(world, agent).Select((ask) => new HudRepair(ask.Id, $"{char.ToUpperInvariant(ask.Label[0])}{ask.Label[1..]} at {world.Households.FirstOrDefault((home) => home.Id == ask.HomeId)?.Name ?? "a neighbour's"}",
                ask.TakenBy != null ? $"Promised. {JsNumber.Format(ask.Marks)} marks when it works" : $"{JsNumber.Format(ask.Marks)} marks, and a friend made", ask.TakenBy != null)).ToList(),
            Upkeep.TableOf(world, agent.HouseholdId), world.Agents.Count((other) => other.HouseholdId == agent.HouseholdId),
            world.Objects.Where((obj) => obj.ChunkId == agent.HomeChunkId && Upkeep.Breaks(obj) && !Upkeep.Broken(world, obj.Id) && Upkeep.Worn(world, obj.Id) >= 45).Select((obj) => obj.Label).Distinct().Take(3).ToList(),
            WorkMoments.Of(world, agent));
    }

    /// <summary>What a press in the panel or on the card does. Returns the line to show.</summary>
    public static string Apply(World world, Agent agent, string what, string target)
    {
        switch (what)
        {
            case "answer": return WorkMoments.Take(world, agent, target == "first").Line;
            case "way": Careers.SetWay(world, agent, target); return "";
            case "raise": return Careers.AskRaise(world, agent).Line;
            case "dayoff": return Careers.AskDayOff(world, agent).Line;
            case "apply": return Careers.Apply(world, agent, target).Line;
            case "sell": return Selling.Sell(world, agent, target).Line;
            case "repair": return Selling.Take(world, agent, target).Line;
            case "lesson": return Crafts.Lesson(world, agent, target).Line;
            case "table": Upkeep.SetTable(world, agent.HouseholdId, target); return "";
            default: return "";
        }
    }
}
