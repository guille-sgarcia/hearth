using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Core.View.Flora;

/// <summary>
/// What grows where on Cinder Lane, worked out once from the layout and a fixed seed: the same garden every run, clear
/// of the road, the walks, the houses and the ways to their doors (<see cref="FloraGround"/>). It draws nothing and the
/// sim never reads it.
/// </summary>
public sealed class FloraPlan
{
    /// <summary>A square of the ground's grass, in metres: what is drawn or left out as one.</summary>
    public const double CellSize = 12;
    /// <summary>Tufts tried to the square metre (the full picture's).</summary>
    public const double Tufts = 9;
    /// <summary>The ground that is grassed: the lane's own sheet, a little in from its edge.</summary>
    public static readonly Patch Grassed = new(-45.5, -31.5, 137.5, 35.5);

    public FloraGround Ground { get; } = new();
    public List<TreeSpot> Trees { get; } = new();
    public List<ShrubSpot> Shrubs { get; } = new();
    public List<HedgeRun> Hedges { get; } = new();
    public List<Sprig> Flowers { get; } = new();

    readonly long _seed;

    public FloraPlan(long seed = 7)
    {
        _seed = seed;
        PlantTrees();
        PlantBackdrop();
        PlantHedges();
        PlantShrubs();
        PlantBeds();
    }

    // ---- Trees ------------------------------------------------------------------------------------------------

    /// <summary>The kinds, in the order of the layout's trees: birches and a fir about Birch House, an oak and cherries on
    /// the Green, lindens and maples in turn along the street, and fruit trees behind the orchard shop.</summary>
    static readonly TreeKind[] Kinds =
    {
        TreeKind.Birch, TreeKind.Birch, TreeKind.Birch, TreeKind.Fir, TreeKind.Cherry, TreeKind.Oak, TreeKind.Fir,
        TreeKind.Linden, TreeKind.Cherry, TreeKind.Maple, TreeKind.Linden, TreeKind.Maple, TreeKind.Linden, TreeKind.Maple, TreeKind.Linden,
        TreeKind.Maple, TreeKind.Linden, TreeKind.Cherry, TreeKind.Maple, TreeKind.Linden, TreeKind.Cherry, TreeKind.Cherry,
    };

    /// <summary>A grown tree's height and crown's half width, before its own scale.</summary>
    public static (double Height, double Crown) Habit(TreeKind kind) => kind switch
    {
        TreeKind.Linden => (5.4, 1.65),
        TreeKind.Maple => (5.1, 1.85),
        TreeKind.Birch => (5.9, 1.4),
        TreeKind.Oak => (5.6, 2.3),
        TreeKind.Cherry => (4.0, 1.7),
        _ => (6.0, 1.45),
    };

    void PlantTrees()
    {
        var dice = new Dice(_seed * 31 + 1);
        for (var i = 0; i < Layout.TREES.Count; i++)
        {
            var tree = Layout.TREES[i];
            var kind = Kinds[i % Kinds.Length];
            var (height, crown) = Habit(kind);
            // A crown keeps out of the houses beside it: a tree in a narrow gap has been cut back.
            var room = FloraGround.ToWall(tree.X, tree.Z) - 0.15;
            var scale = tree.Scale * dice.Range(0.95, 1.08);
            Trees.Add(new TreeSpot(i, kind, tree.X, tree.Z, dice.Range(0, Math.Tau), height * scale, Math.Min(crown * scale, room), false));
        }
    }

    /// <summary>Copses and hedgerow trees out past the edge of the walkable ground, so the fields do not end bare.</summary>
    void PlantBackdrop()
    {
        var dice = new Dice(_seed * 31 + 2);
        var bounds = Layout.BOUNDS;
        var copses = new List<(double X, double Z, double Spread, int Count)>();
        // Two broken lines, behind the north houses' gardens and the south's, and a thicker stand at either end.
        for (var x = -70.0; x < 170; x += dice.Range(11, 22))
        {
            copses.Add((x, bounds.MaxZ + dice.Range(5, 16), 5, 2 + dice.Pick(4)));
            copses.Add((x + dice.Range(-5, 5), bounds.MinZ - dice.Range(5, 15), 5, 2 + dice.Pick(4)));
        }
        for (var z = -26.0; z < 34; z += dice.Range(9, 15))
        {
            copses.Add((bounds.MinX - dice.Range(8, 22), z, 5, 3 + dice.Pick(4)));
            copses.Add((bounds.MaxX + dice.Range(8, 22), z, 5, 3 + dice.Pick(4)));
        }
        // And a few far off.
        for (var i = 0; i < 26; i++)
        {
            var a = dice.Range(0, Math.Tau);
            copses.Add((40 + Math.Cos(a) * dice.Range(120, 165), Math.Sin(a) * dice.Range(75, 120), 9, 4 + dice.Pick(5)));
        }
        var index = Trees.Count;
        foreach (var copse in copses)
        {
            var kind = dice.Next() < 0.25 ? TreeKind.Fir : (TreeKind)dice.Pick(5);
            for (var i = 0; i < copse.Count; i++)
            {
                double x = copse.X + dice.Range(-1, 1) * copse.Spread, z = copse.Z + dice.Range(-1, 1) * copse.Spread;
                if (new Patch(bounds.MinX, bounds.MinZ, bounds.MaxX, bounds.MaxZ).Holds(x, z, 2.5)) continue;
                // (The road runs on out of the lane at both ends.)
                if (new Patch(-400, -13, 400, 1.5).Holds(x, z, 1.5)) continue;
                var own = dice.Next() < 0.2 ? (TreeKind)dice.Pick(6) : kind;
                var (height, crown) = Habit(own);
                var scale = dice.Range(0.9, 1.7);
                Trees.Add(new TreeSpot(index++, own, x, z, dice.Range(0, Math.Tau), height * scale, crown * scale, true));
            }
        }
    }

    // ---- Hedges, shrubs, beds ----------------------------------------------------------------------------------

    public const double HedgeDepth = 0.34;

    void PlantHedges()
    {
        foreach (var wall in Layout.WALLS)
            if (wall.Surface == "hedge")
                Hedges.Add(new HedgeRun(wall.StructureId, wall.X - wall.Sx / 2, wall.X + wall.Sx / 2, wall.Z, wall.H, HedgeDepth));
    }

    void PlantShrubs()
    {
        var dice = new Dice(_seed * 31 + 3);
        for (var i = 0; i < Layout.SHRUBS.Count; i++)
        {
            var at = Layout.SHRUBS[i];
            Shrubs.Add(new ShrubSpot(i, (ShrubKind)dice.Pick(3), at.X, at.Z, dice.Range(0, Math.Tau), dice.Range(0.3, 0.4)));
        }
    }

    void PlantBeds()
    {
        var dice = new Dice(_seed * 31 + 4);
        FlowerKind[][] mixes =
        {
            new[] { FlowerKind.Tulip, FlowerKind.Lavender, FlowerKind.Aster },
            new[] { FlowerKind.Daffodil, FlowerKind.Daisy, FlowerKind.Aster },
            new[] { FlowerKind.Tulip, FlowerKind.Poppy, FlowerKind.Daisy },
            new[] { FlowerKind.Daffodil, FlowerKind.Lavender, FlowerKind.Rose },
        };
        // A bed fills with clumps of each kind of its mix, so something is out from spring to autumn.
        void Bed(double x0, double z0, double x1, double z1, FlowerKind[] mix, double perMetre = 15)
        {
            var count = (int)((x1 - x0) * (z1 - z0) * perMetre);
            for (var i = 0; i < count; i++)
            {
                double x = dice.Range(x0, x1), z = dice.Range(z0, z1);
                if (!Rootable(x, z, 0.08)) continue;
                var kind = dice.Next() < 0.13 ? FlowerKind.Fern : mix[(int)((Noise(x * 1.7, z * 1.7, 5) + dice.Next() * 0.35) * 2.6) % mix.Length];
                Flowers.Add(new Sprig(x, z, dice.Range(0, Math.Tau), dice.Range(0.8, 1.2), dice.Next(), dice.Next(), (int)kind));
            }
        }
        var n = 0;
        foreach (var s in Layout.STRUCTURES)
        {
            if (s.Kind != "house") continue;
            var mix = mixes[n++ % mixes.Length];
            var next = mixes[(n + 1) % mixes.Length];
            var south = s.MinZ > 0;
            // Under the front windows, and along the street side of the hedge.
            double wallZ = south ? s.MinZ - 0.62 : s.MaxZ + 0.28, edgeZ = south ? s.MinZ - 1.5 : s.MaxZ + 1.0;
            Bed(s.MinX + 0.3, wallZ, s.MaxX - 0.3, wallZ + 0.34, mix);
            Bed(s.MinX - 0.2, edgeZ, s.MaxX + 0.2, edgeZ + 0.45, next, 11);
            // Down the side of the house, for half its length.
            var half = (s.MinZ + s.MaxZ) / 2;
            double from = south ? s.MinZ + 0.6 : half, to = south ? half : s.MaxZ - 0.6;
            Bed(s.MinX - 0.72, from, s.MinX - 0.3, to, next);
            Bed(s.MaxX + 0.3, from, s.MaxX + 0.72, to, mix);
        }
        foreach (var bed in Layout.ASH_FLOWER_BEDS)
            Bed(bed.X - Layout.FLOWER_BED_SIZE.Sx / 2, bed.Z - Layout.FLOWER_BED_SIZE.Sz / 2, bed.X + Layout.FLOWER_BED_SIZE.Sx / 2, bed.Z + Layout.FLOWER_BED_SIZE.Sz / 2, mixes[1], 14);
        // A ring of daffodils and daisies about the foot of each street tree.
        foreach (var tree in Trees)
        {
            if (tree.Backdrop) continue;
            for (var i = 0; i < 16; i++)
            {
                double a = dice.Range(0, Math.Tau), r = 0.3 + 0.55 * Math.Sqrt(dice.Next());
                double x = tree.X + Math.Cos(a) * r, z = tree.Z + Math.Sin(a) * r;
                if (!Rootable(x, z, 0.05)) continue;
                Flowers.Add(new Sprig(x, z, dice.Range(0, Math.Tau), dice.Range(0.6, 0.9), dice.Next(), dice.Next(), (int)(i % 3 == 0 ? FlowerKind.Daisy : FlowerKind.Daffodil)));
            }
        }
        // Daisies and poppies gone wild in the long grass.
        for (var i = 0; i < 2600; i++)
        {
            double x = dice.Range(Grassed.MinX, Grassed.MaxX), z = dice.Range(Grassed.MinZ, Grassed.MaxZ);
            if (Wild(x, z) < 0.5 || !Rootable(x, z, 0.1)) continue;
            Flowers.Add(new Sprig(x, z, dice.Range(0, Math.Tau), dice.Range(0.55, 0.85), dice.Next(), dice.Next(), (int)(dice.Next() < 0.7 ? FlowerKind.Daisy : FlowerKind.Poppy)));
        }
    }

    /// <summary>Free ground, clear of trunks, shrubs and hedges.</summary>
    bool Rootable(double x, double z, double radius)
    {
        if (Ground.Taken(x, z, radius)) return false;
        foreach (var t in Layout.TREES) if (Near(x - t.X, z - t.Z, 0.22 + radius)) return false;
        foreach (var s in Shrubs) if (Near(x - s.X, z - s.Z, s.Radius * 0.8 + radius)) return false;
        foreach (var h in Hedges) if (new Patch(h.X0, h.Z - h.Depth / 2, h.X1, h.Z + h.Depth / 2).Holds(x, z, radius)) return false;
        return true;
    }

    static bool Near(double dx, double dz, double r) => dx * dx + dz * dz < r * r;

    // ---- Grass -------------------------------------------------------------------------------------------------

    /// <summary>
    /// How wild the grass is, 0 mown to 1 long: kept short about the houses and the street, let go toward the edges in patches.
    /// </summary>
    public double Wild(double x, double z)
    {
        var far = Math.Min(1, Math.Max(0, (FloraGround.ToWall(x, z) - 3.5) / 9));
        if (z > -14 && z < 2.5) far *= 0.25;
        var patch = Noise(x * 0.11, z * 0.11, 1) * 0.7 + Noise(x * 0.37, z * 0.37, 2) * 0.3;
        return Smooth(0.34, 0.62, patch * (0.35 + 0.75 * far)) * far;
    }

    public static int Columns => (int)Math.Ceiling((Grassed.MaxX - Grassed.MinX) / CellSize);
    public static int Rows => (int)Math.Ceiling((Grassed.MaxZ - Grassed.MinZ) / CellSize);

    /// <summary>
    /// The tufts of one square of the ground, in the order of their ranks: the first so many of them are always an even,
    /// thinner lawn. <c>Cell</c> is 0 for short grass and 1 for long.
    /// </summary>
    public List<Sprig> Grass(int column, int row)
    {
        var dice = new Dice(_seed * 131 + row * 1009 + column + 77);
        double x0 = Grassed.MinX + column * CellSize, z0 = Grassed.MinZ + row * CellSize;
        var steps = (int)Math.Round(CellSize * Math.Sqrt(Tufts));
        var pitch = CellSize / steps;
        var list = new List<Sprig>(steps * steps);
        for (var i = 0; i < steps * steps; i++)
        {
            // One to each square of a fine grid, shaken: even, and never in rows.
            double x = x0 + (i % steps + dice.Next()) * pitch, z = z0 + (i / steps + dice.Next()) * pitch;
            double yaw = dice.Range(0, Math.Tau), rank = dice.Next(), size = dice.Range(0.75, 1.2), tone = dice.Next();
            if (!Grassed.Holds(x, z) || !Rootable(x, z, 0.1)) continue;
            var wild = Wild(x, z);
            var tall = dice.Next() < wild * 0.8;
            tone = tone * 0.45 + 0.55 * Noise(x * 0.23, z * 0.23, 3);
            list.Add(new Sprig(x, z, yaw, tall ? size * (0.8 + 0.5 * wild) : size, rank, tone, tall ? 1 : 0));
        }
        list.Sort((a, b) => a.Rank.CompareTo(b.Rank));
        return list;
    }

    static double Smooth(double a, double b, double x)
    {
        var t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Smooth value noise, 0 to 1.</summary>
    public static double Noise(double x, double y, int seed)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double a = Lattice(ix, iy, seed), b = Lattice(ix + 1, iy, seed), c = Lattice(ix, iy + 1, seed), d = Lattice(ix + 1, iy + 1, seed);
        return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
    }

    static double Lattice(int x, int y, int seed) => new Dice(unchecked(x * 73856093L ^ y * 19349663L ^ seed * 83492791L)).Next();

    // ---- Climbers ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Where a climber's leaves lie on a wall (metres along it and up it): it comes up from its root and spreads, thins
    /// toward its edge, and leaves every opening clear by <paramref name="clear"/>.
    /// </summary>
    public static List<(double Along, double Up, double Depth)> Climb(double length, double height, double root, double reach, IReadOnlyList<Patch> openings, int count, long seed, double clear = 0.2)
    {
        var dice = new Dice(seed);
        var leaves = new List<(double, double, double)>(count);
        for (var tries = 0; tries < count * 12 && leaves.Count < count; tries++)
        {
            double along = root + dice.Range(-1, 1) * reach, up = height * dice.Next();
            if (along < 0.08 || along > length - 0.08) continue;
            // Widest at two thirds of the way up, with long fingers.
            var share = up / height;
            var wide = reach * (0.28 + 0.72 * Math.Sin(Math.Min(1, share * 1.25) * Math.PI * 0.6));
            var finger = 0.55 + 0.75 * Noise(along * 1.6 + 40, up * 0.9, (int)(seed % 1000));
            var edge = Math.Abs(along - root) / (wide * finger);
            if (edge > 1 || dice.Next() < Math.Pow(edge, 3) * 0.7 || share > 0.98 - 0.25 * edge * finger) continue;
            var open = false;
            foreach (var o in openings) if (o.Holds(along, up, clear)) { open = true; break; }
            if (!open) leaves.Add((along, up, dice.Range(0.02, 0.1) * (1.2 - edge)));
        }
        return leaves;
    }

    /// <summary>The trees that stand on the lane itself.</summary>
    public IEnumerable<TreeSpot> StreetTrees => Trees.Where((t) => !t.Backdrop);
}
