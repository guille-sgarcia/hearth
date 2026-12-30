using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>A situation as it stands for somebody: the world, whose it is, who else is in it, and what it is about.</summary>
public sealed record StoryView(World World, Situation Def, Agent Me, Agent? Other, Agent? Third, string? What)
{
    /// <summary>The situation's number and when it came up: only once a result is being told.</summary>
    public string Id { get; init; } = "";
    public double Since { get; init; }

    public string M => Life.First(Me);
    public string O => Other != null ? Life.First(Other) : "someone";
    public string T => Third != null ? Life.First(Third) : "someone";
}

/// <summary>Who and what a situation has found to be about.</summary>
public sealed record Found(Agent? Other = null, Agent? Third = null, string? What = null);

/// <summary>
/// One way to answer. <c>Leans</c>: how far this person's nature goes that way (about 0 to 1). <c>Do</c> does it and says
/// it in a sentence; <c>Later</c>, some days on, does what comes of it and says that ("" when there is nothing to say).
/// </summary>
public sealed record StoryAnswer(string Id, Func<StoryView, string> Label, string Hint, Func<StoryView, double> Leans, Func<StoryView, string> Do)
{
    public (double From, double To) Days { get; init; } = (2, 4);
    public Func<StoryView, string>? Later { get; init; }
    /// <summary>Whether it can be done at all as things are (null: always).</summary>
    public Func<StoryView, bool>? If { get; init; }
}

/// <summary>
/// Something that can come up between people. <c>Find</c> asks the world whether it is so for this person now, and with
/// whom; it must be asked again, and still hold, when an answer has been waited for. <c>Cause</c> says what it came of.
/// </summary>
public sealed record Situation(string Id, string Title, double Weight, Func<StoryView, Found?> Find, Func<StoryView, string> Cause, Func<StoryView, string> Text, params StoryAnswer[] Answers)
{
    /// <summary>For those from eight to seventeen, and only them. Everything else is for grown people only.</summary>
    public bool Young { get; init; }

    public StoryAnswer? Answer(string? id) => Answers.FirstOrDefault((answer) => answer.Id == id);
}

/// <summary>
/// The situations there are, and what they are written with. Each is built on something already so: a confidence somebody
/// was given, a purse that is short, a feud, a storm, a child's report. The people are the lane's own; nothing here makes
/// anybody up except a relative from away, who then really comes.
/// </summary>
public static partial class Situations
{
    public static readonly Situation[] ALL = Lane().Concat(Home()).Concat(Heart()).Concat(Children()).ToArray();

    static readonly Dictionary<string, Situation> BY = ALL.ToDictionary((def) => def.Id);

    public static Situation? Def(string? id) => id != null && BY.TryGetValue(id, out var def) ? def : null;

    /// <summary>Whether what it was about is still so: a debt may be paid, a storm blow over, while an answer is waited for.</summary>
    internal static bool Holds(StoryView view) => view.Me.Life != null && (view.Other == null || view.World.Agents.Contains(view.Other)) && (view.Third == null || view.World.Agents.Contains(view.Third));

    // ---- what the situations are written with

    static StoryAnswer A(string id, string label, string hint, Func<StoryView, double> leans, Func<StoryView, string> act) => new(id, (_) => label, hint, leans, act);
    static StoryAnswer A(string id, Func<StoryView, string> label, string hint, Func<StoryView, double> leans, Func<StoryView, string> act) => new(id, label, hint, leans, act);
    static StoryAnswer Then(this StoryAnswer answer, double from, double to, Func<StoryView, string> later) => answer with { Days = (from, to), Later = later };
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

    static IEnumerable<Agent> Others(StoryView v) => v.World.Agents.Where((agent) => agent.Id != v.Me.Id && agent.Life != null);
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
    static bool Pay(StoryView v, Agent who, double marks) => Link.SpendPurse(v.World, who, marks, who.HomeChunkId, "story");
    static void Get(StoryView v, Agent who, double marks, string why)
    {
        Link.DepositWage(v.World, who, marks);
        Feedback.Money(v.World, who.Id, marks, why);
    }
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
    static string Word(double marks) => marks == 1 ? "1 mark" : $"{marks:0} marks";
    /// <summary>Something more will come of it, by an answer nobody is offered.</summary>
    static void Next(StoryView v, string answer, double from, double to) => Director.Follow(v, answer, from, to);
}
