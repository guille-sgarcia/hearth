using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Something that comes up at work and waits for an answer: what it is, and the two ways to take it.</summary>
public sealed record WorkAsk(string Id, string Place, string Text, WorkAnswer First, WorkAnswer Second);

public sealed record WorkAnswer(string Label, string Hint);

/// <summary>
/// The turns a working day takes. Now and then something comes up out of how things stand (a slip on a day that is
/// going badly, a crew that likes them and is behind, somebody too tired to stand), with two ways to take it, and
/// each costs one thing to win another: the boss, the crew, the day's work, pay, rest. The played person is asked;
/// everybody else answers by their nature. One a day at most, and most days none.
/// </summary>
public static class WorkMoments
{
    sealed record Answer(string Label, string Hint, Func<World, Agent, WorkBook, string> Do);

    sealed record Moment(string Id, double Weight, Func<World, Agent, WorkBook, bool> Fits, Func<string, string, string> Text, Answer First, Answer Second, Func<World, Agent, bool> TakesFirst);

    /// <summary>How long an answer is waited for, sim minutes; after it the day goes on without one.</summary>
    const double WAITS = 120;
    /// <summary>How many days in ten something comes up.</summary>
    const double OFTEN = 0.42;

    static double Dil(Agent a) => Needs.TraitAxis(a.Traits.Diligence, 0.5);
    static double Soc(Agent a) => Needs.TraitAxis(a.Traits.Sociability, 0.5);
    static bool Roll(World w, Agent a, string what, double chance) => Life.Hash(w, a.Id, "work-" + what, Math.Floor(w.Clock.Day)) < chance;

    static void Boss(WorkBook book, double by) => book.Boss = Math.Clamp(book.Boss + by, -100, 100);
    static void Crew(WorkBook book, double by) => book.Crew = Math.Clamp(book.Crew + by, -100, 100);
    /// <summary>The day so far goes better or worse, by this much of a whole day's effort.</summary>
    static void DayGoes(WorkBook book, double by) => book.Effort = Math.Clamp(book.Effort + by * 480, 0, book.Minutes);
    static void Tire(Agent a, double by) => a.Needs.Energy = Needs.ClampNeed(a.Needs.Energy - by);
    static void Stands(Agent a, double by) => a.Life!.Standing = Math.Clamp(a.Life.Standing + by, -12, 12);
    static string BossOf(WorkBook book) => Careers.CrewOf(book.At ?? "")?.Boss ?? "The boss";
    static string MateOf(WorkBook book) => Careers.CrewOf(book.At ?? "")?.Mate ?? "The crew";

    static readonly Moment[] ALL =
    {
        new("behind", 1, (w, a, b) => true,
            (boss, mate) => $"{mate} has fallen behind, and the day is not getting any longer.",
            new("Lend a hand", "The crew will remember it; tiring", (w, a, b) => { Crew(b, 11); Tire(a, 7); DayGoes(b, -0.02); return $"{MateOf(b)} will not forget it"; }),
            new("Keep to their own work", "The boss likes a steady hand", (w, a, b) => { Boss(b, 4); Crew(b, -3); DayGoes(b, 0.03); return $"The work is done, and {MateOf(b)} went home late"; }),
            (w, a) => Soc(a) > 0.45),
        new("late", 1.1, (w, a, b) => a.Needs.Energy > 25,
            (boss, mate) => $"{boss} asks if they can take more on and stay over the hour today.",
            new("Take it on", "Two hours' pay now, and the boss pleased; tiring", (w, a, b) =>
            {
                var pay = Careers.HourPay(w, a) * 2;
                Link.CreditWage(w, a, pay, Careers.JobNow(w, a.Id)?.WorkplaceId ?? "", "over-time", 0);
                Feedback.Money(w, a.Id, pay, "Extra work");
                Boss(b, 6);
                Tire(a, 14);
                if (a.Motives is { } side) side.Fun = Needs.ClampNeed(side.Fun - 10);
                foreach (var other in w.Agents)
                    if (other.Id != a.Id && other.HouseholdId == a.HouseholdId && other.Life != null && LifeStages.StageOf(other) == "child")
                        Life.AddMoodlet(w, other, "late-home", $"{Life.First(a)} is always at work", -3, "sad", 360);
                return $"{JsNumber.Format(pay)} marks over";
            }),
            new("Say no today", "Home as ever, with something left for the evening", (w, a, b) => { Boss(b, -3); Life.AddMoodlet(w, a, "own-time", "Kept the evening", 3, "content", 360); return $"{BossOf(b)} will ask somebody else"; }),
            (w, a) => Dil(a) > 0.5),
        new("slip", 1.6, (w, a, b) => b.Minutes > 0 && b.Effort / b.Minutes < 0.56,
            (boss, mate) => $"Something from this morning is wrong, and it was their doing. {boss} has not seen it.",
            new("Own up", "Costs a little now; the crew thinks better of them", (w, a, b) => { Boss(b, -4); Crew(b, 6); Stands(a, 0.5); Life.Remember(w, a, "work_word", "Owned up to a mistake at work", null, 0.2, 26); return $"{BossOf(b)} is short about it, and it is over"; }),
            new("Say nothing", "It may never come out. If it does, it goes badly", (w, a, b) =>
            {
                if (!Roll(w, a, "found", 0.5 - Skills.Level(a, "charisma") * 0.05)) return "Nobody noticed";
                Boss(b, -16);
                Stands(a, -2);
                Life.AddMoodlet(w, a, "found-out", "Found out at work", -7, "tense", 720);
                Life.Remember(w, a, "warned", $"{BossOf(b)} found the mistake that was kept quiet", null, -0.6, 44);
                return $"{BossOf(b)} found it before closing";
            }),
            (w, a) => Dil(a) * 0.6 + Needs.TraitAxis(a.Traits.Neatness, 0.5) * 0.4 > 0.45),
        new("order", 1.1, (w, a, b) => Skills.Level(a, Careers.CrewOf(b.At!)!.Main) >= 1,
            (boss, mate) => $"A big order has come in and {boss} has given it to them.",
            new("Do it properly", "Slower, and they learn from it", (w, a, b) =>
            {
                var main = Careers.CrewOf(b.At!)!.Main;
                DayGoes(b, 0.04);
                Tire(a, 5);
                if (Skills.Practice(a, main, 3)) LiveOffers.LevelUp(w, a, main);
                return "It went out right";
            }),
            new("Rush it out", "A good hand gets away with it and is thanked; another does not", (w, a, b) =>
            {
                var sure = Roll(w, a, "rush", 0.3 + Skills.Level(a, Careers.CrewOf(b.At!)!.Main) * 0.14);
                Boss(b, sure ? 10 : -9);
                DayGoes(b, sure ? 0.05 : -0.08);
                return sure ? $"Out by noon. {BossOf(b)} is delighted" : "Half of it came back";
            }),
            (w, a) => Dil(a) > 0.4),
        new("new hand", 0.8, (w, a, b) => b.Crew >= 10 || Life.JobStep(w, a.Id) >= 1,
            (boss, mate) => "There is a new hand in for the week who does not know where anything goes.",
            new("Show them round", "Good for the crew, and for talking", (w, a, b) =>
            {
                Crew(b, 7);
                a.Needs.Social = Needs.ClampNeed(a.Needs.Social + 12);
                DayGoes(b, -0.02);
                if (Skills.Practice(a, "charisma", 2)) LiveOffers.LevelUp(w, a, "charisma");
                return "They will do well here";
            }),
            new("Leave them to it", "More of their own work done", (w, a, b) => { Crew(b, -4); DayGoes(b, 0.03); return "They found the kettle, at least"; }),
            (w, a) => Soc(a) > 0.4),
        new("credit", 0.9, (w, a, b) => b.Boss > 6,
            (boss, mate) => $"{boss} praises them for something {mate} did.",
            new("Say whose it was", "The crew will hear of it", (w, a, b) => { Crew(b, 13); Boss(b, 1); return $"{MateOf(b)} went pink"; }),
            new("Take the praise", "The boss thinks the world of them. The crew does not", (w, a, b) => { Boss(b, 9); Crew(b, -12); return "A good word, not quite earned"; }),
            (w, a) => Soc(a) + Dil(a) > 0.8),
        new("tired", 2, (w, a, b) => a.Needs.Energy < 35,
            (boss, mate) => "Their eyes will not stay open.",
            new("Sit down for a while", "Rest, if the boss does not mind", (w, a, b) => { Tire(a, -14); Boss(b, -4); DayGoes(b, -0.02); return "Better for it"; }),
            new("Push on through", "It looks well, and wears them out", (w, a, b) =>
            {
                Tire(a, 7);
                var held = Roll(w, a, "through", 0.55 + Skills.Level(a, "fitness") * 0.09);
                Boss(b, held ? 5 : -6);
                if (!held) DayGoes(b, -0.08);
                return held ? $"{BossOf(b)} saw them stick at it" : "It all took twice as long";
            }),
            (w, a) => Dil(a) < 0.6),
        new("row", 0.9, (w, a, b) => true,
            (boss, mate) => "Somebody at the front is shouting about what they paid.",
            new("Talk them round", "Goes by how good they are at talking", (w, a, b) =>
            {
                var won = Roll(w, a, "row", 0.35 + Skills.Level(a, "charisma") * 0.14);
                Boss(b, won ? 8 : -5);
                if (!won) Life.AddMoodlet(w, a, "shouted", "Shouted at all morning", -4, "tense", 240);
                if (Skills.Practice(a, "charisma", 1.5)) LiveOffers.LevelUp(w, a, "charisma");
                return won ? "They left with a smile, and came back for more" : "They will be writing to somebody";
            }),
            new("Fetch the boss", "Safe, and nobody's triumph", (w, a, b) => { Boss(b, -1); return $"{BossOf(b)} dealt with it"; }),
            (w, a) => Soc(a) > 0.55),
    };

    static Moment? ById(string? id) => ALL.FirstOrDefault((moment) => moment.Id == id);

    public static bool Known(string? id) => ById(id) != null;

    /// <summary>What waits on an answer from this person, or null.</summary>
    public static WorkAsk? Of(World world, Agent agent)
    {
        if (agent.Life?.Work is not { Ask: { } id, At: { } at } || ById(id) is not { } moment || Careers.CrewOf(at) is not { } crew) return null;
        return new(id, Life.WorkName(at), moment.Text(crew.Boss, crew.Mate), new(moment.First.Label, moment.First.Hint), new(moment.Second.Label, moment.Second.Hint));
    }

    /// <summary>From the pay clock while they work: see whether something comes up now.</summary>
    internal static void Tick(World world, Agent agent, WorkBook book)
    {
        var now = Life.Now(world);
        if (book.Ask != null)
        {
            if (now >= (book.AskUntil ?? 0)) (book.Ask, book.AskUntil) = (null, null);
            return;
        }
        if (book.AskDay == book.Day || book.Minutes < 45) return;
        // The hour it comes, and whether it does, are the day's.
        if (book.Minutes < 45 + Life.Hash(world, agent.Id, "moment-at", book.Day) * 240) return;
        book.AskDay = book.Day;
        if (Life.Hash(world, agent.Id, "moment", book.Day) > OFTEN) return;
        var fits = ALL.Where((moment) => moment.Id != book.LastAsk && moment.Fits(world, agent, book)).ToList();
        var at = Life.Hash(world, agent.Id, "moment-which", book.Day) * fits.Sum((moment) => moment.Weight);
        var pick = fits.FirstOrDefault((moment) => (at -= moment.Weight) < 0) ?? fits[^1];
        book.LastAsk = pick.Id;
        if (agent.Role != "player")
        {
            (pick.TakesFirst(world, agent) ? pick.First : pick.Second).Do(world, agent, book);
            return;
        }
        (book.Ask, book.AskUntil) = (pick.Id, now + WAITS);
        Actions.Notify(world, $"Something has come up at the {Life.WorkName(book.At!)}");
    }

    /// <summary>The player's answer. Returns how it went.</summary>
    public static (bool Ok, string Line) Take(World world, Agent agent, bool first)
    {
        if (agent.Life?.Work is not { Ask: { } id, At: not null } book || ById(id) is not { } moment) return (false, "That has passed");
        (book.Ask, book.AskUntil) = (null, null);
        return (true, (first ? moment.First : moment.Second).Do(world, agent, book));
    }
}
