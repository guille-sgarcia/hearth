using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Hud.Glass;

/// <summary>The kit's rules that need no engine (tests: game/tests/Hud/KitRulesTests.cs).</summary>
public static class KitRules
{
    /// <summary>The needs in the order they always stand in.</summary>
    static readonly string[] ORDER = { "hunger", "energy", "fun", "hygiene", "social", "comfort", "purpose" };

    /// <summary>A need is low under 25, and stays low until it is back at 30, so it does not flicker.</summary>
    public static bool IsLow(double value, bool was) => value < (was ? 30 : 25);

    /// <summary>Under 40 it is no longer well, long before it is low; well again from 44.</summary>
    public static bool IsMiddling(double value, bool was) => value < (was ? 44 : 40);

    /// <summary>The hint of a need: "Hunger 55 · press to eat"; what they are at (<c>HudState.Bound</c>) comes first: "eats after work".</summary>
    public static string NeedTip(string id, string label, double value, string bound, string seen)
    {
        var (ask, does) = id switch
        {
            "hunger" => ("eat", "eats"), "energy" => ("rest", "rests"), "fun" => ("have some fun", "has some fun"), "hygiene" => ("wash", "washes"),
            "social" => ("find company", "finds company"), "comfort" => ("get comfortable", "gets comfortable"), "purpose" => ("do something useful", "does something useful"), _ => ("", ""),
        };
        var said = $"{label} {value:0}";
        if (ask.Length == 0 || value >= 92) return said;
        if (seen == "now") return $"{said} · seeing to it now";
        if (seen == "listed") return $"{said} · {(After(bound) is { Length: > 0 } then ? $"{does} {then}" : "on the list")}";
        return bound.Length > 0 ? $"{said} · {does} {After(bound)}" : $"{said} · press to {ask}";
    }

    /// <summary>What a pill over the way to mend a low need says: "Tired · go to bed". <paramref name="verb"/> is the thing's own offer, or that there is none.</summary>
    public static string Plea(string id, string verb, bool missing)
    {
        var feels = id switch { "hunger" => "Hungry", "energy" => "Tired", "fun" => "Bored", "hygiene" => "Grubby", "social" => "Lonely", "comfort" => "Uncomfortable", "purpose" => "Restless", _ => "Low" };
        var does = verb.Length > 1 ? char.ToLowerInvariant(verb[0]) + verb[1..] : verb;
        if (!missing && id == "energy" && verb == "Sleep") does = "go to bed";
        if (!missing && id == "hunger" && verb == "Eat") does = "eat something";
        return $"{feels} · {does}";
    }

    static string After(string bound) => bound switch { "work" => "after work", "school" => "after school", "event" => "when this is over", "this" => "after this", _ => "" };

    /// <summary>The second, explicit choice where a need is critical: "Leave work and eat now".</summary>
    public static string LeaveNow(string id, string bound)
    {
        var now = id switch { "hunger" => "eat", "energy" => "rest", "fun" => "have some fun", "hygiene" => "wash", "social" => "find company", "comfort" => "get comfortable", _ => "see to it" };
        return $"{(bound == "this" ? "Drop this" : bound == "event" ? "Leave here" : $"Leave {bound}")} and {now} now";
    }

    /// <summary>
    /// Which needs stand under the name: the four lowest, in their usual order. One that is there gives way only to one lower by
    /// more than five, so the row does not shuffle as they drain.
    /// </summary>
    public static List<string> Row(IReadOnlyList<(string Id, double Value)> needs, IReadOnlyCollection<string> before, int most = 4)
    {
        return needs.OrderBy((n) => n.Value - (before.Contains(n.Id) ? 5 : 0)).ThenBy((n) => Place(n.Id)).Take(most)
            .OrderBy((n) => Place(n.Id)).Select((n) => n.Id).ToList();
    }

    /// <summary>What stands after someone's name when the pointer is on them: "brother · eating". Kin before friendship; idle says nothing.</summary>
    public static string About(string kin, string stage, string doing)
    {
        static string Low(string word) => word.Length > 1 && char.IsLower(word[1]) ? char.ToLowerInvariant(word[0]) + word[1..] : word;
        var bond = kin.Length > 0 ? kin : stage.Length > 0 ? Low(stage) : "not met yet";
        return doing.Length == 0 || doing == "Free" ? bond : $"{bond} · {Low(Now(doing))}";
    }

    /// <summary>What stands under a name over their ring: "Your brother · talking with you".</summary>
    public static string Beside(string kin, string stage, string doing, bool withYou)
    {
        static string Low(string word) => word.Length > 1 ? char.ToLowerInvariant(word[0]) + word[1..] : word;
        var bond = kin.Length > 0 ? $"Your {Low(kin)}" : stage;
        var at = doing.Length == 0 || doing == "Free" ? "" : withYou && doing is ("Chat" or "Talk") ? "talking with you" : Low(Now(doing)) + (withYou ? " with you" : "");
        return at.Length == 0 ? bond : bond.Length == 0 ? at[..1].ToUpperInvariant() + at[1..] : $"{bond} · {at}";
    }

    static readonly HashSet<string> Deeds = new("Admire Chat Cook Dance Dry Eat Get Grab Listen Prepare Read Shake Use Wash Watch Water Sleep Nap Sit Rest Talk Play Walk Ride Study Exercise Look Take".Split(' '));

    /// <summary>What someone is at now, from what the list calls it: "Eat" is "Eating", "Get a snack" "Getting a snack". What is no such deed stays.</summary>
    public static string Now(string doing)
    {
        var word = doing.Split(' ')[0];
        if (!Deeds.Contains(word)) return doing;
        var stem = word.EndsWith('e') ? word[..^1] : word is "Chat" or "Get" or "Grab" or "Nap" or "Sit" ? word + word[^1] : word;
        return stem + "ing" + doing[word.Length..];
    }

    /// <summary>What someone has on, from the outfit's name: "Everyday clothes", "Sleepwear", "Swimwear".</summary>
    public static string Wearing(string outfit) => outfit switch
    {
        "Sleepwear" => outfit,
        "Swim" => "Swimwear",
        "Going out" => "Clothes for going out",
        _ => $"{outfit} clothes",
    };

    /// <summary>
    /// Where the keyboard goes when a panel was made anew: to the part that says what the one it was on said, the nearest if there are several;
    /// else to what stands in its place now, or the last there is; -1 with none.
    /// </summary>
    public static int StillThere(IReadOnlyList<string> parts, string said, int place)
    {
        var best = -1;
        for (var i = 0; i < parts.Count; i++)
            if (parts[i] == said && (best < 0 || Math.Abs(i - place) < Math.Abs(best - place))) best = i;
        return best >= 0 ? best : Math.Min(Math.Max(place, 0), parts.Count - 1);
    }

    /// <summary>
    /// Whether a list that folds to its heading must do so for someone who can be clicked at these heights on the screen: open, it lies over
    /// all of them; folded, at least one is free.
    /// </summary>
    public static bool InTheWay(IEnumerable<float> heights, float headingEnd, float end)
    {
        var folding = false;
        foreach (var y in heights)
        {
            if (y > end) return false;
            folding |= y > headingEnd;
        }
        return folding;
    }

    static int Place(string id) => Array.IndexOf(ORDER, id) is >= 0 and var at ? at : ORDER.Length;

    /// <summary>"Work at 08:00, leave by 07:08" as a title and a line under it; once that minute is past, that they are late.</summary>
    public static (string Title, string Words) Work(string line, double minute)
    {
        var parts = line.Split(", leave by ", 2);
        if (parts.Length < 2) return (line, "");
        var by = parts[1].Split(':');
        return by.Length == 2 && int.TryParse(by[0], out var hour) && int.TryParse(by[1], out var past) && minute >= hour * 60 + past + 1
            ? ("Late for work: leave now", parts[0].Replace("Work at", "It starts at"))
            : (parts[0], $"Leave by {parts[1]}");
    }
}
