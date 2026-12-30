using System;
using System.Collections.Generic;
using System.Linq;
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
    public string? ResultId { get; set; }
}

public sealed record ThreadEntry(string Id, string Text, double Day, double Minute);
public sealed record MemoryLink(string Id, string HolderId, string? Text, string? Heard, bool TellerMissing,
    MemoryLink? From, ThreadEntry? Journal, bool Missing);
public sealed record ReactionThread(string ActorId, string TargetId, string Kind, double At, double X, double Z,
    double Story, string? Line, IReadOnlyList<MemoryLink> Causes, ThreadEntry? Journal);
public sealed record RememberedLines(string? Good, string? Bad);

public static class ReactionHistory
{
    internal static void Repair(LifeState state)
    {
        if (state.RecentReactions is not { } records) return;
        records.RemoveAll(r => r == null || string.IsNullOrEmpty(r.ActorId) || string.IsNullOrEmpty(r.TargetId) ||
            string.IsNullOrEmpty(r.Kind) || !double.IsFinite(r.At));
        if (records.Count > 64) records.RemoveRange(0, records.Count - 64);
        foreach (var r in records) (r.Causes ??= new()).RemoveAll(string.IsNullOrEmpty);
    }

    static double Force(Memory m) => (m.Slant ?? 0) * (m.Weight ?? 0) * (m.Heard == null ? 1 : 0.5);

    static IEnumerable<Memory> Ranked(Agent actor, string target, int sign) =>
        actor.Memory.Where(m => m.Kind != null && m.About == target && Force(m) * sign > 0)
            .OrderByDescending(m => Force(m) * sign);

    public static RememberedLines Strongest(Agent actor, string target) =>
        new(Ranked(actor, target, 1).FirstOrDefault()?.Text, Ranked(actor, target, -1).FirstOrDefault()?.Text);

    internal static void Record(World world, Agent actor, Agent target, string kind, int sign = 0,
        string? line = null, Memory? trigger = null, bool fromMood = false, Agent? holder = null, IEnumerable<Memory>? triggers = null)
    {
        if (world.LifeOff || world.Life == null) return;
        var records = world.Life.RecentReactions ??= new();
        var record = new ReactionRecord { ActorId = actor.Id, TargetId = target.Id, Kind = kind,
            At = Life.Now(world), X = actor.X, Z = actor.Z, Story = actor.Story ?? 0, Line = line, CauseHolderId = holder?.Id };
        if (triggers != null)
            record.Causes.AddRange(triggers.Where(m => m.Id != null).OrderByDescending(m => Math.Abs(Force(m))).Select(m => m.Id!));
        else if (trigger?.Id is string id) record.Causes.Add(id);
        else if (fromMood && actor.Life is { } life)
            record.Causes.AddRange(life.Shown.Where(m => m.Source == "memory" &&
                m.Emotion == life.Feeling?.Name && m.Value < 0).OrderBy(m => m.Value).Select(m => m.Id));
        else if (sign != 0)
            record.Causes.AddRange(Ranked(actor, target.Id, sign).Where(m => m.Id != null).Select(m => m.Id!));
        records.Add(record);
        if (records.Count > 64) records.RemoveRange(0, records.Count - 64);
    }

    internal static void Result(World world, Agent actor, Agent target, string kind, Memory memory)
    {
        if (world.Life?.RecentReactions?.LastOrDefault() is { } r && r.ActorId == actor.Id &&
            r.TargetId == target.Id && r.Kind == kind && r.At == Life.Now(world)) r.ResultId = memory.Id;
    }

    public static ReactionThread Explain(World world, ReactionRecord reaction)
    {
        ThreadEntry? Entry(string? id)
        {
            if (id == null || world.Life?.Journal is not { } journal) return null;
            var e = journal.Today.Concat(journal.Days.SelectMany(d => d.Lines))
                .Concat(journal.Weeks.SelectMany(w => w.Lines)).FirstOrDefault(e => e.Source == id);
            return e == null ? null : new(e.Id, e.Text, e.Day, e.Minute);
        }

        MemoryLink Link(string holder, string id, HashSet<string> seen)
        {
            var m = seen.Add(id) ? world.Agents.FirstOrDefault(a => a.Id == holder)?.Memory.FirstOrDefault(m => m.Id == id) : null;
            var teller = m?.Heard;
            var from = teller != null && m?.From != null ? Link(teller, m.From, seen) : null;
            return new(id, holder, m?.Text, teller, teller != null && !world.Agents.Any(a => a.Id == teller),
                from, Entry(id), m == null || (m.Kind == "heard" && (teller == null || from == null)));
        }

        return new(reaction.ActorId, reaction.TargetId, reaction.Kind, reaction.At, reaction.X, reaction.Z,
            reaction.Story, reaction.Line, reaction.Causes.Select(id => Link(reaction.CauseHolderId ?? reaction.ActorId, id, new())).ToArray(),
            Entry(reaction.ResultId));
    }

    public static IReadOnlyList<ReactionThread> Recent(World world, string person) =>
        world.LifeOff || world.Life?.RecentReactions == null ? Array.Empty<ReactionThread>() :
        world.Life.RecentReactions.AsEnumerable().Reverse().Where(r => r.ActorId == person || r.TargetId == person)
            .Select(r => Explain(world, r)).ToArray();
}
