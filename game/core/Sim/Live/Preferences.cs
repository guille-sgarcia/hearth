using System;
using System.Linq;

namespace Hearth.Core.Sim;

public sealed partial record Disposition
{
    public string Motive => Id switch
    {
        "jealous" => "Needs to know where they stand with the people they love.",
        "hot-headed" => "Burns off a bad mood and won't let a slight pass.",
        "romantic" => "Makes time for a sweetheart, even on a busy day.",
        "loner" => "Likes quiet time and short conversations.",
        "ambitious" => "Wants the next job up and puts in the hours for it.",
        "lazy" => "Would rather put their feet up than start another job.",
        "generous" => "Likes to send a neighbor home with something warm.",
        "gossip" => "Wants to hear the news before the rest of the lane.",
        "bookish" => "There's always another chapter to get through.",
        "outdoorsy" => "Feels cooped up indoors.",
        "family-minded" => "Wants everyone home around the same table.",
        "vain" => "Likes to be seen at their best.",
        "forgiving" => "Would rather make the first move than lose a friend.",
        "grudge-holder" => "Keeps busy rather than face someone who hurt them.",
        "playful" => "Looks for a laugh or a bit of music.",
        _ => "A quiet spot close to home feels safer."
    };

    public static bool Has(Agent a, string trait) => a.Life?.Traits?.Contains(trait) == true &&
        (trait != "romantic" || Grown.Is(a));

    // A lingering bath, a long call or a letter rewritten three times. This is
    // decided on the way there, so a saved walk keeps its intended duration.
    internal static double Stay(World w, Agent a, ObjectOffer offer)
    {
        if (!Rhythm.On(w) || w.Clock.Minute is < 1020 or >= 1275 || a.Needs.Hunger < 40 || a.Needs.Energy < 30 ||
            !Autonomy.Full(a) || a.Role == "player" && !Autonomy.PlayingSelf(a)) return offer.Hold;
        return offer.Clip switch
        {
            "call" when Has(a, "jealous") => 32,
            "call" when Has(a, "forgiving") => 24,
            "bathe" or "soak" when Has(a, "vain") => 30,
            "work" when offer.Id == "trait:forgiving" => 32,
            _ => offer.Hold
        };
    }

    // A free evening changes where people go and whom they make time for, even if
    // their personal activity is spent. These are ordinary offers anyone can order.
    void Evening(World w, Agent a, Action<double, Intent> consider)
    {
        var (fixture, action, intent) = Id switch
        {
            "lazy" => ("bed", "relax", "comfort"),
            "hot-headed" => ("bed", "exercise", "fun"),
            "vain" => ("tub", "wash-up", "wash"),
            "gossip" => ("lounge", "sofa-chat", "social"),
            "grudge-holder" => ("desk", "write", "work"),
            "jealous" or "forgiving" => ("phone", "chat", "social"),
            _ => ("", "", "")
        };
        if (fixture == "") return;
        foreach (var obj in w.Objects)
        {
            if (obj.ChunkId != a.HomeChunkId || ObjectActions.FixtureOf(obj) != fixture || obj.Unreachable == true ||
                ObjectActions.ReservedBy(w, obj.Id, a.Id) || a.Life?.Used?.ContainsKey(obj.Id) == true &&
                Life.Now(w) - a.Life.Used[obj.Id] < 120) continue;
            if (!ObjectActions.OffersFor(obj).Any(o => o.Id == action) && LiveOffers.Find(w, a, obj, action) == null) continue;
            consider(64, Intent.Use(intent, obj.Id, action));
        }
    }

    // Ordinary choices, even on days when their signature pastime has already been used.
    // Routine pulls decay for recently used pieces and never compete with a meal in a crisis.
    public double Preference(World w, Agent a, Intent i, SimObject? obj, Agent? other)
    {
        if (i.OfferId?.StartsWith("trait:", StringComparison.Ordinal) == true) return Bias(i);
        if (i.OfferId == Club.GO_ID) return w.Clock.Minute < 17 * 60 ? 0 : Club.Pull(Id);
        var fixture = obj == null ? "" : ObjectActions.FixtureOf(obj);
        var sameHome = other?.HouseholdId == a.HouseholdId;
        if (other != null && Life.RomanceOf(w, a.Id, other.Id) == "ex") return Id == "grudge-holder" ? -55 : -12;
        var partner = other != null && Life.Together(w, a.Id, other.Id);
        var hurt = other != null && Life.FeelingAbout(a, other.Id) < -5;
        var away = obj != null && obj.ChunkId != a.HomeChunkId;
        var preference = Id switch
        {
            "jealous" when other != null => partner ? 60 : Life.PartnerOf(w, a.Id) == null ? 30 : -35,
            "jealous" when fixture == "phone" => 58,
            "hot-headed" when i.OfferId is "exercise" or "dance" or "cook-angry" || fixture == "stereo" => 42,
            "hot-headed" when hurt => 42,
            "romantic" when other != null && LifeStages.RomanceFits(w, a, other) =>
                partner ? 52 : Life.Taken(w, a.Id, other.Id) ? -12 : 34,
            "romantic" when i.OfferId == "write" || fixture == "stereo" => 50,
            "loner" when i.OfferId == "read" || fixture == "lounge" => 38,
            "loner" when i.Type is "event" or "visit" or "social" => -32,
            "ambitious" when fixture == "desk" && i.Type == "work" => 46,
            "lazy" when i.OfferId == "relax" || fixture is "lounge" or "television" && i.Type is "fun" or "comfort" => 45,
            "generous" when i.OfferId == "cook-family" => 50,
            "generous" when i.Type == "visit" || i.OfferId is "cook" or "cook-out" => 36,
            "generous" when other != null && (other.Needs.Hunger < 50 || other.Life?.Feeling?.Name == "sad") => 45,
            "gossip" when i.Type is "event" or "visit" || i.OfferId == "sofa-chat" => 30,
            "gossip" when other != null => other.Needs.Social < 65 || SocialModel.Feelings(w, other.Id, a.Id).Friendship >= 48
                ? 60 : -18,
            "bookish" when i.OfferId is "read" or "study" || i.Type == "study" => 54,
            "outdoorsy" when i.Type == "event" || fixture is "grill" or "bench" || obj != null && away && !Weathers.IsSheltered(obj.X, obj.Z) => 60,
            "outdoorsy" when other != null => Weathers.IsSheltered(other.X, other.Z) ? -18 : 32,
            "outdoorsy" when fixture is "television" or "desk" => -28,
            "family-minded" when i.OfferId is "cook-family" or "baby-play" || i.Type == "care" => 55,
            "family-minded" when other != null => sameHome || SocialModel.IsKin(w, a.Id, other.Id) ? 43 : -18,
            "family-minded" when fixture == "table" && !away && a.Needs.Hunger < 90 => 44,
            "family-minded" when !away && (fixture == "phone" || i.OfferId is "cook" or "tidy") => 40,
            "vain" when i.Type == "wash" && Needs.MotiveLevelsOf(a).Hygiene < 95 => fixture == "tub" ? 60 : 48,
            "vain" when i.Type == "event" => 25,
            "forgiving" when other != null => hurt || SocialModel.Feelings(w, other.Id, a.Id).Resentment >= 25 ? 60 : 16,
            "forgiving" when i.Type == "visit" || fixture == "phone" => 50,
            "grudge-holder" when hurt => -62,
            "grudge-holder" when i.OfferId is "write" or "work" => 54,
            "playful" when fixture is "stereo" or "radio" or "guitar" or "chess" || i.OfferId == "computer" => 45,
            "anxious" when away || i.Type == "event" || other != null && !sameHome => -35,
            "anxious" when fixture is "lounge" or "bookcase" || sameHome => 38,
            _ => Bias(i)
        };
        if (preference <= 0) return preference;
        if (a.Needs.Hunger < 30 || a.Needs.Energy < 25 || Rhythm.NightHours(w.Clock.Minute)) return preference * 0.15;
        if (obj != null && a.Life?.Used?.TryGetValue(obj.Id, out var at) == true && Life.Now(w) - at < 120) return 0;
        return preference;
    }

    internal int SocialBias(World w, Agent a, Agent b, string id)
    {
        bool Kin() => a.HouseholdId == b.HouseholdId || SocialModel.IsKin(w, a.Id, b.Id);
        return Id switch
        {
            "jealous" when Life.Together(w, a.Id, b.Id) => id == "confide" ? 19 : id == "joke" ? -12 : 0,
            "hot-headed" => id == "argue" ? 22 : id == "apology" ? -12 : 0,
            "romantic" => id is "fond" or "kiss" ? 12 : id == "argue" ? -8 : 0,
            "loner" => id == "chat" ? 12 : id == "walk" ? -12 : 0,
            "ambitious" => id.StartsWith("opening:", StringComparison.Ordinal) ? 22 : id == "kind" ? 5 : 0,
            "lazy" => id is "sit" or "meal" ? 16 : id == "walk" ? -16 : 0,
            "generous" => id == "gift" && !Works.Did(w, "gift:" + a.Id, 3) ? 18 : id == "kind" ? 9 : 0,
            "gossip" => id == "confide" ? 20 : id == "chat" ? 9 : 0,
            "bookish" => id == "confide" ? 10 : id == "play" ? -10 : 0,
            "outdoorsy" => id == "walk" ? 16 : id == "sit" ? -12 : 0,
            "family-minded" when Kin() => id is "meal" or "play" ? 20 : id == "kind" ? 10 : 0,
            "vain" => id == "joke" ? 7 : id == "confide" ? -10 : 0,
            "forgiving" => id == "apology" ? 22 : id == "argue" ? -18 : id == "kind" ? 7 : 0,
            "grudge-holder" => id == "apology" ? -25 : id == "argue" ? 12 : 0,
            "playful" => id is "play" or "joke" ? 15 : 0,
            "anxious" => id == "confide" && Kin() ? 17 : id == "walk" ? -10 : 0,
            _ => 0
        };
    }
}
