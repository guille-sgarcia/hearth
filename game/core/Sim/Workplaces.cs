using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public sealed record WorkTool(double X, double Z, double Sx, double Sz);

public sealed class WorkSite
{
    public string Id = "";
    public string Name = "";
    public string Verb = "";
    public string CareerId = "";
    public string ChunkId = "";
    public double MinX, MaxX, MinZ, MaxZ, DoorX, UseX, UseZ, FocusX, FocusZ;
    public List<WorkTool> Tools = new();
    public double DoorZ => MaxZ < 0 ? MaxZ : MinZ;
    public double OutsideZ => DoorZ + (MaxZ < 0 ? .8 : -.8);
    /// <summary>"active", or null for everyday clothes.</summary>
    public string? Dress;
    public bool? Plain;
}

/// <summary>workplaces.ts</summary>
public static class Workplaces
{
    private static readonly HashSet<string> ACTIVE_SITES = new() { "ferry", "dye-works", "orchard-rows", "kiln-market" };

    public const double WORK_REACH = 1.8;
    private const double DEPTH_MIN_Z = 3.15, DEPTH_MAX_Z = 8.55;
    private const double WIDTH = 6.4;

    private static WorkSite Room(string id, string name, string verb, string careerId, string chunkId, double minX, double focusX, double focusZ, WorkTool[] tools, bool plain = false)
    {
        var maxX = minX + WIDTH;
        var doorX = (minX + maxX) / 2;
        return new WorkSite
        {
            Dress = ACTIVE_SITES.Contains(id) ? "active" : null,
            Id = id, Name = name, Verb = verb, CareerId = careerId, ChunkId = chunkId,
            MinX = minX, MaxX = maxX, MinZ = DEPTH_MIN_Z, MaxZ = DEPTH_MAX_Z,
            DoorX = doorX, UseX = doorX, UseZ = 6.15, FocusX = focusX, FocusZ = focusZ,
            Tools = tools.ToList(),
            Plain = plain ? true : null,
        };
    }

    public static readonly IReadOnlyList<WorkSite> WORK_SITES = new[]
    {
        Room("harbor", "Harbor", "Keep the ledger", "harbor-clerk", "harbor", 50, 51.15, 6.35, new[] { new WorkTool(51.15, 6.35, 0.9, 1.35) }),
        Room("bakery", "Bakery", "Bake", "bakery", "bakery", 58.4, 62.85, 7.5, new[] {
            new WorkTool(61.625, 7.91, 1.95, 1.06), // the oven
            new WorkTool(62.75, 6.1, 0.74, 2.1), // the bench
            new WorkTool(60, 5.77, 0.6, 1.99), // the counter
            new WorkTool(58.71, 6.05, 0.38, 2.34), // the bread shelves
            new WorkTool(59.5, 8.13, 0.66, 0.5), // the trolley
            new WorkTool(64.44, 6.325, 0.48, 2.1), // the stores
            new WorkTool(63.8, 8.03, 1.6, 0.7), // sacks and mixer
            new WorkTool(63.785, 3.545, 1.58, 0.52), // the window table
            new WorkTool(59.4, 3.73, 1.6, 0.64), // a table for two
            new WorkTool(59.88, 2.63, 0.5, 0.5), // a tub of flowers by the door
            new WorkTool(63.32, 2.63, 0.5, 0.5), // the other
            new WorkTool(59.25, 2.4, 0.72, 0.72), // the board on the walk
        }),
        Room("ferry", "Ferry", "Take the wheel", "ferry", "ferry", 66.8, 70, 7.55, new[] { new WorkTool(70, 7.55, 1.15, 0.85) }),
        Room("dye-works", "Dye works", "Stir the vats", "dye-works", "dye-works", 75.2, 76.4, 6.5, new[] { new WorkTool(76.4, 6.5, 0.95, 0.95), new WorkTool(80.4, 6.5, 0.95, 0.95) }),
        Room("orchard-rows", "Orchard", "Sort the fruit", "orchard", "orchard-rows", 83.6, 86.8, 7.4, new[] { new WorkTool(86.8, 7.4, 1.7, 0.75) }),
        Room("kiln-market", "Kiln market", "Fire the kiln", "kiln-tender", "kiln-market", 92, 96.45, 7.25, new[] { new WorkTool(96.45, 7.25, 1.25, 1.15) }),
        Room("ellison-stall", "Ellison stall", "Tend the stall", "stall-keeper", "ellison-stall", 100.4, 101.4, 6.2, new[] {
            new WorkTool(102.07, 5.36, 2.14, 0.58), // the counter
            new WorkTool(102.2, 8.115, 1.94, 0.63), // the range
            new WorkTool(100.77, 6.81, 0.5, 1.52), // the bench by it
            new WorkTool(105, 6.45, 0.86, 0.98), // the stand of crates
            new WorkTool(106.49, 6.35, 0.36, 2.44), // the preserves
            new WorkTool(105.77, 8.17, 1.38, 0.5), // a sack, a crate, a barrel
            new WorkTool(105.7, 4.23, 1.5, 1.18), // the table and its stools
            new WorkTool(101.47, 3.45, 1.66, 0.36), // the board by the window
            new WorkTool(100.83, 8.07, 0.62, 0.72), // the box of logs
            new WorkTool(101.56, 2.265, 1.54, 0.78), // the barrow, out front
            new WorkTool(105.715, 2.45, 1.3, 0.54), // a barrel and a crate there
        }),
        Room("press", "Print shop", "Run the press", "print-shop", "press", 108.8, 112, 7.45, new[] { new WorkTool(112, 7.45, 1.65, 0.85) }),
        Room("clinic", "Lane clinic", "See the visit", "clinic", "clinic", 117.2, 119.2, 6.4, new[] {
            new WorkTool(121.47, 6.3, 0.7, 1.44), // the desk
            new WorkTool(120.97, 6.3, 0.26, 0.44), // the stool at it
            new WorkTool(118.4, 6.825, 0.42, 0.47), // the trolley
            new WorkTool(117.65, 7.54, 0.6, 0.74), // the drip
            new WorkTool(121.73, 8.17, 0.5, 0.52), // the files
            new WorkTool(121.48, 5.16, 0.44, 0.44), // the patient's chair
            new WorkTool(117.725, 6.14, 0.75, 2.06), // the couch
            new WorkTool(118.36, 6.1, 0.34, 0.52), // its step
            new WorkTool(119.66, 8.175, 3.58, 0.53), // the sink and counter
            new WorkTool(122.76, 8.13, 1.44, 0.46), // the scales, and the corner behind the medicines
            new WorkTool(123.15, 6.7, 0.66, 1.44), // the medicines
            new WorkTool(123.08, 5.55, 0.8, 0.72), // the wheelchair
            new WorkTool(123.22, 4.23, 0.5, 1.68), // the chairs to wait on
            new WorkTool(122.32, 3.54, 0.64, 0.42), // the low table
            new WorkTool(117.78, 3.71, 0.72, 0.66), // the plant
            new WorkTool(117.42, 4.43, 0.22, 0.62), // the leaflets
            new WorkTool(121.82, 2.3, 0.06, 1.34), // the rail up to the step
            new WorkTool(118.225, 2.56, 1.35, 0.44), // the bench under the window
        }, true),
        Room("reading-room", "Reading room", "Take the class", "reading-room", "reading-room", 125.6, 127.6, 6.5, new[] {
            new WorkTool(129.39, 6.15, 0.28, 0.44), // the lectern
            new WorkTool(127.8, 6.22, 0.24, 1.46), // the board on its wheels
            new WorkTool(130.56, 5.125, 0.74, 1.13), // a desk for two, and its bench
            new WorkTool(130.56, 7.125, 0.74, 1.13), // another
            new WorkTool(125.9, 6.98, 0.34, 2.9), // the books
            new WorkTool(126.15, 6.92, 0.16, 0.36), // the ladder to them
            new WorkTool(127.3, 8.2, 1.86, 0.46), // the drawers of cards
            new WorkTool(129.1, 8.13, 0.84, 0.58), // the stove
            new WorkTool(126.57, 3.95, 1.68, 1.1), // two chairs to read in
            new WorkTool(131.01, 3.42, 1.58, 0.3), // where bags are left
            new WorkTool(127.5, 2.12, 0.16, 0.16), // a post of the porch
            new WorkTool(130.1, 2.12, 0.16, 0.16), // the other
            new WorkTool(126.48, 2.24, 0.72, 0.46), // the box of books to take, out front
            new WorkTool(131.02, 2.6, 1.36, 0.54), // the bench there
        }, true),
    };

    // Public services have no retail footfall or shop closing day.
    public static readonly IReadOnlyList<WorkSite> AllSites = WORK_SITES.Append(Station.Site).ToArray();

    private const double THICK = 0.22;
    private const double DOOR = 1.05;

    private static WorkTool? Span(double x0, double x1, double z)
    {
        if (x1 - x0 < 0.25) return null;
        return new WorkTool((x0 + x1) / 2, z, x1 - x0, THICK);
    }

    /// <summary>Closed shell with a south door, plus the tools the player works at.</summary>
    public static List<WorkTool> WorkBlocks(WorkSite site)
    {
        if (site.Id == Station.Id) return Station.Pieces.Select(p => new WorkTool(p.Bounds.X, p.Bounds.Z, p.Bounds.Sx, p.Bounds.Sz)).ToList();
        var midZ = (site.MinZ + site.MaxZ) / 2;
        var depth = site.MaxZ - site.MinZ;
        var blocks = new List<WorkTool>
        {
            new(site.MinX, midZ, THICK, depth),
            new(site.MaxX, midZ, THICK, depth),
            new((site.MinX + site.MaxX) / 2, site.MaxZ, site.MaxX - site.MinX, THICK),
        };
        var left = Span(site.MinX, site.DoorX - DOOR, site.MinZ);
        var right = Span(site.DoorX + DOOR, site.MaxX, site.MinZ);
        if (left != null) blocks.Add(left);
        if (right != null) blocks.Add(right);
        blocks.AddRange(site.Tools);
        return blocks;
    }

    public static WorkSite? WorkSiteById(string? id)
    {
        foreach (var site in AllSites) if (site.Id == id) return site;
        return null;
    }

    public static WorkSite? InsideWorkplace(double x, double z)
    {
        foreach (var site in AllSites)
            if (x > site.MinX + 0.25 && x < site.MaxX - 0.25 && z > site.MinZ + 0.28 && z < site.MaxZ - 0.2) return site;
        return null;
    }

    public static WorkSite? NearestWorkSite(double x, double z, double reach = WORK_REACH)
    {
        WorkSite? best = null;
        var bestDistance = reach;
        foreach (var site in AllSites)
        {
            var distance = JsMath.Hypot(site.UseX - x, site.UseZ - z);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = site;
            }
        }
        return best;
    }

    public static double WageOf(WorkSite site)
    {
        var career = Careers.CareerOf(site.CareerId);
        if (career == null || career.Steps.Count == 0) return 0;
        return Prices.HourlyMarks(career.Steps[0]);
    }
}

public sealed record LaneJob(string CharacterId, string CareerId, string WorkplaceId);

/// <summary>lane-jobs.ts</summary>
public static class LaneJobs
{
    public static readonly IReadOnlyList<LaneJob> LANE_JOBS = new[]
    {
        new LaneJob("mira", "harbor-clerk", "harbor"),
        new LaneJob("jonah", "bakery", "bakery"),
        new LaneJob("adele", "print-shop", "press"),
        new LaneJob("ren", "dye-works", "dye-works"),
        // Nia and the four residents of the houses that stood empty take the open shifts.
        new LaneJob("nia", "ferry", "ferry"),
        new LaneJob("soren", "orchard", "orchard-rows"),
        new LaneJob("maren", "kiln-tender", "kiln-market"),
        new LaneJob("tess", "clinic", "clinic"),
        new LaneJob("hugo", "reading-room", "reading-room"),
    };

    public static CityPlace WorkplacePlace(WorkSite site) => new()
    {
        Id = site.Id,
        Name = site.Name,
        Kind = "workplace",
        X = site.UseX,
        Z = site.UseZ,
        Radius = 2.2,
    };

    public static IReadOnlyList<CityPlace> WORKPLACE_PLACES => Workplaces.WORK_SITES.Select(WorkplacePlace).ToList();
}
