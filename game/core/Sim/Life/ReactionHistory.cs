using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Saved at the decision, before the response can change either person's memories.</summary>
public sealed class ReactionRecord : JsObject
{
    public string ActorId { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string Kind { get; set; } = "";
    public double At { get; set; }
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
    public string? Line { get; set; }
    public List<string> Causes { get; set; } = new();
    public List<string>? Holders { get; set; }
    public string? CauseHolderId { get; set; }
    public string? Basis { get; set; }
    public string? Note { get; set; }
    public string? Background { get; set; }
    // The observer reads these before the next tick. They never enter a save.
    internal string? RuleInputs;
    internal string? ReasonKind;
    internal int? QuietLine;
    public string? EventSource { get; set; }
    public List<Memory>? Evidence { get; set; }
    public List<string>? MoodLabels { get; set; }
    public string? ResultId { get; set; }
}

public sealed record ThreadEntry(string Id, string Text, double Day, double Minute);
public sealed record MemoryLink(string Id, string HolderId, string? Text, string? Heard, bool TellerMissing,
    MemoryLink? From, ThreadEntry? Journal, bool Missing)
{
    public string? HolderName { get; init; }
    public string Sign { get; init; } = "";
    public double Weight { get; init; }
    public double? Day { get; init; }
    public double? Minute { get; init; }
    public string? Place { get; init; }
}
public sealed record ReactionThread(string ActorId, string TargetId, string Kind, double At, double X, double Z,
    double Story, string? Line, IReadOnlyList<MemoryLink> Causes, ThreadEntry? Journal)
{
    public string Basis { get; init; } = "none";
    public string Note { get; init; } = "";
    public string? Background { get; init; }
    public string Title(string actor, string target) => Kind switch
    {
        "second_chance" => $"Why {actor} and {target} are taking more time",
        "feud" when Line?.Contains("still rivals", StringComparison.Ordinal) == true => $"Why {actor} and {target} are getting along better",
        "feud" => $"Why {actor} and {target} fell out",
        "peace" => $"Why {actor} and {target} made peace",
        "triangle" => $"Why {actor} told {target} how they felt",
        "refuse" => $"Why {actor} said no to {target}",
        "away" => $"Why {actor} looked away from {target}",
        "door" => $"Why {actor} turned {target} away",
        "argue" => $"Why {actor} and {target} argued",
        "rift" => $"Why {actor} needed space from {target}",
        "jealous" => $"Why {actor} felt jealous",
        "reconcile" => $"Why {actor} and {target} tried again",
        _ => $"Why {actor} and {target} broke up"
    };

    internal static string Account(string holder, string text)
    {
        // The same person can appear twice in a single recollection.
        if (text.StartsWith("Let ", StringComparison.Ordinal) && text.EndsWith(" know", StringComparison.Ordinal))
            return $"{holder} shared feelings with {text[4..^5]}";
        if (text.StartsWith("Talk to ", StringComparison.Ordinal)) return $"{holder} talked to {text[8..]}";
        text = text.Replace("gave me something I had wanted for years", $"gave {holder} a long-awaited gift", StringComparison.Ordinal)
            .Replace("saw I was down and stayed with me", $"stayed to comfort {holder}", StringComparison.Ordinal)
            .Replace("I have ", $"{holder} has ", StringComparison.Ordinal);
        return System.Text.RegularExpressions.Regex.Replace(text, @"\b(I|me|my)\b",
            match => match.Value == "my" ? holder + "’s" : holder);
    }

    public IEnumerable<string> Reasons(Func<string, string> name)
    {
        if (Causes.Count == 0)
        {
            if (Note.Length > 0) yield return Note;
            if (Background != null) yield return Background;
            yield break;
        }
        if (Basis == "mood" && Note.Length > 0) yield return Note;
        yield return Heading;
        foreach (var cause in Causes.Take(2))
            for (var m = cause; m != null; m = m.From)
            {
                var holder = m.HolderName ?? name(m.HolderId);
                yield return m.Day == null ? $"{holder} · Memory faded" :
                    FormattableString.Invariant($"{holder} · Day {m.Day:0} · {Account(holder, m.Text ?? "Memory faded")}");
            }
        if (Causes.Count > 2) yield return Causes.Count == 3 ? "And one other memory." : $"And {Causes.Count - 2} other memories.";
    }
    public string Heading { get; init; } = "No single reason";
    public IReadOnlyList<string> MoodLabels { get; init; } = Array.Empty<string>();
}
public sealed record RememberedLines(string? Good, string? Bad);

public static class ReactionHistory
{
    internal static void Repair(LifeState state)
    {
        if (state.RecentReactions is not { } records) return;
        records.RemoveAll(r => r == null || string.IsNullOrEmpty(r.ActorId) || string.IsNullOrEmpty(r.TargetId) ||
            string.IsNullOrEmpty(r.Kind) || !double.IsFinite(r.At));
        if (records.Count > 64) records.RemoveRange(0, records.Count - 64);
        foreach (var r in records)
        {
            if (!double.IsFinite(r.X)) r.X = 0;
            if (!double.IsFinite(r.Z)) r.Z = 0;
            if (!double.IsFinite(r.Story)) r.Story = 0;
            r.Causes = (r.Causes ?? new()).Where(id => !string.IsNullOrEmpty(id)).Take(12).ToList();
            if (r.Holders != null && r.Holders.Count != r.Causes.Count) r.Holders = null;
            r.MoodLabels = r.MoodLabels?.Where(x => !string.IsNullOrWhiteSpace(x)).Take(12).ToList();
            r.Evidence = r.Evidence?.Where(m => m != null && !string.IsNullOrEmpty(m.Id) && !string.IsNullOrWhiteSpace(m.Text)
                && double.IsFinite(m.Day) && double.IsFinite(m.Minute) && double.IsFinite(m.Weight ?? 0)
                && double.IsFinite(m.Slant ?? 0)).Take(96).ToList();
        }
    }

    internal static double Strength(Memory m) => Math.Abs(Force(m));
    static double Force(Memory m) => (m.Slant ?? 0) * (m.Weight ?? 0) * (m.Heard == null ? 1 : 0.5);

    public static RememberedLines Strongest(Agent actor, string target)
    {
        double best = 0, worst = 0;
        string? good = null, bad = null;
        foreach (var memory in actor.Memory)
        {
            if (memory.Kind == null || memory.About != target) continue;
            var force = Force(memory);
            if (force > best) { best = force; good = memory.Text; }
            if (force < worst) { worst = force; bad = memory.Text; }
        }
        return new(good, bad);
    }

    internal static ReactionRecord? Record(World world, Agent actor, Agent target, string kind, int sign = 0,
        string? line = null, Memory? trigger = null, bool fromMood = false, Agent? holder = null, IEnumerable<Memory>? triggers = null, bool busy = false)
    {
        if (world.LifeOff || world.Life == null) return null;
        var records = world.Life.RecentReactions ??= new();
        var record = new ReactionRecord { ActorId = actor.Id, TargetId = target.Id, Kind = kind,
            At = Life.Now(world), X = actor.X, Z = actor.Z, Story = actor.Story ?? 0, Line = line, CauseHolderId = holder?.Id };
        if (triggers != null)
            record.Causes.AddRange(triggers.Where(m => m.Id != null).OrderByDescending(m => Math.Abs(Force(m))).Select(m => m.Id!));
        else if (trigger?.Id is string id) record.Causes.Add(id);
        if (fromMood && actor.Life is { } mood)
            record.MoodLabels = mood.Shown.Where(m => m.Source != "memory" && m.Value < 0 && !Secrets.Is(actor, m))
                .OrderBy(m => m.Value).Select(m => m.Label).ToList();
        if (record.Causes.Count > 12) record.Causes.RemoveRange(12, record.Causes.Count - 12);
        foreach (var key in record.Causes)
        {
            var owner = holder ?? actor;
            var next = key;
            for (var depth = 0; depth < 8; depth++)
            {
                var m = owner?.Memory.FirstOrDefault(m => m.Id == next) ?? (depth == 0 && trigger?.Id == next ? trigger : null);
                if (m == null) break;
                (record.Evidence ??= new()).Add(new Memory { Id = next, Text = m.Text, Heard = m.Heard,
                    From = m.From, Kind = m.Kind, About = m.About, Weight = m.Weight, Slant = m.Slant,
                    Day = m.Day, Minute = m.Minute, Place = m.Place });
                if (m.Heard == null || m.From == null) break;
                owner = world.Agents.FirstOrDefault(a => a.Id == m.Heard);
                next = m.From;
            }
        }
        (record.Basis, record.Note) = kind == "door" ? ("house", "This household did not welcome the visit.") :
            busy ? ("busy", line) : fromMood ? ("mood", record.MoodLabels is { Count: > 0 } labels ? string.Join(" · ", labels) : line) :
            sign != 0 && record.Causes.Count == 0 ? ("accumulated", line ?? "Their feelings have built up over time.") :
            record.Causes.Count > 0 ? ("direct", "") : ("none", line ?? "No specific memory was involved.");
        if (fromMood && actor.Life?.Feeling is { } feeling)
            record.Note = $"{Life.First(actor)} felt {feeling.Name}.";
        if (kind == "argue") record.EventSource = $"row/{actor.Id}/{target.Id}/{Hearth.Core.Js.JsNumber.Format(record.At)}";
        if (kind is "peace" or "feud" or "rift" or "second_chance" or "reconcile" or "triangle" or "jealous")
            record.EventSource = $"{kind}/{actor.Id}/{target.Id}/{Hearth.Core.Js.JsNumber.Format(record.At)}";
        BondLedger.Gesture(world, actor, target, record);
        records.Add(record);
        if (records.Count > 64) records.RemoveRange(0, records.Count - 64);
        return record;
    }

    internal static void Result(World world, Agent actor, Agent target, string kind, Memory memory)
    {
        if (world.Life?.RecentReactions?.LastOrDefault() is { } r && r.ActorId == actor.Id &&
            r.TargetId == target.Id && r.Kind == kind && r.At == Life.Now(world)) r.ResultId = memory.Id;
    }

    sealed class Cache
    {
        public JournalState? Journal;
        public long Revision = -1;
        public readonly Dictionary<string, ThreadEntry> Entries = new();
        public readonly Dictionary<string, ReactionThread[]> Views = new();
        public ReactionThread?[] Threads = Array.Empty<ReactionThread?>();
        public ReactionRecord? Last;
        public int MemoryVersion;
    }

    static readonly ConditionalWeakTable<World, Cache> Caches = new();

    static Cache Index(World world)
    {
        var cache = Caches.GetOrCreateValue(world);
        var journal = world.Life?.Journal;
        if (cache.Journal == journal && cache.Revision == (journal?.Revision ?? -1)) return cache;
        cache.Journal = journal;
        cache.Revision = journal?.Revision ?? -1;
        cache.Views.Clear();
        Array.Clear(cache.Threads);
        cache.Entries.Clear();
        if (journal != null)
            foreach (var e in journal.Today.Concat(journal.Days.SelectMany(d => d.Lines)).Concat(journal.Weeks.SelectMany(w => w.Lines)))
                if (e.Source != null) cache.Entries.TryAdd(e.Source, new(e.Id, e.Text, e.Day, e.Minute));
        return cache;
    }

    public static ReactionThread Explain(World world, ReactionRecord reaction)
    {
        var index = Index(world);
        ThreadEntry? Entry(string? id) => id != null && index.Entries.TryGetValue(id, out var entry) ? entry : null;

        var links = reaction.Causes.Count == 0 ? Array.Empty<MemoryLink>() : Links(world, reaction, index);
        var labels = reaction.MoodLabels?.ToArray() ?? Array.Empty<string>();
        var factors = links.Length;
        return new(reaction.ActorId, reaction.TargetId, reaction.Kind, reaction.At, reaction.X, reaction.Z,
            reaction.Story, reaction.Line, links, Entry(reaction.ResultId) ?? Entry(reaction.EventSource) ??
                (reaction.Kind == "hurt" ? links.FirstOrDefault()?.Journal : null))
        {
            Background = reaction.Background,
            Basis = reaction.Basis ?? "none", Note = reaction.Note ?? "", MoodLabels = labels,
            Heading = factors == 0 ? "No single reason" :
                factors > 1 || reaction.Basis == "accumulated" ? "Partly because" : "Because"
        };
    }

    static MemoryLink[] Links(World world, ReactionRecord reaction, Cache index)
    {
        MemoryLink Link(string holder, string id, int depth)
        {
            var live = world.Agents.FirstOrDefault(a => a.Id == holder)?.Memory.FirstOrDefault(m => m.Id == id);
            var m = reaction.Evidence?.FirstOrDefault(m => m.Id == id) ?? live;
            var teller = m?.Heard;
            var from = teller != null && m?.From != null && depth < 8 ? Link(teller, m.From, depth + 1) : null;
            return new(id, holder, m?.Text, teller, teller != null && !world.Agents.Any(a => a.Id == teller),
                from, index.Entries.GetValueOrDefault(id), live == null || (m?.Kind == "heard" && (teller == null || from == null)))
            {
                HolderName = Life.Find(world, holder) is { } resident ? SocialStories.StoryName(world, resident) : Life.NameOf(world, holder),
                Sign = m?.Slant > 0 ? "+" : m?.Slant < 0 ? "−" : "",
                Weight = m?.Weight ?? 0, Day = m?.Day, Minute = m?.Minute, Place = m?.Place
            };
        }
        // (What is on somebody's conscience is no reason that anybody else is given.)
        bool Told(string holder, string id) => !Secrets.From(world, holder, reaction.Evidence?.FirstOrDefault(m => m.Id == id) ?? world.Agents.FirstOrDefault(a => a.Id == holder)?.Memory.FirstOrDefault(m => m.Id == id));
        return reaction.Causes.Select((id, i) => (Holder: reaction.Holders?.ElementAtOrDefault(i) ?? reaction.CauseHolderId ?? reaction.ActorId, Id: id)).Where(row => Told(row.Holder, row.Id)).Select(row => Link(row.Holder, row.Id, 1)).ToArray();
    }

    public static IReadOnlyList<ReactionThread> Recent(World world, string person)
    {
        if (world.LifeOff || world.Life?.RecentReactions is not { Count: > 0 } records) return Array.Empty<ReactionThread>();
        var cache = Index(world);
        // Memory eviction need not change the journal. Include the surviving ids in the revision.
        var version = new HashCode();
        version.Add(records.Count);
        version.Add(records[0]);
        foreach (var a in world.Agents)
        {
            version.Add(a.Id);
            foreach (var m in a.Memory) { version.Add(m.Id); version.Add(m.Text); version.Add(m.From); version.Add(m.Heard); }
        }
        var stamp = version.ToHashCode();
        if (cache.Last != records[^1] || cache.MemoryVersion != stamp)
        {
            cache.Views.Clear();
            Array.Clear(cache.Threads);
            if (cache.Threads.Length < records.Count) cache.Threads = new ReactionThread?[records.Count];
            cache.Last = records[^1];
            cache.MemoryVersion = stamp;
        }
        if (!cache.Views.TryGetValue(person, out var view))
        {
            int count = 0;
            foreach (var r in records) if (r.ActorId == person || r.TargetId == person) count++;
            view = count == 0 ? Array.Empty<ReactionThread>() : new ReactionThread[count];
            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (r.ActorId == person || r.TargetId == person)
                    view[--count] = cache.Threads[i] ??= Explain(world, r);
            }
            cache.Views[person] = view;
        }
        return view;
    }
}
