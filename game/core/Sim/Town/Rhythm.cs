using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// A believable day for everyone acting independently (<see cref="TownState.Rhythm"/>). The sim's needs
/// were tuned for a compressed day of short sleeps; with this on, a resident:
/// <list type="bullet">
/// <item>sleeps through the night once in bed after nine, until a wake time set by their work,
/// the weekend and whether they are a night owl;</item>
/// <item>gets hungry, lonely and bored more slowly asleep, and tires more slowly awake;</item>
/// <item>takes a lunch break at work, and keeps a little company on the job.</item>
/// </list>
/// It only adds to what the needs already do, through the town's tick, so it costs one pass over
/// the people a substep.
/// </summary>
public static class Rhythm
{
    /// <summary>Need given back each sim minute asleep at night (the decay is 0.16, 0.07, 0.09, 0.06, 0.08).</summary>
    const double SLEEP_HUNGER = 0.145, SLEEP_SOCIAL = 0.06, SLEEP_FUN = 0.08, SLEEP_HYGIENE = 0.04, SLEEP_PURPOSE = 0.07;
    /// <summary>Energy given back each sim minute awake (the decay is 0.1).</summary>
    internal const double AWAKE_ENERGY = 0.042;
    /// <summary>Hunger given back each sim minute awake (the decay is 0.16): three meals and lunch a day.</summary>
    internal const double AWAKE_HUNGER = 0.04;
    /// <summary>Company on the job each sim minute of a shift (social decays 0.07).</summary>
    const double SHIFT_SOCIAL = 0.075;

    public static bool On(World world) => world.Town?.Rhythm == true;

    static double Wrap(double minute) => ((minute % 1440) + 1440) % 1440;

    /// <summary>Bedtime: a sleep that starts in these hours lasts until the wake time.</summary>
    public static bool NightHours(double minute)
    {
        var m = Wrap(minute);
        return m >= 21 * 60 || m < 4.5 * 60;
    }

    static uint HashOf(string id)
    {
        uint h = 2166136261;
        foreach (var ch in id) h = unchecked((h ^ ch) * 16777619);
        return h;
    }

    /// <summary>The minute of the day this person gets up on `day`: before their shift, later at weekends and for night owls.</summary>
    public static double WakeMinute(World world, Agent agent, double day)
    {
        if (Upbringing.Waking(world, agent, day) is { } up) return up;
        var lean = HashOf(agent.Id) % 45;
        var job = Commute.Schedule(world, agent);
        if (job != null && Town.WorkDay(job.Site.CareerId, day))
        {
            var wake = job.Start - 100 - lean / 2;
            // A long cab ride shouldn't take the time set aside for breakfast.
            // Base this on the door, not on where the person was at bedtime.
            if (On(world) && agent.Role == "resident" && Autonomy.Full(agent))
            {
                var door = Commute.HomeDoor(agent);
                var across = Math.Abs(door.X - job.Site.DoorX);
                if (across > Commute.WALK_WHEN_FAIR)
                    wake -= Math.Min(30, Math.Ceiling((across - Commute.WALK_WHEN_FAIR) / 3));
            }
            // Allow for previous turns and getting in and out of the bathroom
            // when housemates have only one place to wash.
            if (On(world) && Households.HouseholdById(world, agent.HouseholdId) is { MemberIds.Count: > 1 } home)
            {
                var turn = 0;
                foreach (var o in world.Objects)
                {
                    if (o.ChunkId != agent.HomeChunkId || o.Unreachable == true ||
                        ObjectActions.FixtureOf(o) is not ("shower" or "sink" or "tub")) continue;
                    if (turn > 0) { turn = 0; break; }
                    turn = o.Kind == "shower" ? 20 : 10;
                }
                wake -= Math.Min(2, home.MemberIds.Count - 1) * turn;
            }
            return Math.Max(3.5 * 60, wake);
        }
        var weekend = Calendar.WeekdayIndex(day) >= 5;
        return 6.5 * 60 + lean + (weekend ? 60 : 0) + (agent.Traits.NightOwl ? 80 : 0);
    }

    /// <summary>Minutes until this person's wake time from a sleep starting now.</summary>
    static double UntilWake(World world, Agent agent)
    {
        var m = Wrap(world.Clock.Minute);
        var wakeDay = m >= 12 * 60 ? world.Clock.Day + 1 : world.Clock.Day;
        var wake = WakeMinute(world, agent, wakeDay);
        var until = (wakeDay - world.Clock.Day) * 1440 + wake - m;
        return Math.Max(240 * (m >= 12 * 60 || m < 2 * 60 ? 1 : 0.5), until);
    }

    /// <summary>
    /// Minutes until they must be up for work, less than nothing once they should be; null with no work to get up for before noon. Nobody lies down for longer than that. (A good bed
    /// ends the night early: a baker up at three, with an hour to go, lay down again for the four hours the shortest sleep of a night takes, and slept into the shift.)
    /// </summary>
    static double? UntilWork(World world, Agent agent)
    {
        if (Commute.Schedule(world, agent) is not { } job) return null;
        var m = Wrap(world.Clock.Minute);
        var day = m >= 12 * 60 ? world.Clock.Day + 1 : world.Clock.Day;
        if (!Town.WorkDay(job.Site.CareerId, day) || agent.Life?.OffDay == day || agent.Life?.LeftWork == day || day == world.Clock.Day && m >= job.Start) return null;
        return (day - world.Clock.Day) * 1440 + WakeMinute(world, agent, day) - m;
    }

    /// <summary>The least anybody lies down for, and the night a good bed may shorten.</summary>
    const double MOMENT = 5, NIGHT = 120;

    /// <summary>How long a night's sleep that begins now lasts.</summary>
    static double Night(World world, Agent agent, string? bedId)
    {
        var less = HomePurse.SleepLess(world, bedId);
        if (UntilWork(world, agent) is not { } left) return Math.Max(240, UntilWake(world, agent) - less);
        return left - less >= NIGHT ? left - less : Math.Max(MOMENT, left);
    }

    static bool Asleep(Action? action) => action?.Type is "use" or "linger" && action.Verb == "sleep";

    public static void Tick(World world, double simMinutes)
    {
        if (!On(world) || !(simMinutes > 0)) return;
        var town = world.Town!;
        var minute = Wrap(world.Clock.Minute);
        foreach (var agent in world.Agents)
        {
            var posture = agent.Channels?.Posture ?? agent.Action;
            if (agent.Role == "player" && (world.LifeOff || !Autonomy.Acts(agent) ||
                !Autonomy.PlayingSelf(agent) && posture?.Type != "shift")) continue;
            if (Asleep(posture))
            {
                // A night's sleep: held to the wake time instead of ending once rested.
                if (posture!.UntilRested != false && ((posture.Clip ?? "sleep") == "sleep" || Makeshift.Rest(posture.Label) != null) && (NightHours(minute) || Upbringing.Bedtime(agent) is { } early && Family.On(world) && minute >= early - 30))
                {
                    posture.UntilRested = false;
                    posture.Remaining = Night(world, agent, posture.ObjectId);
                }
                // (And a nap in the morning, which is over when they are rested.)
                else if (posture.UntilRested != false && minute is >= 4.5 * 60 and < 12 * 60 && UntilWork(world, agent) is { } left && posture.Remaining > Math.Max(MOMENT, left)) posture.Remaining = Math.Max(MOMENT, left);
                if (posture.UntilRested == false)
                {
                    agent.Needs.Hunger = Needs.ClampNeed(agent.Needs.Hunger + SLEEP_HUNGER * simMinutes);
                    agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + SLEEP_SOCIAL * simMinutes);
                    agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + SLEEP_PURPOSE * simMinutes);
                    if (agent.Motives is { } side)
                    {
                        side.Fun = Needs.ClampNeed(side.Fun + SLEEP_FUN * simMinutes);
                        side.Hygiene = Needs.ClampNeed(side.Hygiene + SLEEP_HYGIENE * simMinutes);
                    }
                }
                continue;
            }
            agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy + AWAKE_ENERGY * simMinutes);
            agent.Needs.Hunger = Needs.ClampNeed(agent.Needs.Hunger + AWAKE_HUNGER * simMinutes);
            // Colleagues on shift. (Lunch is the base sim's packed lunch, Shift.TakeLunch.)
            if (posture?.Type == "shift") agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + SHIFT_SOCIAL * simMinutes);
        }
    }

    /// <summary>
    /// A choice that came to nothing (the piece's approach is blocked, the host turned them away):
    /// counted as just used, so the next choice looks elsewhere instead of trying it again every substep.
    /// </summary>
    public static void AfterIntent(World world, Agent agent, Intent intent)
    {
        if (intent.OfferId == Actions.WAIT_FOR_KITCHEN) return;
        if (!On(world) || Channels.RunningActivities(agent).Count > 0 || (agent.Queue?.Count ?? 0) > 0) return;
        var key = intent.ObjectId ?? intent.PartnerId ?? intent.EventId ?? intent.HostHouseholdId ?? intent.WorkplaceId;
        if (key != null) Decisions.NoteUsed(world, agent, key);
        // Food they cannot get to is no food: another larder, or a neighbour's plate, before that one is tried again.
        if (intent.Type == "eat" && key != null) Headway.Shun(world, agent, key);
        if (Quiet(world, agent)) return;
        // Stand about for a moment rather than freeze on the spot.
        if (intent.Type != "wander") Actions.BeginIntent(world, agent, Intent.Wander());
    }

    /// <summary>
    /// Up at night, at home, and what they chose came to nothing: a chair, a book, the sofa, or their bed after all. (Rested by a
    /// nap, in a house with somebody at everything, one stood at the kitchen wall from ten till four, choosing the sink each minute.)
    /// </summary>
    static bool Quiet(World world, Agent agent)
    {
        var minute = Wrap(world.Clock.Minute);
        if (minute is >= 6 * 60 and < 21 * 60 || world.LifeOff || agent.Life == null || !Autonomy.Acts(agent) || !Commute.AtHome(agent)) return false;
        bool Try(SimObject piece, string type, string offer)
        {
            if (piece.Unreachable == true || Headway.Avoids(world, agent, piece.Id) || ObjectActions.ReservedBy(world, piece.Id, agent.Id)) return false;
            Actions.BeginIntent(world, agent, Intent.Use(type, piece.Id, offer));
            return Channels.RunningActivities(agent).Count > 0;
        }
        var home = world.Objects.Where((piece) => piece.ChunkId == agent.HomeChunkId).ToList();
        foreach (var piece in home.Where((piece) => ObjectActions.FixtureOf(piece) is "seat" or "lounge" or "bookcase" or "desk")
            .OrderBy((piece) => Life.Hash(world, agent.Id, "quiet" + piece.Id, Math.Floor(Life.Now(world) / 60))))
            if (ObjectActions.OffersFor(piece).FirstOrDefault((offer) => offer.Verb == "sit" || offer.Clip == "read") is { } offer && Try(piece, offer.Verb == "sit" ? "comfort" : "fun", offer.Id)) return true;
        foreach (var bed in home.Where((piece) => piece.Kind == "bed")) if (Try(bed, "sleep", "sleep")) return true;
        return false;
    }

    /// <summary>The minute of the evening this person turns in: about eight hours before tomorrow's wake time.</summary>
    public static double BedMinute(World world, Agent agent)
    {
        var m = Wrap(world.Clock.Minute);
        if (Family.On(world) && Upbringing.Bedtime(agent) is { } early) return early;
        var tomorrow = m >= 12 * 60 ? world.Clock.Day + 1 : world.Clock.Day;
        var wake = WakeMinute(world, agent, tomorrow) + 1440;
        return Math.Max(21 * 60, wake - 8 * 60);
    }

    /// <summary>Past bedtime, their own bed weighs more each hour, rested or not.</summary>
    static void OfferBed(World world, Agent agent, double minute, System.Action<double, Intent> consider)
    {
        var bed = BedMinute(world, agent);
        var at = minute < 12 * 60 ? minute + 1440 : minute;
        if (at < bed) return;
        var wake = WakeMinute(world, agent, minute < 12 * 60 ? world.Clock.Day : world.Clock.Day + 1) + 1440;
        if (at >= wake - 30) return;
        SimObject? best = null;
        var bestDistance = double.PositiveInfinity;
        foreach (var obj in world.Objects)
        {
            if (obj.Kind != "bed" || obj.ChunkId != agent.HomeChunkId || obj.Unreachable == true) continue;
            if (!string.IsNullOrEmpty(obj.OccupantId) && obj.OccupantId != agent.Id) continue;
            if (ObjectActions.ReservedBy(world, obj.Id, agent.Id)) continue;
            var distance = Math.Abs(obj.UseX - agent.X) + Math.Abs(obj.UseZ - agent.Z);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = obj;
            }
        }
        if (best == null) return;
        var late = (at - bed) / 60;
        consider(60 + late * 18 + (100 - agent.Needs.Energy) * 0.3, Intent.Use("sleep", best.Id, "sleep"));
    }

    /// <summary>
    /// Meals at the hours a working day keeps: breakfast before setting out and supper after coming
    /// home weigh a little more, offered as one more option among the rest.
    /// </summary>
    public static void Offer(World world, Agent agent, Calendar.DayPlan plan, System.Action<double, Intent> consider)
    {
        if (!On(world) || agent.Role == "player" && (world.LifeOff || !Autonomy.Acts(agent))) return;
        var minute = Wrap(world.Clock.Minute);
        OfferBed(world, agent, minute, consider);
        if (agent.Life != null && !world.LifeOff) Makeshift.Offer(world, agent, consider);
        if (agent.Needs.Hunger > 78) return;
        var job = Commute.Schedule(world, agent);
        var working = job != null && Town.WorkDay(job.Site.CareerId, world.Clock.Day);
        var breakfast = working ? minute >= job!.Start - 120 && minute < job.Start - 20 : minute >= 6.5 * 60 && minute < 10 * 60;
        var supper = minute >= 17.5 * 60 && minute < 21.5 * 60;
        var famished = agent.Needs.Hunger < 30;
        if (!breakfast && !supper && !famished) return;
        SimObject? best = null;
        var bestDistance = double.PositiveInfinity;
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || (obj.Kind != "fridge" && obj.Kind != "cupboard")) continue;
            if (obj.Servings != null && obj.Servings <= 0) continue;
            if (ObjectActions.ReservedBy(world, obj.Id, agent.Id)) continue;
            var distance = Math.Abs(obj.UseX - agent.X) + Math.Abs(obj.UseZ - agent.Z);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = obj;
            }
        }
        if (best == null) return;
        var score = 40 + (100 - agent.Needs.Hunger) * 0.6 + Math.Max(0, 55 - agent.Needs.Hunger) * 1.2 - Math.Min(30, bestDistance * 0.4);
        if (agent.Role == "resident" && working && (breakfast || supper) && bestDistance < 12 &&
            agent.Needs.Hunger < 68 && !Decisions.Lately(world, agent, best.Id)) score += 28;
        consider(score, Intent.Use("eat", best.Id));
    }
}
