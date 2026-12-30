using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Mutual chemistry and individual timing. The cast's jobs and family ties
/// don't change, but a familiar face is not automatically the one they fall for.</summary>
public static partial class SocialStories
{
    static double Spark(World w, string a, string b)
    {
        var (lo, hi) = Relationships.PairKey(a, b);
        return Life.Hash(w, lo, "spark:" + hi);
    }

    internal static void FirstImpressions(World w)
    {
        foreach (var a in w.Agents)
        foreach (var b in w.Agents)
        {
            if (a == b || !LifeStages.RomanceFits(w, a, b)) continue;
            var toward = SocialModel.Feelings(w, a.Id, b.Id);
            var spark = Spark(w, a.Id, b.Id);
            var taste = Life.Hash(w, a.Id, "taste:" + b.Id);
            toward.Attraction = Math.Round(3 + spark * spark * 36 + taste * 9);
        }
    }

    internal static double Company(World w, Agent a, Agent b)
    {
        var pull = (Life.Hash(w, a.Id, "company:" + b.Id, w.Clock.Day) - 0.5) * (w.Clock.Day <= 3 ? 40 : 10);
        if (!Rhythm.On(w) || a.Life == null || b.Life == null) return pull;
        if (Life.BondOf(w, a.Id, b.Id) is { } pair && pair.Partnership is { } p && Independent(a) && Independent(b) &&
            (p.Hurt != null || p.Admirer != null || QuietDays(w, pair, a, b) >= 0)) return 68;
        var row = SocialModel.Feelings(w, a.Id, b.Id);
        if (row.Attraction > 28 && !Life.Taken(w, a.Id, b.Id) && LifeStages.RomanceFits(w, a, b))
            pull += Math.Min(30, (row.Attraction - 28) * 1.6);
        return pull;
    }

    internal static bool Interested(World w, Agent a, Agent b, string offer)
    {
        if ((Commitment(offer) || offer is "fond" or "child" or "adopt") && Life.BondOf(w, a.Id, b.Id)?.Partnership?.Hurt != null) return false;
        if (!Rhythm.On(w) || offer is not ("fond" or "kiss") || Life.Together(w, a.Id, b.Id)) return true;
        if (Spark(w, a.Id, b.Id) < 0.72 || Life.RomanceOf(w, a.Id, b.Id) == "ex") return false;
        if (offer != "kiss") return true;
        var bond = Life.BondOf(w, a.Id, b.Id);
        if (bond?.Romance != "flirting") return false;
        var pace = Life.Hash(w, bond.A, "pace:" + bond.B);
        var cautious = Disposition.Has(a, "anxious") || Disposition.Has(b, "loner");
        var days = Math.Max(0.5, 0.75 + 17 * pace * pace + (cautious ? 2 : 0) - (Disposition.Has(a, "romantic") ? 1 : 0));
        return Life.Now(w) - bond.RomanceSince >= days * 1440;
    }

    internal static double Warming(World w, string a, string b) =>
        Rhythm.On(w) ? Spark(w, a, b) - 0.2 : Life.Hash(w, a, b + "chemistry");
}
