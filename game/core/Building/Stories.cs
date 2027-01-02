using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

/// <summary>stories.ts</summary>
public static class Stories
{
    public const double STORY_HEIGHT = 2.4;

    /// <summary>Top of the finished ground floor inside a closed house. Ash House is this height.</summary>
    public const double FINISHED_FLOOR = 0.34;

    /// <summary>The lot outside a floor. People stand on this when they are not on a slab.</summary>
    public const double EXTERIOR_GROUND = 0;

    /// <summary>Structure between the top of one story's walls and the finished floor of the next.</summary>
    public const double SLAB_THICKNESS = 0.18;

    /// <summary>
    /// Top of the ground walls the first upper slab bears on.
    /// 2.70 m of wall plus the 0.18 m slab is the upper slab top, 2.88 m.
    /// </summary>
    public const double GROUND_WALL_TOP = 2.7;

    /// <summary>Finished surface of the first upper floor.</summary>
    public const double UPPER_SLAB_TOP = GROUND_WALL_TOP + SLAB_THICKNESS;

    /// <summary>Ground is story 0. Story 2 is the third story a player can add.</summary>
    public const double MAX_STORY = 2;

    public static double StoryOf(double? value) => value ?? 0;

    /// <summary>
    /// Top of the full-height walls on a story. Fences and rails stay out of it.
    /// Include the measured lift of the adopted exterior, including copies above it.
    /// A taller decorative run still does not lift the floor.
    /// </summary>
    public static double StoryWallHeight(HouseholdModel model, double story)
    {
        double top = 0;
        var exteriorTop = GROUND_WALL_TOP + LaneOpenings.Lift(model.AdoptedStructureId ?? "");
        foreach (var wall in model.Walls)
        {
            if (StoryOf(wall.Story) != story || wall.Height < 2 || wall.Height > (wall.Exterior == null ? GROUND_WALL_TOP : exteriorTop)) continue;
            top = Math.Max(top, wall.Height);
        }
        return top > 0 ? top : STORY_HEIGHT;
    }

    public static double GroundWallTop(HouseholdModel model) => StoryWallHeight(model, 0);

    /// <summary>
    /// Finished floor a person stands on.
    /// Story 0 is the closed-house floor. Each story above sits on a slab that
    /// bears on the walls below, so the next finished floor is that slab's top.
    /// </summary>
    public static double FinishedFloorY(double story, double groundTop = STORY_HEIGHT)
    {
        if (story <= 0) return FINISHED_FLOOR + story * STORY_HEIGHT;
        var y = groundTop + SLAB_THICKNESS;
        for (double level = 1; level < story; level += 1) y += STORY_HEIGHT + SLAB_THICKNESS;
        return y;
    }

    /// <summary>World height where a story's walls begin. Upper walls stand on the slab.</summary>
    public static double StoryBaseY(double story, double groundTop = STORY_HEIGHT)
    {
        if (story <= 0) return story * STORY_HEIGHT;
        return FinishedFloorY(story, groundTop);
    }

    public static double FlightRise(double from, double to, double groundTop = STORY_HEIGHT) =>
        Math.Abs(FinishedFloorY(to, groundTop) - FinishedFloorY(from, groundTop));

    /// <summary>Whole steps whose risers stay near 18 cm, so a foot can rest on each tread.</summary>
    public static double FlightSteps(double rise) => Math.Min(16, Math.Max(8, JsMath.Round(rise / 0.18)));

    /// <summary>Rectangle of a straight run, in the same plane as the stair's position.</summary>
    public static List<Vec2> StairOpening(StairRun stair, double margin = 0.02)
    {
        var hx = stair.Run / 2 + margin;
        var hz = stair.Width / 2 + margin;
        var yaw = stair.Rotation;
        var c = Math.Cos(yaw);
        var s = Math.Sin(yaw);
        var corners = new[] { new Vec2(-hx, -hz), new Vec2(hx, -hz), new Vec2(hx, hz), new Vec2(-hx, hz) };
        return corners
            .Select((point) => new Vec2(stair.Position.X + point.X * c + point.Z * s, stair.Position.Z - point.X * s + point.Z * c))
            .ToList();
    }

    /// <summary>
    /// Height of the surface a moved piece rests on, above the shell origin.
    /// The ground story is the closed-house finished floor. A story above that is
    /// the finished floor on its slab, where people stand.
    /// </summary>
    public static double FloorRest(double story = 0, double groundTop = STORY_HEIGHT) => FinishedFloorY(story, groundTop);

    public static double DestinationStory(StairRun stair) => StoryOf(stair.Story) + (stair.Direction == "down" ? -1 : 1);

    /// <summary>
    /// Finished floor a player-built slab uses.
    /// Story 0 is the interior floor (0.34). Story 1 is the upper slab (2.88).
    /// Each story after that sits one wall and one slab higher.
    /// </summary>
    public static double CanonicalFloorY(double story)
    {
        if (story <= 0) return FINISHED_FLOOR + story * STORY_HEIGHT;
        return FinishedFloorY(story, GROUND_WALL_TOP);
    }

    /// <summary>Height a person stands on for this story: a placed floor wins, otherwise the walls.</summary>
    public static double StorySurfaceY(HouseholdModel model, double story)
    {
        if ((model.Floors ?? new List<FloorSpan>()).Any((floor) => StoryOf(floor.Story) == story)) return CanonicalFloorY(story);
        return FinishedFloorY(story, GroundWallTop(model));
    }

    /// <summary>Opposite corners become a rectangle, wound on the ground plane.</summary>
    public static List<Vec2> FloorPolygon(Vec2 a, Vec2 b)
    {
        var minX = Math.Min(a.X, b.X);
        var maxX = Math.Max(a.X, b.X);
        var minZ = Math.Min(a.Z, b.Z);
        var maxZ = Math.Max(a.Z, b.Z);
        return new List<Vec2> { new(minX, minZ), new(maxX, minZ), new(maxX, maxZ), new(minX, maxZ) };
    }

    public static List<Vec2> FloorPolygon(FloorSpan span) => FloorPolygon(span.A, span.B);

    /// <summary>Closed rooms and player-placed floors a person can stand on at this story.</summary>
    public static List<List<Vec2>> WalkablePolygons(HouseholdModel model, double story)
    {
        var placed = (model.Floors ?? new List<FloorSpan>()).Where((floor) => StoryOf(floor.Story) == story).Select(FloorPolygon);
        var rooms = Rooms.DeriveRooms(model, story).Select((room) => room.Polygon);
        return placed.Concat(rooms).ToList();
    }

    public static bool OnWalkableFloor(HouseholdModel model, double story, Vec2 point) =>
        WalkablePolygons(model, story).Any((polygon) => Geom.PointInPolygon(point, polygon));

    /// <summary>Foot and landing in household-local meters. Local +X climbs, so the foot is the low end.</summary>
    public static (Vec2 Foot, Vec2 Land) StairEnds(StairRun stair)
    {
        var reach = stair.Run / 2 + 0.45;
        var yaw = stair.Rotation;
        Vec2 At(double along) => new(stair.Position.X + along * Math.Cos(yaw), stair.Position.Z - along * Math.Sin(yaw));
        return (At(-reach), At(reach));
    }

    /// <summary>
    /// Rails around a stair hole on the upper floor. The end the flight arrives
    /// through stays open so a person can step off onto that floor.
    /// </summary>
    public static List<(Vec2 A, Vec2 B)> StairGuardRails(StairRun stair, bool openHigh)
    {
        var hx = stair.Run / 2 + 0.08;
        var hz = stair.Width / 2 + 0.08;
        var c = Math.Cos(stair.Rotation);
        var s = Math.Sin(stair.Rotation);
        Vec2 At(double x, double z) => new(stair.Position.X + x * c + z * s, stair.Position.Z - x * s + z * c);
        var edges = new List<(Vec2 A, Vec2 B)>
        {
            (At(-hx, -hz), At(hx, -hz)),
            (At(-hx, hz), At(hx, hz)),
        };
        if (openHigh) edges.Add((At(-hx, -hz), At(-hx, hz)));
        else edges.Add((At(hx, -hz), At(hx, hz)));
        return edges;
    }

    private static (double MinX, double MaxX, double MinZ, double MaxZ) Bounds(IReadOnlyList<Vec2> polygon)
    {
        var minX = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var minZ = double.PositiveInfinity;
        var maxZ = double.NegativeInfinity;
        foreach (var point in polygon)
        {
            minX = Math.Min(minX, point.X);
            maxX = Math.Max(maxX, point.X);
            minZ = Math.Min(minZ, point.Z);
            maxZ = Math.Max(maxZ, point.Z);
        }
        return (minX, maxX, minZ, maxZ);
    }

    private static bool RoofCovers(RoofSpan roof, Vec2 point)
    {
        var dx = roof.B.X - roof.A.X;
        var dz = roof.B.Z - roof.A.Z;
        var len2 = dx * dx + dz * dz;
        if (len2 == 0 || double.IsNaN(len2)) len2 = 1;
        var t = ((point.X - roof.A.X) * dx + (point.Z - roof.A.Z) * dz) / len2;
        if (t < -0.05 || t > 1.05) return false;
        var px = roof.A.X + dx * Math.Max(0, Math.Min(1, t));
        var pz = roof.A.Z + dz * Math.Max(0, Math.Min(1, t));
        return JsMath.Hypot(point.X - px, point.Z - pz) <= roof.Depth / 2 + 0.2;
    }

    private static double EaveFor(HouseholdModel model, double story, double foundation)
    {
        if (story <= 0) return Math.Min(14, Math.Max(0.8, STORY_HEIGHT + foundation));
        var meet = FinishedFloorY(story, GroundWallTop(model)) + StoryWallHeight(model, story) + foundation;
        return Math.Min(14, Math.Max(0.8, meet));
    }

    private static RoofSpan RoofOver(HouseholdModel model, Room room, (double MinX, double MaxX, double MinZ, double MaxZ) box, double foundation)
    {
        var width = Math.Max(1.2, box.MaxX - box.MinX);
        var depth = Math.Max(1.2, box.MaxZ - box.MinZ);
        var alongX = width >= depth;
        var midX = (box.MinX + box.MaxX) / 2;
        var midZ = (box.MinZ + box.MaxZ) / 2;
        var eave = EaveFor(model, room.Story, foundation);
        return new RoofSpan
        {
            Id = $"roof-{room.Id}",
            A = alongX ? new Vec2(box.MinX, midZ) : new Vec2(midX, box.MinZ),
            B = alongX ? new Vec2(box.MaxX, midZ) : new Vec2(midX, box.MaxZ),
            Depth = Math.Max(2, Math.Min(16, alongX ? depth : width)),
            Rise = 1.2,
            Eave = eave,
            Covering = "shingle",
            Form = "gable",
            Story = room.Story,
            RoomId = room.Id,
        };
    }

    private static bool WallBoundsRoom(WallSegment wall, Room room)
    {
        bool Near(Vec2 point) =>
            room.Polygon.Select((corner, index) => (corner, index)).Any((item) =>
            {
                var next = room.Polygon[(item.index + 1) % room.Polygon.Count];
                return Geom.DistToSegment(item.corner, next, point) < 0.45;
            });
        return Near(wall.A) && Near(wall.B);
    }

    /// <summary>
    /// Every closed room has a roof or a floor over it. A new story takes the generated roof off the rooms under it and gets one that looks
    /// the same; what it leaves uncovered (a wing beside it, the rest of a longer room) keeps a roof or gets its own.
    /// </summary>
    public static HouseholdModel CoverClosedRooms(HouseholdModel model)
    {
        var cursor = Model.CloneModel(model);
        cursor.Roofs ??= new List<RoofSpan>();
        var present = Rooms.StoriesOf(cursor).Where((story) => cursor.Walls.Any((wall) => StoryOf(wall.Story) == story)).ToList();
        var top = present.Count > 0 ? JsMath.Max(present) : 0;
        var foundation = cursor.Foundation?.Height ?? 0;
        var rooms = present.Append(top).Distinct().ToDictionary((story) => story, (story) => Rooms.DeriveRooms(cursor, story));
        List<Room> Above(double story) => rooms.Where((one) => one.Key > story).SelectMany((one) => one.Value).ToList();

        bool Misfit(RoofSpan roof)
        {
            var story = StoryOf(roof.Story);
            if (rooms.GetValueOrDefault(story)?.FirstOrDefault((one) => one.Id == roof.RoomId) is not { } room) return false;
            return Area(RoofBox(roof)) < Area(Bounds(room.Polygon)) * 0.95 &&
                !Uncovered(room, Above(story)).Any((part) => Math.Abs(Area(RoofBox(RoofOver(cursor, room, part.Box, foundation))) - Area(RoofBox(roof))) < 0.05);
        }

        // A generated roof stays while nothing stands on it. One that a higher story stands in, or whose own story is gone, comes off,
        // and so does one laid over the rest of a room beside a story that has changed since.
        var taken = cursor.Roofs.Where((roof) => roof.RoomId != null && (StoryOf(roof.Story) > top ||
            Above(StoryOf(roof.Story)).Any((room) => Meet(RoofBox(roof), Bounds(room.Polygon))) || Misfit(roof))).ToList();
        cursor.Roofs = cursor.Roofs.Where((roof) => !taken.Contains(roof)).ToList();
        foreach (var roof in cursor.Roofs)
        {
            if (roof.RoomId == null) continue;
            JsJson.AddKey(roof, "story");
            roof.Story = StoryOf(roof.Story);
            roof.Eave = EaveFor(cursor, roof.Story.Value, foundation);
        }
        foreach (var (story, list) in rooms.OrderByDescending((one) => one.Key))
        {
            var above = Above(story);
            foreach (var room in list)
            {
                foreach (var part in Uncovered(room, above))
                {
                    var middle = part.Whole ? Geom.Centroid(room.Polygon) : new Vec2((part.Box.MinX + part.Box.MaxX) / 2, (part.Box.MinZ + part.Box.MaxZ) / 2);
                    // (A roof laid by hand counts wherever the player laid it.)
                    if (cursor.Roofs.Any((roof) => (StoryOf(roof.Story) == story || story < top && roof.RoomId == null && StoryOf(roof.Story) > story) && RoofCovers(roof, middle))) continue;
                    var span = RoofOver(cursor, room, part.Box, foundation);
                    // It goes on as the roof it had looked.
                    if (taken.FirstOrDefault((roof) => RoofCovers(roof, middle)) is { } before)
                    {
                        (span.Covering, span.Form) = (before.Covering, before.Form);
                        if (before.Color != null)
                        {
                            JsJson.AddKey(span, "color");
                            span.Color = before.Color;
                        }
                    }
                    // Never reuse a roof id (a save's `roof-room-0` may still stand over another room).
                    var ids = new HashSet<string>(cursor.Roofs.Select((roof) => roof.Id), StringComparer.Ordinal);
                    for (var n = 2; ids.Contains(span.Id); n += 1) span.Id = $"roof-{room.Id}-{n}";
                    var added = Validate.TryAddRoof(cursor, span);
                    if (!added.Ok) continue;
                    cursor = added.Value;
                    var laid = cursor.Roofs.FirstOrDefault((item) => item.Id == span.Id);
                    if (laid != null && laid.Paid == null)
                    {
                        JsJson.AddKey(laid, "paid");
                        laid.Paid = Cost.RoofPrice(laid);
                    }
                }
            }
        }
        return cursor;
    }

    private static (double MinX, double MaxX, double MinZ, double MaxZ) RoofBox(RoofSpan roof)
    {
        var alongX = Math.Abs(roof.B.X - roof.A.X) >= Math.Abs(roof.B.Z - roof.A.Z);
        var half = roof.Depth / 2;
        return alongX
            ? (Math.Min(roof.A.X, roof.B.X), Math.Max(roof.A.X, roof.B.X), roof.A.Z - half, roof.A.Z + half)
            : (roof.A.X - half, roof.A.X + half, Math.Min(roof.A.Z, roof.B.Z), Math.Max(roof.A.Z, roof.B.Z));
    }

    private static double Area((double MinX, double MaxX, double MinZ, double MaxZ) box) => (box.MaxX - box.MinX) * (box.MaxZ - box.MinZ);

    /// <summary>Whether two footprints share more than the width of a wall.</summary>
    private static bool Meet((double MinX, double MaxX, double MinZ, double MaxZ) a, (double MinX, double MaxX, double MinZ, double MaxZ) b) =>
        Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX) > 0.3 && Math.Min(a.MaxZ, b.MaxZ) - Math.Max(a.MinZ, b.MinZ) > 0.3;

    /// <summary>The parts of a room that no room of a higher story stands on: all of it, or the rectangles that are left.</summary>
    private static IEnumerable<((double MinX, double MaxX, double MinZ, double MaxZ) Box, bool Whole)> Uncovered(Room room, List<Room> above)
    {
        var box = Bounds(room.Polygon);
        var near = above.Where((one) => Meet(box, Bounds(one.Polygon))).ToList();
        if (near.Count == 0)
        {
            yield return (box, true);
            yield break;
        }
        // (Cut along every corner: each cell is then all open or all covered.)
        List<double> Cuts(Func<Vec2, double> axis, double min, double max) =>
            near.Prepend(room).SelectMany((one) => one.Polygon.Select(axis)).Append(min).Append(max).Where((at) => at >= min && at <= max)
                .OrderBy((at) => at).Aggregate(new List<double>(), (list, at) => { if (list.Count == 0 || at - list[^1] > 0.05) list.Add(at); return list; });
        var xs = Cuts((point) => point.X, box.MinX, box.MaxX);
        var zs = Cuts((point) => point.Z, box.MinZ, box.MaxZ);
        var open = new bool[Math.Max(0, xs.Count - 1), Math.Max(0, zs.Count - 1)];
        for (var i = 0; i + 1 < xs.Count; i++)
            for (var j = 0; j + 1 < zs.Count; j++)
            {
                var at = new Vec2((xs[i] + xs[i + 1]) / 2, (zs[j] + zs[j + 1]) / 2);
                open[i, j] = Geom.PointInPolygon(at, room.Polygon) && !near.Any((one) => Geom.PointInPolygon(at, one.Polygon));
            }
        while (true)
        {
            // The largest rectangle of open cells, then the next.
            (double Area, int I0, int I1, int J0, int J1) best = (0, 0, 0, 0, 0);
            for (var i0 = 0; i0 + 1 < xs.Count; i0++)
                for (var j0 = 0; j0 + 1 < zs.Count; j0++)
                    for (var i1 = i0; i1 + 1 < xs.Count && open[i1, j0]; i1++)
                        for (var j1 = j0; j1 + 1 < zs.Count && Enumerable.Range(i0, i1 - i0 + 1).All((i) => open[i, j1]); j1++)
                            if ((xs[i1 + 1] - xs[i0]) * (zs[j1 + 1] - zs[j0]) is var area && area > best.Area + 1e-6) best = (area, i0, i1, j0, j1);
            if (best.Area <= 0) yield break;
            for (var i = best.I0; i <= best.I1; i++)
                for (var j = best.J0; j <= best.J1; j++) open[i, j] = false;
            var part = (xs[best.I0], xs[best.I1 + 1], zs[best.J0], zs[best.J1 + 1]);
            // (Less than a wall's width is the wall.)
            if (part.Item2 - part.Item1 > 0.3 && part.Item4 - part.Item3 > 0.3) yield return (part, false);
        }
    }

    /// <summary>Copy the room a stair sits in onto the story it opens, then cover the top.</summary>
    public static HouseholdModel RaiseForStair(HouseholdModel model)
    {
        var next = Model.CloneModel(model);
        foreach (var stair in model.Stairs)
        {
            var from = StoryOf(stair.Story);
            var to = DestinationStory(stair);
            var rooms = Rooms.DeriveRooms(next, from);
            var room = RoomOf(rooms, stair);
            if (room == null) continue;
            var hasStory = next.Walls.Any((wall) => StoryOf(wall.Story) == to && WallBoundsRoom(wall, room));
            if (hasStory) continue;
            foreach (var wall in RaisedWalls(next, rooms, room, from)) next = Raised(next, wall, to);
        }
        return CoverClosedRooms(next);
    }

    private static Room? RoomOf(List<Room> rooms, StairRun stair) => rooms.FirstOrDefault((item) =>
    {
        var box = Bounds(item.Polygon);
        return stair.Position.X > box.MinX && stair.Position.X < box.MaxX && stair.Position.Z > box.MinZ && stair.Position.Z < box.MaxZ;
    });

    private static HouseholdModel Raised(HouseholdModel model, WallSegment wall, double to)
    {
        var copy = Cost.WithPaid(wall with { Id = $"{wall.Id}@{JsMath.Str(to)}" }, 0);
        JsJson.AddKey(copy, "story");
        copy.Story = to;
        if (Geom.Dist(copy.A, copy.B) < 0.35) return model;
        var added = Validate.TryAddWall(model, copy);
        return added.Ok ? added.Value : model;
    }

    /// <summary>
    /// The walls that close the story over a room: its own. Where one of them runs on past the room (an outer wall that a partition meets),
    /// the story takes in the rooms further along it as well, and the partitions between them stay below.
    /// </summary>
    private static List<WallSegment> RaisedWalls(HouseholdModel model, List<Room> rooms, Room room, double from)
    {
        var walls = model.Walls.Where((wall) => StoryOf(wall.Story) == from && Geom.Dist(wall.A, wall.B) >= 0.35).ToList();
        var own = walls.Where((wall) => WallBoundsRoom(wall, room)).ToList();
        if (walls.All((wall) => own.Contains(wall) || Sides(wall, new List<Room> { room }) == (false, false))) return own;
        var story = new List<Room> { room };
        for (var grown = true; grown;)
        {
            grown = false;
            foreach (var wall in walls)
            {
                var (left, right) = Sides(wall, story);
                // (A wall with the story on both sides is a partition in it already.)
                if (left == right) continue;
                foreach (var other in rooms.Where((one) => !story.Contains(one)).ToList())
                {
                    var there = Sides(wall, new List<Room> { other });
                    if (left ? !there.Left : !there.Right) continue;
                    story.Add(other);
                    grown = true;
                }
            }
        }
        return walls.Where((wall) => Sides(wall, story) is var (left, right) && left != right).ToList();
    }

    /// <summary>On which sides of a wall these rooms lie, anywhere along it.</summary>
    private static (bool Left, bool Right) Sides(WallSegment wall, List<Room> rooms)
    {
        var length = Geom.Dist(wall.A, wall.B);
        double ux = (wall.B.X - wall.A.X) / length, uz = (wall.B.Z - wall.A.Z) / length;
        bool left = false, right = false;
        for (var at = 0.25; at < length - 0.1; at += 0.25)
        {
            var point = new Vec2(wall.A.X + ux * at, wall.A.Z + uz * at);
            left |= rooms.Any((room) => Geom.PointInPolygon(new Vec2(point.X - uz * 0.25, point.Z + ux * 0.25), room.Polygon));
            right |= rooms.Any((room) => Geom.PointInPolygon(new Vec2(point.X + uz * 0.25, point.Z - ux * 0.25), room.Polygon));
        }
        return (left, right);
    }

    /// <summary>
    /// A house saved while a second story took the roofs off the rooms beside it, and a stair left the story over it open where an outer
    /// wall ran on: both are put right, for nothing. A story whose walls the player has changed since is left as it is.
    /// Call it once for such a save, not at every load: a roof the player takes off stays off.
    /// </summary>
    public static HouseholdModel CloseOldStories(HouseholdModel model)
    {
        if (!model.Walls.Any((wall) => StoryOf(wall.Story) > 0)) return model;
        var next = Model.CloneModel(model);
        Rooms.MigrateRoomIds(next);
        foreach (var stair in model.Stairs)
        {
            var from = StoryOf(stair.Story);
            var to = DestinationStory(stair);
            var rooms = Rooms.DeriveRooms(next, from);
            if (to <= from || RoomOf(rooms, stair) is not { } room || RoomOf(Rooms.DeriveRooms(next, to), stair) != null) continue;
            string Up(WallSegment wall) => $"{wall.Id}@{JsMath.Str(to)}";
            var left = next.Walls.Where((wall) => StoryOf(wall.Story) == to).ToList();
            var copied = next.Walls.Where((wall) => StoryOf(wall.Story) == from && WallBoundsRoom(wall, room) && Geom.Dist(wall.A, wall.B) >= 0.35).ToList();
            var untouched = left.Count == copied.Count && copied.All((wall) => left.Any((one) => one.Id == Up(wall) && one.A == wall.A && one.B == wall.B));
            if (!untouched) continue;
            var raised = RaisedWalls(next, rooms, room, from);
            // (The partitions it had put up there stood alone, with no door through them.)
            if (!next.Furniture.Any((piece) => StoryOf(piece.Story) == to)) next.Walls.RemoveAll((wall) => StoryOf(wall.Story) == to && !raised.Any((one) => Up(one) == wall.Id) && !next.Openings.Any((opening) => opening.WallId == wall.Id));
            foreach (var wall in raised)
                if (!next.Walls.Any((one) => one.Id == Up(wall))) next = Raised(next, wall, to);
        }
        var had = next.Roofs.Select((roof) => roof.Id).ToHashSet(StringComparer.Ordinal);
        var covered = CoverClosedRooms(next);
        var added = covered.Roofs.Where((roof) => !had.Contains(roof.Id)).ToList();
        foreach (var roof in added) roof.Paid = 0;
        return added.Count > 0 || covered.Walls.Count != model.Walls.Count ? covered : model;
    }

    public static Vec2? RoomCenter(HouseholdModel model, string roomId)
    {
        var room = Rooms.RoomById(model, roomId);
        if (room == null) return null;
        return Geom.Centroid(room.Polygon);
    }
}
