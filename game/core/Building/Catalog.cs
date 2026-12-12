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
        S("door", "Door", "door", M.door),
        S("window", "Window", "window", M.window),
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
    };

    public static readonly IReadOnlyList<ShelfEntry> KIT_SHELF = new[]
    {
        K("bed", "Bed", "kit", "bed", M.bed, "bed", null, 2, 1.2),
        K("pantry", "Pantry", "kit", "pantry", M.food, "food_storage", null, 0.8, 0.6),
        K("seat", "Seat", "kit", "seat", M.seat, "seat", null, 0.6, 0.6),
        K("table", "Table", "kit", "table", M.table, "table", null, 1.1, 0.7),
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
        K("city-larder", "Larder", "city", "pantry", M.food, "food_storage", "larder", 0.78, 0.7),
        K("city-bed", "Bed", "city", "bed", M.bed, "bed", "bed", 1.15, 1.85),
        K("city-desk", "Writing desk", "city", "desk", M.desk, "desk", "desk", 1.05, 0.58),
        K("city-lounge", "Lounge", "city", "sofa", M.sofa, "sofa", "sofa", 1.7, 0.72),
        K("city-cupboard", "Cupboard", "city", "cupboard", M.cupboard, "cupboard", "cupboard", 0.7, 0.55),
        K("city-counter", "Counter", "city", "counter", M.counter, "counter", "counter", 1.4, 0.62),
        K("city-bench", "Bench", "city", "bench", M.bench, "bench", "bench", 1.25, 0.48),
        K("garden-bench", "Garden bench", "city", "prop", M.prop, "prop", "garden-bench", 1.4, 0.62),
    };

    /// <summary>Every glTF stem under public/models/props. New files show up without a code change.</summary>
    public static List<ShelfEntry> PropsOnShelf(IEnumerable<string> stems) => stems
        .Select((stem) => K($"prop-{stem}", Regex.Replace(stem, "[-_]", " "), "prop", "prop", M.prop, "prop", stem, 0.6, 0.6))
        .ToList();

    public static List<ShelfEntry> BuildShelf(IEnumerable<string> propStems) =>
        STRUCTURE_SHELF.Concat(KIT_SHELF).Concat(CITY_SHELF).Concat(PropsOnShelf(propStems)).ToList();

    public static ShelfEntry? ShelfEntry(string id, IEnumerable<string>? propStems = null) =>
        BuildShelf(propStems ?? new List<string>()).FirstOrDefault((entry) => entry.Id == id);
}
