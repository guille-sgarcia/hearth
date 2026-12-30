using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    internal static bool Commitment(string id) => id is "kiss" or "partner" or "movein" or "breakup" or "plan_date" or "propose" or "wedding";

    /// <summary>Only when a real encounter gives the opportunity. The lane has room for one
    /// unsolicited story every other day; answers and making amends needn't wait for that.</summary>
    internal static double Score(World w, Agent a, Agent b, string id, DirectedFeelings mine, DirectedFeelings toward)
    {
        const double no = double.NegativeInfinity;
        if (!Command(id) || a.Role == "player" || !Autonomy.Full(a) || !Autonomy.Acts(b)) return no;
        var verb = Verb(id);
        bool Has(string trait) => Disposition.Has(a, trait);
        bool Wants(string kind) => a.Life!.Wants.Any(t => t.Kind == kind && t.Target == b.Id);
        if (verb == "challenge_lie") return 46;
        if (verb == "apology_for") return Has("grudge-holder") ? no : Has("forgiving") || Wants("make_up") ? 46 : 30;
        if (verb == "keep_secret") return Has("gossip") ? no : 31;
        if (Works.Did(w, "stories:lane", 2) || Works.Did(w, "teller:" + a.Id, 4) ||
            Works.Did(w, "stories:" + verb, 5)) return no;
        var bond = Life.BondOf(w, a.Id, b.Id);
        var romance = bond?.Romance;
        var days = (Life.Now(w) - (bond?.RomanceSince ?? 0)) / 1440;
        var trust = toward.Trust;
        double score = verb switch
        {
            "wedding" when bond?.Union == "engaged" => 54,
            "propose" when days >= 3 && trust >= 55 && toward.Closeness >= 55 && toward.Resentment < 30 =>
                Has("romantic") || Has("family-minded") ? 53 : 45,
            "plan_date" when toward.Attraction >= 40 && toward.Friendship >= 30 =>
                Wants("date") || Has("romantic") || romance == "dating" ? 44 : 33,
            "betray_secret" when Has("gossip") || Has("grudge-holder") => 40,
            "warn" when mine.Trust >= 32 && (Has("family-minded") || Has("anxious") || Has("gossip")) => 34,
            "introduce" when Has("generous") || Has("playful") || Has("gossip") => 30,
            "favour" when toward.Friendship >= 30 && trust >= 25 && toward.Resentment <= 35 &&
                (a.Needs.Purpose < 65 || a.Needs.Energy < 62 || Has("lazy")) => Has("lazy") ? 35 : 25,
            "tell_secret" when trust >= 30 && mine.Trust >= 35 && !Betrayed(w, a, b) &&
                Latest(a, b.Id, "tell_secret") == null => Has("anxious") || Has("gossip") ? 32 : 22,
            "lie" when (Has("vain") || Has("ambitious") || Has("playful")) && Latest(b, a.Id, "caught_lie") == null => 23,
            "insult" when mine.Resentment >= 20 || Has("hot-headed") && mine.Friendship < 40 ||
                Has("grudge-holder") && Life.FeelingAbout(a, b.Id) < -8 => 36,
            _ => no
        };
        return score + 8 * Life.Hash(w, a.Id, b.Id + verb, w.Clock.Day);
    }
}
