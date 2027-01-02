using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One thing the lane says of a person, who says it, and why: "Good cook", "3 people loved your stew".</summary>
public sealed record Reputed(string Id, string Label, string Reason, bool Good, double Strength, List<string> Holders);

/// <summary>
/// How a person stands on the lane. Nothing is stored: it is read each time from the memories other
/// people hold about them, seen for themselves or heard from someone, so it grows as word spreads and goes
/// when people forget. It takes at least two people to make a name for anyone. It colours how a stranger
/// is met (<see cref="Lean"/>, only what that stranger has seen or heard), who is asked round and who comes
/// (<see cref="Draw"/>), and shows on the person card with its reason.
/// </summary>
public static class Repute
{
    /// <summary>A memory fainter than this no longer counts.</summary>
    const double FAINT = 4;
    /// <summary>Hearsay counts this much beside seeing for oneself.</summary>
    const double HEARSAY = 0.5;

    sealed record Rule(string Id, string Label, bool Good, double Pull, int People);

    /// <summary>What a name takes: how many people, and how much it draws others (or puts them off).</summary>
    static readonly Rule[] RULES =
    {
        new("kind", "Kind", true, 5, 2),
        new("reliable", "Keeps their word", true, 4, 2),
        new("cook", "Good cook", true, 6, 2),
        new("company", "Good company", true, 4, 4),
        new("host", "Welcoming", true, 4, 3),
        new("unreliable", "Unreliable", false, -5, 2),
        new("quarrelsome", "Quarrelsome", false, -7, 2),
        new("cold", "Stand-offish", false, -4, 2),
        new("badcook", "Burns dinner", false, -3, 2),
        new("flirt", "A flirt", false, 0, 2),
        new("faithless", "Not to be trusted in love", false, -4, 2),
        new("jailed", "Has been in jail", false, -8, 3),
    };

    /// <summary>What to note on a memory passed on, so it still speaks for the person when read back.</summary>
    public static string? ToldAs(Memory told) => told.Heard != null ? told.Told : told.Kind == "meal" ? Says(told) ?? told.Kind : told.Kind;

    /// <summary>
    /// An evening at someone's home is over: whoever stayed a while remembers the host for it, and for the
    /// supper if there was one.
    /// </summary>
    public static void OnGathering(World world, TownEvent item)
    {
        if (!Life.On(world) || world.Life == null || item.HostId == null) return;
        var host = world.Agents.FirstOrDefault((agent) => agent.Id == item.HostId);
        if (host == null || !item.Came.Contains(host.Id)) return;
        foreach (var id in item.Came)
        {
            var guest = world.Agents.FirstOrDefault((agent) => agent.Id == id);
            if (guest?.Life == null || guest.Id == host.Id || Happenings.Stayed(item, id) < 15) continue;
            if (item.Kind == "supper") Life.Remember(world, guest, "meal", $"{Life.First(host)} cooked us supper", host.Id, 0.45, 54);
            else Life.Remember(world, guest, "hosted", $"Had a good time at {Happenings.Named(world, item)}", host.Id, 0.45, 54);
        }
    }

    /// <summary>What one memory says of the person it is about, or null.</summary>
    static string? Says(Memory memory)
    {
        var good = (memory.Slant ?? 0) >= 0;
        return (memory.Heard != null ? memory.Told : memory.Kind) switch
        {
            "kind" or "gift" or "comforted" => good ? "kind" : null,
            "kept_promise" => "reliable",
            "broken_promise" => "unreliable",
            "meal" when memory.Heard == null && memory.Text.Contains(" cooked us ", StringComparison.Ordinal) => "cook",
            "meal" when memory.Heard == null && memory.Text.Contains(" burnt the ", StringComparison.Ordinal) => "badcook",
            "good_talk" or "confided" => good ? "company" : null,
            "visited" or "hosted" => "host",
            "cook" or "badcook" => memory.Told,
            // (One's own part in a row started by oneself says nothing of the other.)
            "argument" => memory.Heard != null || memory.Text.Contains(" picked a fight", StringComparison.Ordinal) ? "quarrelsome" : null,
            "saw_row" => "quarrelsome",
            "offended" => memory.Text.Contains("came on too strong", StringComparison.Ordinal) ? "flirt" : "quarrelsome",
            "turned_away" or "snubbed" => "cold",
            "flirt" => "flirt",
            "dark_convicted" => "jailed",
            "jealous" => "faithless",
            "saw_couple" when !good => "faithless",
            _ => null,
        };
    }

    /// <summary>What the lane says of a person, strongest first. Empty without lives.</summary>
    public static List<Reputed> Of(World world, string id, int most = 3)
    {
        var list = new List<Reputed>();
        if (world.LifeOff) return list;
        var votes = new Dictionary<string, List<(string Holder, double Share, Memory Memory)>>();
        foreach (var agent in world.Agents)
        {
            if (agent.Id == id || agent.Life == null) continue;
            foreach (var memory in agent.Memory)
            {
                if (memory.Repaired == true || SocialStories.OwnAct(memory) || SocialStories.Unattributed(memory) || memory.About != id || memory.Kind == null || (memory.Weight ?? 0) < FAINT) continue;
                var says = Says(memory);
                if (says == null) continue;
                if (!votes.TryGetValue(says, out var held)) votes[says] = held = new();
                var share = memory.Heard != null ? HEARSAY : 1;
                var at = held.FindIndex((vote) => vote.Holder == agent.Id);
                // One person, one voice, their strongest.
                if (at < 0) held.Add((agent.Id, share, memory));
                else if (share > held[at].Share) held[at] = (agent.Id, share, memory);
            }
        }
        foreach (var rule in RULES)
        {
            if (!votes.TryGetValue(rule.Id, out var held) || held.Count < rule.People) continue;
            var strength = held.Sum((vote) => vote.Share);
            // Rumour alone does not make a name: someone has to have been there.
            if (strength < rule.People || held.All((vote) => vote.Share < 1)) continue;
            list.Add(new Reputed(rule.Id, rule.Label, Reason(world, id, rule.Id, held.Select((vote) => (vote.Holder, vote.Memory)).ToList()), rule.Good, strength / rule.People, held.Select((vote) => vote.Holder).ToList()));
        }
        return list.OrderByDescending((item) => item.Strength).ThenBy((item) => item.Id, StringComparer.Ordinal).Take(most).ToList();
    }

    static string Count(int people) => people switch { 1 => "one person", 2 => "two people", 3 => "three people", 4 => "four people", 5 => "five people", _ => $"{people} people" };

    static string Cap(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>The reason in words, from the memories themselves. The person reads their own as "your".</summary>
    static string Reason(World world, string id, string says, List<(string Holder, Memory Memory)> held)
    {
        var subject = world.Agents.FirstOrDefault((agent) => agent.Id == id);
        var you = subject?.Role == "player";
        var name = subject != null ? Life.First(subject) : "them";
        var whose = you ? "your" : $"{name}'s";
        var them = you ? "you" : name;
        var first = held.Where((vote) => vote.Memory.Heard == null).ToList();
        var told = held.Count - first.Count;
        var who = Cap(Count(first.Count));
        var tail = told > 0 ? $", and {Count(told)} heard of it" : "";
        string Dish()
        {
            var dishes = first.Select((vote) => vote.Memory.Text).Select((text) => After(text, " cooked us ") ?? After(text, " burnt the ")).Where((dish) => dish != null).Distinct().ToList();
            return dishes.Count == 1 ? dishes[0]! : "cooking";
        }
        var line = says switch
        {
            "kind" when first.All((vote) => vote.Memory.Kind == "gift") => $"{who} had a gift from {them}",
            "kind" when first.All((vote) => vote.Memory.Kind == "comforted") => $"{them} looked after {Count(first.Count)} when they were down",
            "kind" => $"{who} {(first.Count == 1 ? "remembers a kindness" : "remember kindnesses")} from {them}",
            "reliable" => $"{them} kept a promise to {Count(first.Count)}",
            "unreliable" => $"{them} broke a promise to {Count(first.Count)}",
            "cook" => $"{who} loved {whose} {Dish()}",
            "badcook" => $"{who} {(first.Count == 1 ? "has" : "have")} eaten {whose} burnt {(Dish() is "cooking" ? "dinners" : Dish())}",
            "company" => $"{who} had a good talk with {them}",
            "host" when first.All((vote) => vote.Memory.Kind == "hosted") => $"{who} had a good time at {whose} place",
            "host" => $"{who} {(first.Count == 1 ? "was" : "were")} made welcome by {them}",
            "quarrelsome" when first.All((vote) => vote.Memory.Kind == "saw_row") => $"{who} saw {them} start a row",
            "quarrelsome" => $"{who} had words with {them}, or saw it",
            "cold" => $"{who} got the cold shoulder from {them}",
            "flirt" => $"{who} {(first.Count == 1 ? "has" : "have")} been flirted with by {them}",
            "faithless" => $"{who} saw {them} with someone else",
            "jailed" => $"{who} {(first.Count == 1 ? "has" : "have")} not forgotten what {them} did",
            _ => who,
        };
        return Cap(line) + tail;
    }

    static string? After(string text, string mark)
    {
        var at = text.IndexOf(mark, StringComparison.Ordinal);
        return at < 0 ? null : text[(at + mark.Length)..];
    }

    /// <summary>
    /// How a person leans toward someone before knowing them, from what they themselves have seen or
    /// heard of them: about -1 (nothing good) to 1. 0 when they know nothing.
    /// </summary>
    public static double Lean(Agent agent, string otherId)
    {
        double sum = 0;
        foreach (var memory in agent.Memory)
        {
            if (memory.About != otherId || memory.Kind == null || Says(memory) is not { } says) continue;
            var pull = RULES.First((rule) => rule.Id == says).Pull;
            sum += pull / 10 * (memory.Heard != null ? HEARSAY : 1) * Math.Min(1, (memory.Weight ?? 0) / 30);
        }
        return Math.Max(-1, Math.Min(1, sum));
    }

    /// <summary>How much a person's name draws the lane to them, about -12 to 12: who gets asked round, who turns up.</summary>
    public static double Draw(World world, string id)
    {
        double sum = 0;
        foreach (var item in Of(world, id, RULES.Length)) sum += RULES.First((rule) => rule.Id == item.Id).Pull * Math.Min(1.5, item.Strength);
        return Math.Max(-12, Math.Min(12, sum));
    }

    /// <summary>
    /// Two people who hardly know each other have their first real talk: what each had heard of the other
    /// weighs on it, once.
    /// </summary>
    public static void FirstMeeting(World world, Agent me, Agent other)
    {
        var state = world.Life;
        if (state == null || me.Life == null) return;
        var bond = Life.BondOf(world, me.Id, other.Id);
        if (bond != null && bond.Stage != "stranger") return;
        var lean = Lean(me, other.Id);
        if (Math.Abs(lean) < 0.1) return;
        var glances = state.Glances ??= new Hearth.Core.Js.OrderedMap<double>();
        var key = $"met|{me.Id}|{other.Id}";
        if (glances.ContainsKey(key)) return;
        glances[key] = Life.Now(world) + 60 * 1440;
        if (lean > 0) SocialModel.Nudge(world, me.Id, other.Id, ("friendship", Math.Round(lean * 6)), ("trust", Math.Round(lean * 6)), ("respect", Math.Round(lean * 4)));
        else SocialModel.Nudge(world, me.Id, other.Id, ("friendship", Math.Round(lean * 5)), ("trust", Math.Round(lean * 8)), ("respect", Math.Round(lean * 5)));
    }
}
