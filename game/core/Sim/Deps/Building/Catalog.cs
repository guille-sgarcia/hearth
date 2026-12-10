using System.Collections.Generic;
using static Hearth.Core.Sim.Deps.Building.Cost;

namespace Hearth.Core.Sim.Deps.Building;

// TODO(merge): ported by the sim agent from src/building/catalog.ts (the kit and city shelves only);
// replace with Hearth.Core.Building.Catalog.

public sealed record ShelfEntry(string Id, string Label, string Group, string Tool, double Price, string? Kind = null, string? Catalog = null, Footprint? Footprint = null);

/// <summary>catalog.ts</summary>
public static class Catalog
{
    private static Footprint F(double w, double d) => new(w, d);

    public static readonly IReadOnlyList<ShelfEntry> KIT_SHELF = new[]
    {
        new ShelfEntry("bed", "Bed", "kit", "bed", MARKS.bed, "bed", null, F(2, 1.2)),
        new ShelfEntry("pantry", "Pantry", "kit", "pantry", MARKS.food, "food_storage", null, F(0.8, 0.6)),
        new ShelfEntry("seat", "Seat", "kit", "seat", MARKS.seat, "seat", null, F(0.6, 0.6)),
        new ShelfEntry("table", "Table", "kit", "table", MARKS.table, "table", null, F(1.1, 0.7)),
        new ShelfEntry("fridge", "Fridge", "kit", "prop", MARKS.prop, "prop", "fridge", F(0.7, 0.68)),
        new ShelfEntry("range", "Range", "kit", "prop", MARKS.prop, "prop", "range", F(0.76, 0.66)),
        new ShelfEntry("wall-oven", "Wall oven", "kit", "prop", MARKS.prop, "prop", "wall-oven", F(0.62, 0.62)),
        new ShelfEntry("dishwasher", "Dishwasher", "kit", "prop", MARKS.prop, "prop", "dishwasher", F(0.6, 0.6)),
        new ShelfEntry("microwave", "Microwave", "kit", "prop", MARKS.prop, "prop", "microwave", F(0.48, 0.42)),
        new ShelfEntry("sink", "Sink", "kit", "prop", MARKS.prop, "prop", "sink", F(1.3, 0.58)),
        new ShelfEntry("hood", "Hood", "kit", "prop", MARKS.prop, "prop", "hood", F(0.78, 0.5)),
        new ShelfEntry("bin", "Bin", "kit", "prop", MARKS.prop, "prop", "bin", F(0.42, 0.42)),
        new ShelfEntry("grill", "Grill", "kit", "prop", MARKS.prop, "prop", "lidded-grill", F(0.7, 0.62)),
    };

    public static readonly IReadOnlyList<ShelfEntry> CITY_SHELF = new[]
    {
        new ShelfEntry("city-larder", "Larder", "city", "pantry", MARKS.food, "food_storage", "larder", F(0.78, 0.7)),
        new ShelfEntry("city-bed", "Bed", "city", "bed", MARKS.bed, "bed", "bed", F(1.15, 1.85)),
        new ShelfEntry("city-desk", "Writing desk", "city", "desk", MARKS.desk, "desk", "desk", F(1.05, 0.58)),
        new ShelfEntry("city-lounge", "Lounge", "city", "sofa", MARKS.sofa, "sofa", "sofa", F(1.7, 0.72)),
        new ShelfEntry("city-cupboard", "Cupboard", "city", "cupboard", MARKS.cupboard, "cupboard", "cupboard", F(0.7, 0.55)),
        new ShelfEntry("city-counter", "Counter", "city", "counter", MARKS.counter, "counter", "counter", F(1.4, 0.62)),
        new ShelfEntry("city-bench", "Bench", "city", "bench", MARKS.bench, "bench", "bench", F(1.25, 0.48)),
        new ShelfEntry("garden-bench", "Garden bench", "city", "prop", MARKS.prop, "prop", "garden-bench", F(1.4, 0.62)),
    };
}

/// <summary>play.ts: what a building edit charges and refunds.</summary>
public interface PursePort
{
    bool Charge(double marks);
    void Refund(double marks);
}
