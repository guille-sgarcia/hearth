using System;
using System.Linq;

namespace Hearth.Core.Sim;

public sealed record MeetingReminder(string EventId, string Line);

public static partial class SocialStories
{
    static string Location(TownEvent item) => item.Covered ? "under the pavilion" : "on the Green";

    internal static void Cover(World w, TownEvent item)
    {
        if (item.Covered && item.Place == "the pavilion") return;
        item.Covered = true;
        item.Place = "the pavilion";
        // A half-spoken ceremony resumes once everyone reaches shelter.
        w.Life?.Moments?.RemoveAll(m => m.EventId == item.Id && m.Kind == "vows");
        (item.X, item.Z, item.Radius) = (Happenings.PAVILION.X, Happenings.PAVILION.Z, 3.6);
        w.Town!.Revision++;
        if (w.Agents.Any(a => a.Role == "player" && (a.Id == item.HostId || item.Invited?.Contains(a.Id) == true)))
            Actions.Notify(w, $"{item.Title} has moved under the pavilion.");
    }

    public static MeetingReminder? Reminder(World w)
    {
        if (w.Life == null || w.LifeOff || w.Clock.Minute is < 1035 or >= 1260) return null;
        var me = w.Agents.FirstOrDefault(a => a.Role == "player");
        if (me == null || Autonomy.Full(me)) return null;
        foreach (var pair in w.Life.Bonds)
        {
            if (pair.A != me.Id && pair.B != me.Id || pair.MeetingId == null ||
                Happenings.EventById(w, pair.MeetingId) is not { State: "on" or "planned" } item ||
                item.Day != w.Clock.Day || me.Action?.EventId == item.Id) continue;
            return new(item.Id, $"{item.Title} · {Time.FormatClock(item.Start)} · {item.Place}");
        }
        return null;
    }

    public static bool GoToIt(World w, string eventId)
    {
        if (Reminder(w)?.EventId != eventId || Happenings.EventById(w, eventId) is not { } item) return false;
        var me = w.Agents.First(a => a.Role == "player");
        SocialModel.DropMember(w, me.Id);
        Actions.CancelAction(w, me);
        Actions.BeginEvent(w, me, new Intent { Type = "event", EventId = item.Id });
        if (me.Action is { Type: "go" } walk) walk.EventId = item.Id;
        return me.Action?.EventId == item.Id;
    }

    static double? MeetingDay(World w, Agent a, Agent b, string kind)
    {
        var wedding = Verb(kind) == "wedding";
        var chosen = kind is "wedding:3" or "wedding:4" or "wedding:5";
        int first = chosen ? kind[^1] - '0' : wedding ? 3 + (int)(Life.Hash(w, a.Id, b.Id + "ceremony", w.Clock.Day) * 3) : 1;
        for (int n = 0; n < (wedding && !chosen ? 3 : 1); n++)
        {
            var day = w.Clock.Day + (wedding ? 3 + (first - 3 + n) % 3 : 1);
            if (w.Town?.Events.Any(e => (e.HostId == a.Id || e.HostId == b.Id || wedding && e.Kind == "wedding") &&
                e.Day == day && e.State is "on" or "planned") != true) return day;
        }
        return null;
    }

    internal static bool ReservedHour(World w, Agent a) => WeddingReception.WithPartner(w, a) || Appointment(w, a) != null;

    internal static TownEvent? Appointment(World w, Agent a)
    {
        if (w.LifeOff || w.Life == null || !Autonomy.Full(a) || w.Clock.Minute is < 960 or >= 1260) return null;
        if (WeddingReception.WithPartner(w, a)) return null;
        var now = Life.Now(w);
        TownEvent? invitation = null;
        foreach (var pair in w.Life.Bonds)
        {
            if (pair.MeetingId == null || Happenings.EventById(w, pair.MeetingId) is not { State: "planned" or "on" } item) continue;
            var couple = pair.A == a.Id || pair.B == a.Id;
            if (item.Kind == "wedding" && (WeddingReception.Urgent(a) || a.Action?.Type == "shift" ||
                Commute.WorkTrip(a.Action))) continue;
            if (!couple && (item.Kind != "wedding" || item.Invited?.Contains(a.Id) != true)) continue;
            if (!couple && (a.Needs.Hunger < 18 || a.Needs.Energy < 15)) continue;
            var distance = Math.Abs(a.X - item.X) + Math.Abs(a.Z - item.Z);
            var lead = Math.Clamp(distance * 1.3 + 20, couple ? 70 : 40, 120);
            if (item.StartsAt - now > lead || now >= item.EndsAt) continue;
            if (couple) return item;
            invitation ??= item;
        }
        return invitation;
    }

    static void Prepare(World w, TownEvent item, Agent first, Agent second)
    {
        if (item.StartsAt - Life.Now(w) > 120) return;
        var season = Seasons.SeasonDaysOf(w);
        var fairStart = w.Town?.FairStart == true;
        if (!item.Covered && (item.State == "planned" || item.Kind == "wedding") &&
            (Weathers.WeatherAt(w.Seed, item.Day, item.State == "planned" ? item.Start : w.Clock.Minute, season, fairStart) is { Wet: true } or { Kind: "snow" } ||
             Seasons.TemperatureAt(w.Seed, item.Day, item.Start, season, fairStart) < -4))
        {
            Cover(w, item);
        }
        foreach (var p in w.Agents)
        {
            if (p != first && p != second && item.Kind != "wedding") continue;
            if (p.Role == "player" && !Autonomy.PlayingSelf(p) || p.Queue is { Count: > 0 } || !Consent.Yields(p, Consent.Breaks.Wish) || Appointment(w, p) != item) continue;
            var act = p.Channels?.Posture ?? p.Action;
            if (act == null || act.EventId == item.Id || act.Next?.Label == $"To {Happenings.Named(w, item)}") continue;
            if (p.Needs.Hunger < (act.Type == "use" ? 30 : Hunger.COMPANY + Hunger.LONG_WAY) && Hunger.Eating(w, p)) continue;
            // (The meal before they leave, see Decisions.MealBefore: a plate begun is finished while that does not make them late.)
            var spare = item.StartsAt - Life.Now(w) - Decisions.WalkMinutes(p, item.X, item.Z);
            if (p.Needs.Hunger < 75 && (act.Type == "use" && act.Verb == "eat" ? spare > (act.Remaining ?? 0) :
                act.Next?.Verb == "eat" ? spare > Decisions.MEAL_MINUTES - 10 :
                act.Label == Actions.WAIT_FOR_KITCHEN && spare > Decisions.MEAL_MINUTES)) continue;
            SocialModel.DropMember(w, p.Id);
            Actions.CancelAction(w, p);
            p.ThinkAt = Life.Now(w);
        }
    }

    static void AfterMiss(World w, PairBond pair, Agent a, Agent b, bool noGuests)
    {
        var names = $"{Life.First(a)} and {Life.First(b)}";
        if (a.Role == "player" || b.Role == "player")
        {
            pair.Rebooked = true;
            var why = noGuests ? "No guests came to the wedding." : "You missed each other at the wedding.";
            Life.Tell(w, $"{why} You're still engaged. Choose another day together.", new() { a.Id, b.Id }, true, "wedding_postponed", 75);
            return;
        }
        if (pair.Rebooked != true && a.Role != "player" && b.Role != "player" && Autonomy.Full(a) && Autonomy.Full(b) &&
            MeetingDay(w, a, b, "wedding") is double day &&
            Happenings.HostGathering(w, a.Id, "wedding", $"{names}'s wedding", day, 1080, 1260,
                "cinder-green", w.Agents.Select(p => p.Id)) is { } retry)
        {
            pair.MeetingId = retry.Id;
            pair.Rebooked = true;
            var line = noGuests ? "Let's ask them again. I want our friends there." : "I still want to marry you. Can we try again?";
            Life.Tell(w, FormattableString.Invariant($"{names} talked it over: “{line}” Vows on day {day:0} at six."), new() { a.Id, b.Id }, true, "wedding_rebooked", 70);
            return;
        }
        pair.Union = null;
        pair.Rebooked = null;
        Works.Note(w, Key(a, b, "called-off"));
        Life.Tell(w, $"{names} called off the wedding. “We need a little more time.”", new() { a.Id, b.Id }, true, "wedding_off", 80);
    }
}
