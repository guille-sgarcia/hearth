using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// What the lane's stories add to a save, all of it optional: a world without it gets it on the director's first tick.

/// <summary>Something that has come up, waiting for the player to say what somebody of their household does about it.</summary>
public sealed class StoryAsk : JsObject
{
    public string Id { get; set; } = "";
    /// <summary>Which situation (<see cref="Situations"/>).</summary>
    public string Kind { get; set; } = "";
    /// <summary>Whose it is to answer, who it is with, and a third where there is one.</summary>
    public string Me { get; set; } = "";
    public string? Other { get; set; }
    public string? Third { get; set; }
    /// <summary>The thing it is about, in words or as an id: "reading glasses".</summary>
    public string? What { get; set; }
    /// <summary>The very thing it came of, so that it can be asked after again: a memory's id, a promise's hour, a broken piece.</summary>
    public string? Ref { get; set; }
    public double Since { get; set; }
    /// <summary>The sim minute after which they do what they would have done by themselves.</summary>
    public double Until { get; set; }
    /// <summary>Since when another household is the one being played (null: this one is).</summary>
    public double? Left { get; set; }
}

/// <summary>What an answer has set going, to be told when its day comes.</summary>
public sealed class StoryLater : JsObject
{
    public string Id { get; set; } = "";
    /// <summary>A situation's id, or "work:" and a moment's.</summary>
    public string Kind { get; set; } = "";
    public string Answer { get; set; } = "";
    public string Me { get; set; } = "";
    public string? Other { get; set; }
    public string? Third { get; set; }
    public string? What { get; set; }
    public string? Ref { get; set; }
    /// <summary>How the first of it went, where it could go two ways: what comes of it follows that. Null: it could not, or an older save.</summary>
    public bool? Well { get; set; }
    public double Since { get; set; }
    public double Due { get; set; }
}

/// <summary>A situation that has been: what was done about it, and how it turned out once that is known.</summary>
public sealed class StoryPast : JsObject
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Me { get; set; } = "";
    public string? Other { get; set; }
    public string? Third { get; set; }
    public string Answer { get; set; } = "";
    public double Day { get; set; }
    /// <summary>The sim minute it came up. Null on older saves, which had the day alone.</summary>
    public double? At { get; set; }
    /// <summary>What was done, in a sentence, and what came of it (null: nothing yet, or nothing at all).</summary>
    public string Line { get; set; } = "";
    public string? Came { get; set; }
    /// <summary>What they set out to do about it: done, not done, or (null) nothing to go and do, or not yet.</summary>
    public bool? Done { get; set; }
}

/// <summary>How a long goal ended, well or badly: what the lane says of it long after.</summary>
public sealed class StoryEnding : JsObject
{
    public string Who { get; set; } = "";
    /// <summary>Their name then: they may be gone by the time it is told again.</summary>
    public string Name { get; set; } = "";
    /// <summary>The goal ("cook", "love:ren").</summary>
    public string Key { get; set; } = "";
    /// <summary>What is told: "how Mira came to cook for the whole lane".</summary>
    public string Text { get; set; } = "";
    public bool Good { get; set; } = true;
    public double Day { get; set; }
    /// <summary>The last day somebody brought it up.</summary>
    public double? Told { get; set; }
}

public sealed class StoryState : JsObject
{
    public List<StoryAsk> Open { get; set; } = new();
    public List<StoryLater> Later { get; set; } = new();
    /// <summary>What people have set out to do about it, and have not done yet.</summary>
    public List<StoryErrand> Errands { get; set; } = new();
    /// <summary>Oldest first, <see cref="Director.KEEP"/> at most.</summary>
    public List<StoryPast> Past { get; set; } = new();
    public List<StoryEnding> Endings { get; set; } = new();
    /// <summary>The sim minute before which nothing new comes up. 0: not set yet.</summary>
    public double NextAt { get; set; }
    /// <summary>The same for the played household, which has a clock of its own.</summary>
    public double NextOwn { get; set; }
    public double NextId { get; set; } = 1;
    /// <summary>Household → the last sim minute somebody from outside was at their house, or came to something of theirs (optional: older saves have none).</summary>
    public Dictionary<string, double>? Round { get; set; }
}

/// <summary>Reading the stories from a save: what is broken, or about somebody gone, is dropped.</summary>
public static class StorySave
{
    static double Finite(double value, double fallback) => double.IsFinite(value) ? value : fallback;

    static bool Numbered(string? id) => id is { Length: > 1 } && id[0] == 's' && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;

    public static void Clean(World world, LifeState life)
    {
        if (life.Story is not { } state) return;
        var ids = new HashSet<string>(world.Agents.Select((agent) => agent.Id));
        // (Somebody who has died or left is still in the tree: the director says how it stands, and lets it go.)
        bool Here(string? id) => id != null && (ids.Contains(id) || Family.PersonOf(life.Family, id) != null);
        bool Whole(string? me, string? other, string? third) => Here(me) && (other == null || Here(other)) && (third == null || Here(third));
        state.Open = (state.Open ?? new()).Where((ask) => ask != null && !string.IsNullOrEmpty(ask.Id) && Situations.Def(ask.Kind) != null && Situations.Complete(ask.Kind, ask.Other, ask.Third) && Whole(ask.Me, ask.Other, ask.Third) && double.IsFinite(ask.Until) && double.IsFinite(ask.Since)).Take(Director.KEPT_OPEN).ToList();
        state.Later = (state.Later ?? new()).Where((row) => row != null && !string.IsNullOrEmpty(row.Id) && Director.Known(row.Kind, row.Answer) && (row.Kind.StartsWith("work:", StringComparison.Ordinal) || Situations.Complete(row.Kind, row.Other, row.Third, row.Answer)) && Whole(row.Me, row.Other, row.Third) && double.IsFinite(row.Due)).ToList();
        foreach (var row in state.Later) row.Since = Finite(row.Since, 0);
        // (Bought and not given, however the row is damaged: paid back once, and never more than such a thing costs. A row without a number of its own is
        // nothing, and two rows of one purchase, by its number or by when who answered what, are one.)
        var all = (state.Errands ?? new()).Where((row) => row != null && Numbered(row.Id)).ToList();
        foreach (var row in all)
        {
            var price = Situations.Def(row.Kind)?.Answers.FirstOrDefault((answer) => answer.Goes == row.Key)?.Price ?? 0;
            if (row.Paid is not { } marks || !(marks > 0) || price <= 0) (row.Paid, row.PaidBy) = (null, null);
            else row.Paid = Math.Min(marks, price);
        }
        state.Errands = all.Where((row) => row != null && !string.IsNullOrEmpty(row.Id) && Situations.Def(row.Kind)?.Doing(row.Key) != null && Situations.Complete(row.Kind, row.Other, row.Third, row.Key) && Whole(row.Me, row.Other, row.Third) && row.Who is { Count: > 0 } && row.Who.All(Here) && row.At != null
            && new[] { row.X, row.Z, row.Minutes, row.From, row.Until, row.Met ?? 0, row.Sent ?? 0, row.Held ?? 0 }.All(double.IsFinite)).OrderByDescending((row) => row.Paid ?? 0).DistinctBy((row) => (row.Id, row.Key)).DistinctBy((row) => (row.Kind, row.Key, row.Me, row.Since)).OrderBy((row) => all.IndexOf(row)).ToList();
        foreach (var lost in all.Where((row) => row.Paid != null && state.Errands.All((kept) => kept.Id != row.Id && (kept.Kind, kept.Key, kept.Me, kept.Since) != (row.Kind, row.Key, row.Me, row.Since))).DistinctBy((row) => row.Id).DistinctBy((row) => (row.Kind, row.Key, row.Me, row.Since)).ToList()) Errands.Settle(world, lost);
        foreach (var row in state.Errands) (row.Since, row.Label, row.Act, row.Tone) = (Finite(row.Since, 0), row.Label ?? "", row.Act ?? "talk", row.Tone ?? "chat");
        state.Past = (state.Past ?? new()).Where((row) => row != null && !string.IsNullOrEmpty(row.Kind) && double.IsFinite(row.Day)).TakeLast(Director.KEEP).ToList();
        foreach (var row in state.Past) if (row.At is double at && !double.IsFinite(at)) row.At = null;
        foreach (var row in state.Past) (row.Id, row.Me, row.Answer, row.Line) = (row.Id ?? "", row.Me ?? "", row.Answer ?? "", row.Line ?? "");
        state.Endings = (state.Endings ?? new()).Where((row) => row != null && !string.IsNullOrEmpty(row.Text) && double.IsFinite(row.Day)).TakeLast(Endings.KEEP).ToList();
        foreach (var row in state.Endings)
        {
            (row.Who, row.Name, row.Key) = (row.Who ?? "", string.IsNullOrEmpty(row.Name) ? "Somebody" : row.Name, row.Key ?? "");
            if (row.Told is double told && !double.IsFinite(told)) row.Told = null;
        }
        state.Round = state.Round?.Where((row) => double.IsFinite(row.Value) && world.Households.Any((home) => home.Id == row.Key)).ToDictionary((row) => row.Key, (row) => row.Value);
        if (state.Round?.Count == 0) state.Round = null;
        (state.NextAt, state.NextOwn) = (Finite(state.NextAt, 0), Finite(state.NextOwn, 0));
        var highest = state.Open.Select((ask) => ask.Id).Concat(state.Later.Select((row) => row.Id)).Concat(state.Errands.Select((row) => row.Id)).Concat(state.Past.Select((row) => row.Id))
            .Select((id) => id.StartsWith('s') && double.TryParse(id[1..], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        state.NextId = Math.Max(highest + 1, Math.Floor(Finite(state.NextId, 1)));
    }
}
