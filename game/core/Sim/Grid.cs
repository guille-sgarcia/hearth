using System;
using System.Collections.Generic;
using Hearth.Core.Sim.Deps.Building;

namespace Hearth.Core.Sim;

/// <summary>A standing body a path keeps clear of: its centre and the centre-to-centre gap to keep.</summary>
public readonly record struct Avoid(double X, double Z, double R);

/// <summary>A path point; Story is set only by callers that cross floors.</summary>
public sealed class PathPoint
{
    public double X;
    public double Z;
    public double? Story;

    public PathPoint(double x, double z, double? story = null)
    {
        X = x;
        Z = z;
        Story = story;
    }
}

/// <summary>grid.ts: the walk grid and A*.</summary>
public static class Grid
{
    /// <summary>Standing reach of the figure, from the root to the chest and the arms.</summary>
    public const double BODY_RADIUS = 0.42;

    static readonly int COLS = (int)Math.Round((Layout.BOUNDS.MaxX - Layout.BOUNDS.MinX) / Layout.CELL);
    static readonly int ROWS = (int)Math.Round((Layout.BOUNDS.MaxZ - Layout.BOUNDS.MinZ) / Layout.CELL);

    static int Index(int ix, int iz) => iz * COLS + ix;

    static bool Inside(int ix, int iz) => ix >= 0 && iz >= 0 && ix < COLS && iz < ROWS;

    static bool RectHits(double x0, double z0, double x1, double z1, double cx, double cz, double sx, double sz)
    {
        var wx0 = cx - sx / 2;
        var wx1 = cx + sx / 2;
        var wz0 = cz - sz / 2;
        var wz1 = cz + sz / 2;
        return x0 < wx1 && x1 > wx0 && z0 < wz1 && z1 > wz0;
    }

    static byte[] BuildGrid()
    {
        var grid = new byte[COLS * ROWS];
        for (var iz = 0; iz < ROWS; iz++)
        {
            for (var ix = 0; ix < COLS; ix++)
            {
                var x0 = Layout.BOUNDS.MinX + ix * Layout.CELL;
                var z0 = Layout.BOUNDS.MinZ + iz * Layout.CELL;
                var x1 = x0 + Layout.CELL;
                var z1 = z0 + Layout.CELL;
                var blocked = false;
                foreach (var w in Layout.WALLS)
                {
                    if (RectHits(x0, z0, x1, z1, w.X, w.Z, w.Sx, w.Sz)) { blocked = true; break; }
                }
                if (!blocked)
                {
                    foreach (var p in Layout.PROP_TEMPLATES)
                    {
                        if (p.Block == null || (p.Story ?? 0) != 0) continue;
                        if (RectHits(x0, z0, x1, z1, p.X, p.Z, p.Block.Sx, p.Block.Sz)) { blocked = true; break; }
                    }
                }
                if (!blocked)
                {
                    foreach (var tree in Layout.TREES)
                    {
                        if (RectHits(x0, z0, x1, z1, tree.X, tree.Z, 0.64, 0.64)) { blocked = true; break; }
                    }
                }
                if (!blocked)
                {
                    foreach (var shrub in Layout.SHRUBS)
                    {
                        if (RectHits(x0, z0, x1, z1, shrub.X, shrub.Z, 0.24, 0.24)) { blocked = true; break; }
                    }
                }
                if (!blocked)
                {
                    foreach (var lamp in Layout.LAMPS)
                    {
                        if (RectHits(x0, z0, x1, z1, lamp.X, lamp.Z, 0.36, 0.36)) { blocked = true; break; }
                    }
                }
                grid[Index(ix, iz)] = (byte)(blocked ? 1 : 0);
            }
        }
        return grid;
    }

    static readonly byte[] GRID = BuildGrid();

    public static (int Ix, int Iz) CellOf(double x, double z) =>
        ((int)Math.Floor((x - Layout.BOUNDS.MinX) / Layout.CELL), (int)Math.Floor((z - Layout.BOUNDS.MinZ) / Layout.CELL));

    public static Vec2 CellCenter(int ix, int iz) =>
        new(Layout.BOUNDS.MinX + (ix + 0.5) * Layout.CELL, Layout.BOUNDS.MinZ + (iz + 0.5) * Layout.CELL);

    public static bool CellBlocked(int ix, int iz, double story = 0)
    {
        if (!Inside(ix, iz)) return true;
        var center = CellCenter(ix, iz);
        if (Occupy.LiveBlocked(center, story)) return true;
        if (story != 0) return false;
        var omit = Occupy.OmittedStructure();
        if (!string.IsNullOrEmpty(omit)) return Layout.PointBlockedExcept(center.X, center.Z, omit);
        return GRID[Index(ix, iz)] == 1;
    }

    static (int Ix, int Iz)? NearestFree(int ix, int iz, double story = 0)
    {
        if (!CellBlocked(ix, iz, story)) return (ix, iz);
        for (var r = 1; r <= 6; r++)
        {
            for (var dz = -r; dz <= r; dz++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    if (!CellBlocked(ix + dx, iz + dz, story)) return (ix + dx, iz + dz);
                }
            }
        }
        return null;
    }

    const double TIGHT_COST = 5;
    const double PINCH_COST = 40;
    /// <summary>Squeezing past: the walk slides a body this close to a jamb and no closer.</summary>
    public const double PINCH_RADIUS = 0.3;

    static byte[] roomCache = NewRoomCache();
    static string? roomOmit;

    static byte[] NewRoomCache()
    {
        var cache = new byte[COLS * ROWS];
        Array.Fill(cache, (byte)255);
        return cache;
    }

    /// <summary>How much room a body has at a cell's centre: 0 to spare, 1 only just fits, 2 does not fit.</summary>
    public static int CellRoom(int ix, int iz, double story = 0)
    {
        var center = CellCenter(ix, iz);
        var room = 0;
        if (story == 0)
        {
            var omit = Occupy.OmittedStructure();
            if (omit != roomOmit)
            {
                roomCache = NewRoomCache();
                roomOmit = omit;
            }
            var at = Index(ix, iz);
            var cached = roomCache[at];
            if (cached == 255)
            {
                cached = (byte)(!Layout.CircleBlocked(center.X, center.Z, BODY_RADIUS + 0.02, omit) ? 0
                    : !Layout.CircleBlocked(center.X, center.Z, PINCH_RADIUS, omit) ? 1 : 2);
                roomCache[at] = cached;
            }
            room = cached;
        }
        if (room < 2 && Occupy.LiveBlocked(center, story, room == 0 ? BODY_RADIUS + 0.02 : PINCH_RADIUS))
        {
            room = Occupy.LiveBlocked(center, story, PINCH_RADIUS) ? 2 : 1;
        }
        return room;
    }

    static readonly (int Dx, int Dz)[] DIRS = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    static bool EndBlocked(double x, double z, double story) =>
        story == 0 ? Layout.PointBlocked(x, z) : Occupy.LiveBlocked(new Vec2(x, z), story, 0);

    [ThreadStatic] static int[]? cameBuffer;
    [ThreadStatic] static float[]? gBuffer;
    [ThreadStatic] static byte[]? closedBuffer;
    [ThreadStatic] static bool[]? openBuffer;

    /// <summary>A grid path from one point to another on a story, keeping clear of the bodies in `avoid`.</summary>
    public static List<PathPoint>? FindPath(double x0, double z0, double x1, double z1, double story = 0, IReadOnlyList<Avoid>? avoid = null)
    {
        avoid ??= Array.Empty<Avoid>();
        var startCell = CellOf(x0, z0);
        var goalCell = CellOf(x1, z1);
        var startOr = NearestFree(startCell.Ix, startCell.Iz, story);
        var goalOr = NearestFree(goalCell.Ix, goalCell.Iz, story);
        if (startOr == null || goalOr == null) return null;
        var start = startOr.Value;
        var goal = goalOr.Value;
        if (start.Ix == goal.Ix && start.Iz == goal.Iz)
        {
            if (EndBlocked(x1, z1, story))
            {
                var c = CellCenter(goal.Ix, goal.Iz);
                return new List<PathPoint> { new(c.X, c.Z) };
            }
            return new List<PathPoint> { new(x1, z1) };
        }

        var startI = Index(start.Ix, start.Iz);
        var goalI = Index(goal.Ix, goal.Iz);
        var size = GRID.Length;
        var came = cameBuffer ??= new int[size];
        var gScore = gBuffer ??= new float[size];
        var closed = closedBuffer ??= new byte[size];
        var inOpen = openBuffer ??= new bool[size];
        Array.Fill(came, -1);
        Array.Fill(gScore, float.PositiveInfinity);
        Array.Clear(closed);
        Array.Clear(inOpen);
        var open = new List<int> { startI };
        inOpen[startI] = true;
        gScore[startI] = 0;

        var expansions = 0;
        while (open.Count > 0 && expansions < 20000)
        {
            expansions++;
            var bestAt = 0;
            var bestF = double.PositiveInfinity;
            for (var i = 0; i < open.Count; i++)
            {
                var id = open[i];
                var ix = id % COLS;
                var iz = id / COLS;
                var h = Math.Abs(ix - goal.Ix) + Math.Abs(iz - goal.Iz);
                var f = (double)gScore[id] + h;
                if (f < bestF)
                {
                    bestF = f;
                    bestAt = i;
                }
            }
            var current = open[bestAt];
            open.RemoveAt(bestAt);
            inOpen[current] = false;
            if (current == goalI) break;
            if (closed[current] != 0) continue;
            closed[current] = 1;
            var cx = current % COLS;
            var cz = current / COLS;
            foreach (var (dx, dz) in DIRS)
            {
                var nx = cx + dx;
                var nz = cz + dz;
                if (CellBlocked(nx, nz, story)) continue;
                if (story == 0 && Occupy.HeightStepBlocked(CellCenter(cx, cz), CellCenter(nx, nz))) continue;
                var nid = Index(nx, nz);
                if (avoid.Count > 0 && nid != goalI)
                {
                    var c = CellCenter(nx, nz);
                    var hit = false;
                    foreach (var body in avoid)
                    {
                        if ((c.X - body.X) * (c.X - body.X) + (c.Z - body.Z) * (c.Z - body.Z) < body.R * body.R) { hit = true; break; }
                    }
                    if (hit) continue;
                }
                var room = CellRoom(nx, nz, story);
                var tentative = (double)gScore[current] + 1 + (room == 1 ? TIGHT_COST : room == 2 ? PINCH_COST : 0);
                if (tentative < gScore[nid])
                {
                    came[nid] = current;
                    gScore[nid] = (float)tentative;
                    if (!inOpen[nid])
                    {
                        open.Add(nid);
                        inOpen[nid] = true;
                    }
                }
            }
        }

        if (came[goalI] == -1 && startI != goalI) return null;
        var points = new List<PathPoint>();
        var cursor = goalI;
        var guard = new HashSet<int>();
        while (cursor != startI && !guard.Contains(cursor))
        {
            guard.Add(cursor);
            var ix = cursor % COLS;
            var iz = cursor / COLS;
            var c = CellCenter(ix, iz);
            points.Add(new PathPoint(c.X, c.Z));
            cursor = came[cursor];
            if (cursor < 0) return null;
        }
        points.Reverse();
        if (!EndBlocked(x1, z1, story)) points.Add(new PathPoint(x1, z1));
        return points;
    }

    public static bool BodyBlocked(double x, double z, double radius = BODY_RADIUS, double story = 0)
    {
        if (Occupy.LiveBlocked(new Vec2(x, z), story, radius)) return true;
        if (story != 0) return false;
        return Layout.CircleBlocked(x, z, radius, Occupy.OmittedStructure());
    }
}
