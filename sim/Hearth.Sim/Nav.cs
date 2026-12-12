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

    static readonly int Cols = (int)Math.Round((MaxX - MinX) / Cell);
    static readonly int Rows = (int)Math.Round((MaxZ - MinZ) / Cell);
    static readonly byte[] Grid = Build();

    public readonly record struct Block(double X, double Z, double Sx, double Sz);

    public static IReadOnlyList<Point> FindPath(double x0, double z0, double x1, double z1, int story = 0)
    {
        var startCell = CellOf(x0, z0);
        var goalCell = CellOf(x1, z1);
        var start = NearestFree(startCell.Ix, startCell.Iz);
        var goal = NearestFree(goalCell.Ix, goalCell.Iz);
        if (start == null || goal == null) return [new Point { X = x1, Z = z1, Story = story }];
        if (start.Value.Ix == goal.Value.Ix && start.Value.Iz == goal.Value.Iz)
            return [new Point { X = x1, Z = z1, Story = story }];

        var startI = Index(start.Value.Ix, start.Value.Iz);
        var goalI = Index(goal.Value.Ix, goal.Value.Iz);
        var open = new List<int> { startI };
        var came = new int[Grid.Length];
        Array.Fill(came, -1);
        var gScore = new double[Grid.Length];
        Array.Fill(gScore, double.PositiveInfinity);
        gScore[startI] = 0;
        var closed = new byte[Grid.Length];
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
                if (Blocked(nx, nz)) continue;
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
        while (cursor != startI && guard++ < Grid.Length)
        {
            points.Add(Center(cursor % Cols, cursor / Cols, story));
            cursor = came[cursor];
            if (cursor < 0) return [new Point { X = x1, Z = z1, Story = story }];
        }
        points.Reverse();
        points.Add(new Point { X = x1, Z = z1, Story = story });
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

    static bool Blocked(int ix, int iz)
    {
        if (ix < 0 || iz < 0 || ix >= Cols || iz >= Rows) return true;
        return Grid[Index(ix, iz)] == 1;
    }

    static (int Ix, int Iz)? NearestFree(int ix, int iz)
    {
        if (!Blocked(ix, iz)) return (ix, iz);
        for (var r = 1; r <= 6; r++)
        {
            for (var dz = -r; dz <= r; dz++)
            for (var dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                if (!Blocked(ix + dx, iz + dz)) return (ix + dx, iz + dz);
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
