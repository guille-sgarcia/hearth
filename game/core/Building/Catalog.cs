using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using M = Hearth.Core.Building.Cost.MARKS;

namespace Hearth.Core.Building;

public sealed record ShelfEntry
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    /// <summary>'structure', 'kit', 'city' or 'prop'.</summary>
    public string Group { get; init; } = "";
    /// <summary>A BuildTool.</summary>
    public string Tool { get; init; } = "";
    public double Price { get; init; }
    public string? Kind { get; init; }
    /// <summary>Matches a neighborhood prop or a glTF stem.</summary>
    public string? Catalog { get; init; }
    public Footprint? Footprint { get; init; }
    /// <summary>What the piece adds to a room's decor (a plant 3, a plain seat 0). A finish adds its own (<see cref="Swatch.Decor"/>).</summary>
    public double Decor { get; init; }
    /// <summary>Missing: it stands on the floor. "flat": a rug, which others stand on. "wall": hung at eye height. "top": a small thing that stands on a table (<see cref="Top"/>), or the floor.</summary>
    public string? Mount { get; init; }
    /// <summary>The sim fixture a placed prop becomes (bookcase, plant, rug, art, radio, seat, lounge, lamp). Null: decor only.</summary>
    public string? Use { get; init; }
    /// <summary>The swatch groups it can wear ("wood", "fabric+wood"); null: none.</summary>
    public string? Swatches { get; init; }
    /// <summary>Light it gives a room (a lamp 1).</summary>
    public double Light { get; init; }
    /// <summary>How good a one it is: 0 plain, 1 good, 2 fine. It works as one bettered from the purse does (<c>HomePurse.Grade</c>).</summary>
    public int Grade { get; init; }
    /// <summary>The height of its top above its floor (metres), where a small thing (<see cref="Mount"/> "top") can stand on it.</summary>
    public double? Top { get; init; }
    /// <summary>A wall piece's middle above the floor (metres); missing: eye height.</summary>
    public double? Hang { get; init; }
}

/// <summary>catalog.ts</summary>
public static class Catalog
{
    private static ShelfEntry S(string id, string label, string tool, double price) =>
        new() { Id = id, Label = label, Group = "structure", Tool = tool, Price = price };

    private static ShelfEntry K(string id, string label, string group, string tool, double price, string kind, string? catalog, double width, double depth) =>
        new() { Id = id, Label = label, Group = group, Tool = tool, Price = price, Kind = kind, Catalog = catalog, Footprint = new Footprint(width, depth) };

    public static readonly IReadOnlyList<ShelfEntry> STRUCTURE_SHELF = new[]
    {
        S("wall", "Wall", "wall", M.wallPerMeter),
        S("slab", "Floor", "slab", M.floorPerSquare),
        S("room", "Room", "room", M.wallPerMeter * 4),
        S("stairs", "Stair", "stairs", M.stair),
        S("roof", "Roof", "roof", M.roofPerMeter),
        S("foundation", "Foundation", "foundation", M.foundation),
        S("path", "Path", "path", M.path),
        S("rail", "Rail", "rail", M.rail),
        S("picket", "Picket fence", "picket", M.picket),
        S("wood-fence", "Wood fence", "wood-fence", M.woodFence),
        S("hedge", "Hedge", "hedge", M.hedge),
        S("plant", "Plant", "plant", M.plant),
        S("terrain", "Ground", "terrain", M.terrain),
        S("address", "Address", "address", M.address),
        S("copy", "Copy room", "copy", 0),
        S("floor", "Floor", "floor", 0),
        S("exterior", "Outside", "exterior", 0),
        S("interior", "Inside", "interior", 0),
        S("cloth", "Piece", "cloth", 0),
        S("erase", "Erase", "erase", 0),
    }.Concat(Joinery.All.Select(d => S(d.Id, d.Label, d.Kind, Cost.OpeningPrice(d.Kind)))).ToList();

    /// <summary>What the yard's shelf holds, in its order (and the garden bench, which is a piece).</summary>
    public static readonly IReadOnlyList<string> YARD_SHELF = new[] { "path", "rail", "picket", "wood-fence", "hedge", "plant", "terrain", "garden-bench" };

    const string ANY = "wood+fabric+paint";

    public static readonly IReadOnlyList<ShelfEntry> KIT_SHELF = new[]
    {
        K("bed", "Bed", "kit", "bed", M.bed, "bed", null, 2, 1.2) with { Decor = 1, Swatches = ANY },
        K("pantry", "Pantry", "kit", "pantry", M.food, "food_storage", null, 0.8, 0.6) with { Swatches = "wood+paint" },
        K("seat", "Seat", "kit", "seat", M.seat, "seat", null, 0.6, 0.6) with { Swatches = ANY },
        K("table", "Table", "kit", "table", M.table, "table", null, 1.1, 0.7) with { Decor = 0.5, Swatches = "wood+paint" },
        K("toilet", "Toilet", "kit", "prop", M.prop, "prop", "toilet", 0.66, 0.78),
        K("fridge", "Fridge", "kit", "prop", M.prop, "prop", "fridge", 0.7, 0.68),
        K("range", "Range", "kit", "prop", M.prop, "prop", "range", 0.76, 0.66),
        K("wall-oven", "Wall oven", "kit", "prop", M.prop, "prop", "wall-oven", 0.62, 0.62),
        K("dishwasher", "Dishwasher", "kit", "prop", M.prop, "prop", "dishwasher", 0.6, 0.6),
        K("microwave", "Microwave", "kit", "prop", M.prop, "prop", "microwave", 0.48, 0.42),
        K("sink", "Sink", "kit", "prop", M.prop, "prop", "sink", 1.3, 0.58),
        K("hood", "Hood", "kit", "prop", M.prop, "prop", "hood", 0.78, 0.5),
        K("bin", "Bin", "kit", "prop", M.prop, "prop", "bin", 0.42, 0.42),
        K("grill", "Grill", "kit", "prop", M.prop, "prop", "lidded-grill", 0.7, 0.62),
    };

    /// <summary>
    /// The neighborhood objects that already have use points.
    /// Placing one makes a resident walk to it the same day.
    /// </summary>
    public static readonly IReadOnlyList<ShelfEntry> CITY_SHELF = new[]
    {
        K("city-larder", "Larder", "city", "pantry", M.food, "food_storage", "larder", 0.78, 0.7) with { Swatches = "wood+paint" },
        K("city-bed", "Bed", "city", "bed", M.bed, "bed", "bed", 1.15, 1.85) with { Decor = 1, Swatches = ANY },
        K("city-desk", "Writing desk", "city", "desk", M.desk, "desk", "desk", 1.05, 0.58) with { Decor = 0.5, Swatches = "wood+paint" },
        K("city-lounge", "Lounge", "city", "sofa", M.sofa, "sofa", "sofa", 1.7, 0.72) with { Decor = 1, Swatches = ANY },
        K("city-cupboard", "Cupboard", "city", "cupboard", M.cupboard, "cupboard", "cupboard", 0.7, 0.55) with { Decor = 0.5, Swatches = "wood+paint" },
        K("city-counter", "Counter", "city", "counter", M.counter, "counter", "counter", 1.4, 0.62) with { Swatches = "wood+paint" },
        K("city-bench", "Bench", "city", "bench", M.bench, "bench", "bench", 1.25, 0.48) with { Swatches = "wood+paint" },
        K("garden-bench", "Garden bench", "city", "prop", M.prop, "prop", "garden-bench", 1.4, 0.62) with { Decor = 1 },
    };

    static ShelfEntry F(string id, string label, double price, string stem, double width, double depth, double decor, string? use, string? swatches, string? mount = null, double light = 0) =>
        K(id, label, "furnish", "prop", price, "prop", stem, width, depth) with { Decor = decor, Use = use, Swatches = swatches, Mount = mount, Light = light };

    /// <summary>
    /// Furnishings from the Sculta-authored props under public/models/props (subfolders by room) and the
    /// kit: the pieces that make a room feel like someone's. Most do something in play: a bookshelf is
    /// read from, a plant watered, a rug shaken out, art admired, a radio listened and danced to, a lamp
    /// switched. Each has a decor value the room score adds up, and the swatches it can be finished in.
    /// </summary>
    public static readonly IReadOnlyList<ShelfEntry> FURNISH_SHELF = new[]
    {
        F("bookshelf", "Bookshelf", 9, "living/bookshelf", 1.0, 0.4, 2, "bookcase", "wood"),
        F("floor-plant", "Fig plant", 6, "decor/floor-plant", 0.8, 0.8, 3, "plant", null),
        F("house-plant", "Leafy plant", 6, "living/plant", 0.8, 0.8, 3, "plant", null),
        F("rug", "Rug", 8, "living/rug", 2.45, 1.6, 2, "rug", "fabric", "flat"),
        F("bedroom-rug", "Plain rug", 6, "bedroom/rug", 2.05, 1.52, 1.5, "rug", "fabric", "flat"),
        F("runner", "Runner", 4, "decor/rug-runner", 1.96, 0.62, 1, "rug", "fabric", "flat"),
        F("wall-art", "Harbour painting", 7, "decor/wall-art", 0.64, 0.4, 3, "art", "wood", "wall"),
        F("framed-print", "Framed print", 5, "bedroom/framed-print", 0.6, 0.4, 2, "art", "wood", "wall"),
        F("radio", "Radio", 9, "stereo", 0.78, 0.4, 1, "radio", "wood"),
        F("armchair", "Armchair", 10, "living/armchair", 0.9, 0.88, 1.5, "seat", "fabric+wood"),
        F("loveseat", "Loveseat", 12, "living/loveseat", 1.56, 0.84, 1.5, "lounge", "fabric+wood"),
        F("floor-lamp", "Floor lamp", 6, "decor/floor-lamp", 0.4, 0.4, 1, "lamp", "fabric", light: 1),
        F("arc-lamp", "Arc lamp", 8, "living/floor-lamp", 0.4, 1.0, 1.5, "lamp", "fabric", light: 1),
        F("side-table", "Side table", 4, "living/side-table", 0.48, 0.48, 1, null, "wood"),
        F("coffee-table", "Coffee table", 7, "living/coffee-table", 1.32, 0.72, 1, null, "wood"),
        F("nightstand", "Nightstand", 4, "bedroom/nightstand", 0.55, 0.46, 0.5, null, "wood+paint"),
        F("dresser", "Dresser", 9, "bedroom/dresser", 1.28, 0.55, 1, null, "wood+paint"),
        F("cot", "Cot", 8, "bedroom/cot", 1.26, 0.74, 1, "cot", "wood"),
        F("wardrobe", "Wardrobe", 11, "bedroom/wardrobe", 1.16, 0.67, 0.5, null, "wood+paint"),
    }.Concat(HomeShelf.GRADED).Concat(HomeShelf.DECOR).Concat(RoomShelf.All).ToList();

    /// <summary>The shelf entry a placed piece came from (by kind and catalog), or null for a piece off no shelf.</summary>
    public static ShelfEntry? EntryOf(FurniturePiece piece) => EntryOf(piece.Kind, piece.Catalog);

    static readonly Dictionary<(string, string), ShelfEntry> BY_PIECE = BuildByPiece();

    static Dictionary<(string, string), ShelfEntry> BuildByPiece()
    {
        var map = new Dictionary<(string, string), ShelfEntry>();
        foreach (var entry in FURNISH_SHELF.Concat(CITY_SHELF).Concat(KIT_SHELF))
        {
            if (entry.Kind == null) continue;
            map.TryAdd((entry.Kind, entry.Catalog ?? ""), entry);
        }
        return map;
    }

    public static ShelfEntry? EntryOf(string kind, string? catalog)
    {
        if (BY_PIECE.TryGetValue((kind, catalog ?? ""), out var entry)) return entry;
        // A kit piece placed with its shelf id as the catalog (bed, seat, table) reads as the kit card.
        return kind != "prop" && BY_PIECE.TryGetValue((kind, ""), out var kit) ? kit : null;
    }

    /// <summary>Height of the working plane of the drawn model, excluding books, trim and backsplashes.
    /// A lane piece can use a different mesh from the shop piece with the same kind.</summary>
    public static double TopOf(FurniturePiece piece)
    {
        if (piece.Builtin != null)
        {
            // The lane desk stands on the bottoms of its legs. Its top and feet are
            // at .765 and .115 in the authored model, before LaneFurniture.Rest.
            if (piece.Builtin == "ash-desk") return .765 - .115;
            if (piece.Kind == "desk") return EntryOf("prop", "bedroom/desk")!.Top!.Value;
            if (piece.Kind == "cupboard") return 1.56 - .055;
            if (piece.Catalog == "bookcase")
                return Sim.Builtins.ById(piece.Builtin)?.Kit is { } kit ? 1.72 * kit.ScaleY : HomeShelf.TOPS["bookshelf"];
        }
        if (EntryOf(piece) is not { } entry) return 0;
        return entry.Top ?? HomeShelf.TOPS.GetValueOrDefault(entry.Id);
    }

    /// <summary>
    /// How high the top is that a small thing at <paramref name="at"/> stands on, above the story's floor: the table or
    /// desk there, or 0 for the floor itself.
    /// </summary>
    public static double TopUnder(HouseholdModel model, Vec2 at, double story) => Support(model, at, story).Height;

    static (FurniturePiece? Piece, double Height) Support(HouseholdModel model, Vec2 at, double story)
    {
        FurniturePiece? support = null;
        double top = 0;
        foreach (var piece in model.Furniture)
        {
            if (Stories.StoryOf(piece.Story) != story) continue;
            var height = TopOf(piece);
            if (height <= top) continue;
            if (!Edit.InFootprint(at, piece.Position, piece.Rotation, piece.Footprint.Width, piece.Footprint.Depth)) continue;
            support = piece;
            top = height;
        }
        return (support, top);
    }

    /// <summary>The piece this one stands on, null when it is on the floor.</summary>
    public static FurniturePiece? SupportOf(HouseholdModel model, FurniturePiece item) =>
        Support(model, item.Position, Stories.StoryOf(item.Story)).Piece is { } piece && piece.Id != item.Id ? piece : null;

    /// <summary>Use the same support as the drawing so that a piece on the floor or another story stays put.</summary>
    public static IEnumerable<FurniturePiece> CarriedBy(HouseholdModel model, FurniturePiece surface)
    {
        if (TopOf(surface) <= 0) yield break;
        foreach (var item in model.Furniture)
            if (MountOf(item) == "top" && Support(model, item.Position, Stories.StoryOf(item.Story)).Piece?.Id == surface.Id)
                yield return item;
    }

    /// <summary>"flat", "wall", "top" or null (on the floor).</summary>
    public static string? MountOf(FurniturePiece piece) => EntryOf(piece)?.Mount;

    /// <summary>A piece's decor value: its own and its finish's.</summary>
    public static double DecorOf(FurniturePiece piece) => (EntryOf(piece)?.Decor ?? 0) + (Building.Swatches.Of(piece.Finish)?.Decor ?? 0);

    /// <summary>Every glTF stem under public/models/props. New files show up without a code change.</summary>
    public static List<ShelfEntry> PropsOnShelf(IEnumerable<string> stems) => stems
        .Select((stem) => K($"prop-{stem}", Regex.Replace(stem, "[-_]", " "), "prop", "prop", M.prop, "prop", stem, 0.6, 0.6))
        .ToList();

    /// <summary>Whether a card stays when no picture of it could be made: the yard's tools work without one. A piece
    /// of furniture without a model cannot be placed, and the other tools without a picture are not cards of their own.</summary>
    public static bool ShownWithoutPicture(string id) => YARD_SHELF.Contains(id) && STRUCTURE_SHELF.Any(entry => entry.Id == id);

    public static List<ShelfEntry> BuildShelf(IEnumerable<string> propStems) =>
        STRUCTURE_SHELF.Concat(KIT_SHELF).Concat(CITY_SHELF).Concat(FURNISH_SHELF).Concat(PropsOnShelf(propStems)).ToList();

    /// <summary>Case-insensitive words, including room and fixture, with inclusive price limits.</summary>
    public static IEnumerable<ShelfEntry> Search(IEnumerable<ShelfEntry> shelf, string? text, double min = 0, double max = double.PositiveInfinity)
    {
        var words = (text ?? "").Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
        foreach (var entry in shelf)
        {
            if (entry.Price < min || entry.Price > max) continue;
            var term = $"{entry.Label} {entry.Id} {entry.Catalog} {entry.Use} {entry.Tool}";
            if (words.All(w => term.Contains(w, System.StringComparison.OrdinalIgnoreCase))) yield return entry;
        }
    }

    public static ShelfEntry? ShelfEntry(string id, IEnumerable<string>? propStems = null) =>
        BuildShelf(propStems ?? new List<string>()).FirstOrDefault((entry) => entry.Id == id);
}
