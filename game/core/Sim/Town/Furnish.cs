using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// What the lane's sparse houses lack for a whole day: a bed for Cedar and a second one for Birch
/// (two people, one bed), and a sink in the houses without one. Each piece is an existing Sculta
/// prop (<see cref="Piece.Model"/>, under <c>models/props</c>) the view draws where the sim puts it.
/// Whoever moves in later brings what the house is short of (<see cref="Settle"/>): a bed of their own in one of the
/// places set aside for one (<see cref="SPARES"/>), and somewhere to eat from and to wash if there is none.
/// They are kept in saves as build mode's raised pieces are (the layout does not know them).
/// </summary>
public static class Furnish
{
    public sealed record Piece(string Id, string Kind, string ChunkId, string Label, double X, double Z, double UseX, double UseZ, double Sx, double Sz, string Model)
    {
        /// <summary>Facing its use point, as the layout's pieces do.</summary>
        public double Yaw => Math.Atan2(UseX - X, UseZ - Z);
        /// <summary>What it is to use, where that is not its kind (an armchair is a sofa that seats one).</summary>
        public string? As { get; init; }
        public string Fixture => As ?? Kind;
    }

    public static readonly IReadOnlyList<Piece> PIECES = new Piece[]
    {
        new("cedar-bed", "bed", "cedar-house", "Cedar bed", -24.75, 10.85, -24.75, 9.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("cedar-sink", "sink", "cedar-house", "Cedar sink", -33.65, 9.6, -32.85, 9.6, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
        new("birch-bed-2", "bed", "birch-house", "Birch spare bed", -17.25, 10.85, -17.25, 9.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("willow-sink", "sink", "willow-house", "Willow sink", -7.35, -15.0, -8.15, -15.0, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
        new("moss-sink", "sink", "moss-house", "Moss sink", -24.35, -15.5, -25.15, -15.5, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
        new("orchard-sink", "sink", "orchard-house", "Orchard sink", 31.65, -15.5, 30.85, -15.5, 0.44, 0.54, "bathroom/pedestal-sink.glb"),
    };

    /// <summary>
    /// Something to enjoy in each house but Ash, by who lives there, and a desk where their work or their nature
    /// wants one: Ren's records and Adele's books and desk (the print shop), a television and a chair before it for Nia home off the ferry,
    /// records and an armchair for Soren, music and books for Maren up at night with her designs, a television and a
    /// desk for Tess's clinic notes, books, a chair and a desk for Hugo of the reading room. Only a new game is given
    /// them (<see cref="Enjoy"/>): an older save stays as it is, and what the player clears is not put back.
    /// </summary>
    public static readonly IReadOnlyList<Piece> COMFORTS = new Piece[]
    {
        new("birch-stereo", "stereo", "birch-house", "Birch record player", -17.65, 6.2, -16.85, 6.2, 0.32, 0.72, "../building/stereo.glb") { As = "radio" },
        new("birch-bookcase", "bookcase", "birch-house", "Birch bookcase", -15.6, 7.66, -15.6, 6.9, 0.98, 0.36, "living/bookshelf.glb"),
        new("birch-desk", "desk", "birch-house", "Birch desk", -13.0, 11.52, -13.0, 10.72, 1.28, 0.64, "bedroom/desk.glb"),
        new("maple-television", "television", "maple-house", "Maple television", 4.35, -14.6, 5.35, -14.6, 0.32, 0.92, "../building/television.glb"),
        new("maple-armchair", "sofa", "maple-house", "Maple armchair", 6.45, -14.6, 5.5, -14.6, 0.88, 0.9, "living/armchair.glb") { As = "seat" },
        new("cedar-stereo", "stereo", "cedar-house", "Cedar record player", -33.65, 7.6, -32.85, 7.6, 0.32, 0.72, "../building/stereo.glb") { As = "radio" },
        new("cedar-armchair", "sofa", "cedar-house", "Cedar armchair", -24.65, 7.6, -25.6, 7.6, 0.88, 0.9, "living/armchair.glb") { As = "seat" },
        new("willow-stereo", "stereo", "willow-house", "Willow record player", -17.65, -14.0, -16.85, -14.0, 0.32, 0.72, "../building/stereo.glb") { As = "radio" },
        new("willow-bookcase", "bookcase", "willow-house", "Willow bookcase", -7.34, -17.6, -8.1, -17.6, 0.36, 0.98, "living/bookshelf.glb"),
        new("willow-desk", "desk", "willow-house", "Willow desk", -9.4, -12.48, -9.4, -13.28, 1.28, 0.64, "bedroom/desk.glb"),
        new("moss-television", "television", "moss-house", "Moss television", -32.2, -12.36, -32.2, -13.36, 0.92, 0.32, "../building/television.glb"),
        new("moss-armchair", "sofa", "moss-house", "Moss armchair", -32.2, -14.4, -32.2, -13.45, 0.9, 0.88, "living/armchair.glb") { As = "seat" },
        new("moss-desk", "desk", "moss-house", "Moss desk", -26.0, -12.48, -26.0, -13.28, 1.28, 0.64, "bedroom/desk.glb"),
        new("orchard-bookcase", "bookcase", "orchard-house", "Orchard bookcase", 20.34, -13.4, 21.1, -13.4, 0.36, 0.98, "living/bookshelf.glb"),
        new("orchard-armchair", "sofa", "orchard-house", "Orchard armchair", 22.9, -12.65, 22.9, -13.6, 0.9, 0.88, "living/armchair.glb") { As = "seat" },
        new("orchard-desk", "desk", "orchard-house", "Orchard desk", 29.0, -12.48, 29.0, -13.28, 1.28, 0.64, "bedroom/desk.glb"),
    };

    /// <summary>
    /// Where a newcomer's bed goes, house by house, in the order they are used: each clear of the walls, the doors, the
    /// other pieces and where those are used from. Not in a house until somebody needs one.
    /// </summary>
    public static readonly IReadOnlyList<Piece> SPARES = new Piece[]
    {
        new("ash-spare-bed-1", "bed", "ash-house", "Ash spare bed", 4.75, 11.85, 4.75, 10.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("ash-spare-bed-2", "bed", "ash-house", "Ash guest bed", 8.35, 4.3, 8.35, 6.1, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("birch-spare-bed-1", "bed", "birch-house", "Birch spare bed", -15.2, 10.85, -15.2, 9.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("birch-spare-bed-2", "bed", "birch-house", "Birch guest bed", -8.15, 6.6, -10.0, 6.6, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("birch-spare-bed-3", "bed", "birch-house", "Birch box-room bed", -8.15, 4.4, -10.0, 4.4, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("cedar-spare-bed-1", "bed", "cedar-house", "Cedar spare bed", -26.75, 10.85, -26.75, 9.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("cedar-spare-bed-2", "bed", "cedar-house", "Cedar guest bed", -30.9, 10.85, -30.9, 9.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("cedar-spare-bed-3", "bed", "cedar-house", "Cedar box-room bed", -25.15, 6.2, -27.0, 6.2, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("maple-spare-bed-1", "bed", "maple-house", "Maple spare bed", 10.6, -22.85, 10.6, -21.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("maple-spare-bed-2", "bed", "maple-house", "Maple guest bed", 8.6, -22.85, 8.6, -21.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("maple-spare-bed-3", "bed", "maple-house", "Maple box-room bed", 14.85, -16.5, 13.0, -16.5, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("willow-spare-bed-1", "bed", "willow-house", "Willow spare bed", -11.8, -22.85, -11.8, -21.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("willow-spare-bed-2", "bed", "willow-house", "Willow guest bed", -13.6, -22.85, -13.6, -21.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("willow-spare-bed-3", "bed", "willow-house", "Willow box-room bed", -16.85, -16.5, -15.0, -16.5, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("moss-spare-bed-1", "bed", "moss-house", "Moss spare bed", -28.0, -21.85, -28.0, -20.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("moss-spare-bed-2", "bed", "moss-house", "Moss guest bed", -29.7, -21.85, -29.7, -20.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("moss-spare-bed-3", "bed", "moss-house", "Moss box-room bed", -32.85, -16.0, -31.0, -16.0, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("orchard-spare-bed-1", "bed", "orchard-house", "Orchard spare bed", 26.9, -21.85, 26.9, -20.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("orchard-spare-bed-2", "bed", "orchard-house", "Orchard guest bed", 25.2, -21.85, 25.2, -20.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("orchard-spare-bed-3", "bed", "orchard-house", "Orchard box-room bed", 21.15, -16.0, 23.0, -16.0, 1.98, 1.12, "bedroom/single-bed.glb"),
        // The four big houses across the lane sleep eight at a pinch: a full household moves in with beds for all (core/Sim/Story/Casting).
        new("maple-spare-bed-4", "bed", "maple-house", "Maple window bed", 11.91, -22.85, 11.91, -21.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("maple-spare-bed-5", "bed", "maple-house", "Maple corner bed", 5.14, -23.28, 7.0, -23.28, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("maple-spare-bed-6", "bed", "maple-house", "Maple back bed", 14.64, -23.28, 12.79, -23.28, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("maple-spare-bed-7", "bed", "maple-house", "Maple side bed", 5.14, -20.0, 7.0, -20.0, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("willow-spare-bed-4", "bed", "willow-house", "Willow window bed", -15.19, -22.85, -15.19, -21.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("willow-spare-bed-5", "bed", "willow-house", "Willow back bed", -7.89, -22.85, -7.89, -21.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("willow-spare-bed-6", "bed", "willow-house", "Willow corner bed", -16.85, -20.0, -15.0, -20.0, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("willow-spare-bed-7", "bed", "willow-house", "Willow side bed", -16.85, -18.5, -15.0, -18.5, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("moss-spare-bed-4", "bed", "moss-house", "Moss window bed", -31.19, -21.85, -31.19, -20.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("moss-spare-bed-5", "bed", "moss-house", "Moss corner bed", -32.85, -19.0, -31.0, -19.0, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("moss-spare-bed-6", "bed", "moss-house", "Moss side bed", -32.85, -17.6, -31.0, -17.6, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("moss-spare-bed-7", "bed", "moss-house", "Moss back bed", -25.16, -17.3, -27.0, -17.3, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("orchard-spare-bed-4", "bed", "orchard-house", "Orchard window bed", 22.71, -21.85, 22.71, -20.0, 1.12, 1.98, "bedroom/single-bed.glb"),
        new("orchard-spare-bed-5", "bed", "orchard-house", "Orchard corner bed", 21.15, -19.0, 23.0, -19.0, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("orchard-spare-bed-6", "bed", "orchard-house", "Orchard side bed", 21.15, -17.6, 23.0, -17.6, 1.98, 1.12, "bedroom/single-bed.glb"),
        new("orchard-spare-bed-7", "bed", "orchard-house", "Orchard front bed", 21.15, -14.7, 23.0, -14.7, 1.98, 1.12, "bedroom/single-bed.glb"),
    };

    /// <summary>Where a cot stands while a house has a baby or a toddler (core/Sim/Family): each clear of the walls, the doors, every other piece and where those are used from.</summary>
    public static readonly IReadOnlyList<Piece> COTS = new Piece[]
    {
        new("ash-cot", "cot", "ash-house", "Ash cot", 11.45, 7.6, 11.45, 6.82, 1.24, 0.72, "bedroom/cot.glb"),
        new("birch-cot", "cot", "birch-house", "Birch cot", -8.75, 8.55, -8.75, 9.33, 1.24, 0.72, "bedroom/cot.glb"),
        new("cedar-cot", "cot", "cedar-house", "Cedar cot", -28.7, 11.5, -28.7, 10.72, 1.24, 0.72, "bedroom/cot.glb"),
        new("maple-cot", "cot", "maple-house", "Maple cot", 15.45, -21.2, 14.67, -21.2, 0.72, 1.24, "bedroom/cot.glb"),
        new("willow-cot", "cot", "willow-house", "Willow cot", -9.4, -23.45, -9.4, -22.67, 1.24, 0.72, "bedroom/cot.glb"),
        new("moss-cot", "cot", "moss-house", "Moss cot", -25.8, -22.45, -25.8, -21.67, 1.24, 0.72, "bedroom/cot.glb"),
        new("orchard-cot", "cot", "orchard-house", "Orchard cot", 31.45, -20.2, 30.67, -20.2, 0.72, 1.24, "bedroom/cot.glb"),
    };

    /// <summary>Everything a house can have been given: the lane's own, a new game's comforts, the newcomers' and a cot.</summary>
    public static IEnumerable<Piece> Every => PIECES.Concat(COMFORTS).Concat(SPARES).Concat(COTS);

    static readonly string[] KEYS = { "id", "kind", "chunkId", "label", "x", "z", "yaw", "useX", "useZ", "block", "servings", "fixture", "lit", "occupantId" };

    public static Piece? PieceById(string id) => Every.FirstOrDefault((piece) => piece.Id == id);

    /// <summary>A place set aside for a newcomer, empty until one comes.</summary>
    public static bool IsSpare(string id) => SPARES.Any((piece) => piece.Id == id);

    /// <summary>In a house only if this world was given it: a newcomer's bed, or a new game's comfort.</summary>
    public static bool IsExtra(string id) => IsSpare(id) || COTS.Any((piece) => piece.Id == id) || COMFORTS.Any((piece) => piece.Id == id);

    static readonly HashSet<string> ARMCHAIRS = COMFORTS.Where((piece) => piece.As == "seat").Select((piece) => piece.Id).ToHashSet();

    /// <summary>A seat sat in from its front, its back away from where it is walked up to (the lane's own chairs are drawn up to a table instead).</summary>
    public static bool SeatedFromFront(string id) => id.StartsWith("raised-", StringComparison.Ordinal) || ARMCHAIRS.Contains(id);

    /// <summary>Give the houses what their people enjoy (a new game, once).</summary>
    public static void Enjoy(World world)
    {
        foreach (var piece in COMFORTS)
            if (world.Objects.All((obj) => obj.Id != piece.Id) && world.Households.Any((home) => home.HomeChunkId == piece.ChunkId && home.MemberIds.Count > 0)) world.Objects.Add(ObjectOf(piece));
    }

    /// <summary>
    /// The house as the lane has it, with its people's comforts and without the beds and the cot set down for whoever moved in: they are to stand elsewhere, in a house
    /// about to be fitted out for them (<see cref="LaneInteriors"/>). Ash House's second bed is part of its plan.
    /// </summary>
    internal static void Bare(World world, string house)
    {
        var objects = world.Objects.Where((obj) => obj.ChunkId != house || !IsSpare(obj.Id) && obj.Kind != "cot").ToList();
        foreach (var piece in PIECES.Concat(COMFORTS).Concat(SPARES.Where((spare) => spare.Id == "ash-spare-bed-1")))
            if (piece.ChunkId == house && objects.All((obj) => obj.Id != piece.Id)) objects.Add(ObjectOf(piece));
        world.Objects = objects;
    }

    /// <summary>Put in any piece a lived-in house lacks (a house with nobody in it stays as it is).</summary>
    public static void Ensure(World world)
    {
        Ensure(world, null);
    }

    static void Ensure(World world, string? house)
    {
        foreach (var piece in PIECES)
        {
            if (house != null && piece.ChunkId != house) continue;
            if (world.Objects.Any((obj) => obj.Id == piece.Id)) continue;
            // Cleared in build mode: it stays gone.
            if (world.Buildings.TryGetValue(piece.ChunkId, out var shell) && Builtins.Cleared(shell, piece.Id)) continue;
            if (!world.Households.Any((home) => home.HomeChunkId == piece.ChunkId && home.MemberIds.Count > 0)) continue;
            world.Objects.Add(ObjectOf(piece));
        }
    }

    static SimObject ObjectOf(Piece piece) => JsJson.WithKeys(new SimObject
    {
        Id = piece.Id,
        Kind = piece.Kind,
        ChunkId = piece.ChunkId,
        Label = piece.Label,
        X = piece.X,
        Z = piece.Z,
        Yaw = piece.Yaw,
        UseX = piece.UseX,
        UseZ = piece.UseZ,
        Block = new Block(piece.Sx, piece.Sz),
        Servings = null,
        Fixture = piece.Fixture,
        Lit = null,
        OccupantId = null,
    }, KEYS);

    // ---- Newcomers ---------------------------------------------------------------------------------

    /// <summary>
    /// Somebody has just come to live in this household: see that the house has a bed for them, food kept in it and
    /// somewhere to wash. Add beds until everyone has one or the home fills up. A house as the lane has it
    /// gets a piece in one of its set places; one the player edits gets an ordinary piece of its own where there is room,
    /// clear of everything built (what the player cleared stays cleared: this is a new one). Not in the parity world.
    /// </summary>
    public static void Settle(World world, string householdId) => Settle(world, householdId, tell: true);

    /// <summary>A new day: whoever came when there was no room for a bed is tried again, room having been made since perhaps.</summary>
    public static void Morning(World world)
    {
        foreach (var id in world.Town?.BedShort?.ToList() ?? new()) Settle(world, id, tell: false);
    }

    internal static void SettleAfterMove(World world, string householdId) => Settle(world, householdId, tell: true, moving: true);

    static void Settle(World world, string householdId, bool tell, bool moving = false)
    {
        if (!Rhythm.On(world)) return;
        var home = world.Households.FirstOrDefault((item) => item.Id == householdId);
        if (home == null || Layout.StructureById(home.HomeChunkId) is not { Kind: "house" })
        {
            NoteShort(world.Town!, householdId, false);
            return;
        }
        var house = home.HomeChunkId;
        Ensure(world, house);
        // (What the player has built since the last step counts too.)
        if (EditsHouse(world, house)) BuildLife.PublishHousehold(world);
        int Have(params string[] fixtures) =>
            world.Objects.Count((obj) => obj.ChunkId == house && obj.Unreachable != true && fixtures.Contains(ObjectActions.FixtureOf(obj)));
        var beds = Have("bed");
        while (beds < home.MemberIds.Count && Bring(world, house, "bed", moving ? home.Id : null))
        {
            var after = Have("bed");
            if (after <= beds) break;
            beds = after;
        }
        var room = beds >= home.MemberIds.Count;
        NoteShort(world.Town!, home.Id, !room);
        if (!room && tell)
            Life.Tell(world, $"There is no room for another bed at {home.Name}. Clear a space in Build", home.MemberIds.ToList(), kind: "bed", weight: 40, story: $"{home.Name} is a bed short");
        if (Have("larder", "cupboard") == 0) Bring(world, house, "cupboard");
        if (Have("sink", "shower", "tub") == 0) Bring(world, house, "sink");
    }

    /// <summary>A little one lives here: see that there is a cot.</summary>
    public static void Cot(World world, string householdId)
    {
        var house = world.Households.FirstOrDefault((item) => item.Id == householdId)?.HomeChunkId;
        if (house == null || world.Objects.Any((obj) => obj.Kind == "cot" && obj.ChunkId == house)) return;
        if (EditsHouse(world, house)) BuildLife.PublishHousehold(world);
        Bring(world, house, "cot");
    }

    /// <summary>The last little one has a bed now: the cot is put away.</summary>
    public static void PackCot(World world, string householdId)
    {
        var house = world.Households.FirstOrDefault((item) => item.Id == householdId)?.HomeChunkId;
        if (house == null) return;
        foreach (var cot in world.Objects.Where((obj) => obj.Kind == "cot" && obj.ChunkId == house).ToList())
        {
            foreach (var agent in world.Agents)
                if (Channels.RunningActivities(agent).Any((action) => action.ObjectId == cot.Id || action.Next?.ObjectId == cot.Id)) Actions.CancelAction(world, agent);
            foreach (var agent in world.Agents)
            {
                agent.Queue?.RemoveAll((use) => use.ObjectId == cot.Id);
                agent.Channels?.Paused.RemoveAll((paused) => paused.Action.ObjectId == cot.Id);
            }
            // (One stood there by build mode is a piece of the house, and stays.)
            if (cot.Id.StartsWith("raised-", StringComparison.Ordinal))
            {
                // (Unless it came with the family, which nobody paid for.)
                if (world.Buildings.TryGetValue(house, out var fitted) && fitted.Furniture.FirstOrDefault((item) => item.Id.StartsWith("newcomer-cot", StringComparison.Ordinal) && item.Paid == 0 && cot.Id.EndsWith(item.Id, StringComparison.Ordinal)) is { } brought)
                {
                    world.Buildings[house] = fitted with { Furniture = fitted.Furniture.Where((item) => item != brought).ToList() };
                    world.BuildRevision += 1;
                    BuildLife.PublishHousehold(world);
                }
                continue;
            }
            world.Objects = world.Objects.Where((obj) => obj.Id != cot.Id).ToList();
            // (And out of the plan of an edited house, or it stood there again as soon as the house was next put up: but not in a loaded game.)
            if (!world.Buildings.TryGetValue(house, out var model) || Builtins.Of(model.AdoptedStructureId).FirstOrDefault((def) => def.ObjectId == cot.Id) is not { } own || !model.Furniture.Any((item) => item.Builtin == own.Id)) continue;
            world.Buildings[house] = model with { Furniture = model.Furniture.Where((item) => item.Builtin != own.Id).ToList() };
            world.BuildRevision += 1;
        }
    }

    static bool EditsHouse(World world, string house) => world.Buildings.TryGetValue(house, out var model) && model.Walls.Count > 0;

    static void NoteShort(TownState town, string home, bool isShort)
    {
        if (isShort == (town.BedShort?.Contains(home) == true)) return;
        if (isShort) (town.BedShort ??= new()).Add(home);
        else if (town.BedShort!.Remove(home) && town.BedShort.Count == 0) town.BedShort = null;
    }

    /// <summary>Put the piece in; false when there is nowhere for it.</summary>
    static bool Bring(World world, string house, string kind, string? movingHousehold = null)
    {
        HouseholdModel model;
        if (!EditsHouse(world, house))
        {
            var spot = (kind == "cot" ? COTS : SPARES).FirstOrDefault((piece) => piece.ChunkId == house && piece.Kind == kind && !world.Objects.Any((obj) => obj.Id == piece.Id));
            // (A new list, as a publish makes one: what is cached by it sees the change.)
            if (spot != null) world.Objects = world.Objects.Append(ObjectOf(spot)).ToList();
            if (spot != null) return true;
            // A whole household may need more beds than the lane's preset spare places.
            if (movingHousehold == null) return false;
            model = BuildLife.ShellFor(world, movingHousehold, house);
        }
        else model = world.Buildings[house];
        if (FreePlace(model, house, kind) is not { } placed) return false;
        world.Buildings[house] = placed;
        world.BuildRevision += 1;
        BuildLife.PublishHousehold(world);
        return true;
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> ROOM = new();

    /// <summary>
    /// How many beds this house will have for a household of so many, once they have moved in: those it has, and those <see cref="Bring"/>
    /// would find a place for, found the same way. (Trying them out in a fitted house takes a moment, so what came of it is kept, by how the house stands.)
    /// </summary>
    internal static int BedsFor(World world, string house, int most)
    {
        var beds = world.Objects.Count((obj) => obj.ChunkId == house && obj.Unreachable != true && ObjectActions.FixtureOf(obj) == "bed");
        if (!EditsHouse(world, house))
            return Math.Max(beds, Math.Min(most, beds + PIECES.Concat(SPARES).Count((piece) => piece.ChunkId == house && piece.Kind == "bed" && !world.Objects.Any((obj) => obj.Id == piece.Id))));
        if (beds >= most) return beds;
        var model = world.Buildings[house];
        var key = string.Join(";", model.Furniture.Select((piece) => $"{piece.Kind}{piece.Catalog}{piece.Position.X.Written("R")},{piece.Position.Z.Written("R")},{piece.Rotation.Written("R")},{(piece.Story ?? 0).Written()}").Concat(model.Walls.Select((wall) => $"{wall.A.X.Written("R")},{wall.A.Z.Written("R")},{wall.B.X.Written("R")},{wall.B.Z.Written("R")},{(wall.Story ?? 0).Written()}")).Concat(model.Openings.Select((gap) => $"{gap.WallId}{gap.Along.Written("R")}{gap.Kind}")).Prepend($"{house}{beds}/{most}"));
        return ROOM.GetOrAdd(key, (_) =>
        {
            var found = beds;
            for (var next = model; found < most && FreePlace(next, house, "bed") is { } placed; next = placed) found++;
            return found;
        });
    }

    /// <summary>What a newcomer brings to a shell: (piece kind, catalogue, footprint).</summary>
    public static readonly IReadOnlyDictionary<string, (string Kind, string Catalog, double Width, double Depth)> Brought =
        new Dictionary<string, (string, string, double, double)>
        {
            ["bed"] = ("bed", "bed", 1.15, 1.85),
            ["cupboard"] = ("cupboard", "cupboard", 0.7, 0.55),
            ["cot"] = ("prop", "bedroom/cot", 1.26, 0.74),
            ["sink"] = ("prop", "sink", 1.3, 0.58),
        };

    /// <summary>
    /// The shell with the piece set down: against a wall if it can be, else out in the room, the ground floor before the ones above, wherever build mode's own rules let it stand
    /// (inside a room, off every wall, piece and doorway, shutting nobody out), or null when the house is full.
    /// </summary>
    internal static HouseholdModel? FreePlace(HouseholdModel model, string house, string kind)
    {
        var (piece, catalog, width, depth) = Brought.GetValueOrDefault(kind, Brought["sink"]);
        var serial = 1;
        string Id() => $"newcomer-{kind}-{serial}";
        while (model.Furniture.Any((item) => item.Id == Id())) serial++;
        return FindSpace(model, new FurniturePiece
        {
            Id = Id(), Kind = piece, Catalog = catalog, Footprint = new Footprint(width, depth), Paid = 0,
        });
    }

    // Keep the original walks to the beds, kitchen and bathroom free. In a
    // crowded move the return walk matters too: a second person must be
    // able to pass the first without squeezing into the new furniture.
    internal sealed class Unloading
    {
        internal readonly Vec2[] Aisles;
        readonly Dictionary<(string Kind, string? Catalog, double Width, double Depth),
            HashSet<(double X, double Z, double Rotation, double Story)>> scanned = new();

        internal Unloading(HouseholdModel target)
        {
            var clear = HomePlots.Approach(target).ToHashSet();
            HomePlots.Inspect(target, clear);
            foreach (var stair in target.Stairs)
            {
                var (foot, land) = Stories.StairEnds(stair);
                if ((stair.Story ?? 0) == 0) clear.Add(foot);
                if (Stories.DestinationStory(stair) == 0) clear.Add(land);
            }
            Aisles = clear.ToArray();
        }

        // Adding boxes only takes space away. Don't scan the same positions
        // all over again for the next identical piece.
        internal HashSet<(double X, double Z, double Rotation, double Story)> Tried(FurniturePiece piece)
        {
            var shape = (piece.Kind, piece.Catalog, piece.Footprint.Width, piece.Footprint.Depth);
            if (!scanned.TryGetValue(shape, out var tried)) scanned[shape] = tried = new();
            return tried;
        }
    }

    internal static HouseholdModel? FindSpace(HouseholdModel model, FurniturePiece item, Unloading? plan = null)
    {
        var (width, depth) = (item.Footprint.Width, item.Footprint.Depth);
        var fixture = BuildLife.FixtureOfPiece(item);
        var sink = fixture == "sink";
        HashSet<string>? existing = null;
        var plot = HomePlots.Find(model.ResidencePlaceId) != null;
        bool? ready = null;
        var approach = plan?.Aisles ?? HomePlots.Approach(model).ToArray();
        var triedSpots = plan?.Tried(item);
        bool InEntry(FurniturePiece p)
        {
            if ((p.Story ?? 0) != 0 || !Occupy.Blocks(p)) return false;
            var span = Occupy.PieceSpan(p);
            return approach.Any(at => Geom.DistToSegment(span.A, span.B, at) < span.Thickness / 2 + Grid.BODY_RADIUS + .1);
        }
        bool Fits(HouseholdModel next)
        {
            // Furniture cannot change the walls or close a room. Check the
            // entrance and the actual use spots in one walk of this layout.
            if (!Occupy.Blocks(item)) return true;
            var access = HomePlots.Inspect(next);
            if (plot && !HomePlots.Check(next, access).Ready && (ready ??= HomePlots.Check(model).Ready)) return false;
            var usable = access.Usable;
            existing ??= HomePlots.Inspect(model).Usable;
            if (!existing.IsSubsetOf(usable)) return false;
            if (fixture is "bed" or "larder" or "cupboard" or "toilet" or "sink" or "cot" && !usable.Contains(item.Id)) return false;
            if (!sink) return true;
            // A newcomer brings this piece. Keep looking along the wall
            // until there is space in front, without moving anything else.
            var added = next.Furniture.First(p => p.Id == item.Id);
            var spot = BuildLife.UseOffset(added);
            var story = added.Story ?? 0;
            return !next.Walls.Any(w => (w.Story ?? 0) == story &&
                Geom.DistToSegment(w.A, w.B, spot) < Grid.BODY_RADIUS + w.Thickness / 2) &&
                !next.Furniture.Any(p =>
                {
                    if (p.Id == item.Id || (p.Story ?? 0) != story || !Occupy.Blocks(p)) return false;
                    var span = Occupy.PieceSpan(p);
                    return Geom.DistToSegment(span.A, span.B, spot) < Grid.BODY_RADIUS + span.Thickness / 2;
                }) && Reach.Of(next, story)?.ReachedAt(spot.X, spot.Z) == true;
        }
        // The model and its rooms stay fixed throughout this search. Skip
        // obvious clashes before deriving rooms, cloning or flooding a house.
        var obstacles = model.Furniture.Where(p => !Validate.Layered(item, p)).ToArray();
        HouseholdModel? Try(FurniturePiece tried)
        {
            if (triedSpots?.Add((tried.Position.X, tried.Position.Z, tried.Rotation, tried.Story ?? 0)) == false) return null;
            if (InEntry(tried)) return null;
            foreach (var p in obstacles)
            {
                if ((p.Story ?? 0) != tried.Story) continue;
                var dx = tried.Position.X - p.Position.X;
                var dz = tried.Position.Z - p.Position.Z;
                var min = (Math.Min(width, depth) + Math.Min(p.Footprint.Width, p.Footprint.Depth)) / 2;
                if (dx * dx + dz * dz < min * min) return null;
            }
            return Validate.TryAddFurniture(model, tried) is { Ok: true, Value: { } next } && Fits(next) ? next : null;
        }
        FurniturePiece At(double x, double z, double rotation, double story) =>
            item with { Rotation = rotation, Story = story, Position = new Vec2(x, z) };
        for (var story = 0; story <= Stories.MAX_STORY; story++)
        foreach (var room in Rooms.DeriveRooms(model, story).OrderByDescending((room) => Math.Abs(Geom.PolygonArea(room.Polygon))))
        {
            // Each wall of the room in turn, the piece's back to it.
            for (var i = 0; i < room.Polygon.Count; i++)
            {
                var a = room.Polygon[i];
                var b = room.Polygon[(i + 1) % room.Polygon.Count];
                var length = Geom.Dist(a, b);
                if (length < width + 0.3) continue;
                var (ux, uz) = ((b.X - a.X) / length, (b.Z - a.Z) / length);
                foreach (var side in new[] { 1, -1 })
                {
                    var (nx, nz) = (-uz * side, ux * side);
                    if (!Geom.PointInPolygon(new Vec2((a.X + b.X) / 2 + nx * 0.3, (a.Z + b.Z) / 2 + nz * 0.3), room.Polygon)) continue;
                    var out_ = depth / 2 + 0.17;
                    for (var along = width / 2 + 0.2; along <= length - width / 2 - 0.2; along += 0.25)
                    {
                        var tried = At(a.X + ux * along + nx * out_, a.Z + uz * along + nz * out_, Math.Atan2(nx, nz), story);
                        if (Try(tried) is { } next) return next;
                    }
                }
            }
            // No wall has the length free: standing out in the room, either way round.
            for (var x = room.Polygon.Min((p) => p.X) + 0.5; x < room.Polygon.Max((p) => p.X); x += 0.5)
                for (var z = room.Polygon.Min((p) => p.Z) + 0.5; z < room.Polygon.Max((p) => p.Z); z += 0.5)
                {
                    if (!Geom.PointInPolygon(new Vec2(x, z), room.Polygon)) continue;
                    foreach (var turned in new[] { 0, Math.PI / 2 })
                        if (Try(At(x, z, turned, story)) is { } next) return next;
                }
        }
        return null;
    }
}
