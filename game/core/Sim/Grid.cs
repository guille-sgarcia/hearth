using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;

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
        var cache = CacheFor(story);
        var at = Index(ix, iz);
        var known = cache.Blocked[at];
        if (known != 255) return known == 1;
        var blocked = CellBlockedUncached(ix, iz, story);
        cache.Blocked[at] = (byte)(blocked ? 1 : 0);
        return blocked;
    }

    static bool CellBlockedUncached(int ix, int iz, double story)
    {
        var center = CellCenter(ix, iz);
        if (Occupy.LiveBlocked(center, story)) return true;
        if (story != 0) return false;
        var omit = Occupy.OmittedStructure();
        if (!string.IsNullOrEmpty(omit)) return Layout.PointBlockedExcept(center.X, center.Z, omit, Occupy.OmittedPieces());
        return GRID[Index(ix, iz)] == 1;
    }

    /// <summary>
    /// Per-cell answers for one walk field and story. Every answer here depends only on the static
    /// city and the published walk field, so they hold until the field is replaced.
    /// </summary>
    sealed class FieldCache
    {
        public readonly byte[] Blocked = Filled();
        public readonly byte[] Room = Filled();
        public readonly double[] Height = FilledHeights();
        /// <summary>Whether something thin stands between a cell and the next: two answers a cell, along x and along z.</summary>
        public readonly byte[] Between = new byte[COLS * ROWS * 2];
        /// <summary>Whether these cells are asked by their centres alone (<see cref="CellBlockedUncached"/>), so a thin wall can fall between two of them.</summary>
        public bool ByCentres;
        /// <summary>For cells short of room: two bits for each way in and way out, 1 when a body gets through, 2 when none does.</summary>
        public readonly ulong[] Through = new ulong[COLS * ROWS];

        static byte[] Filled()
        {
            var cache = new byte[COLS * ROWS];
            Array.Fill(cache, (byte)255);
            return cache;
        }

        static double[] FilledHeights()
        {
            var cache = new double[COLS * ROWS];
            Array.Fill(cache, double.NaN);
            return cache;
        }
    }

    [ThreadStatic] static WalkField? cachedField;
    [ThreadStatic] static Dictionary<double, FieldCache>? fieldCaches;

    static FieldCache CacheFor(double story)
    {
        var current = Occupy.WalkField();
        if (!ReferenceEquals(current, cachedField) || fieldCaches == null)
        {
            cachedField = current;
            fieldCaches = new Dictionary<double, FieldCache>();
        }
        if (!fieldCaches.TryGetValue(story, out var cache))
        {
            cache = new FieldCache { ByCentres = story != 0 || !string.IsNullOrEmpty(Occupy.OmittedStructure()) || current.Solids.Any((span) => span.Story == story) };
            fieldCaches[story] = cache;
        }
        return cache;
    }

    static double CellHeight(double[] heights, int id)
    {
        var known = heights[id];
        if (!double.IsNaN(known)) return known;
        var c = CellCenter(id % COLS, id / COLS);
        var height = Occupy.TerrainHeight(c.X, c.Z);
        heights[id] = height;
        return height;
    }

    /// <summary>
    /// A wall between two neighbouring cells whose centres are both clear of it. A 0.22 m wall on a cell edge touches
    /// neither centre 0.25 m away, and routes went straight through it.
    /// </summary>
    static bool WallBetween(FieldCache cache, int from, int to, double story)
    {
        if (!cache.ByCentres) return false;
        var (low, high) = from < to ? (from, to) : (to, from);
        var at = low * 2 + (high - low == 1 ? 0 : 1);
        if (cache.Between[at] == 0)
        {
            var a = CellCenter(low % COLS, low / COLS);
            var b = CellCenter(high % COLS, high / COLS);
            cache.Between[at] = (byte)(StepOpen(a.X, a.Z, b.X, b.Z, Layout.CELL, story) ? 1 : 2);
        }
        return cache.Between[at] == 2;
    }

    /// <summary>
    /// Whether a body that came into a cell from the one before can leave it for the next, squeezing past: some spot on the
    /// shared edge fits, and spots that fit lead there. A doorway off the grid can be walked though the centre does not fit;
    /// a cell with room at one end only is no way through, and routes went that way.
    /// </summary>
    /// <param name="before">The cell it came from, or -1 in the first one.</param>
    static bool GoesThrough(FieldCache cache, int before, int cell, int next, double story)
    {
        var at = ((before < 0 ? 4 : Side(cell, before)) * 4 + Side(cell, next)) * 2;
        var known = (cache.Through[cell] >> at) & 3;
        if (known == 0)
        {
            // Spots 12 cm apart settle nearly all; the 3 cm there are to spare behind a bed take a close look.
            known = Crosses(before, cell, next, story, 5) || Crosses(before, cell, next, story, CLOSE) ? 1ul : 2ul;
            cache.Through[cell] |= known << at;
        }
        return known == 1;
    }

    const int CLOSE = 11;

    static int Side(int from, int to) => to == from + 1 ? 0 : to == from - 1 ? 1 : to > from ? 2 : 3;

    /// <summary>
    /// Which of these spots, out of n by n in a cell, fit a body squeezing past: a bit each. The outer ones lie on the cell's
    /// edges, so neighbours share them. The close look takes a spot when a body fits within 2 cm of it.
    /// </summary>
    static UInt128 Spots(int cell, double story, int n, UInt128 of)
    {
        var c = CellCenter(cell % COLS, cell / COLS);
        bool Fits(double x, double z) => !BodyBlocked(x, z, PINCH_RADIUS, story);
        var fits = UInt128.Zero;
        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                var bit = UInt128.One << (j * n + i);
                if ((of & bit) == 0) continue;
                var (x, z) = (c.X + (i / (n - 1.0) - 0.5) * Layout.CELL, c.Z + (j / (n - 1.0) - 0.5) * Layout.CELL);
                // (Nothing within 2 cm of where a body 2 cm slimmer does not fit.)
                if (Fits(x, z) || (n == CLOSE && !BodyBlocked(x, z, PINCH_RADIUS - 0.02, story) && (Fits(x, z - 0.02) || Fits(x, z + 0.02) || Fits(x - 0.02, z) || Fits(x + 0.02, z)))) fits |= bit;
            }
        }
        return fits;
    }

    static bool Crosses(int before, int cell, int next, double story, int n)
    {
        UInt128 row = (UInt128.One << n) - 1, column = 0;
        for (var j = 0; j < n; j++) column |= UInt128.One << (j * n);
        UInt128 Edge(int side) => side switch { 0 => column << (n - 1), 1 => column, 2 => row << (n * (n - 1)), _ => row };
        var all = (UInt128.One << (n * n)) - 1;
        var leaving = Spots(cell, story, n, Edge(Side(cell, next)));
        // The first cell is left from wherever the body stands, which may be a chair no body fits beside.
        if (before < 0) return leaving != 0 || (Spots(cell, story, n, all) == 0 && Spots(next, story, n, all) != 0);
        if (leaving == 0) return false;
        var fits = Spots(cell, story, n, all);
        var reached = fits & Edge(Side(cell, before));
        // (Out of such a first cell there is no shared spot to start from.)
        if (reached == 0 && n == CLOSE) reached = fits;
        for (var last = UInt128.Zero; last != reached;)
        {
            if ((reached & leaving) != 0) return true;
            last = reached;
            reached |= ((reached & ~Edge(0)) << 1) | ((reached & ~Edge(1)) >> 1);
            reached |= (reached << n) | (reached >> n);
            reached &= fits;
        }
        return false;
    }

    /// <summary>Occupy.HeightStepBlocked between two cell centres.</summary>
    static bool CellStepBlocked(double[] heights, int from, int to) => Math.Abs(CellHeight(heights, to) - CellHeight(heights, from)) > Occupy.STEP_HEIGHT;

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

    /// <summary>
    /// The nearest free cell on the same side of the walls as this point: one a straight step there does not cross anything
    /// to reach. Someone pressed against a wall would otherwise be given a route that starts on its far side.
    /// </summary>
    static (int Ix, int Iz)? NearestFreeFrom(double x, double z, double story)
    {
        var (ix, iz) = CellOf(x, z);
        if (!CellBlocked(ix, iz, story)) return (ix, iz);
        for (var r = 1; r <= 6; r++)
        {
            (int Ix, int Iz)? best = null;
            var nearest = double.PositiveInfinity;
            for (var dz = -r; dz <= r; dz++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r || CellBlocked(ix + dx, iz + dz, story)) continue;
                    var c = CellCenter(ix + dx, iz + dz);
                    var far = JsMath.Hypot(c.X - x, c.Z - z);
                    if (far >= nearest || !StepOpen(x, z, c.X, c.Z, far, story)) continue;
                    (best, nearest) = ((ix + dx, iz + dz), far);
                }
            }
            if (best != null) return best;
        }
        return NearestFree(ix, iz, story);
    }

    static bool StepOpen(double x0, double z0, double x1, double z1, double far, double story)
    {
        var slices = Math.Max(1, (int)Math.Ceiling(far / 0.05));
        for (var i = 1; i < slices; i++)
            if (BodyBlocked(x0 + (x1 - x0) * i / slices, z0 + (z1 - z0) * i / slices, 0.02, story)) return false;
        return true;
    }

    const double TIGHT_COST = 5;
    const double PINCH_COST = 40;
    /// <summary>Squeezing past: the walk slides a body this close to a jamb and no closer.</summary>
    public const double PINCH_RADIUS = 0.3;

    /// <summary>How much room a body has at a cell's centre: 0 to spare, 1 only just fits, 2 does not fit.</summary>
    public static int CellRoom(int ix, int iz, double story = 0)
    {
        var cache = CacheFor(story).Room;
        var at = Index(ix, iz);
        var known = cache[at];
        if (known != 255) return known;
        var room = CellRoomUncached(ix, iz, story);
        cache[at] = (byte)room;
        return room;
    }

    static int CellRoomUncached(int ix, int iz, double story)
    {
        var center = CellCenter(ix, iz);
        var room = 0;
        if (story == 0)
        {
            var omit = Occupy.OmittedStructure();
            var skip = Occupy.OmittedPieces();
            room = !Layout.CircleBlocked(center.X, center.Z, BODY_RADIUS + 0.02, omit, skip) ? 0
                : !Layout.CircleBlocked(center.X, center.Z, PINCH_RADIUS, omit, skip) ? 1 : 2;
        }
        if (room < 2 && Occupy.LiveBlocked(center, story, room == 0 ? BODY_RADIUS + 0.02 : PINCH_RADIUS))
        {
            room = Occupy.LiveBlocked(center, story, PINCH_RADIUS) ? 2 : 1;
        }
        return room;
    }

    static readonly (int Dx, int Dz)[] DIRS = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    static bool EndBlocked(double x, double z, double story) =>
        story == 0 ? Layout.PointBlockedExcept(x, z, Occupy.OmittedStructure(), Occupy.OmittedPieces()) || Occupy.LiveBlocked(new Vec2(x, z), 0, 0) : Occupy.LiveBlocked(new Vec2(x, z), story, 0);

    [ThreadStatic] static int[]? cameBuffer;
    [ThreadStatic] static float[]? gBuffer;
    [ThreadStatic] static byte[]? closedBuffer;
    [ThreadStatic] static bool[]? openBuffer;
    [ThreadStatic] static long[]? seqBuffer;
    [ThreadStatic] static List<int>? touchedBuffer;
    [ThreadStatic] static PriorityQueue<int, (double F, long Seq)>? heap;

    /// <summary>A grid path from one point to another on a story, keeping clear of the bodies in `avoid`.</summary>
    /// <param name="lived">The lane: thin walls and gaps too narrow for a body stop a route (the parity world keeps its recorded traces).</param>
    public static List<PathPoint>? FindPath(double x0, double z0, double x1, double z1, double story = 0, IReadOnlyList<Avoid>? avoid = null, bool lived = false)
    {
        avoid ??= Array.Empty<Avoid>();
        var startCell = CellOf(x0, z0);
        var goalCell = CellOf(x1, z1);
        var startOr = lived ? NearestFreeFrom(x0, z0, story) : NearestFree(startCell.Ix, startCell.Iz, story);
        var goalOr = lived ? NearestFreeFrom(x1, z1, story) : NearestFree(goalCell.Ix, goalCell.Iz, story);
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
        if (cameBuffer == null)
        {
            cameBuffer = new int[size];
            gBuffer = new float[size];
            closedBuffer = new byte[size];
            openBuffer = new bool[size];
            touchedBuffer = new List<int>();
            Array.Fill(cameBuffer, -1);
            Array.Fill(gBuffer, float.PositiveInfinity);
        }
        var came = cameBuffer;
        var gScore = gBuffer!;
        var closed = closedBuffer!;
        var inOpen = openBuffer!;
        // Reset only the cells the last search wrote (every write starts with its gScore).
        var touched = touchedBuffer!;
        foreach (var i in touched)
        {
            came[i] = -1;
            gScore[i] = float.PositiveInfinity;
            closed[i] = 0;
            inOpen[i] = false;
        }
        touched.Clear();
        // The TypeScript scans an open list for the first lowest f. The same pick, from a heap:
        // order by f, then by the place in that list (a cell keeps its place while it stays open).
        var seqOf = seqBuffer ??= new long[size];
        var open = heap ??= new PriorityQueue<int, (double F, long Seq)>();
        open.Clear();
        long seq = 0;
        double FOf(int id) => (double)gScore[id] + Math.Abs(id % COLS - goal.Ix) + Math.Abs(id / COLS - goal.Iz);
        gScore[startI] = 0;
        touched.Add(startI);
        seqOf[startI] = seq;
        open.Enqueue(startI, (FOf(startI), seq++));
        inOpen[startI] = true;

        var cache = CacheFor(story);
        var bodies = avoid as Avoid[] ?? System.Linq.Enumerable.ToArray(avoid);
        var expansions = 0;
        while (open.Count > 0 && expansions < 20000)
        {
            open.TryDequeue(out var current, out var key);
            if (!inOpen[current] || seqOf[current] != key.Seq || FOf(current) != key.F) continue;
            expansions++;
            inOpen[current] = false;
            if (current == goalI) break;
            if (closed[current] != 0) continue;
            closed[current] = 1;
            var cx = current % COLS;
            var cz = current / COLS;
            var here = lived ? CellRoom(cx, cz, story) : 0;
            foreach (var (dx, dz) in DIRS)
            {
                var nx = cx + dx;
                var nz = cz + dz;
                if (!Inside(nx, nz)) continue;
                var nid = Index(nx, nz);
                var known = cache.Blocked[nid];
                if (known == 255) known = (byte)(CellBlocked(nx, nz, story) ? 1 : 0);
                if (known == 1 || (lived && WallBetween(cache, current, nid, story))) continue;
                if (story == 0 && CellStepBlocked(cache.Height, current, nid)) continue;
                if (bodies.Length > 0 && nid != goalI)
                {
                    var c = CellCenter(nx, nz);
                    var hit = false;
                    foreach (var body in bodies)
                    {
                        if ((c.X - body.X) * (c.X - body.X) + (c.Z - body.Z) * (c.Z - body.Z) < body.R * body.R) { hit = true; break; }
                    }
                    if (hit) continue;
                }
                int room = cache.Room[nid];
                if (room == 255) room = CellRoom(nx, nz, story);
                if (lived && (room == 2 || here == 2 || (room == 1 && here == 1))
                    && !GoesThrough(cache, came[current], current, nid, story)) continue;
                var tentative = (double)gScore[current] + 1 + (room == 1 ? TIGHT_COST : room == 2 ? PINCH_COST : 0);
                if (tentative < gScore[nid])
                {
                    if (float.IsPositiveInfinity(gScore[nid])) touched.Add(nid);
                    came[nid] = current;
                    gScore[nid] = (float)tentative;
                    if (!inOpen[nid])
                    {
                        seqOf[nid] = seq++;
                        inOpen[nid] = true;
                    }
                    open.Enqueue(nid, (FOf(nid), seqOf[nid]));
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
        return Layout.CircleBlocked(x, z, radius, Occupy.OmittedStructure(), Occupy.OmittedPieces());
    }
}
