using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using static Hearth.Core.Building.Model;

namespace Hearth.Core.Building;

/// <summary>validate.ts</summary>
public static class Validate
{
    private static class LIMITS
    {
        public const double minLength = 0.35;
        public const double maxLength = 40;
        public const double minThickness = 0.08;
        public const double maxThickness = 0.45;
        public const double minHeight = 0.8;
        public const double maxHeight = 4.5;
        public const double endMargin = 0.05;
        public const double openingGap = 0.04;
        public const double doorMinHeight = 1.8;
        public const double windowMinSill = 0.4;
        public const double topGap = 0.08;
        /// <summary>Overlap past this is inside the wall. Flush contact with the face is still a place.</summary>
        public const double wallPenetration = 0.012;
        public const double doorKeepOut = 0.32;
    }

    private static string S(double value) => JsMath.Str(value);

    private static List<BuildingIssue> One(string code, string message) => new() { Issue(code, message) };

    private static HashSet<string> IdsOf(HouseholdModel model)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var wall in model.Walls) ids.Add(wall.Id);
        foreach (var opening in model.Openings) ids.Add(opening.Id);
        foreach (var piece in model.Furniture) ids.Add(piece.Id);
        foreach (var stair in model.Stairs) ids.Add(stair.Id);
        foreach (var floor in model.Floors ?? new List<FloorSpan>()) ids.Add(floor.Id);
        foreach (var roof in model.Roofs ?? new List<RoofSpan>()) ids.Add(roof.Id);
        return ids;
    }

    private static List<BuildingIssue>? WallIssues(WallSegment wall, IReadOnlyList<WallSegment> others)
    {
        if (string.IsNullOrWhiteSpace(wall.Id)) return One("wall-id", "A wall needs an id");
        if (!Geom.FinitePoint(wall.A) || !Geom.FinitePoint(wall.B)) return One("wall-point", "Wall endpoints must be finite");
        // (A NaN story slipped past every overlap check, and a far story moved every roof up to it.)
        if (wall.Story is { } story && (!JsMath.IsInteger(story) || story < 0 || story > Stories.MAX_STORY))
        {
            return One("wall-story", $"{wall.Id} must stand on a story from 0 to {S(Stories.MAX_STORY)}");
        }
        var length = Geom.Dist(wall.A, wall.B);
        if (length < LIMITS.minLength) return One("wall-too-short", $"{wall.Id} is shorter than {S(LIMITS.minLength)} m");
        if (length > LIMITS.maxLength) return One("wall-too-long", $"{wall.Id} is longer than {S(LIMITS.maxLength)} m");
        if (!Geom.Finite(wall.Thickness) || wall.Thickness < LIMITS.minThickness || wall.Thickness > LIMITS.maxThickness)
        {
            return One("wall-size", $"{wall.Id} thickness must sit between {S(LIMITS.minThickness)} and {S(LIMITS.maxThickness)} m");
        }
        if (!Geom.Finite(wall.Height) || wall.Height < LIMITS.minHeight || wall.Height > LIMITS.maxHeight)
        {
            return One("wall-size", $"{wall.Id} height must sit between {S(LIMITS.minHeight)} and {S(LIMITS.maxHeight)} m");
        }
        if (wall.Exterior != null && wall.Exterior != "clapboard" && wall.Exterior != "stone" && wall.Exterior != "timber" && wall.Exterior != "brick")
        {
            return One("wall-exterior", $"{wall.Id} needs clapboard, stone, timber, or brick");
        }
        var peers = others.Where((other) => (other.Story ?? 0) == (wall.Story ?? 0));
        foreach (var other in peers)
        {
            if (Geom.SegmentsCross(wall.A, wall.B, other.A, other.B))
            {
                return One("wall-crosses", $"{wall.Id} crosses {other.Id}");
            }
            var clearance = (wall.Thickness + other.Thickness) / 2 - 0.01;
            if (Geom.CollinearOverlap(wall.A, wall.B, other.A, other.B, Math.Max(0.02, clearance)))
            {
                return One("wall-overlaps", $"{wall.Id} occupies the same run as {other.Id}");
            }
        }
        return null;
    }

    public static BuildingResult<HouseholdModel> TryAddWall(HouseholdModel model, WallSegment wall)
    {
        if (IdsOf(model).Contains(wall.Id)) return Fail("duplicate-id", $"{wall.Id} is already in this house");
        var problem = WallIssues(wall, model.Walls) ?? WallClashes(model, wall);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        var next = CloneModel(model);
        next.Walls.Add(wall with { });
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryRemoveWall(HouseholdModel model, string wallId)
    {
        if (!model.Walls.Any((wall) => wall.Id == wallId)) return Fail("not-found", $"No wall {wallId}");
        var next = CloneModel(model);
        next.Walls = next.Walls.Where((wall) => wall.Id != wallId).ToList();
        next.Openings = next.Openings.Where((opening) => opening.WallId != wallId).ToList();
        return Ok(next);
    }

    private static List<BuildingIssue>? OpeningIssues(HouseholdModel model, Opening opening)
    {
        if (string.IsNullOrWhiteSpace(opening.Id)) return One("opening-id", "An opening needs an id");
        var wall = model.Walls.FirstOrDefault((item) => item.Id == opening.WallId);
        if (wall == null) return One("opening-wall", $"{opening.Id} is not on a wall");
        var length = Geom.Dist(wall.A, wall.B);
        if (!Geom.Finite(opening.Along) || !Geom.Finite(opening.Width) || !Geom.Finite(opening.Height) || !Geom.Finite(opening.Sill))
        {
            return One("opening-fit", $"{opening.Id} needs finite dimensions");
        }
        if (opening.Along < LIMITS.endMargin || opening.Along + opening.Width > length - LIMITS.endMargin)
        {
            return One("opening-fit", $"{opening.Id} does not sit fully on {wall.Id}");
        }
        if (opening.Kind == "door")
        {
            if (opening.Sill > 0.02) return One("opening-kind", $"{opening.Id} is a door and must meet the floor");
            if (opening.Width < 0.7) return One("opening-fit", $"{opening.Id} is narrower than a door");
            if (opening.Height < LIMITS.doorMinHeight || opening.Height > wall.Height - LIMITS.topGap)
            {
                return One("opening-fit", $"{opening.Id} does not fit the height of {wall.Id}");
            }
            if (opening.Style != null && Joinery.Find("door", opening.Style) == null)
            {
                return One("opening-kind", $"{opening.Id} is not a door style");
            }
        }
        else if (opening.Kind == "window")
        {
            if (opening.Style != null && Joinery.Find("window", opening.Style) == null)
            {
                return One("opening-kind", $"{opening.Id} is not a window style");
            }
            if (opening.Sill < LIMITS.windowMinSill) return One("opening-fit", $"{opening.Id} sill is too low");
            if (opening.Width < 0.4 || opening.Height < 0.4) return One("opening-fit", $"{opening.Id} is too small");
            if (opening.Sill + opening.Height > wall.Height - LIMITS.topGap)
            {
                return One("opening-fit", $"{opening.Id} rises past {wall.Id}");
            }
        }
        else
        {
            return One("opening-kind", $"{opening.Id} is not a door or a window");
        }
        foreach (var other in model.Openings)
        {
            if (other.Id == opening.Id || other.WallId != opening.WallId) continue;
            const double gap = LIMITS.openingGap;
            var overlaps = opening.Along < other.Along + other.Width + gap && other.Along < opening.Along + opening.Width + gap;
            if (overlaps) return One("opening-overlap", $"{opening.Id} overlaps {other.Id}");
        }
        return null;
    }

    public static BuildingResult<HouseholdModel> TryAddOpening(HouseholdModel model, Opening opening)
    {
        if (IdsOf(model).Contains(opening.Id)) return Fail("duplicate-id", $"{opening.Id} is already in this house");
        var problem = OpeningIssues(model, opening);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        var next = CloneModel(model);
        next.Openings.Add(opening with { });
        return Ok(next);
    }

    private static double IntervalOverlap(double loA, double hiA, double loB, double hiB) => Math.Min(hiA, hiB) - Math.Max(loA, loB);

    /// <summary>
    /// True when the piece's footprint enters a solid run of the wall.
    /// A door gap is not solid. Touching the face is not inside.
    /// </summary>
    private static bool FootprintInsideWall(FurniturePiece piece, WallSegment wall, IReadOnlyList<Opening> openings)
    {
        if (Geom.WallFrame(wall.A, wall.B) is not { } frame) return false;
        var ux = frame.Ux;
        var uz = frame.Uz;
        var px = -uz;
        var pz = ux;
        var half = wall.Thickness / 2;
        var c = Math.Cos(piece.Rotation);
        var s = Math.Sin(piece.Rotation);
        var ax = c;
        var az = -s;
        var bx = s;
        var bz = c;
        var hw = piece.Footprint.Width / 2;
        var hd = piece.Footprint.Depth / 2;
        var doors = openings
            .Where((opening) => opening.WallId == wall.Id && opening.Kind == "door")
            .Select((opening) => (Lo: opening.Along, Hi: opening.Along + opening.Width))
            .ToList();
        JsMath.StableSort(doors, (left, right) => left.Lo - right.Lo);
        var spans = new List<(double Lo, double Hi)>();
        double cursor = 0;
        foreach (var door in doors)
        {
            if (door.Lo > cursor) spans.Add((cursor, door.Lo));
            cursor = Math.Max(cursor, door.Hi);
        }
        if (cursor < frame.Length) spans.Add((cursor, frame.Length));
        var axes = new (double X, double Z)[] { (ux, uz), (px, pz), (ax, az), (bx, bz) };
        foreach (var span in spans)
        {
            if (span.Hi - span.Lo < 1e-4) continue;
            var mid = (span.Lo + span.Hi) / 2;
            var wallCenter = new Vec2(wall.A.X + ux * mid, wall.A.Z + uz * mid);
            var halfAlong = (span.Hi - span.Lo) / 2;
            var inside = true;
            foreach (var (axisX, axisZ) in axes)
            {
                var pieceCenter = piece.Position.X * axisX + piece.Position.Z * axisZ;
                var pieceRadius = Math.Abs(ax * axisX + az * axisZ) * hw + Math.Abs(bx * axisX + bz * axisZ) * hd;
                var wallCenterProj = wallCenter.X * axisX + wallCenter.Z * axisZ;
                var wallRadius = Math.Abs(ux * axisX + uz * axisZ) * halfAlong + Math.Abs(px * axisX + pz * axisZ) * half;
                if (IntervalOverlap(pieceCenter - pieceRadius, pieceCenter + pieceRadius, wallCenterProj - wallRadius, wallCenterProj + wallRadius) <= LIMITS.wallPenetration)
                {
                    inside = false;
                    break;
                }
            }
            if (inside) return true;
        }
        return false;
    }

    /// <summary>
    /// A new wall may not stand in a piece of furniture, a stair or a doorway on its story.
    /// (Only other walls were checked, so a wall could be drawn through a bed or across a door.)
    /// </summary>
    private static List<BuildingIssue>? WallClashes(HouseholdModel model, WallSegment wall)
    {
        var story = wall.Story ?? 0;
        foreach (var piece in model.Furniture)
        {
            if ((piece.Story ?? 0) != story) continue;
            if (FootprintInsideWall(piece, wall, Array.Empty<Opening>())) return One("wall-blocked", $"{wall.Id} runs through {piece.Id}");
        }
        foreach (var stair in model.Stairs)
        {
            if ((stair.Story ?? 0) != story) continue;
            if (FootprintInsideWall(StairPiece(stair), wall, Array.Empty<Opening>())) return One("wall-blocked", $"{wall.Id} runs through {stair.Id}");
        }
        foreach (var opening in model.Openings)
        {
            if (opening.Kind != "door") continue;
            var host = model.Walls.FirstOrDefault((item) => item.Id == opening.WallId);
            if (host == null || host.Id == wall.Id || (host.Story ?? 0) != story) continue;
            var start = Geom.PointAlong(host.A, host.B, opening.Along);
            var end = Geom.PointAlong(host.A, host.B, opening.Along + opening.Width);
            if (start is not { } from || end is not { } to) continue;
            var near =
                Geom.SegmentsCross(wall.A, wall.B, from, to) ||
                Geom.DistToSegment(from, to, wall.A) < 0.03 ||
                Geom.DistToSegment(from, to, wall.B) < 0.03;
            if (near) return One("wall-blocked", $"{wall.Id} closes {opening.Id}");
        }
        return null;
    }

    internal static List<Vec2> CornersOf(FurniturePiece piece)
    {
        var hx = piece.Footprint.Width / 2;
        var hz = piece.Footprint.Depth / 2;
        var c = Math.Cos(piece.Rotation);
        var s = Math.Sin(piece.Rotation);
        var local = new (double X, double Z)[] { (-hx, -hz), (hx, -hz), (hx, hz), (-hx, hz) };
        return local.Select((item) => new Vec2(piece.Position.X + item.X * c + item.Z * s, piece.Position.Z - item.X * s + item.Z * c)).ToList();
    }

    private static readonly HashSet<string> KNOWN_KINDS = new(StringComparer.Ordinal)
    {
        "bed", "food_storage", "seat", "table", "desk", "counter", "bench", "cupboard", "sofa", "prop",
    };

    private static List<BuildingIssue>? FurnitureIssues(HouseholdModel model, FurniturePiece piece)
    {
        if (string.IsNullOrWhiteSpace(piece.Id)) return One("furniture-id", "Furniture needs an id");
        if (!KNOWN_KINDS.Contains(piece.Kind))
        {
            return One("furniture-kind", $"{piece.Id} is not a known furnishing");
        }
        if (!Geom.FinitePoint(piece.Position) || !Geom.Finite(piece.Rotation)) return One("furniture-outside", $"{piece.Id} is not on the floor");
        if (piece.Footprint.Width < 0.4 || piece.Footprint.Depth < 0.4 || piece.Footprint.Width > 4 || piece.Footprint.Depth > 4)
        {
            return One("furniture-kind", $"{piece.Id} footprint is not a household piece");
        }
        var story = piece.Story ?? 0;
        var rooms = Rooms.DeriveRooms(model, story);
        var outdoors = piece.Kind == "prop";
        if (!outdoors && rooms.Count == 0) return One("furniture-outside", "Furniture needs a closed room");
        var samples = CornersOf(piece);
        samples.Add(piece.Position);
        if (!outdoors)
        {
            var hits = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sample in samples)
            {
                var room = rooms.FirstOrDefault((item) => Geom.PointInPolygon(sample, item.Polygon));
                if (room == null) return One("furniture-outside", $"{piece.Id} leaves the room");
                hits.Add(room.Id);
            }
            if (hits.Count != 1) return One("furniture-outside", $"{piece.Id} crosses a wall");
        }
        foreach (var wall in model.Walls)
        {
            if ((wall.Story ?? 0) != story) continue;
            if (FootprintInsideWall(piece, wall, model.Openings))
            {
                return One("furniture-outside", $"{piece.Id} intersects {wall.Id}");
            }
        }
        foreach (var other in model.Furniture)
        {
            if ((other.Story ?? 0) != story) continue;
            if (Layered(piece, other)) continue;
            if (FootprintsOverlap(piece, other)) return One("furniture-overlap", $"{piece.Id} overlaps {other.Id}");
        }
        foreach (var stair in model.Stairs)
        {
            if ((stair.Story ?? 0) != story) continue;
            if (FootprintsOverlap(piece, StairPiece(stair))) return One("furniture-overlap", $"{piece.Id} overlaps {stair.Id}");
        }
        foreach (var opening in model.Openings)
        {
            if (opening.Kind != "door") continue;
            var wall = model.Walls.FirstOrDefault((item) => item.Id == opening.WallId);
            if (wall != null && (wall.Story ?? 0) != story) continue;
            if (wall == null) continue;
            var start = Geom.PointAlong(wall.A, wall.B, opening.Along);
            var end = Geom.PointAlong(wall.A, wall.B, opening.Along + opening.Width);
            if (start is not { } from || end is not { } to) continue;
            foreach (var sample in samples)
            {
                if (Geom.DistToSegment(from, to, sample) < LIMITS.doorKeepOut)
                {
                    return One("furniture-blocks-door", $"{piece.Id} blocks {opening.Id}");
                }
            }
        }
        return null;
    }

    /// <summary>A rug lies under whatever stands on it, and art hangs over it: a jug stands on a table: those never clash with a floor piece (a rug does with a rug).</summary>
    internal static bool Layered(FurniturePiece left, FurniturePiece right)
    {
        var a = Catalog.MountOf(left);
        var b = Catalog.MountOf(right);
        // Two rugs do clash: one would lie on the other.
        if (a == "ceiling" || b == "ceiling") return a != b;
        if (a == "flat" && b == "flat") return false;
        if (a == "flat" || b == "flat") return true;
        return (a == "wall") != (b == "wall") || (a == "top") != (b == "top");
    }

    private static bool FootprintsOverlap(FurniturePiece left, FurniturePiece right)
    {
        var samples = CornersOf(left);
        samples.Add(left.Position);
        foreach (var sample in samples)
        {
            if (PointInFootprint(sample, right)) return true;
        }
        var other = CornersOf(right);
        other.Add(right.Position);
        foreach (var sample in other)
        {
            if (PointInFootprint(sample, left)) return true;
        }
        return false;
    }

    private static bool PointInFootprint(Vec2 point, FurniturePiece piece)
    {
        var dx = point.X - piece.Position.X;
        var dz = point.Z - piece.Position.Z;
        var c = Math.Cos(-piece.Rotation);
        var s = Math.Sin(-piece.Rotation);
        var lx = dx * c + dz * s;
        var lz = -dx * s + dz * c;
        return Math.Abs(lx) <= piece.Footprint.Width / 2 && Math.Abs(lz) <= piece.Footprint.Depth / 2;
    }

    public static BuildingResult<HouseholdModel> TryAddFurniture(HouseholdModel model, FurniturePiece piece) => TryAddFurniture(model, piece, model);

    /// <summary>
    /// Add a piece. <paramref name="baseline"/> is the house to compare reach against (the house before a move took the
    /// piece up): a piece may not wall off a room or stand in the way of another piece's use spot (<see cref="Reach"/>).
    /// </summary>
    public static BuildingResult<HouseholdModel> TryAddFurniture(HouseholdModel model, FurniturePiece piece, HouseholdModel baseline)
    {
        if (IdsOf(model).Contains(piece.Id)) return Fail("duplicate-id", $"{piece.Id} is already in this house");
        var problem = FurnitureIssues(model, piece);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        var next = CloneModel(model);
        next.Furniture.Add(piece.DeepCopy());
        if (piece.Kind == "bed" && piece.Builtin == null) next.Beds[piece.Id] = new BedState { OccupantId = null, RestPerMinute = 4 };
        if ((piece.Kind == "food_storage" || piece.Kind == "cupboard") && piece.Builtin == null) next.Storage[piece.Id] = new FoodStorageState { Capacity = 12, Items = new() };
        if (Reach.Refusal(baseline, next, piece) is { } blocked) return BuildingResult<HouseholdModel>.Failure(new List<BuildingIssue> { blocked });
        return Ok(next);
    }

    public static readonly IReadOnlyDictionary<string, string> FloorFinishes = new Dictionary<string, string>
    {
        ["oak"] = "Oak", ["tile"] = "Tile", ["painted"] = "Paint", ["brick"] = "Brick",
        ["ash"] = "Pale ash", ["walnut"] = "Walnut", ["parquet"] = "Parquet", ["slate"] = "Slate",
        ["checker"] = "Checkerboard", ["terracotta"] = "Terracotta", ["sea"] = "Sea glass", ["diamond"] = "Diamonds",
    };

    public static BuildingResult<HouseholdModel> TrySetFloor(HouseholdModel model, string roomId, string finish)
    {
        if (!FloorFinishes.ContainsKey(finish)) return Fail("floor-finish", $"{finish} is not a floor finish");
        var room = Rooms.RoomById(model, roomId);
        if (room == null) return Fail("floor-room", $"No room {roomId}");
        var next = CloneModel(model);
        // Always under the room's stable id; an old positional key for it goes.
        if (room.LegacyId != null && room.LegacyId != room.Id) next.FloorFinishes.Remove(room.LegacyId);
        next.FloorFinishes[room.Id] = finish;
        return Ok(next);
    }

    internal static FurniturePiece StairPiece(StairRun stair) => new()
    {
        Id = stair.Id,
        Kind = "seat",
        Position = stair.Position,
        Rotation = stair.Rotation,
        Footprint = new Footprint(stair.Run, stair.Width),
        Story = stair.Story,
    };

    private static (double MinX, double MaxX, double MinZ, double MaxZ) FloorBounds(Vec2 a, Vec2 b) =>
        (Math.Min(a.X, b.X), Math.Max(a.X, b.X), Math.Min(a.Z, b.Z), Math.Max(a.Z, b.Z));

    private static bool FloorsOverlap(FloorSpan left, FloorSpan right)
    {
        var a = FloorBounds(left.A, left.B);
        var b = FloorBounds(right.A, right.B);
        const double gap = 0.05;
        return a.MinX < b.MaxX - gap && a.MaxX > b.MinX + gap && a.MinZ < b.MaxZ - gap && a.MaxZ > b.MinZ + gap;
    }

    private static List<BuildingIssue>? FloorIssues(HouseholdModel model, FloorSpan span)
    {
        if (string.IsNullOrWhiteSpace(span.Id)) return One("floor-id", "A floor needs an id");
        if (!Geom.FinitePoint(span.A) || !Geom.FinitePoint(span.B)) return One("floor-outside", $"{span.Id} is not on the lot");
        var story = Stories.StoryOf(span.Story);
        if (!JsMath.IsInteger(story) || story < 0 || story > Stories.MAX_STORY)
        {
            return One("floor-story", "Floors run from the ground to the third story");
        }
        var width = Math.Abs(span.B.X - span.A.X);
        var depth = Math.Abs(span.B.Z - span.A.Z);
        if (width < 1.2 || depth < 1.2 || width > 40 || depth > 40)
        {
            return One("floor-size", $"{span.Id} is not a walkable floor");
        }
        foreach (var other in model.Floors ?? new List<FloorSpan>())
        {
            if (other.Id == span.Id || Stories.StoryOf(other.Story) != story) continue;
            if (FloorsOverlap(span, other)) return One("floor-overlap", $"{span.Id} covers a floor already there");
        }
        if (story > 0 && !Stories.OnWalkableFloor(model, story - 1, Geom.Centroid(Stories.FloorPolygon(span))))
        {
            return One("floor-support", $"{span.Id} needs a floor under it");
        }
        return null;
    }

    public static BuildingResult<HouseholdModel> TryAddFloor(HouseholdModel model, FloorSpan span)
    {
        if (IdsOf(model).Contains(span.Id)) return Fail("duplicate-id", $"{span.Id} is already in this house");
        var problem = FloorIssues(model, span);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        var next = CloneModel(model);
        var placed = span with { };
        JsJson.AddKey(placed, "story");
        placed.Story = Stories.StoryOf(span.Story);
        if (next.Floors == null) JsJson.AddKey(next, "floors");
        next.Floors = (next.Floors ?? new List<FloorSpan>()).Append(placed).ToList();
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryRemoveFloor(HouseholdModel model, string floorId)
    {
        var span = (model.Floors ?? new List<FloorSpan>()).FirstOrDefault((floor) => floor.Id == floorId);
        if (span == null) return Fail("not-found", $"No floor {floorId}");
        var next = CloneModel(model);
        if (next.Floors == null) JsJson.AddKey(next, "floors");
        next.Floors = (next.Floors ?? new List<FloorSpan>()).Where((floor) => floor.Id != floorId).ToList();
        foreach (var higher in next.Floors)
        {
            var story = Stories.StoryOf(higher.Story);
            if (story <= 0) continue;
            if (!Stories.OnWalkableFloor(next, story - 1, Geom.Centroid(Stories.FloorPolygon(higher))))
            {
                return Fail("floor-support", $"{span.Id} is holding the floor above");
            }
        }
        foreach (var stair in next.Stairs)
        {
            var from = Stories.StoryOf(stair.Story);
            var to = Stories.DestinationStory(stair);
            var had = (model.Floors ?? new List<FloorSpan>()).Any((floor) => Stories.StoryOf(floor.Story) == from || Stories.StoryOf(floor.Story) == to);
            var still = next.Floors.Any((floor) => Stories.StoryOf(floor.Story) == from || Stories.StoryOf(floor.Story) == to);
            if (!had || !still) continue;
            if (StairLinkIssues(next, stair) != null) return Fail("floor-stair", $"{span.Id} is holding a stair");
        }
        return Ok(next);
    }

    /// <summary>A stair that uses player-placed floors has to meet a walkable floor at both ends.</summary>
    private static List<BuildingIssue>? StairLinkIssues(HouseholdModel model, StairRun stair)
    {
        var from = Stories.StoryOf(stair.Story);
        var to = Stories.DestinationStory(stair);
        if (from < 0 || from > Stories.MAX_STORY || to < 0 || to > Stories.MAX_STORY || Math.Abs(to - from) != 1)
        {
            return One("stair-story", $"{stair.Id} connects the next floor, up to the third story");
        }
        var ends = Stories.StairEnds(stair);
        if (!Stories.OnWalkableFloor(model, from, ends.Foot))
        {
            return One("stair-floor", $"{stair.Id} does not meet a walkable floor");
        }
        if (!Stories.OnWalkableFloor(model, to, ends.Land))
        {
            return One("stair-floor", $"{stair.Id} does not reach the next floor");
        }
        return null;
    }

    private static List<BuildingIssue>? StairClashes(HouseholdModel model, StairRun stair)
    {
        var piece = StairPiece(stair);
        var story = piece.Story ?? 0;
        foreach (var other in model.Furniture)
        {
            if ((other.Story ?? 0) != story) continue;
            if (FootprintsOverlap(piece, other)) return One("furniture-overlap", $"{stair.Id} overlaps {other.Id}");
        }
        foreach (var other in model.Stairs)
        {
            if (other.Id == stair.Id || (other.Story ?? 0) != story) continue;
            if (FootprintsOverlap(piece, StairPiece(other))) return One("furniture-overlap", $"{stair.Id} overlaps {other.Id}");
        }
        foreach (var wall in model.Walls)
        {
            if ((wall.Story ?? 0) != story) continue;
            if (FootprintInsideWall(piece, wall, model.Openings))
            {
                return One("furniture-outside", $"{stair.Id} intersects {wall.Id}");
            }
        }
        return null;
    }

    private static List<BuildingIssue>? StairIssues(HouseholdModel model, StairRun stair)
    {
        if (string.IsNullOrWhiteSpace(stair.Id)) return One("stair-id", "A stair needs an id");
        if (!Geom.FinitePoint(stair.Position) || !Geom.Finite(stair.Rotation)) return One("stair-outside", $"{stair.Id} is not on the floor");
        if (stair.Width < 0.7 || stair.Width > 2.2 || stair.Run < 1.2 || stair.Run > 5 || stair.Rise < 0.6 || stair.Rise > 3.2)
        {
            return One("stair-size", $"{stair.Id} is not a walkable run");
        }
        if (stair.Form != null && stair.Form != "straight" && stair.Form != "return")
        {
            return One("stair-size", $"{stair.Id} is not a straight run or a return");
        }
        if (stair.Direction != null && stair.Direction != "up" && stair.Direction != "down")
        {
            return One("stair-size", $"{stair.Id} climbs or descends");
        }
        if (!JsMath.IsInteger(stair.Steps) || stair.Steps < 4 || stair.Steps > 18)
        {
            return One("stair-size", $"{stair.Id} needs a whole number of steps");
        }
        var from = Stories.StoryOf(stair.Story);
        var to = Stories.DestinationStory(stair);
        var placed = (model.Floors ?? new List<FloorSpan>()).Any((floor) => Stories.StoryOf(floor.Story) == from || Stories.StoryOf(floor.Story) == to);
        if (placed)
        {
            return StairLinkIssues(model, stair) ?? StairClashes(model, stair);
        }
        return FurnitureIssues(model, StairPiece(stair))
            ?.Select((item) => item.Code == "furniture-kind" ? Issue("stair-size", item.Message) : item)
            .ToList();
    }

    public static BuildingResult<HouseholdModel> TryAddStair(HouseholdModel model, StairRun stair)
    {
        if (IdsOf(model).Contains(stair.Id)) return Fail("duplicate-id", $"{stair.Id} is already in this house");
        var problem = StairIssues(model, stair);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        var next = CloneModel(model);
        next.Stairs.Add(stair with { });
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryRemoveStair(HouseholdModel model, string stairId)
    {
        if (!model.Stairs.Any((stair) => stair.Id == stairId)) return Fail("not-found", $"No stair {stairId}");
        var next = CloneModel(model);
        next.Stairs = next.Stairs.Where((stair) => stair.Id != stairId).ToList();
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryRemoveOpening(HouseholdModel model, string openingId)
    {
        if (!model.Openings.Any((opening) => opening.Id == openingId)) return Fail("not-found", $"No opening {openingId}");
        var next = CloneModel(model);
        next.Openings = next.Openings.Where((opening) => opening.Id != openingId).ToList();
        return Ok(next);
    }

    private static List<BuildingIssue>? RoofIssues(RoofSpan roof)
    {
        if (string.IsNullOrWhiteSpace(roof.Id)) return One("roof-id", "A roof needs an id");
        if (!Geom.FinitePoint(roof.A) || !Geom.FinitePoint(roof.B)) return One("roof-point", "Roof ends must be finite");
        var length = Geom.Dist(roof.A, roof.B);
        if (length < 1.2 || length > 30) return One("roof-size", $"{roof.Id} span must sit between 1.2 and 30 m");
        if (!Geom.Finite(roof.Depth) || roof.Depth < 2 || roof.Depth > 16) return One("roof-size", $"{roof.Id} depth must sit between 2 and 16 m");
        var flat = roof.Form == "flat";
        if (!Geom.Finite(roof.Rise) || (flat ? roof.Rise < 0.08 || roof.Rise > 0.4 : roof.Rise < 0.45 || roof.Rise > 3.2))
        {
            return One("roof-size", flat ? $"{roof.Id} flat rise must sit between 0.08 and 0.4 m" : $"{roof.Id} rise must sit between 0.45 and 3.2 m");
        }
        if (!Geom.Finite(roof.Eave) || roof.Eave < 0.8 || roof.Eave > 14) return One("roof-size", $"{roof.Id} eave must sit between 0.8 and 14 m");
        if (roof.Covering != "shingle" && roof.Covering != "slate" && roof.Covering != "tile")
        {
            return One("roof-covering", $"{roof.Id} needs shingle, slate, or tile");
        }
        if (roof.Color != null && !ROOF_COLORS.Contains(roof.Color)) return One("roof-covering", $"{roof.Id} color is not a kit material");
        if (roof.Form != null && roof.Form != "gable" && roof.Form != "shed" && roof.Form != "hip" && roof.Form != "flat")
        {
            return One("roof-covering", $"{roof.Id} is not a gable, a shed, a hip, or flat");
        }
        return null;
    }

    public static BuildingResult<HouseholdModel> TryAddRoof(HouseholdModel model, RoofSpan roof)
    {
        if (IdsOf(model).Contains(roof.Id)) return Fail("duplicate-id", $"{roof.Id} is already in this house");
        var problem = RoofIssues(roof);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        var next = CloneModel(model);
        next.Roofs ??= new List<RoofSpan>();
        next.Roofs.Add(roof with { });
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryRemoveRoof(HouseholdModel model, string roofId)
    {
        if (!model.Roofs.Any((roof) => roof.Id == roofId)) return Fail("not-found", $"No roof {roofId}");
        var next = CloneModel(model);
        next.Roofs = next.Roofs.Where((roof) => roof.Id != roofId).ToList();
        return Ok(next);
    }

    private static readonly HashSet<string> ROOF_COLORS = new(StringComparer.Ordinal) { "shingle", "shingle-dark", "slate", "slate-dark", "tile", "grout" };

    public static BuildingResult<HouseholdModel> TrySetRoofCovering(HouseholdModel model, string roofId, string covering)
    {
        if (covering != "shingle" && covering != "slate" && covering != "tile") return Fail("roof-covering", "A roof is shingle, slate, or tile");
        if (!model.Roofs.Any((roof) => roof.Id == roofId)) return Fail("not-found", $"No roof {roofId}");
        var next = CloneModel(model);
        var roof = next.Roofs.FirstOrDefault((item) => item.Id == roofId);
        if (roof == null) return Fail("not-found", $"No roof {roofId}");
        roof.Covering = covering;
        if (covering == "tile" && string.IsNullOrEmpty(roof.Color))
        {
            if (roof.Color == null) JsJson.AddKey(roof, "color");
            roof.Color = "tile";
        }
        if (covering != "tile" && (roof.Color == "tile" || roof.Color == "grout"))
        {
            JsJson.DeleteKey(roof, "color");
            roof.Color = null;
        }
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TrySetRoofColor(HouseholdModel model, string roofId, string? color)
    {
        if (color != null && !ROOF_COLORS.Contains(color)) return Fail("roof-covering", "That color is not a kit material");
        if (!model.Roofs.Any((roof) => roof.Id == roofId)) return Fail("not-found", $"No roof {roofId}");
        var next = CloneModel(model);
        var roof = next.Roofs.FirstOrDefault((item) => item.Id == roofId);
        if (roof == null) return Fail("not-found", $"No roof {roofId}");
        if (color == null)
        {
            JsJson.DeleteKey(roof, "color");
            roof.Color = null;
        }
        else
        {
            JsJson.AddKey(roof, "color");
            roof.Color = color;
        }
        if (color == "tile" || color == "grout") roof.Covering = "tile";
        if (color == "slate" || color == "slate-dark") roof.Covering = "slate";
        if (color == "shingle" || color == "shingle-dark") roof.Covering = "shingle";
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryAddRoom(HouseholdModel model, string id, Vec2 a, Vec2 b, double? height = null, double? story = null)
    {
        var tall = height ?? 2.4;
        // (Checked on the story it is drawn on: against the walls there, not the ground floor's.)
        var level = story ?? 0;
        var x0 = Math.Min(a.X, b.X);
        var x1 = Math.Max(a.X, b.X);
        var z0 = Math.Min(a.Z, b.Z);
        var z1 = Math.Max(a.Z, b.Z);
        WallSegment Side(string side, Vec2 from, Vec2 to)
        {
            var wall = new WallSegment { Id = $"{id}-{side}", Story = level, A = from, B = to, Thickness = 0.22, Height = tall };
            // As the literal in validate.ts writes it: the story comes second.
            wall.JsonKeyOrder = new[] { "id", "story", "a", "b", "thickness", "height" };
            return wall;
        }
        var walls = new List<WallSegment>
        {
            Side("south", new Vec2(x0, z0), new Vec2(x1, z0)),
            Side("east", new Vec2(x1, z0), new Vec2(x1, z1)),
            Side("north", new Vec2(x1, z1), new Vec2(x0, z1)),
            Side("west", new Vec2(x0, z1), new Vec2(x0, z0)),
        };
        var next = model;
        foreach (var wall in walls)
        {
            var added = TryAddWall(next, wall);
            if (!added.Ok) return added;
            next = added.Value;
        }
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TrySetOpeningStyle(HouseholdModel model, string openingId, string? style)
    {
        var opening = model.Openings.FirstOrDefault((item) => item.Id == openingId);
        if (opening == null) return Fail("not-found", $"No opening {openingId}");
        var next = CloneModel(model);
        var target = next.Openings.FirstOrDefault((item) => item.Id == openingId);
        if (target == null) return Fail("not-found", $"No opening {openingId}");
        JsJson.AddKey(target, "style");
        target.Style = style;
        var problem = OpeningIssues(next, target);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        return Ok(next);
    }

    private const double RUN_LINE = 0.08;
    private const double RUN_MEET = 0.2;
    private const double RUN_HEIGHT = 0.02;

    private static double LineGap(Vec2 a, Vec2 b, Vec2 point)
    {
        var dx = b.X - a.X;
        var dz = b.Z - a.Z;
        var len = JsMath.Hypot(dx, dz);
        if (len == 0 || double.IsNaN(len)) len = 1;
        var px = -dz / len;
        var pz = dx / len;
        return Math.Abs((point.X - a.X) * px + (point.Z - a.Z) * pz);
    }

    private static bool EndsMeet(WallSegment left, WallSegment right) =>
        new[] { right.A, right.B }.Any((point) => Geom.Dist(left.A, point) <= RUN_MEET || Geom.Dist(left.B, point) <= RUN_MEET);

    /// <summary>
    /// Walls on one story that share a straight line, meet end to end, and are already the same height.
    /// A corner is a different run. A short fence on the same line stays out.
    /// </summary>
    public static List<string> WallRun(HouseholdModel model, string wallId)
    {
        var start = model.Walls.FirstOrDefault((wall) => wall.Id == wallId);
        if (start == null) return new List<string>();
        var story = Stories.StoryOf(start.Story);
        var line = model.Walls.Where((wall) =>
        {
            if (Stories.StoryOf(wall.Story) != story) return false;
            if (Math.Abs(wall.Height - start.Height) > RUN_HEIGHT) return false;
            return LineGap(start.A, start.B, wall.A) <= RUN_LINE && LineGap(start.A, start.B, wall.B) <= RUN_LINE;
        }).ToList();
        var ids = new List<string> { start.Id };
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var wall in line)
            {
                if (ids.Contains(wall.Id)) continue;
                var touches = line.Any((other) => ids.Contains(other.Id) && EndsMeet(wall, other));
                if (!touches) continue;
                ids.Add(wall.Id);
                grew = true;
            }
        }
        return ids;
    }

    /// <summary>Instant. The floor under the run does not move.</summary>
    public static BuildingResult<HouseholdModel> TrySetWallRunHeight(HouseholdModel model, string wallId, double height)
    {
        if (!Geom.Finite(height) || height < LIMITS.minHeight || height > LIMITS.maxHeight)
        {
            return Fail("wall-size", $"A wall run sits between {S(LIMITS.minHeight)} and {S(LIMITS.maxHeight)} m");
        }
        var ids = WallRun(model, wallId);
        if (ids.Count == 0) return Fail("not-found", $"No wall {wallId}");
        var next = CloneModel(model);
        var members = new HashSet<string>(ids, StringComparer.Ordinal);
        foreach (var wall in next.Walls)
        {
            if (members.Contains(wall.Id)) wall.Height = height;
        }
        foreach (var opening in next.Openings)
        {
            if (!members.Contains(opening.WallId)) continue;
            var problem = OpeningIssues(next, opening);
            if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        }
        return Ok(next);
    }

    private static List<RoofSpan> RoofsOnStory(HouseholdModel model, double story) =>
        (model.Roofs ?? new List<RoofSpan>()).Where((roof) => Stories.StoryOf(roof.Story) == story).ToList();

    /// <summary>Shingle, slate, or tile on every roof of one story. Other stories stay.</summary>
    public static BuildingResult<HouseholdModel> TrySetStoryRoofCovering(HouseholdModel model, double story, string covering)
    {
        var roofs = RoofsOnStory(model, story);
        if (roofs.Count == 0) return Fail("not-found", "This story has no roof");
        var next = model;
        foreach (var roof in roofs)
        {
            var covered = TrySetRoofCovering(next, roof.Id, covering);
            if (!covered.Ok) return covered;
            next = covered.Value;
            if (covering == "shingle")
            {
                var cleared = TrySetRoofColor(next, roof.Id, null);
                if (!cleared.Ok) return cleared;
                next = cleared.Value;
            }
        }
        return Ok(next);
    }

    /// <summary>A kit color on every roof of one story. Other stories stay.</summary>
    public static BuildingResult<HouseholdModel> TrySetStoryRoofColor(HouseholdModel model, double story, string? color)
    {
        var roofs = RoofsOnStory(model, story);
        if (roofs.Count == 0) return Fail("not-found", "This story has no roof");
        var next = model;
        foreach (var roof in roofs)
        {
            var painted = TrySetRoofColor(next, roof.Id, color);
            if (!painted.Ok) return painted;
            next = painted.Value;
        }
        return Ok(next);
    }

    private static bool IsRoofForm(string? form) => form == null || form == "gable" || form == "shed" || form == "hip" || form == "flat";

    /// <summary>Gable, shed, hip, or flat on every roof of one story. Other stories stay.</summary>
    public static BuildingResult<HouseholdModel> TrySetStoryRoofForm(HouseholdModel model, double story, string? form)
    {
        if (!IsRoofForm(form)) return Fail("roof-covering", "A roof is a gable, a shed, a hip, or flat");
        var roofs = RoofsOnStory(model, story);
        if (roofs.Count == 0) return Fail("not-found", "This story has no roof");
        var next = model;
        foreach (var roof in roofs)
        {
            var formed = TrySetRoofForm(next, roof.Id, form);
            if (!formed.Ok) return formed;
            next = formed.Value;
        }
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TrySetRoofForm(HouseholdModel model, string roofId, string? form)
    {
        if (!IsRoofForm(form)) return Fail("roof-covering", "A roof is a gable, a shed, a hip, or flat");
        if (!model.Roofs.Any((roof) => roof.Id == roofId)) return Fail("not-found", $"No roof {roofId}");
        var next = CloneModel(model);
        var roof = next.Roofs.FirstOrDefault((item) => item.Id == roofId);
        if (roof == null) return Fail("not-found", $"No roof {roofId}");
        var before = Cost.RoofPrice(roof);
        var wasFlat = roof.Form == "flat";
        JsJson.AddKey(roof, "form");
        roof.Form = form;
        if (form == "flat") roof.Rise = 0.16;
        else if (wasFlat) roof.Rise = 1.2;
        Cost.Reprice(roof, Cost.RoofPrice(roof) - before);
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TrySetStairForm(HouseholdModel model, string stairId, string? form)
    {
        var current = model.Stairs.FirstOrDefault((stair) => stair.Id == stairId);
        if (current == null) return Fail("not-found", $"No stair {stairId}");
        var next = CloneModel(model);
        next.Stairs = next.Stairs.Where((stair) => stair.Id != stairId).ToList();
        var stair = current with { };
        JsJson.AddKey(stair, "form");
        stair.Form = form == "return" ? "return" : "straight";
        stair.Run = form == "return" ? 1.8 : 2.2;
        stair.Width = form == "return" ? 1.7 : 0.9;
        stair.Steps = 8;
        var problem = StairIssues(next, stair);
        if (problem != null) return BuildingResult<HouseholdModel>.Failure(problem);
        next.Stairs.Add(stair);
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TrySetExterior(HouseholdModel model, string wallId, string exterior)
    {
        if (exterior != "clapboard" && exterior != "stone" && exterior != "timber" && exterior != "brick")
        {
            return Fail("wall-exterior", "A wall is clapboard, stone, timber, or brick");
        }
        if (!model.Walls.Any((wall) => wall.Id == wallId)) return Fail("not-found", $"No wall {wallId}");
        var next = CloneModel(model);
        var wall = next.Walls.FirstOrDefault((item) => item.Id == wallId);
        if (wall == null) return Fail("not-found", $"No wall {wallId}");
        JsJson.AddKey(wall, "exterior");
        wall.Exterior = exterior;
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryRemoveFurniture(HouseholdModel model, string furnitureId)
    {
        if (!model.Furniture.Any((piece) => piece.Id == furnitureId)) return Fail("not-found", $"No furnishing {furnitureId}");
        var next = CloneModel(model);
        next.Furniture = next.Furniture.Where((piece) => piece.Id != furnitureId).ToList();
        next.Beds.Remove(furnitureId);
        next.Storage.Remove(furnitureId);
        return Ok(next);
    }
}
