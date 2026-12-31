using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Signed changes in points, after rounding and saturation. The row minus the retained
/// changes is the unnamed balance, including initial values, evictions and unremembered events.</summary>
public sealed class BondChange : JsObject
{
    public List<Memory> Chain { get; set; } = new();
    // Overlapping daily effects are indivisible. Keep the other accounts and
    // their tellers with the first one, without assigning fictitious shares.
    public List<List<Memory>>? Together { get; set; }
    public string Holder { get; set; } = "";
    public string? Partner { get; set; }
    public string? SharedEvent { get; set; }
    public double Friendship { get; set; }
    public double Trust { get; set; }
    public double Closeness { get; set; }
    public double Attraction { get; set; }
    public double Resentment { get; set; }
    public double Affinity { get; set; }
    internal double Size => Math.Abs(Friendship) + Math.Abs(Trust) + Math.Abs(Closeness) +
        Math.Abs(Attraction) + Math.Abs(Resentment) + Math.Abs(Affinity);
}

public static class BondLedger
{
    internal static BondChange? For(World w, DirectedFeelings row, Memory? memory, string? holder = null)
    {
        if (w.LifeOff || memory?.Id == null || holder != null && holder != row.From) return null;
        var changes = row.Contributions ??= new();
        var change = changes.Find(c => c.Together == null && c.Chain[0].Id == memory.Id);
        if (change != null) return change;
        change = Snapshot(w, memory, row.From);
        changes.Add(change);
        return change;
    }

    static BondChange Snapshot(World w, Memory memory, string holder)
    {
        var change = new BondChange { Holder = holder };
        for (var m = memory; m != null && change.Chain.Count < 8;)
        {
            change.Chain.Add(new Memory { Id = m.Id, Text = m.Text, Kind = m.Kind, Heard = m.Heard, From = m.From,
                About = m.About, Day = m.Day, Minute = m.Minute, Place = m.Place, Weight = m.Weight, Slant = m.Slant });
            if (m.Heard == null || m.From == null) break;
            m = w.Agents.Find(p => p.Id == m.Heard)?.Memory.Find(source => source.Id == m.From);
        }
        return change;
    }

    internal static void Trim(DirectedFeelings row)
    {
        if (row.Contributions is not { } changes) return;
        changes.RemoveAll(c => c.Size < 0.0001);
        while (changes.Count > 8) changes.Remove(changes.MinBy(c => c.Size)!);
        if (changes.Count == 0) row.Contributions = null;
    }

    internal static void Repair(World w)
    {
        foreach (var row in w.Society.Feelings)
        {
            row.Contributions?.RemoveAll(c => c == null || !double.IsFinite(c.Size) || c.Chain is not { Count: > 0 and <= 8 } ||
                c.Together is { } joint && (joint.Count is 0 or > 11 || joint.Any(chain =>
                    chain is not { Count: > 0 and <= 8 } || chain.Any(m => m == null || string.IsNullOrEmpty(m.Id)))) ||
                c.Chain.Any(m => m == null || string.IsNullOrEmpty(m.Id) || string.IsNullOrEmpty(m.Text)));
            Trim(row);
        }
    }

    internal static void Move(DirectedFeelings row, string axis, double before, double after, BondChange? entry)
    {
        if (before == after) return;
        if (axis == "resentment" && after > before && row.TimeRelief is double relief)
            row.TimeRelief = relief * (100 - after) / (100 - before);
        if (row.Contributions == null) { if (entry != null) Add(entry, axis, after - before); return; }
        // Bound each sign independently. An apology can undo a full ten points even
        // when every old injury was named. Removing the apology restores those ten,
        // while removing an injury can only undo its surviving share.
        var delta = after - before;
        var scale = delta < 0 ? after / before : (100 - after) / (100 - before);
        foreach (var c in row.Contributions)
        {
            var old = axis switch { "friendship" => c.Friendship, "trust" => c.Trust, "closeness" => c.Closeness,
                "resentment" => c.Resentment, "attraction" => c.Attraction, _ => 0 };
            if (old * delta >= 0) continue;
            var loss = old * (1 - scale);
            Add(c, axis, -loss);
        }
        if (entry != null) Add(entry, axis, delta);
    }

    static void Add(BondChange c, string axis, double delta)
    {
        switch (axis)
        {
            case "friendship": c.Friendship += delta; break;
            case "trust": c.Trust += delta; break;
            case "closeness": c.Closeness += delta; break;
            case "attraction": c.Attraction += delta; break;
            case "resentment": c.Resentment += delta; break;
        }
    }

    public static DirectedFeelings Without(DirectedFeelings row, IEnumerable<BondChange> removed)
    {
        var copy = (DirectedFeelings)row.ShallowCopy();
        foreach (var c in removed)
        {
            copy.Friendship -= c.Friendship;
            copy.Trust -= c.Trust;
            copy.Closeness -= c.Closeness;
            copy.Attraction -= c.Attraction;
            copy.Resentment -= c.Resentment;
        }
        foreach (var axis in DirectedFeelings.FEELINGS) copy[axis] = Math.Clamp(copy[axis], 0, 100);
        return copy;
    }

    // Retain old snapshots for historical threads, but never give a new decision
    // a memory its owner has since repaired, forgotten or replaced.
    internal static IEnumerable<BondChange> Current(World w, DirectedFeelings row, int sign)
    {
        if (row.Contributions == null || w.Agents.Find(a => a.Id == row.From) is not { } owner) yield break;
        foreach (var c in row.Contributions)
        {
            if (c.Holder != row.From || c.Chain.Count == 0) continue;
            bool Live(Memory fact) => owner.Memory.Exists(m => m.Id == fact.Id && m.About == row.To &&
                Life.Settles(m) && m.Text == fact.Text && m.Day == fact.Day && (m.Slant ?? 0) * sign > 0 && m.Weight > 0);
            if (c.Together != null && !c.Together.All(chain => Live(chain[0]))) continue;
            if (!Live(c.Chain[0])) continue;
            yield return c;
        }
    }

    // An exchange can have two points of view. Link only explicitly paired accounts.
    internal static void LinkAccounts(World w, Agent a, Agent b, Memory first, Memory second)
    {
        if (first.Id == null || second.Id == null) return;
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        if (row.Contributions?.Find(c => c.Chain[0].Id == first.Id) is { } account)
            account.SharedEvent = second.Id;
    }

    static string Event(BondChange c) => c.Together == null ? c.SharedEvent ?? c.Chain[0].Id! :
        string.Join("/", c.Together.Prepend(c.Chain).Select(chain => chain[0].Id).Order(StringComparer.Ordinal));

    // Keep a minimal set, strongest first. Each remaining member must be necessary.
    internal static List<BondChange>? Select(IEnumerable<BondChange> source, Func<List<BondChange>, bool> changes)
    {
        var all = source.OrderByDescending(c => c.Size).ToList();
        // One refused offer can move both directions. Remove both effects of its
        // memory together when replaying an argument or a feud.
        var groups = all.GroupBy(Event).ToArray();
        if (groups.Length == 0 || changes(new())) return null;
        foreach (var group in groups)
        {
            var single = group.ToList();
            if (changes(single)) return single;
        }
        if (groups.Length < 2 || !changes(all)) return null;
        for (var i = groups.Length - 1; i >= 0; i--)
        {
            var trial = all.Except(groups[i]).ToList();
            if (changes(trial)) all = trial;
        }
        return all;
    }

    internal static void Attach(ReactionRecord? r, List<BondChange>? changes, string note) =>
        Attach(null, r, changes, note);

    internal static void Attach(World? w, ReactionRecord? r, List<BondChange>? changes, string note)
    {
        if (r == null || r.Causes.Count != 0) return;
        r.Note = note;
        if (changes == null) return;
        // Rank the accounts by strength at the decision, not by points moved long ago.
        List<Memory> Evidence(string owner, List<Memory> chain)
        {
            var live = w?.Agents.Find(a => a.Id == owner)?.Memory.Find(m => m.Id == chain[0].Id);
            if (live == null) return chain;
            var copy = (Memory)chain[0].ShallowCopy();
            (copy.Weight, copy.Slant) = (live.Weight, live.Slant);
            return chain.Skip(1).Prepend(copy).ToList();
        }
        var accounts = changes.DistinctBy(Event)
            .SelectMany(c => (c.Together ?? new()).Prepend(c.Chain).Select(chain => (c.Holder, Chain: Evidence(c.Holder, chain))))
            .DistinctBy(item => item.Chain[0].Id)
            .OrderByDescending(item => ReactionHistory.Strength(item.Chain[0])).ToList();
        if (accounts.Count is 0 or > 12) return;
        r.Basis = "bond";
        r.Evidence = new();
        r.Holders = new();
        foreach (var c in accounts)
        {
            r.Causes.Add(c.Chain[0].Id!);
            r.Holders.Add(c.Holder);
            r.Evidence.AddRange(c.Chain);
        }
    }

    // A snapshot of what built the state, separate from the decision's causes.
    // Rank whole events, summing the two perspectives once. A joint daily
    // amount belongs to the set and must never be credited to just one member.
    internal static string? Background(World w, IEnumerable<BondChange> source,
        Func<BondChange, double> points, string title, double time = 0)
    {
        var events = source.Where(c => points(c) > 0).GroupBy(Event)
            .Select(g => (Points: g.Sum(points), Entry: g.MaxBy(points)!))
            .OrderByDescending(item => item.Points).ToList();
        var lines = new List<string>();
        var shown = new HashSet<string>();
        foreach (var (amount, c) in events)
        {
            if (lines.Count == 2) break;
            if (time > 0 && time >= amount)
            {
                lines.Add("The grudge faded with time.");
                time = 0;
            }
            if (lines.Count == 2) break;
            var account = c.Chain[0];
            if (!shown.Add(account.Id!)) continue;
            var group = c.Together == null ? "" : c.Together.Count == 1 ? " (+1 other memory)" : $" (+{c.Together.Count} other memories)";
            lines.Add(FormattableString.Invariant($"{Life.NameOf(w, c.Holder)} · Day {account.Day:0} · {ReactionThread.Account(Life.NameOf(w, c.Holder), account.Text)}{group}"));
        }
        if (time > 0 && lines.Count < 2) lines.Add("The grudge faded with time.");
        return lines.Count == 0 ? null : title + "\n" + string.Join("\n", lines);
    }

    internal static void Gesture(World w, Agent actor, Agent target, ReactionRecord? r)
    {
        if (r == null || r.Kind is not ("away" or "warm" or "comfort" or "wave" or "argue")) return;
        var row = w.Society.Feelings.Find(f => f.From == actor.Id && f.To == target.Id);
        if (row == null) return;
        if (r.Kind == "argue")
        {
            var reverse = SocialModel.Feelings(w, target.Id, actor.Id);
            var stage = Life.BondOf(w, actor.Id, target.Id)?.Feud;
            r.RuleInputs = FormattableString.Invariant($"resentment {row.Resentment:F1}/{reverse.Resentment:F1}, either >=40 to offer, mood {actor.Life?.Feeling?.Name}, feud {(string.IsNullOrEmpty(stage) ? "none" : stage)}");
            r.ReasonKind = "bond";
            var grievances = Current(w, row, -1).Concat(Current(w, reverse, -1));
            r.Background = Background(w, grievances, c => c.Resentment, "What built up");
            // Either direction unlocks this offer. A hurt on one side cannot
            // explain the offer if the other side would still unlock it alone.
            if (reverse.Resentment >= 40 || row.Resentment < 40)
            {
                r.Note = row.Resentment >= 40 ? "They still resented each other." :
                    reverse.Resentment >= 40 ? $"{Life.First(target)} still resented {Life.First(actor)}." : "";
                return;
            }
            Attach(w, r, Select(Current(w, row, -1).Where(c => c.Resentment > 0),
                set => row.Resentment - set.Sum(c => c.Resentment) < 40), "Resentment has built up.");
            return;
        }
        if (row.Contributions == null) return;
        bool Acts(DirectedFeelings f) => r.Kind switch
        {
            "away" => f.Resentment >= Reactions.SORE && f.Friendship < 50 && !Life.Together(w, actor.Id, target.Id),
            "warm" => Life.Together(w, actor.Id, target.Id) || f.Friendship >= 72,
            "comfort" => f.Resentment < Reactions.SORE && (f.Friendship >= 45 || Life.Together(w, actor.Id, target.Id) ||
                w.Society.Kin.Any(k => k.A == actor.Id && k.B == target.Id || k.B == actor.Id && k.A == target.Id)),
            _ => f.Friendship >= 30
        };
        if (!Acts(row)) return;
        var negative = r.Kind is "away" or "argue";
        var items = Current(w, row, negative ? -1 : 1).Where(c => negative ? c.Resentment > 0 || c.Friendship < 0 : c.Friendship > 0 || c.Resentment < 0);
        Attach(w, r, Select(items, set => !Acts(Without(row, set))), negative ? "Resentment has built up." : "They have grown close.");
    }

    internal static void Refusal(World w, Agent asker, Agent target, string offer, ReactionRecord? r)
    {
        if (r == null || r.Causes.Count > 0 || r.Basis == "busy") return;
        var row = w.Society.Feelings.Find(f => f.From == target.Id && f.To == asker.Id);
        if (row?.Contributions == null) return;
        var preview = new OfferPreview(w, asker, target);
        var result = Select(Current(w, row, offer == "argue" ? 1 : -1).Where(c => offer == "argue" ? c.Resentment < 0 :
            c.Trust < 0 || c.Friendship < 0 || c.Attraction < 0 || c.Resentment > 0 || c.Closeness < 0),
            set => preview.WithFeelings(offer, Without(row, set)) == null);
        if (result != null) Attach(w, r, result, r.Line ?? "They are keeping their distance.");
    }

    internal static ReactionRecord? Feud(World w, Agent a, Agent b, DirectedFeelings ab, DirectedFeelings ba, string feud, bool easing = false)
    {
        var r = ReactionHistory.Record(w, a, b, feud == "" ? "peace" : "feud", easing ? 1 : -1);
        if (r != null)
        {
            r.RuleInputs = FormattableString.Invariant($"mean resentment {(ab.Resentment + ba.Resentment) / 2:F1}, friendship {(ab.Friendship + ba.Friendship) / 2:F1}") +
                (feud == "" ? ", peace below 28 resentment" : $", stage {feud}");
            r.ReasonKind = "bond";
        }
        if (easing)
        {
            var relief = Current(w, ab, 1).Concat(Current(w, ba, 1)).Where(c => c.Resentment < 0 || c.Friendship > 0);
            Attach(w, r, Select(relief, set =>
            {
                var left = Without(ab, set.Where(c => c.Holder == a.Id));
                var right = Without(ba, set.Where(c => c.Holder == b.Id));
                var resentment = (left.Resentment + right.Resentment) / 2;
                var friendship = (left.Friendship + right.Friendship) / 2;
                return feud == "" ? resentment >= 28 : resentment >= 62 && friendship < 24;
            }), feud == "" ? "The resentment between them had eased." :
                (ab.Resentment + ba.Resentment) / 2 >= 62 ? "Their friendship had improved." : "The anger between them had eased.");
            if (r != null && r.Causes.Count == 0)
                r.Background = Background(w, relief, c => -c.Resentment, "What helped",
                    (ab.TimeRelief ?? 0) + (ba.TimeRelief ?? 0));
            return r;
        }
        var changes = Current(w, ab, -1).Concat(Current(w, ba, -1)).Where(c => c.Resentment > 0 || c.Friendship < 0);
        Attach(w, r, Select(changes, set =>
        {
            var x = Without(ab, set.Where(c => ab.Contributions?.Contains(c) == true));
            var y = Without(ba, set.Where(c => ba.Contributions?.Contains(c) == true));
            return (x.Resentment + y.Resentment) / 2 < (feud == "enemies" ? 62 : 44) ||
                (x.Friendship + y.Friendship) / 2 >= (feud == "enemies" ? 24 : 38);
        }), "They have fallen out.");
        return r;
    }

    internal static void Split(World w, Agent a, Agent b, ReactionRecord? record)
    {
        var ab = SocialModel.Feelings(w, a.Id, b.Id);
        var ba = SocialModel.Feelings(w, b.Id, a.Id);
        if (record != null)
        {
            record.RuleInputs = FormattableString.Invariant($"mean resentment {(ab.Resentment + ba.Resentment) / 2:F1} >=64 or friendship {(ab.Friendship + ba.Friendship) / 2:F1} <16");
            record.ReasonKind = "bond";
        }
        var changes = Current(w, ab, -1).Concat(Current(w, ba, -1)).Where(c => c.Resentment > 0 || c.Friendship < 0);
        Attach(w, record, Select(changes, set =>
            ab.Resentment + ba.Resentment - set.Sum(c => c.Resentment) < 128 &&
            ab.Friendship + ba.Friendship - set.Sum(c => c.Friendship) >= 32), ab.Resentment + ba.Resentment >= 128 ? "There was too much resentment between them." : "There was little friendship left between them.");
    }

    internal static void Drift(World w, Agent owner, string other, double total, params (string Axis, double Delta)[] changes)
    {
        var row = SocialModel.Feelings(w, owner.Id, other);
        var sources = owner.Memory.Where(m => m.Id != null && Life.Settles(m) && m.About == other &&
            (m.Slant ?? 0) * total > 0 && m.Weight > 0).ToArray();
        if (sources.Length == 0) { SocialModel.Nudge(w, owner.Id, other, changes); return; }
        var before = (DirectedFeelings)row.ShallowCopy();
        SocialModel.ApplyNudge(w, row, null, changes);
        // Remove all same-sign inputs together. Replay opposing inputs through
        // the very same threshold, cap, perk and rounding as the daily rule.
        if (sources.Length > 12) return;
        double Force(Memory m) => (m.Slant ?? 0) * (m.Weight ?? 0) * (m.Heard == null ? 0.08 : 0.04);
        // Compare actual rounded values, including thresholds and perks. If none
        // changes alone the evidence overlaps (e.g. two independently capped hurts).
        (double, double, double) Replay(double value)
        {
            if (Math.Abs(value) < 0.75) return (before.Friendship, before.Trust, before.Resentment);
            var x = Math.Clamp(value, -8, 8);
            return (SocialModel.AfterNudge(w, before, "friendship", x > 0 ? x : x * 0.7),
                SocialModel.AfterNudge(w, before, "trust", x > 0 ? x * 0.6 : x * 0.8),
                SocialModel.AfterNudge(w, before, "resentment", x > 0 ? -x * 0.5 : -x));
        }
        bool Matters(Memory m) => Replay(total - Force(m)) != (row.Friendship, row.Trust, row.Resentment);
        if (sources.Length > 1 && sources.Where(Matters).ToArray() is { Length: > 0 } pivotal)
            sources = pivotal;
        else if (sources.Length > 1)
        {
            // No single removal changes the rounded result. Remove the strongest
            // inputs first and stop at the first change. Every smaller subset
            // leaves at least as much same-sign force and cannot change it.
            var left = total;
            var ordered = sources.OrderByDescending(m => Math.Abs(Force(m))).ToArray();
            var count = 0;
            foreach (var source in ordered)
            {
                left -= Force(source);
                count++;
                if (Replay(left) != (row.Friendship, row.Trust, row.Resentment)) break;
            }
            sources = ordered[..count];
        }
        var remaining = total - sources.Sum(Force);
        var d = Math.Abs(remaining) < 0.75 ? 0 : Math.Clamp(remaining, -8, 8);
        BondChange? c;
        if (sources.Length == 1) c = For(w, row, sources[0]);
        else
        {
            var ordered = sources.OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();
            var entries = row.Contributions ??= new();
            var key = string.Join("/", ordered.Select(m => m.Id));
            c = entries.Find(item => item.Together != null && Event(item) == key);
            if (c == null)
            {
                c = Snapshot(w, ordered[0], row.From);
                c.Together = ordered.Skip(1).Select(m => Snapshot(w, m, row.From).Chain).ToList();
                entries.Add(c);
            }
        }
        if (c == null) return;
        double Margin(string axis, double value) => row[axis] - (d == 0 ? before[axis] :
            SocialModel.AfterNudge(w, before, axis, value));
        c.Friendship += Margin("friendship", d > 0 ? d : d * 0.7);
        c.Trust += Margin("trust", d > 0 ? d * 0.6 : d * 0.8);
        c.Resentment += Margin("resentment", d > 0 ? -d * 0.5 : -d);
        Trim(row);
    }

    internal static void Seed(World w, DirectedFeelings row, DirectedFeelings before, Memory? memory, double affinity)
    {
        if (memory == null) return;
        var change = For(w, row, memory);
        if (change == null) return;
        // A backstory template sets absolute scores. Resetting an already higher
        // trust score to the partner preset is not an injury caused by a wedding.
        var sign = memory.Slant ?? 0;
        foreach (var axis in DirectedFeelings.FEELINGS)
        {
            var effect = (row[axis] - before[axis]) * (axis == "resentment" ? -1 : 1);
            Move(row, axis, before[axis], row[axis], effect * sign > 0 ? change : null);
        }
        if (affinity * sign > 0) change.Affinity += affinity;
        Trim(row);
    }

    internal static Agent Door(World w, Agent guest, Household home, Agent host)
    {
        foreach (var id in home.MemberIds.OrderByDescending(id => Relationships.AffinityBetween(w, id, guest.Id)))
        {
            var member = w.Agents.Find(p => p.Id == id);
            if (member == null) continue;
            var affinity = Relationships.AffinityBetween(w, id, guest.Id);
            if (affinity >= Households.WELCOME_AFFINITY) continue;
            var entries = Current(w, SocialModel.Feelings(w, id, guest.Id), -1).Where(c => c.Affinity < 0);
            var decisive = Select(entries, set => affinity - set.Sum(c => c.Affinity) >= Households.WELCOME_AFFINITY);
            if (decisive == null) continue;
            Attach(w, ReactionHistory.Record(w, member, guest, "door"), decisive, $"{Life.First(member)} did not feel close enough to invite them in.");
            return member;
        }
        var reaction = ReactionHistory.Record(w, host, guest, "door");
        if (reaction != null) reaction.Note = "The household barely knows them.";
        return host;
    }

    // Conversations commit the score first and the memory when the talk ends. Carry the
    // realised points with that conversation, never infer an event from a timestamp.
    internal static void Pending(World w, List<BondChange> changes, string from, string to,
        params (string Axis, double Delta)[] axes)
    {
        var row = SocialModel.Feelings(w, from, to);
        var change = new BondChange { Holder = from, Partner = to };
        SocialModel.ApplyNudge(w, row, change, axes);
        if (!w.LifeOff && change.Size > 0) changes.Add(change);
    }

    internal static void PendingAffinity(World w, List<BondChange> pending, string a, string b, double amount)
    {
        var before = Relationships.AffinityBetween(w, a, b);
        var after = Relationships.ShiftAffinity(w, a, b, amount);
        if (w.LifeOff || before == after) return;
        var change = pending.Find(c => c.Holder == b && c.Partner == a);
        if (change == null) pending.Add(change = new BondChange { Holder = b, Partner = a });
        change.Affinity += after - before;
    }

    internal static void Commit(World w, string from, string to, Memory? memory, List<BondChange>? pending, string? holder = null)
    {
        if (memory == null || pending == null) return;
        foreach (var delta in pending)
        {
            if (delta.Holder != from || delta.Partner != to) continue;
            var row = w.Society.Feelings.Find(f => f.From == from && f.To == to);
            if (row == null || For(w, row, memory, holder) is not { } entry) continue;
            // Feedback can still hold this pending change until its pop is drawn.
            delta.Chain = entry.Chain;
            delta.Holder = entry.Holder;
            entry.Friendship += delta.Friendship;
            entry.Trust += delta.Trust;
            entry.Closeness += delta.Closeness;
            entry.Attraction += delta.Attraction;
            entry.Resentment += delta.Resentment;
            entry.Affinity += delta.Affinity;
            Trim(row);
        }
    }
}
