using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>A situation as it stands for somebody: the world, whose it is, who else is in it, and what it is about.</summary>
public sealed record StoryView(World World, Situation Def, Agent Me, Agent? Other, Agent? Third, string? What)
{
    /// <summary>The situation's number and when it came up: only once a result is being told.</summary>
    public string Id { get; init; } = "";
    public double Since { get; init; }
    /// <summary>The very thing it came of (<see cref="StoryAsk.Ref"/>).</summary>
    public string? Ref { get; init; }
    /// <summary>How the first of it went (<see cref="StoryLater.Well"/>), once a result is being told.</summary>
    public bool? Well { get; init; }

    // (By their first name, or the whole of it where two on the lane share the first.)
    public string M => SocialStories.StoryName(World, Me);
    public string O => Other != null ? SocialStories.StoryName(World, Other) : "someone";
    public string T => Third != null ? SocialStories.StoryName(World, Third) : "someone";
}

/// <summary>Who and what a situation has found to be about.</summary>
public sealed record Found(Agent? Other = null, Agent? Third = null, string? What = null, string? Ref = null);

/// <summary>
/// One way to answer. <c>Leans</c>: how far this person's nature goes that way (about 0 to 1). <c>Do</c> does it and says
/// it in a sentence, or, where there is something to go and do (<c>Goes</c>), says that they are going: the rest waits until
/// it is done. <c>Later</c>, some days on, looks at how things stand, does what comes of it and says that.
/// </summary>
public sealed record StoryAnswer(string Id, Func<StoryView, string> Label, string Hint, Func<StoryView, double> Leans, Func<StoryView, Told> Do)
{
    public (double From, double To) Days { get; init; } = (2, 4);
    /// <summary>The hours of that day it is known in.</summary>
    public (double From, double To) Hours { get; init; } = (9, 19);
    public Func<StoryView, string>? Later { get; init; }
    /// <summary>The errand it takes (<see cref="Situation.Errands"/>), and the last of them when one leads to another.</summary>
    public string? Goes { get; init; }
    public string? Ends { get; init; }
    /// <summary>
    /// Marks paid at the shop for something to be taken to somebody. They leave the purse as the answer is given, and are kept on the errand
    /// (<see cref="StoryErrand.Paid"/>): given, it is gone; ended any other way, it goes back to the shop, once.
    /// </summary>
    public double Price { get; init; }
    /// <summary>Whether it can be done at all as things are (null: always).</summary>
    public Func<StoryView, bool>? If { get; init; }
    /// <summary>It is done without the others the card names: what is begun goes on whatever becomes of them.</summary>
    public bool Alone { get; init; }
    /// <summary>
    /// It asks something of the other one that is theirs to give: their marks, their child, their heart. Not what a neighbour settles on
    /// when the other one is of the player's household, who has not been asked.
    /// </summary>
    public bool Asks { get; init; }
    /// <summary>What it says under it where that hangs on how things are; else <see cref="Hint"/>.</summary>
    public Func<StoryView, string>? Now { get; init; }
}

/// <summary>
/// Something that can come up between people. <c>Find</c> asks the world whether it is so for this person now, and with
/// whom; it must be asked again, and still hold, when an answer has been waited for. <c>Cause</c> says what it came of.
/// </summary>
public sealed record Situation(string Id, string Title, double Weight, Func<StoryView, Found?> Find, Func<StoryView, string> Cause, Func<StoryView, string> Text, params StoryAnswer[] Answers)
{
    /// <summary>For those from eight to seventeen, and only them. Everything else is for grown people only.</summary>
    public bool Young { get; init; }

    /// <summary>It does not come up by itself: what it is about puts it to the player when it is so (<see cref="Care"/>), and never to a neighbour.</summary>
    public bool Called { get; init; }

    /// <summary>Whether what it came of is still so, and what is said when it is not (an answer came too late, or things moved on).</summary>
    public Func<StoryView, bool> Still { get; init; } = (_) => true;
    public Func<StoryView, string> Past { get; init; } = (v) => $"By the time {v.M} had made up their mind there was nothing left to decide";
    /// <summary>What is said when the player gave no answer. Nothing was done: a card changes nothing by being there, only by being answered.</summary>
    public Func<StoryView, string> Unanswered { get; init; } = (v) => $"{v.M} did nothing about it";
    /// <summary>What becomes of it when nobody says anything, as the card tells it beforehand.</summary>
    public string Else { get; init; } = "nothing is done";
    /// <summary>The same where that hangs on how things are.</summary>
    public Func<StoryView, string>? ElseNow { get; init; }
    /// <summary>What there is to go and do.</summary>
    public StoryDoing[] Errands { get; init; } = Array.Empty<StoryDoing>();
    /// <summary>The hours of the day it can come up, and the minutes there are to answer.</summary>
    public (double From, double To) Hours { get; init; } = (8.5, 20.5);
    public double Waits { get; init; } = Director.WAITS;

    public StoryAnswer? Answer(string? id) => Answers.FirstOrDefault((answer) => answer.Id == id);
    public StoryDoing? Doing(string? key) => Errands.FirstOrDefault((doing) => doing.Key == key);
}

/// <summary>
/// The situations there are, and what they are written with. Each is built on something already so: a confidence somebody
/// was given, a purse that is short, a feud, a storm, a child's report. The people are the lane's own; nothing here makes
/// anybody up except a relative from away, who then really comes.
/// </summary>
public static partial class Situations
{
    public static readonly Situation[] ALL = Lane().Concat(Neighbourly()).Concat(Everyday()).Concat(Home()).Concat(Heart()).Concat(Children()).Concat(Care_()).ToArray();

    static readonly Dictionary<string, Situation> BY = ALL.ToDictionary((def) => def.Id);

    /// <summary>Those that can be about nobody else, and those that are about two others. Every other one is about one.</summary>
    static readonly HashSet<string> NOBODY = new() { "relative", "illness", "keepsake", "rent", "grief_day", "poach", "savings", "messy_house", "minding" };
    static readonly HashSet<string> TWO = new() { "confidence", "peacemaker", "rumour", "house_row", "introduce", "host", "jealous", "orchard" };

    /// <summary>Everybody it is about is there: a save with one of them missing has nothing to tell it by.</summary>
    /// <param name="by">The answer given or the errand under way, where there is one: some of them need nobody else.</param>
    internal static bool Complete(string kind, string? other, string? third, string? by = null) => by != null && Def(kind)?.Answers.Any((answer) => answer.Alone && (answer.Id == by || answer.Goes == by)) == true || (other != null || NOBODY.Contains(kind)) && (third != null || !TWO.Contains(kind));

    public static Situation? Def(string? id) => id != null && BY.TryGetValue(id, out var def) ? def : null;

    // ---- what the situations are written with

    static StoryAnswer A(string id, string label, string hint, Func<StoryView, double> leans, Func<StoryView, Told> act) => new(id, (_) => label, hint, leans, act);
    static StoryAnswer A(string id, Func<StoryView, string> label, string hint, Func<StoryView, double> leans, Func<StoryView, Told> act) => new(id, label, hint, leans, act);
    static StoryAnswer Then(this StoryAnswer answer, double from, double to, Func<StoryView, string> later) => answer with { Days = (from, to), Later = later };
    static StoryAnswer Goes(this StoryAnswer answer, string key, string? ends = null) => answer with { Goes = key, Ends = ends ?? key };
    static StoryAnswer Between(this StoryAnswer answer, double from, double to) => answer with { Hours = (from, to) };
    static StoryAnswer Costs(this StoryAnswer answer, double marks) => answer with { Price = marks };
    static StoryAnswer Alone(this StoryAnswer answer) => answer with { Alone = true };
    static StoryAnswer Asking(this StoryAnswer answer) => answer with { Asks = true };
    static StoryAnswer When(this StoryAnswer answer, Func<StoryView, bool> can) => answer with { If = can };

    static double Axis(double? trait) => Needs.TraitAxis(trait, 0.5);
    static double Soc(StoryView v) => Axis(v.Me.Traits.Sociability);
    static double Dil(StoryView v) => Axis(v.Me.Traits.Diligence);
    static double Fun(StoryView v) => Axis(v.Me.Traits.Playfulness);
    static double Neat(StoryView v) => Axis(v.Me.Traits.Neatness);

    static DirectedFeelings F(StoryView v, Agent from, Agent to) => SocialModel.Feelings(v.World, from.Id, to.Id);
    static double Warm(StoryView v, Agent a, Agent b) => (F(v, a, b).Friendship + F(v, b, a).Friendship) / 2;
    /// <summary>How fond the one whose it is is of the other, 0 to 1.</summary>
    static double Fond(StoryView v, Agent? to) => to == null ? 0 : Math.Clamp((F(v, v.Me, to).Friendship - F(v, v.Me, to).Resentment * 0.6) / 100, 0, 1);

    static double Today(StoryView v) => Math.Floor(v.World.Clock.Day);
    /// <summary>The situation's own dice: the same throw however often it is asked.</summary>
    static bool Luck(StoryView v, string what, double chance) => Life.Hash(v.World, v.Me.Id + v.Def.Id, what, v.Since > 0 ? v.Since : Math.Floor(v.World.Clock.Day)) < chance;

    static IEnumerable<Agent> Others(StoryView v) => v.World.Agents.Where((agent) => agent.Id != v.Me.Id && agent.Life != null && !Law.Kept(v.World, agent.Id));
    static IEnumerable<Agent> Neighbours(StoryView v) => Others(v).Where((agent) => agent.HouseholdId != v.Me.HouseholdId);
    static IEnumerable<Agent> Mates(StoryView v) => Others(v).Where((agent) => agent.HouseholdId == v.Me.HouseholdId);
    static IEnumerable<Agent> GrownOf(IEnumerable<Agent> agents) => agents.Where((agent) => Grown.Is(agent));
    /// <summary>One of those it fits: the same one all day, another tomorrow.</summary>
    static T? One<T>(StoryView v, IEnumerable<T> list) where T : class
    {
        var all = list.ToList();
        return all.Count == 0 ? null : all[(int)(Life.Hash(v.World, v.Me.Id, v.Def.Id + "one", Today(v)) * all.Count) % all.Count];
    }

    static Memory? Mem(StoryView v, Agent who, string kind, double from, double to, Func<Memory, bool>? fits = null) =>
        who.Memory.LastOrDefault((memory) => memory.Kind == kind && Today(v) - memory.Day >= from && Today(v) - memory.Day <= to && (fits == null || fits(memory)));
    static Agent? Who(StoryView v, string? id) => id == null ? null : v.World.Agents.FirstOrDefault((agent) => agent.Id == id && agent.Life != null);

    static double Purse(StoryView v, Agent who) => v.World.Economy?.Households.FirstOrDefault((home) => home.Id == who.HouseholdId)?.Marks ?? 0;
    static double Arrears(StoryView v, Agent who) => v.World.Economy?.Households.FirstOrDefault((home) => home.Id == who.HouseholdId)?.Arrears ?? 0;

    /// <summary>Marks from one purse into another, and no other way: whoever is said to pay has paid.</summary>
    static bool Hand(StoryView v, Agent from, Agent to, double marks, string why)
    {
        if (from.HouseholdId == to.HouseholdId || !Link.SpendPurse(v.World, from, marks, from.HomeChunkId, "story")) return false;
        Link.DepositWage(v.World, to, marks);
        Feedback.Money(v.World, to.Id, marks, why);
        return true;
    }

    /// <summary>Marks out of the lane altogether: to somebody away, or to the rent agent.</summary>
    static bool Pay(StoryView v, Agent who, double marks) => Link.SpendPurse(v.World, who, marks, who.HomeChunkId, "story");
    /// <summary>Marks from the shop, which is always named when it buys.</summary>
    static void Sold(StoryView v, Agent who, double marks) { Link.DepositWage(v.World, who, marks); Feedback.Money(v.World, who.Id, marks, "Sold to the shop"); }

    static void Owe(StoryView v, Agent who, double arrears) =>
        v.World.Economy = v.World.Economy with { Households = v.World.Economy.Households.Select((home) => home.Id == who.HouseholdId ? home with { Arrears = Math.Max(0, arrears) } : home).ToList() };

    /// <summary>The other one is of the household being played, and this is somebody else's story: nobody has asked them, so nothing is said of what they did or wrote.</summary>
    static bool Unasked(StoryView v) => v.Other != null && LifeGoals.Played(v.World, v.Other) && !LifeGoals.Played(v.World, v.Me);

    /// <summary>What two of them fell out over, as the one it hurt more remembers it. Null: there is nothing anybody could say it was.</summary>
    static Memory? Over(StoryView v, Agent a, Agent b) => a.Memory.Where((m) => m.About == b.Id).Concat(b.Memory.Where((m) => m.About == a.Id)).Where((m) => m.Heard == null && (m.Slant ?? 0) < 0 && m.Kind is not ("story" or "drifted") && Life.Settles(m) && m.Text.Length > 0)
        .OrderByDescending((m) => -(m.Slant ?? 0) * (m.Weight ?? 0)).ThenByDescending((m) => m.Day).FirstOrDefault();

    static string HomeName(StoryView v, Agent who) => v.World.Households.FirstOrDefault((home) => home.Id == who.HouseholdId)?.Name ?? "home";
    static bool Alone(StoryView v, Agent who) => v.World.Households.FirstOrDefault((home) => home.Id == who.HouseholdId)?.MemberIds.Count == 1 && !Family.InfantsAt(v.World, who.HouseholdId).Any();
    static string? Career(StoryView v, Agent who) => Careers.JobOf(v.World, who.Id)?.CareerId;
    static string Sky(StoryView v) => Weathers.WeatherOf(v.World).Kind;

    static void Feel(StoryView v, Agent from, Agent to, params (string, double)[] by) => SocialModel.Nudge(v.World, from.Id, to.Id, by);
    static void Both(StoryView v, Agent a, Agent b, params (string, double)[] by) { Feel(v, a, b, by); Feel(v, b, a, by); }
    /// <summary>They will remember it. "kind" and "argument" also count toward what the lane says of whoever it is about; "story" only toward how they feel.</summary>
    static void Recall(StoryView v, Agent who, string kind, string text, Agent? about, double slant, double weight = 54) => Life.Remember(v.World, who, kind, text, about?.Id, slant, weight);
    static void Mood(StoryView v, Agent who, string label, double value, string emotion, double hours = 18) => Life.AddMoodlet(v.World, who, "story-" + v.Def.Id, label, value, emotion, hours * 60);
    static void Tire(Agent who, double by) => who.Needs.Energy = Needs.ClampNeed(who.Needs.Energy - by);
    static void Cheer(Agent who, double by) { if (who.Motives is { } side) side.Fun = Needs.ClampNeed(side.Fun + by); }
    static void Learn(StoryView v, Agent who, string skill, double amount) { if (Skills.Practice(who, skill, amount)) LiveOffers.LevelUp(v.World, who, skill); }
    static string Low(string text) => text.Length > 0 ? char.ToLowerInvariant(text[0]) + text[1..] : text;
    static string Word(double marks) => marks == 1 ? "1 mark" : $"{marks.Written()} marks";
    /// <summary>Something more will come of it, by an answer nobody is offered.</summary>
    static void Next(StoryView v, string answer, double from, double to) => Director.Follow(v, answer, from, to);

    // ---- going and doing

    static StoryDoing D(string key, Func<StoryView, Going?> go, Func<StoryView, Told> then, Func<StoryView, string> missed) => new(key, go, then, missed);
    /// <summary>They were there, and it did not come off: nothing was handed over, and nothing comes of it.</summary>
    static Told Fell(string line) => new(line, false, false);
    /// <summary>Done, and this is how: what comes of it goes by that, and not by how things stand on the day.</summary>
    static Told Went(string line, bool well) => new(line, Well: well);
    /// <summary>One errand leads to the next, and is told when that is done; or this is said instead.</summary>
    static Told On(StoryView v, string key) => Errands.Begin(v, key) ? "" : Fell(v.Def.Doing(key)!.Missed(v));
    static string Off(StoryView v, string key) => On(v, key).Line;

    /// <summary>Walk to where somebody is, and have it out, or hand it over.</summary>
    static Going To(Agent who, Agent to, string label, double minutes = 12, string tone = "chat", bool carry = false) => new("person:" + to.Id, label, minutes, who) { Tone = tone, Carry = carry };
    /// <summary>At somebody's house, this evening, or tomorrow's if it is late for it.</summary>
    static Going Round(StoryView v, Agent host, string label, double minutes, string tone, params Agent[] who) => new("home:" + host.HomeChunkId, label, minutes, who) { Tone = tone, From = Evening(v), Until = Evening(v) + 200 };
    static Going At(SimObject piece, string label, double minutes, params Agent[] who) => new("piece:" + piece.Id, label, minutes, who) { Act = "work" };

    /// <summary>In somebody's name, on the calendar: theirs to say, or it is not put there (<see cref="Consent.Hosts"/>); and nobody is asked to what has been and gone.</summary>
    static TownEvent? Gather(StoryView v, Agent host, string kind, string title, double day, double from, double to, string? venue, IEnumerable<string> invited) =>
        Consent.Hosts(v.World, v.Me, host) && day * 1440 + to > Now(v) ? Happenings.HostGathering(v.World, host.Id, kind, title, day, from, to, venue, invited) : null;

    static bool Couple(StoryView v, Agent? a, Agent? b) => a != null && b != null && Life.PartnerOf(v.World, a.Id) == b.Id;
    static bool Together(Agent a, Agent? b) => a.HouseholdId == b?.HouseholdId;
    /// <summary>"reading glasses", "garden gloves": more than one of it, in a sentence.</summary>
    static bool Many(string? what) => what?.Split(" of ")[0] is { } head && head.EndsWith('s') && !head.EndsWith("ss", StringComparison.Ordinal);

    static double Now(StoryView v) => Life.Now(v.World);
    static double Evening(StoryView v) => (Today(v) + (v.World.Clock.Minute < 17.6 * 60 ? 0 : 1)) * 1440 + 18.2 * 60;
    static string EveningWord(StoryView v) => v.World.Clock.Minute < 17.6 * 60 ? "this evening" : "tomorrow evening";
    static string Ago(StoryView v, double day) => (Today(v) - Math.Floor(day)) switch { <= 0 => "today", 1 => "yesterday", 2 => "the day before yesterday", var n => $"{Tens(n)} days ago" };
    static string Tens(double n) => n switch { 1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten", _ => $"{n.Written()}" };

    static SimObject? Piece(StoryView v, string house, params string[] fixtures) => v.World.Objects.FirstOrDefault((obj) => obj.ChunkId == house && obj.Unreachable != true && fixtures.Contains(ObjectActions.FixtureOf(obj)));
    static bool Food(SimObject obj) => obj.Kind is "fridge" or "cupboard" && obj.Fixture != "bookcase" && obj.Servings != null;
    /// <summary>A meal's worth out of somebody's larder; false when there is none in it.</summary>
    static bool TakeFood(StoryView v, Agent of)
    {
        if (v.World.Objects.FirstOrDefault((obj) => obj.ChunkId == of.HomeChunkId && Food(obj) && obj.Servings >= 1) is not { } larder) return false;
        larder.Servings -= 1;
        return true;
    }
    static bool HasFood(StoryView v, Agent of) => v.World.Objects.Any((obj) => obj.ChunkId == of.HomeChunkId && Food(obj) && obj.Servings >= 1);
    static void Feed(Agent who, double by) => who.Needs.Hunger = Needs.ClampNeed(who.Needs.Hunger + by);
    static void Company(Agent who, double by) => who.Needs.Social = Needs.ClampNeed(who.Needs.Social + by);

    /// <summary>Which of them were not there, in a sentence's subject: "Nia", "Nia and Ren".</summary>
    static string Absent(string house, params Agent[] who)
    {
        var out_ = who.Where((agent) => Layout.InsideClosedHouse(agent.X, agent.Z)?.Id != house).ToList();
        return Journal.And((out_.Count > 0 ? out_ : who.Take(1).ToList()).Select(Life.First).ToList());
    }

    /// <summary>At work now, on the way there, or due to set out.</summary>
    static bool Working(StoryView v, Agent a) => Commute.Schedule(v.World, a) is { } job && Town.WorkDay(job.Site.CareerId, Today(v)) && a.Life?.OffDay != Today(v) && v.World.Clock.Minute > job.Start - 100 && v.World.Clock.Minute < job.End + 20;

    static bool Working(Agent a) => Channels.RunningActivities(a).Any((action) => action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board");

    /// <summary>It stopped half way because somebody is gone: what was put aside for it is put back.</summary>
    internal static void Undone(World world, string kind, string me, string? about)
    {
        if (kind == "keepsake" && world.Life?.Family?.Keepsakes.FirstOrDefault((item) => $"{item.From}|{item.What}" == about) is { Holder: "" } thing && Director.Find(world, me) != null) thing.Holder = me;
    }

    static string Say(Agent? who, string plain, params (string, string)[] lines) => Voice.Say(who, plain, lines);
    static void Sore(StoryView v, Agent a, Agent b)
    {
        // (What is made up between two of them is made up: the row itself goes, and not only how they feel.)
        if (Life.BondOf(v.World, a.Id, b.Id) is { Feud: not "" } bond) bond.Feud = "";
    }
}
