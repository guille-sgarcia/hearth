using System;

namespace Hearth.Core.Sim;

/// <summary>The parts of a workday that aren't spent at the counter.</summary>
internal static class Workday
{
    // Walk if ready in time for it. Someone still at breakfast, tired or
    // caught in the rain can use the later cab deadline instead.
    internal static bool TimeToWalk(World w, Agent a, CommuteJob job)
    {
        if (!Autonomy.Full(a) || a.Needs.Hunger < 26 || a.Needs.Energy < 45) return false;
        var left = job.Start - w.Clock.Minute;
        var metres = Math.Abs(job.Site.UseX - a.X) + Math.Abs(a.Z) + Math.Abs(job.Site.UseZ);
        var spare = left - metres * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;
        if (spare < -3 || spare > 7 + 10 * Needs.TraitAxis(a.Traits.Diligence, .5)) return false;
        return !Weathers.WeatherOf(w).Wet && a.Motives is not { Hygiene: < 20 };
    }

    // When a whole walk didn't fit, use spare time for a stretch on foot
    // instead of sitting in the break room. Only change the final straight leg.
    internal static void LastStop(World w, Agent a, CommuteAim aim, System.Collections.Generic.List<Spot> stops)
    {
        if (aim.Place != "work" || a.Role != "resident" || a.Commute?.Status != "going" ||
            !Autonomy.Full(a) || a.Needs.Hunger < 25 || Weathers.WeatherOf(w).Wet ||
            Commute.Today(w, a) is not { } job || stops.Count == 0) return;
        var left = job.Start - w.Clock.Minute;
        var last = new Spot(a.X, a.Z);
        foreach (var stop in stops)
        {
            left -= double.Hypot(stop.X - last.X, stop.Z - last.Z) * Time.DEFAULT_TIMESCALE / Actions.RIDE_SPEED;
            last = stop;
        }
        var from = stops.Count > 1 ? stops[^2].X : a.X;
        var extra = Math.Min(Math.Abs(last.X - from) - 1, (left - 11) / (Time.DEFAULT_TIMESCALE *
            (1 / Actions.WALK_SPEED - 1 / Actions.RIDE_SPEED)));
        if (extra > 5) stops[^1] = new Spot(last.X + Math.Sign(from - last.X) * extra, last.Z);
    }

    internal static void Minute(World w, Agent a, double minute)
    {
        if (!Rhythm.On(w) || !Autonomy.Acts(a)) return;
        if (a.Action?.Type == "shift" && a.Motives is { } side)
        {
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
        if (w.Clock.Minute is < 360 or >= 660 || !OnFoot(a) ||
            Works.Did(w, "morning:" + a.Id) || Weathers.IsSheltered(a.X, a.Z)) return;
        foreach (var b in w.Agents)
        {
            if (a == b || !OnFoot(b) || !Sight.Between(a, b, 2.4) || Weathers.IsSheltered(b.X, b.Z) ||
                Works.Did(w, "morning:" + b.Id) || SocialStories.NeedsSpace(w, a, b) ||
                SocialModel.GroupOf(w, a.Id) != null || SocialModel.GroupOf(w, b.Id) != null ||
                SocialModel.Feelings(w, a.Id, b.Id).Friendship < 12) continue;
            SocialModel.FormGroup(w, new() { a.Id, b.Id }, "stand", "chat", a.Id, b.Id, 5);
            Stop(a, b);
            Stop(b, a);
            break;
        }

        static bool OnFoot(Agent p) => p.Role == "resident" && Autonomy.Full(p) && p.SocialCooldown <= 0 &&
            p.Action is { Type: "go", Next: { Aim.Place: "work" } } && p.Queue is not { Count: > 0 } &&
            Channels.LiveTalk(p) == null && p.Needs.Hunger > 18 && !Live.TalkedOut(p);

        void Stop(Agent who, Agent friend)
        {
            Works.Note(w, "morning:" + who.Id);
            Channels.Place(Channels.EnsureChannels(who), new Action
                { Type = "talk", Stage = "greeting", PartnerId = friend.Id, Remaining = 5 });
            Channels.Mirror(who);
            Autonomy.Note(w, who, new Intent { Type = "seek", PartnerId = friend.Id },
                $"Met {Life.First(friend)} on the way to work");
        }
    }
}
