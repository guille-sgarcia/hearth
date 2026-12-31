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
    /// <summary>Kept clear of people on the road.</summary>
    const double BODY_GAP = Grid.BODY_RADIUS + 0.12;
    /// <summary>Steps small enough that a car drives as well at the fastest pace.</summary>
    const double DRIVE_STEP = 0.05;
    /// <summary>Seconds of waiting: until it looks for another place at the kerb, until people are asked to step aside, until the passenger walks.</summary>
    const double OTHER_PLACE = 2, STEP_ASIDE = 1.5, WALK_ON = 20;
    const double LOOK = 0.5;
    const int LOOKS = 100;

    static Action? RideOf(Agent agent) => PostureOf(agent) is { Type: "ride", Along: not null, Waypoints.Count: 2 } ride ? ride : null;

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
        for (var step = Math.Floor(from / LOOK) + 1; step * LOOK < to && count < LOOKS - 1; step++) poses[count++] = route.At(step * LOOK);
        if (to > from) poses[count++] = route.At(to);
        return count;
    }

    static bool RoadClear(World world, Agent agent, in Road.Route route, double along, double speed)
    {
        Span<CarPose> mine = stackalloc CarPose[LOOKS], theirs = stackalloc CarPose[LOOKS];
        var count = 0;
        foreach (var other in world.Agents)
        {
            if (other == agent || Math.Abs(other.X - agent.X) > 60 || RideOf(other) is not { } ride) continue;
            if (count == 0) count = Look(route, along, route.Claim(along, speed), mine);
            var way = RouteOf(ride);
            var taken = Look(way, ride.Along!.Value, way.Claim(ride.Along.Value, ride.Speed ?? 0), theirs);
            for (var i = 0; i < count; i++)
                for (var k = 0; k < taken; k++)
                    if (Road.TooNear(mine[i], theirs[k], CAR_GAP, CAR_SIDE)) return false;
        }
        return true;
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
            if ((other.X - here.X) * here.Hx + (other.Z - here.Z) * here.Hz < 0) continue;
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

    /// <summary>Somebody on foot at a point would be in the car another one rides in.</summary>
    internal static bool InsideCar(Agent walker, Agent other, double x, double z)
    {
        if (RideOf(other) == null || PostureOf(walker)?.Type == "ride") return false;
        var car = new CarPose(other.X, other.Z, JsTrig.Sin(other.Yaw), JsTrig.Cos(other.Yaw));
        var there = Road.Distance(car, x, z);
        // (Against it already, they may still step away.)
        return there < Bodies.BodyRadius(walker.Appearance) && there <= Road.Distance(car, walker.X, walker.Z);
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

    const double BRAKE_HARD = 2 * Road.BRAKE;

    static void Drive(World world, Agent agent, Action action, double realSeconds)
    {
        if (action.Along is not { } at || action.Waypoints!.Count != 2)
        {
            if (!JoinRoad(world, agent, action)) WalkFromHere(world, agent, action);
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
        var speed = action.Speed ?? 0;
        for (var left = realSeconds; left > 1e-9; left -= DRIVE_STEP)
        {
            var dt = Math.Min(left, DRIVE_STEP);
            if (BodyInTheWay(world, agent, route, at, speed) is { } body)
            {
                var slower = Math.Max(0, speed - BRAKE_HARD * dt);
                at += (speed + slower) / 2 * dt;
                speed = slower;
                if (speed == 0)
                {
                    action.Stuck = (action.Stuck ?? 0) + dt;
                    if (action.Stuck > STEP_ASIDE) MakeWay(world, body, agent, body.X, body.Z);
                }
            }
            else
            {
                // Faster if there is road for it, else as fast, else slower. The last claims nothing the car had not already.
                var moved = false;
                Span<double> choices = stackalloc[] { speed + Road.PICK_UP * dt, speed };
                foreach (var choice in choices)
                {
                    var next = Math.Min(choice, route.Limit(at));
                    var to = Math.Min(route.Length, at + (speed + next) / 2 * dt);
                    // (What it holds already it need not ask for.)
                    if (next <= 0 || route.Claim(to, next) > route.Claim(at, speed) && !RoadClear(world, agent, route, to, next)) continue;
                    (at, speed, moved) = (to, next, true);
                    break;
                }
                if (!moved)
                {
                    var next = Math.Max(0, speed - Road.BRAKE * dt);
                    at = Math.Min(route.Length, at + (speed > Road.BRAKE * dt ? (speed + next) / 2 * dt : speed * speed / (2 * Road.BRAKE)));
                    speed = next;
                }
                if (speed > 0.3) action.Stuck = 0;
                else if (!moved)
                {
                    action.Stuck = (action.Stuck ?? 0) + dt;
                    if (action.Stuck > OTHER_PLACE && at <= route.In && OtherPlace(world, agent, action, route, at)) route = RouteOf(action);
                }
            }
            action.Along = at;
            action.Speed = speed;
            here = route.At(at);
            (agent.X, agent.Z, agent.Yaw, agent.Story) = (here.X, here.Z, here.Yaw, 0);
            if (route.Length - at < 0.05 || action.Stuck > WALK_ON)
            {
                WalkFromHere(world, agent, action);
                return;
            }
        }
    }

    /// <summary>Somebody else stands where this one is to pull in: the next free place along the same kerb, if there is one.</summary>
    static bool OtherPlace(World world, Agent agent, Action action, in Road.Route route, double at)
    {
        var (from, to) = (action.Waypoints![0], action.Waypoints[1]);
        // (Only from right before it. Held up further back, they still mean to stop at the door.)
        if (route.In - at > 2) return false;
        for (var k = 1; k <= 3; k++)
        {
            var x = to.X + route.Way * k * (2 * Road.HALF_LENGTH + CAR_GAP + 0.4);
            if (Road.SetDownX(from.X, x, Road.North(to.Z)) != x) return false;
            var other = new Road.Route(from.X, Road.North(from.Z), x, Road.North(to.Z));
            if (!StandClear(world, agent, other.At(other.Length))) continue;
            action.Waypoints[1] = new Waypoint(x, to.Z);
            action.Stuck = 0;
            return true;
        }
        return false;
    }

    static bool StandClear(World world, Agent agent, in CarPose pose)
    {
        Span<CarPose> theirs = stackalloc CarPose[LOOKS];
        foreach (var other in world.Agents)
        {
            if (other == agent || RideOf(other) is not { } ride) continue;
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
        if (ride is not { Type: "ride", Along: { } at, Waypoints.Count: 2 }) return;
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

    /// <summary>Get into a car here, or walk to the nearest place along the kerb where one can pull up.</summary>
    static void Board(World world, Agent agent, CommuteAim aim, Spot goal)
    {
        var north = Road.North(agent.Z);
        var door = Commute.StreetStop(agent, aim)!.Value.X;
        var best = Road.PickUpX(agent.X);
        for (var k = 0; k <= 16; k++)
        {
            var x = Road.PickUpX(agent.X + (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 1.2);
            if (!StandClear(world, agent, new Road.Route(x, north, x + (north ? 40 : -40), north).At(0))) continue;
            best = x;
            break;
        }
        if (Math.Abs(best - agent.X) > 1.3)
        {
            Go(world, agent, best, Road.WaitZ(north), new Followup { Type = "board", Aim = aim });
            return;
        }
        var toNorth = Road.North(goal.Z);
        var to = Road.SetDownX(best, door, toNorth);
        var route = new Road.Route(best, north, to, toNorth);
        if (route.Fits) to = Workday.LastStop(world, agent, aim, best, to, route.Seconds);
        route = new Road.Route(best, north, to, toNorth);
        if (!route.Fits)
        {
            Go(world, agent, goal.X, goal.Z, new Followup { Type = "arrive", Aim = aim, By = "walk" });
            return;
        }
        Take(agent, new Action
        {
            Type = "ride",
            Waypoints = new List<Waypoint> { new(best, Road.StandZ(north)), new(to, Road.StandZ(toNorth)) },
            Aim = aim, Stuck = 0, Along = 0, Speed = 0,
        });
        var pose = route.At(0);
        (agent.X, agent.Z, agent.Yaw, agent.Story) = (pose.X, pose.Z, pose.Yaw, 0);
    }

    /// <summary>A ride from before cars kept to the road goes on from beside where it was: on the driving line, clear of the others.</summary>
    static bool JoinRoad(World world, Agent agent, Action action)
    {
        if (Commute.StreetStop(agent, action.Aim!) is not { } stop || Commute.AlightAt(agent, action.Aim!) is not { } goal) return false;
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
            if (PostureOf(agent) is { Type: "ride", Along: null } ride) JoinRoad(world, agent, ride);
    }
}
