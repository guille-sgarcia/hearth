using System;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

public sealed record StepBox(double MinX, double MaxX, double MinZ, double MaxZ, double Bottom, double Top);

/// <summary>Two treads from the ground to the finished floor.</summary>
public sealed record FrontFlight(string Id, StepBox Ground, StepBox Floor, StepBox Slab);

/// <summary>steps.ts: front steps, stoops and seated pads.</summary>
public static class Steps
{
    public const double HOUSE_FLOOR = 0.34;
    public const double FOUNDATION_TOP = 0.18;
    public const double FOUNDATION_LIP = 0.09;
    public const double FLOOR_INSET = 0.14;

    const double TREAD_WIDTH = 2.05;
    const double LOWER_RUN = 0.32;
    const double NOSING = 0.02;
    const double SLAB = 0.08;
    const double FLOOR_LAP = 0.55;

    static readonly HashSet<string> NORTH_DOOR = new() { "maple-house", "willow-house", "moss-house", "orchard-house" };

    public static bool DoorFacesNorth(Structure structure) => NORTH_DOOR.Contains(structure.Id);

    public static List<FrontFlight> FrontFlights()
    {
        var flights = new List<FrontFlight>();
        foreach (var structure in Layout.STRUCTURES)
        {
            if (structure.Kind != "house" || structure.DoorX == null) continue;
            var doorX = structure.DoorX.Value;
            var half = TREAD_WIDTH / 2;
            var minX = doorX - half;
            var maxX = doorX + half;
            var slab = new StepBox(structure.MinX + FLOOR_INSET, structure.MaxX - FLOOR_INSET, structure.MinZ + FLOOR_INSET, structure.MaxZ - FLOOR_INSET, HOUSE_FLOOR - SLAB, HOUSE_FLOOR);
            if (DoorFacesNorth(structure))
            {
                var outer = structure.MaxZ + FOUNDATION_LIP;
                var edge = structure.MaxZ - FLOOR_INSET;
                flights.Add(new FrontFlight(structure.Id,
                    new StepBox(minX, maxX, outer, outer + LOWER_RUN, 0, FOUNDATION_TOP),
                    new StepBox(minX, maxX, edge - FLOOR_LAP, outer + NOSING, FOUNDATION_TOP, HOUSE_FLOOR),
                    slab));
            }
            else
            {
                var outer = structure.MinZ - FOUNDATION_LIP;
                var edge = structure.MinZ + FLOOR_INSET;
                flights.Add(new FrontFlight(structure.Id,
                    new StepBox(minX, maxX, outer - LOWER_RUN, outer, 0, FOUNDATION_TOP),
                    new StepBox(minX, maxX, outer - NOSING, edge + FLOOR_LAP, FOUNDATION_TOP, HOUSE_FLOOR),
                    slab));
            }
        }
        return flights;
    }

    static readonly List<FrontFlight> FLIGHTS = FrontFlights();

    static bool Contains(StepBox box, double x, double z) => x >= box.MinX && x <= box.MaxX && z >= box.MinZ && z <= box.MaxZ;

    public static bool OnFrontTread(double x, double z)
    {
        foreach (var flight in FLIGHTS)
        {
            if (Contains(flight.Floor, x, z) || Contains(flight.Ground, x, z)) return true;
        }
        return false;
    }

    public static double? FrontContact(double x, double z)
    {
        foreach (var flight in FLIGHTS)
        {
            if (Contains(flight.Floor, x, z)) return flight.Floor.Top;
            if (Contains(flight.Ground, x, z)) return flight.Ground.Top;
            if (Contains(flight.Slab, x, z)) return flight.Slab.Top;
        }
        return null;
    }

    public static readonly IReadOnlySet<string> OWN_ENTRY = new HashSet<string> { "ash-house", "birch-house", "cedar-house" };

    const double ASH_STOOP_X = 10;
    const double ASH_STOOP_Z = 2.965;
    const double STOOP_LIFT = 0.335 / 0.24;
    static readonly (double X0, double X1, double Top, double Z0, double Z1)[] STOOP_TREADS =
    {
        (-1.1, 1.1, 0.06 * STOOP_LIFT, -1.95, -1.32),
        (-1.05, 1.05, 0.12 * STOOP_LIFT, -1.4, -0.78),
        (-1.15, 1.15, 0.18 * STOOP_LIFT, -0.85, 0.14),
        (-1.2, 1.2, 0.24 * STOOP_LIFT, -1.22, 0.1),
    };

    const double SEATED_PAD_TOP = 0.18;
    const double SEATED_PAD_REACH = 0.23;
    const double SEATED_PATH_TOP = 0.04;
    const double SEATED_PATH_HALF = 0.75;
    const double SEATED_PATH_START = 2.03;
    const double SILL_OUT = 0.11;
    const double DOOR_GAP = 1.05;

    static double? StoopContact(double x, double z)
    {
        var lx = x - ASH_STOOP_X;
        var lz = z - ASH_STOOP_Z;
        double? top = null;
        foreach (var (x0, x1, height, z0, z1) in STOOP_TREADS)
        {
            if (lx < x0 || lx > x1 || lz < z0 || lz > z1) continue;
            top = top == null ? height : Math.Max(top.Value, height);
        }
        return top;
    }

    static double? SeatedContact(Structure structure, double x, double z)
    {
        if (structure.DoorX == null) return null;
        var (minX, maxX, minZ, maxZ, doorX) = (structure.MinX, structure.MaxX, structure.MinZ, structure.MaxZ, structure.DoorX.Value);
        if (x >= minX + FLOOR_INSET && x <= maxX - FLOOR_INSET && z >= minZ + FLOOR_INSET && z <= maxZ - FLOOR_INSET) return HOUSE_FLOOR;
        if (Math.Abs(x - doorX) <= DOOR_GAP && z >= minZ - SILL_OUT && z <= minZ + FLOOR_INSET) return HOUSE_FLOOR;
        var reach = SEATED_PAD_REACH;
        if (x >= minX - reach && x <= maxX + reach && z >= minZ - reach && z <= maxZ + reach) return SEATED_PAD_TOP;
        if (Math.Abs(x - doorX) <= SEATED_PATH_HALF && z >= SEATED_PATH_START && z < minZ - reach) return SEATED_PATH_TOP;
        return null;
    }

    public static double? EntryContact(double x, double z)
    {
        var stoop = StoopContact(x, z);
        if (stoop != null) return stoop;
        foreach (var structure in Layout.STRUCTURES)
        {
            if (structure.Id != "birch-house" && structure.Id != "cedar-house") continue;
            var top = SeatedContact(structure, x, z);
            if (top != null) return top;
        }
        return null;
    }
}
