using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    internal static bool Commitment(string id) => id is "kiss" or "partner" or "movein" or "breakup" or "plan_date" or "propose" or "wedding";

    internal static void Explain(World w, Agent a, Agent b, SocialOffer chosen)
    {
        var id = chosen.Id;
        var verb = Verb(id);
        var third = id.Contains(':') ? id[(id.IndexOf(':') + 1)..] : "";
        var memory = verb switch
        {
            "betray_secret" => Latest(a, third, "trusted_with_secret"),
            "warn" => a.Memory.LastOrDefault(m => CanWarn(m, third)),
            "apology_for" => Latest(b, a.Id, Repairable),
            "keep_secret" => Latest(a, b.Id, "trusted_with_secret"),
            "challenge_lie" => Latest(a, b.Id, "believed_lie"),
            "wedding" => Latest(a, b.Id, "propose"),
            "propose" or "plan_date" => Latest(a, b.Id, "date_kept", "together", "first_kiss", "flirt"),
            "insult" => a.Memory.LastOrDefault(m => m.About == b.Id && m.Slant < 0 && Life.Settles(m)),
            _ => null
        };
        var trait = Disposition.Of(a).FirstOrDefault(d => verb switch
        {
            "introduce" => d.Id is "generous" or "playful" or "gossip",
            "insult" => d.Id is "hot-headed" or "grudge-holder",
            "lie" => d.Id is "vain" or "ambitious" or "playful",
            "tell_secret" => d.Id is "anxious" or "gossip",
            "betray_secret" => d.Id is "gossip" or "grudge-holder",
            "warn" => d.Id is "family-minded" or "anxious" or "gossip",
            "favour" => d.Id == "lazy",
            "apology_for" => d.Id == "forgiving",
            "plan_date" or "propose" => d.Id is "romantic" or "family-minded",
            _ => false
        });
        var reason = memory?.Text ?? verb switch
        {
            "favour" => "Could use another pair of hands.",
            "tell_secret" => $"Trusts {Life.First(b)} enough to open up.",
            "insult" => $"Still cross with {Life.First(b)}.",
            "plan_date" or "propose" or "wedding" => $"Wants a future with {Life.First(b)}.",
            _ => trait?.Motive ?? $"Wants to talk to {Life.First(b)}."
        };
        Autonomy.Note(w, a, new Intent { Type = "seek", PartnerId = b.Id }, trait == null ? reason : $"{trait.Name} · {reason}");
        a.Life!.WhyWhat = $"{chosen.Label} · {Life.First(b)}";
    }

    /// <summary>Only when a real encounter gives the opportunity. The lane has room for one
    /// unsolicited story every other day; answers and making amends needn't wait for that.</summary>
    internal static double Score(World w, Agent a, Agent b, string id, DirectedFeelings mine, DirectedFeelings toward)
    {
        const double no = double.NegativeInfinity;
        if (!Command(id) || a.Role == "player" || b.Role == "player" && id == "favour" || !Autonomy.Full(a) || !Autonomy.Acts(b)) return no;
        var verb = Verb(id);
        if (verb is "plan_date" or "wedding" && MeetingDay(w, a, b, id) == null) return no;
        bool Has(string trait) => Disposition.Has(a, trait);
        bool Wants(string kind) => a.Life!.Wants.Any(t => t.Kind == kind && t.Target == b.Id);
        if (verb == "make_amends") return b.Role == "player" ? no : 56;
        if (verb == "challenge_lie") return 46;
        if (verb == "apology_for") return Has("grudge-holder") ? no : Has("forgiving") || Wants("make_up") ? 46 : 30;
        if (verb == "keep_secret") return Has("gossip") ? no : 31;
        var bond = Life.BondOf(w, a.Id, b.Id);
        if (verb == "wedding" && bond is { Union: "engaged" } && !Works.Did(w, Key(a, b, "propose"))) return 54;
        if (verb == "propose" && bond != null && WantsMarriage(w, bond) && ReadyToPropose(w, a, b) &&
            !Works.Did(w, Key(a, b, "called-off"), 10) && toward.Trust >= 55 && toward.Closeness >= 55 && toward.Resentment < 30) return 52;
        if (verb == "plan_date" && bond is { Romance: "dating" or "partners" or "living", Union: null } &&
            (bond.KeptDates ?? 0) < 2 && !Works.Did(w, Key(a, b, "plan_date"), 4) && toward.Attraction >= 40 && toward.Friendship >= 30) return 43;
        // Spouses still get to ask each other out. Count from the last evening
        // together as well as the invitation, so there's no rush after the vows.
        if (verb == "plan_date" && bond is { Union: "married", MeetingId: null } && b.Role != "player" &&
            !Works.Did(w, Key(a, b, "evening"), 7) && !Works.Did(w, Key(a, b, "plan_date"), 7) &&
            toward.Attraction >= 40 && toward.Friendship >= 30 && mine.Attraction >= 40) return 43;
        if (Works.Did(w, "stories:lane", 2) || Works.Did(w, "teller:" + a.Id, 4) ||
            Works.Did(w, "stories:" + verb, 5)) return no;
        var romance = bond?.Romance;
        var trust = toward.Trust;
        double score = verb switch
        {
            "plan_date" when bond?.Union == null && toward.Attraction >= 40 && toward.Friendship >= 30 =>
                Wants("date") || Has("romantic") || romance == "dating" ? 44 : 33,
            "betray_secret" when Has("gossip") || Has("grudge-holder") => 40,
            "warn" when mine.Trust >= 32 && (Has("family-minded") || Has("anxious") || Has("gossip")) => 34,
            "introduce" when Has("generous") || Has("playful") || Has("gossip") => 30,
            "favour" when toward.Friendship >= 30 && trust >= 25 && toward.Resentment <= 35 &&
                (a.Needs.Purpose < 65 || a.Needs.Energy < 62 || Has("lazy")) => Has("lazy") ? 35 : 25,
            "tell_secret" when trust >= 30 && mine.Trust >= 35 && !Betrayed(w, a, b) &&
                Latest(a, b.Id, "tell_secret") == null => Has("anxious") || Has("gossip") ? 32 : 22,
            "lie" when (Has("vain") || Has("ambitious") || Has("playful")) && Latest(b, a.Id, "caught_lie") is not { Repaired: not true } => 23,
            "insult" when mine.Resentment >= 20 || Has("hot-headed") && mine.Friendship < 40 ||
                Has("grudge-holder") && Life.FeelingAbout(a, b.Id) < -8 => 36,
            _ => no
        };
        return score + 8 * Life.Hash(w, a.Id, b.Id + verb, w.Clock.Day);
    }
}
