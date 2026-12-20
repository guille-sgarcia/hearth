using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;

namespace Hearth.Core.Sim;

/// <summary>
/// The furnishings a lane house comes with that build mode can take into its shell, so they can be moved,
/// turned, given a finish or cleared like a placed piece: the beds, cupboards, the larder, desk, lounge,
/// table, chair and lamp of the layout that the lane file draws; the beds and sinks <see cref="Furnish"/>
/// gave the newer houses; the lane's sinks; and Ash House's plant and every house's rugs.
/// Pieces the lane has no drawing for (Ash's counter, washer, tv...) and the Ash loft stay as baked.
/// <para>
/// A builtin with an <see cref="Def.ObjectId"/> is a sim object of the layout (or of <c>Furnish</c>): the sim keeps
/// that object and moves it with the piece (<see cref="BuildLife"/>). One without is decor and becomes a placed
/// piece's sim object (a rug, the plant, which gets thirsty).
/// </para>
/// <para>Baked pose: the piece's rotation 0 is the pose the lane has it in, its footprint the layout's world box.</para>
/// </summary>
public static class Builtins
{
    /// <summary>One furnishing a house came with. <see cref="Nodes"/>: the lane file's node names that draw it (empty: the node tagged with the object id).</summary>
    public sealed record Def(string Id, string Structure, string Kind, string? Catalog, double X, double Z, double Width, double Depth, string? ObjectId, string[] Nodes, string Label);

    /// <summary>Layout objects the lane file draws (by <c>hearth_id</c>, or by the loose meshes named here).</summary>
    static readonly Dictionary<string, string[]> DRAWN = new()
    {
        ["ash-bed"] = Array.Empty<string>(),
        ["ash-desk"] = Array.Empty<string>(),
        ["ash-fridge"] = Array.Empty<string>(),
        ["ash-sofa"] = Array.Empty<string>(),
        ["ash-table"] = new[] { "ash_table_top", "ash_table_leg_0", "ash_table_leg_1", "ash_table_leg_2", "ash_table_leg_3" },
        ["ash-seat"] = new[] { "ash_table_chair", "ash_table_chair_back" },
        ["ash-lamp"] = new[] { "ash_lamp", "ash_lamp_base", "ash_lamp_stem", "ash_stand", "ash_stand_top" },
        ["birch-bed"] = Array.Empty<string>(),
        ["birch-cupboard"] = Array.Empty<string>(),
        ["birch-sink"] = Array.Empty<string>(),
        ["cedar-bench"] = Array.Empty<string>(),
        ["cedar-cupboard"] = Array.Empty<string>(),
        ["maple-bed"] = Array.Empty<string>(),
        ["maple-cupboard"] = Array.Empty<string>(),
        ["maple-sink"] = Array.Empty<string>(),
        ["willow-bed"] = Array.Empty<string>(),
        ["willow-cupboard"] = Array.Empty<string>(),
        ["moss-bed"] = Array.Empty<string>(),
        ["moss-cupboard"] = Array.Empty<string>(),
        ["orchard-bed"] = Array.Empty<string>(),
        ["orchard-cupboard"] = Array.Empty<string>(),
    };

    /// <summary>A layout object's kind as a build piece's (kind, catalog).</summary>
    static (string Kind, string? Catalog) PieceKind(string kind, string fixture) => (kind, fixture) switch
    {
        ("bed", _) => ("bed", null),
        ("cupboard", _) => ("cupboard", null),
        ("fridge", _) => ("food_storage", "larder"),
        ("desk", _) => ("desk", null),
        ("bench", _) => ("bench", null),
        ("sofa", "seat") => ("seat", null),
        ("sofa", _) => ("sofa", null),
        ("counter", _) => ("table", null),
        ("lamp", _) => ("prop", "decor/floor-lamp"),
        ("sink", _) => ("prop", "sink"),
        _ => ("prop", null),
    };

    static readonly string[] HOUSES = { "ash-house", "birch-house", "cedar-house", "maple-house", "willow-house", "moss-house", "orchard-house" };

    static Dictionary<string, List<Def>>? BY_HOUSE;

    static Dictionary<string, List<Def>> All()
    {
        if (BY_HOUSE != null) return BY_HOUSE;
        var all = HOUSES.ToDictionary((id) => id, (_) => new List<Def>());
        foreach (var prop in Layout.PROP_TEMPLATES)
        {
            if (!DRAWN.TryGetValue(prop.Id, out var nodes) || !all.TryGetValue(prop.ChunkId, out var list) || (prop.Story ?? 0) != 0) continue;
            var fixture = prop.Kind == "sofa" && prop.Label.Contains("chair", StringComparison.OrdinalIgnoreCase) ? "seat" : prop.Kind;
            var (kind, catalog) = PieceKind(prop.Kind, fixture);
            var w = Math.Max(0.4, prop.Block?.Sx ?? 0.46);
            var d = Math.Max(0.4, prop.Block?.Sz ?? 0.42);
            list.Add(new Def(prop.Id, prop.ChunkId, kind, catalog, prop.X, prop.Z, w, d, prop.Id, nodes, prop.Label));
        }
        foreach (var piece in Furnish.PIECES)
        {
            if (!all.TryGetValue(piece.ChunkId, out var list)) continue;
            var (kind, catalog) = PieceKind(piece.Kind, piece.Kind);
            list.Add(new Def(piece.Id, piece.ChunkId, kind, catalog, piece.X, piece.Z, Math.Max(0.4, piece.Sx), Math.Max(0.4, piece.Sz), piece.Id, Array.Empty<string>(), piece.Label));
        }
        // Decor the lane file dresses the houses with: a rug in each front room, Ash's second rug and its plant.
        foreach (var house in HOUSES)
        {
            var rug = house switch
            {
                "ash-house" => (10.0, 3.9),
                "birch-house" => (-12.5, 3.9),
                "cedar-house" => (-29.0, 4.9),
                "maple-house" => (10.0, -12.9),
                "willow-house" => (-12.5, -12.9),
                "moss-house" => (-29.0, -12.9),
                _ => (26.0, -12.9),
            };
            all[house].Add(new Def($"{house}-rug", house, "prop", "living/rug", rug.Item1, rug.Item2, 2.6, 1.45, null, new[] { $"{house}_rug" }, "Rug"));
        }
        all["ash-house"].Add(new Def("ash-rug", "ash-house", "prop", "living/rug", 10.2, 10.4, 3.4, 2.4, null, new[] { "ash_rug" }, "Rug"));
        all["ash-house"].Add(new Def("ash-plant", "ash-house", "prop", "living/plant", 12.4, 7.75, 0.44, 0.44, null, new[] { "ash_plant", "ash_plant_pot" }, "Plant"));
        return BY_HOUSE = all;
    }

    /// <summary>The furnishings this house comes with (empty for anything but a lane house).</summary>
    public static IReadOnlyList<Def> Of(string? structureId) =>
        structureId != null && All().TryGetValue(structureId, out var list) ? list : Array.Empty<Def>();

    public static Def? ById(string? id) => id == null ? null : All().Values.SelectMany((list) => list).FirstOrDefault((def) => def.Id == id);

    /// <summary>The build piece id of a builtin.</summary>
    public static string PieceId(string builtinId) => $"builtin-{builtinId}";

    /// <summary>The builtin as a piece in its baked pose (rotation 0), already paid for.</summary>
    public static FurniturePiece PieceOf(Def def) => new()
    {
        Id = PieceId(def.Id),
        Kind = def.Kind,
        Catalog = def.Catalog,
        Position = new Vec2(def.X, def.Z),
        Rotation = 0,
        Footprint = new Footprint(def.Width, def.Depth),
        Story = 0,
        Paid = 0,
        Builtin = def.Id,
    };

    /// <summary>
    /// Take the adopted house's furnishings into the shell, once (<see cref="HouseholdModel.Builtins"/> set). An older shell
    /// without them gets them now; one that has them is left alone. Not for a shell on its own lot.
    /// </summary>
    public static HouseholdModel Adopt(HouseholdModel model)
    {
        if (model.AdoptedStructureId == null || model.Builtins != null) return model;
        var next = Model.CloneModel(model);
        next.Builtins = new List<string>();
        foreach (var def in Of(model.AdoptedStructureId))
        {
            next.Builtins.Add(def.Id);
            if (next.Furniture.Any((piece) => piece.Id == PieceId(def.Id))) continue;
            next.Furniture.Add(PieceOf(def));
        }
        return next;
    }

    /// <summary>Whether this house's builtin is governed by the shell: taken in, and so moved or cleared there.</summary>
    public static bool Governed(HouseholdModel? model, string builtinId) =>
        model?.Builtins != null && model.Builtins.Contains(builtinId);

    /// <summary>Taken in and then cleared away.</summary>
    public static bool Cleared(HouseholdModel? model, string builtinId) =>
        Governed(model, builtinId) && !model!.Furniture.Any((piece) => piece.Builtin == builtinId);

    /// <summary>
    /// How the piece has moved from the baked pose: the turn (radians, as a piece's rotation turns its corners)
    /// and the new centre, in city metres.
    /// </summary>
    public static (double Turn, double X, double Z) Pose(HouseholdModel model, FurniturePiece piece)
    {
        var at = Geom.LocalToCity(model.CityAnchor, piece.Position);
        return (piece.Rotation + model.CityAnchor.Yaw, at.X, at.Z);
    }

    /// <summary>A point of the baked piece carried along with it: turned about the baked centre and set on the new one.</summary>
    public static (double X, double Z) Carry(Def def, double turn, double x, double z, double px, double pz)
    {
        var dx = px - def.X;
        var dz = pz - def.Z;
        var c = Math.Cos(turn);
        var s = Math.Sin(turn);
        return (x + dx * c + dz * s, z - dx * s + dz * c);
    }
}
