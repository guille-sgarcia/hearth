using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Something that comes up at work and waits for an answer: what it is, and the two ways to take it.</summary>
public sealed record WorkAsk(string Id, string Place, string Text, WorkAnswer First, WorkAnswer Second)
{
    /// <summary>Whose it is, and their name when that is not the one being steered ("" when it is).</summary>
    public string Who { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>What becomes of no answer.</summary>
    public string By { get; init; } = "";
}

public sealed record WorkAnswer(string Label, string Hint);

/// <summary>
/// The turns a working day takes. Now and then something comes up out of how things stand (a slip on a day that is
/// going badly, a crew that likes them and is behind, somebody too tired to stand), with two ways to take it, and
/// each costs one thing to win another: the boss, the crew, the day's work, pay, rest. For everybody of the
/// played household the player is asked, and without an answer nothing is decided; the neighbours answer by their nature. One a day at most, and most days none. Most of them belong to the one
/// workplace (WorkTrades.cs) and name its people; a few could happen anywhere.
/// </summary>
public static partial class WorkMoments
{
    sealed record Answer(string Label, string Hint, Func<World, Agent, WorkBook, string> Do)
    {
        /// <summary>What comes back days later, if anything does.</summary>
        public Echo? Later { get; init; }
        /// <summary>And what comes back instead when it was tried and did not come off.</summary>
        public Echo? Lost { get; init; }
    }

    /// <summary>How the last try went, for whoever has just asked for it (<see cref="Try"/>); null where there was nothing to go wrong.</summary>
    [ThreadStatic] static bool? went;

    sealed record Moment(string Id, double Weight, Func<World, Agent, WorkBook, bool> Fits, Func<string, string, string, string> Text, Answer First, Answer Second, Func<World, Agent, bool> TakesFirst)
    {
        /// <summary>The career it belongs to, or null: any place at all.</summary>
        public string? At { get; init; }
    }

    /// <summary>What could happen anywhere comes up this much less often than what could only happen there.</summary>
    const double ANYWHERE = 0.22;
    /// <summary>The last ones that came up are not to come again: this many.</summary>
    internal const int REMEMBERED = 5;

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

    static double Fun(Agent a) => Needs.TraitAxis(a.Traits.Playfulness, 0.5);
    static double Neat(Agent a) => Needs.TraitAxis(a.Traits.Neatness, 0.5);

    static readonly Moment[] SHARED =
    {
        new("behind", 1, (w, a, b) => true,
            (boss, mate, me) => $"{mate} has fallen behind, and the day is not getting any longer.",
            new("Lend a hand", "The crew will remember it; tiring", (w, a, b) => { Crew(b, 11); Tire(a, 7); DayGoes(b, -0.02); return $"{MateOf(b)} will not forget it"; }),
            new("Keep to their own work", "The boss likes a steady hand", (w, a, b) => { Boss(b, 4); Crew(b, -3); DayGoes(b, 0.03); return $"The work is done, and {MateOf(b)} went home late"; }),
            (w, a) => Soc(a) > 0.45),
        new("late", 1.1, (w, a, b) => a.Needs.Energy > 25,
            (boss, mate, me) => $"{boss} asks {me} to take more on, and to stay over the hour today.",
            new("Stay two hours longer", "Two hours' pay now, and the boss pleased; tiring", (w, a, b) =>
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
            (boss, mate, me) => $"Something from this morning is wrong, and it was {me}'s doing. {boss} has not seen it.",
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
            (boss, mate, me) => $"A big order has come in and {boss} has given it to {me}.",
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
            (boss, mate, me) => "There is a new hand in for the week who does not know where anything goes.",
            new("Show them round", "Good for the crew, and for talking", (w, a, b) =>
            {
                Crew(b, 7);
                a.Needs.Social = Needs.ClampNeed(a.Needs.Social + 12);
                DayGoes(b, -0.02);
                if (Skills.Practice(a, "charisma", 2)) LiveOffers.LevelUp(w, a, "charisma");
                return $"The new hand can find the kettle, the door and {MateOf(b)}, in that order";
            }),
            new("Leave them to it", "More of their own work done", (w, a, b) => { Crew(b, -4); DayGoes(b, 0.03); return "They found the kettle, at least"; }),
            (w, a) => Soc(a) > 0.4),
        new("credit", 0.9, (w, a, b) => b.Boss > 6,
            (boss, mate, me) => $"{boss} praises {me} for something {mate} did.",
            new("Say whose work it was", "The crew will hear of it", (w, a, b) => { Crew(b, 13); Boss(b, 1); return $"{MateOf(b)} went pink"; }),
            new("Take the praise", "The boss thinks the world of them. The crew does not", (w, a, b) => { Boss(b, 9); Crew(b, -12); return "A good word, not quite earned"; }),
            (w, a) => Soc(a) + Dil(a) > 0.8),
        new("tired", 2, (w, a, b) => a.Needs.Energy < 35,
            (boss, mate, me) => $"{me}'s eyes will not stay open.",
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
            (boss, mate, me) => "Somebody at the front is shouting about what they paid.",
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

    static readonly Moment[] ALL = SHARED.Concat(Bakery()).Concat(Harbor()).Concat(Press()).Concat(Stall()).Concat(Ferry()).Concat(Dyes()).Concat(Orchard()).Concat(Kiln()).Concat(Clinic()).Concat(Reading()).Select(WithReturns).ToArray();

    static Moment? ById(string? id) => ALL.FirstOrDefault((moment) => moment.Id == id);

    /// <summary>The moments that belong to a workplace alone, by id, with what they say (for the tests, and for reading them over).</summary>
    public static IEnumerable<(string Id, string CareerId, string Text, IReadOnlyList<string> Answers, bool Returns)> OfTrades() =>
        ALL.Where((moment) => moment.At != null).Select((moment) => (moment.Id, moment.At!, moment.Text("", "", ""), (IReadOnlyList<string>)new[] { moment.First.Label, moment.Second.Label }, moment.First.Later != null || moment.Second.Later != null));

    /// <summary>Whether an answer ("first" or "second") to this moment has something to come of it.</summary>
    internal static bool Returns(string id, string answer) => ById(id) is { } moment && (answer == "first" ? moment.First : answer == "second" ? moment.Second : null) is { } way && (way.Later ?? way.Lost) != null;

    /// <summary>The day has come for what was done at work. (Whoever has left there since hears nothing of it.)</summary>
    public static void Return(World world, Agent agent, string id, string answer, bool? well)
    {
        if (ById(id) is not { At: { } careerId } moment) return;
        var way = answer == "first" ? moment.First : moment.Second;
        // (An older save did not write down how it had gone, and nothing is said rather than the wrong thing.)
        if (well == null && way.Lost != null || (well == false ? way.Lost : way.Later) is not { } echo || agent.Life == null) return;
        if (agent.Life.Work is not { } book || Careers.JobOf(world, agent.Id)?.CareerId != careerId)
        {
            var gone = $"Whatever came of that at the {Life.WorkName(careerId)}, {Life.First(agent)} was not there to hear it";
            if (LifeGoals.Played(world, agent)) Life.Tell(world, gone, new List<string> { agent.Id }, false, "story", 34);
            return;
        }
        if (echo.Else != null && !Roll(world, agent, "echo-" + id, echo.Chance)) echo = echo.Else;
        Take(world, agent, book, careerId, echo.Gain);
        Life.Remember(world, agent, "work_story", Say(echo.Memory, careerId, agent), null, echo.Slant, 56);
        // (A neighbour's day at work is told to nobody: the player never heard how it began.)
        if (LifeGoals.Played(world, agent)) Life.Tell(world, Say(echo.Line, careerId, agent), new List<string> { agent.Id }, true, "story", 60);
    }

    static string Do(World world, Agent agent, WorkBook book, Moment moment, bool first)
    {
        var answer = first ? moment.First : moment.Second;
        went = null;
        var line = answer.Do(world, agent, book);
        var well = went;
        if ((well == false ? answer.Lost : answer.Later) is { } echo && Director.On(world))
        {
            var state = Director.StateOf(world);
            var now = Life.Now(world);
            var day = Math.Floor(world.Clock.Day) + echo.From + Math.Floor(Life.Hash(world, agent.Id, "echo-day", now) * (echo.To - echo.From + 1));
            state.Later.Add(new StoryLater { Id = Director.Serial(state), Kind = "work:" + moment.Id, Answer = first ? "first" : "second", Me = agent.Id, Well = well, Since = now, Due = day * 1440 + (17 + Life.Hash(world, agent.Id, "echo-hour", now) * 3) * 60 });
        }
        return line;
    }

    public static bool Known(string? id) => ById(id) != null;

    /// <summary>Which of the two is put first, by the day: the top one is not the good one.</summary>
    internal static bool Turned(World world, Agent agent, string id) => Life.Hash(world, agent.Id, "turned-" + id, agent.Life?.Work?.AskDay ?? 0) < 0.5;

    /// <summary>What waits on an answer from this person, or null.</summary>
    public static WorkAsk? Of(World world, Agent agent)
    {
        if (agent.Life?.Work is not { Ask: { } id, At: { } at } || ById(id) is not { } moment || Careers.CrewOf(at) is not { } crew) return null;
        var (first, second) = Turned(world, agent, id) ? (moment.Second, moment.First) : (moment.First, moment.Second);
        return new(id, Life.WorkName(at), moment.Text(crew.Boss, crew.Mate, Life.First(agent)), new(first.Label, first.Hint), new(second.Label, second.Hint))
        {
            Who = agent.Id, Name = agent.Role == "player" ? "" : SocialStories.StoryName(world, agent), By = UNANSWERED,
        };
    }

    const string UNANSWERED = "Without an answer nothing is decided, and the day goes on as usual";

    /// <summary>What waits on the player from anybody of their household: the one being steered first, then whoever was asked first.</summary>
    public static WorkAsk? Waiting(World world) => world.Agents.Where((agent) => agent.Life?.Work?.Ask != null && LifeGoals.Played(world, agent))
        .OrderBy((agent) => agent.Role == "player" ? 0 : 1).ThenBy((agent) => agent.Life!.Work!.AskUntil ?? 0).ThenBy((agent) => agent.Id, StringComparer.Ordinal).Select((agent) => Of(world, agent)).FirstOrDefault((ask) => ask != null);

    /// <summary>
    /// Whether this household has had its card lately. One earner is asked as often as ever, at most once a day. Where several work, each has
    /// the same chance, and the days between two cards make up for it: together they are not asked more often than one would be.
    /// </summary>
    static bool HadTheirs(World world, Agent agent, double today)
    {
        var earners = world.Agents.Where((other) => other.HouseholdId == agent.HouseholdId && other.Life != null && Careers.JobOf(world, other.Id) != null).ToList();
        if (earners.Count < 2) return false;
        var apart = earners.Count == 2 ? 2 : 3;
        return earners.Any((other) => other.Life!.Work is { } book && (book.Ask != null || book.Carded is { } day && today - day < apart));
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
        var ours = LifeGoals.Played(world, agent);
        if (ours && HadTheirs(world, agent, book.Day)) return;
        bool Lately(string id) => id == book.LastAsk || book.Asks?.Contains(id) == true;
        // (A tired hand is tired whatever the trade; the rest gives way to what the place itself throws up.)
        double Weight(Moment moment) => moment.At != null || moment.Id is "tired" or "slip" ? moment.Weight : moment.Weight * ANYWHERE;
        var fits = ALL.Where((moment) => (moment.At == null || moment.At == book.At) && !Lately(moment.Id) && moment.Fits(world, agent, book)).ToList();
        // A trade without its own cards can exhaust the shared questions.
        // Leave today quiet and let the oldest question come back another day.
        if (fits.Count == 0)
        {
            if (book.Asks is { Count: > 0 }) book.Asks.RemoveAt(0);
            return;
        }
        var at = Life.Hash(world, agent.Id, "moment-which", book.Day) * fits.Sum(Weight);
        var pick = fits.FirstOrDefault((moment) => (at -= Weight(moment)) < 0) ?? fits[^1];
        book.LastAsk = pick.Id;
        (book.Asks ??= new()).Add(pick.Id);
        if (book.Asks.Count > REMEMBERED) book.Asks.RemoveAt(0);
        if (!ours)
        {
            Do(world, agent, book, pick, pick.TakesFirst(world, agent));
            return;
        }
        (book.Ask, book.AskUntil, book.Carded) = (pick.Id, now + WAITS, book.Day);
        Actions.Notify(world, $"Something has come up at the {Life.WorkName(book.At!)}{(agent.Role == "player" ? "" : $" for {SocialStories.StoryName(world, agent)}")}");
    }

    /// <summary>The player's answer. Returns how it went.</summary>
    public static (bool Ok, string Line) Take(World world, Agent agent, bool first, string? asked = null)
    {
        // (An answer is to what was asked when it was pressed, never to what has come up since.)
        if (agent.Life?.Work is not { Ask: { } id, At: not null } book || ById(id) is not { } moment || asked != null && asked != id) return (false, "That has passed");
        (book.Ask, book.AskUntil) = (null, null);
        return (true, Do(world, agent, book, moment, first != Turned(world, agent, id)));
    }
}
