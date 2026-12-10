using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim.Deps.Js;
using static Hearth.Core.Sim.Deps.Building.AshLoft;
using static Hearth.Core.Sim.Deps.Building.Geom;
using static Hearth.Core.Sim.Deps.Building.Stories;

namespace Hearth.Core.Sim.Deps.Building;

// TODO(merge): ported by the sim agent from src/building/occupy.ts; replace with Hearth.Core.Building.Occupy.

public sealed class SolidSpan
{
    public double Story;
    public Vec2 A;
    public Vec2 B;
    public double Thickness;
}

public sealed class FloorPlate
{
    public double Story;
    public List<Vec2> Polygon = new();
    public double Top;
}

public sealed class StairPortal
{
    public string Id = "";
    public double FromStory;
    public double ToStory;
    public Vec2 Position;
    public double Rotation;
    public double Run;
    public double Width;
    public double Steps;
    public double FromY;
    public double ToY;
    public Vec2 Foot;
    public Vec2 Land;
}

public sealed class FieldTerrain
{
    public string Id = "";
    public string Kind = "";
    public double X, Z, Radius, Height;
}

public sealed class FieldAddress
{
    public string Id = "";
    public string Name = "";
    public double X, Z;
}

public sealed class WalkField
{
    public string? OmitStructureId;
    public List<SolidSpan> Solids = new();
    public List<FloorPlate> Floors = new();
    public List<StairPortal> Stairs = new();
    public List<FieldTerrain> Terrain = new();
    public List<FieldAddress> Addresses = new();
    public double Foundation;
}

/// <summary>occupy.ts. The walk field is module state, as in the TypeScript.</summary>
public static class Occupy
{
    public const double STEP_HEIGHT = 0.4;
    public const double FLOOR_FINISH = 0.05;
    public const double FLIGHT_TREADS = 8;

    private static WalkField field = new();

    static Occupy()
    {
        SetWalkField(null);
    }

    private static StairPortal AshPortal()
    {
        var stair = ASH_STAIR;
        var yaw = stair.Rotation;
        var reach = stair.Run / 2 + 0.45;
        return new StairPortal
        {
            Id = stair.Id,
            FromStory = 0,
            ToStory = 1,
            Position = stair.Position,
            Rotation = yaw,
            Run = stair.Run,
            Width = stair.Width,
            Steps = stair.Steps,
            FromY = FinishedFloorY(0, ASH_WALL_TOP),
            ToY = AshSlabTop(),
            Foot = YawPoint(stair.Position, yaw, -reach, 0),
            Land = YawPoint(stair.Position, yaw, reach, 0),
        };
    }

    private static WalkField WithAshLoft(WalkField b)
    {
        if (b.Stairs.Any((stair) => stair.Id == ASH_STAIR_ID)) return b;
        var solids = AshUpperWalls().Select((wall) => new SolidSpan { Story = 1, A = wall.A, B = wall.B, Thickness = wall.Thickness }).ToList();
        foreach (var rail in AshStairRails()) solids.Add(new SolidSpan { Story = 1, A = rail.A, B = rail.B, Thickness = 0.06 });
        foreach (var s in AshLoftSolids()) solids.Add(new SolidSpan { Story = s.Story, A = s.A, B = s.B, Thickness = s.Thickness });
        return new WalkField
        {
            OmitStructureId = b.OmitStructureId,
            Terrain = b.Terrain,
            Addresses = b.Addresses,
            Foundation = b.Foundation,
            Floors = b.Floors.Concat(new[] { new FloorPlate { Story = 1, Polygon = AshLoftPolygon(), Top = AshSlabTop() } }).ToList(),
            Stairs = b.Stairs.Concat(new[] { AshPortal() }).ToList(),
            Solids = b.Solids.Concat(solids).ToList(),
        };
    }

    public static void SetWalkField(WalkField? next)
    {
        field = WithAshLoft(next ?? new WalkField());
    }

    public static WalkField GetWalkField() => field;

    public static string? OmittedStructure() => field.OmitStructureId;

    private static Vec2 YawPoint(Vec2 origin, double yaw, double lx, double lz) =>
        new(origin.X + lx * Math.Cos(yaw) + lz * Math.Sin(yaw), origin.Z - lx * Math.Sin(yaw) + lz * Math.Cos(yaw));

    private static List<(Vec2 A, Vec2 B)> SolidSpans(WallSegment wall, List<(double Along, double Width)> doors)
    {
        var length = Dist(wall.A, wall.B);
        if (length == 0 || double.IsNaN(length)) length = 1;
        var ordered = doors.ToList();
        JsMath.StableSort(ordered, (l, r) => l.Along - r.Along);
        var spans = new List<(Vec2, Vec2)>();
        double cursor = 0;
        Vec2 At(double along) => new(wall.A.X + ((wall.B.X - wall.A.X) * along) / length, wall.A.Z + ((wall.B.Z - wall.A.Z) * along) / length);
        foreach (var door in ordered)
        {
            if (door.Along > cursor + 0.08) spans.Add((At(cursor), At(door.Along)));
            cursor = Math.Max(cursor, door.Along + door.Width);
        }
        if (cursor < length - 0.08) spans.Add((At(cursor), At(length)));
        return spans;
    }

    private static StairPortal PortalFor(HouseholdModel model, StairRun stair)
    {
        var fromStory = StoryOf(stair.Story);
        var toStory = DestinationStory(stair);
        var ends = StairEnds(stair);
        return new StairPortal
        {
            Id = stair.Id,
            FromStory = fromStory,
            ToStory = toStory,
            Position = LocalToCity(model.CityAnchor, stair.Position),
            Rotation = stair.Rotation + model.CityAnchor.Yaw,
            Run = stair.Run,
            Width = stair.Width,
            Steps = Math.Max(1, stair.Steps),
            FromY = StorySurfaceY(model, fromStory),
            ToY = StorySurfaceY(model, toStory),
            Foot = LocalToCity(model.CityAnchor, ends.Foot),
            Land = LocalToCity(model.CityAnchor, ends.Land),
        };
    }

    public static double TreadAlong(StairPortal stair, double t)
    {
        var reach = stair.Run / 2 + 0.45;
        var total = reach * 2;
        var start = 0.45 / total;
        var end = 1 - start;
        if (t <= start) return 0;
        if (t >= end) return 1;
        return (t - start) / (end - start);
    }

    public static double TreadHeight(double fromY, double toY, double steps, double along)
    {
        if (along <= 0) return fromY;
        if (along >= 1) return toY;
        var count = Math.Max(1, steps);
        var index = Math.Min(count - 1, Math.Floor(along * count));
        return fromY + ((index + 1) * (toY - fromY)) / count;
    }

    public static WalkField FieldFromModel(HouseholdModel model)
    {
        var solids = new List<SolidSpan>();
        foreach (var wall in model.Walls)
        {
            var doors = model.Openings
                .Where((opening) => opening.WallId == wall.Id && opening.Kind == "door")
                .Select((opening) => (opening.Along, opening.Width)).ToList();
            foreach (var span in SolidSpans(wall, doors))
            {
                solids.Add(new SolidSpan
                {
                    Story = StoryOf(wall.Story),
                    A = LocalToCity(model.CityAnchor, span.A),
                    B = LocalToCity(model.CityAnchor, span.B),
                    Thickness = wall.Thickness,
                });
            }
        }
        if (model.AdoptedStructureId == "ash-house" && model.Stairs.Any((stair) => stair.Id == ASH_STAIR_ID))
            foreach (var s in AshLoftSolids()) solids.Add(new SolidSpan { Story = s.Story, A = s.A, B = s.B, Thickness = s.Thickness });
        foreach (var stair in model.Stairs)
        {
            var from = StoryOf(stair.Story);
            var to = DestinationStory(stair);
            var upper = Math.Max(from, to);
            if (!(model.Floors ?? new()).Any((floor) => StoryOf(floor.Story) == upper)) continue;
            foreach (var rail in StairGuardRails(stair, to >= from))
            {
                solids.Add(new SolidSpan
                {
                    Story = upper,
                    A = LocalToCity(model.CityAnchor, rail.A),
                    B = LocalToCity(model.CityAnchor, rail.B),
                    Thickness = 0.06,
                });
            }
        }
        var floors = new List<FloorPlate>();
        foreach (var span in model.Floors ?? new())
        {
            var story = StoryOf(span.Story);
            floors.Add(new FloorPlate
            {
                Story = story,
                Polygon = FloorPolygon(span).Select((point) => LocalToCity(model.CityAnchor, point)).ToList(),
                Top = CanonicalFloorY(story),
            });
        }
        var stories = new List<double>();
        foreach (var wall in model.Walls)
        {
            var s = StoryOf(wall.Story);
            if (!stories.Contains(s)) stories.Add(s);
        }
        foreach (var story in stories)
        {
            foreach (var room in Rooms.DeriveRooms(model, story))
            {
                floors.Add(new FloorPlate
                {
                    Story = story,
                    Polygon = room.Polygon.Select((point) => LocalToCity(model.CityAnchor, point)).ToList(),
                    Top = FinishedFloorY(story, GroundWallTop(model)),
                });
            }
        }
        return new WalkField
        {
            OmitStructureId = model.AdoptedStructureId,
            Solids = solids,
            Floors = floors,
            Stairs = model.Stairs.Select((stair) => PortalFor(model, stair)).ToList(),
            Terrain = (model.Terrain ?? new()).Select((patch) => new FieldTerrain { Id = patch.Id, Kind = patch.Kind, X = patch.X, Z = patch.Z, Radius = patch.Radius, Height = patch.Height }).ToList(),
            Addresses = (model.Addresses ?? new()).Select((claim) => new FieldAddress { Id = claim.Id, Name = claim.Name, X = claim.X, Z = claim.Z }).ToList(),
            Foundation = model.Foundation == null || model.Foundation.IsCleared ? 0 : model.Foundation.Height,
        };
    }

    public static void PublishModel(HouseholdModel? model)
    {
        var placed = model != null &&
            model.Walls.Count + (model.Terrain?.Count ?? 0) + (model.Addresses?.Count ?? 0) + (model.Floors?.Count ?? 0) + model.Stairs.Count > 0;
        SetWalkField(placed && model != null ? FieldFromModel(model) : null);
    }

    private static bool HitsSpan(SolidSpan span, Vec2 point, double radius) =>
        DistToSegment(span.A, span.B, point) <= span.Thickness / 2 + radius;

    public static StairPortal? OnStair(Vec2 point, double story)
    {
        foreach (var stair in field.Stairs)
        {
            if (stair.FromStory != story && stair.ToStory != story) continue;
            var dx = point.X - stair.Position.X;
            var dz = point.Z - stair.Position.Z;
            var c = Math.Cos(-stair.Rotation);
            var s = Math.Sin(-stair.Rotation);
            var lx = dx * c + dz * s;
            var lz = -dx * s + dz * c;
            if (Math.Abs(lx) <= stair.Run / 2 + 0.2 && Math.Abs(lz) <= stair.Width / 2 + 0.15) return stair;
        }
        return null;
    }

    public static bool LiveBlocked(Vec2 point, double story, double radius = 0)
    {
        if (story != 0)
        {
            var inside = false;
            foreach (var plate in field.Floors)
                if (plate.Story == story && PointInPolygon(point, plate.Polygon)) { inside = true; break; }
            var stair = OnStair(point, story);
            if (!inside && stair == null) return true;
        }
        foreach (var span in field.Solids)
        {
            if (span.Story != story) continue;
            if (HitsSpan(span, point, radius)) return true;
        }
        return false;
    }

    public static double TerrainHeight(double x, double z)
    {
        double height = 0;
        foreach (var patch in field.Terrain)
        {
            var distance = JsMath.Hypot(x - patch.X, z - patch.Z);
            if (distance > patch.Radius) continue;
            var edge = distance / patch.Radius;
            if (patch.Kind == "terrace")
            {
                if (edge < 0.82) height += patch.Height;
                else height += patch.Height * ((1 - edge) / 0.18);
            }
            else height += patch.Height * Math.Cos((edge * Math.PI) / 2);
        }
        return height;
    }

    public static bool HeightStepBlocked(Vec2 from, Vec2 to)
    {
        if (field.Terrain.Count == 0) return false;
        return Math.Abs(TerrainHeight(to.X, to.Z) - TerrainHeight(from.X, from.Z)) > STEP_HEIGHT;
    }

    public static double FoundationAt(double x, double z)
    {
        if (field.Foundation <= 0) return 0;
        var home = field.Floors.FirstOrDefault((plate) => plate.Story == 1);
        if (home != null && PointInPolygon(new Vec2(x, z), home.Polygon)) return field.Foundation;
        if (field.Floors.Any((plate) => plate.Story == 0 && PointInPolygon(new Vec2(x, z), plate.Polygon))) return field.Foundation;
        foreach (var span in field.Solids)
        {
            if (span.Story != 0) continue;
            if (HitsSpan(span, new Vec2(x, z), 1.4)) return field.Foundation;
        }
        return 0;
    }

    private static double Progress(StairPortal stair, Vec2 point)
    {
        var dx = stair.Land.X - stair.Foot.X;
        var dz = stair.Land.Z - stair.Foot.Z;
        var len2 = dx * dx + dz * dz;
        if (len2 == 0) len2 = 1;
        return ((point.X - stair.Foot.X) * dx + (point.Z - stair.Foot.Z) * dz) / len2;
    }

    /// <summary>Reaching the last tread changes story in place; walking back down returns to the lower floor.</summary>
    public static double? ApplyStairStep(double x, double z, double? personStory)
    {
        var story = personStory ?? 0;
        var stair = OnStair(new Vec2(x, z), story);
        if (stair == null) return personStory;
        var along = TreadAlong(stair, Progress(stair, new Vec2(x, z)));
        var last = (Math.Max(1, stair.Steps) - 1) / Math.Max(1, stair.Steps);
        if (story == stair.FromStory && along >= last) return stair.ToStory;
        if (story == stair.ToStory && along <= last - 1.5 / Math.Max(1, stair.Steps)) return stair.FromStory;
        return personStory;
    }

    public static double? PlateTopAt(double x, double z, double story)
    {
        foreach (var plate in field.Floors)
        {
            if (plate.Story != story) continue;
            if (PointInPolygon(new Vec2(x, z), plate.Polygon)) return plate.Top;
        }
        return null;
    }

    public static double? StairVisual(double x, double z, double story)
    {
        var stair = OnStair(new Vec2(x, z), story);
        if (stair == null) return null;
        var t = Math.Max(0, Math.Min(1, Progress(stair, new Vec2(x, z))));
        return TreadHeight(stair.FromY, stair.ToY, stair.Steps, TreadAlong(stair, t));
    }
}
