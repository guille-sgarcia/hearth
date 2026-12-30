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
    public string? CauseHolderId { get; set; }
    public string? Basis { get; set; }
    public string? Note { get; set; }
    public string? EventSource { get; set; }
    public List<Memory>? Evidence { get; set; }
    public List<string>? MoodLabels { get; set; }
    public string? ResultId { get; set; }
}

public sealed record ThreadEntry(string Id, string Text, double Day, double Minute);
public sealed record MemoryLink(string Id, string HolderId, string? Text, string? Heard, bool TellerMissing,
    MemoryLink? From, ThreadEntry? Journal, bool Missing)
{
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
            r.MoodLabels = r.MoodLabels?.Where(x => !string.IsNullOrWhiteSpace(x)).Take(12).ToList();
            r.Evidence = r.Evidence?.Where(m => m != null && !string.IsNullOrEmpty(m.Id) && !string.IsNullOrWhiteSpace(m.Text)
                && double.IsFinite(m.Day) && double.IsFinite(m.Minute) && double.IsFinite(m.Weight ?? 0)
                && double.IsFinite(m.Slant ?? 0)).Take(36).ToList();
        }
    }

    static double Force(Memory m) => (m.Slant ?? 0) * (m.Weight ?? 0) * (m.Heard == null ? 1 : 0.5);

    static IEnumerable<Memory> Ranked(Agent actor, string target, int sign) =>
        actor.Memory.Where(m => m.Kind != null && m.About == target && Force(m) * sign > 0)
            .OrderByDescending(m => Force(m) * sign);

    public static RememberedLines Strongest(Agent actor, string target) =>
        new(Ranked(actor, target, 1).FirstOrDefault()?.Text, Ranked(actor, target, -1).FirstOrDefault()?.Text);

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
            record.MoodLabels = mood.Shown.Where(m => m.Source != "memory" && m.Value < 0)
                .OrderBy(m => m.Value).Select(m => m.Label).ToList();
        if (record.Causes.Count > 12) record.Causes.RemoveRange(12, record.Causes.Count - 12);
        foreach (var key in record.Causes)
        {
            var owner = holder ?? actor;
            var next = key;
            for (var depth = 0; depth < 3; depth++)
            {
                var m = owner?.Memory.FirstOrDefault(m => m.Id == next);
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
        if (kind == "argue") record.EventSource = $"row/{actor.Id}/{target.Id}/{Hearth.Core.Js.JsNumber.Format(record.At)}";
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

        MemoryLink Link(string holder, string id, HashSet<string> seen, Memory? snapshot = null)
        {
            var live = seen.Add(id) && seen.Count <= 3 ? world.Agents.FirstOrDefault(a => a.Id == holder)?.Memory.FirstOrDefault(m => m.Id == id) : null;
            var m = snapshot ?? live;
            var teller = m?.Heard;
            var from = teller != null && m?.From != null && seen.Count < 3 && !seen.Contains(m.From) ? Link(teller, m.From, seen, reaction.Evidence?.FirstOrDefault(e => e.Id == m.From)) : null;
            return new(id, holder, m?.Text, teller, teller != null && !world.Agents.Any(a => a.Id == teller),
                from, Entry(id), live == null || (m?.Kind == "heard" && (teller == null || from == null)))
            {
                Sign = m?.Slant > 0 ? "+" : m?.Slant < 0 ? "−" : "",
                Weight = m?.Weight ?? 0, Day = m?.Day, Minute = m?.Minute, Place = m?.Place
            };
        }

        var links = reaction.Causes.Count == 0 ? Array.Empty<MemoryLink>() : reaction.Causes.Select(id => Link(reaction.CauseHolderId ?? reaction.ActorId, id, new(),
            reaction.Evidence?.FirstOrDefault(m => m.Id == id))).ToArray();
        var labels = reaction.MoodLabels?.ToArray() ?? Array.Empty<string>();
        var factors = links.Length;
        return new(reaction.ActorId, reaction.TargetId, reaction.Kind, reaction.At, reaction.X, reaction.Z,
            reaction.Story, reaction.Line, links, Entry(reaction.ResultId ?? reaction.EventSource) ??
                (reaction.Kind == "hurt" ? links.FirstOrDefault()?.Journal : null))
        {
            Basis = reaction.Basis ?? "none", Note = reaction.Note ?? "", MoodLabels = labels,
            Heading = factors == 0 ? "No single reason" :
                factors > 1 || reaction.Basis == "accumulated" ? "Partly because" : "Because"
        };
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
            cache.Last = records[^1];
            cache.MemoryVersion = stamp;
        }
        if (!cache.Views.TryGetValue(person, out var view))
            cache.Views[person] = view = records.AsEnumerable().Reverse().Where(r => r.ActorId == person || r.TargetId == person)
                .Select(r => Explain(world, r)).ToArray();
        return view;
    }
}
