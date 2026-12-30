using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Limits apply to free choices only. Orders, essential meals and a last
/// chance to meet a depleted need don't use up a day off.</summary>
public static class Leisure
{
    static string? Activity(Intent i) => i.OfferId switch
    {
        "cook" or "cook-out" or "cook-meal" or "cook-family" or "cook-angry" or "cook-quick" => "kitchen",
        "read" or "listen" or "watch" or "dance" or "write" or "paint" or "sing" or "exercise" or
        "carve" or "computer" or "day-walk" or "relax" or "sofa-chat" => i.OfferId,
        _ when i.Type == "visit" => "visit",
        _ => null
    };

    static string Key(Agent a, string activity, int n) => $"leisure:{a.Id}:{activity}:{n}";

    internal static bool Spent(World w, Agent a, Intent i)
    {
        if (!Rhythm.On(w) || w.LifeOff || Activity(i) is not { } activity) return false;
        if (i.Type == "fun" && a.Motives?.Fun < 20) return false;
        return Works.Did(w, Key(a, activity, activity == "kitchen" ? 2 : 1));
    }

    internal static void Start(World w, Agent a, Intent i)
    {
        if (!Rhythm.On(w) || w.LifeOff || Activity(i) is not { } activity) return;
        var first = Key(a, activity, 1);
        Works.Note(w, Works.Did(w, first) ? Key(a, activity, 2) : first);
    }

    internal static void Weekend(World w, Agent a, Weather sky, Action<double, Intent> consider)
    {
        if (!Rhythm.On(w) || w.LifeOff || a.Role != "player" || !Autonomy.Full(a) ||
            w.Clock.Minute is < 510 or > 1080 || a.Needs.Hunger < 34 || a.Needs.Energy < 35) return;
        var winter = Seasons.SeasonIndex(w.Clock.Day, w.Town!.SeasonDays) == 3;
        var outside = !sky.Wet && !winter;
        var project = Life.Hash(w, a.Id, "day-project", w.Clock.Day);
        if (Households.VisitingHours(w.Clock.Minute) && a.SocialCooldown <= 0)
        {
            foreach (var other in w.Agents)
            {
                if (other.HouseholdId == a.HouseholdId || !Commute.AtHome(other) || SocialStories.NeedsSpace(w, a, other) ||
                    SocialModel.Feelings(w, a.Id, other.Id).Friendship < 30 || Households.IsGuest(w, a.Id, other.HouseholdId)) continue;
                consider((outside ? 84 : 109) + Life.Hash(w, a.Id, other.Id, w.Clock.Day) * 20,
                    new Intent { Type = "visit", HostHouseholdId = other.HouseholdId });
            }
        }
        if (outside && w.Clock.Minute < 990)
            consider(108, new Intent { Type = "walk", OfferId = "day-walk" });
        foreach (var o in w.Objects)
        {
            if (o.ChunkId != a.HomeChunkId || o.Unreachable == true || ObjectActions.ReservedBy(w, o.Id, a.Id)) continue;
            var offer = ObjectActions.FixtureOf(o) switch
            {
                "desk" => project < 0.5 ? "write" : "paint",
                "counter" when project >= 0.5 => "carve",
                "stereo" when project < 0.5 => "sing",
                _ => null
            };
            if (offer != null && LiveOffers.Find(w, a, o, offer) != null)
                consider(outside ? 72 : 120, Intent.Use("work", o.Id, offer));
        }
    }
}
