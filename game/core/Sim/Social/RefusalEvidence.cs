using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Test the actual answer before any marks, relationship changes or new memories are written.</summary>
public static class RefusalEvidence
{
    public static IReadOnlyList<Memory> Causes(World world, Agent asker, Agent responder, string offer, SocialReply reply)
    {
        if (reply.Kind != "refuse" || responder.Life == null || world.LifeOff) return Array.Empty<Memory>();
        // Numeric bond axes have no per-memory ledger. Only replay rules which read memories.
        if (!reply.FromMood && offer is not ("lie" or "favour")) return Array.Empty<Memory>();
        var candidates = responder.Memory.Where(m => m.Id != null && (reply.FromMood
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
            return new OfferPreview(world, asker, copy).Refusal(offer) == null;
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
