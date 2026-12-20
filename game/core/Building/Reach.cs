using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>
/// Where a person can still get to on the ground floor of a house, for build mode's refusals: a 0.2 m grid
/// over the walls' box (and a metre round it), a cell open when a body of <see cref="PASSAGE"/> fits there
/// clear of every wall (doorways, whether gaps between walls or door openings, stay open) and of every piece
/// that stands in the way (<see cref="Occupy.Blocks"/>, shrunk as the walk field shrinks it). Flooded from
/// outside. A piece is in use reach when one of its four sides has an open, reached cell just off it.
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

        /// <summary>Open floor inside the house that nobody can get to from outside.</summary>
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

    /// <summary>The ground floor's reach, or null for a shell with no walls there.</summary>
    public static Map? Of(HouseholdModel model, double story = 0)
    {
        var walls = WallSpans(model, story);
        if (walls.Count == 0) return null;
        var minX = walls.Min((w) => Math.Min(w.A.X, w.B.X)) - 1;
        var maxX = walls.Max((w) => Math.Max(w.A.X, w.B.X)) + 1;
        var minZ = walls.Min((w) => Math.Min(w.A.Z, w.B.Z)) - 1;
        var maxZ = walls.Max((w) => Math.Max(w.A.Z, w.B.Z)) + 1;
        var map = new Map { X0 = minX, Z0 = minZ, Cols = (int)Math.Ceiling((maxX - minX) / CELL), Rows = (int)Math.Ceiling((maxZ - minZ) / CELL) };
        if (map.Cols * map.Rows > 200_000) return null;
        map.Open = new bool[map.Cols * map.Rows];
        map.Reached = new bool[map.Open.Length];
        var pieces = model.Furniture.Where((p) => Stories.StoryOf(p.Story) == story && Occupy.Blocks(p)).ToList();
        var grow = PASSAGE - Occupy.PIECE_CLEARANCE;
        for (var iz = 0; iz < map.Rows; iz++)
        {
            for (var ix = 0; ix < map.Cols; ix++)
            {
                var p = new Vec2(minX + (ix + 0.5) * CELL, minZ + (iz + 0.5) * CELL);
                var open = true;
                foreach (var w in walls)
                {
                    if (Geom.DistToSegment(w.A, w.B, p) < w.Half + PASSAGE) { open = false; break; }
                }
                if (open)
                {
                    foreach (var piece in pieces)
                    {
                        if (InPiece(p, piece, grow)) { open = false; break; }
                    }
                }
                map.Open[iz * map.Cols + ix] = open;
            }
        }
        // Flood from the outer ring (outside the house).
        var stack = new Stack<int>();
        for (var ix = 0; ix < map.Cols; ix++)
        {
            foreach (var iz in new[] { 0, map.Rows - 1 }) Seed(map, stack, iz * map.Cols + ix);
        }
        for (var iz = 0; iz < map.Rows; iz++)
        {
            foreach (var ix in new[] { 0, map.Cols - 1 }) Seed(map, stack, iz * map.Cols + ix);
        }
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
        return map;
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
        Occupy.Blocks(piece) && !(piece.Kind == "prop" && Catalog.EntryOf(piece)?.Use is null or "lamp" or "plant" or "art" or "rug");

    /// <summary>
    /// The refusal a change of the ground floor's pieces earns, comparing the shell before and after: a room
    /// (more than a corner) cut off from the door, or a piece that could be used no longer reachable. Null if fine.
    /// </summary>
    public static BuildingIssue? Refusal(HouseholdModel before, HouseholdModel after, FurniturePiece piece)
    {
        if (Stories.StoryOf(piece.Story) != 0 || !Occupy.Blocks(piece)) return null;
        var was = Of(before);
        var now = Of(after);
        if (was == null || now == null) return null;
        if (now.Stranded() - was.Stranded() >= SIZEABLE) return new BuildingIssue("furniture-walls-off", $"{piece.Id} would wall off part of the house");
        foreach (var other in after.Furniture)
        {
            if (Stories.StoryOf(other.Story) != 0 || !Used(other)) continue;
            var then = before.Furniture.FirstOrDefault((p) => p.Id == other.Id);
            // A new piece answers for its spot: if its sides could be reached before it stood there (a sealed test
            // box or a closed room could not), they must still be.
            var reachedBefore = Usable(was, then ?? other);
            if (reachedBefore && !Usable(now, other))
                return new BuildingIssue("furniture-blocks-use", other.Id == piece.Id ? $"Nobody could get to {piece.Id}" : $"{piece.Id} blocks the way to {other.Id}");
        }
        return null;
    }
}
