using System;
using System.Collections.Generic;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public readonly record struct CommuteChoice(double Meters, bool Wet, bool Late);

/// <summary>commute.ts `LaneJob` (renamed: lane-jobs.ts has a LaneJob of its own).</summary>
public sealed record CommuteJob(WorkSite Site, double Start, double End);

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

    // Everyone keeps the same hours, but only residents use the automatic commute.
    internal static CommuteJob? Schedule(World world, Agent agent)
    {
        if (agent.Life != null && LifeStages.Young(agent.Life.Stage)) return null;
        if (world.Economy?.Households is not { } households) return null;
        foreach (var household in households)
        {
            Employment? job = null;
            foreach (var item in household.Employments) if (item.CharacterId == agent.Id) { job = item; break; }
            if (job == null) continue;
            WorkSite? site = null;
            foreach (var item in Workplaces.WORK_SITES) if (item.CareerId == job.CareerId) { site = item; break; }
            Career? career = null;
            foreach (var item in Catalog.CAREERS) if (item.Id == job.CareerId) { career = item; break; }
            if (site == null || career == null) return null;
            return new CommuteJob(site, career.ShiftStartSeconds / 60, career.ShiftEndSeconds / 60);
        }
        return null;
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
        foreach (var item in Workplaces.WORK_SITES) if (item.Id == id) return item;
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
