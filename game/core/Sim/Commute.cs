using System;
using System.Collections.Generic;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public readonly record struct CommuteChoice(double Meters, bool Wet, bool Late);

/// <summary>commute.ts `LaneJob` (renamed: lane-jobs.ts has a LaneJob of its own).</summary>
public sealed record CommuteJob(WorkSite Site, double Start, double End);

internal readonly record struct WorkJourney(CommuteJob Job, string Mode, double Minutes, double LeaveBy, double BoardingMinutes = 0);

/// <summary>commute.ts: walk or ride between home and a Cinder Lane workplace.</summary>
public static class Commute
{
    public const double WALK_ALWAYS = 8;
    public const double WALK_WHEN_PRESSED = 16;
    public const double WALK_WHEN_FAIR = 42;
    public const double COMMUTE_LEAD_MINUTES = 20;
    public const double LATE_AFTER_MINUTES = 6;

    /// <summary>"walk" or "ride".</summary>
    public static string ChooseCommute(CommuteChoice choice)
    {
        var meters = Math.Max(0, choice.Meters);
        if (!(meters > WALK_ALWAYS)) return "walk";
        if (choice.Wet || choice.Late) return meters > WALK_WHEN_PRESSED ? "ride" : "walk";
        return meters > WALK_WHEN_FAIR ? "ride" : "walk";
    }

    public static bool LaneIsWet(World world) => Weathers.WeatherOf(world).Wet;

    public static bool LaneIsWet(double seed, double day, double minute, bool fairStart = false) =>
        Weathers.WeatherAt(seed, day, minute, Seasons.DEFAULT_SEASON_DAYS, fairStart).Wet;

    public static CommuteJob? LaneJob(World world, Agent agent) =>
        agent.Role == "player" ? null : Schedule(world, agent);

    // The timetable belongs to the catalogue. Only the person's current
    // employment needs to be read again at each substep.
    static readonly Dictionary<string, CommuteJob> Timetable = BuildTimetable();

    static Dictionary<string, CommuteJob> BuildTimetable()
    {
        var shifts = new Dictionary<string, CommuteJob>(StringComparer.Ordinal);
        // (The station is not among the retail places, and its career is not in the catalogue.)
        foreach (var site in Workplaces.AllSites)
            if (Careers.CareerOf(site.CareerId) is { } career)
                shifts.TryAdd(career.Id, new(site, career.ShiftStartSeconds / 60, career.ShiftEndSeconds / 60));
        return shifts;
    }

    // Only residents keep an attendance record. The player earns pay in blocks of time on site.
    internal static CommuteJob? Schedule(World world, Agent agent)
    {
        if (agent.Life != null && LifeStages.Young(agent.Life.Stage)) return null;
        if (world.Economy?.Households is not { } households) return null;
        foreach (var household in households)
        {
            Employment? job = null;
            foreach (var item in household.Employments) if (item.CharacterId == agent.Id) { job = item; break; }
            if (job == null) continue;
            return job.CareerId == null ? null : Timetable.GetValueOrDefault(job.CareerId);
        }
        return null;
    }

    internal static CommuteJob? Today(World world, Agent agent)
    {
        if (world.LifeOff || !Rhythm.On(world) || agent.Life?.OffDay == world.Clock.Day || agent.Life?.LeftWork == world.Clock.Day || Law.Kept(world, agent.Id) ||
            Jobs.LettingShiftRun(world, agent.Id) || Schedule(world, agent) is not { } job ||
            !Town.WorkDay(job.Site.CareerId, world.Clock.Day)) return null;
        return job;
    }

    // At faster paces rounding each corner consumes a longer step.
    internal static double Corners(World world) => 5 + Math.Max(1, world.Clock.TimeScale / Time.DEFAULT_TIMESCALE);

    // The resident lead is a minimum. A longer ride also needs time to reach the
    // street and walk from the stop. Allow for getting out of the house and the
    // pause between choices, then give the player a stable five-minute clock time.
    internal static WorkJourney Plan(World world, Agent agent, CommuteJob job, bool onFoot = false, Spot? afterUse = null, double? afterStory = null)
    {
        var site = job.Site;
        if (onFoot)
        {
            // From the house door along the pavement, and straight across the road
            // if it is on the other side. The cab graph goes back to a junction,
            // a detour the pedestrian never makes.
            var start = AtHome(agent) ? HomeDoor(agent) :
                Layout.InsideClosedHouse(agent.X, agent.Z) is { } host && Households.DoorStep(host.Id) is { } door
                    ? new Spot(door.X, door.Z) : new Spot(agent.X, agent.Z);
            var metres = double.Hypot(agent.X - start.X, agent.Z - start.Z) +
                Math.Abs(site.DoorX - start.X) + Math.Abs(start.Z) + Math.Abs(site.DoorZ);
            var duration = metres * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;
            return new(job, "walk", duration, job.Start - Math.Ceiling(duration + Corners(world)));
        }
        // The horizontal distance alone can already guarantee the ride.
        var from = afterUse ?? new Spot(agent.X, agent.Z);
        var dx = Math.Abs(site.UseX - from.X);
        var distance = dx > WALK_WHEN_FAIR ? dx
            : CommuteMeters(from, new Spot(site.UseX, site.UseZ));
        var late = RunningLate(world.Clock.Minute, job.Start, false);
        var mode = ChooseCommute(new CommuteChoice(distance, Weathers.WeatherOf(world).Wet, late));
        var minutes = distance * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;
        double boarding = 0;
        if (mode == "ride")
        {
            var north = Road.North(from.Z);
            var pickUp = Road.PickUpX(from.X);
            var toNorth = Road.North(site.UseZ);
            var setDown = Road.SetDownX(pickUp, site.DoorX, toNorth);
            var route = new Road.Route(pickUp, north, setDown, toNorth);
            // (Too near to pull out and in again: they walk it.)
            if (route.Fits)
            {
                boarding = Time.DEFAULT_TIMESCALE * (Actions.GET_IN + Actions.GET_OUT);
                var walk = Math.Abs(pickUp - from.X) + Math.Abs(from.Z - Road.WaitZ(north)) +
                    Math.Abs(site.UseX - setDown) + Math.Abs(site.UseZ - Road.WaitZ(toNorth));
                minutes = Time.DEFAULT_TIMESCALE * (walk / Actions.WALK_SPEED + route.Seconds);
            }
        }
        var floor = afterUse != null ? afterStory ?? 0 : agent.Story ?? 0;
        if (floor != 0 && Rhythm.On(world)) minutes += Actions.StairsBetween(from, floor, HomeDoor(agent), 0) * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;
        var margin = agent.Role != "player" ? 4 + 12 * Needs.TraitAxis(agent.Traits.Diligence, .5) : 18;
        // Keep the same deadline in rain. On a fine day any time actually
        // left over after boarding can go towards walking the last stretch.
        if (mode == "ride" && agent.Role == "resident" && Autonomy.Full(agent) && agent.Needs.Hunger >= 29)
            margin += 15;
        var lead = Math.Max(COMMUTE_LEAD_MINUTES, 5 * Math.Ceiling((minutes + margin) / 5));
        return new WorkJourney(job, mode, minutes, job.Start - lead, boarding);
    }

    internal readonly record struct DepartureKey(double Minute, CommuteJob Job, double X, double Z,
        bool Wet, bool ExtraTime, double Diligence);

    // Early shift checks can run many times during one minute at a gathering.
    // Replan immediately if the worker moves or a travel condition changes.
    internal static double EarlyLeaveBy(World world, Agent agent, CommuteJob job)
    {
        var key = new DepartureKey(Math.Floor(Life.Now(world)), job, agent.X, agent.Z,
            Weathers.WeatherOf(world).Wet, Autonomy.Full(agent) && agent.Needs.Hunger >= 29, agent.Traits.Diligence);
        if (agent.EarlyDeparture is { } cached && cached.Key == key) return cached.LeaveBy;
        var due = Plan(world, agent, job).LeaveBy;
        agent.EarlyDeparture = (key, due);
        return due;
    }

    public static string? WorkReminder(World world, Agent agent)
    {
        if (agent.Role != "player" || Autonomy.Acts(agent) || Today(world, agent) is not { } job ||
            world.Clock.Minute >= job.Start || AtWorkplace(agent, job.Site) ||
            WorkTrip(agent.Action) || agent.Action?.Next?.WorkplaceId == job.Site.Id) return null;
        // A manual "Attend" order walks straight there.
        var walk = Plan(world, agent, job, onFoot: true);
        if (world.Clock.Minute < walk.LeaveBy - 45) return null;
        return $"Work at {Time.FormatClock(job.Start)}, leave by {Time.FormatClock(walk.LeaveBy)}";
    }

    static Structure? HouseOf(Agent agent)
    {
        return Layout.StructureById(agent.HomeChunkId) is { Kind: "house", DoorX: not null } home ? home : null;
    }

    /// <summary>Just inside the front door.</summary>
    public static Spot HomeDoor(Agent agent)
    {
        var home = HouseOf(agent);
        if (Hearth.Core.Building.Occupy.WalkField().Entries.TryGetValue(agent.HomeChunkId, out var entry)) return entry.Inside;
        if (home == null || home.DoorX == null) return new Spot(agent.X, agent.Z);
        var south = home.MinZ >= 0;
        return new Spot(home.DoorX.Value, south ? home.MinZ + 0.75 : home.MaxZ - 0.75);
    }

    public static bool AtHome(Agent agent)
    {
        var home = HouseOf(agent);
        if (home == null) return false;
        if (HomePlots.Find(home.Id) != null) return Layout.InsideClosedHouse(agent.X, agent.Z)?.Id == home.Id;
        return agent.X > home.MinX && agent.X < home.MaxX && agent.Z > home.MinZ && agent.Z < home.MaxZ;
    }

    public static bool AtWorkplace(Agent agent, WorkSite site)
    {
        if (Workplaces.InsideWorkplace(agent.X, agent.Z)?.Id == site.Id) return true;
        return JsMath.Hypot(agent.X - site.UseX, agent.Z - site.UseZ) < 1.6;
    }

    static WorkSite? Site(string? id)
    {
        foreach (var item in Workplaces.AllSites) if (item.Id == id) return item;
        return null;
    }

    public static Spot? AlightAt(Agent agent, CommuteAim aim)
    {
        if (aim.Place == "home") return HomeDoor(agent);
        var site = Site(aim.WorkplaceId);
        if (site == null) return null;
        return new Spot(site.UseX, site.UseZ);
    }

    public static Spot? StreetStop(Agent agent, CommuteAim aim)
    {
        if (aim.Place == "home") return new Spot(HomeDoor(agent).X, StreetMap.LANE_Z);
        var site = Site(aim.WorkplaceId);
        if (site == null) return null;
        return new Spot(site.DoorX, StreetMap.LANE_Z);
    }

    public static double CommuteMeters(Spot from, Spot to)
    {
        var route = StreetMap.RouteTo(from, to, null);
        if (route == null || route.Count == 0) return JsMath.Hypot(to.X - from.X, to.Z - from.Z);
        var meters = JsMath.Hypot(route[0].X - from.X, route[0].Z - from.Z);
        for (var i = 1; i < route.Count; i += 1)
        {
            var prev = route[i - 1];
            var next = route[i];
            meters += JsMath.Hypot(next.X - prev.X, next.Z - prev.Z);
        }
        return meters;
    }

    public static List<Spot> RideStops(double fromX, double toX)
    {
        var from = new Spot(fromX, StreetMap.LANE_Z);
        var to = new Spot(toX, StreetMap.LANE_Z);
        var routed = StreetMap.RouteTo(from, to, null) ?? new List<Spot>();
        var stops = routed.FindAll((point) => point.Z < 2.2 && point.Z > -12);
        if (stops.Count == 0 || JsMath.Hypot(stops[^1].X - to.X, stops[^1].Z - to.Z) > 0.8) stops.Add(to);
        while (stops.Count > 0)
        {
            var first = stops[0];
            if (JsMath.Hypot(first.X - from.X, first.Z - from.Z) >= 0.45) break;
            stops.RemoveAt(0);
        }
        if (stops.Count == 0) stops.Add(to);
        return stops;
    }

    public static double MinuteOfDay(double minute) => ((minute % 1440) + 1440) % 1440;

    /// <summary>"early", "soon", "open" or "after".</summary>
    public static string ShiftPhase(double minute, double start, double end)
    {
        var now = MinuteOfDay(minute);
        if (now >= start && now < end) return "open";
        if (now >= start - COMMUTE_LEAD_MINUTES && now < start) return "soon";
        if (now >= end) return "after";
        return "early";
    }

    /// <summary>A walk or ride that is the trip between home and work.</summary>
    public static bool WorkTrip(Action? action)
    {
        if (action == null) return false;
        if (action.Type == "ride") return action.Aim!.Place == "work";
        if (action.Type == "go" && (action.Next!.Type == "board" || action.Next.Type == "arrive")) return action.Next.Aim!.Place == "work";
        return false;
    }

    public static string? CommuteLabel(Action action)
    {
        if (action.Type == "ride")
        {
            return action.Aim!.Place == "home" ? "Ride home" : $"Ride to the {PlaceName(action.Aim)}";
        }
        if (action.Type == "go" && action.Next!.Type == "board") return "Walk out to the cab";
        if (action.Type == "go" && action.Next!.Type == "arrive")
        {
            if (action.Next.Aim!.Place == "home") return action.Next.By == "ride" ? "Step off at home" : "Walk home";
            return action.Next.By == "ride" ? $"Step off at the {PlaceName(action.Next.Aim)}" : $"Walk to the {PlaceName(action.Next.Aim)}";
        }
        return null;
    }

    static string PlaceName(CommuteAim aim)
    {
        if (aim.Place == "home") return "home";
        return Site(aim.WorkplaceId)?.Name ?? "workplace";
    }

    public static bool WageAllowed(World world, Agent agent, string workplaceId)
    {
        var trip = agent.Commute;
        if (trip == null || trip.WorkplaceId != workplaceId || trip.Day != world.Clock.Day) return true;
        return trip.Status == "arrived";
    }

    public static void MarkGoing(Agent agent, double day, string workplaceId, string by)
    {
        var trip = agent.Commute;
        if (trip != null && trip.Day == day && trip.WorkplaceId == workplaceId) return;
        agent.Commute = new CommuteTrip { Day = day, WorkplaceId = workplaceId, Status = "going", By = by };
    }

    public static void MarkArrived(Agent agent, double day, string workplaceId, string by)
    {
        var trip = agent.Commute;
        if (trip != null && trip.Day == day && trip.WorkplaceId == workplaceId && (trip.Status == "left" || trip.Status == "missed")) return;
        agent.Commute = new CommuteTrip { Day = day, WorkplaceId = workplaceId, Status = "arrived", By = by };
    }

    public static bool MarkLeft(Agent agent)
    {
        var trip = agent.Commute;
        if (trip == null || trip.Status != "going") return false;
        trip.Status = "left";
        return true;
    }

    public static bool MarkMissed(Agent agent, double day, string workplaceId)
    {
        var trip = agent.Commute;
        if (trip == null || trip.Day != day || trip.WorkplaceId != workplaceId)
        {
            agent.Commute = new CommuteTrip { Day = day, WorkplaceId = workplaceId, Status = "missed", By = "walk" };
            return true;
        }
        if (trip.Status != "going") return false;
        trip.Status = "missed";
        return true;
    }

    public static string TripBy(Agent agent) => agent.Commute?.By ?? "walk";

    public static bool RunningLate(double minute, double start, bool atWork) => !atWork && MinuteOfDay(minute) > start + LATE_AFTER_MINUTES;
}
