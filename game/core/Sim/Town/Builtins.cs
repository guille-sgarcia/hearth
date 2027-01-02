using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;

namespace Hearth.Core.Sim;

/// <summary>
/// The furnishings a lane house comes with that build mode can take into its shell, so they can be moved,
/// turned, given a finish or cleared like a placed piece: the beds, cupboards, the larder, desk, lounge,
/// table, chair and lamp of the layout that the lane file draws; the beds and sinks <see cref="Furnish"/>
/// gave the newer houses; the lane's sinks; and Ash House's plant and every house's rugs. The pieces of Ash House
/// the lane file has no mesh for (the counter, laundry, bathroom, television, the loft's sofa...) are drawn from the
/// building kit and the prop library (<see cref="KitDraw"/>).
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
    public sealed record Def(string Id, string Structure, string Kind, string? Catalog, double X, double Z, double Width, double Depth, string? ObjectId, string[] Nodes, string Label)
    {
        /// <summary>The floor it stands on.</summary>
        public double Story { get; init; }
        /// <summary>Drawn from a kit or prop file rather than by the lane's own nodes (null: the lane draws it).</summary>
        public KitDraw? Kit { get; init; }
        /// <summary>Part of the house only where the world has it: a newcomer's (<see cref="Furnish.SPARES"/>) or a new game's comfort (<see cref="Furnish.COMFORTS"/>).</summary>
        public bool Spare { get; init; }
        /// <summary>The nodes a finish is for, where that is not all of them: the lamp takes it, the stand it is on does not.</summary>
        public string[]? Painted { get; init; }
    }

    /// <summary>
    /// How a piece the lane has no (fit) mesh for is drawn: the building kit's or the prop library's file, the turn that
    /// faces it to its user in the baked pose, and the scale that fits it to the footprint the sim has for it.
    /// </summary>
    public sealed record KitDraw(string Stem, double Yaw = 0, double ScaleX = 1, double ScaleY = 1, double ScaleZ = 1);

    /// <summary>
    /// Ash House's pieces drawn from the kit: what each is as a build piece, and its drawing. The dining table and
    /// chair are here too: the lane file has them as loose slabs (the chair has no legs), and the kit has the real ones
    /// at the same size.
    /// </summary>
    static readonly Dictionary<string, (string Kind, string? Catalog, KitDraw Draw)> KIT = new()
    {
        ["ash-counter"] = ("counter", "counter", new("counter", Math.PI, 1.3 / 1.5, 1, 0.59 / 0.69)),
        ["ash-washer"] = ("prop", "washer", new("washer")),
        ["ash-dryer"] = ("prop", "dryer", new("dryer")),
        ["ash-phone"] = ("prop", "phone", new("phone", Math.PI)),
        ["ash-table"] = ("table", null, new("table")),
        ["ash-grill"] = ("prop", "grill", new("grill", Math.PI)),
        // (A "prop", so it may stand outdoors, where a bench may not.)
        ["ash-yard-bench"] = ("prop", "yard-bench", new("yard-bench", Math.PI)),
        ["ash-television"] = ("prop", "television", new("television", Math.PI)),
        ["ash-bookcase"] = ("prop", "bookcase", new("bookcase", -Math.PI / 2)),
        ["ash-seat"] = ("seat", null, new("dining/dining-chair", Math.PI)),
        ["ash-toilet"] = ("prop", "toilet", new("toilet", Math.PI)),
        ["ash-sink"] = ("prop", "sink", new("bath-sink", -Math.PI / 2)),
        ["ash-shower"] = ("prop", "shower", new("shower", Math.PI)),
        ["ash-tub"] = ("prop", "tub", new("tub")),
        ["ash-stereo"] = ("prop", "stereo", new("stereo")),
        ["ash-bedroom-bookcase"] = ("prop", "bookcase", new("bookcase", Math.PI, 0.7, 0.7, 0.7)),
        ["ash-loft-sofa"] = ("sofa", null, new("sofa", Math.PI)),
        ["ash-loft-bookcase"] = ("prop", "bookcase", new("bookcase", Math.PI / 2)),
    };

    /// <summary>Layout objects the lane file draws (by <c>hearth_id</c>, or by the loose meshes named here).</summary>
    static readonly Dictionary<string, string[]> DRAWN = new()
    {
        ["ash-bed"] = Array.Empty<string>(),
        ["ash-desk"] = Array.Empty<string>(),
        ["ash-fridge"] = Array.Empty<string>(),
        ["ash-sofa"] = Array.Empty<string>(),
        ["ash-desk-chair"] = Array.Empty<string>(),
        ["ash-lamp"] = new[] { "ash_lamp", "ash_lamp_base", "ash_lamp_stem", "ash_stand", "ash_stand_top", "ash_bed_light" },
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
        ("television", _) => ("prop", "television"),
        ("bookcase", _) => ("prop", "bookcase"),
        ("cot", _) => ("prop", "bedroom/cot"),
        ("stereo", _) => ("prop", "stereo"),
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
            if (!all.TryGetValue(prop.ChunkId, out var list)) continue;
            var w0 = Math.Max(0.4, prop.Block?.Sx ?? 0.46);
            var d0 = Math.Max(0.4, prop.Block?.Sz ?? 0.42);
            if (KIT.TryGetValue(prop.Id, out var kit))
            {
                list.Add(new Def(prop.Id, prop.ChunkId, kit.Kind, kit.Catalog, prop.X, prop.Z, w0, d0, prop.Id, Array.Empty<string>(), prop.Label) { Story = prop.Story ?? 0, Kit = kit.Draw });
                continue;
            }
            if (!DRAWN.TryGetValue(prop.Id, out var nodes) || (prop.Story ?? 0) != 0) continue;
            var fixture = prop.Kind == "sofa" && prop.Label.Contains("chair", StringComparison.OrdinalIgnoreCase) ? "seat" : prop.Kind;
            var (kind, catalog) = PieceKind(prop.Kind, fixture);
            list.Add(new Def(prop.Id, prop.ChunkId, kind, catalog, prop.X, prop.Z, w0, d0, prop.Id, nodes, prop.Label) { Painted = prop.Id == "ash-lamp" ? new[] { "ash_lamp" } : null });
        }
        foreach (var piece in Furnish.Every)
        {
            if (!all.TryGetValue(piece.ChunkId, out var list)) continue;
            var (kind, catalog) = PieceKind(piece.Kind, piece.Fixture);
            list.Add(new Def(piece.Id, piece.ChunkId, kind, catalog, piece.X, piece.Z, Math.Max(0.4, piece.Sx), Math.Max(0.4, piece.Sz), piece.Id, Array.Empty<string>(), piece.Label) { Spare = Furnish.IsExtra(piece.Id) });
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
        all["ash-house"].Add(new Def("ash-plant", "ash-house", "prop", "living/plant", 12.4, 7.75, 0.44, 0.44, null, Array.Empty<string>(), "Plant")
        {
            // (The lane file's own plant is a bare ball whose pot is under the raised floor: the view takes it out.)
            Kit = new KitDraw("living/plant", 0, 0.58, 0.58, 0.58),
        });
        return BY_HOUSE = all;
    }

    /// <summary>The furnishings this house comes with (empty for anything but a lane house).</summary>
    public static IReadOnlyList<Def> Of(string? structureId) =>
        structureId != null && All().TryGetValue(structureId, out var list) ? list : Array.Empty<Def>();

    public static Def? ById(string? id) => id == null ? null : All().Values.SelectMany((list) => list).FirstOrDefault((def) => def.Id == id);

    /// <summary>The sim object a builtin piece is: the layout's own, or the placed piece's (<c>raised-</c>) for decor.</summary>
    public static string SimId(FurniturePiece piece, HouseholdModel? model = null) => ById(piece.Builtin)?.ObjectId ?? $"raised-{model?.ObjectPrefix}{piece.Id}";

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
        Story = def.Story,
        Paid = 0,
        Builtin = def.Id,
    };

    /// <summary>
    /// Take the adopted house's furnishings into the shell, each once (<see cref="HouseholdModel.Builtins"/> lists them,
    /// cleared ones too). A shell from before a piece could be taken in gets it now, where the lane has it; one that has
    /// them all is left alone. Not for a shell on its own lot. A newcomer's bed comes in too where <paramref name="world"/>
    /// has it.
    /// </summary>
    public static HouseholdModel Adopt(HouseholdModel model, World? world = null)
    {
        if (model.AdoptedStructureId == null) return model;
        var missing = Of(model.AdoptedStructureId).Where((def) => model.Builtins == null || !model.Builtins.Contains(def.Id))
            .Where((def) => !def.Spare || world?.Objects.Any((obj) => obj.Id == def.ObjectId) == true).ToList();
        // (The loft's pieces need its floor: a shell without the Ash stair has none.)
        if (!model.Stairs.Any((stair) => stair.Id == AshLoft.ASH_STAIR.Id)) missing.RemoveAll((def) => def.Story > 0);
        if (model.Builtins != null && missing.Count == 0) return model;
        var next = Model.CloneModel(model);
        next.Builtins ??= new List<string>();
        foreach (var def in missing)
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
