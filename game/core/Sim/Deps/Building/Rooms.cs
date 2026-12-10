using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Sim.Deps.Js;

namespace Hearth.Core.Sim.Deps.Building;

public sealed record Room
{
    /// <summary>
    /// Stable across edits elsewhere in the house: it is made from the ids of the walls that bound
    /// the room, so a room keeps its floor finish and its roof when another room is added or removed.
    /// </summary>
    public string Id { get; init; } = "";
    /// <summary>
    /// The id this room had before ids were stable (`room-0`, `room-1-2`: its place in centroid
    /// order). Only for reading saves written then; see `MigrateRoomIds`.
    /// </summary>
    public string? LegacyId { get; init; }
    public List<Vec2> Polygon { get; init; } = new();
    public double Area { get; init; }
    public double Story { get; init; }
}

/// <summary>rooms.ts</summary>
public static class Rooms
{
    private sealed class HalfEdge
    {
        public int From;
        public int To;
        public double Angle;
        public int Twin;
        /// <summary>Id of the model wall this piece was cut from.</summary>
        public string Source = "";
    }

    /// <summary>A piece of wall after splitting, with the id of the model wall it came from.</summary>
    private sealed record Piece(string Id, Vec2 A, Vec2 B, string? Source);

    private static Piece PieceOf(WallSegment wall) => new(wall.Id, wall.A, wall.B, null);

    private static List<Piece> Planarize(IReadOnlyList<Piece> walls)
    {
        var points = new List<Vec2>();
        foreach (var wall in walls)
        {
            points.Add(wall.A);
            points.Add(wall.B);
        }
        var split = new List<Piece>();
        foreach (var wall in walls)
        {
            var cuts = new List<(double T, Vec2 P)> { (0, wall.A), (1, wall.B) };
            foreach (var point in points)
            {
                var t = Geom.ProjectT(wall.A, wall.B, point);
                if (t <= 0.002 || t >= 0.998) continue;
                if (Geom.DistToSegment(wall.A, wall.B, point) > 0.03) continue;
                cuts.Add((t, Geom.Lerp(wall.A, wall.B, t)));
            }
            JsMath.StableSort(cuts, (left, right) => left.T - right.T);
            var kept = new List<(double T, Vec2 P)>();
            foreach (var cut in cuts)
            {
                if (kept.Count == 0 || cut.T - kept[^1].T > 0.002) kept.Add(cut);
            }
            for (var i = 0; i < kept.Count - 1; i += 1)
            {
                var from = kept[i];
                var to = kept[i + 1];
                if (Geom.Dist(from.P, to.P) <= 0.02) continue;
                split.Add(new Piece($"{wall.Id}~{i}", from.P, to.P, wall.Source ?? wall.Id));
            }
        }
        return split;
    }

    /// <summary>The widest gap in a run of wall that still reads as a doorway (not an open side).</summary>
    private const double DOORWAY_MAX = 2.4;

    /// <summary>True when some wall lies along the segment a-b and covers part of it.</summary>
    private static bool Filled(IReadOnlyList<WallSegment> walls, Vec2 a, Vec2 b)
    {
        var length = Geom.Dist(a, b);
        if (length < 1e-6) return true;
        var ux = (b.X - a.X) / length;
        var uz = (b.Z - a.Z) / length;
        foreach (var wall in walls)
        {
            double Off(Vec2 p) => Math.Abs((p.X - a.X) * uz - (p.Z - a.Z) * ux);
            if (Off(wall.A) > 0.03 || Off(wall.B) > 0.03) continue;
            var ta = (wall.A.X - a.X) * ux + (wall.A.Z - a.Z) * uz;
            var tb = (wall.B.X - a.X) * ux + (wall.B.Z - a.Z) * uz;
            var overlap = Math.Min(length, Math.Max(ta, tb)) - Math.Max(0, Math.Min(ta, tb));
            if (overlap > 0.05) return true;
        }
        return false;
    }

    /// <summary>
    /// Which walls stand in one connected run (ends meeting, or an end on another wall), and whether
    /// each run already closes a room by itself (a connected planar graph with a cycle has a face).
    /// </summary>
    private static Func<string, string, bool> WallGraphs(IReadOnlyList<WallSegment> walls)
    {
        var parent = new Dictionary<string, string>(StringComparer.Ordinal);
        string Find(string id)
        {
            var root = id;
            while (parent.TryGetValue(root, out var up) ? up != root : false) root = parent[root];
            var cursor = id;
            while (cursor != root)
            {
                var up = parent.TryGetValue(cursor, out var found) ? found : root;
                parent[cursor] = root;
                cursor = up;
            }
            return root;
        }
        foreach (var wall in walls) parent[wall.Id] = wall.Id;
        static bool Touches(WallSegment wall, Vec2 point) => Geom.DistToSegment(wall.A, wall.B, point) <= 0.03;
        for (var i = 0; i < walls.Count; i += 1)
        {
            var left = walls[i];
            for (var j = i + 1; j < walls.Count; j += 1)
            {
                var right = walls[j];
                if (Touches(left, right.A) || Touches(left, right.B) || Touches(right, left.A) || Touches(right, left.B))
                {
                    parent[Find(left.Id)] = Find(right.Id);
                }
            }
        }
        // Cycle test per run on the split graph: a run with at least as many pieces as corners is closed.
        var pieces = Planarize(walls.Select(PieceOf).ToList());
        var corners = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var edges = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var piece in pieces)
        {
            var root = Find(piece.Source ?? piece.Id);
            if (!corners.TryGetValue(root, out var set)) corners[root] = set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var point in new[] { piece.A, piece.B }) set.Add(VertexKey(point));
            edges[root] = (edges.TryGetValue(root, out var count) ? count : 0) + 1;
        }
        bool Closed(string root) =>
            (edges.TryGetValue(root, out var count) ? count : 0) >= (corners.TryGetValue(root, out var set) ? set.Count : double.PositiveInfinity);
        return (left, right) =>
        {
            var a = Find(left);
            var b = Find(right);
            // A doorway joins two ends of one run. Two runs that each close a room already are two
            // buildings, and the gap between them is not a doorway.
            return a == b || !Closed(a) || !Closed(b);
        };
    }

    private static string VertexKey(Vec2 point) =>
        $"{JsMath.Str(JsMath.Round(point.X * 1000))}:{JsMath.Str(JsMath.Round(point.Z * 1000))}";

    /// <summary>Short, fixed hash of a string (FNV-1a), for ids.</summary>
    private static string HashId(string text)
    {
        uint hash = 0x811c9dc5;
        foreach (var unit in text)
        {
            hash ^= unit;
            hash = unchecked(hash * 0x01000193);
        }
        return hash.ToString("x8");
    }

    /// <summary>
    /// Doorways left as gaps in a wall line (two full-height walls end to end on one line, a
    /// doorway's width apart, as an adopted house's walls stand either side of each door and arch)
    /// still bound the rooms either side of them: the span across the gap closes the room without
    /// being a wall of its own.
    /// </summary>
    private static List<Piece> DoorwaySpans(IReadOnlyList<WallSegment> walls)
    {
        var tall = walls.Where((wall) => wall.Height >= 1.8).ToList();
        Func<string, string, bool>? mayJoin = null;
        var ends = new List<(WallSegment Wall, Vec2 At, Vec2 Out)>();
        foreach (var wall in tall)
        {
            var length = Geom.Dist(wall.A, wall.B);
            if (length < 0.05) continue;
            var ux = (wall.B.X - wall.A.X) / length;
            var uz = (wall.B.Z - wall.A.Z) / length;
            ends.Add((wall, wall.A, new Vec2(-ux, -uz)));
            ends.Add((wall, wall.B, new Vec2(ux, uz)));
        }
        var spans = new List<Piece>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var end in ends)
        {
            (Vec2 At, double Gap, string Id)? best = null;
            foreach (var other in ends)
            {
                if (ReferenceEquals(other.Wall, end.Wall)) continue;
                // Facing each other across the gap, on the same line.
                if (end.Out.X * other.Out.X + end.Out.Z * other.Out.Z > -0.999) continue;
                var dx = other.At.X - end.At.X;
                var dz = other.At.Z - end.At.Z;
                var gap = dx * end.Out.X + dz * end.Out.Z;
                if (gap < 0.5 || gap > DOORWAY_MAX) continue;
                if (Math.Abs(dx * end.Out.Z - dz * end.Out.X) > 0.03) continue;
                mayJoin ??= WallGraphs(walls);
                if (!mayJoin(end.Wall.Id, other.Wall.Id)) continue;
                if (best == null || gap < best.Value.Gap) best = (other.At, gap, other.Wall.Id);
            }
            if (best is not { } found) continue;
            // A gap another wall already fills (a run split into pieces) is not a doorway.
            if (Filled(walls, end.At, found.At)) continue;
            var key = string.Join("|", JsMath.SortStrings(new[] { end.Wall.Id, found.Id }));
            if (!seen.Add(key)) continue;
            spans.Add(new Piece($"{end.Wall.Id}~door", end.At, found.At, end.Wall.Id));
        }
        return spans;
    }

    /// <summary>
    /// Closed faces of the freeform wall graph. Interior rooms are the
    /// counter-clockwise cycles. The unbounded exterior is discarded.
    /// A wall that ends on another wall splits that wall, so T-junctions count.
    /// </summary>
    public static List<Room> DeriveRooms(HouseholdModel model, double story = 0)
    {
        var walls = model.Walls.Where((wall) => (wall.Story ?? 0) == story).ToList();
        var pieces = Planarize(walls.Select(PieceOf).Concat(DoorwaySpans(walls)).ToList());
        var vertices = new List<Vec2>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        int Vid(Vec2 point)
        {
            var key = VertexKey(point);
            if (index.TryGetValue(key, out var found)) return found;
            var id = vertices.Count;
            vertices.Add(point);
            index[key] = id;
            return id;
        }

        var halves = new List<HalfEdge>();
        foreach (var wall in pieces)
        {
            var a = Vid(wall.A);
            var b = Vid(wall.B);
            if (a == b) continue;
            var av = vertices[a];
            var bv = vertices[b];
            var forward = halves.Count;
            var source = wall.Source ?? wall.Id;
            halves.Add(new HalfEdge { From = a, To = b, Angle = Math.Atan2(bv.X - av.X, bv.Z - av.Z), Twin = forward + 1, Source = source });
            halves.Add(new HalfEdge { From = b, To = a, Angle = Math.Atan2(av.X - bv.X, av.Z - bv.Z), Twin = forward, Source = source });
        }

        var outgoing = vertices.Select((_) => new List<int>()).ToList();
        for (var edge = 0; edge < halves.Count; edge += 1) outgoing[halves[edge].From].Add(edge);
        foreach (var list in outgoing) JsMath.StableSort(list, (i, j) => halves[i].Angle - halves[j].Angle);

        int? NextOf(int edge)
        {
            var half = halves[edge];
            var options = outgoing[half.To];
            if (options.Count == 0) return null;
            var twinAt = options.IndexOf(half.Twin);
            if (twinAt < 0) return null;
            return options[(twinAt + 1) % options.Count];
        }

        var used = new bool[halves.Count];
        var rooms = new List<(Room Room, string Key)>();
        for (var start = 0; start < halves.Count; start += 1)
        {
            if (used[start]) continue;
            var cycle = new List<int>();
            var cursor = start;
            var closed = false;
            for (var guard = 0; guard < halves.Count + 2; guard += 1)
            {
                if (used[cursor]) break;
                used[cursor] = true;
                cycle.Add(cursor);
                var next = NextOf(cursor);
                if (next == null) break;
                if (next == start)
                {
                    closed = true;
                    break;
                }
                cursor = next.Value;
            }
            if (!closed || cycle.Count < 3) continue;
            var polygon = new List<Vec2>();
            foreach (var edge in cycle)
            {
                var point = vertices[halves[edge].From];
                if (polygon.Count > 0 && Geom.Dist(polygon[^1], point) < 1e-6) continue;
                polygon.Add(new Vec2(point.X, point.Z));
            }
            var area = Geom.PolygonArea(polygon);
            if (area <= 0.4) continue;
            // The walls on the room's boundary. A wall poking into the room from one side has both of its
            // halves in this cycle and does not count, so it does not change the room's id.
            var inCycle = new HashSet<int>(cycle);
            var bounding = new List<string>();
            foreach (var edge in cycle)
            {
                var half = halves[edge];
                if (!inCycle.Contains(half.Twin) && !bounding.Contains(half.Source)) bounding.Add(half.Source);
            }
            var key = string.Join("|", JsMath.SortStrings(bounding));
            rooms.Add((new Room { Id = "", Polygon = polygon, Area = area, Story = story }, key));
        }

        JsMath.StableSort(rooms, (a, b) =>
        {
            var dz = Geom.Centroid(a.Room.Polygon).Z - Geom.Centroid(b.Room.Polygon).Z;
            return dz != 0 && !double.IsNaN(dz) ? dz : Geom.Centroid(a.Room.Polygon).X - Geom.Centroid(b.Room.Polygon).X;
        });
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<Room>();
        for (var roomIndex = 0; roomIndex < rooms.Count; roomIndex += 1)
        {
            var (room, key) = rooms[roomIndex];
            var s = JsMath.Str(story);
            var @base = story == 0 ? $"room-h{HashId(key)}" : $"room-{s}-h{HashId($"{s}|{key}")}";
            var id = @base;
            for (var n = 2; taken.Contains(id); n += 1) id = $"{@base}-{n}";
            taken.Add(id);
            result.Add(room with
            {
                Id = id,
                LegacyId = story == 0 ? $"room-{roomIndex}" : $"room-{s}-{roomIndex}",
            });
        }
        return result;
    }

    private static readonly Regex LEGACY_ROOM_ID = new("^room-\\d+(-\\d+)?$", RegexOptions.CultureInvariant);

    private static bool IsLegacy(string id) => LEGACY_ROOM_ID.IsMatch(id);

    /// <summary>
    /// Saves written before room ids were stable key floor finishes and auto roofs by a room's place in
    /// centroid order (`room-0`). Move each to the room that held that place, as the save left it.
    /// Changes `model` in place; true when anything moved. Call it before the first edit after a load.
    /// </summary>
    public static bool MigrateRoomIds(HouseholdModel model)
    {
        var finishes = model.FloorFinishes ?? new OrderedMap<string>();
        var legacyFinish = finishes.Keys.Any(IsLegacy);
        var legacyRoof = (model.Roofs ?? new List<RoofSpan>()).Any((roof) => roof.RoomId != null && IsLegacy(roof.RoomId));
        if (!legacyFinish && !legacyRoof) return false;
        var byLegacy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var story in StoriesOf(model))
        {
            foreach (var room in DeriveRooms(model, story))
            {
                if (room.LegacyId != null) byLegacy[room.LegacyId] = room.Id;
            }
        }
        var moved = false;
        foreach (var key in finishes.Keys.ToList())
        {
            if (!IsLegacy(key)) continue;
            byLegacy.TryGetValue(key, out var stable);
            var finish = finishes.Get(key);
            finishes.Remove(key);
            moved = true;
            if (stable != null && finish != null && !finishes.ContainsKey(stable)) finishes[stable] = finish;
        }
        foreach (var roof in model.Roofs ?? new List<RoofSpan>())
        {
            if (roof.RoomId == null || !IsLegacy(roof.RoomId)) continue;
            if (!byLegacy.TryGetValue(roof.RoomId, out var stable)) continue;
            roof.RoomId = stable;
            moved = true;
        }
        return moved;
    }

    /// <summary>A room's floor finish, read under its stable id, or under its old id in an unmigrated save.</summary>
    public static string? RoomFinish(HouseholdModel model, Room room) =>
        model.FloorFinishes.Get(room.Id) ?? (room.LegacyId != null ? model.FloorFinishes.Get(room.LegacyId) : null);

    /// <summary>Every story that has walls, ground included when the shell is empty.</summary>
    public static List<double> StoriesOf(HouseholdModel model)
    {
        var stories = new List<double> { 0 };
        foreach (var wall in model.Walls)
        {
            var story = wall.Story ?? 0;
            if (!stories.Contains(story)) stories.Add(story);
        }
        JsMath.StableSort(stories, (a, b) => a - b);
        return stories;
    }

    public static Room? RoomById(HouseholdModel model, string roomId)
    {
        foreach (var story in StoriesOf(model))
        {
            var rooms = DeriveRooms(model, story);
            var found = rooms.FirstOrDefault((room) => room.Id == roomId) ?? rooms.FirstOrDefault((room) => room.LegacyId == roomId);
            if (found != null) return found;
        }
        return null;
    }
}
