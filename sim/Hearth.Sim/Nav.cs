namespace Hearth.Sim;

/// <summary>
/// Half-meter A* on the lane. House walls, door gaps, workplace shells, and furniture
/// block cells. A walk is the cell centers, not the straight line.
/// </summary>
public static class Nav
{
    public const double Cell = 0.5;
    public const double MinX = -46;
    public const double MaxX = 140;
    public const double MinZ = -32;
    public const double MaxZ = 36;
    public const double BodyRadius = 0.42;
    public const double LaneZ = -4.2;

    public const double WallThickness = 0.22;

    static readonly int Cols = (int)Math.Round((MaxX - MinX) / Cell);
    static readonly int Rows = (int)Math.Round((MaxZ - MinZ) / Cell);
    static readonly byte[] Grid = Build();

    public readonly record struct Block(double X, double Z, double Sx, double Sz);

    /// <summary>
    /// Install player walls on top of the catalog grid for this thread.
    /// FindPath reads the installed grid, so a wall blocks the story it stands on.
    /// </summary>
    public static IDisposable Rebuild(IReadOnlyList<WallSpan>? walls) => WallOverlay.Push(walls);

    public static IReadOnlyList<Point> FindPath(double x0, double z0, double x1, double z1, int story = 0)
    {
        var grid = WallOverlay.Cells(story);
        var startCell = CellOf(x0, z0);
        var goalCell = CellOf(x1, z1);
        var start = NearestFree(grid, startCell.Ix, startCell.Iz);
        var goal = NearestFree(grid, goalCell.Ix, goalCell.Iz);
        if (start == null || goal == null) return [new Point { X = x1, Z = z1, Story = story }];
        if (start.Value.Ix == goal.Value.Ix && start.Value.Iz == goal.Value.Iz)
            return [new Point { X = x1, Z = z1, Story = story }];

        var startI = Index(start.Value.Ix, start.Value.Iz);
        var goalI = Index(goal.Value.Ix, goal.Value.Iz);
        var open = new List<int> { startI };
        var came = new int[grid.Length];
        Array.Fill(came, -1);
        var gScore = new double[grid.Length];
        Array.Fill(gScore, double.PositiveInfinity);
        gScore[startI] = 0;
        var closed = new byte[grid.Length];
        var expansions = 0;
        while (open.Count > 0 && expansions < 20000)
        {
            expansions++;
            var bestAt = 0;
            var bestF = double.PositiveInfinity;
            for (var i = 0; i < open.Count; i++)
            {
                var id = open[i];
                var ix = id % Cols;
                var iz = id / Cols;
                var f = gScore[id] + Math.Abs(ix - goal.Value.Ix) + Math.Abs(iz - goal.Value.Iz);
                if (f < bestF) { bestF = f; bestAt = i; }
            }
            var current = open[bestAt];
            open.RemoveAt(bestAt);
            if (current == goalI) break;
            if (closed[current] == 1) continue;
            closed[current] = 1;
            var cx = current % Cols;
            var cz = current / Cols;
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var nx = cx + dx;
                var nz = cz + dz;
                if (Blocked(grid, nx, nz)) continue;
                var nid = Index(nx, nz);
                var tentative = gScore[current] + 1;
                if (tentative < gScore[nid])
                {
                    came[nid] = current;
                    gScore[nid] = tentative;
                    if (!open.Contains(nid)) open.Add(nid);
                }
            }
        }
        if (came[goalI] < 0) return [new Point { X = x1, Z = z1, Story = story }];
        var points = new List<Point>();
        var cursor = goalI;
        var guard = 0;
        while (cursor != startI && guard++ < grid.Length)
        {
            points.Add(Center(cursor % Cols, cursor / Cols, story));
            cursor = came[cursor];
            if (cursor < 0) return [new Point { X = x1, Z = z1, Story = story }];
        }
        points.Reverse();
        points.Add(new Point { X = x1, Z = z1, Story = story });
        return points;
    }

    /// <summary>
    /// Walk from one story to another by way of the Ash stair. The same story
    /// stays on FindPath. The story changes at the landing, not at the first step.
    /// </summary>
    public static IReadOnlyList<Point> Route(double x0, double z0, int fromStory, double x1, double z1, int toStory)
    {
        if (fromStory == toStory) return FindPath(x0, z0, x1, z1, toStory);
        var climb = (fromStory == 0 && toStory == 1) || (fromStory == 1 && toStory == 0);
        if (!climb) return FindPath(x0, z0, x1, z1, toStory);
        var up = toStory > fromStory;
        var footX = up ? Loft.FootX : Loft.HeadX;
        var footZ = up ? Loft.FootZ : Loft.HeadZ;
        var headX = up ? Loft.HeadX : Loft.FootX;
        var headZ = up ? Loft.HeadZ : Loft.FootZ;
        var approach = FindPath(x0, z0, footX, footZ, fromStory);
        var onward = FindPath(headX, headZ, x1, z1, toStory);
        var points = new List<Point>(approach.Count + onward.Count + 1);
        points.AddRange(approach);
        points.Add(new Point { X = headX, Z = headZ, Story = toStory });
        points.AddRange(onward);
        return points;
    }

    public static bool PointBlocked(double x, double z)
    {
        foreach (var block in Blockers())
        {
            if (Math.Abs(x - block.X) <= block.Sx / 2 && Math.Abs(z - block.Z) <= block.Sz / 2) return true;
        }
        return false;
    }

    static bool Blocked(byte[] grid, int ix, int iz)
    {
        if (ix < 0 || iz < 0 || ix >= Cols || iz >= Rows) return true;
        return grid[Index(ix, iz)] == 1;
    }

    static (int Ix, int Iz)? NearestFree(byte[] grid, int ix, int iz)
    {
        if (!Blocked(grid, ix, iz)) return (ix, iz);
        for (var r = 1; r <= 6; r++)
        {
            for (var dz = -r; dz <= r; dz++)
            for (var dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                if (!Blocked(grid, ix + dx, iz + dz)) return (ix + dx, iz + dz);
            }
        }
        return null;
    }

    static (int Ix, int Iz) CellOf(double x, double z) =>
        ((int)Math.Floor((x - MinX) / Cell), (int)Math.Floor((z - MinZ) / Cell));

    static int Index(int ix, int iz) => iz * Cols + ix;

    static Point Center(int ix, int iz, int story) => new()
    {
        X = MinX + (ix + 0.5) * Cell,
        Z = MinZ + (iz + 0.5) * Cell,
        Story = story,
    };

    static byte[] Build()
    {
        var grid = new byte[Cols * Rows];
        var blocks = Blockers();
        for (var iz = 0; iz < Rows; iz++)
        for (var ix = 0; ix < Cols; ix++)
        {
            var x0 = MinX + ix * Cell;
            var z0 = MinZ + iz * Cell;
            var x1 = x0 + Cell;
            var z1 = z0 + Cell;
            foreach (var block in blocks)
            {
                if (x0 < block.X + block.Sx / 2 && x1 > block.X - block.Sx / 2 && z0 < block.Z + block.Sz / 2 && z1 > block.Z - block.Sz / 2)
                {
                    grid[Index(ix, iz)] = 1;
                    break;
                }
            }
        }
        return grid;
    }

    static void Stamp(byte[] grid, IReadOnlyList<WallSpan> walls, int story)
    {
        var pad = WallThickness / 2;
        foreach (var wall in walls)
        {
            if (wall.Story != story) continue;
            var xLo = Math.Min(wall.Ax, wall.Bx) - pad;
            var xHi = Math.Max(wall.Ax, wall.Bx) + pad;
            var zLo = Math.Min(wall.Az, wall.Bz) - pad;
            var zHi = Math.Max(wall.Az, wall.Bz) + pad;
            var ix0 = Math.Max(0, (int)Math.Floor((xLo - MinX) / Cell));
            var ix1 = Math.Min(Cols - 1, (int)Math.Floor((xHi - MinX) / Cell));
            var iz0 = Math.Max(0, (int)Math.Floor((zLo - MinZ) / Cell));
            var iz1 = Math.Min(Rows - 1, (int)Math.Floor((zHi - MinZ) / Cell));
            for (var iz = iz0; iz <= iz1; iz++)
            for (var ix = ix0; ix <= ix1; ix++)
            {
                var cx0 = MinX + ix * Cell - pad;
                var cx1 = MinX + (ix + 1) * Cell + pad;
                var cz0 = MinZ + iz * Cell - pad;
                var cz1 = MinZ + (iz + 1) * Cell + pad;
                if (SegmentHits(wall.Ax, wall.Az, wall.Bx, wall.Bz, cx0, cz0, cx1, cz1))
                    grid[Index(ix, iz)] = 1;
            }
        }
    }

    static bool SegmentHits(double ax, double az, double bx, double bz, double minX, double minZ, double maxX, double maxZ)
    {
        var t0 = 0.0;
        var t1 = 1.0;
        if (!Clip(ax, bx - ax, minX, maxX, ref t0, ref t1)) return false;
        if (!Clip(az, bz - az, minZ, maxZ, ref t0, ref t1)) return false;
        return true;
    }

    static bool Clip(double origin, double delta, double min, double max, ref double t0, ref double t1)
    {
        if (Math.Abs(delta) < 1e-9)
            return origin >= min && origin <= max;
        var a = (min - origin) / delta;
        var b = (max - origin) / delta;
        if (a > b) (a, b) = (b, a);
        if (a > t0) t0 = a;
        if (b < t1) t1 = b;
        return t0 <= t1;
    }

    sealed class WallOverlay : IDisposable
    {
        [ThreadStatic] static WallOverlay? Top;
        readonly WallOverlay? _previous;
        readonly byte[][] _byStory;

        WallOverlay(IReadOnlyList<WallSpan> walls)
        {
            _previous = Top;
            _byStory = new byte[Rules.MaxStory + 1][];
            for (var story = 0; story <= Rules.MaxStory; story++)
            {
                var grid = (byte[])Grid.Clone();
                Stamp(grid, walls, story);
                _byStory[story] = grid;
            }
            Top = this;
        }

        public static byte[] Cells(int story)
        {
            var top = Top;
            if (top == null) return Grid;
            if (story < 0) story = 0;
            if (story >= top._byStory.Length) story = top._byStory.Length - 1;
            return top._byStory[story];
        }

        public static IDisposable Push(IReadOnlyList<WallSpan>? walls)
        {
            walls ??= [];
            if (walls.Count == 0 && Top == null) return Empty.Instance;
            return new WallOverlay(walls);
        }

        public void Dispose()
        {
            if (Top == this) Top = _previous;
        }

        sealed class Empty : IDisposable
        {
            public static readonly Empty Instance = new();
            public void Dispose() { }
        }
    }

    static List<Block> Blockers()
    {
        var blocks = new List<Block>();
        foreach (var house in Catalog.Houses.Where(house => house.Kind == "house" && house.DoorX is not null))
        {
            var doorSideNorth = house.MinZ < 0;
            Shell(blocks, house.Id, house.MinX, house.MinZ, house.MaxX, house.MaxZ, house.DoorX!.Value, doorSideNorth);
        }
        // Ash and Birch interior partitions from the lane layout.
        AlongX(blocks, "ash-house", 8.15, 4, 16, 9.0, 11.0);
        AlongZ(blocks, "ash-house", 9.05, 3, 8.15, 4.85, 6.85);
        AlongZ(blocks, "ash-house", 12.75, 9.9, 12.5, 10.35, 11.25);
        AlongX(blocks, "birch-house", 8.0, -18, -7, -13.5, -11.5);
        var green = Catalog.HouseById("cinder-green");
        if (green != null)
        {
            AlongX(blocks, green.Id, green.MaxZ, green.MinX, green.MaxX, null, null);
            AlongZ(blocks, green.Id, green.MinX, green.MinZ, green.MaxZ, null, null);
            AlongZ(blocks, green.Id, green.MaxX, green.MinZ, green.MaxZ, null, null);
        }
        foreach (var site in Catalog.Sites)
        {
            var midZ = (site.MinZ + site.MaxZ) / 2;
            var depth = site.MaxZ - site.MinZ;
            blocks.Add(new Block(site.MinX, midZ, 0.22, depth));
            blocks.Add(new Block(site.MaxX, midZ, 0.22, depth));
            blocks.Add(new Block((site.MinX + site.MaxX) / 2, site.MaxZ, site.MaxX - site.MinX, 0.22));
            AddSpan(blocks, site.MinX, site.DoorX - 1.05, site.MinZ);
            AddSpan(blocks, site.DoorX + 1.05, site.MaxX, site.MinZ);
        }
        foreach (var prop in Catalog.TemplateObjects())
        {
            if (prop.Story != 0 || prop.Kind is "lamp") continue;
            var (sx, sz) = prop.Kind switch
            {
                "bed" => (1.2, 1.8),
                "sofa" => (1.6, 0.8),
                "fridge" => (0.78, 0.7),
                _ => (0.6, 0.55),
            };
            blocks.Add(new Block(prop.X, prop.Z, sx, sz));
        }
        return blocks;
    }

    static void Shell(List<Block> blocks, string id, double minX, double minZ, double maxX, double maxZ, double doorX, bool doorOnNorth)
    {
        var door = (doorX - 1.05, doorX + 1.05);
        AlongX(blocks, id, minZ, minX, maxX, doorOnNorth ? null : door.Item1, doorOnNorth ? null : door.Item2);
        AlongX(blocks, id, maxZ, minX, maxX, doorOnNorth ? door.Item1 : null, doorOnNorth ? door.Item2 : null);
        AlongZ(blocks, id, minX, minZ, maxZ, null, null);
        AlongZ(blocks, id, maxX, minZ, maxZ, null, null);
    }

    static void AlongX(List<Block> blocks, string id, double z, double x0, double x1, double? gap0, double? gap1)
    {
        if (gap0 is null || gap1 is null) AddSpan(blocks, x0, x1, z, horizontal: true);
        else
        {
            AddSpan(blocks, x0, gap0.Value, z, horizontal: true);
            AddSpan(blocks, gap1.Value, x1, z, horizontal: true);
        }
        _ = id;
    }

    static void AlongZ(List<Block> blocks, string id, double x, double z0, double z1, double? gap0, double? gap1)
    {
        if (gap0 is null || gap1 is null) blocks.Add(new Block(x, (z0 + z1) / 2, 0.22, Math.Abs(z1 - z0)));
        else
        {
            if (gap0.Value - z0 >= 0.25) blocks.Add(new Block(x, (z0 + gap0.Value) / 2, 0.22, gap0.Value - z0));
            if (z1 - gap1.Value >= 0.25) blocks.Add(new Block(x, (gap1.Value + z1) / 2, 0.22, z1 - gap1.Value));
        }
        _ = id;
    }

    static void AddSpan(List<Block> blocks, double a, double b, double z, bool horizontal = true)
    {
        if (b - a < 0.25) return;
        blocks.Add(new Block((a + b) / 2, z, b - a, 0.22));
        _ = horizontal;
    }
}
