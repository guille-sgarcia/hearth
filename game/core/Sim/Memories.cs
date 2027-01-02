using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public sealed class MemoryInput
{
    public string Text = "";
    public List<string>? Participants;
    public string? Place;
    public double? Weight;
    public double? Slant;
}

public readonly record struct RelationshipRow(Agent Other, double Affinity, double Talks);

/// <summary>memory.ts</summary>
public static class Memories
{
    const double FADE_PER_MINUTE = 0.035;
    const int MEMORY_CAP = 16;
    /// <summary>Notable memories (the life layer's) are kept apart from the journal's plain lines, so chores never push them out.</summary>
    public const int NOTABLE_CAP = 14;

    // These are facts of a life, not part of the rolling budget for everyday memories.
    // A weight of one keeps the fact readable without leaving a permanent moodlet.
    public const int MILESTONE_CAP = 32;
    public static bool Milestone(Memory m) => m.Heard == null && m.Participants is not { Count: > 2 } && m.Kind is
        "married" or "wedding" or "propose" or "born" or "child" or "death" or "grief" or "fond"
        or "betrayed_secret" or "breakup" or "caught_lie" or "dark_convicted";

    public static double ClampWeight(double value)
    {
        if (!double.IsFinite(value)) return 0;
        return Math.Max(0, Math.Min(100, value));
    }

    public static double ClampSlant(double value)
    {
        if (!double.IsFinite(value)) return 0;
        return Math.Max(-1, Math.Min(1, value));
    }

    public static double MemorySlant(Agent agent)
    {
        double mass = 0;
        double slant = 0;
        foreach (var item in agent.Memory)
        {
            var weight = item.Weight ?? 0;
            if (weight <= 0) continue;
            mass += weight;
            slant += weight * (item.Slant ?? 0);
        }
        return mass > 0 ? slant / mass : 0;
    }

    public static void RecordMemory(World world, Agent agent, MemoryInput input)
    {
        var slant = ClampSlant(input.Slant ?? 0);
        var weight = ClampWeight(input.Weight ?? 34 + Math.Abs(slant) * 18);
        var participants = (input.Participants ?? new List<string> { agent.Id }).FindAll((id) => id.Length > 0);
        var place = !string.IsNullOrEmpty(input.Place) ? input.Place : agent.HomeChunkId;
        agent.Memory.Add(new Memory
        {
            Minute = world.Clock.Minute,
            Day = world.Clock.Day,
            Text = input.Text,
            Participants = participants.Count > 0 ? participants : new List<string> { agent.Id },
            Place = place,
            Weight = weight,
            Slant = slant,
        });
        TrimMemories(agent);
    }

    public static void FadeMemories(Agent agent, double simMinutes)
    {
        if (simMinutes <= 0 || agent.Memory.Count == 0) return;
        // The TypeScript maps to fresh objects; nothing else holds a memory, so fading in place is the same.
        var memory = agent.Memory;
        var (kept, notable) = (0, 0);
        for (var i = 0; i < memory.Count; i++)
        {
            var item = memory[i];
            var weight = ClampWeight((item.Weight ?? 40) - (item.Fade ?? FADE_PER_MINUTE) * simMinutes);
            if (weight < 1 && Milestone(item)) weight = 1;
            if (weight <= 0.5) continue;
            if (item.Weight == null) JsJson.AddKey(item, "weight");
            item.Weight = weight;
            memory[kept++] = item;
            if (item.Notable) notable++;
        }
        if (kept < memory.Count) memory.RemoveRange(kept, memory.Count - kept);
        // (Counted on the way: every step, for everybody, there is nearly always nothing over.)
        if (kept - notable > MEMORY_CAP || notable > NOTABLE_CAP) TrimMemories(agent);
    }

    /// <summary>Add a memory made whole by the caller (the life layer's notable ones) and trim.</summary>
    public static void Keep(Agent agent, Memory memory, List<string>? protect = null)
    {
        agent.Memory.Add(memory);
        TrimMemories(agent, protect);
    }

    internal static void TrimMemories(Agent agent, List<string>? protect = null)
    {
        Trim(agent, false, MEMORY_CAP);
        Trim(agent, true, NOTABLE_CAP, protect);
        if (agent.Memory.Count <= MILESTONE_CAP) return;
        // An unusually long life can fill even the keepsakes. Keep family milestones
        // ahead of old plans, repaired hurts and reminders of lies.
        int count = 0;
        foreach (var m in agent.Memory) if (Milestone(m)) count++;
        while (count-- > MILESTONE_CAP)
        {
            var old = agent.Memory.Where(Milestone)
                .OrderBy(m => protect?.Contains(m.Id!) == true)
                .ThenBy(m => m.Repaired == true || m.Kind is "wedding" or "caught_lie" ? 0 :
                    m.Kind is "married" or "child" or "death" ? 2 : 1)
                .ThenBy(m => m.Day * 1440 + m.Minute).First();
            agent.Memory.Remove(old);
        }
    }

    /// <summary>Over the cap, the faintest goes, never the newest. Plain lines and notable ones are counted apart.</summary>
    static void Trim(Agent agent, bool notable, int cap, List<string>? protect = null)
    {
        static double Priority(Memory m) => (m.Weight ?? 0) + (m.Kind == "first_kiss" ? 100 : 0);
        var memory = agent.Memory;
        while (true)
        {
            var count = 0;
            var last = -1;
            for (var i = 0; i < memory.Count; i++)
            {
                if (memory[i].Notable != notable || notable && Milestone(memory[i])) continue;
                count += 1;
                last = i;
            }
            if (count <= cap) return;
            var low = -1;
            for (var i = 0; i < last; i++)
            {
                if (memory[i].Notable != notable || notable && Milestone(memory[i])) continue;
                if (protect?.Contains(memory[i].Id!) == true) continue;
                if (low < 0 || Priority(memory[i]) < Priority(memory[low])) low = i;
            }
            memory.RemoveAt(low);
        }
    }
}

/// <summary>relationships.ts: the simple affinity between two residents.</summary>
public static class Relationships
{
    public static (string Lo, string Hi) PairKey(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

    public static Relationship? FindRelationship(World world, string a, string b)
    {
        var (lo, hi) = PairKey(a, b);
        foreach (var rel in world.Relationships) if (rel.A == lo && rel.B == hi) return rel;
        return null;
    }

    public static double AffinityBetween(World world, string a, string b) => FindRelationship(world, a, b)?.Affinity ?? 0;

    public static double ShiftAffinity(World world, string a, string b, double delta)
    {
        var (lo, hi) = PairKey(a, b);
        var rel = FindRelationship(world, lo, hi);
        if (rel == null)
        {
            rel = new Relationship { A = lo, B = hi, Affinity = 0, Talks = 0 };
            world.Relationships.Add(rel);
        }
        var before = rel.Affinity;
        rel.Affinity = Math.Max(-100, Math.Min(100, rel.Affinity + delta));
        if (before != rel.Affinity && world.Society != null)
        {
            var scale = delta > 0 ? (100 - rel.Affinity) / (100 - before) : (100 + rel.Affinity) / (100 + before);
            foreach (var row in world.Society.Feelings)
                if (row.Contributions != null && (row.From == a && row.To == b || row.From == b && row.To == a))
                    foreach (var c in row.Contributions)
                        if (c.Affinity * delta < 0) c.Affinity *= scale;
        }
        if (delta > 0) rel.Talks += 1;
        return rel.Affinity;
    }

    public static string BondLabel(double affinity)
    {
        if (affinity < 8) return "Distant";
        if (affinity < 28) return "Acquaintance";
        if (affinity < 52) return "Familiar";
        if (affinity < 74) return "Friendly";
        return "Close";
    }

    public static bool WillAcceptTalk(World world, Agent guest, Agent host)
    {
        if (IsBusy(host)) return false;
        var affinity = AffinityBetween(world, guest.Id, host.Id);
        if (host.Needs.Energy < 18 || host.Needs.Hunger < 16) return false;
        if (affinity >= 48) return true;
        if (host.Needs.Social < 48) return true;
        if (affinity < 8 && host.Needs.Social > 55) return false;
        return host.Needs.Social < 70;
    }

    public static List<RelationshipRow> RelationshipsFor(World world, string agentId)
    {
        var rows = new List<RelationshipRow>();
        foreach (var other in world.Agents)
        {
            if (other.Id == agentId) continue;
            var rel = FindRelationship(world, agentId, other.Id);
            rows.Add(new RelationshipRow(other, rel?.Affinity ?? 0, rel?.Talks ?? 0));
        }
        JsMath.StableSort(rows, (a, b) => b.Affinity - a.Affinity);
        return rows;
    }

    public static bool IsBusy(Agent agent)
    {
        if ((agent.Queue?.Count ?? 0) > 0) return true;
        foreach (var action in Channels.RunningActivities(agent))
        {
            if (action.Type == "use" || action.Type == "shift" || action.Type == "ride" || Jail.InCell(action)) return true;
            var next = action.Next?.Type;
            if (action.Type == "go" && (next == "use" || next == "shift" || next == "visit" || next == "board" || next == "arrive")) return true;
            if (action.Type == "go" && agent.Role == "player" && next == "idle") return true;
        }
        return false;
    }
}
