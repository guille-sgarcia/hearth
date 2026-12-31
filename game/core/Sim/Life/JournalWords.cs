using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The journal's words: how a person's own memory ("Soren turned me away") reads as an event someone
/// else would write down ("Soren turned Maren away."), and what led to a falling-out.
/// </summary>
public static partial class Journal
{
    static bool Has(string text, string part) => text.Contains(part, StringComparison.Ordinal);

    /// <summary>A person has just made a memory of their own: if it is something the day should tell, it is written down.</summary>
    public static void FromMemory(World world, Agent holder, Memory memory)
    {
        if (memory.Kind == null || memory.Heard != null) return;
        var other = memory.About;
        if (other != null && Find(world, other) == null) return;
        var me = Life.First(holder);
        var them = other != null ? Name(world, other) : "";
        var text = memory.Text;
        var (kind, weight, line) = memory.Kind switch
        {
            "gift" when Has(text, " drew me ") => ("gift", 30.0, $"{them} drew {me} a picture"),
            "gift" => ("gift", 36.0, $"{them} brought {me} a gift"),
            "comforted" => ("comfort", 42, $"{them} saw that {me} was down and kept them company"),
            "broken_promise" => ("promise", 46, $"{them} had promised to come by and see {me}, and never did"),
            "kept_promise" => ("kept", 28, $"{them} came by to see {me}, as promised"),
            "apologized" => ("sorry", 46, $"{me} said sorry to {them}"),
            "cooked" when Has(text, " loved my ") => ("cooked", 30, $"{them} loved the {After(text, " loved my ")} {me} cooked"),
            "cooked" when Has(text, " pushed my ") => ("cooked", 32, $"{me} cooked {Before(After(text, " pushed my "), " away")}, and {them} pushed the plate away"),
            "offended" when Has(text, " badmouthed ") => ("offended", 38, $"{them} badmouthed {Before(After(text, " badmouthed "), " to me")} to {me}, who took it badly"),
            "offended" when Has(text, " came on too strong") => ("offended", 40, $"{them} came on too strong with {me}"),
            "offended" => ("offended", 34, $"{text}, and {me} took offence"),
            "turned_away" when Has(text, "pulled away from a kiss") => ("turned_down", 48, $"{me} leaned in for a kiss, and {them} pulled away"),
            "turned_away" when Has(text, "wasn't ready") => ("turned_down", 54, $"{me} asked {them} to take the next step, and {them} wasn't ready"),
            "turned_away" when Has(text, "didn't feel the same") => ("turned_down", 46, $"{me} told {them} how they felt, and {them} didn't feel the same"),
            "turned_away" when Has(text, "didn't ask me in") => ("cold", 24, $"{me} knocked, and {them} didn't ask them in"),
            "turned_away" => ("cold", 26, $"{them} didn't want to talk to {me}"),
            "snubbed" => ("snub", 28, $"{them} looked straight through {me}"),
            "visited" => ("visit", 18, $"{me} called at {After(text, " me in at ")}, and {them} asked them in"),
            "skill" => ("skill", 26, $"{me} got {char.ToLowerInvariant(text.Length > 4 ? text[4] : 'b')}{(text.Length > 5 ? text[5..] : "etter")}"),
            "cried" => ("low", 32, $"{me} had a good cry{Sorrow(world, holder)}"),
            "confided" when holder.Id != other => ("confide", 26, SocialStories.Confided(world, holder, other!, them)),
            "flirt" => ("sweet", 24, $"{me} and {them} had a sweet hour together"),
            "good_talk" when Has(text, "augh") => ("laugh", 14, $"{me} and {them} had a laugh together"),
            "good_talk" => ("talk", 12, $"{me} and {them} had a good talk"),
            "meal" when Has(text, "Shared a meal") => ("ate", 14, $"{me} and {them} shared a meal"),
            _ => ("", 0, ""),
        };
        if (kind.Length == 0) return;
        Note(world, kind, weight, line, other != null ? (kind is "gift" or "comfort" or "promise" or "kept" or "cooked" or "offended" or "cold" or "snub" or "visit" ? new[] { other, holder.Id } : new[] { holder.Id, other }) : new[] { holder.Id }, memory.Id);
    }

    static string After(string text, string mark)
    {
        var at = text.IndexOf(mark, StringComparison.Ordinal);
        return at < 0 ? text : text[(at + mark.Length)..];
    }

    static string Before(string text, string mark)
    {
        var at = text.IndexOf(mark, StringComparison.Ordinal);
        return at < 0 ? text : text[..at];
    }

    /// <summary>
    /// Why two people have come to this: the worst thing either of them still holds against the other
    /// from the last ten days, said as a clause ("after Soren broke a promise to Maren"), and who holds it.
    /// Null when there is nothing to point to.
    /// </summary>
    public static (Agent Holder, string Clause)? Because(World world, Agent a, Agent b, bool pairOnly = false)
    {
        var recorded = world.Life?.RecentReactions?.LastOrDefault(r =>
            (pairOnly ? r.Kind == "feud" : r.Kind is "away" or "argue" or "refuse" or "door" or "breakup") &&
            Life.Now(world) == r.At &&
            ((r.ActorId == a.Id && r.TargetId == b.Id) || (r.ActorId == b.Id && r.TargetId == a.Id)));
        if (recorded != null)
        {
            if (recorded.MoodLabels is { Count: > 0 } || recorded.Causes.Count != 1) return null;
            var holder = (recorded.Holders?.FirstOrDefault() ?? recorded.ActorId) == a.Id ? a : b;
            foreach (var id in recorded.Causes)
                if ((recorded.Basis == "bond" ? recorded.Evidence?.FirstOrDefault(m => m.Id == id) : holder.Memory.FirstOrDefault(m => m.Id == id)) is { } cause &&
                    cause.About != null && Find(world, cause.About) is { } subject &&
                    Clause(world, holder, subject, cause) is { } clause) return (holder, clause);
            return null;
        }
        return null;
    }

    static (Agent Owner, Agent Other, Memory Fact)? Crossing(World w, Agent a, Agent b, double threshold, bool rising)
    {
        var ab = SocialModel.Feelings(w, a.Id, b.Id);
        var ba = SocialModel.Feelings(w, b.Id, a.Id);
        var friendship = (ab.Friendship + ba.Friendship) / 2;
        if ((friendship >= threshold) != rising) return null;
        var sign = rising ? 1 : -1;
        var items = BondLedger.Current(w, ab, sign).Concat(BondLedger.Current(w, ba, sign))
            .Where(c => c.Friendship * sign > 0 && c.Chain[0].Heard == null);
        var cause = BondLedger.Select(items, set =>
        {
            var left = BondLedger.Without(ab, set.Where(c => c.Holder == a.Id));
            var right = BondLedger.Without(ba, set.Where(c => c.Holder == b.Id));
            return ((left.Friendship + right.Friendship) / 2 >= threshold) != rising;
        });
        if (cause is not { Count: 1 } || cause[0].Together != null) return null;
        var fact = cause[0].Chain[0];
        return cause[0].Holder == a.Id ? (a, b, fact) : (b, a, fact);
    }

    internal static string Drifted(World w, Agent a, Agent b) =>
        Crossing(w, a, b, 42, false) is { } c && Clause(w, c.Owner, c.Other, c.Fact) is { } words ? " " + words : "";

    static string? Clause(World world, Agent holder, Agent other, Memory memory)
    {
        var me = Life.First(holder);
        var them = Life.First(other);
        var text = memory.Text;
        return memory.Kind switch
        {
            "insult" => "after an insult",
            "caught_lie" => "after a lie came out",
            "betrayed_secret" => "after a secret was betrayed",
            "argument" when Has(text, "picked a fight") => $"after {them} picked a fight",
            "argument" => "after a row",
            "broken_promise" => $"after {them} broke a promise to {me}",
            "jealous" when text.Contains("told me") => $"after {me} heard about someone else's feelings for {them}",
            "jealous" => $"after {Before(text, " in front of me")}",
            "neglected" => $"after {me} and {them} stopped making time for dates",
            "missed_meeting" => $"after {me} was left waiting",
            "offended" when Has(text, " badmouthed ") => $"after {them} badmouthed {Before(After(text, " badmouthed "), " to me")}",
            "offended" when Has(text, "wouldn't stop") => $"after {them} wouldn't stop complaining",
            "offended" => $"after {text}",
            "turned_away" when Has(text, "kiss") => $"after {them} pulled away from a kiss",
            "turned_away" when Has(text, "wasn't ready") || Has(text, "feel the same") => $"after {them} turned {me} down",
            "turned_away" => $"after {them} turned {me} away",
            "snubbed" => $"after {them} looked straight through {me}",
            "breakup" => "after their breakup",
            "saw_row" => $"after seeing {them} {(Has(text, "Saw " + them) ? "start" : "in")} a row",
            "heard" when memory.Heard != null && Find(world, memory.Heard) is { } teller && teller.Id != other.Id => $"after what {Life.First(teller)} said about {them}",
            _ => null,
        };
    }

    /// <summary>What a person is low about, when it is something someone did: " after Mira turned them away". Read from the mood itself.</summary>
    static string Sorrow(World world, Agent agent)
    {
        var top = agent.Life?.Shown.Where((m) => m.Value < 0 && m.Source is "memory" && !Secrets.Is(agent, m)).OrderBy((m) => m.Value).FirstOrDefault();
        var memory = top != null ? agent.Memory.FirstOrDefault((m) => m.Id == top.Id && m.Repaired != true) : null;
        if (memory?.Kind == "lost_job") return " over the lost job";
        if (memory?.About == null || Find(world, memory.About) is not { } other || Clause(world, agent, other, memory) is not { } clause) return "";
        return " " + clause;
    }

    /// <summary>Only name a recent event that put this pair over the friendship threshold.</summary>
    public static string Thanks(World world, Agent a, Agent b, double threshold = 48)
    {
        if (Crossing(world, a, b, threshold, true) is not { } cause) return "";
        var (me, other, memory) = cause;
        if (Life.Now(world) - (memory.Day * 1440 + memory.Minute) > 2880) return "";
        var (m, o) = (Life.First(me), Life.First(other));
        var clause = memory.Kind switch
        {
            "gift" => $"after {o} brought {m} a gift",
            "comforted" => $"after {o} sat with {m} on a bad day",
            "confided" => "after a heart-to-heart",
            "kept_promise" => $"after {o} kept a promise to {m}",
            "home_admired" => $"after {m} saw {o}'s new rooms",
            "hosted" => $"after {m} came to {After(memory.Text, "Had a good time at ")}",
            "kind" when Has(memory.Text, "apologized") => $"after {o} said sorry",
            "good_talk" when Has(memory.Text, "augh") => "after a good laugh",
            _ => null,
        };
        return clause != null ? " " + clause : "";
    }

    /// <summary>" after Soren broke a promise to Maren", or nothing.</summary>
    public static string Why(World world, Agent a, Agent b) => Because(world, a, b) is { } found ? " " + found.Clause : "";

    /// <summary>A happening is over: who of the household and its neighbours went.</summary>
    public static void Gathering(World world, TownEvent item)
    {
        if (!Life.On(world) || world.Life == null) return;
        var title = Happenings.Named(world, item);
        if (item.Kind is not ("birthday" or "wedding") && item.HostId is { } whose && Find(world, whose) is { } named && !title.StartsWith(Life.First(named) + "'s ", StringComparison.Ordinal) &&
            !title.StartsWith(Life.First(named) + " and ", StringComparison.Ordinal)) title = $"{Life.First(named)}'s {title}";
        var home = Played(world)?.MemberIds ?? new List<string>();
        // The household's own first, then the order they came.
        var guests = item.Came.Where((id) => id != item.HostId && Find(world, id) != null).OrderBy((id) => home.Contains(id) ? 0 : 1).ToList();
        if (item.HostId is { } hostId && Find(world, hostId) is { } host)
        {
            if (guests.Count == 0)
            {
                if ((item.Invited?.Count ?? 0) == 0) return;
                if (item.Kind == "birthday" && item.Came.Count > 0)
                {
                    Note(world, "gathering", 40, $"{title} was a quiet one, at home", new[] { hostId }, null);
                    return;
                }
                // (What the lane says of a host is there to be read; it is not claimed as the reason.)
                var name = Repute.Of(world, hostId).FirstOrDefault((said) => said.Id is "quarrelsome" or "cold" or "unreliable");
                Note(world, "gathering", 62, $"Nobody came to {title}{(name != null ? $"; the lane finds {Life.First(host)} {name.Label.ToLowerInvariant()}" : "")}", new[] { hostId }, null);
                return;
            }
            var names = Names(world, guests);
            Note(world, "gathering", 34 + Math.Min(5, guests.Count) * 4, $"{names} came to {title}", guests.Prepend(hostId).ToList(), null);
            return;
        }
        if (guests.Count == 0) return;
        Note(world, "outing", 24 + Math.Min(5, guests.Count) * 2, $"{Names(world, guests)} went to {title}", guests, null);
    }

    static string Names(World world, List<string> ids)
    {
        var names = ids.Select((id) => Name(world, id)).ToList();
        return And(names.Count > 4 ? names.Take(3).Append($"{names.Count - 3} others").ToList() : names);
    }
}
