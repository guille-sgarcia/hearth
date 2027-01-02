using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>
/// The furniture made for homes (<c>art/sculta/home</c>, rebuilt with <c>npm run model:home</c> into
/// <c>public/models/props/home</c>): the common pieces in three grades, the small things that make a room
/// someone's, things to do, and the garden's. A graded piece works as well as one bettered from the purse
/// (<c>HomePurse.Grade</c>), so its price keeps to what bettering costs.
/// </summary>
public static class HomeShelf
{
    static ShelfEntry H(string id, string label, double price, double width, double depth, double decor, string? use, string? swatches, string? mount = null, double light = 0, double? top = null, double? hang = null, int grade = 0) => new()
    {
        Id = id, Label = label, Group = "furnish", Tool = "prop", Price = price, Kind = "prop", Catalog = "home/" + id, Footprint = new Footprint(width, depth),
        Decor = decor, Use = use, Swatches = swatches, Mount = mount, Light = light, Top = top, Hang = hang, Grade = grade,
    };

    const string PAINTED = "wood+paint", COVERED = "wood+fabric";

    /// <summary>What the household uses every day, each kind plain, good and fine.</summary>
    public static readonly IReadOnlyList<ShelfEntry> GRADED = new[]
    {
        H("bed-plain", "Plain bed", 12, 1.05, 2.0, 0.5, "bed", COVERED),
        H("bed-good", "Good bed", 95, 1.4, 2.16, 1.5, "bed", COVERED, grade: 1),
        H("bed-fine", "Fine bed", 270, 1.8, 2.2, 3, "bed", COVERED, grade: 2),
        H("sofa-plain", "Plain sofa", 10, 1.7, 0.82, 0.5, "lounge", COVERED),
        H("sofa-good", "Good sofa", 45, 2.0, 0.88, 1.5, "lounge", COVERED, grade: 1),
        H("sofa-fine", "Fine sofa", 120, 2.16, 0.9, 3, "lounge", COVERED, grade: 2),
        H("chair-plain", "Plain chair", 4, 0.45, 0.45, 0.25, "seat", PAINTED),
        H("chair-good", "Good chair", 14, 0.46, 0.5, 0.5, "seat", COVERED, grade: 1),
        H("chair-fine", "Fine chair", 38, 0.48, 0.52, 1, "seat", COVERED, grade: 2),
        H("table-plain", "Plain table", 6, 1.1, 0.7, 0.5, "table", PAINTED, top: 0.75),
        H("table-good", "Good table", 30, 1.42, 0.84, 1.5, "table", COVERED, top: 0.75, grade: 1),
        H("table-fine", "Fine table", 85, 1.7, 0.94, 3, "table", "wood", top: 0.75, grade: 2),
        H("stove-plain", "Plain stove", 9, 0.62, 0.64, 0.25, "counter", null),
        H("stove-good", "Good stove", 95, 0.76, 0.66, 1, "counter", null, grade: 1),
        H("stove-fine", "Fine stove", 270, 1.08, 0.74, 2, "counter", null, grade: 2),
        H("fridge-plain", "Plain fridge", 10, 0.6, 0.64, 0.25, "larder", null),
        H("fridge-good", "Good fridge", 85, 0.7, 0.7, 1, "larder", null, grade: 1),
        H("fridge-fine", "Fine fridge", 240, 1.0, 0.72, 2, "larder", "wood", grade: 2),
        H("sink-plain", "Plain sink", 8, 0.72, 0.54, 0.25, "sink", COVERED),
        H("sink-good", "Good sink", 45, 0.96, 0.6, 1, "sink", PAINTED, grade: 1),
        H("sink-fine", "Fine sink", 125, 1.28, 0.66, 2, "sink", "wood", grade: 2),
        H("bath-plain", "Plain bath", 10, 0.76, 1.54, 0.25, "tub", PAINTED),
        H("bath-good", "Good bath", 75, 0.92, 1.64, 1.5, "tub", null, grade: 1),
        H("bath-fine", "Fine bath", 220, 0.88, 1.6, 3, "tub", null, grade: 2),
        H("desk-plain", "Plain desk", 8, 1.05, 0.54, 0.5, "desk", PAINTED),
        H("desk-good", "Good desk", 75, 1.28, 0.62, 1.5, "desk", "wood", light: 0.5, grade: 1),
        H("desk-fine", "Fine desk", 215, 1.58, 0.78, 3, "desk", "wood", light: 0.5, grade: 2),
        H("tv-plain", "Plain television", 20, 0.68, 0.44, 0.5, "television", "wood"),
        H("tv-good", "Good television", 90, 1.24, 0.44, 1, "television", "wood", grade: 1),
        H("tv-fine", "Fine television", 240, 1.84, 0.5, 2, "television", "wood", grade: 2),
        H("lamp-plain", "Plain lamp", 4, 0.4, 0.4, 0.5, "lamp", "fabric", light: 1),
        H("lamp-good", "Good lamp", 14, 0.5, 0.5, 1.5, "lamp", COVERED, light: 1, grade: 1),
        H("lamp-fine", "Fine lamp", 36, 0.5, 0.5, 3, "lamp", null, light: 1.5, grade: 2),
        // (For training: sized as the club's, docs/swarm/CLUB.md, so the same clips fit them.)
        H("treadmill-plain", "Plain treadmill", 24, 0.78, 1.76, 0.25, "treadmill", null),
        H("treadmill-good", "Good treadmill", 85, 0.82, 1.84, 0.5, "treadmill", null, grade: 1),
        H("treadmill-fine", "Fine treadmill", 230, 0.88, 1.88, 1, "treadmill", "wood", grade: 2),
        H("weights-plain", "Plain weights", 16, 1.58, 1.28, 0.25, "press", COVERED),
        H("weights-good", "Good weights", 60, 1.72, 1.28, 0.5, "press", "fabric", grade: 1),
        H("weights-fine", "Fine weights", 170, 1.88, 1.28, 1, "press", "wood", grade: 2),
    };

    /// <summary>The small things, and what there is to do with an afternoon.</summary>
    public static readonly IReadOnlyList<ShelfEntry> DECOR = new[]
    {
        H("shelf-books", "Wall shelf", 8, 0.86, 0.4, 2, "bookcase", "wood", "wall"),
        H("books-stack", "Pile of books", 3, 0.4, 0.4, 1, null, null, "top"),
        H("picture-tides", "Tide painting", 9, 0.94, 0.4, 3, "art", "wood", "wall"),
        H("picture-stones", "Stones print", 7, 0.58, 0.4, 2.5, "art", null, "wall"),
        H("picture-garden", "Three leaf prints", 8, 1.04, 0.4, 2.5, "art", "wood", "wall"),
        H("vase-tall", "Tall vase", 6, 0.42, 0.42, 2, null, null),
        H("vase-flowers", "Jug of flowers", 4, 0.4, 0.4, 2, null, null, "top"),
        H("rug-round", "Braided rug", 9, 2.05, 2.05, 2, "rug", "fabric", "flat"),
        H("rug-woven", "Woven rug", 22, 2.72, 1.76, 3, "rug", null, "flat"),
        H("clock-wall", "Wall clock", 6, 0.4, 0.4, 1.5, null, "wood", "wall", hang: 1.75),
        H("curtains", "Curtains", 10, 1.98, 0.4, 2, null, "fabric", "wall", hang: 1.13),
        H("jars", "Kitchen jars", 4, 0.46, 0.4, 1, null, null, "top"),
        H("toy-horse", "Rocking horse", 14, 0.4, 0.9, 2, null, "wood"),
        H("toy-blocks", "Blocks and train", 4, 0.44, 0.4, 1, null, null),
        H("plant-palm", "Broad-leaved plant", 8, 0.7, 0.7, 3, "plant", "wood"),
        H("plant-snake", "Sword plant", 5, 0.4, 0.4, 2, "plant", null),
        H("record-player", "Record player", 24, 0.64, 0.48, 2, "radio", "wood"),
        H("easel", "Easel", 16, 0.72, 0.68, 1.5, "easel", "wood"),
        H("chess-table", "Chess table", 18, 0.68, 0.68, 2, "chess", "wood"),
        H("guitar", "Guitar", 20, 0.42, 0.42, 1.5, "guitar", null),
        H("telescope", "Telescope", 30, 0.6, 0.64, 2, "telescope", "wood"),
        H("exercise-mat", "Exercise mat", 6, 0.84, 1.64, 0.25, "mat", null, "flat"),
        H("mat-good", "Good exercise mat", 18, 0.84, 1.76, 0.5, "mat", null, "flat", grade: 1),
        H("mat-fine", "Fine exercise mat", 45, 0.9, 1.78, 1, "mat", COVERED, "flat", grade: 2),
        H("garden-seat", "Slatted bench", 14, 1.36, 0.66, 1.5, "bench", "wood"),
        H("brick-grill", "Brick grill", 32, 1.18, 0.74, 1.5, "grill", null),
        H("swing-seat", "Swing seat", 40, 1.92, 1.24, 3, "bench", COVERED),
        H("mailbox", "Letter box", 5, 0.4, 0.5, 1, null, "wood"),
        H("planter", "Lavender planter", 9, 1.04, 0.44, 3, "plant", "wood"),
    };

    /// <summary>The kit's and the older pieces' tops, by shelf id (metres): what a small thing can stand on.</summary>
    public static readonly IReadOnlyDictionary<string, double> TOPS = new Dictionary<string, double>
    {
        ["table"] = .765, ["city-desk"] = .74, ["city-counter"] = .9, ["city-cupboard"] = 1.1015,
        ["side-table"] = .5478, ["coffee-table"] = .46, ["nightstand"] = .586, ["dresser"] = .875,
        ["bookshelf"] = 1.8, ["desk-plain"] = .75, ["desk-good"] = .752, ["desk-fine"] = .7595,
    };
}
