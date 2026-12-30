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
        Room("bakery", "Bakery", "Bake", "bakery", "bakery", 58.4, 62.85, 7.5, new[] { new WorkTool(62.85, 7.5, 1.45, 1.05), new WorkTool(59.7, 5.15, 1.05, 0.62) }),
        Room("ferry", "Ferry", "Take the wheel", "ferry", "ferry", 66.8, 70, 7.55, new[] { new WorkTool(70, 7.55, 1.15, 0.85) }),
        Room("dye-works", "Dye works", "Stir the vats", "dye-works", "dye-works", 75.2, 76.4, 6.5, new[] { new WorkTool(76.4, 6.5, 0.95, 0.95), new WorkTool(80.4, 6.5, 0.95, 0.95) }),
        Room("orchard-rows", "Orchard", "Sort the fruit", "orchard", "orchard-rows", 83.6, 86.8, 7.4, new[] { new WorkTool(86.8, 7.4, 1.7, 0.75) }),
        Room("kiln-market", "Kiln market", "Fire the kiln", "kiln-tender", "kiln-market", 92, 96.45, 7.25, new[] { new WorkTool(96.45, 7.25, 1.25, 1.15) }),
        Room("ellison-stall", "Ellison stall", "Tend the stall", "stall-keeper", "ellison-stall", 100.4, 101.4, 6.2, new[] { new WorkTool(101.4, 6.2, 0.72, 1.7) }),
        Room("press", "Print shop", "Run the press", "print-shop", "press", 108.8, 112, 7.45, new[] { new WorkTool(112, 7.45, 1.65, 0.85) }),
        Room("clinic", "Lane clinic", "See the visit", "clinic", "clinic", 117.2, 119.2, 6.4, new[] { new WorkTool(119.2, 6.4, 1.15, 0.7) }, true),
        Room("reading-room", "Reading room", "Take the class", "reading-room", "reading-room", 125.6, 127.6, 6.5, new[] { new WorkTool(127.6, 6.5, 1.4, 0.7) }, true),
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
