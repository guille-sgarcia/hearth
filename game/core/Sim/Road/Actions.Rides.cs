using System;
using System.Collections.Generic;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// Riding on the lane. The car is where its passenger is: X, Z and Yaw of whoever rides are the middle and the heading of the car.
/// A ride's two waypoints are the kerbs it goes between, Along is how far it has driven and Speed how fast it goes.
///
/// No two cars meet, because no two ever claim the same piece of road (<see cref="Road.Route.Claim"/>): a car goes
/// on only while what it would then claim is clear of what the others claim, else it brakes, and braking claims nothing new.
/// </summary>
public static partial class Actions
{
    /// <summary>What a car leaves free to the next one, ahead and beside.</summary>
    const double CAR_GAP = 0.8, CAR_SIDE = 0.14;
    /// <summary>What one that turns out of its place leaves to one that stands at the other kerb: with more, two opposite each other never get away.</summary>
    const double TURN_GAP = 0.3;
    /// <summary>Kept clear of people on the road.</summary>
    internal const double BODY_GAP = Grid.BODY_RADIUS + 0.12;
    /// <summary>Steps small enough that a car drives as well at the fastest pace.</summary>
    const double DRIVE_STEP = 0.05;
    /// <summary>Seconds of waiting: until it looks for another place at the kerb (the other one of two: a little longer), until the passenger walks.</summary>
    const double OTHER_PLACE = 2, AFTER_YOU = 5, WALK_ON = 20;
    /// <summary>The car stands while they get in and out, as long as the door and the step take (seconds; the view plays them by the same clock).</summary>
    public const double GET_IN = 2.0, GET_OUT = 1.8;
    /// <summary>The stages of a ride in which the car stands at the kerb with a door open. Between them it has none.</summary>
    public const string GETTING_IN = "in", GETTING_OUT = "out";
    const double LOOK = 0.5;
    const int LOOKS = 100;

    static Action? RideOf(Agent agent) => PostureOf(agent) is { Type: "ride", Along: >= 0, Waypoints.Count: 2 } ride ? ride : null;

    static Road.Route RouteOf(Action ride)
    {
        var (from, to) = (ride.Waypoints![0], ride.Waypoints[1]);
        return new(from.X, Road.North(from.Z), to.X, Road.North(to.Z));
    }

    /// <summary>
    /// The way a car takes from one end of its claim to the other. The places looked at are the same ones of the route each
    /// time: a claim that only grows shorter never touches anything it was clear of before.
    /// </summary>
    static int Look(in Road.Route route, double from, double to, Span<CarPose> poses)
    {
        poses[0] = route.At(from);
        var count = 1;
        for (var s = from; count < LOOKS - 1;)
        {
            // (Closer together where it turns out: it goes by a standing car there with little to spare, and its corners swing.)
            var apart = route.TurnsOut(s) ? LOOK / 4 : LOOK;
            s = (Math.Floor(s / apart) + 1) * apart;
            if (s >= to) break;
            poses[count++] = route.At(s);
        }
        if (to > from) poses[count++] = route.At(to);
        return count;
    }

    /// <summary>Whoever holds some of the road a car would take, from where it is to an end (its claim, if not said).</summary>
    static Agent? RoadTaken(World world, Agent agent, in Road.Route route, double along, double speed, double? end = null)
    {
        Span<CarPose> mine = stackalloc CarPose[LOOKS], theirs = stackalloc CarPose[LOOKS];
        var count = 0;
        foreach (var other in world.Agents)
        {
            if (other == agent || Math.Abs(other.X - agent.X) > 60 || RideOf(other) is not { } ride) continue;
            if (count == 0) count = Look(route, along, end ?? route.Claim(along, speed), mine);
            var way = RouteOf(ride);
            var taken = Look(way, ride.Along!.Value, way.Claim(ride.Along.Value, ride.Speed ?? 0), theirs);
            var gap = taken == 1 && route.TurnsOut(along) ? TURN_GAP : CAR_GAP;
            for (var i = 0; i < count; i++)
                for (var k = 0; k < taken; k++)
                    if (Road.TooNear(mine[i], theirs[k], gap, CAR_SIDE)) return other;
        }
        return null;
    }

    /// <summary>Somebody on the road where the car would be before it could stop.</summary>
    static Agent? BodyInTheWay(World world, Agent agent, in Road.Route route, double along, double speed)
    {
        var here = route.At(along);
        var reach = Math.Min(route.Length - along, Math.Max(0.9, speed * speed / (2 * BRAKE_HARD) + 0.6));
        foreach (var other in world.Agents)
        {
            if (other == agent || other.Z > Road.NORTH_KERB + BODY_GAP || other.Z < Road.SOUTH_KERB - BODY_GAP || StoryOf(other) != 0 ||
                Math.Abs(other.X - agent.X) > 8 || PostureOf(other)?.Type == "ride") continue;
            // (Whoever is beside it or behind is not in its way.)
            if ((other.X - here.X) * here.Hx + (other.Z - here.Z) * here.Hz < -Road.AXLE) continue;
            var now = Road.Distance(here, other.X, other.Z);
            for (var ahead = Math.Min(0.3, reach); ; ahead = Math.Min(reach, ahead + 0.3))
            {
                var then = Road.Distance(route.At(along + ahead), other.X, other.Z);
                if (then < BODY_GAP && (then < now - 1e-6 || then == 0)) return other;
                if (ahead >= reach) break;
            }
        }
        return null;
    }

    /// <summary>A step on foot that goes into the car another one rides in, or in front of it where it could no longer stop.</summary>
    internal static bool InsideCar(Agent walker, Agent other, double x, double z)
    {
        if (RideOf(other) is not { } ride || PostureOf(walker)?.Type == "ride") return false;
        var car = new CarPose(other.X, other.Z, JsTrig.Sin(other.Yaw), JsTrig.Cos(other.Yaw));
        var room = Bodies.BodyRadius(walker.Appearance);
        if (Nearer(car)) return true;
        if (ride.Speed is not > 0.3 || Math.Abs(ride.Waypoints![0].X) > 1000) return false;
        var route = RouteOf(ride);
        var stop = ride.Speed.Value * ride.Speed.Value / (2 * BRAKE_HARD) + 0.3;
        return Nearer(route.At(ride.Along!.Value + stop / 2)) || Nearer(route.At(ride.Along.Value + stop));

        // (Against it already, they may still step away or along it.)
        bool Nearer(in CarPose pose)
        {
            var there = Road.Distance(pose, x, z);
            return there < room && there < Road.Distance(pose, walker.X, walker.Z) - 1e-9;
        }
    }

    /// <summary>A way on foot goes round a car that stands.</summary>
    static void AvoidCars(World world, Agent agent, double story, double goalX, double goalZ, List<Avoid> avoid)
    {
        if (story != 0) return;
        foreach (var other in world.Agents)
        {
            if (other == agent || RideOf(other) is not { } ride || ride.Speed > 0.5 || JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) > 8) continue;
            // (Not so wide that where they are or where they go is taken up by it.)
            var room = Math.Min(1.65, Math.Min(JsMath.Hypot(other.X - agent.X, other.Z - agent.Z), JsMath.Hypot(other.X - goalX, other.Z - goalZ)) - 0.05);
            if (room > 0.6) avoid.Add(new Avoid(other.X, other.Z, room));
        }
    }

    /// <summary>A car that stands near them, across a straight piece of their way.</summary>
    static bool CarBetween(World world, Agent agent, double ax, double az, double bx, double bz, double story)
    {
        if (story != 0) return false;
        foreach (var other in world.Agents)
        {
            if (other == agent || RideOf(other) is not { } ride || ride.Speed > 0.5 || JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) > 8) continue;
            var car = new CarPose(other.X, other.Z, JsTrig.Sin(other.Yaw), JsTrig.Cos(other.Yaw));
            // (Where they already are, or mean to end up, right beside it: that is not in the way.)
            var room = Math.Min(Grid.BODY_RADIUS + 0.05, Math.Min(Road.Distance(car, ax, az), Road.Distance(car, bx, bz)) - 0.01);
            var slices = Math.Max(1, Math.Ceiling(JsMath.Hypot(bx - ax, bz - az) / 0.2));
            for (var i = 1; i < slices; i++)
                if (Road.Distance(car, ax + (bx - ax) * i / slices, az + (bz - az) * i / slices) <= Math.Max(0, room)) return true;
        }
        return false;
    }

    const double BRAKE_HARD = 2 * Road.BRAKE;

    /// <summary>Braking, down to a stand. (What rounding left of the speed was no stand: such a car neither drove nor lost its patience.)</summary>
    static double Slower(double speed, double by) => speed - by > 1e-6 ? speed - by : 0;

    static void Drive(World world, Agent agent, Action action, double realSeconds)
    {
        if (action is not { Along: >= 0 and var at, Waypoints.Count: 2 })
        {
            // They have no car any more, or never got one in an old save: they take another from the kerb where they are.
            var to = action.Aim!;
            Commit(world, agent, action, null);
            Depart(world, agent, to, "ride");
            return;
        }
        var route = RouteOf(action);
        var here = route.At(at);
        if (Math.Abs(here.X - agent.X) + Math.Abs(here.Z - agent.Z) > 0.5)
        {
            // Put by for something else, and taken up again somewhere else: they need another car.
            var aim = action.Aim!;
            Commit(world, agent, action, null);
            Depart(world, agent, aim, "ride");
            return;
        }
        if (action.Stage is GETTING_IN or GETTING_OUT)
        {
            var (stage, whole) = (action.Stage, action.Stage == GETTING_IN ? GET_IN : GET_OUT);
            var spent = (action.StageTime ?? 0) + realSeconds;
            // (Written so that a number that is none ends it too.)
            if (spent < whole) { action.StageTime = spent; return; }
            (action.Stage, action.StageTime) = (null, null);
            if (stage == GETTING_OUT) { WalkFromHere(world, agent, action); return; }
            realSeconds = Math.Clamp(spent - whole, 0, realSeconds);
        }
        var speed = action.Speed ?? 0;
        for (var left = realSeconds; left > 1e-9; left -= DRIVE_STEP)
        {
            var dt = Math.Min(left, DRIVE_STEP);
            if (BodyInTheWay(world, agent, route, at, speed) is { } body)
            {
                var slower = Slower(speed, BRAKE_HARD * dt);
                at += (speed + slower) / 2 * dt;
                speed = slower;
                ToTheKerb(world, body);
                if (speed == 0) action.Stuck = (action.Stuck ?? 0) + dt;
            }
            else
            {
                // Faster if there is road for it, else as fast, else slower. The last claims nothing the car had not already.
                var moved = false;
                Agent? before = null;
                Span<double> choices = stackalloc[] { speed + Road.PICK_UP * dt, speed };
                foreach (var choice in choices)
                {
                    var next = Math.Min(choice, route.Limit(at));
                    var to = Math.Min(route.Length, at + (speed + next) / 2 * dt);
                    // (What it holds already it need not ask for.)
                    if (next <= 0 || route.Claim(to, next) > route.Claim(at, speed) && (before = RoadTaken(world, agent, route, to, next)) != null) continue;
                    (at, speed, moved) = (to, next, true);
                    break;
                }
                if (!moved)
                {
                    var next = Slower(speed, Road.BRAKE * dt);
                    at = Math.Min(route.Length, at + (speed > Road.BRAKE * dt ? (speed + next) / 2 * dt : speed * speed / (2 * Road.BRAKE)));
                    speed = next;
                }
                if (speed > 0.3) action.Stuck = 0;
                else if (!moved)
                {
                    var stood = action.Stuck ?? 0;
                    action.Stuck = stood + dt;
                    // (Of two that wait for each other only one goes elsewhere, and the other has the road.)
                    var patience = before != null && string.CompareOrdinal(before.Id, agent.Id) < 0 ? AFTER_YOU : OTHER_PLACE;
                    if (action.Stuck > patience && Math.Floor(stood * 2) != Math.Floor(action.Stuck.Value * 2) &&
                        at <= route.In && OtherPlace(world, agent, action, route, at)) route = RouteOf(action);
                }
            }
            action.Along = at;
            action.Speed = speed;
            here = route.At(at);
            (agent.X, agent.Z, agent.Yaw, agent.Story) = (here.X, here.Z, here.Yaw, 0);
            if (route.Length - at < 0.05)
            {
                (action.Speed, action.Stage, action.StageTime) = (0, GETTING_OUT, 0);
                return;
            }
            if (action.Stuck > WALK_ON)
            {
                WalkFromHere(world, agent, action);
                return;
            }
        }
    }

    /// <summary>Those who only stand in the road, in a chat or not, go over to the pavement when a car comes, and talk on there.</summary>
    static void ToTheKerb(World world, Agent body)
    {
        if (!Aside(body)) return;
        var north = Road.North(body.Z);
        var group = SocialModel.GroupOf(world, body.Id);
        var with = Channels.LiveTalk(body)?.PartnerId;
        if (group != null && Road.WaitZ(north) - group.Center.Z is var over)
        {
            group.Center.Z += over;
            foreach (var slot in group.Slots) slot.Z += over;
        }
        foreach (var other in world.Agents)
            if (other != body && (other.Id == with || group != null && group.MemberIds.Contains(other.Id)) &&
                other.Z < Road.NORTH_KERB + BODY_GAP && other.Z > Road.SOUTH_KERB - BODY_GAP) Aside(other);

        bool Aside(Agent who)
        {
            if (StoryOf(who) != 0) return false;
            if (who.Channels is { } channels && Channels.IsBlocked(channels, "posture")) return false;
            var posture = who.Channels?.Posture ?? (who.Action?.Type != "talk" ? who.Action : null);
            if (posture is { Type: "go", Next.Type: "idle", Stage: TO_THE_KERB }) return true;
            if (posture != null && !(posture is { Type: "go", Next.Type: "idle", Waypoints.Count: 0 })) return false;
            var z = Road.WaitZ(Road.North(body.Z));
            if (ClearSpot(world, who, who.X, z, 0) is not { } spot) return false;
            Take(who, new Action { Type = "go", Waypoints = new List<Waypoint> { new(spot.X, spot.Z, 0) }, Next = Followup.Idle(), Stuck = 0, Stage = TO_THE_KERB }, true);
            return true;
        }
    }

    /// <summary>Nobody stands about in the lane to talk: they go over to the pavement and talk there.</summary>
    internal static void TalkOffTheRoad(World world)
    {
        foreach (var agent in world.Agents)
            if (Road.On(agent.X, agent.Z) && StoryOf(agent) == 0 && Channels.LiveTalk(agent) != null && RideOf(agent) == null) ToTheKerb(world, agent);
    }

    const string TO_THE_KERB = "kerb", AFTER_TALK = "after-talk";

    /// <summary>What becomes of a ride they got out of for something else: another car, once that is over.</summary>
    static Action AnotherCar(CommuteAim aim) => new()
    {
        Type = "go", Waypoints = new List<Waypoint>(), Next = new Followup { Type = "board", Aim = aim }, Stuck = 0, Stage = AFTER_TALK,
    };

    /// <summary>A ride out of a save can go on: it is from before cars kept to the road, or somewhere on a way there is.</summary>
    internal static bool OnItsWay(Action ride)
    {
        if (ride.Speed is { } speed && !(speed >= 0 && speed <= RIDE_SPEED + 0.01)) return false;
        if (ride.StageTime is { } time && !(time >= 0 && time <= GET_IN)) return false;
        if (ride.Along is not { } along) return true;
        if (ride.Waypoints!.Count != 2) return false;
        foreach (var end in ride.Waypoints) if (end.X < Road.WEST || end.X > Road.EAST) return false;
        var route = RouteOf(ride);
        return route.Fits && along >= 0 && along <= route.Length + 0.01;
    }

    /// <summary>
    /// Somebody else stands where this one is to pull in, or waits where it is to turn round: on to the next place along
    /// the same kerb that it can get to, if there is one.
    /// </summary>
    static bool OtherPlace(World world, Agent agent, Action action, in Road.Route route, double at)
    {
        var (from, to) = (action.Waypoints![0], action.Waypoints[1]);
        // (Only from right before it. Held up further back, they still mean to stop at the door.)
        if (route.In - at > 2) return false;
        for (var k = 1; k <= 4; k++)
        {
            var x = to.X + route.Way * k * (2 * Road.HALF_LENGTH + CAR_GAP + 0.4);
            if (Road.SetDownX(from.X, x, Road.North(to.Z)) != x) return false;
            var other = new Road.Route(from.X, Road.North(from.Z), x, Road.North(to.Z));
            if (RoadTaken(world, agent, other, at, 0, other.Length) != null) continue;
            action.Waypoints[1] = new Waypoint(x, to.Z);
            action.Stuck = 0;
            return true;
        }
        return false;
    }

    /// <summary>Room for a car to be there from one moment to the next: no other claims it and nobody stands in it.</summary>
    static bool StandClear(World world, Agent agent, in CarPose pose)
    {
        Span<CarPose> theirs = stackalloc CarPose[LOOKS];
        foreach (var other in world.Agents)
        {
            if (other == agent) continue;
            if (RideOf(other) is not { } ride)
            {
                if (StoryOf(other) == 0 && PostureOf(other)?.Type != "ride" && Road.Distance(pose, other.X, other.Z) < BODY_GAP) return false;
                continue;
            }
            var way = RouteOf(ride);
            var taken = Look(way, ride.Along!.Value, way.Claim(ride.Along.Value, ride.Speed ?? 0), theirs);
            for (var k = 0; k < taken; k++) if (Road.TooNear(pose, theirs[k], CAR_GAP, CAR_SIDE)) return false;
        }
        return true;
    }

    /// <summary>The end of a ride, where it was going or where it got to: out at the kerb, and on foot from there.</summary>
    static void WalkFromHere(World world, Agent agent, Action action)
    {
        var aim = action.Aim!;
        var goal = Commute.AlightAt(agent, aim);
        Commit(world, agent, action, null);
        if (goal != null) Go(world, agent, goal.Value.X, goal.Value.Z, new Followup { Type = "arrive", Aim = aim, By = "ride" });
    }

    /// <summary>Whoever leaves a car, for whatever reason, stands on the pavement beside it and not in the road.</summary>
    static void StepOut(World world, Agent agent, Action? ride)
    {
        if (ride is not { Type: "ride", Along: >= 0 and var at, Waypoints.Count: 2 }) return;
        var route = RouteOf(ride);
        var pose = route.At(at);
        // (Put by, and they have been elsewhere since.)
        if (Math.Abs(pose.X - agent.X) + Math.Abs(pose.Z - agent.Z) > 0.5) return;
        var north = Road.North(pose.Z);
        agent.Story = 0;
        var spot = ClearSpot(world, agent, pose.X, Road.WaitZ(north), 0);
        (agent.X, agent.Z) = spot != null ? (spot.X, spot.Z) : (pose.X, Road.WaitZ(north));
        ride.Along = null;
    }

    /// <summary>Where they wait for a car: at the kerb by the door they come out of.</summary>
    static Spot KerbFor(Agent agent)
    {
        var x = Commute.AtHome(agent) ? Commute.HomeDoor(agent).X :
            Workplaces.InsideWorkplace(agent.X, agent.Z) is { } site ? site.DoorX :
            Layout.InsideClosedHouse(agent.X, agent.Z) is { } host && Households.DoorStep(host.Id) is { } door ? door.X : agent.X;
        return new(Road.PickUpX(x), Road.WaitZ(Road.North(agent.Z)));
    }

    /// <summary>
    /// A car here and one that stands at the other kerb would be in each other's way where one of them turns out: neither
    /// could go first.
    /// </summary>
    static bool Shut(World world, Agent agent, in Road.Route route)
    {
        Span<CarPose> sweep = stackalloc CarPose[LOOKS];
        foreach (var other in world.Agents)
        {
            if (other == agent || Math.Abs(other.X - agent.X) > 60 || RideOf(other) is not { Along: < 0.05 } ride) continue;
            var theirs = RouteOf(ride);
            if (Meets(route, theirs.At(0), sweep) || Meets(theirs, route.At(0), sweep)) return true;
        }
        return false;

        static bool Meets(in Road.Route turning, in CarPose stands, Span<CarPose> sweep)
        {
            if (!turning.TurnsOut(0)) return false;
            var count = Look(turning, 0, turning.Out, sweep);
            for (var i = 0; i < count; i++) if (Road.TooNear(sweep[i], stands, TURN_GAP, CAR_SIDE)) return true;
            return false;
        }
    }

    /// <summary>Get into a car here, or walk to the nearest place along the kerb where one can pull up.</summary>
    static void Board(World world, Agent agent, CommuteAim aim, Spot goal)
    {
        var north = Road.North(agent.Z);
        var door = Commute.StreetStop(agent, aim)!.Value.X;
        var toNorth = Road.North(goal.Z);
        double? free = null;
        for (var k = 0; k <= 2 * (Road.EAST - Road.WEST) / 1.2; k++)
        {
            var x = Road.PickUpX(agent.X + (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 1.2);
            if (!StandClear(world, agent, new Road.Route(x, north, x + (north ? 40 : -40), north).At(0))) continue;
            if (Shut(world, agent, new Road.Route(x, north, Road.SetDownX(x, door, toNorth), toNorth))) continue;
            free = x;
            break;
        }
        if (free is not { } best)
        {
            // (Cars all along the kerb.)
            Go(world, agent, goal.X, goal.Z, new Followup { Type = "arrive", Aim = aim, By = "walk" });
            return;
        }
        if (Math.Abs(best - agent.X) > 1.3)
        {
            Go(world, agent, best, Road.WaitZ(north), new Followup { Type = "board", Aim = aim });
            return;
        }
        var to = Road.SetDownX(best, door, toNorth);
        var route = new Road.Route(best, north, to, toNorth);
        if (route.Fits) to = Workday.LastStop(world, agent, aim, best, to, route.Seconds);
        route = new Road.Route(best, north, to, toNorth);
        // (Nobody turns a car round twice to get to the next door.)
        if (!route.Fits || Math.Abs(to - best) < Road.SwerveX + 1)
        {
            Go(world, agent, goal.X, goal.Z, new Followup { Type = "arrive", Aim = aim, By = "walk" });
            return;
        }
        Take(agent, new Action
        {
            Type = "ride",
            Waypoints = new List<Waypoint> { new(best, Road.StandZ(north)), new(to, Road.StandZ(toNorth)) },
            Aim = aim, Stuck = 0, Along = 0, Speed = 0, Stage = GETTING_IN, StageTime = 0,
        });
        var pose = route.At(0);
        (agent.X, agent.Z, agent.Yaw, agent.Story) = (pose.X, pose.Z, pose.Yaw, 0);
    }

    /// <summary>A ride from before cars kept to the road goes on from beside where it was: on the driving line, clear of the others.</summary>
    static bool JoinRoad(World world, Agent agent, Action action)
    {
        if (Commute.StreetStop(agent, action.Aim!) is not { } stop || Commute.AlightAt(agent, action.Aim!) is not { } goal) return false;
        // (All but there, there is no road left to pull in on: they get out and walk.)
        if (Math.Abs(stop.X - agent.X) < Road.SwerveX + 1) return false;
        var north = Road.North(goal.Z);
        for (var k = 0; k <= 24; k++)
        {
            var x = Road.PickUpX(agent.X + (k % 2 == 0 ? -1 : 1) * ((k + 1) / 2));
            var to = Road.SetDownX(x, stop.X, north);
            var (from, side, along) = Road.Under(x, to);
            var route = new Road.Route(from, side, to, north);
            if (!route.Fits) continue;
            var pose = route.At(along);
            if (pose.X < Road.WEST + 2 || pose.X > Road.EAST - 2 || !StandClear(world, agent, pose)) continue;
            action.Waypoints = new List<Waypoint> { new(from, Road.StandZ(side)), new(to, Road.StandZ(north)) };
            (action.Along, action.Speed, action.Stuck) = (along, 0, 0);
            (agent.X, agent.Z, agent.Yaw, agent.Story) = (pose.X, pose.Z, pose.Yaw, 0);
            return true;
        }
        return false;
    }

    /// <summary>Rides in a save from before cars kept to the road are on it before anything is drawn.</summary>
    internal static void JoinRoads(World world)
    {
        if (!Rhythm.On(world)) return;
        foreach (var agent in world.Agents)
            if (PostureOf(agent) is { Type: "ride", Along: null, Speed: null } ride) JoinRoad(world, agent, ride);
    }
}
