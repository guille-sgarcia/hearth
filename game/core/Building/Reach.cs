using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Box = Hearth.Core.Sim.Box;
using SimLayout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Building;

/// <summary>
/// Where a person can still get to in a house, for build mode's refusals: on every floor a 0.2 m grid over the house's
/// box (and a metre round it), a cell open when a body of <see cref="PASSAGE"/> fits there clear of every wall (doorways,
/// whether gaps between walls or door openings, stay open), of every piece that stands in the way
/// (<see cref="Occupy.Blocks"/>, shrunk as the walk field shrinks it), and of what the lane has standing there that the
/// shell has not taken in (<see cref="SimLayout.FootprintsIn"/>), which the walk grid sees too. Above the ground a cell is
/// open only on a floor, not over a stair's hole or through its rails. The ground floor is flooded from outside and
/// every other floor from the stairs that arrive on it. A piece is in use reach when one of its four sides has an open,
/// reached cell just off it.
/// </summary>
public static class Reach
{
    public const double CELL = 0.2;
    /// <summary>The narrowest a person squeezes through (the sim's pinch radius).</summary>
    public const double PASSAGE = 0.3;
    /// <summary>How far off a piece's side its user stands (the sim's use reach).</summary>
    const double USE_OUT = 0.47;
    /// <summary>Less than this much floor cut off is a corner, not a room (cells).</summary>
    public const int SIZEABLE = 12;
    /// <summary>How near a stair's foot or landing someone has to be able to stand to take it.</summary>
    const double STAIR_NEAR = 0.35;

    public sealed class Map
    {
        public double X0, Z0;
        public int Cols, Rows;
        public bool[] Open = Array.Empty<bool>();
        public bool[] Reached = Array.Empty<bool>();

        public int Index(double x, double z)
        {
            var ix = (int)Math.Floor((x - X0) / CELL);
            var iz = (int)Math.Floor((z - Z0) / CELL);
            return ix < 0 || iz < 0 || ix >= Cols || iz >= Rows ? -1 : iz * Cols + ix;
        }

        /// <summary>The open cells about a point.</summary>
        internal IEnumerable<int> Near(Vec2 at)
        {
            var steps = (int)Math.Ceiling(STAIR_NEAR / CELL);
            for (var dz = -steps; dz <= steps; dz++)
            {
                for (var dx = -steps; dx <= steps; dx++)
                {
                    var i = Index(at.X + dx * CELL, at.Z + dz * CELL);
                    if (i < 0 || !Open[i]) continue;
                    var x = X0 + (i % Cols + 0.5) * CELL;
                    var z = Z0 + (i / Cols + 0.5) * CELL;
                    if (Geom.Dist(at, new Vec2(x, z)) <= STAIR_NEAR) yield return i;
                }
            }
        }

        /// <summary>Open cells of this floor that nobody can get to from outside.</summary>
        public int Stranded() => Open.Where((open, i) => open && !Reached[i]).Count();

        public bool ReachedAt(double x, double z)
        {
            var i = Index(x, z);
            return i >= 0 && Reached[i];
        }
    }

    sealed record Span(Vec2 A, Vec2 B, double Half);

    /// <summary>Wall stretches on a story, with door openings cut out of them.</summary>
    static List<Span> WallSpans(HouseholdModel model, double story)
    {
        var spans = new List<Span>();
        foreach (var wall in model.Walls)
        {
            if (Stories.StoryOf(wall.Story) != story) continue;
            var length = Geom.Dist(wall.A, wall.B);
            if (length < 1e-6) continue;
            var cuts = model.Openings.Where((o) => o.WallId == wall.Id && o.Kind == "door")
                .Select((o) => (From: Math.Max(0, o.Along), To: Math.Min(length, o.Along + o.Width))).OrderBy((c) => c.From).ToList();
            var at = 0.0;
            foreach (var (from, to) in cuts.Append((length, length)))
            {
                if (from - at > 1e-6) spans.Add(new Span(Lerp(wall.A, wall.B, at / length), Lerp(wall.A, wall.B, from / length), wall.Thickness / 2));
                at = Math.Max(at, to);
            }
        }
        return spans;
    }

    static Vec2 Lerp(Vec2 a, Vec2 b, double t) => new(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);

    /// <summary>One floor's reach, or null for a house with no walls or for a floor it has not got.</summary>
    public static Map? Of(HouseholdModel model, double story = 0) => Every(model) is { } floors && floors.TryGetValue(story, out var map) ? map : null;

    /// <summary>Every floor's reach (the ground floor always among them), or null for a house with no ground walls.</summary>
    public static Dictionary<double, Map>? Every(HouseholdModel model)
    {
        if (!model.Walls.Any((wall) => Stories.StoryOf(wall.Story) == 0)) return null;
        var corners = model.Walls.SelectMany((wall) => new[] { wall.A, wall.B })
            .Concat((model.Floors ?? new List<FloorSpan>()).SelectMany((span) => new[] { span.A, span.B })).ToList();
        var minX = corners.Min((p) => p.X) - 1;
        var maxX = corners.Max((p) => p.X) + 1;
        var minZ = corners.Min((p) => p.Z) - 1;
        var maxZ = corners.Max((p) => p.Z) + 1;
        var cols = (int)Math.Ceiling((maxX - minX) / CELL);
        var rows = (int)Math.Ceiling((maxZ - minZ) / CELL);
        if (cols * rows > 200_000) return null;
        var stories = model.Walls.Select((wall) => Stories.StoryOf(wall.Story)).Concat((model.Floors ?? new List<FloorSpan>()).Select((span) => Stories.StoryOf(span.Story))).Append(0).Distinct();
        var floors = stories.ToDictionary((story) => story, (story) => OpenCells(model, story, minX, minZ, cols, rows));
        // The ground from the outer ring (outside the house); every other floor from the stairs, until nothing new opens.
        var ground = floors[0];
        var stack = new Stack<int>();
        for (var ix = 0; ix < cols; ix++)
        {
            foreach (var iz in new[] { 0, rows - 1 }) Seed(ground, stack, iz * cols + ix);
        }
        for (var iz = 0; iz < rows; iz++)
        {
            foreach (var ix in new[] { 0, cols - 1 }) Seed(ground, stack, iz * cols + ix);
        }
        Flood(ground, stack);
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var stair in model.Stairs)
            {
                if (!floors.TryGetValue(Stories.StoryOf(stair.Story), out var from) || !floors.TryGetValue(Stories.DestinationStory(stair), out var to)) continue;
                var (foot, land) = Stories.StairEnds(stair);
                grew |= Climb(from, foot, to, land) | Climb(to, land, from, foot);
            }
        }
        return floors;
    }

    /// <summary>Carry the flood over a stair: someone who can stand at one end of it can get to the other.</summary>
    static bool Climb(Map from, Vec2 start, Map to, Vec2 end)
    {
        if (!from.Near(start).Any((i) => from.Reached[i])) return false;
        var stack = new Stack<int>();
        foreach (var i in to.Near(end)) Seed(to, stack, i);
        if (stack.Count == 0) return false;
        Flood(to, stack);
        return true;
    }

    static void Flood(Map map, Stack<int> stack)
    {
        while (stack.Count > 0)
        {
            var i = stack.Pop();
            var ix = i % map.Cols;
            var iz = i / map.Cols;
            if (ix > 0) Seed(map, stack, i - 1);
            if (ix < map.Cols - 1) Seed(map, stack, i + 1);
            if (iz > 0) Seed(map, stack, i - map.Cols);
            if (iz < map.Rows - 1) Seed(map, stack, i + map.Cols);
        }
    }

    static Map OpenCells(HouseholdModel model, double story, double minX, double minZ, int cols, int rows)
    {
        var map = new Map { X0 = minX, Z0 = minZ, Cols = cols, Rows = rows, Open = new bool[cols * rows], Reached = new bool[cols * rows] };
        var walls = WallSpans(model, story);
        var pieces = model.Furniture.Where((p) => Stories.StoryOf(p.Story) == story && Occupy.Blocks(p)).ToList();
        var grow = PASSAGE - Occupy.PIECE_CLEARANCE;
        List<List<Vec2>>? floor = null;
        var holes = new List<List<Vec2>>();
        var baked = new List<Box>();
        if (story == 0)
        {
            // What the lane has standing here and the shell does not hold (the walk grid's own footprints).
            var ends = new[] { (minX, minZ), (minX + cols * CELL, minZ), (minX, minZ + rows * CELL), (minX + cols * CELL, minZ + rows * CELL) }
                .Select((p) => Geom.LocalToCity(model.CityAnchor, new Vec2(p.Item1, p.Item2))).ToList();
            baked = SimLayout.FootprintsIn(ends.Min((p) => p.X), ends.Min((p) => p.Z), ends.Max((p) => p.X), ends.Max((p) => p.Z), Taken(model)).ToList();
        }
        else
        {
            floor = Stories.WalkablePolygons(model, story);
            foreach (var stair in model.Stairs)
            {
                var from = Stories.StoryOf(stair.Story);
                var to = Stories.DestinationStory(stair);
                if (Math.Max(from, to) != story) continue;
                holes.Add(Stories.StairOpening(stair));
                // (Railed or not, nobody squeezes along the edge of the hole.)
                foreach (var rail in Stories.StairGuardRails(stair, to >= from)) walls.Add(new Span(rail.A, rail.B, 0.03));
            }
            if (HasAshLoft(model))
            {
                // (The Ash shell stands where Ash House does: its own metres are the lane's.)
                foreach (var solid in AshLoft.AshLoftSolids(model.Builtins).Where((solid) => solid.Story == story)) walls.Add(new Span(solid.A, solid.B, solid.Thickness / 2));
            }
        }
        // Rasterize each obstruction only over its bounding rectangle. The extra
        // cell on each edge leaves the original geometric test in charge of ties.
        Array.Fill(map.Open, true);
        void Block(double left, double top, double right, double bottom, Func<Vec2, bool> hits)
        {
            int Column(double x) => (int)Math.Clamp((x - minX) / CELL, 0, cols);
            int Row(double z) => (int)Math.Clamp((z - minZ) / CELL, 0, rows);
            int x0 = Math.Max(0, Column(left) - 1), x1 = Math.Min(cols, Column(right) + 2);
            int z0 = Math.Max(0, Row(top) - 1), z1 = Math.Min(rows, Row(bottom) + 2);
            for (int iz = z0; iz < z1; iz++)
                for (int ix = x0; ix < x1; ix++)
                {
                    int index = iz * cols + ix;
                    if (map.Open[index] && hits(new Vec2(minX + (ix + .5) * CELL, minZ + (iz + .5) * CELL)))
                        map.Open[index] = false;
                }
        }
        foreach (var wall in walls)
        {
            var r = wall.Half + PASSAGE;
            Block(Math.Min(wall.A.X, wall.B.X) - r, Math.Min(wall.A.Z, wall.B.Z) - r,
                Math.Max(wall.A.X, wall.B.X) + r, Math.Max(wall.A.Z, wall.B.Z) + r,
                p => Geom.DistToSegment(wall.A, wall.B, p) < r);
        }
        foreach (var piece in pieces)
        {
            var at = piece.Position;
            var w = piece.Footprint.Width / 2 + grow;
            var d = piece.Footprint.Depth / 2 + grow;
            var c = Math.Cos(-piece.Rotation);
            var s = Math.Sin(-piece.Rotation);
            var rx = w * Math.Abs(c) + d * Math.Abs(s);
            var rz = w * Math.Abs(s) + d * Math.Abs(c);
            Block(at.X - rx, at.Z - rz, at.X + rx, at.Z + rz, p =>
            {
                var dx = p.X - at.X;
                var dz = p.Z - at.Z;
                return Math.Abs(dx * c + dz * s) <= w && Math.Abs(-dx * s + dz * c) <= d;
            });
        }
        if (floor != null || baked.Count != 0)
            for (var iz = 0; iz < rows; iz++)
                for (var ix = 0; ix < cols; ix++)
                {
                    var index = iz * cols + ix;
                    if (!map.Open[index]) continue;
                    var p = new Vec2(minX + (ix + .5) * CELL, minZ + (iz + .5) * CELL);
                    if (floor != null)
                        map.Open[index] = floor.Any(polygon => Geom.PointInPolygon(p, polygon)) && !holes.Any(hole => Geom.PointInPolygon(p, hole));
                    else
                    {
                        var city = Geom.LocalToCity(model.CityAnchor, p);
                        foreach (var box in baked)
                            if (Math.Abs(city.X - box.X) < box.Sx / 2 + grow && Math.Abs(city.Z - box.Z) < box.Sz / 2 + grow)
                            {
                                map.Open[index] = false;
                                break;
                            }
                    }
                }
        return map;
    }

    static bool HasAshLoft(HouseholdModel model) => model.AdoptedStructureId == "ash-house" && model.Stairs.Any((stair) => stair.Id == AshLoft.ASH_STAIR.Id);

    static HashSet<string>? Taken(HouseholdModel model) => model.AdoptedStructureId != null && model.Builtins is { Count: > 0 } taken ? new HashSet<string>(taken) : null;

    /// <summary>The adopted house's own baked pieces the shell has not taken in: each one's floor and where it is used from, in the shell's metres.</summary>
    static IEnumerable<(string Id, double Story, Vec2 Use)> Baked(HouseholdModel model)
    {
        if (model.AdoptedStructureId == null || model.CityAnchor is not { X: 0, Z: 0, Yaw: 0 }) yield break;
        foreach (var prop in SimLayout.PROP_TEMPLATES)
        {
            if (prop.ChunkId != model.AdoptedStructureId || model.Builtins?.Contains(prop.Id) == true) continue;
            yield return (prop.Id, prop.Story ?? 0, new Vec2(prop.UseX, prop.UseZ));
        }
    }

    static void Seed(Map map, Stack<int> stack, int i)
    {
        if (!map.Open[i] || map.Reached[i]) return;
        map.Reached[i] = true;
        stack.Push(i);
    }

    /// <summary>Whether someone can stand at one of the piece's sides to use it.</summary>
    public static bool Usable(Map map, FurniturePiece piece)
    {
        var c = Math.Cos(piece.Rotation);
        var s = Math.Sin(piece.Rotation);
        var halfW = piece.Footprint.Width / 2 + USE_OUT;
        var halfD = piece.Footprint.Depth / 2 + USE_OUT;
        // Local x is (cos, -sin), local z (sin, cos).
        foreach (var (lx, lz) in new[] { (0.0, halfD), (0.0, -halfD), (halfW, 0.0), (-halfW, 0.0) })
        {
            foreach (var slide in new[] { 0.0, -0.2, 0.2 })
            {
                var ax = lx == 0 ? slide : lx;
                var az = lz == 0 ? slide : lz;
                var x = piece.Position.X + ax * c + az * s;
                var z = piece.Position.Z - ax * s + az * c;
                if (map.ReachedAt(x, z)) return true;
            }
        }
        return false;
    }

    /// <summary>Whether a piece is one people go to and use (not a rug, a picture, or a lamp).</summary>
    static bool Used(FurniturePiece piece) =>
        Occupy.Blocks(piece) && (piece.Kind != "prop" ||
            Hearth.Core.Sim.BuildLife.FixtureOfPiece(piece) is "sink" or "toilet" or "larder" or "tub" or "shower" ||
            Catalog.EntryOf(piece)?.Use is not (null or "lamp" or "plant" or "art" or "rug"));

    /// <summary>
    /// The refusal a change of the pieces earns, comparing the shell before and after on every floor: a room (more than a
    /// corner) cut off from the door, or a piece that could be used (one the house came with that the shell has not taken in
    /// too) no longer reachable. Null if fine.
    /// </summary>
    sealed class CachedEvery
    {
        public int Signature;
        public Dictionary<double, Map>? Floors;
    }

    static readonly ConditionalWeakTable<HouseholdModel, CachedEvery> EveryCache = new();

    static int ModelSignature(HouseholdModel m) =>
        HashCode.Combine(m.Walls.Count, m.Openings.Count, m.Stairs.Count, m.Furniture.Count, m.Floors?.Count ?? 0, m.Builtins?.Count ?? 0);

    /// <summary>Pre-populate the baseline walkability cache for a model off the UI frame.</summary>
    public static void WarmCache(HouseholdModel model) => EveryCached(model);

    static Dictionary<double, Map>? EveryCached(HouseholdModel model)
    {
        var sig = ModelSignature(model);
        if (EveryCache.TryGetValue(model, out var cached) && cached.Signature == sig) return cached.Floors;
        var built = Every(model);
        EveryCache.AddOrUpdate(model, new CachedEvery { Signature = sig, Floors = built });
        return built;
    }

    static bool InPiece(Vec2 p, FurniturePiece piece, double grow)
    {
        var dx = p.X - piece.Position.X;
        var dz = p.Z - piece.Position.Z;
        var c = Math.Cos(-piece.Rotation);
        var s = Math.Sin(-piece.Rotation);
        var lx = dx * c + dz * s;
        var lz = -dx * s + dz * c;
        return Math.Abs(lx) <= piece.Footprint.Width / 2 + grow && Math.Abs(lz) <= piece.Footprint.Depth / 2 + grow;
    }

    /// <summary>Incremental single-piece update on top of <paramref name="was"/>: stamps only the new piece's cells and re-floods.</summary>
    static Dictionary<double, Map> WithAddedPiece(HouseholdModel after, Dictionary<double, Map> was, FurniturePiece piece)
    {
        var targetStory = Stories.StoryOf(piece.Story);
        var floors = new Dictionary<double, Map>(was.Count);
        foreach (var (story, old) in was)
        {
            var open = new bool[old.Open.Length];
            Array.Copy(old.Open, open, open.Length);
            floors[story] = new Map { X0 = old.X0, Z0 = old.Z0, Cols = old.Cols, Rows = old.Rows, Open = open, Reached = new bool[old.Reached.Length] };
        }
        if (floors.TryGetValue(targetStory, out var map))
        {
            var grow = PASSAGE - Occupy.PIECE_CLEARANCE;
            var r = Math.Sqrt(piece.Footprint.Width * piece.Footprint.Width + piece.Footprint.Depth * piece.Footprint.Depth) * 0.5 + grow + CELL;
            var ix0 = Math.Max(0, (int)Math.Floor((piece.Position.X - r - map.X0) / CELL));
            var ix1 = Math.Min(map.Cols - 1, (int)Math.Ceiling((piece.Position.X + r - map.X0) / CELL));
            var iz0 = Math.Max(0, (int)Math.Floor((piece.Position.Z - r - map.Z0) / CELL));
            var iz1 = Math.Min(map.Rows - 1, (int)Math.Ceiling((piece.Position.Z + r - map.Z0) / CELL));
            for (var iz = iz0; iz <= iz1; iz++)
            {
                var pz = map.Z0 + (iz + 0.5) * CELL;
                var rowBase = iz * map.Cols;
                for (var ix = ix0; ix <= ix1; ix++)
                {
                    if (!map.Open[rowBase + ix]) continue;
                    var p = new Vec2(map.X0 + (ix + 0.5) * CELL, pz);
                    if (InPiece(p, piece, grow)) map.Open[rowBase + ix] = false;
                }
            }
        }
        var ground = floors[0];
        var stack = new Stack<int>();
        for (var ix = 0; ix < ground.Cols; ix++)
        {
            Seed(ground, stack, ix);
            Seed(ground, stack, (ground.Rows - 1) * ground.Cols + ix);
        }
        for (var iz = 0; iz < ground.Rows; iz++)
        {
            Seed(ground, stack, iz * ground.Cols);
            Seed(ground, stack, iz * ground.Cols + ground.Cols - 1);
        }
        Flood(ground, stack);
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var stair in after.Stairs)
            {
                if (!floors.TryGetValue(Stories.StoryOf(stair.Story), out var from) || !floors.TryGetValue(Stories.DestinationStory(stair), out var to)) continue;
                var (foot, land) = Stories.StairEnds(stair);
                grew |= Climb(from, foot, to, land) | Climb(to, land, from, foot);
            }
        }
        return floors;
    }

    public static BuildingIssue? Refusal(HouseholdModel before, HouseholdModel after, FurniturePiece piece)
    {
        if (!Occupy.Blocks(piece)) return null;
        var was = EveryCached(before);
        if (was == null) return null;
        var incremental = after.Furniture.Count == before.Furniture.Count + 1
            && after.Walls.Count == before.Walls.Count
            && after.Openings.Count == before.Openings.Count
            && after.Stairs.Count == before.Stairs.Count
            && (after.Floors?.Count ?? 0) == (before.Floors?.Count ?? 0);
        var now = incremental ? WithAddedPiece(after, was, piece) : Every(after);
        if (now == null) return null;
        if (now.Values.Sum((map) => map.Stranded()) - was.Values.Sum((map) => map.Stranded()) >= SIZEABLE)
            return new BuildingIssue("furniture-walls-off", $"{piece.Id} would wall off part of the house");
        foreach (var other in after.Furniture)
        {
            if (!Used(other) || !now.TryGetValue(Stories.StoryOf(other.Story), out var nowMap)) continue;
            // A new piece answers for its spot: if its sides could be reached before it stood there (a sealed test
            // box or a closed room could not), they must still be.
            var then = before.Furniture.FirstOrDefault((p) => p.Id == other.Id) ?? other;
            var reachedBefore = was.TryGetValue(Stories.StoryOf(then.Story), out var wasMap) && Usable(wasMap, then);
            if (reachedBefore && !Usable(nowMap, other))
                return new BuildingIssue("furniture-blocks-use", other.Id == piece.Id ? $"Nobody could get to {piece.Id}" : $"{piece.Id} blocks the way to {other.Id}");
        }
        foreach (var (id, story, use) in Baked(after))
        {
            if (!was.TryGetValue(story, out var wasMap) || !now.TryGetValue(story, out var nowMap)) continue;
            if (wasMap.Near(use).Any((i) => wasMap.Reached[i]) && !nowMap.Near(use).Any((i) => nowMap.Reached[i]))
                return new BuildingIssue("furniture-blocks-use", $"{piece.Id} blocks the way to {id}");
        }
        return null;
    }
}
