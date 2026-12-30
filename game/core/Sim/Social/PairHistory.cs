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
        if (bond.KeptDates is < 0) bond.KeptDates = null;
        if (bond.PartnersSince is double since && (!double.IsFinite(since) || since > now)) bond.PartnersSince = null;
        if (bond.BrokenPromiseAt is double at && (!double.IsFinite(at) || at > now)) bond.BrokenPromiseAt = null;
        if (bond.SpaceUntil is double until && (!double.IsFinite(until) || until > now + 7 * 1440)) bond.SpaceUntil = null;
        if (bond.Refusals is < 0 or > 5) bond.Refusals = null;
        if (bond.TrustEarned != null)
            bond.TrustEarned = bond.TrustEarned.Where(p => Known(p.Key) && p.Value is > 0 and <= 10)
                .ToDictionary(p => p.Key, p => p.Value);
    }

    // A first favour matters; even a lifetime of identical favours is worth less than
    // twice as much. The same pair needs a variety of shared experiences for high trust.
    static double TrustFor(World w, Agent a, Agent b, string kind, double value)
    {
        if (value <= 0) return value * 12;
        var times = Pair(w, a, b).TrustEarned ??= new();
        var n = times.GetValueOrDefault(kind);
        if (n >= 10) return 0;
        times[kind] = n + 1;
        var cap = Math.Min(100, 50 + times.Count * 10);
        var room = Math.Max(0, cap - SocialModel.Feelings(w, b.Id, a.Id).Trust);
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

    public static bool ReadyToPropose(World w, Agent a, Agent b)
    {
        var bond = Life.BondOf(w, a.Id, b.Id);
        if (bond is not { Romance: "partners" or "living", Union: null, KeptDates: >= 2 } ||
            !LifeStages.RomanceFits(w, a, b)) return false;
        var now = Life.Now(w);
        if (now - (bond.PartnersSince ?? bond.RomanceSince) < Courtship(a) * 1440 ||
            now - bond.BrokenPromiseAt < 7 * 1440) return false;
        bool Broken(Agent who, Agent other) => who.Memory.Any(m => m.About == other.Id && m.Kind == "broken_promise" &&
            now - (m.Day * 1440 + m.Minute) < 7 * 1440);
        return !Broken(a, b) && !Broken(b, a);
    }

    // A stable choice for the pair, not a fresh chance on every conversation.
    static bool WantsMarriage(World w, PairBond pair) => Life.Hash(w, pair.A, "vows:" + pair.B) < 0.38;
}
