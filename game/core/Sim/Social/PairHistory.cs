using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    static PairBond Pair(World w, Agent a, Agent b)
    {
        if (Life.BondOf(w, a.Id, b.Id) is { } known) return known;
        var (lo, hi) = Relationships.PairKey(a.Id, b.Id);
        var bond = new PairBond { A = lo, B = hi, Since = Life.Now(w) };
        w.Life!.Bonds.Add(bond);
        return bond;
    }

    internal static void Repair(PairBond bond, double now)
    {
        RepairPartnership(bond, now);
        if (bond.KeptDates is < 0) bond.KeptDates = null;
        if (bond.PartnersSince is double since && (!double.IsFinite(since) || since > now)) bond.PartnersSince = null;
        if (bond.BrokenPromiseAt is double at && (!double.IsFinite(at) || at > now)) bond.BrokenPromiseAt = null;
        if (bond.SpaceUntil is double until && (!double.IsFinite(until) || until > now + 7 * 1440)) bond.SpaceUntil = null;
        if (bond.Refusals is < 0 or > 5) bond.Refusals = null;
        if (bond.PeaceAt is double peace && (!double.IsFinite(peace) || peace > now)) bond.PeaceAt = null;
        if (bond.TrustEarned != null)
            bond.TrustEarned = bond.TrustEarned.Where(p => (Known(p.Key) ||
                p.Key.Length > 2 && p.Key[0] is 'a' or 'b' && p.Key[1] == ':' && Known(p.Key[2..])) && p.Value is > 0 and <= 10)
                .ToDictionary(p => p.Key, p => p.Value);
    }

    // A first favour matters; even a lifetime of identical favours is worth less than
    // twice as much. The same pair needs a variety of shared experiences for high trust.
    static double TrustFor(World w, Agent a, Agent b, string kind, double value)
    {
        if (value <= 0) return value * 12;
        var pair = Pair(w, a, b);
        var times = pair.TrustEarned ??= new();
        var direction = pair.A == a.Id ? "a:" : "b:";
        var key = direction + kind;
        // Old saves did not distinguish directions. Don't charge both for past acts.
        var n = times.GetValueOrDefault(key);
        if (n >= 10) return 0;
        times[key] = n + 1;
        var trust = SocialModel.Feelings(w, b.Id, a.Id).Trust;
        var cap = Math.Min(100, 50 + times.Keys.Count(k => k.StartsWith(direction, StringComparison.Ordinal)) * 10);
        var room = n == 0 ? 100 - trust : Math.Max(0, cap - trust);
        return Math.Min(room, value * 12 / (1 << n));
    }

    internal static void Response(World w, Agent a, Agent b, SocialReply reply)
    {
        if (w.LifeOff || w.Life == null || a.Id == b.Id) return;
        if (reply.Kind == "refuse" && reply.Busy)
        {
            if (Life.BondOf(w, a.Id, b.Id) is { } busy)
                busy.SpaceUntil = Math.Max(busy.SpaceUntil ?? 0, Life.Now(w) + 90);
            return;
        }
        var pair = Pair(w, a, b);
        pair.Met = true;
        if (reply.Kind != "refuse") return;
        // Apply in both directions. A stranger saying no shouldn't be chased again
        // on the next beat just because the other person is sociable or forgiving.
        pair.Refusals = Math.Min(5, (pair.Refusals ?? 0) + 1);
        var hours = reply.Personal || reply.FromBond || reply.Snub ? 24 : 8;
        pair.SpaceUntil = Life.Now(w) + 60 * hours * pair.Refusals;
    }

    internal static bool NeedsSpace(World w, Agent a, Agent b) =>
        !w.LifeOff && Life.BondOf(w, a.Id, b.Id)?.SpaceUntil > Life.Now(w);

    internal static void FeudChanged(World w, PairBond pair, Agent a, Agent b, string story, bool explained)
    {
        var peace = pair.Feud == "";
        var kind = peace ? "peace" : "feud";
        if (peace) pair.PeaceAt = Life.Now(w);
        Memory? Cause(Agent who, Agent other) => who.Memory.LastOrDefault(m => m.About == other.Id &&
            (peace ? m.Kind is "apology_for" or "apologized" or "kind" or "kept_promise" or "favour" or "good_talk"
                : m.Kind != "feud" && m.Slant < 0 && m.Repaired != true));
        var cause = Cause(a, b);
        if (cause == null) { (a, b) = (b, a); cause = Cause(a, b); }
        var names = $"{Life.First(a)} and {Life.First(b)}";
        if (peace) story = $"{names} made peace" + (cause?.Kind switch
        {
            "apology_for" or "apologized" => " after an apology",
            "kept_promise" => " after a promise was kept",
            "kind" or "favour" => " after a kindness",
            "good_talk" => " after talking it through",
            _ => " once the hurt had time to fade"
        });
        else if (story.Length == 0) story = $"{names} are still rivals, but the anger has eased";
        else if (!explained) story += cause == null ? " as resentment built up" : $". What still stung: {cause.Text}";
        var reaction = ReactionHistory.Record(w, a, b, kind, line: story, trigger: cause);
        Life.Tell(w, story, new() { a.Id, b.Id }, !peace, kind, peace ? 58 : pair.Feud == "enemies" ? 80 : 70, story, reaction?.EventSource);
    }

    static bool Acquainted(World w, Agent a, Agent b)
    {
        if (a.HouseholdId == b.HouseholdId || SocialModel.IsKin(w, a.Id, b.Id)) return true;
        var pair = Life.BondOf(w, a.Id, b.Id);
        if (pair is { Met: true } || pair?.Refusals > 0 || pair?.Romance is { Length: > 0 } ||
            pair?.Stage is "friend" or "good_friend" or "close_friend") return true;
        return SocialModel.Feelings(w, a.Id, b.Id).Familiarity >= 25 ||
            SocialModel.Feelings(w, b.Id, a.Id).Familiarity >= 25 ||
            w.Relationships.Any(r => r.Talks > 0 && (r.A == a.Id && r.B == b.Id || r.A == b.Id && r.B == a.Id)) ||
            w.Society.Marks.Any(m => m.From == a.Id && m.To == b.Id || m.From == b.Id && m.To == a.Id);
    }

    static bool CanIntroduce(World w, Agent a, Agent b, Agent c) =>
        Acquainted(w, a, c) && !Acquainted(w, b, c) && !Works.Did(w, Key(b, c, "met"), 40);

    static int Courtship(Agent a) => Disposition.Has(a, "anxious") ? 16 :
        Disposition.Has(a, "loner") ? 14 : Disposition.Has(a, "romantic") ? 9 : 11;

    public static bool ReadyToPropose(World w, Agent a, Agent b) => ProposalWait(w, a, b) == null;

    static string? ProposalWait(World w, Agent a, Agent b)
    {
        var bond = Life.BondOf(w, a.Id, b.Id);
        if (bond is not { Romance: "partners" or "living", Union: null } ||
            !LifeStages.RomanceFits(w, a, b)) return "Be partners first.";
        if ((bond.KeptDates ?? 0) < 2) return bond.KeptDates == 1 ? "One more date together first." : "Two dates first.";
        var now = Life.Now(w);
        if (a.Role != "player" && now - (bond.PartnersSince ?? bond.RomanceSince) < Courtship(a) * 1440)
            return "It's early days. Give it a little longer.";
        bool Broken(Agent who, Agent other) => who.Memory.Any(m => m.About == other.Id && m.Kind == "broken_promise" &&
            now - (m.Day * 1440 + m.Minute) < 7 * 1440);
        return now - bond.BrokenPromiseAt < 7 * 1440 || Broken(a, b) || Broken(b, a)
            ? "A broken promise still stings. Give it a week." : null;
    }

    // A stable choice for the pair, not a fresh chance on every conversation.
    static bool WantsMarriage(World w, PairBond pair) => Life.Hash(w, pair.A, "vows:" + pair.B) < 0.38;
}
