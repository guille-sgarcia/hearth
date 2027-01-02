using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public static partial class Actions
{
    internal const string WAIT_FOR_KITCHEN = "Home for a meal";
    internal const string WAIT_FOR_SHOWER = "Wait for the shower";
    internal const string GREEN_WALK = "Walk to the Green";
    internal const string HOME_TO_SLEEP = "Home to sleep";

    public static void BeginIntent(World world, Agent agent, Intent intent)
    {
        if (intent.OfferId == WAIT_FOR_SHOWER)
        {
            // (At the bathroom's door, where it has one.)
            if (world.Objects.FirstOrDefault(o => o.ChunkId == agent.HomeChunkId && o.Kind == "shower" && o.Unreachable != true) is { } shower &&
                Washroom.WaitAt(world, agent, shower) is { } spot)
            {
                if (JsMath.Hypot(agent.X - spot.X, agent.Z - spot.Z) > 0.3 || StoryOf(agent) != StoryOf(shower))
                {
                    WaitBeside(world, agent, spot.X, spot.Z, StoryOf(shower), WAIT_FOR_SHOWER);
                    if (agent.Action?.Type == "go") return;
                }
                else agent.Yaw = spot.Yaw;
            }
            Take(agent, new Action { Type = "linger", Label = WAIT_FOR_SHOWER, Remaining = 3 });
            return;
        }
        if (intent.OfferId == WAIT_FOR_KITCHEN)
        {
            // Reconsider on arrival, or after the normal idle grace at home.
            // No reservation or claim on the other person's meal.
            if (!Commute.AtHome(agent))
            {
                var door = Commute.HomeDoor(agent);
                Go(world, agent, door.X, door.Z, Followup.Idle(WAIT_FOR_KITCHEN));
            }
            return;
        }
        if (intent.OfferId is Club.GO_ID or Club.WAIT_ID)
        {
            Club.Begin(world, agent, intent);
            return;
        }
        if (intent.OfferId == "day-walk")
        {
            var stop = Seasons.SeasonIndex(world.Clock.Day, world.Town!.SeasonDays) == 1 ? Happenings.PICNIC : Happenings.MARKET;
            Go(world, agent, stop.X, stop.Z, Followup.Idle(GREEN_WALK));
            return;
        }
        if (intent.Type == "wander")
        {
            var state = world.Rng;
            var indoors = Care.Keeps(world, agent);
            for (var i = 0; i < 8; i++)
            {
                var rollX = Rng.RangeRng(state, Math.Max(Layout.BOUNDS.MinX + 1, agent.X - 7), Math.Min(Layout.BOUNDS.MaxX - 1, agent.X + 7));
                state = rollX.State;
                var rollZ = Rng.RangeRng(state, Math.Max(Layout.BOUNDS.MinZ + 1, agent.Z - 7), Math.Min(Layout.BOUNDS.MaxZ - 1, agent.Z + 7));
                state = rollZ.State;
                if (!Grid.BodyBlocked(rollX.Value, rollZ.Value, 0.05, StoryOf(agent)) && !Club.OffLimits(agent, rollX.Value, rollZ.Value) &&
                    (!indoors || Layout.InsideClosedHouse(rollX.Value, rollZ.Value)?.Id == agent.HomeChunkId))
                {
                    world.Rng = state;
                    Go(world, agent, rollX.Value, rollZ.Value, Followup.Idle());
                    return;
                }
            }
            world.Rng = state;
            var posture = Channels.EnsureChannels(agent).Posture;
            if (posture?.Type == "go") Commit(world, agent, posture, null);
            return;
        }
        if (intent.Type == "seek")
        {
            var partner = FindAgent(world, intent.PartnerId);
            if (partner == null) return;
            var near = JsMath.Hypot(partner.X - agent.X, partner.Z - agent.Z) < 1.8;
            if (near && DeclinesDraft(world, agent, partner))
            {
                agent.SocialCooldown = Math.Max(agent.SocialCooldown, 15);
                return;
            }
            if (near)
            {
                StartSocial(world, agent, partner.Id, Life.OfferFor(world, agent, partner));
                return;
            }
            Go(world, agent, partner.X, partner.Z, new Followup { Type = "talk", PartnerId = partner.Id }, null, StoryOf(partner));
            return;
        }
        if (intent.Type == "job")
        {
            var site = Workplaces.WorkSiteById(intent.WorkplaceId!);
            if (site == null) return;
            Households.LeaveGuest(world, agent.Id);
            if (Autonomy.PlayingSelf(agent) && Commute.Today(world, agent) is { } job && job.Site.Id == site.Id)
            {
                if (Commute.AtWorkplace(agent, site)) StartOrWait(world, agent, job);
                else Depart(world, agent, CommuteAim.Work(site.Id), Commute.Plan(world, agent, job).Mode);
                return;
            }
            if (JsMath.Hypot(site.UseX - agent.X, site.UseZ - agent.Z) <= 0.75)
            {
                Shift.BeginShift(agent, site.Id, world);
                return;
            }
            Go(world, agent, site.UseX, site.UseZ, new Followup { Type = "shift", WorkplaceId = site.Id });
            return;
        }
        if (intent.Type == "event")
        {
            BeginEvent(world, agent, intent);
            return;
        }
        if (intent.Type == "visit")
        {
            var home = Households.HouseholdById(world, intent.HostHouseholdId!);
            var door = home != null ? Households.DoorStep(home.HomeChunkId) : null;
            if (home == null || door == null) return;
            if (JsMath.Hypot(door.Value.X - agent.X, door.Value.Z - agent.Z) <= 0.8)
            {
                NoteDoorKnock(world, agent, door.Value.X, door.Value.Z);
                var asked = Households.ArriveGuest(world, agent, home.Id);
                Decisions.NoteUsed(world, agent, home.Id);
                if (!asked && agent.Role == "player") Notify(world, $"{home.Name} does not ask you in");
                if (asked) Life.OnVisited(world, agent, home);
                else Life.OnTurnedAway(world, agent, home);
                return;
            }
            Go(world, agent, door.Value.X, door.Value.Z, new Followup { Type = "visit", HostHouseholdId = home.Id });
            return;
        }
        if (intent.Type == "tend")
        {
            var site = Workplaces.WorkSiteById(LaneShop.LANE_SHOP_ID);
            if (site == null) return;
            var trip = Followup.Idle();
            if (Rhythm.On(world)) trip.WorkplaceId = site.Id; // Match the shop on a failed walk in the lived lane.
            Go(world, agent, site.UseX, site.UseZ, trip);
            return;
        }
        if (intent.Type == "study")
        {
            BeginIntent(world, agent, new Intent { Type = "work", ObjectId = Study.TRAINING_ROOM_OBJECT, OfferId = "read" });
            return;
        }
        if (intent.OfferId == Makeshift.FLOOR_ID)
        {
            LieOnFloor(world, agent);
            return;
        }
        var obj = FindObject(world, intent.ObjectId);
        if (obj == null || ObjectActions.ReservedBy(world, obj.Id, agent.Id)) return;
        if (obj.ChunkId == agent.HomeChunkId) Households.LeaveGuest(world, agent.Id);
        var verb = intent.Type == "eat" ? "eat" : intent.Type == "sleep" ? "sleep" : intent.Type == "work" ? "work" : "sit";
        var offers = ObjectActions.OffersFor(obj).Where(offer => offer.Light == null).ToList();
        var chosen = offers.FirstOrDefault(item => item.Id == intent.OfferId) ?? LiveOffers.Find(world, agent, obj, intent.OfferId) ?? offers.FirstOrDefault(item => item.Verb == verb) ?? offers.FirstOrDefault();
        if (chosen?.Clip == "cook" && obj.Servings <= 0) return;
        var station = Kitchen.Station(world, agent, obj, chosen);
        if (station != obj && ObjectActions.ReservedBy(world, station.Id, agent.Id)) return;
        var pantry = station != obj && obj.Servings != null ? obj.Id : null;
        obj = station;
        var next = chosen != null
            ? new Followup { Type = "use", ObjectId = obj.Id, PantryId = pantry, Verb = chosen.Verb, Clip = chosen.Clip, Hold = Disposition.Stay(world, agent, chosen), UntilRested = chosen.UntilRested, Label = chosen.Label }
            : new Followup { Type = "use", ObjectId = obj.Id, Verb = verb, Clip = ObjectActions.ClipFor(verb) };
        var approach = ObjectActions.ApproachOf(world, obj, agent.Id, next.Clip);
        if (CanLayerHere(agent, next, approach.X, approach.Z, StoryOf(obj)))
        {
            StartFollowup(world, agent, next, null);
            return;
        }
        Go(world, agent, approach.X, approach.Z, next, obj.Id, StoryOf(obj));
    }

    /// <summary>Record a transient visitor knock at a door so the soundscape plays <c>act-knock</c> spatially.</summary>
    static void NoteDoorKnock(World world, Agent agent, double x, double z)
    {
        world.DoorKnocks.Add(new DoorKnock(agent.Id, x, z, agent.Story ?? 0, world.Clock.Day * 1440 + world.Clock.Minute));
        if (world.DoorKnocks.Count > 8) world.DoorKnocks.RemoveAt(0);
    }

    /// <summary>A resident does not put the player into a chat.</summary>
    static bool DeclinesDraft(World world, Agent agent, Agent partner) =>
        SocialStories.NeedsSpace(world, agent, partner) || SocialStories.ReservedHour(world, partner) ||
        (partner.Role == "player" && agent.Role != "player" && !Live.MayApproachPlayer(world, partner)) || (agent.Role != "player" && Live.TalkedOut(partner));

    static bool SameAim(CommuteAim a, CommuteAim b)
    {
        if (a.Place != b.Place) return false;
        return a.Place == "home" || (b.Place == "work" && a.WorkplaceId == b.WorkplaceId);
    }

    static Action? PostureOf(Agent agent) => agent.Channels?.Posture ?? agent.Action;

    static bool GoingTo(Agent agent, CommuteAim aim)
    {
        var action = PostureOf(agent);
        if (action == null) return false;
        if (action.Type == "ride") return SameAim(action.Aim!, aim);
        if (action.Type == "shift" && aim.Place == "work") return action.WorkplaceId == aim.WorkplaceId;
        if (action.Type == "go" && (action.Next!.Type == "board" || action.Next.Type == "arrive")) return SameAim(action.Next.Aim!, aim);
        return false;
    }

    static bool CanLeaveForWork(World world, Agent agent, bool beforeOpening = false)
    {
        if (!Consent.Yields(agent, Consent.Breaks.Wish) && !Consent.Waits(world, agent)) return false;
        var action = PostureOf(agent);
        // A bored walker can reset ThinkAt every minute. Check the work
        // deadline on the minute tick even if their next stroll isn't due.
        var now = Life.Now(world);
        var planning = beforeOpening && Rhythm.On(world);
        var due = now >= agent.ThinkAt ||
            planning && world.Life is { } life && Math.Floor(now) > life.Minute;
        var free = action?.Type switch
        {
            null or "talk" => due,
            "linger" => true,
            "go" => due && action.Next!.Type == "idle",
            // Lived residents get up via Workday.LeaveHobby and the
            // normal exit. Do not discard a seated pose or its reservation.
            "use" => (!Rhythm.On(world) || !beforeOpening && action.Stage != "exit") &&
                (action.Clip ?? action.Verb) is "sit" or "recline",
            _ => false
        };
        if (!free || Channels.LiveTalk(agent) != null || agent.Channels?.Hands?.Verb == "eat" && Rhythm.On(world)) return false;
        foreach (var other in world.Agents)
            if (Channels.LiveTalk(other)?.PartnerId == agent.Id) return false;
        return true;
    }

    // Wait on site without clocking in early. This is a normal cancellable
    // posture. A played worker earns pay only through Shift.AccrueShift.
    static void StartOrWait(World world, Agent agent, CommuteJob job)
    {
        if (world.Clock.Minute < job.Start)
        {
            Take(agent, new Action { Type = "linger", WorkplaceId = job.Site.Id,
                Label = $"Wait for work at {Time.FormatClock(job.Start)}", Remaining = job.Start - world.Clock.Minute });
        }
        else if (world.Clock.Minute < job.End) Shift.BeginShift(agent, job.Site.Id, world);
        else Notify(world, $"The shift at {job.Site.Name} ended on the way there");
    }

    internal static void NoteLateOrder(World world, Agent player, double elapsed)
    {
        // Only look up the schedule when crossing a minute boundary.
        if (Math.Floor(world.Clock.Minute - elapsed) == Math.Floor(world.Clock.Minute) ||
            player.Action?.Type == "shift" || Commute.Today(world, player) is not { } job) return;
        var late = world.Clock.Minute - job.Start - Commute.LATE_AFTER_MINUTES;
        if (late < 0 || late >= elapsed || Commute.AtWorkplace(player, job.Site)) return;
        var order = player.Action;
        var why = order?.Next?.Label ?? order?.Label ?? (order?.Type == "go" ? "a walk" : order?.Verb ?? order?.Type);
        var reason = Commute.WorkTrip(order) || order?.Next?.Type == "shift" ? "still on the way" :
            order == null ? Autonomy.Acts(player) ? "not yet on the way" : "waiting for your order" :
            Autonomy.PlayingSelf(player) ? $"still busy with {why}" : $"following your order for {why}";
        Remember(world, player, $"Late for the {job.Site.Name} while {reason}", place: job.Site.Id, weight: 28, slant: -0.2);
    }

    static void StartRide(World world, Agent agent, CommuteAim aim)
    {
        var stop = Commute.StreetStop(agent, aim);
        var goal = Commute.AlightAt(agent, aim);
        if (stop == null || goal == null)
        {
            agent.Action = null;
            return;
        }
        if (Rhythm.On(world)) { Board(world, agent, aim, goal.Value); return; }
        var stops = Commute.RideStops(agent.X, stop.Value.X);
        Spot? only = stops.Count == 1 ? stops[0] : null;
        var already = only != null && JsMath.Hypot(only.Value.X - agent.X, only.Value.Z - agent.Z) < 0.7 && Math.Abs(agent.Z - StreetMap.LANE_Z) < 1.3;
        if (stops.Count == 0 || already)
        {
            Go(world, agent, goal.Value.X, goal.Value.Z, new Followup { Type = "arrive", Aim = aim, By = "ride" });
            return;
        }
        var first = stops[0];
        agent.Story = 0;
        agent.Yaw = JsTrig.Atan2(first.X - agent.X, first.Z - agent.Z);
        Take(agent, new Action { Type = "ride", Waypoints = stops.Select(item => new Waypoint(item.X, item.Z)).ToList(), Aim = aim });
    }

    // A walk already has a fixed endpoint. Rides and boarding resolve their last leg on arrival.
    internal static void RedirectHomeWalk(World world, Agent agent)
    {
        if (PostureOf(agent) is not { Type: "go", Next: { Type: "arrive", Aim.Place: "home" } next }) return;
        var door = Commute.HomeDoor(agent);
        Go(world, agent, door.X, door.Z, next);
    }

    /// <summary>What the stairs add to a way on foot from one floor to another, in metres, over going straight to what is beneath or above.</summary>
    internal static double StairsBetween(Spot from, double story, Spot to, double toStory)
    {
        if (story == toStory || ClimbChain(story, toStory) is not { } chain) return 0;
        var (at, here, metres) = (from, story, 0.0);
        void Go(double x, double z)
        {
            metres += Math.Abs(x - at.X) + Math.Abs(z - at.Z);
            at = new(x, z);
        }
        foreach (var stair in chain)
        {
            var up = stair.FromStory == here;
            var (first, last) = up ? (stair.Foot, stair.Land) : (stair.Land, stair.Foot);
            Go(first.X, first.Z);
            Go(last.X, last.Z);
            here = up ? stair.ToStory : stair.FromStory;
        }
        Go(to.X, to.Z);
        return Math.Max(0, metres - Math.Abs(to.X - from.X) - Math.Abs(to.Z - from.Z));
    }

    static void Depart(World world, Agent agent, CommuteAim aim, string mode)
    {
        var goal = Commute.AlightAt(agent, aim);
        if (goal == null) return;
        if (mode == "walk")
        {
            Go(world, agent, goal.Value.X, goal.Value.Z, new Followup { Type = "arrive", Aim = aim, By = "walk" });
            return;
        }
        if (Rhythm.On(world))
        {
            var kerb = KerbFor(agent);
            if (Math.Abs(agent.Z - kerb.Z) + Math.Abs(agent.X - kerb.X) < 1) StartRide(world, agent, aim);
            else Go(world, agent, kerb.X, kerb.Z, new Followup { Type = "board", Aim = aim });
            return;
        }
        if (Math.Abs(agent.Z - StreetMap.LANE_Z) > 1.35)
        {
            Go(world, agent, Math.Max(-40, Math.Min(118, agent.X)), StreetMap.LANE_Z, new Followup { Type = "board", Aim = aim });
            return;
        }
        StartRide(world, agent, aim);
    }

    static string TripChoice(World world, Agent agent, CommuteAim aim, bool late)
    {
        var goal = Commute.AlightAt(agent, aim);
        if (goal == null) return "walk";
        var meters = Commute.CommuteMeters(new Spot(agent.X, agent.Z), goal.Value);
        return Commute.ChooseCommute(new CommuteChoice(meters, Commute.LaneIsWet(world), late));
    }

    /// <summary>
    /// Residents with a Cinder Lane job walk or ride there while the shift is open, and back home when it closes.
    /// A person whose autonomy is off sets out for neither (a missed shift is still missed): the player sends
    /// them, and once they stand at the workplace in shift hours the shift begins as for anyone.
    /// </summary>
    public static void UpdateCommutes(World world)
    {
        foreach (var agent in world.Agents)
        {
            var job = Commute.LaneJob(world, agent);
            if (job == null) continue;
            // The shift itself advances until close. Don't query appointments,
            // both house boundaries and the street again on every substep.
            if (PostureOf(agent) is { Type: "shift" } working && working.WorkplaceId == job.Site.Id &&
                world.Clock.Minute >= job.Start && world.Clock.Minute < job.End) continue;
            if (SocialStories.ReservedHour(world, agent)) continue;
            // At home today: a little one, a birth, a loss (core/Sim/Family). Nobody holds it against them.
            if (agent.Life?.OffDay == world.Clock.Day) continue;
            // The player had them leave their shift today, and plays someone else now.
            if (agent.Life?.LeftWork == world.Clock.Day) continue;
            var self = Autonomy.MayThink(world, agent);
            // Weekends (Town): Sunday off for everyone, Saturday for all but the bakery and the market.
            if (!Town.WorkDay(job.Site.CareerId, world.Clock.Day)) continue;
            var minute = Commute.MinuteOfDay(world.Clock.Minute);
            var phase = Commute.ShiftPhase(minute, job.Start, job.End);
            var walkToWork = false;
            if (phase == "early")
            {
                if (!self || !Rhythm.On(world) || world.LifeOff || minute < job.Start - 120 ||
                    GoingTo(agent, CommuteAim.Work(job.Site.Id)) || !CanLeaveForWork(world, agent, true)) continue;
                walkToWork = Workday.TimeToWalk(world, agent, job);
                if (!walkToWork && minute < Commute.EarlyLeaveBy(world, agent, job)) continue;
                phase = "soon";
            }
            var toWork = CommuteAim.Work(job.Site.Id);
            if (phase == "after")
            {
                if (Commute.MarkMissed(agent, world.Clock.Day, job.Site.Id))
                {
                    Remember(world, agent, $"Missed the trip to the {job.Site.Name}. The shift will not pay", place: job.Site.Id, weight: 36, slant: -0.7);
                    Life.OnShiftMissed(world, agent, job.Site.Name);
                }
                var leavingWork = PostureOf(agent)?.Type == "shift" || GoingTo(agent, toWork) || Commute.AtWorkplace(agent, job.Site);
                if (!leavingWork || !self || Commute.AtHome(agent) || Club.Bound(world, agent)) continue;
                // (At something there that the player told them, once the day is over, they are not sent home from it, and back, and home.)
                if (!Consent.Yields(agent, Consent.Breaks.Wish) && PostureOf(agent)?.Type != "shift" && !GoingTo(agent, toWork)) continue;
                if (Club.AfterWork(world, agent))
                {
                    Club.Drop(world, agent);
                    BeginIntent(world, agent, new Intent { Type = "fun", OfferId = Club.GO_ID });
                    if (Club.Bound(world, agent)) continue;
                }
                var toHome = CommuteAim.Home();
                if (!GoingTo(agent, toHome) && !Headway.Avoids(world, agent, "home"))
                {
                    CancelAction(world, agent);
                    Depart(world, agent, toHome, TripChoice(world, agent, toHome, false));
                }
                continue;
            }

            if (GoingTo(agent, toWork)) continue;
            if (Commute.AtWorkplace(agent, job.Site))
            {
                if (PostureOf(agent) is { Type: "linger", WorkplaceId: not null }) continue;
                if (!CanLeaveForWork(world, agent, minute < job.Start)) continue;
                if (PostureOf(agent) != null) CancelAction(world, agent);
                var keptAlready = agent.Commute?.Day == world.Clock.Day && agent.Commute.Status == "arrived";
                Commute.MarkArrived(agent, world.Clock.Day, job.Site.Id, "walk");
                if (!keptAlready && agent.Commute?.Status == "arrived") Life.OnShiftKept(world, agent);
                if (Rhythm.On(world) && !world.LifeOff) StartOrWait(world, agent, job);
                else Shift.BeginShift(agent, job.Site.Id, world);
                continue;
            }

            if (!self || Headway.Avoids(world, agent, job.Site.Id)) continue;
            if (!CanLeaveForWork(world, agent, minute < job.Start)) continue;
            if (PostureOf(agent) != null) CancelAction(world, agent);
            var late = phase == "open" && Commute.RunningLate(minute, job.Start, false);
            var mode = walkToWork ? "walk" : TripChoice(world, agent, toWork, late);
            Commute.MarkGoing(agent, world.Clock.Day, job.Site.Id, mode);
            Depart(world, agent, toWork, mode);
        }
    }

    static void StartFollowup(World world, Agent agent, Followup next, Action? replacing)
    {
        void Done()
        {
            Commit(world, agent, replacing, null);
            PromoteQueue(world, agent);
        }
        if (next.Type == "board")
        {
            Commit(world, agent, replacing, null);
            // (Somewhere else since they left their car: back to the kerb first.)
            var off = Rhythm.On(world) ? Math.Abs(agent.Z - Road.WaitZ(Road.North(agent.Z))) : 0;
            if (off > 1.6) Depart(world, agent, next.Aim!, "ride");
            else if (off > 0.3 && replacing?.Stage == AFTER_TALK)
                Go(world, agent, agent.X, Road.WaitZ(Road.North(agent.Z)), new Followup { Type = "board", Aim = next.Aim });
            else StartRide(world, agent, next.Aim!);
            return;
        }
        if (next.Type == "arrive")
        {
            if (next.Aim!.Place == "work")
            {
                var site = Workplaces.WorkSiteById(next.Aim.WorkplaceId!);
                if (site != null && Commute.AtWorkplace(agent, site))
                {
                    Commit(world, agent, replacing, null);
                    // Someone young comes to learn, not to work: they find a place of their own (Upbringing).
                    if (!Grown.Is(agent)) return;
                    if (agent.Role == "player" && Rhythm.On(world))
                    {
                        if (Commute.Today(world, agent) is { } job && job.Site.Id == site.Id) StartOrWait(world, agent, job);
                        return;
                    }
                    var keptAlready = agent.Commute?.Day == world.Clock.Day && agent.Commute.Status == "arrived";
                    Commute.MarkArrived(agent, world.Clock.Day, site.Id, next.By!);
                    if (Commute.Today(world, agent) is { } duty && duty.Site.Id == site.Id) StartOrWait(world, agent, duty);
                    else Shift.BeginShift(agent, site.Id, world);
                    var paid = agent.Commute?.Status == "arrived";
                    if (!keptAlready && paid) Life.OnShiftKept(world, agent);
                    Remember(world, agent, next.By == "ride" ? $"Took a ride to the {site.Name}" : $"Walked to the {site.Name}",
                        place: site.Id, weight: 18, slant: paid ? 0.15 : -0.2);
                    if (!paid) Remember(world, agent, $"The {site.Name} will not pay today", place: site.Id, weight: 30, slant: -0.55);
                    return;
                }
            }
            else if (Commute.AtHome(agent))
            {
                Commit(world, agent, replacing, null);
                Remember(world, agent, next.By == "ride" ? "Rode home along Cinder Lane" : "Walked home", place: agent.HomeChunkId, weight: 16, slant: 0.2);
                return;
            }
            Commit(world, agent, replacing, null);
            return;
        }
        if (next.Type == "idle")
        {
            if (next.Label == Club.GO) Club.Arrived(world, agent);
            var destination = replacing?.EventId ?? (next.Label == SENT ? WeddingReception.WalkedIn(world, agent)?.Id : null);
            if (destination is { } attending && Happenings.EventById(world, attending) is { State: "planned" or "on" })
            {
                Commit(world, agent, replacing, null);
                BeginEvent(world, agent, new Intent { Type = "event", EventId = attending });
                if (agent.Action is { Type: "go" } walk) walk.EventId = attending;
                return;
            }
            var group = SocialModel.GroupOf(world, agent.Id);
            if (group != null && group.MemberIds.Count >= 2 && (agent.Queue?.Count ?? 0) == 0)
            {
                var partnerId = group.MemberIds.FirstOrDefault(id => id != agent.Id);
                if (!string.IsNullOrEmpty(partnerId))
                {
                    Commit(world, agent, replacing, null);
                    Take(agent, new Action { Type = "talk", PartnerId = partnerId, Remaining = Math.Max(1, group.Remaining) });
                    agent.Yaw = JsTrig.Atan2(group.Center.X - agent.X, group.Center.Z - agent.Z);
                    return;
                }
            }
            Done();
            return;
        }
        if (next.Type == "talk")
        {
            var partner = FindAgent(world, next.PartnerId);
            if (partner == null || partner.Id == agent.Id)
            {
                Done();
                return;
            }
            var near = JsMath.Hypot(partner.X - agent.X, partner.Z - agent.Z) < 1.8;
            var grouped = SocialModel.SharedGroup(world, agent.Id, partner.Id);
            if (grouped != null)
            {
                var slot = grouped.Slots.FirstOrDefault(item => item.Id == agent.Id);
                var atSlot = slot != null && JsMath.Hypot(agent.X - slot.X, agent.Z - slot.Z) < 1.1;
                if (grouped.Mode == "walk" && partner.Action?.Type == "go" && !atSlot && slot != null)
                {
                    Go(world, agent, slot.X, slot.Z, new Followup { Type = "talk", PartnerId = partner.Id }, null, grouped.Story);
                    // If a moving group's slot has no route, Go leaves the finished walk
                    // in place. Its empty waypoint list otherwise retries every substep.
                    if (replacing != null && ReferenceEquals(PostureOf(agent), replacing))
                    {
                        SocialModel.DropMember(world, agent.Id);
                        agent.SocialCooldown = Math.Max(agent.SocialCooldown, 15);
                        Done();
                    }
                    return;
                }
                if (near || atSlot)
                {
                    Commit(world, agent, replacing, null);
                    var existing = Channels.LiveTalk(agent);
                    if (existing == null || existing.PartnerId != partner.Id)
                    {
                        Take(agent, new Action { Type = "talk", PartnerId = partner.Id, Remaining = Math.Max(1, grouped.Remaining) });
                    }
                    agent.Yaw = JsTrig.Atan2(grouped.Center.X - agent.X, grouped.Center.Z - agent.Z);
                    return;
                }
            }
            var pose = SocialModel.PostureOf(partner);
            if (near && ((Relationships.IsBusy(partner) && pose != "sit" && pose != "eat" && !Live.TalksWhileBusy(world, partner)) || DeclinesDraft(world, agent, partner)))
            {
                agent.SocialCooldown = Math.Max(agent.SocialCooldown, 15);
                Done();
                return;
            }
            if (!near)
            {
                Done();
                return;
            }
            Commit(world, agent, replacing, null);
            StartSocial(world, agent, partner.Id, Life.OfferFor(world, agent, partner));
            return;
        }
        if (next.Type == "shift")
        {
            var site = Workplaces.WorkSiteById(next.WorkplaceId!);
            // A completed trip saved by an older game can resume after a later activity.
            // A closed counter should only turn away someone actually at its door.
            if (Rhythm.On(world) && replacing != null && site != null && !Commute.AtWorkplace(agent, site) &&
                JsMath.Hypot(agent.X - site.UseX, agent.Z - site.UseZ) > 6)
            {
                GiveUp(world, agent, replacing, null);
                return;
            }
            if (CounterWorkplaceShut(world, next.WorkplaceId!))
            {
                TurnFromCounter(world, agent, replacing, site?.DoorX ?? agent.X, 1.7, next.WorkplaceId!);
                return;
            }
            if (Rhythm.On(world) && replacing != null)
            {
                // Finish the walk before placing the shift, or it is paused and
                // the next finished activity sends the person back here.
                Commit(world, agent, replacing, null);
                if (Autonomy.PlayingSelf(agent) && site != null && !Shift.CareerWindowOpen(world.Clock.Minute, site.CareerId))
                {
                    Notify(world, $"The shift at {site.Name} ended on the way there");
                    return;
                }
            }
            Shift.BeginShift(agent, next.WorkplaceId!, world);
            return;
        }
        if (next.Type == "visit")
        {
            var home = Households.HouseholdById(world, next.HostHouseholdId!);
            Commit(world, agent, replacing, null);
            if (home != null)
            {
                var step = Households.DoorStep(home.HomeChunkId);
                NoteDoorKnock(world, agent, step?.X ?? agent.X, step?.Z ?? agent.Z);
                // The walk's arrival tells the life layer as the doorstep case above does (it used to say nothing).
                var asked = Households.ArriveGuest(world, agent, home.Id);
                Decisions.NoteUsed(world, agent, home.Id);
                if (!asked && agent.Role == "player") Notify(world, $"{home.Name} does not ask you in");
                if (asked) Life.OnVisited(world, agent, home);
                else Life.OnTurnedAway(world, agent, home);
            }
            PromoteQueue(world, agent);
            return;
        }
        if (next.Clip == "answer")
        {
            var caller = CallerOn(world, next.ObjectId!);
            Commit(world, agent, replacing, null);
            if (caller != null)
            {
                PlayAnswer(agent, caller, next.ObjectId!);
                var call = Channels.RunningActivities(caller).FirstOrDefault(action => action.Type == "use" && action.Clip == "call");
                if (call?.Type == "use") call.Remaining = Math.Max(call.Remaining ?? 0, 3);
            }
            else PromoteQueue(world, agent);
            return;
        }
        var obj = FindObject(world, next.ObjectId);
        if (obj == null || (!string.IsNullOrEmpty(obj.OccupantId) && obj.OccupantId != agent.Id))
        {
            Done();
            return;
        }
        if (OutOfFood(obj, agent) || next.PantryId is { } pantry && FindObject(world, pantry) is not { Servings: > 0 })
        {
            ReleaseClaim(world, agent, obj.Id);
            Done();
            return;
        }
        if (CafeShut(world, obj))
        {
            ReleaseClaim(world, agent, obj.Id);
            TurnFromCounter(world, agent, replacing, obj.UseX, obj.UseZ - 2, "cinder-green");
            return;
        }
        if ((Club.Is(obj) ? Club.TurnedAway(world, agent, obj, next.Label) : Workouts.WhyNot(agent, next.Label)) is { } sorry)
        {
            ReleaseClaim(world, agent, obj.Id);
            Remember(world, agent, sorry, place: obj.ChunkId, weight: 16, slant: -0.1);
            if (agent.Role == "player") Notify(world, sorry);
            Done();
            return;
        }
        obj.OccupantId = agent.Id;
        if (next.Verb == "eat" && next.Clip != "snack" && obj.Servings != null && agent.Carried?.Kind != "food") obj.Servings -= 1;
        // Check again at arrival. The order may have waited behind another meal.
        if (next.Clip == "snack" && agent.Carried?.Kind == "food")
            (next.Clip, next.Label) = ("eat", "Eat");
        var remaining = next.Hold ??
            (next.Verb == "sleep" ? Math.Max(8, (96 - agent.Needs.Energy) / 2.2) : next.Verb == "eat" ? 6 : next.Verb == "work" ? 18 : 10);
        remaining = ObjectActions.HoldIn(world, next.Clip, remaining);
        if (next.Clip == "bathe") remaining /= 1 + HomePurse.HygieneBonus * HomePurse.Grade(world, obj.Id);
        Commit(world, agent, replacing, new Action
        {
            Type = "use",
            ObjectId = obj.Id,
            Verb = next.Verb,
            Clip = next.Clip ?? ObjectActions.ClipFor(next.Verb!),
            Remaining = remaining,
            PantryId = next.PantryId,
            Stage = "enter",
            StageTime = 0,
            UntilRested = next.UntilRested,
            Label = next.Label,
        });
        agent.Yaw = JsTrig.Atan2(obj.X - agent.X, obj.Z - agent.Z);
        ObjectActions.ClaimWatchSeat(world, obj, agent.Id);
        Dress.Redress(world, agent, Club.Is(obj) ? () => Life.Hash(world, agent.Id, "club-dress", world.Clock.Day) : null);
    }
}
