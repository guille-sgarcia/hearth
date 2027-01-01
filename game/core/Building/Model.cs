using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

// Household shell edited inside the continuous city (model.ts).
// Coordinates are meters. X and Z are the ground plane, Y is up.
// `cityAnchor` places the shell in the same space the resident walks.
// There is no lot id and no scene to load.
//
// String unions (Exterior, FurnitureKind, ...) stay strings so a save reads and writes the same JSON,
// and the validators can refuse a value outside the union, as the TypeScript does at run time.

public readonly record struct Vec2(double X, double Z);

public sealed record CityAnchor : JsonRecord
{
    public double X { get; set; }
    public double Z { get; set; }
    public double Yaw { get; set; }

    public CityAnchor() { }

    public CityAnchor(double x, double z, double yaw)
    {
        X = x;
        Z = z;
        Yaw = yaw;
    }
}

/// <summary>Things the purse is charged for. `Paid` is the marks already taken for it.</summary>
public interface IPaid
{
    double? Paid { get; set; }
    double? Transferred { get; set; }
}

public sealed record WallSegment : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public Vec2 A { get; set; }
    public Vec2 B { get; set; }
    public double Thickness { get; set; }
    public double Height { get; set; }
    /// <summary>Missing means clapboard. Stone is the other street-facing skin.</summary>
    public string? Exterior { get; set; }
    /// <summary>Missing means the ground story.</summary>
    public double? Story { get; set; }
    /// <summary>Missing means plaster.</summary>
    public string? Interior { get; set; }
    /// <summary>Marks already taken from the purse for this wall. A kept city wall is 0.</summary>
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

public sealed record Opening : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public string WallId { get; set; } = "";
    /// <summary>'door' or 'window'.</summary>
    public string Kind { get; set; } = "";
    /// <summary>Meters from endpoint `a` to the near jamb.</summary>
    public double Along { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    /// <summary>Meters from the floor. Doors sit on the floor.</summary>
    public double Sill { get; set; }
    /// <summary>Glazed is the paneled door. Plank is boarded. Sash is the multi-pane window. Casement is two tall lights.</summary>
    public string? Style { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

public sealed record Footprint : JsonRecord
{
    public double Width { get; set; }
    public double Depth { get; set; }

    public Footprint() { }

    public Footprint(double width, double depth)
    {
        Width = width;
        Depth = depth;
    }
}

/// <summary>
/// A walkable floor the player placed. `a` and `b` are opposite corners, in
/// household-local meters. Story 0 is the ground floor. Story 2 is the third.
/// </summary>
public sealed record FloorSpan : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public Vec2 A { get; set; }
    public Vec2 B { get; set; }
    public double? Story { get; set; }
    public string? Finish { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

/// <summary>
/// A gable along `a` to `b`. The ridge is centered across `depth`.
/// `eave` is the height where the slopes meet the walls.
/// </summary>
public sealed record RoofSpan : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public Vec2 A { get; set; }
    public Vec2 B { get; set; }
    public double Depth { get; set; }
    public double Rise { get; set; }
    public double Eave { get; set; }
    public string Covering { get; set; } = "";
    /// <summary>Original kit color on the slope. Tile uses the floor tile; grout is its darker pair.</summary>
    public string? Color { get; set; }
    /// <summary>A stack on the ridge.</summary>
    public bool? Chimney { get; set; }
    /// <summary>Missing means a gable. A shed has one slope. A hip brings the ends in.</summary>
    public string? Form { get; set; }
    /// <summary>A windowed box breaking the slope.</summary>
    public bool? Dormer { get; set; }
    /// <summary>Missing means the ground story. The eave rises with the story under it.</summary>
    public double? Story { get; set; }
    /// <summary>Set when the roof was generated for a closed room.</summary>
    public string? RoomId { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

/// <summary>A straight run. Local +X is the climb, from the bottom of the first step.</summary>
public sealed record StairRun : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    /// <summary>Center of the footprint, in household-local meters.</summary>
    public Vec2 Position { get; set; }
    public double Rotation { get; set; }
    public double Width { get; set; }
    /// <summary>Horizontal length of the run.</summary>
    public double Run { get; set; }
    /// <summary>Total rise.</summary>
    public double Rise { get; set; }
    public double Steps { get; set; }
    /// <summary>Missing means a straight run. A return turns at a landing.</summary>
    public string? Form { get; set; }
    /// <summary>Story the run starts on. Missing means the ground.</summary>
    public double? Story { get; set; }
    /// <summary>Missing means the run climbs. Down opens the story below.</summary>
    public string? Direction { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

public sealed record FurniturePiece : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    /// <summary>Center, in household-local meters.</summary>
    public Vec2 Position { get; set; }
    /// <summary>Yaw in radians, same convention as a Three.js object rotation.y.</summary>
    public double Rotation { get; set; }
    public Footprint Footprint { get; set; } = new();
    public double? Story { get; set; }
    public string? Finish { get; set; }
    /// <summary>Shelf id for a city prop or a glTF stem under public/models/props.</summary>
    public string? Catalog { get; set; }
    /// <summary>Shared by a run of counters or seats that meet along an edge.</summary>
    public string? Join { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
    /// <summary>
    /// The lane's own piece this is (a sim object id like "ash-bed", or the lane's decor like "ash-rug"; see Sim.Builtins),
    /// taken into the shell when the house was adopted so it can be moved, finished or cleared. Null for a placed piece.
    /// </summary>
    public string? Builtin { get; set; }

    public FurniturePiece DeepCopy() => this with { Footprint = Footprint with { } };
}

public sealed record YardPath : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public Vec2 A { get; set; }
    public Vec2 B { get; set; }
    public double Width { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

public sealed record YardRail : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public Vec2 A { get; set; }
    public Vec2 B { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

/// <summary>A run of fence. Posts repeat along the span and continue below the ground.</summary>
public sealed record YardFence : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public Vec2 A { get; set; }
    public Vec2 B { get; set; }
    /// <summary>'picket' or 'wood'.</summary>
    public string Kind { get; set; } = "";
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

/// <summary>A trimmed hedge run. The mesh sits on the ground and can edge a yard.</summary>
public sealed record YardHedge : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public Vec2 A { get; set; }
    public Vec2 B { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

public sealed record Yard : JsonRecord
{
    public List<YardPath> Paths { get; set; } = new();
    public List<YardRail> Rails { get; set; } = new();
    public List<YardFence>? Fences { get; set; }
    public List<YardHedge>? Hedges { get; set; }
    /// <summary>Missing means the yard is still bare ground. 'lawn' or 'herb'.</summary>
    public string? Plant { get; set; }
    public double? PlantPaid { get; set; }
    public double? PlantTransferred { get; set; }

    public Yard DeepCopy() => this with
    {
        Paths = Paths.Select((item) => item with { }).ToList(),
        Rails = Rails.Select((item) => item with { }).ToList(),
        Fences = Fences?.Select((item) => item with { }).ToList(),
        Hedges = Hedges?.Select((item) => item with { }).ToList(),
    };
}

/// <summary>A change to the shared city ground, in city meters, not household-local.</summary>
public sealed record TerrainPatch : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    /// <summary>'rise', 'dip' or 'terrace'.</summary>
    public string Kind { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Radius { get; set; }
    /// <summary>Meters above the street. A dip is negative.</summary>
    public double Height { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

/// <summary>A residence claimed on empty lane ground. Other households can walk to it.</summary>
public sealed record AddressClaim : JsonRecord, IPaid
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }
}

public sealed record StoredFood : JsonRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public double Portions { get; set; }
}

public sealed record FoodStorageState : JsonRecord
{
    public double Capacity { get; set; }
    public List<StoredFood> Items { get; set; } = new();

    public FoodStorageState DeepCopy() => this with { Items = Items.Select((item) => item with { }).ToList() };
}

public sealed record BedState : JsonRecord
{
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? OccupantId { get; set; }
    /// <summary>Energy returned to the sleeper per simulated minute.</summary>
    public double RestPerMinute { get; set; }
}

/// <summary>
/// Lift under the shell. `null` in a save (a foundation taken away) reads as <see cref="Cleared"/>,
/// and writes back as `null`; a missing key is a null reference.
/// </summary>
[JsonConverter(typeof(FoundationConverter))]
public sealed record Foundation : JsonRecord, IPaid
{
    public static readonly Foundation Cleared = new() { IsCleared = true };

    public double Height { get; set; }
    public double? Paid { get; set; }
    public double? Transferred { get; set; }

    [JsonIgnore]
    public bool IsCleared { get; private init; }
}

public sealed record HouseholdModel : JsonRecord
{
    public double Schema { get; set; } = Model.BUILDING_SCHEMA;
    public string Id { get; set; } = "";
    /// <summary>City place this shell belongs to, when the city catalog is present.</summary>
    public string ResidencePlaceId { get; set; } = "";
    public CityAnchor CityAnchor { get; set; } = new();
    public List<WallSegment> Walls { get; set; } = new();
    public List<Opening> Openings { get; set; } = new();
    public List<FurniturePiece> Furniture { get; set; } = new();
    public List<StairRun> Stairs { get; set; } = new();
    /// <summary>Player-placed walkable floors. Missing on older saves.</summary>
    public List<FloorSpan>? Floors { get; set; }
    public List<RoofSpan> Roofs { get; set; } = new();
    /// <summary>Finish for each derived room id. Missing rooms use oak planks.</summary>
    public OrderedMap<string> FloorFinishes { get; set; } = new();
    public OrderedMap<FoodStorageState> Storage { get; set; } = new();
    public OrderedMap<BedState> Beds { get; set; } = new();
    /// <summary>The city structure whose baked walls this shell replaces.</summary>
    public string? AdoptedStructureId { get; set; }
    /// <summary>New lots namespace local piece ids. Older saves keep their original sim object ids.</summary>
    public string? ObjectPrefix { get; set; }
    /// <summary>Ground-floor windows were brought into the model. Older saves infer them from the lane.</summary>
    public bool? AdoptedWindows { get; set; }
    /// <summary>Window layout used to compare each wall with the lane. Absent on pre-existing whole-house redraws.</summary>
    public string? LaneFacade { get; set; }
    /// <summary>Lift under the shell. The lane beside it is not part of the pad.</summary>
    public Foundation? Foundation { get; set; }
    public Yard? Yard { get; set; }
    public List<TerrainPatch>? Terrain { get; set; }
    public List<AddressClaim>? Addresses { get; set; }
    /// <summary>
    /// The adopted house's own furnishings the shell took in (by <see cref="FurniturePiece.Builtin"/> id). One listed
    /// here with no piece left has been cleared. Null on older saves and shells: the lane's furniture stays as baked.
    /// </summary>
    public List<string>? Builtins { get; set; }
}

public sealed record BuildingIssue(string Code, string Message);

/// <summary>`{ ok: true, value } | { ok: false, issues }`.</summary>
public sealed record BuildingResult<T>
{
    public bool Ok { get; init; }
    public T Value { get; init; } = default!;
    public List<BuildingIssue> Issues { get; init; } = new();

    public static BuildingResult<T> Success(T value) => new() { Ok = true, Value = value };

    public static BuildingResult<T> Failure(List<BuildingIssue> issues) => new() { Ok = false, Issues = issues };

    public static implicit operator BuildingResult<T>(BuildingFailure failure) => Failure(failure.Issues);

    /// <summary>A refusal of one kind passed on as a refusal of another (`if (!result.ok) return result`).</summary>
    public BuildingFailure AsFailure() => new(Issues);
}

/// <summary>`BuildingResult&lt;never&gt;`: converts to a failed result of any value type.</summary>
public readonly record struct BuildingFailure(List<BuildingIssue> Issues);

public static class Model
{
    public const double BUILDING_SCHEMA = 1;

    public static BuildingIssue Issue(string code, string message) => new(code, message);

    public static BuildingFailure Fail(string code, string message) => new(new List<BuildingIssue> { Issue(code, message) });

    public static BuildingResult<T> Ok<T>(T value) => BuildingResult<T>.Success(value);

    /// <summary>`structuredClone`: a deep copy, every list and record its own.</summary>
    public static HouseholdModel CloneModel(HouseholdModel model) => model with
    {
        CityAnchor = model.CityAnchor with { },
        Walls = model.Walls.Select((wall) => wall with { }).ToList(),
        Openings = model.Openings.Select((opening) => opening with { }).ToList(),
        Furniture = model.Furniture.Select((piece) => piece.DeepCopy()).ToList(),
        Stairs = model.Stairs.Select((stair) => stair with { }).ToList(),
        Floors = model.Floors?.Select((floor) => floor with { }).ToList(),
        Roofs = model.Roofs.Select((roof) => roof with { }).ToList(),
        FloorFinishes = model.FloorFinishes.Clone((finish) => finish),
        Storage = model.Storage.Clone((bin) => bin.DeepCopy()),
        Beds = model.Beds.Clone((bed) => bed with { }),
        Foundation = model.Foundation == null || model.Foundation.IsCleared ? model.Foundation : model.Foundation with { },
        Yard = model.Yard?.DeepCopy(),
        Terrain = model.Terrain?.Select((patch) => patch with { }).ToList(),
        Addresses = model.Addresses?.Select((claim) => claim with { }).ToList(),
        Builtins = model.Builtins?.ToList(),
    };

    /// <summary>
    /// Whether two states of a house differ in its shaped ground and in nothing else. (Whatever the two have that is not compared
    /// here by its contents makes them differ.)
    /// </summary>
    public static bool OnlyGroundDiffers(HouseholdModel a, HouseholdModel b)
    {
        static List<T>? Same<T>(List<T>? a, List<T>? b) => a != null && b != null && a.SequenceEqual(b) ? a : b;
        static OrderedMap<T> SameMap<T>(OrderedMap<T> a, OrderedMap<T> b, System.Func<T, T, bool> same) =>
            a.Count == b.Count && a.All(item => b.TryGetValue(item.Key, out var other) && same(item.Value, other)) ? a : b;
        if (Same(a.Terrain, b.Terrain) == a.Terrain) return false;
        return a == b with
        {
            Terrain = a.Terrain,
            // (The first hill of a house adds a key to its save.)
            JsonKeyOrder = a.JsonKeyOrder,
            Walls = Same(a.Walls, b.Walls)!,
            Openings = Same(a.Openings, b.Openings)!,
            Furniture = Same(a.Furniture, b.Furniture)!,
            Stairs = Same(a.Stairs, b.Stairs)!,
            Floors = Same(a.Floors, b.Floors),
            Roofs = Same(a.Roofs, b.Roofs)!,
            FloorFinishes = SameMap(a.FloorFinishes, b.FloorFinishes, (x, y) => x == y),
            Storage = SameMap(a.Storage, b.Storage, (x, y) => x == y with { Items = Same(x.Items, y.Items)! }),
            Beds = SameMap(a.Beds, b.Beds, (x, y) => x == y),
            Yard = a.Yard is { } yard && b.Yard is { } other && yard == other with
            {
                Paths = Same(yard.Paths, other.Paths)!,
                Rails = Same(yard.Rails, other.Rails)!,
                Fences = Same(yard.Fences, other.Fences),
                Hedges = Same(yard.Hedges, other.Hedges),
            } ? yard : b.Yard,
            Addresses = Same(a.Addresses, b.Addresses),
            Builtins = Same(a.Builtins, b.Builtins),
        };
    }
}

internal sealed class FoundationConverter : System.Text.Json.Serialization.JsonConverter<Foundation>
{
    private static readonly JsonRecordConverter<Foundation> Inner = new();

    public override bool HandleNull => true;

    public override Foundation? Read(ref System.Text.Json.Utf8JsonReader reader, System.Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
    {
        if (reader.TokenType == System.Text.Json.JsonTokenType.Null) return Foundation.Cleared;
        return Inner.Read(ref reader, typeToConvert, options);
    }

    public override void Write(System.Text.Json.Utf8JsonWriter writer, Foundation value, System.Text.Json.JsonSerializerOptions options)
    {
        if (value.IsCleared)
        {
            writer.WriteNullValue();
            return;
        }
        Inner.Write(writer, value, options);
    }
}
