using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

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

    static IEnumerable<IPaid> Permanent(HouseholdModel model)
    {
        IEnumerable<IPaid> parts = model.Walls;
        parts = parts.Concat(model.Openings).Concat(model.Stairs).Concat(model.Roofs);
        if (model.Floors != null) parts = parts.Concat(model.Floors);
        if (model.Foundation is { IsCleared: false } foundation) parts = parts.Append(foundation);
        if (model.Yard is { } yard)
        {
            parts = parts.Concat(yard.Paths).Concat(yard.Rails);
            if (yard.Fences != null) parts = parts.Concat(yard.Fences);
            if (yard.Hedges != null) parts = parts.Concat(yard.Hedges);
        }
        if (model.Terrain != null) parts = parts.Concat(model.Terrain);
        if (model.Addresses != null) parts = parts.Concat(model.Addresses);
        return parts;
    }

    /// <summary>Only the current household's spend is refundable through edits and undo.</summary>
    public static double ChargedTotal(HouseholdModel model) =>
        Permanent(model).Sum(p => p.Paid ?? 0) + (model.Yard?.PlantPaid ?? 0) + model.Furniture.Sum(p => p.Paid ?? 0);

    /// <summary>Transferred improvements still have value until removed, but give no second refund.</summary>
    public static double Investment(HouseholdModel model) => Permanent(model).Sum(p => p.Paid ?? 0) + (model.Yard?.PlantPaid ?? 0);

    public static double Improvements(HouseholdModel model) =>
        Permanent(model).Sum(p => (p.Paid ?? 0) + (p.Transferred ?? 0)) +
        (model.Yard?.PlantPaid ?? 0) + (model.Yard?.PlantTransferred ?? 0);

    public static void Transfer(HouseholdModel model, bool contents = false)
    {
        foreach (var part in Permanent(model))
        {
            if (part.Paid is not > 0) continue;
            part.Transferred = (part.Transferred ?? 0) + part.Paid;
            part.Paid = 0;
        }
        if (model.Yard is { PlantPaid: > 0 } yard)
        {
            yard.PlantTransferred = (yard.PlantTransferred ?? 0) + yard.PlantPaid;
            yard.PlantPaid = 0;
        }
        if (contents) foreach (var piece in model.Furniture) piece.Paid = 0;
    }

    /// <summary>Renovations change only the value of the work added or removed.
    /// Once refundable spend runs out, stripping inherited work cannot pay cash.</summary>
    public static void Reprice(IPaid part, double difference)
    {
        if (part.Paid == null) return;
        var balance = part.Paid.Value + difference;
        part.Paid = Math.Max(0, balance);
        if (balance < 0 && part.Transferred is double prior)
            part.Transferred = Math.Max(0, prior + balance);
    }

    /// <summary>A new copy never inherits the previous owner's investment.</summary>
    public static T WithPaid<T>(T piece, double paid) where T : JsonRecord, IPaid
    {
        var copy = (T)((JsonRecord)piece with { });
        JsJson.AddKey(copy, "paid");
        copy.Transferred = null;
        JsJson.DeleteKey(copy, "transferred");
        copy.Paid = paid;
        return copy;
    }
}
