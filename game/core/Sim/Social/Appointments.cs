using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    static double? MeetingDay(World w, Agent a, Agent b, string kind)
    {
        var wedding = kind == "wedding";
        int first = wedding ? 3 + (int)(Life.Hash(w, a.Id, b.Id + "ceremony", w.Clock.Day) * 3) : 1;
        for (int n = 0; n < (wedding ? 3 : 1); n++)
        {
            var day = w.Clock.Day + (wedding ? 3 + (first - 3 + n) % 3 : 1);
            if (w.Town?.Events.Any(e => (e.HostId == a.Id || e.HostId == b.Id) &&
                e.Day == day && e.State is "on" or "planned") != true) return day;
        }
        return null;
    }

    internal static bool ReservedHour(World w, Agent a) => WeddingReception.WithPartner(w, a) || Appointment(w, a) != null;

    internal static TownEvent? Appointment(World w, Agent a)
    {
        if (w.LifeOff || w.Life == null || !Autonomy.Full(a) || w.Clock.Minute is < 960 or >= 1260) return null;
        var now = Life.Now(w);
        foreach (var pair in w.Life.Bonds)
        {
            if (pair.MeetingId == null || Happenings.EventById(w, pair.MeetingId) is not { State: "planned" or "on" } item) continue;
            var couple = pair.A == a.Id || pair.B == a.Id;
            if (item.Kind == "wedding" && WeddingReception.Urgent(a)) continue;
            if (!couple && (item.Kind != "wedding" || item.Invited?.Contains(a.Id) != true)) continue;
            if (!couple && (a.Needs.Hunger < 18 || a.Needs.Energy < 15)) continue;
            var distance = Math.Abs(a.X - item.X) + Math.Abs(a.Z - item.Z);
            var lead = Math.Clamp(distance * 1.3 + 20, couple ? 70 : 40, 120);
            if (item.StartsAt - now <= lead && now < item.EndsAt) return item;
        }
        return null;
    }

    static void Prepare(World w, TownEvent item, Agent first, Agent second)
    {
        if (item.StartsAt - Life.Now(w) > 120) return;
        var season = Seasons.SeasonDaysOf(w);
        if (item.State == "planned" && !item.Covered &&
            (Weathers.WeatherAt(w.Seed, item.Day, item.Start, season) is { Wet: true } or { Kind: "snow" } ||
             Seasons.TemperatureAt(w.Seed, item.Day, item.Start, season) < -4))
        {
            item.Covered = true;
            (item.X, item.Z, item.Radius) = (Happenings.PAVILION.X, Happenings.PAVILION.Z, 3.6);
            w.Town!.Revision++;
        }
        foreach (var p in w.Agents)
        {
            if (p != first && p != second && item.Kind != "wedding") continue;
            if (p.Role == "player" && !Autonomy.PlayingSelf(p) || p.Queue is { Count: > 0 } || Appointment(w, p) != item) continue;
            var act = p.Channels?.Posture ?? p.Action;
            if (act == null || act.EventId == item.Id || act.Next?.Label == $"To {Happenings.Named(w, item)}") continue;
            if (act.Type == "use" && act.Verb == "eat" && p.Needs.Hunger < 30) continue;
            SocialModel.DropMember(w, p.Id);
            Actions.CancelAction(w, p);
            p.ThinkAt = Life.Now(w);
        }
    }

    static void AfterMiss(World w, PairBond pair, Agent a, Agent b, bool noGuests)
    {
        var names = $"{Life.First(a)} and {Life.First(b)}";
        if (pair.Rebooked != true && a.Role != "player" && b.Role != "player" && Autonomy.Full(a) && Autonomy.Full(b) &&
            MeetingDay(w, a, b, "wedding") is double day &&
            Happenings.HostGathering(w, a.Id, "wedding", $"{names}'s wedding", day, 1080, 1260,
                "cinder-green", w.Agents.Select(p => p.Id)) is { } retry)
        {
            pair.MeetingId = retry.Id;
            pair.Rebooked = true;
            var line = noGuests ? "Let's ask them again. I want our friends there." : "I still want to marry you. Can we try again?";
            Life.Tell(w, $"{names} talked it over: “{line}” Vows on day {day:0} at six.", new() { a.Id, b.Id }, true, "wedding_rebooked", 70);
            return;
        }
        pair.Union = null;
        pair.Rebooked = null;
        Works.Note(w, Key(a, b, "called-off"));
        Life.Tell(w, $"{names} called off the wedding. “We need a little more time.”", new() { a.Id, b.Id }, true, "wedding_off", 80);
    }
}
