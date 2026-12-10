using System;
using System.Collections.Generic;
using Hearth.Core.Sim.Deps.Js;

namespace Hearth.Core.Sim.Deps.Building;

/// <summary>cost.ts</summary>
public static class Cost
{
    /// <summary>Marks, kept small enough that a household purse can start a room.</summary>
    public static class MARKS
    {
        public const double wallPerMeter = 2;
        public const double door = 8;
        public const double window = 6;
        public const double stair = 14;
        public const double floorPerSquare = 2;
        public const double roofPerMeter = 3;
        public const double hip = 4;
        public const double dormer = 6;
        public const double chimney = 5;
        public const double bed = 12;
        public const double food = 10;
        public const double seat = 4;
        public const double table = 6;
        public const double desk = 8;
        public const double counter = 7;
        public const double bench = 4;
        public const double cupboard = 9;
        public const double sofa = 8;
        public const double prop = 5;
        public const double foundation = 10;
        public const double path = 3;
        public const double rail = 4;
        public const double picket = 6;
        public const double woodFence = 5;
        public const double hedge = 4;
        public const double plant = 5;
        public const double terrain = 8;
        public const double address = 15;
    }

    public static double WallPrice(WallSegment wall) => WallPrice(wall.A, wall.B);

    public static double WallPrice(Vec2 a, Vec2 b) =>
        Math.Max(MARKS.wallPerMeter, JsMath.Round(Geom.Dist(a, b) * MARKS.wallPerMeter));

    public static double OpeningPrice(Opening opening) => OpeningPrice(opening.Kind);

    public static double OpeningPrice(string kind) => kind == "door" ? MARKS.door : MARKS.window;

    public static double StairPrice() => MARKS.stair;

    public static double FloorPrice(FloorSpan span) => FloorPrice(span.A, span.B);

    public static double FloorPrice(Vec2 a, Vec2 b)
    {
        var area = Math.Abs(b.X - a.X) * Math.Abs(b.Z - a.Z);
        return Math.Max(4, JsMath.Round(area * MARKS.floorPerSquare));
    }

    public static double RoofPrice(RoofSpan roof)
    {
        var span = Math.Max(1, JsMath.Round(Geom.Dist(roof.A, roof.B) * MARKS.roofPerMeter));
        return span + (roof.Form == "hip" ? MARKS.hip : 0) + (roof.Dormer == true ? MARKS.dormer : 0) + (roof.Chimney == true ? MARKS.chimney : 0);
    }

    public static double FurniturePrice(string kind) => kind switch
    {
        "bed" => MARKS.bed,
        "food_storage" => MARKS.food,
        "table" => MARKS.table,
        "desk" => MARKS.desk,
        "counter" => MARKS.counter,
        "bench" => MARKS.bench,
        "cupboard" => MARKS.cupboard,
        "sofa" => MARKS.sofa,
        "prop" => MARKS.prop,
        _ => MARKS.seat,
    };

    public static double PathPrice() => MARKS.path;

    public static double RailPrice() => MARKS.rail;

    public static double FencePrice(string kind) => kind == "picket" ? MARKS.picket : MARKS.woodFence;

    public static double HedgePrice() => MARKS.hedge;

    public static double PiecePaid(IPaid piece, double price) => piece.Paid ?? price;

    /// <summary>Marks already taken for this shell. Kept city walls store paid 0.</summary>
    public static double ChargedTotal(HouseholdModel model)
    {
        double sum = 0;
        foreach (var wall in model.Walls) sum += wall.Paid ?? 0;
        foreach (var opening in model.Openings) sum += opening.Paid ?? 0;
        foreach (var stair in model.Stairs) sum += stair.Paid ?? 0;
        foreach (var floor in model.Floors ?? new List<FloorSpan>()) sum += floor.Paid ?? 0;
        foreach (var roof in model.Roofs ?? new List<RoofSpan>()) sum += roof.Paid ?? 0;
        foreach (var piece in model.Furniture) sum += piece.Paid ?? 0;
        sum += model.Foundation?.Paid ?? 0;
        foreach (var path in model.Yard?.Paths ?? new List<YardPath>()) sum += path.Paid ?? 0;
        foreach (var rail in model.Yard?.Rails ?? new List<YardRail>()) sum += rail.Paid ?? 0;
        foreach (var fence in model.Yard?.Fences ?? new List<YardFence>()) sum += fence.Paid ?? 0;
        foreach (var hedge in model.Yard?.Hedges ?? new List<YardHedge>()) sum += hedge.Paid ?? 0;
        sum += model.Yard?.PlantPaid ?? 0;
        foreach (var patch in model.Terrain ?? new List<TerrainPatch>()) sum += patch.Paid ?? 0;
        foreach (var claim in model.Addresses ?? new List<AddressClaim>()) sum += claim.Paid ?? 0;
        return sum;
    }

    /// <summary>`{ ...piece, paid }`.</summary>
    public static T WithPaid<T>(T piece, double paid) where T : JsonRecord, IPaid
    {
        var copy = (T)((JsonRecord)piece with { });
        JsJson.AddKey(copy, "paid");
        copy.Paid = paid;
        return copy;
    }
}
