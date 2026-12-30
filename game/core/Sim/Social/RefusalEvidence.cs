using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Test the actual answer before any marks, relationship changes or new memories are written.</summary>
public static class RefusalEvidence
{
    static bool AcceptedWithout(World w, Agent asker, Agent responder, string offer, IEnumerable<string?> ids)
    {
        var row = SocialModel.Feelings(w, responder.Id, asker.Id);
        var removed = BondLedger.Current(w, row, -1).Where(c => ids.Contains(c.Chain[0].Id) &&
            (c.Together == null || c.Together.All(chain => ids.Contains(chain[0].Id))));
        return new OfferPreview(w, asker, responder).WithFeelings(offer, BondLedger.Without(row, removed)) == null;
    }

    // The promise cooldown and the memory represent the same event. Remove both
    // on an isolated pair, and check that the proposal would actually go ahead.
    internal static void Promise(World w, Agent a, Agent b, ReactionRecord? r)
    {
        if (r == null || w.Life == null || Life.BondOf(w, a.Id, b.Id) is not { } pair) return;
        var recent = new List<BondChange>();
        foreach (var person in new[] { a, b })
        foreach (var m in person.Memory)
            if (m.Id != null && m.About == (person == a ? b.Id : a.Id) && m.Kind == "broken_promise" && m.Repaired != true &&
                Life.Now(w) - (m.Day * 1440 + m.Minute) < 7 * 1440)
                recent.Add(new() { Holder = person.Id, Chain = new() { (Memory)m.ShallowCopy() } });
        if (recent.Count == 0) return;
        var changed = BondLedger.Select(recent, removed =>
        {
            var trial = (World)w.ShallowCopy();
            trial.Life = (LifeState)w.Life.ShallowCopy();
            var copy = (PairBond)pair.ShallowCopy();
            if (removed.Any(c => c.Chain[0].Id == pair.BrokenPromiseId)) copy.BrokenPromiseAt = null;
            trial.Life.Bonds = w.Life.Bonds.Select(p => p == pair ? copy : p).ToList();
            Agent Without(Agent person)
            {
                var agent = (Agent)person.ShallowCopy();
                agent.Memory = person.Memory.Where(m => !removed.Any(c => c.Chain[0].Id == m.Id)).ToList();
                return agent;
            }
            return AcceptedWithout(trial, Without(a), Without(b), "propose", removed.Select(c => c.Chain[0].Id));
        });
        if (changed != null) BondLedger.Attach(w, r, changed, "A promise was broken recently.");
    }

    public static IReadOnlyList<Memory> Causes(World world, Agent asker, Agent responder, string offer, SocialReply reply)
    {
        if (reply.Kind != "refuse" || responder.Life == null || world.LifeOff) return Array.Empty<Memory>();
        if (reply.Line == $"{Life.First(responder)} still wants some space." &&
            SocialDay.PreviousRefusal(world, asker.Id, responder.Id, offer)?.MemoryId is { } id &&
            responder.Memory.Find(m => m.Id == id && m.Kind == "said_no") is { } prior) return new[] { prior };
        // Undo both the memory and its numeric effects in the same trial.
        if (!reply.FromMood && offer is not ("lie" or "favour")) return Array.Empty<Memory>();
        var candidates = responder.Memory.Where(m => m.Id != null && m.Repaired != true && m.Kind != "feud" && (reply.FromMood
            ? responder.Life.Shown.Any(x => x.Source == "memory" && x.Id == m.Id && x.Value < 0)
            : m.About == asker.Id && (m.Told ?? m.Kind) is "caught_lie" or "betrayed_secret"))
            .OrderByDescending(m => Math.Abs((m.Weight ?? 0) * (m.Slant ?? 0)) * (m.Heard == null ? 1 : 0.5))
            .Take(12).ToList();
        if (candidates.Count == 0) return Array.Empty<Memory>();

        bool Changes(List<Memory> removed)
        {
            var copy = (Agent)responder.ShallowCopy();
            copy.Memory = responder.Memory.Where(m => !removed.Contains(m)).ToList();
            if (reply.FromMood)
            {
                copy.Life = (AgentLife)responder.Life.ShallowCopy();
                var shown = responder.Life.Shown.Where(x => x.Source != "memory").ToList();
                Moods.AddRemembered(shown, copy);
                copy.Life.Feeling = Moods.EmotionOf(shown, out _);
            }
            var other = asker;
            if (offer == "favour")
            {
                // The person who leaked it remembers the same disclosure. Leaving
                // that copy behind keeps the bilateral cooldown active.
                other = (Agent)asker.ShallowCopy();
                other.Memory = asker.Memory.Where(m => m.About != responder.Id || m.Kind != "betrayed_secret" ||
                    !removed.Any(x => x.Text == m.Text && x.Day == m.Day && x.Minute == m.Minute)).ToList();
            }
            return AcceptedWithout(world, other, copy, offer, removed.Select(m => m.Id));
        }

        foreach (var m in candidates) if (Changes(new() { m })) return new[] { m };
        if (candidates.Count < 2 || !Changes(candidates)) return Array.Empty<Memory>();
        // Discard redundant contributors, weakest first.
        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            var smaller = candidates.ToList();
            smaller.RemoveAt(i);
            if (Changes(smaller)) candidates = smaller;
        }
        return candidates;
    }
}
