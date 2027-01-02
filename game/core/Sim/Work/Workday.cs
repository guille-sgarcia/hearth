using System;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>The parts of a workday that aren't spent at the counter.</summary>
internal static class Workday
{
    internal const string Lunch = "Packed lunch";

    static double UseMinutes(string clip, double hold) => hold +
        Time.DEFAULT_TIMESCALE * (ObjectActions.ENTER_SECONDS[clip] + ObjectActions.EXIT_SECONDS[clip]);

    // Forecast the departure from the far end of the errand, not from
    // wherever the person was when they decided to go there.
    internal static bool Fits(World w, Agent a, CommuteJob job, Intent intent)
    {
        if (intent.ObjectId == null || w.Objects.FirstOrDefault(o => o.Id == intent.ObjectId) is not { } obj)
            return false;
        var offers = ObjectActions.OffersFor(obj);
        var offer = offers.FirstOrDefault(o => o.Id == intent.OfferId) ?? LiveOffers.Find(w, a, obj, intent.OfferId)
            ?? offers.FirstOrDefault(o => o.Verb == intent.Type) ?? offers.FirstOrDefault();
        if (offer == null) return false;
        var hold = ObjectActions.HoldIn(w, offer.Clip, Disposition.Stay(w, a, offer));
        if (offer.Clip == "bathe") hold /= 1 + HomePurse.HygieneBonus * HomePurse.Grade(w, obj.Id);
        var duration = UseMinutes(offer.Clip, hold);
        // Taking a snack out of the fridge queues the eating itself.
        if (offer.Clip == "snack") duration += UseMinutes("eat", 4);
        var spot = ObjectActions.ApproachOf(w, obj, a.Id, offer.Clip);
        var floor = obj.Story ?? 0;
        var there = Decisions.WalkMinutes(a, spot.X, spot.Z) +
            Actions.StairsBetween(new Spot(a.X, a.Z), a.Story ?? 0, new Spot(spot.X, spot.Z), floor) * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;
        // What is cooked is carried to the table and eaten there, and the table may be at the other end of the house.
        if (offer.Clip == "cook" && Actions.TableFor(w, a, obj) is { } table)
        {
            var seat = ObjectActions.ApproachOf(w, table.Object, a.Id, table.Offer.Clip);
            duration += UseMinutes(table.Offer.Clip, Disposition.Stay(w, a, table.Offer)) +
                (Math.Abs(seat.X - spot.X) + Math.Abs(seat.Z - spot.Z)) * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;
            spot = seat;
            floor = table.Object.Story ?? 0;
        }
        var due = Commute.Plan(w, a, job, afterUse: new Spot(spot.X, spot.Z), afterStory: floor).LeaveBy;
        return w.Clock.Minute + there + duration <= due;
    }

    static void LeaveHobby(World w, Agent a, Action act)
    {
        if (a.Role != "resident" || act.Stage != "hold" || act.Verb is "sleep" or "care" ||
            act.Clip is not ("sit" or "recline" or "work" or "dance" or "listen" or "watch" or "read" or "tidy" or "strum" or "admire" or "exercise") ||
            a.Queue is { Count: > 0 } || !Consent.Yields(a, Consent.Breaks.Wish) || a.Channels?.Hands != null || Commute.Today(w, a) is not { } job ||
            w.Clock.Minute < job.Start - 120 || w.Clock.Minute >= job.Start ||
            SocialModel.GroupOf(w, a.Id) != null || Channels.LiveTalk(a) != null ||
            w.Agents.Any(other => Channels.LiveTalk(other)?.PartnerId == a.Id) ||
            w.Clock.Minute < Commute.Plan(w, a, job).LeaveBy) return;
        // StopAction keeps the reservation until the normal exit is over.
        Actions.StopAction(w, a);
        a.ThinkAt = Life.Now(w);
        Autonomy.Note(w, a, new Intent { Type = "job", WorkplaceId = job.Site.Id }, $"Time to leave for the {job.Site.Name}");
    }

    // Walk if ready in time for it. Someone still at breakfast, tired or
    // caught in the rain can use the later cab deadline instead.
    internal static bool TimeToWalk(World w, Agent a, CommuteJob job)
    {
        if (!Autonomy.Full(a) || a.Needs.Hunger < 26 || a.Needs.Energy < 45) return false;
        var left = job.Start - w.Clock.Minute;
        var metres = Math.Abs(job.Site.UseX - a.X) + Math.Abs(a.Z) + Math.Abs(job.Site.UseZ);
        // (Along the pavement and straight over the road there is no corner to cut any more.)
        var spare = left - metres * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED - Commute.Corners(w);
        if (spare < 0 || spare > 7 + 10 * Needs.TraitAxis(a.Traits.Diligence, .5)) return false;
        return !Weathers.WeatherOf(w).Wet && a.Motives is not { Hygiene: < 20 };
    }

    // When a whole walk didn't fit, use spare time for a stretch on foot
    // instead of sitting in the break room: the car stops that much sooner.
    internal static double LastStop(World w, Agent a, CommuteAim aim, double from, double to, double seconds)
    {
        if (aim.Place != "work" || a.Role != "resident" || a.Commute?.Status != "going" ||
            !Autonomy.Full(a) || a.Needs.Hunger < 25 || Weathers.WeatherOf(w).Wet ||
            Commute.Today(w, a) is not { } job) return to;
        // (From the stop by the door they still go in, round a corner or two, and sit down to it.)
        var inside = Math.Abs(job.Site.UseX - to) + Math.Abs(job.Site.UseZ - Road.WaitZ(Road.North(job.Site.UseZ)));
        var left = job.Start - w.Clock.Minute - (seconds + inside / Actions.WALK_SPEED) * Time.DEFAULT_TIMESCALE;
        var extra = Math.Min(Math.Abs(to - from) - 2 * Road.SwerveX - 1, (left - 6) / (Time.DEFAULT_TIMESCALE *
            (1 / Actions.WALK_SPEED - 1 / Actions.RIDE_SPEED)));
        return extra > 5 ? to + Math.Sign(from - to) * extra : to;
    }

    internal static void Minute(World w, Agent a, double minute)
    {
        if (!Rhythm.On(w) || !Autonomy.Acts(a)) return;
        if (a.Action is { Type: "use" } act) LeaveHobby(w, a, act);
        if (a.Action?.Type == "shift" && a.Motives is { } side)
        {
            // Eat in the hands channel, so a break neither loses the current
            // wage block nor claims a fridge across town.
            if (a.Needs.Hunger < 39 && a.Channels?.Hands == null && a.Queue is not { Count: > 0 })
            {
                Actions.TakePlate(a, Lunch, a.Action.WorkplaceId!);
                a.Life!.Lunch = w.Clock.Day;
            }
            // A ten-minute paid break every two hours. Wash up and catch up
            // with colleagues; leave the real evening outing for after work.
            if (minute % 120 < 10)
            {
                if (side.Hygiene < 40) side.Hygiene += 1.8;
                if (side.Fun < 38) side.Fun += 1.4;
                if (a.Needs.Social < 40) a.Needs.Social += .65;
            }
            return;
        }
        if (w.Clock.Minute is < 360 or >= 1320 || !OnFoot(a)) return;
        // Not only commuters: a neighbour going to the shops can stop too.
        // Saying good morning in the kitchen shouldn't prevent a greeting
        // on the street. One of each before lunch, then one on the way home.
        var indoors = Weathers.IsSheltered(a.X, a.Z);
        var greeting = w.Clock.Minute >= 720 ? "homeward:" : indoors ? "breakfast:" : "morning:";
        if (Works.Did(w, greeting + a.Id) || SocialModel.GroupOf(w, a.Id) != null) return;
        foreach (var b in w.Agents)
        {
            if (a == b || !OnFoot(b) || !Sight.Between(a, b, indoors ? 4 : 5) ||
                Works.Did(w, greeting + b.Id) || SocialStories.NeedsSpace(w, a, b) || Headway.Avoids(w, a, b.Id) || Headway.Avoids(w, b, a.Id) ||
                SocialModel.GroupOf(w, b.Id) != null || SocialStories.ReservedHour(w, a) || SocialStories.ReservedHour(w, b) ||
                SocialModel.Feelings(w, a.Id, b.Id).Resentment >= 30) continue;
            if (a.HouseholdId != b.HouseholdId && indoors &&
                !Households.IsGuest(w, a.Id, b.HouseholdId!) && !Households.IsGuest(w, b.Id, a.HouseholdId!)) continue;
            SocialModel.FormGroup(w, new() { a.Id, b.Id }, "stand", "chat", a.Id, b.Id, 5);
            Stop(a, b);
            Stop(b, a);
            break;
        }

        static bool OnFoot(Agent p) => p.Action is { Type: "go", EventId: null, Next.Type: "idle" or "arrive" or "board" or "visit" or "use" } &&
            p.Action.Next.Verb is not ("sleep" or "care") && p.Needs.Energy > 25 &&
            p.Role == "resident" && Autonomy.Full(p) && p.SocialCooldown <= 0 && p.Queue is not { Count: > 0 } &&
            Channels.LiveTalk(p) == null && !Road.On(p.X, p.Z) && p.Needs.Hunger > 22 && !Live.TalkedOut(p);

        void Stop(Agent who, Agent friend)
        {
            var destination = who.Action?.Next?.Aim?.Place;
            Works.Note(w, greeting + who.Id);
            Channels.Place(Channels.EnsureChannels(who), new Action
                { Type = "talk", Stage = "greeting", PartnerId = friend.Id, Remaining = 5 });
            Channels.Mirror(who);
            Autonomy.Note(w, who, new Intent { Type = "seek", PartnerId = friend.Id },
                $"Stopped to greet {Life.First(friend)}" + (destination == "work" ? " on the way to work" :
                    destination == "home" ? " on the way home" : ""));
        }
    }
}
