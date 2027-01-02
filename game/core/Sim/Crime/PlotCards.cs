using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>A choice on the plan card. <paramref name="Not"/>: why it cannot be done now, or null.</summary>
public sealed record PlotChoice(string Step, string? Way, string Label, string Note, string? Not);

/// <summary>What bears on being found out, with its sign: "+ Adele has seen you there", "− You thought it through".</summary>
public sealed record PlotRisk(string Text, bool Worse);

/// <summary>The plan of the player's own person, as they know it: what is done, what is next, how it stands, and that it can be let go.</summary>
public sealed record PlotCard(string Target, string Over, string State, IReadOnlyList<PlanStep> Steps, IReadOnlyList<PlotChoice> Choices, double Risk, IReadOnlyList<PlotRisk> Why, double Doubt, string? Way, double? Hour, bool Doing)
{
    /// <summary>What happens next, in a sentence: what is wanted of the player, or what their person will do by themselves.</summary>
    public string Next { get; init; } = "";
}

/// <summary>What the player reads and does about a plan of their own person. The rules are <see cref="Plots"/>'s.</summary>
public static class PlotCards
{
    /// <summary>Whom the player's person could think dark thoughts about, worst first. Empty for nearly everybody, nearly always.</summary>
    public static IReadOnlyList<(string Target, string Over)> Thoughts(World world, Agent me) => world.LifeOff || Crime.DarkOf(world) == "off" || me.Role != "player" ? Array.Empty<(string, string)>()
        : world.Agents.Where((other) => other.Id != me.Id && Plots.MayBegin(world, me, other) == null).OrderByDescending((other) => Brooding.HeatOf(world, me, other.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal)
            .Select((other) => (other.Id, Brooding.GrudgeOf(world, me.Id, other.Id)?.Text ?? Brooding.Level(world, me, other.Id).Why?.Text ?? "")).ToList();

    public static PlotCard? Of(World world, Agent me)
    {
        if (me.Role != "player" || Plots.PlanOf(world, me.Id) is not { } plan || plan.State == "away") return null;
        var choices = new List<PlotChoice>();
        if (plan.State == "planning")
            foreach (var step in plan.Steps)
            {
                if (step.State != "todo") continue;
                if (step.Id == "way") foreach (var way in Way.All) choices.Add(new("way", way.Id, way.Name, way.Line + Company(world, plan, way) + (way.Thing == null ? "" : way.Own ? $". With {way.Thing} of their own" : $". Takes {way.Thing}"), Plots.MayStep(world, plan, me, "way")));
                else choices.Add(new(step.Id, null, Plots.StepName(step.Id), Note(step.Id), Plots.MayStep(world, plan, me, step.Id)));
            }
        if (plan.State == "ready" && plan.Errand == null)
            choices.Add(new("now", null, "Go now", "It need not wait for the evening. By day there are more eyes", plan.Place == "out" && !Deed.Dark(world) ? "It wants the dark" : Plots.Free(world, me) ? null : "Not in the middle of something else"));
        if (plan.State is "planning" or "ready" && plan.Errand == null && plan.Way != null) choices.Add(new("rethink", null, "Another way after all", "Choose the way anew, and get what it takes for it", null));
        if (plan.State is "planning" or "ready") choices.Add(new("drop", null, "Let it go", "Nothing has happened, and nobody need ever know", null));
        var (risk, why) = Risk(world, plan, me);
        return new(plan.Target, plan.Text, plan.State, plan.Steps, choices, risk, why, plan.Doubt, plan.Way, plan.Hour, plan.Errand != null) { Next = Next(world, plan, me) };
    }

    /// <summary>Who lives with them, which the player's person knows as well as anybody: with company in the house they are seldom alone there.</summary>
    static string Company(World world, Plan plan, Way way)
    {
        if (way.Places[0] != "home" || Crime.Find(world, plan.Target) is not { } target) return "";
        var others = world.Agents.Count((other) => other.Id != target.Id && other.HouseholdId == target.HouseholdId);
        return others == 0 ? $". {Life.First(target)} lives alone" : $". {Life.First(target)} does not live alone, and seldom has the house to themselves";
    }

    static string Next(World world, Plan plan, Agent me)
    {
        var (who, target) = (Life.First(me), Family.NameOf(world, plan.Target));
        if (plan.State == "away") return $"{who} is getting away from there";
        if (plan.State == "moment") return "It is happening";
        if (plan.Errand != null && plan.State == "ready") return $"{who} is on the way to {target}, and waits for a moment alone with them. It can still be let go";
        if (plan.Errand is { } errand) return $"{Plots.StepName(errand.For)}: {(Plots.There(me, errand) ? "at it" : "on the way")}";
        if (plan.State != "ready") return Life.Now(world) < plan.Next ? Math.Floor(plan.Next / 1440) > world.Clock.Day ? $"Nothing more today. Go on from {Time.FormatClock(plan.Next % 1440)} tomorrow" : $"Nothing more for now. Go on from {Time.FormatClock(plan.Next % 1440)}" : "Choose what to do next";
        var tonight = Life.Now(world) >= plan.Next && world.Clock.Minute < plan.Hour + 30;
        return $"All is ready. {(tonight ? "Tonight" : "Tomorrow")} at {Time.FormatClock(plan.Hour ?? 0)} {who} goes by themselves, {(plan.Place == "out" ? "if they find them out in the dark" : $"to where {target} lives")}. Until then it can be let go";
    }

    static string Note(string step) => step switch
    {
        "habits" => "Stand across the way a while. Anybody may see you there",
        "thing" => FormattableString.Invariant($"From the stall, for {Plots.PRICE:0} marks. They write it down"),
        _ => "Look in where people would say they had seen you",
    };

    /// <summary>How likely it is to come out, 0..1, from what the player's person can know: who has looked at them, and how well it is thought through.</summary>
    static (double, List<PlotRisk>) Risk(World world, Plan plan, Agent me)
    {
        var why = new List<PlotRisk>();
        var risk = 0.62;
        foreach (var notice in plan.Notices.DistinctBy((row) => row.Who))
        {
            risk += 0.07;
            why.Add(new($"{Family.NameOf(world, notice.Who)} has seen {Life.First(me)} at it", true));
        }
        if (Life.FeudOf(world, plan.Who, plan.Target) == "enemies") { risk += 0.06; why.Add(new("Everybody knows how things are between the two", true)); }
        if (Way.Of(plan.Way) is { } way)
        {
            if (way is { Thing: not null, Own: false }) { risk += 0.05; why.Add(new("What it takes can be traced to the stall", true)); }
            if (way.Struggle) { risk += 0.05; why.Add(new("It will not be quiet", true)); }
        }
        foreach (var (step, text) in new[] { ("habits", "Knows when nobody is about"), ("way", "It is thought through"), ("alibi", "People will say they saw them elsewhere") })
        {
            if (Plots.Done(plan, step) || step == "way" && plan.Way != null) { risk -= 0.1; why.Add(new(text, false)); }
            else why.Add(new(step switch { "habits" => "Does not know who comes and goes", "way" => "Nothing is decided yet", _ => "Nowhere to have been" }, true));
        }
        if (Disposition.Has(me, "hot-headed")) { risk += 0.06; why.Add(new("Never one for patience", true)); }
        return (Math.Clamp(risk, 0.05, 0.97), why);
    }

    /// <summary>Do the next thing (or choose a way). Null: they have set out. Else why not.</summary>
    public static string? Do(World world, Agent me, string step, string? way = null)
    {
        if (me.Role != "player" || Plots.PlanOf(world, me.Id) is not { } plan) return "There is no plan";
        if (step == "now") return Plots.Now(world, me);
        if (step == "rethink") return Plots.Rethink(world, me) ? null : "Not now";
        if (step == "drop") return Plots.Drop(world, me) ? null : "It is too late for that";
        if (step == "way" && plan.Steps.Find((row) => row.Id == "way") is { State: "todo" } && Way.Of(way) == null) return "Which way?";
        if (step == "way" && Way.Of(way) == null) return "That is done";
        if (step == "way" && Crime.Find(world, plan.Target) is { } target && Way.Of(way)!.Places[0] == "home" && (world.Agents.Exists((other) => other.HouseholdId == target.HouseholdId && !Grown.Is(other)) || Family.InfantsAt(world, target.HouseholdId).Any())) return "Not in a house with a child in it";
        return Plots.Start(world, plan, step, way);
    }
}
