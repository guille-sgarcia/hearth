using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

public sealed record FloorPlate(double Story, List<Vec2> Polygon, double Top);

public sealed record StairPortal
{
    public string Id { get; init; } = "";
    public double FromStory { get; init; }
    public double ToStory { get; init; }
    public Vec2 Position { get; init; }
    public double Rotation { get; init; }
    public double Run { get; init; }
    public double Width { get; init; }
    public double Steps { get; init; }
    /// <summary>Finished floor at the foot of the run.</summary>
    public double FromY { get; init; }
    /// <summary>Finished floor at the top of the run. The last tread is flush with this.</summary>
    public double ToY { get; init; }
    public Vec2 Foot { get; init; }
    public Vec2 Land { get; init; }
}

public sealed record FieldTerrain(string Id, string Kind, double X, double Z, double Radius, double Height);

public sealed record FieldAddress(string Id, string Name, double X, double Z);

public sealed record WalkField
{
    public HashSet<string> OmitStructures { get; init; } = new();
    public Dictionary<string, Hearth.Core.Sim.PlotDoor> Entries { get; } = new();
    public List<WalkField>? Lots { get; init; }
    /// <summary>The layout pieces the shell carries itself (<see cref="HouseholdModel.Builtins"/>), whose baked footprints go.</summary>
    public HashSet<string>? OmitPieces { get; init; }
    public List<SolidSpan> Solids { get; init; } = new();
    /// <summary>The solids that are walls (no furniture, no rails): what stops a look as well as a step.</summary>
    public List<SolidSpan> Walls { get; init; } = new();
    /// <summary>What a happening has on the Green now (<see cref="Hearth.Core.Sim.OnTheGreen"/>), and the ground it takes. Not among the solids: those belong to houses, and lift whoever is near onto a foundation.</summary>
    public List<Hearth.Core.Sim.Standing> Standing { get; init; } = new();
    public List<SolidSpan> StandingSolids { get; init; } = new();
    public List<FloorPlate> Floors { get; init; } = new();
    public List<StairPortal> Stairs { get; init; } = new();
    public List<FieldTerrain> Terrain { get; init; } = new();
    public List<FieldAddress> Addresses { get; init; } = new();
    public double Foundation { get; init; }
    /// <summary>The Bellows stands (<see cref="Hearth.Core.Sim.ClubPlan"/>): the played lane, not the parity world.</summary>
    public bool Club { get; init; }
}

/// <summary>A walker the stair can move between stories.</summary>
public sealed class StairWalker
{
    public double X { get; set; }
    public double Z { get; set; }
    public double? Story { get; set; }
}

/// <summary>
/// occupy.ts. The walk field is module state in the TypeScript (one per process); here it is a
/// static field with the same lifetime.
/// </summary>
public static class Occupy
{
    public const double STORY_HEIGHT = Stories.STORY_HEIGHT;
    public const double STEP_HEIGHT = 0.4;
    /// <summary>Top of a kit floor tile above the story plane. Stairs meet this, not the plane.</summary>
    public const double FLOOR_FINISH = 0.05;
    /// <summary>Treads in the straight and return kits. The walker uses the same count the mesh draws.</summary>
    public const double FLIGHT_TREADS = 8;

    static WalkField published = new();
    [ThreadStatic] static WalkField? preview;
    static WalkField field => preview ?? published;

    // Build checks and the moving van try layouts that must never appear in
    // the renderer, another thread's routes, or the next simulation step.
    internal static T Preview<T>(HouseholdModel model, Func<T> inspect)
    {
        var previous = preview;
        var next = FieldFromModel(model);
        next = next with { OmitPieces = next.OmitPieces ?? new HashSet<string>() };
        next.OmitPieces.Add(Hearth.Core.Sim.Layout.UNDRAWN);
        if (Hearth.Core.Sim.HomePlots.Entrance(model) is { } entry) next.Entries[model.ResidencePlaceId] = entry;
        preview = WithAshLoft(next);
        try { return Hearth.Core.Sim.Grid.InPreview(inspect); }
        finally { preview = previous; }
    }

    static Occupy()
    {
        SetWalkField(null);
    }

    private static StairPortal AshPortal()
    {
        var stair = AshLoft.ASH_STAIR;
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
            FromY = Stories.FinishedFloorY(0, AshLoft.ASH_WALL_TOP),
            ToY = AshLoft.AshSlabTop(),
            Foot = YawPoint(stair.Position, yaw, -reach, 0),
            Land = YawPoint(stair.Position, yaw, reach, 0),
        };
    }

    /// <summary>The playable Ash loft stays walkable until the edited shell carries the same stair.</summary>
    private static WalkField WithAshLoft(WalkField @base)
    {
        if (@base.Stairs.Any((stair) => stair.Id == AshLoft.ASH_STAIR.Id)) return @base;
        var solids = AshLoft.AshUpperWalls().Select((wall) => new SolidSpan(1, wall.A, wall.B, wall.Thickness)).ToList();
        var walls = solids.ToList();
        // The railing round the stair hole, so no one walks off the loft floor into it.
        foreach (var rail in AshLoft.AshStairRails()) solids.Add(new SolidSpan(1, rail.A, rail.B, 0.06));
        solids.AddRange(AshLoft.AshLoftSolids());
        return @base with
        {
            Floors = @base.Floors.Append(new FloorPlate(1, AshLoft.AshLoftPolygon(), AshLoft.AshSlabTop())).ToList(),
            Stairs = @base.Stairs.Append(AshPortal()).ToList(),
            Solids = @base.Solids.Concat(solids).ToList(),
            Walls = @base.Walls.Concat(walls).ToList(),
        };
    }

    public static void SetWalkField(WalkField? next) => published = WithAshLoft(next ?? new WalkField());

    /// <summary>The same ground with these things on it. A new field, so that every answer kept about the old one goes.</summary>
    internal static void PutUp(List<Hearth.Core.Sim.Standing> standing, List<SolidSpan> solids) =>
        published = published with { Standing = standing, StandingSolids = solids };

    public static WalkField WalkField() => field;

    public static HashSet<string> OmittedStructures() => field.OmitStructures;

    public static IReadOnlyCollection<string>? OmittedPieces() => field.OmitPieces;

    /// <summary>
    /// How much smaller than its footprint a piece blocks walking, each side: a body may brush a piece's
    /// edge, and a use spot (half the depth and <c>0.47</c> m out) stays clear of the body radius.
    /// </summary>
    public const double PIECE_CLEARANCE = 0.06;

    /// <summary>Whether a piece stands in the way of a walker: everything on the floor, not rugs, what hangs on a wall or what stands on a table.</summary>
    public static bool Blocks(FurniturePiece piece) => Catalog.MountOf(piece) is not ("flat" or "wall" or "top" or "ceiling");

    /// <summary>A piece's footprint as a solid span (a capsule along its long side), shrunk by the clearance, in house-local metres.</summary>
    public static (Vec2 A, Vec2 B, double Thickness) PieceSpan(FurniturePiece piece, double clearance = PIECE_CLEARANCE)
    {
        var w = Math.Max(0.1, piece.Footprint.Width - clearance * 2);
        var d = Math.Max(0.1, piece.Footprint.Depth - clearance * 2);
        var c = Math.Cos(piece.Rotation);
        var s = Math.Sin(piece.Rotation);
        // Local x is (cos, -sin) and local z (sin, cos), as the footprint's corners turn.
        var (ux, uz, half, thick) = w >= d ? (c, -s, (w - d) / 2, d) : (s, c, (d - w) / 2, w);
        return (new Vec2(piece.Position.X - ux * half, piece.Position.Z - uz * half), new Vec2(piece.Position.X + ux * half, piece.Position.Z + uz * half), thick);
    }

    private static Vec2 YawPoint(Vec2 origin, double yaw, double lx, double lz) =>
        new(origin.X + lx * Math.Cos(yaw) + lz * Math.Sin(yaw), origin.Z - lx * Math.Sin(yaw) + lz * Math.Cos(yaw));

    private static List<(Vec2 A, Vec2 B)> SolidSpans(WallSegment wall, List<(double Along, double Width)> doors)
    {
        var length = Geom.Dist(wall.A, wall.B);
        if (length == 0 || double.IsNaN(length)) length = 1;
        var ordered = doors.ToList();
        JsMath.StableSort(ordered, (left, right) => left.Along - right.Along);
        var spans = new List<(Vec2 A, Vec2 B)>();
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
        var fromStory = Stories.StoryOf(stair.Story);
        var toStory = Stories.DestinationStory(stair);
        var ends = Stories.StairEnds(stair);
        return new StairPortal
        {
            Id = stair.Id,
            FromStory = fromStory,
            ToStory = toStory,
            Position = Geom.LocalToCity(model.CityAnchor, stair.Position),
            // (In the city, like its position: the house's own turn on the lane added to the stair's.)
            Rotation = stair.Rotation + model.CityAnchor.Yaw,
            Run = stair.Run,
            Width = stair.Width,
            Steps = Math.Max(1, stair.Steps),
            FromY = Stories.StorySurfaceY(model, fromStory),
            ToY = Stories.StorySurfaceY(model, toStory),
            Foot = Geom.LocalToCity(model.CityAnchor, ends.Foot),
            Land = Geom.LocalToCity(model.CityAnchor, ends.Land),
        };
    }

    /// <summary>0 at the nosing of the first tread, 1 at the back of the last. The foot and landing sit outside that.</summary>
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

    /// <summary>Top of the tread under `along`, flush with the upper floor on the last step.</summary>
    public static double TreadHeight(double fromY, double toY, double steps, double along)
    {
        if (along <= 0) return fromY;
        if (along >= 1) return toY;
        var count = Math.Max(1, steps);
        var index = Math.Min(count - 1, Math.Floor(along * count));
        return fromY + ((index + 1) * (toY - fromY)) / count;
    }

    /// <summary>City-space obstacles, floors, and stair landings for one shell.</summary>
    public static WalkField FieldFromModel(HouseholdModel model)
    {
        var solids = new List<SolidSpan>();
        foreach (var wall in model.Walls)
        {
            var doors = model.Openings
                .Where((opening) => opening.WallId == wall.Id && opening.Kind == "door")
                .Select(LaneOpenings.Passage)
                .ToList();
            foreach (var span in SolidSpans(wall, doors))
            {
                solids.Add(new SolidSpan(Stories.StoryOf(wall.Story), Geom.LocalToCity(model.CityAnchor, span.A), Geom.LocalToCity(model.CityAnchor, span.B), wall.Thickness));
            }
        }
        var walls = solids.ToList();
        // The adopted Ash House keeps its loft's furniture where the authored loft has it, until the shell takes it in.
        if (model.AdoptedStructureId == "ash-house" && model.Stairs.Any((stair) => stair.Id == AshLoft.ASH_STAIR.Id)) solids.AddRange(AshLoft.AshLoftSolids(model.Builtins));
        // Pieces stand in the way: people walk round them, not through them.
        foreach (var piece in model.Furniture)
        {
            if (!Blocks(piece)) continue;
            var span = PieceSpan(piece);
            solids.Add(new SolidSpan(Stories.StoryOf(piece.Story), Geom.LocalToCity(model.CityAnchor, span.A), Geom.LocalToCity(model.CityAnchor, span.B), span.Thickness));
        }
        foreach (var stair in model.Stairs)
        {
            var from = Stories.StoryOf(stair.Story);
            var to = Stories.DestinationStory(stair);
            var upper = Math.Max(from, to);
            if (!(model.Floors ?? new List<FloorSpan>()).Any((floor) => Stories.StoryOf(floor.Story) == upper)) continue;
            foreach (var rail in Stories.StairGuardRails(stair, to >= from))
            {
                solids.Add(new SolidSpan(upper, Geom.LocalToCity(model.CityAnchor, rail.A), Geom.LocalToCity(model.CityAnchor, rail.B), 0.06));
            }
        }
        var floors = new List<FloorPlate>();
        foreach (var span in model.Floors ?? new List<FloorSpan>())
        {
            var story = Stories.StoryOf(span.Story);
            floors.Add(new FloorPlate(story, Stories.FloorPolygon(span).Select((point) => Geom.LocalToCity(model.CityAnchor, point)).ToList(), Stories.CanonicalFloorY(story)));
        }
        var stories = new List<double>();
        foreach (var wall in model.Walls)
        {
            var story = Stories.StoryOf(wall.Story);
            if (!stories.Contains(story)) stories.Add(story);
        }
        foreach (var story in stories)
        {
            // (Ground-story rooms too: their tiled floor stands the finished floor above the lot, and a person
            // in a built room stands on it, not on the lot under it.)
            foreach (var room in Rooms.DeriveRooms(model, story))
            {
                floors.Add(new FloorPlate(story, room.Polygon.Select((point) => Geom.LocalToCity(model.CityAnchor, point)).ToList(), Stories.FinishedFloorY(story, Stories.GroundWallTop(model))));
            }
        }
        return new WalkField
        {
            OmitStructures = model.AdoptedStructureId is { } id ? new() { id } : new(),
            OmitPieces = model.AdoptedStructureId != null && model.Builtins is { Count: > 0 } taken ? new HashSet<string>(taken) : null,
            Solids = solids,
            Walls = walls,
            Floors = floors,
            Stairs = model.Stairs.Select((stair) => PortalFor(model, stair)).ToList(),
            Terrain = (model.Terrain ?? new List<TerrainPatch>()).Select((patch) => new FieldTerrain(patch.Id, patch.Kind, patch.X, patch.Z, patch.Radius, patch.Height)).ToList(),
            Addresses = (model.Addresses ?? new List<AddressClaim>()).Select((claim) => new FieldAddress(claim.Id, claim.Name, claim.X, claim.Z)).ToList(),
            Foundation = model.Foundation?.Height ?? 0,
        };
    }

    public static bool Placed(HouseholdModel model) => model.AdoptedStructureId != null ||
        model.Walls.Count + (model.Terrain?.Count ?? 0) + (model.Addresses?.Count ?? 0) + (model.Floors?.Count ?? 0) + model.Stairs.Count > 0;

    public static void PublishModel(HouseholdModel? model, bool ashBath = false, bool openLawn = false) =>
        PublishModels(model != null && Placed(model) ? new[] { model } : Array.Empty<HouseholdModel>(), ashBath, openLawn);

    public static void PublishModels(IEnumerable<HouseholdModel> models, bool ashBath, bool openLawn, bool club = false)
    {
        var placed = models.ToList();
        var lots = placed.Select(FieldFromModel).ToList();
        var next = lots.Count == 1 ? lots[0] : new WalkField
        {
            Lots = lots,
            OmitStructures = lots.SelectMany(l => l.OmitStructures).ToHashSet(),
            OmitPieces = lots.Where(l => l.OmitPieces != null).SelectMany(l => l.OmitPieces!).ToHashSet(),
            Solids = lots.SelectMany(l => l.Solids).ToList(),
            Walls = lots.SelectMany(l => l.Walls).ToList(),
            Floors = lots.SelectMany(l => l.Floors).ToList(),
            Stairs = lots.SelectMany(l => l.Stairs).ToList(),
            Terrain = lots.SelectMany(l => l.Terrain).ToList(),
            Addresses = lots.SelectMany(l => l.Addresses).ToList(),
        };
        foreach (var shell in placed)
            if (Hearth.Core.Sim.HomePlots.Entrance(shell) is { } entry) next.Entries[shell.ResidencePlaceId] = entry;
        if (openLawn) next = next with { OmitPieces = new HashSet<string>(next.OmitPieces ?? new HashSet<string>()) { Hearth.Core.Sim.Layout.UNDRAWN } };
        if (club) next = Hearth.Core.Sim.ClubPlan.Close(next);
        SetWalkField(ashBath ? AshBath.Close(next) : next);
    }

    private static bool HitsSpan(SolidSpan span, Vec2 point, double radius)
    {
        var reach = span.Thickness / 2 + radius;
        // Well outside the span's box is outside the span: path smoothing asks this of every span, every 10 cm.
        var far = reach + 1e-6;
        if ((point.X < span.A.X - far && point.X < span.B.X - far) || (point.X > span.A.X + far && point.X > span.B.X + far)) return false;
        if ((point.Z < span.A.Z - far && point.Z < span.B.Z - far) || (point.Z > span.A.Z + far && point.Z > span.B.Z + far)) return false;
        return Geom.DistToSegment(span.A, span.B, point) <= reach;
    }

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

    // Sampling every five centimetres along a path used to visit every solid in
    // every house. Index the whole published field, including neighbouring lots.
    // Clamp outlying coordinates into the edge buckets so no span is lost.
    sealed class NearbySolids
    {
        public const double Margin = 0.5;
        readonly Dictionary<int, List<SolidSpan>> cells = new();
        public readonly List<SolidSpan> Source;
        static int Cell(double v) => (int)Math.Floor(Math.Clamp(v, -256, 256) / 2);
        static int Key(int x, int z) => x + z * 257;

        public NearbySolids(List<SolidSpan> solids)
        {
            Source = solids;
            foreach (var span in solids)
            {
                var pad = span.Thickness / 2 + Margin + 1e-6;
                var right = Cell(Math.Max(span.A.X, span.B.X) + pad);
                var bottom = Cell(Math.Max(span.A.Z, span.B.Z) + pad);
                for (int z = Cell(Math.Min(span.A.Z, span.B.Z) - pad); z <= bottom; z++)
                    for (int x = Cell(Math.Min(span.A.X, span.B.X) - pad); x <= right; x++)
                    {
                        var key = Key(x, z);
                        if (!cells.TryGetValue(key, out var list)) cells[key] = list = new();
                        list.Add(span);
                    }
            }
        }

        public List<SolidSpan>? At(Vec2 point) => cells.GetValueOrDefault(Key(Cell(point.X), Cell(point.Z)));
    }

    [ThreadStatic] static NearbySolids? liveSolids;
    [ThreadStatic] static NearbySolids? previewSolids;

    /// <summary>True when the city point cannot be stepped on at this story.</summary>
    public static bool LiveBlocked(Vec2 point, double story, double radius = 0)
    {
        if (story != 0)
        {
            var inside = false;
            foreach (var plate in field.Floors) if (plate.Story == story && Geom.PointInPolygon(point, plate.Polygon)) { inside = true; break; }
            if (!inside && OnStair(point, story) == null) return true;
        }
        var solids = field.Solids;
        if (radius <= NearbySolids.Margin && solids.Count >= 16)
        {
            ref var index = ref (preview == null ? ref liveSolids : ref previewSolids);
            if (index?.Source != solids) index = new NearbySolids(solids);
            if (index.At(point) is not { } near) return false;
            solids = near;
        }
        foreach (var span in solids)
        {
            if (span.Story != story) continue;
            if (HitsSpan(span, point, radius)) return true;
        }
        if (story != 0) return false;
        foreach (var span in field.StandingSolids) if (HitsSpan(span, point, radius)) return true;
        return field.Club && Hearth.Core.Sim.ClubPlan.Blocks(point, radius);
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
            else
            {
                height += patch.Height * Math.Cos((edge * Math.PI) / 2);
            }
        }
        return height;
    }

    public static bool HeightStepBlocked(Vec2 from, Vec2 to) =>
        Math.Abs(TerrainHeight(to.X, to.Z) - TerrainHeight(from.X, from.Z)) > STEP_HEIGHT;

    public static double FoundationAt(double x, double z)
    {
        if (field.Lots == null) return FoundationAt(field, x, z);
        foreach (var lot in field.Lots)
            if (FoundationAt(lot, x, z) is > 0 and var height) return height;
        return 0;
    }

    static double FoundationAt(WalkField field, double x, double z)
    {
        if (field.Foundation <= 0) return 0;
        var home = field.Floors.FirstOrDefault((plate) => plate.Story == 1);
        if (home != null && Geom.PointInPolygon(new Vec2(x, z), home.Polygon)) return field.Foundation;
        if (field.Floors.Any((plate) => plate.Story == 0 && Geom.PointInPolygon(new Vec2(x, z), plate.Polygon))) return field.Foundation;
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
        if (len2 == 0 || double.IsNaN(len2)) len2 = 1;
        return ((point.X - stair.Foot.X) * dx + (point.Z - stair.Foot.Z) * dz) / len2;
    }

    /// <summary>
    /// Reaching the last tread, which is flush with the upper floor, changes story
    /// in place. Walking back down past the top treads returns to the lower floor.
    /// </summary>
    public static void ApplyStairStep(StairWalker person)
    {
        var story = person.Story ?? 0;
        var stair = OnStair(new Vec2(person.X, person.Z), story);
        if (stair == null) return;
        var along = TreadAlong(stair, Progress(stair, new Vec2(person.X, person.Z)));
        var last = (Math.Max(1, stair.Steps) - 1) / Math.Max(1, stair.Steps);
        if (story == stair.FromStory && along >= last) person.Story = stair.ToStory;
        // Going down, the person is on the lower story's flight once below the top treads (a tread
        // short of where going up switches, so the two never flap).
        else if (story == stair.ToStory && along <= last - 1.5 / Math.Max(1, stair.Steps)) person.Story = stair.FromStory;
    }

    /// <summary>
    /// The tread under the feet of somebody on a flight, or null: they are on none, or only pass underneath it. They are on it when they
    /// are on their way to the other floor (<paramref name="climbing"/>), or when it is a step from where their feet were last.
    /// </summary>
    public static double? TreadUnder(double x, double z, double story, double last, bool climbing) =>
        StairVisual(x, z, story) is { } tread && (climbing || Math.Abs(tread - last) < 0.5) ? tread : null;

    public static double? PlateTopAt(double x, double z, double story)
    {
        foreach (var plate in field.Floors)
        {
            if (plate.Story != story) continue;
            if (Geom.PointInPolygon(new Vec2(x, z), plate.Polygon)) return plate.Top;
        }
        return null;
    }

    /// <summary>
    /// Height of the tread under the point. The flight starts on the lower finished
    /// floor and the last tread is the upper finished floor, so neither end floats
    /// or sinks into the slab. Heights are the tread tops, not a ramp between them.
    /// </summary>
    public static double? StairVisual(double x, double z, double story)
    {
        var stair = OnStair(new Vec2(x, z), story);
        if (stair == null) return null;
        var t = Math.Max(0, Math.Min(1, Progress(stair, new Vec2(x, z))));
        return TreadHeight(stair.FromY, stair.ToY, stair.Steps, TreadAlong(stair, t));
    }
}
