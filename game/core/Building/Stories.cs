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

    private static RoofSpan RoofOver(HouseholdModel model, Room room, double foundation)
    {
        var box = Bounds(room.Polygon);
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
    /// The highest story that has walls wears the roof. A new story lifts that roof
    /// with the walls. Lower auto roofs come off so the ceiling is the floor above.
    /// </summary>
    public static HouseholdModel CoverClosedRooms(HouseholdModel model)
    {
        var next = Model.CloneModel(model);
        var present = Rooms.StoriesOf(next).Where((story) => next.Walls.Any((wall) => StoryOf(wall.Story) == story)).ToList();
        var top = present.Count > 0 ? JsMath.Max(present) : 0;
        var foundation = next.Foundation?.Height ?? 0;
        next.Roofs = (next.Roofs ?? new List<RoofSpan>()).Where((roof) => roof.RoomId == null || StoryOf(roof.Story) == top).ToList();
        foreach (var roof in next.Roofs)
        {
            if (roof.RoomId == null) continue;
            roof.Eave = EaveFor(next, top, foundation);
            JsJson.AddKey(roof, "story");
            roof.Story = top;
        }
        var cursor = next;
        foreach (var room in Rooms.DeriveRooms(cursor, top))
        {
            var center = Geom.Centroid(room.Polygon);
            var covered = (cursor.Roofs ?? new List<RoofSpan>()).Any((roof) => StoryOf(roof.Story) == top && RoofCovers(roof, center));
            if (covered) continue;
            var span = RoofOver(cursor, room, foundation);
            // Never reuse a roof id (a save's `roof-room-0` may still stand over another room).
            var ids = new HashSet<string>((cursor.Roofs ?? new List<RoofSpan>()).Select((roof) => roof.Id), StringComparer.Ordinal);
            for (var n = 2; ids.Contains(span.Id); n += 1) span.Id = $"roof-{room.Id}-{n}";
            var added = Validate.TryAddRoof(cursor, span);
            if (added.Ok)
            {
                cursor = added.Value;
                var roof = cursor.Roofs.FirstOrDefault((item) => item.Id == span.Id);
                if (roof != null && roof.Paid == null)
                {
                    JsJson.AddKey(roof, "paid");
                    roof.Paid = Cost.RoofPrice(roof);
                }
            }
        }
        return cursor;
    }

    /// <summary>Copy the room a stair sits in onto the story it opens, then cover the top.</summary>
    public static HouseholdModel RaiseForStair(HouseholdModel model)
    {
        var next = Model.CloneModel(model);
        foreach (var stair in model.Stairs)
        {
            var from = StoryOf(stair.Story);
            var to = DestinationStory(stair);
            var room = Rooms.DeriveRooms(next, from).FirstOrDefault((item) =>
            {
                var box = Bounds(item.Polygon);
                return stair.Position.X > box.MinX && stair.Position.X < box.MaxX && stair.Position.Z > box.MinZ && stair.Position.Z < box.MaxZ;
            });
            if (room == null) continue;
            var hasStory = next.Walls.Any((wall) => StoryOf(wall.Story) == to && WallBoundsRoom(wall, room));
            if (hasStory) continue;
            foreach (var wall in next.Walls.ToList())
            {
                if (StoryOf(wall.Story) != from || !WallBoundsRoom(wall, room)) continue;
                var copy = Cost.WithPaid(wall with { Id = $"{wall.Id}@{JsMath.Str(to)}" }, 0);
                JsJson.AddKey(copy, "story");
                copy.Story = to;
                if (Geom.Dist(copy.A, copy.B) < 0.35) continue;
                var added = Validate.TryAddWall(next, copy);
                if (added.Ok) next = added.Value;
            }
        }
        return CoverClosedRooms(next);
    }

    public static Vec2? RoomCenter(HouseholdModel model, string roomId)
    {
        var room = Rooms.RoomById(model, roomId);
        if (room == null) return null;
        return Geom.Centroid(room.Polygon);
    }
}
