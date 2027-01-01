using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>
/// What a piece out in the yard stands on, in city metres. It stands level: <see cref="Rise"/> is the highest ground under it,
/// <see cref="Low"/> the lowest, and a footing fills what is between (<see cref="HasFooting"/>). What lies flat (a rug)
/// follows the ground instead: for that Rise is the ground at <see cref="At"/>, and Lie tells one shape of ground under it from another.
/// </summary>
public readonly record struct Stand(Vec2 At, double Yaw, double Width, double Depth, double Rise, double Low, long Lie = 0)
{
    public bool Lies => Lie != 0;

    /// <summary>Less than this is lost in the grass.</summary>
    public bool HasFooting => !Lies && Rise - Low > .02;

    public bool Holds(Vec2 p) => Edit.InFootprint(p, At, Yaw, Width, Depth);
}

/// <summary>
/// Things on a shaped lawn. Furniture stands level at the highest ground under it, on a footing. A run (fence, rail, hedge)
/// is cut into lengths that follow the ground. What lies flat (paths, planting, rugs) is laid over it in small squares.
/// </summary>
public static class YardGround
{
    /// <summary>
    /// The tops of what is laid on the lawn, in metres over the grass: planting, over that the plot's own front walk, over that
    /// the paths somebody laid. Each is over the blades a walker treads down, and none within a hair of the next.
    /// </summary>
    public const double PlantingTop = .045, WalkTop = .0475, PathTop = .05;

    /// <summary>The planting's top where a path crosses it, on shaped ground: both follow that in squares of their own, and at a bank's edge those differ by more than the paving is over it.</summary>
    public const double PlantingUnderPath = .008;

    /// <summary>Every so many metres of its length and breadth a piece asks how high the ground is.</summary>
    const double Ask = .2;

    /// <summary>The flagstone under a piece is so much wider and deeper than the piece itself.</summary>
    public const double Lip = .06;

    public static Stand Under(IReadOnlyList<FieldTerrain> lawn, Vec2 at, double yaw, double width, double depth, bool lies = false)
    {
        if (!lies)
        {
            var (most, least) = Ground(lawn, at, yaw, Math.Max(.1, width + Lip), Math.Max(.1, depth + Lip));
            return new(at, yaw, width, depth, most, least);
        }
        double c = Math.Cos(yaw), s = Math.Sin(yaw), w = Math.Max(.1, width), d = Math.Max(.1, depth);
        double H(double x, double z) => Occupy.TerrainHeight(lawn, at.X + x * c + z * s, at.Z - x * s + z * c);
        int n = Math.Max(1, (int)Math.Ceiling(w / Ask)), m = Math.Max(1, (int)Math.Ceiling(d / Ask));
        double high = double.NegativeInfinity, low = double.PositiveInfinity;
        long print = 17;
        for (int j = 0; j <= m; j++)
            for (int i = 0; i <= n; i++)
            {
                var h = H(w * i / n - w / 2, d * j / m - d / 2);
                high = Math.Max(high, h);
                low = Math.Min(low, h);
                print = unchecked(print * 1000003 + BitConverter.DoubleToInt64Bits(h));
            }
        // (On level grass nothing is bent.)
        if (high - low > 1e-4) return new(at, yaw, width, depth, H(0, 0), low, print == 0 ? 1 : print);
        return new(at, yaw, width, depth, high, low);
    }

    /// <summary>The highest ground under a piece is known to this (metres).</summary>
    const double Near = .005;

    /// <summary>
    /// The highest and the lowest ground under a rectangle. Levelling leaves ridges as sharp as a roof's beside a wall, and no grid of questions is sure
    /// to meet them: so a square is cut up further for as long as the ground in it, which is nowhere steeper than <see cref="Occupy.Steepest"/> says,
    /// could still be higher than what was found.
    /// </summary>
    static (double High, double Low) Ground(IReadOnlyList<FieldTerrain> lawn, Vec2 at, double yaw, double width, double depth)
    {
        double c = Math.Cos(yaw), s = Math.Sin(yaw), halfW = width / 2, halfD = depth / 2;
        double reachX = Math.Abs(c) * halfW + Math.Abs(s) * halfD, reachZ = Math.Abs(s) * halfW + Math.Abs(c) * halfD;
        var near = new List<FieldTerrain>();
        foreach (var p in lawn)
        {
            double dx = Math.Max(0, Math.Abs(p.X - at.X) - reachX), dz = Math.Max(0, Math.Abs(p.Z - at.Z) - reachZ);
            if (dx * dx + dz * dz < p.Radius * p.Radius) near.Add(p);
        }
        if (near.Count == 0) return (0, 0);

        double high = double.NegativeInfinity, low = double.PositiveInfinity;
        double Seen(double u, double v)
        {
            var h = Occupy.TerrainHeight(near, at.X + u * c + v * s, at.Z - u * s + v * c);
            high = Math.Max(high, h);
            low = Math.Min(low, h);
            return h;
        }
        int n = Math.Max(1, (int)Math.Ceiling(width / Ask)), m = Math.Max(1, (int)Math.Ceiling(depth / Ask));
        for (int j = 0; j <= m; j++)
            for (int i = 0; i <= n; i++) Seen(width * i / n - halfW, depth * j / m - halfD);

        var steep = Occupy.Steepest(near);
        var open = new PriorityQueue<(double U, double V, double W, double D), double>();
        // (w and d: half a square's sides.)
        void Look(double u, double v, double w, double d)
        {
            var most = Seen(u, v) + steep * Math.Sqrt(w * w + d * d);
            if (most > high + Near) open.Enqueue((u, v, w, d), -most);
        }
        for (int j = 0; j < m; j++)
            for (int i = 0; i < n; i++) Look(width * (i + .5) / n - halfW, depth * (j + .5) / m - halfD, halfW / n, halfD / m);
        // (A bound on the work, for a save with dozens of hills in one spot.)
        for (int looks = 0; looks < 600 && open.TryDequeue(out var q, out var most) && -most > high + Near; looks++)
        {
            double w = q.W / 2, d = q.D / 2;
            Look(q.U - w, q.V - d, w, d);
            Look(q.U + w, q.V - d, w, d);
            Look(q.U - w, q.V + d, w, d);
            Look(q.U + w, q.V + d, w, d);
        }
        return (high, low);
    }

    /// <summary>
    /// Null: it stands on a floor, hangs, or the lawn is level everywhere. <paramref name="floors"/>: the ground story's
    /// <see cref="Stories.WalkablePolygons"/>, for whoever asks about many pieces (the rooms are worked out from the walls each time).
    /// </summary>
    public static Stand? Of(HouseholdModel model, FurniturePiece piece, IReadOnlyList<FieldTerrain>? lawn, List<List<Vec2>>? floors = null)
    {
        if (lawn is not { Count: > 0 } || Stories.StoryOf(piece.Story) != 0 || Catalog.MountOf(piece) is "wall" or "ceiling" ||
            Indoors(model, piece.Position, floors)) return null;
        var at = Geom.LocalToCity(model.CityAnchor, piece.Position);
        var yaw = piece.Rotation + model.CityAnchor.Yaw;
        // What stands on a table is as high as that is.
        if (Catalog.MountOf(piece) == "top" && Catalog.SupportOf(model, piece) is { } table && Of(model, table, lawn, floors) is { } under)
            return under with { At = at, Yaw = yaw, Width = piece.Footprint.Width, Depth = piece.Footprint.Depth, Low = under.Rise };
        return Under(lawn, at, yaw, piece.Footprint.Width, piece.Footprint.Depth, Catalog.MountOf(piece) == "flat");
    }

    public static bool Indoors(HouseholdModel model, Vec2 at, List<List<Vec2>>? floors = null) =>
        (floors ?? Stories.WalkablePolygons(model, 0)).Any(floor => Geom.PointInPolygon(at, floor));

    /// <summary>Whether any of the lane's own furniture that a house carries stands otherwise on the one ground than on the other.</summary>
    public static bool MovesBuiltins(HouseholdModel model, IReadOnlyList<FieldTerrain> was, IReadOnlyList<FieldTerrain> now)
    {
        if (model.Builtins == null) return false;
        var floors = Stories.WalkablePolygons(model, 0);
        return model.Furniture.Any(piece => piece.Builtin != null && Of(model, piece, was, floors) != Of(model, piece, now, floors));
    }

    /// <summary>The top of whatever is laid on the grass under a rug, for that to lie on (house metres).</summary>
    public static double LaidUnder(HouseholdModel model, FurniturePiece rug)
    {
        var yard = model.Yard;
        var walk = FrontWalk(model);
        if (yard == null && walk.Count == 0) return 0;
        double c = Math.Cos(rug.Rotation), s = Math.Sin(rug.Rotation), top = 0;
        int n = Math.Max(1, (int)Math.Ceiling(rug.Footprint.Width / Ask)), m = Math.Max(1, (int)Math.Ceiling(rug.Footprint.Depth / Ask));
        var bed = yard?.Plant != null ? Revise.PlantCenter(model) : default;
        for (int j = 0; j <= m; j++)
            for (int i = 0; i <= n; i++)
            {
                double x = rug.Footprint.Width * ((double)i / n - .5), z = rug.Footprint.Depth * ((double)j / m - .5);
                var p = new Vec2(rug.Position.X + x * c + z * s, rug.Position.Z - x * s + z * c);
                if (yard != null && OnPath(yard, p, 0)) return PathTop;
                if (OnWalk(walk, p)) top = WalkTop;
                else if (top < PlantingTop && yard?.Plant != null && Math.Abs(p.X - bed.X) < 3 && Math.Abs(p.Z - bed.Z) < 3) top = PlantingTop;
            }
        return top;
    }

    /// <summary>Whether a point (house metres) is on one of the yard's paths, at least <paramref name="inside"/> from its edge.</summary>
    public static bool OnPath(Yard yard, Vec2 p, double inside)
    {
        foreach (var path in yard.Paths)
            if (OnLength(path.A, path.B, path.Width, p, inside)) return true;
        return false;
    }

    static bool OnLength(Vec2 a, Vec2 b, double width, Vec2 p, double inside)
    {
        var length = Geom.Dist(a, b);
        if (length < 1e-3) return false;
        double ux = (b.X - a.X) / length, uz = (b.Z - a.Z) / length;
        double along = (p.X - a.X) * ux + (p.Z - a.Z) * uz, across = (p.Z - a.Z) * ux - (p.X - a.X) * uz;
        return along >= inside && along <= length - inside && Math.Abs(across) <= width / 2 - inside;
    }

    /// <summary>How wide the plot's own front walk is: two rows of flagstones.</summary>
    public const double WalkWidth = 1.25;

    /// <summary>
    /// The middle line of the flagstones from a plot's door to the lane, length by length (house metres). None once the player lays a path.
    /// A side or rear door goes round the house before it turns towards the lane.
    /// </summary>
    public static IReadOnlyList<(Vec2 A, Vec2 B)> FrontWalk(HouseholdModel model)
    {
        if (model.Yard?.Paths.Count > 0 || Sim.HomePlots.Find(model.AdoptedStructureId) is not { } lot || Sim.HomePlots.Entrance(model) is not { } door) return [];
        double dx = door.Outside.X - door.Inside.X, dz = door.Outside.Z - door.Inside.Z, size = Math.Sqrt(dx * dx + dz * dz);
        (dx, dz) = (dx / size, dz / size);
        // (From the foot of the steps.)
        var start = new Vec2(door.Inside.X + dx * 1.69, door.Inside.Z + dz * 1.69);
        var walk = new List<(Vec2, Vec2)>();
        void To(Vec2 end)
        {
            if (Geom.Dist(start, end) < .15) return;
            walk.Add((start, end));
            start = end;
        }
        if (dz < .5)
        {
            var west = dx < -.5 || dx < .5 && start.X < (lot.MinX + lot.MaxX) / 2;
            To(new(west ? lot.MinX + .65 : lot.MaxX - .65, start.Z));
        }
        To(new(start.X, -10.8));
        return walk;
    }

    public static bool OnWalk(IReadOnlyList<(Vec2 A, Vec2 B)> walk, Vec2 p)
    {
        foreach (var (a, b) in walk)
            if (OnLength(a, b, WalkWidth, p, 0)) return true;
        return false;
    }

    /// <summary>
    /// Where a run from a to b is cut (0 to 1, both ends included): every <paramref name="bay"/> metres (0: nowhere of itself),
    /// and between those wherever a straight length would leave the ground by more than <paramref name="error"/>.
    /// </summary>
    public static List<double> Cuts(IReadOnlyList<FieldTerrain>? lawn, Vec2 a, Vec2 b, double bay, double error)
    {
        var length = Geom.Dist(a, b);
        var bays = bay <= 0 ? 1 : Math.Max(1, (int)Math.Round(length / bay));
        var cuts = new List<double> { 0 };
        double H(double t) => Occupy.TerrainHeight(lawn!, a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);
        void Add(double from, double to)
        {
            var off = 0.0;
            if ((to - from) * length > .3)
                for (int i = 1; i < 8; i++)
                {
                    var part = i / 8.0;
                    off = Math.Max(off, Math.Abs(H(from + (to - from) * part) - H(from) - (H(to) - H(from)) * part));
                }
            if (off > error)
            {
                Add(from, (from + to) / 2);
                Add((from + to) / 2, to);
            }
            else cuts.Add(to);
        }
        for (int i = 0; i < bays; i++)
            if (lawn is { Count: > 0 }) Add(i / (double)bays, (i + 1) / (double)bays);
            else cuts.Add((i + 1) / (double)bays);
        return cuts;
    }

    /// <summary>
    /// What other households have shaped of the ground this one's yard is drawn on, as a key: when it changes, what stands here
    /// is drawn again. (New ground keeps to its own lot; an older save's may cross.)
    /// </summary>
    public static string Others(IReadOnlyList<HouseholdModel> models, HouseholdModel model)
    {
        var lot = model.AdoptedStructureId is { } id ? Sim.Layout.ChunkById(id)?.Bounds : null;
        return string.Join(";", models.Where(m => m.ResidencePlaceId != model.ResidencePlaceId).SelectMany(m => m.Terrain ?? new())
            .Where(p => lot is not { } b || p.X + p.Radius > b.MinX && p.X - p.Radius < b.MaxX && p.Z + p.Radius > b.MinZ && p.Z - p.Radius < b.MaxZ)
            .Select(p => FormattableString.Invariant($"{p.Kind} {p.X} {p.Z} {p.Radius} {p.Height}")));
    }

    /// <summary>Whether the lawn is shaped anywhere within <paramref name="reach"/> of the line a to b.</summary>
    public static bool Shaped(IReadOnlyList<FieldTerrain>? lawn, Vec2 a, Vec2 b, double reach) =>
        lawn != null && lawn.Any(p => Geom.DistToSegment(a, b, new(p.X, p.Z)) < p.Radius + reach);
}
