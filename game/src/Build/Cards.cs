using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Catalog = Hearth.Core.Building.Catalog;

namespace Hearth.Build;

/// <summary>
/// One card on the build shelf: a catalogue entry (<see cref="ShelfEntry"/>) or one of build mode's
/// own cards (floor finishes, wall heights, wall skins and paints, roof forms, coverings and colours).
/// </summary>
public sealed record Card
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string Tool { get; init; } = "";
    public double Price { get; init; }
    public string? Kind { get; init; }
    public string? Catalog { get; init; }
    public Footprint? Footprint { get; init; }
    // Both the preview copy and the paid edit need the same material key.
    public string? Finish { get; init; }
    public string? PlacementFinish => Finish ?? (Kind == "prop" ? null : "oak");
    public string? Covering { get; init; }
    public string? Color { get; init; }
    public string? Form { get; init; }
    public double? RunHeight { get; init; }

    public static Card From(ShelfEntry entry) => new()
    {
        Id = entry.Id,
        Label = entry.Label,
        Tool = entry.Tool,
        Price = entry.Price,
        Kind = entry.Kind,
        Catalog = entry.Catalog,
        Footprint = entry.Footprint,
    };
}

/// <summary>One button in "The house" on the left of the build shelf.</summary>
public sealed record HousePart(string Id, string Label, string Icon, string PriceText, string? SubCategory);

/// <summary>The build shelf, its categories, house parts, chips and plain refusal lines (design section 12).</summary>
public static class Cards
{
    public static readonly (string Id, string Label, string Icon)[] Categories =
    {
        ("seats", "Seats", "armchair"),
        ("beds", "Beds", "bed"),
        ("kitchen", "Kitchen", "cooking-pot"),
        ("bath", "Bath", "bathtub"),
        ("study", "Study", "book"),
        ("fun", "Fun", "television"),
        ("storage", "Storage", "briefcase"),
        ("light", "Light", "lamp"),
        ("art", "Art", "palette"),
        ("plants", "Plants", "plant"),
        ("garden", "Garden", "tree"),
    };

    /// <summary>The ten house parts on the left of the shelf, two rows of five (design section 12).</summary>
    public static readonly HousePart[] HouseParts =
    {
        new("room", "Room", "rectangle-dashed", "from 8", "house-room"),
        new("wall", "Wall", "wall", "2 a metre", "house-wall"),
        new("door", "Door", "door", "8", "house-door"),
        new("window", "Window", "window", "6", "house-window"),
        new("stairs", "Stair", "stairs", "14", null),
        new("roof", "Roof", "roof", "3 a metre", "house-roof"),
        new("foundation", "Foundation", "foundation", "10", null),
        new("path", "Path", "garden-path", "3", null),
        new("fence", "Fence", "fence", "from 4", "house-fence"),
        new("paint", "Paint", "paint-roller", "free", "house-paint"),
    };

    /// <summary>The hands on the top-left tape, plus internal hand ids.</summary>
    public static readonly (string Id, string Label, string Icon, string Keys)[] Hands =
    {
        ("move", "Move", "arrows-out-cardinal", "Drag a piece, a stair, a wall end or a door along its wall"),
        ("turn", "Turn", "arrow-clockwise", "Turn a piece or stair a quarter (R)"),
        ("finish", "Finish", "paint-roller", "Paint the sampled finish"),
        ("sample", "Sample", "eyedropper", "Pick up a finish from a floor, wall or piece"),
        ("clear", "Clear", "eraser", "Remove a piece, stair, opening, floor, roof or wall"),
    };

    static List<Card>? _shelf;

    /// <summary>Every catalogue entry (props: the top-level stems under models/props).</summary>
    public static List<Card> Shelf => _shelf ??= Catalog.BuildShelf(PropStems()).Select(Card.From).ToList();

    static IEnumerable<string> PropStems()
    {
#if HEARTH_NO_ENGINE
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../models/props"));
        if (!System.IO.Directory.Exists(dir)) return Enumerable.Empty<string>();
        return System.IO.Directory.GetFiles(dir, "*.glb")
            .Select((f) => System.IO.Path.GetFileNameWithoutExtension(f))
            .ToList();
#else
        var dir = DirAccess.Open("res://models/props");
        if (dir == null) return Enumerable.Empty<string>();
        return dir.GetFiles().Where((f) => f.EndsWith(".glb")).Select((f) => f[..^4]).ToList();
#endif
    }

    public static readonly Card[] WallHeights =
    {
        new() { Id = "wall-low", Label = "Low · 1.1 m", Tool = "wall-height", RunHeight = 1.1 },
        new() { Id = "wall-story", Label = "Standard · 2.4 m", Tool = "wall-height", RunHeight = 2.4 },
        new() { Id = "wall-tall", Label = "Tall · 2.7 m", Tool = "wall-height", RunHeight = 2.7 },
        new() { Id = "wall-high", Label = "High · 3.6 m", Tool = "wall-height", RunHeight = 3.6 },
    };

    public static readonly Card[] WallSkins = WallMaterials.EXTERIOR_MATERIALS
        .Select((finish) => new Card { Id = $"exterior-{finish}", Label = WallMaterials.WALL_LABEL[finish], Tool = "exterior" })
        .Concat(WallMaterials.INTERIOR_PAINTS.Select((finish) => new Card { Id = $"interior-{finish}", Label = WallMaterials.WALL_LABEL[finish], Tool = "interior" }))
        .ToArray();

    public static readonly Card[] Roofs =
    {
        new() { Id = "roof-shingle", Label = "Shingle", Tool = "roof", Covering = "shingle" },
        new() { Id = "roof-tile", Label = "Tile", Tool = "roof", Covering = "tile" },
        new() { Id = "roof-slate", Label = "Slate", Tool = "roof", Color = "slate" },
        new() { Id = "roof-gable", Label = "Gable", Tool = "roof", Form = "gable" },
        new() { Id = "roof-shed", Label = "Shed", Tool = "roof", Form = "shed" },
        new() { Id = "roof-hip", Label = "Hip", Tool = "roof", Form = "hip" },
        new() { Id = "roof-flat", Label = "Flat", Tool = "roof", Form = "flat" },
        new() { Id = "roof-shingle-dark", Label = "Dark shingle", Tool = "roof", Color = "shingle-dark" },
        new() { Id = "roof-grout", Label = "Dark tile", Tool = "roof", Color = "grout" },
    };

    public static readonly Card[] Floors = Validate.FloorFinishes
        .Select(pair => new Card { Id = $"floor-{pair.Key}", Label = pair.Value, Tool = "floor" }).ToArray();

    public static Card? Find(string id) =>
        Shelf.FirstOrDefault((c) => c.Id == id) ?? Floors.FirstOrDefault((c) => c.Id == id) ?? WallHeights.FirstOrDefault((c) => c.Id == id)
        ?? WallSkins.FirstOrDefault((c) => c.Id == id) ?? Roofs.FirstOrDefault((c) => c.Id == id);

    /// <summary>Every searchable card (furniture, doors, windows, finishes, floors, walls, roofs and yard parts).</summary>
    public static IEnumerable<Card> AllSearchable()
    {
        var seen = new HashSet<string>();
        foreach (var c in Shelf.Concat(Floors).Concat(WallSkins).Concat(WallHeights).Concat(Roofs))
        {
            if (c.Tool is "erase") continue;
            if (seen.Add(c.Id)) yield return c;
        }
    }

    static readonly Dictionary<string, string[]> Featured = new()
    {
        ["seats"] = new[] { "loveseat", "armchair", "sofa-plain", "sofa-good", "sofa-fine", "chair-plain", "chair-good", "chair-fine", "city-lounge", "room-living-sofa", "seat", "city-bench" },
        ["beds"] = new[] { "bed-plain", "bed-good", "bed-fine", "room-bedroom-single-bed", "room-bedroom-double-bed", "cot", "room-bedroom-crib", "bed", "city-bed", "nightstand", "dresser", "wardrobe" },
        ["kitchen"] = new[] { "stove-plain", "stove-good", "stove-fine", "fridge-plain", "fridge-good", "fridge-fine", "table-plain", "table-good", "table-fine", "room-kitchen-counter", "room-kitchen-island", "room-kitchen-sink", "pantry", "city-larder" },
        ["bath"] = new[] { "bath-plain", "bath-good", "bath-fine", "sink-plain", "sink-good", "sink-fine", "toilet", "room-bathroom-shower-stall", "room-bathroom-soaking-tub", "room-bathroom-skirted-toilet", "room-bathroom-wall-hung-toilet", "room-bathroom-basin-vanity", "room-bathroom-pedestal-sink" },
        ["study"] = new[] { "desk-plain", "desk-good", "desk-fine", "bookshelf", "easel", "room-study-desk", "room-study-bookshelf", "room-study-computer", "room-study-printer" },
        ["fun"] = new[] { "tv-plain", "tv-good", "tv-fine", "radio", "record-player", "chess-table", "guitar", "telescope", "room-living-tv", "room-fitness-treadmill" },
        ["storage"] = new[] { "wardrobe", "dresser", "nightstand", "blanket-chest", "hamper", "room-bedroom-wardrobe", "room-bedroom-dresser", "room-storage-shelf" },
        ["light"] = new[] { "lamp-plain", "lamp-good", "lamp-fine", "floor-lamp", "arc-lamp", "room-bedroom-bedside-lamp", "room-decor-table-lamp", "room-dining-chandelier", "room-decor-wall-sconce" },
        ["art"] = new[] { "wall-art", "picture-tides", "picture-stones", "picture-garden", "framed-print", "rug", "rug-round", "rug-woven", "curtains", "clock-wall" },
        ["plants"] = new[] { "floor-plant", "house-plant", "plant-palm", "plant-snake", "planter", "vase-flowers", "vase-tall", "room-decor-table-plant", "room-decor-hanging-planter", "room-decor-window-box", "room-decor-watering-can" },
        ["garden"] = new[] { "garden-bench", "garden-seat", "swing-seat", "brick-grill", "grill", "mailbox", "plant", "path", "rail", "hedge", "wood-fence", "picket", "terrain", "address" },
    };

    /// <summary>Which of the 8 furniture categories a furniture card belongs to. Every piece with a Kind lands in one.</summary>
    public static string CategoryOf(Card card)
    {
        var id = card.Id;
        var cat = card.Catalog ?? "";
        var entry = card.Kind != null ? Catalog.EntryOf(card.Kind, card.Catalog) : null;
        var use = entry?.Use ?? "";

        // Garden / outdoor furniture
        if (id is "garden-bench" or "garden-seat" or "swing-seat" or "brick-grill" or "grill" or "mailbox") return "garden";

        // Plants & flowers
        if (use == "plant" || id.Contains("plant") || id.Contains("vase") || id == "planter" || id.Contains("watering-can") || id.Contains("window-box")) return "plants";

        // Light
        if (use == "lamp" || (entry?.Light ?? 0) > 0 && use != "desk" || id.Contains("lamp") || id.Contains("light") || id.Contains("chandelier") || id.Contains("pendant") || id.Contains("sconce") || id.Contains("candle") || id.Contains("tapers")) return "light";

        // Bath
        if (cat.StartsWith("bathroom/") || id is "toilet" or "bath-plain" or "bath-good" or "bath-fine" or "sink-plain" or "sink-good" or "sink-fine" or "sink"
            || use is "tub" or "shower" or "toilet" || (use == "sink" && !cat.StartsWith("kitchen/"))) return "bath";

        // Storage (wardrobes, dressers, chests, cabinets, shelves, hampers, storage bins)
        if (cat.StartsWith("storage/") || id is "nightstand" or "dresser" or "wardrobe" or "shoe-rack" or "coat-rack" or "hall-tree" or "credenza" or "sideboard"
            || id.Contains("wardrobe") || id.Contains("dresser") || id.Contains("chest") || id.Contains("hamper") || id.Contains("cabinet") || id.Contains("drawer") || id.Contains("shelf") && !id.Contains("book") || id.Contains("rack") || id.Contains("locker") || id.Contains("trunk") || id.Contains("basket")) return "storage";

        // Beds & sleeping
        if (use is "bed" or "cot" || card.Kind == "bed"
            || id.Contains("bed") && !id.Contains("bench") && !id.Contains("lamp") && !id.Contains("rug")
            || id.Contains("crib") || id.Contains("bunk") || id.Contains("vanity") && !id.Contains("stool") && !cat.StartsWith("bathroom/")) return "beds";

        // Seats
        if (use is "seat" or "lounge" or "bench" || card.Kind is "seat" or "sofa" or "bench"
            || id.Contains("chair") || id.Contains("sofa") || id.Contains("loveseat") || id.Contains("stool") || id.Contains("ottoman") || id.Contains("pouf") || id.Contains("bench")) return "seats";

        // Kitchen & dining
        if (cat.StartsWith("kitchen/") || cat.StartsWith("dining/") || card.Kind is "food_storage" or "counter" or "cupboard" or "table"
            || use is "counter" or "larder" or "table" || id is "fridge" or "range" or "wall-oven" or "dishwasher" or "microwave" or "hood" or "bin" or "jars" or "side-table" or "coffee-table") return "kitchen";

        // Study & craft (desks, computers, printers, bookshelves, easels, sewing/drafting)
        if (cat.StartsWith("study/") || cat.StartsWith("office/") || use is "desk" or "bookcase" or "easel" || card.Kind == "desk"
            || id.Contains("desk") || id.Contains("book") || id.Contains("computer") || id.Contains("laptop") || id.Contains("monitor") || id.Contains("printer")
            || id.Contains("typewriter") || id.Contains("easel") || id.Contains("drafting") || id.Contains("sewing") || id.Contains("globe") || id.Contains("file") || id.Contains("study")) return "study";

        // Fun, music & fitness (TVs, audio, instruments, games, exercise machines)
        if (cat.StartsWith("fitness/") || cat.StartsWith("music/") || cat.StartsWith("fun/") || use is "tv" or "music" or "game" or "exercise"
            || id.Contains("tv") || id.Contains("television") || id.Contains("radio") || id.Contains("record") || id.Contains("stereo") || id.Contains("speaker") || id.Contains("console") || id.Contains("arcade")
            || id.Contains("guitar") || id.Contains("piano") || id.Contains("violin") || id.Contains("drum") || id.Contains("chess") || id.Contains("dart") || id.Contains("pool-table") || id.Contains("telescope")
            || id.Contains("treadmill") || id.Contains("barbell") || id.Contains("dumbbell") || id.Contains("yoga") || id.Contains("bike") || id.Contains("weight") || id.Contains("punching") || id.Contains("toy")) return "fun";

        // Art, rugs, textiles & wall decor
        return "art";
    }

    static List<Card> OrderFeatured(string category, IEnumerable<Card> items)
    {
        var list = items.GroupBy((c) => c.Id).Select((g) => g.First()).ToList();
        if (!Featured.TryGetValue(category, out var order)) return list;
        var rank = new Dictionary<string, int>();
        for (var i = 0; i < order.Length; i++) rank[order[i]] = i;
        return list.OrderBy((c) => rank.TryGetValue(c.Id, out var r) ? r : 1000).ToList();
    }

    public static List<Card> In(string category)
    {
        List<Card> Pick(params string[] ids) => ids.Select((id) => Find(id)).Where((c) => c != null).Select((c) => c!).ToList();
        return category switch
        {
            // House part sub-shelves
            "house-room" => Pick("room", "slab", "copy").Concat(Floors).ToList(),
            "house-wall" => Pick("wall").Concat(WallHeights).Concat(WallSkins.Where((c) => c.Tool == "exterior")).ToList(),
            "house-door" => Shelf.Where((c) => c.Tool == "door").ToList(),
            "house-window" => Shelf.Where((c) => c.Tool == "window").ToList(),
            "house-roof" => Pick("roof").Concat(Roofs).ToList(),
            "house-fence" => Pick("rail", "hedge", "wood-fence", "picket"),
            "house-paint" => WallSkins.Where((c) => c.Tool == "interior").Concat(WallSkins.Where((c) => c.Tool == "exterior")).Concat(Floors).Concat(Pick("slab", "cloth")).ToList(),

            // The 11 furniture categories
            "seats" or "beds" or "kitchen" or "bath" or "study" or "fun" or "storage" or "light" or "art" or "plants" =>
                OrderFeatured(category, Shelf.Where((c) => c.Kind != null && CategoryOf(c) == category)),
            "garden" =>
                OrderFeatured("garden", Shelf.Where((c) => c.Kind != null && CategoryOf(c) == "garden").Concat(Pick("plant", "path", "rail", "hedge", "wood-fence", "picket", "terrain", "address"))),

            // Legacy category aliases (kept for scripted tools and tests)
            "shell" => Pick("wall", "slab", "foundation", "stairs", "copy").Concat(Floors).ToList(),
            "walls" => WallHeights.Concat(WallSkins).ToList(),
            "openings" => Shelf.Where((c) => c.Tool is "door" or "window").ToList(),
            "cover" => Pick("roof").Concat(Roofs).ToList(),
            "yard" => Pick(Catalog.YARD_SHELF.ToArray()),
            "lane" => Pick("address"),
            "furnish" => HomeShelf.DECOR.Select((e) => e.Id).Concat(Catalog.FURNISH_SHELF.Where((e) => e.Catalog?.StartsWith("home/") != true).Select((e) => e.Id))
                .Select((id) => Shelf.First((c) => c.Id == id)).ToList(),
            "pieces" => HomeShelf.GRADED.Select((e) => Shelf.First((c) => c.Id == e.Id)).Concat(Shelf.Where((c) => c.Kind != null && !Catalog.FURNISH_SHELF.Any((e) => e.Id == c.Id))).ToList(),
            _ => OrderFeatured("seats", Shelf.Where((c) => c.Kind != null && CategoryOf(c) == "seats")),
        };
    }

    /// <summary>
    /// Maps a core validator issue into plain player-facing words (design section 12), resolving any piece id into its name.
    /// </summary>
    public static string PlainReason(BuildingIssue issue, HouseholdModel model, string? newPieceId = null)
    {
        string? OtherPiece()
        {
            var msg = issue.Message ?? "";
            // Extract the other piece id mentioned after "overlaps ", "through ", "to ", or builtin-...
            foreach (var p in model.Furniture)
            {
                if (p.Id == newPieceId) continue;
                if (msg.Contains(p.Id, StringComparison.OrdinalIgnoreCase))
                    return (Builtins.ById(p.Builtin)?.Label ?? Catalog.EntryOf(p)?.Label ?? p.Kind).ToLowerInvariant();
            }
            var builtin = Regex.Match(msg, @"builtin-([a-z0-9-]+)");
            if (builtin.Success && Builtins.ById(builtin.Groups[1].Value) is { } def) return def.Label.ToLowerInvariant();
            if (model.Stairs.Any((s) => msg.Contains(s.Id, StringComparison.OrdinalIgnoreCase))) return "stair";
            return null;
        }
        return issue.Code switch
        {
            "furniture-overlap" => OtherPiece() is { } p ? $"The {p} is in the way. Move it, or try another spot." : "Something else is in the way. Move it, or try another spot.",
            "furniture-outside" => "It has to stand inside one room.",
            "furniture-blocks-door" => "It would block the door. Leave the way clear.",
            "furniture-blocks-use" => OtherPiece() is { } u ? $"It would block the way to the {u}. Leave a path clear." : "It would block the way to something nearby.",
            "furniture-walls-off" => "It would wall off part of the house.",
            "wall-crosses" or "wall-overlaps" => "A wall already runs here.",
            "wall-blocked" => OtherPiece() is { } w ? $"The {w} is in the way of this wall." : "Something is in the way of this wall.",
            "wall-too-short" or "wall-too-long" or "wall-short" or "wall-long" => "Walls can be 0.35 to 40 m long.",
            "opening-fit" or "opening-overlap" or "opening-wall" or "opening-bounds" => "There is no room for it on this wall.",
            "floor-support" when (issue.Message ?? "").Contains("holding") => "The floor above stands on this one. Take that out first.",
            "floor-support" or "stair-floor" => "It needs a floor under it.",
            "floor-stair" => "A stair stands on this floor. Take the stair out first.",
            "floor-size" => "A floor has to be 1.2 to 40 m each way.",
            "roof-size" => "A roof has to be 1.2 to 30 m long and 2 to 16 m deep.",
            "floor-overlap" => "A floor already covers that spot.",
            "stair-overlap" => "Something is in the way of the stair.",
            "roof-wall" => "This story needs walls under the roof.",
            "story" => "The third story is the top. Place the stair on the floor below.",
            "lot" => "Stay within your own lot.",
            "lane-shared" => "Keep the shared lane clear.",
            "purse" => "The purse cannot cover that.",
            "roof" => "This story has no roof.",
            "copy" => "This room is not closed all round, so it can't be copied.",
            "duplicate-id" => "That is there already.",
            "fence" or "hedge" or "rail" or "path" or "terrain" or "join" => Own(Regex.Replace(issue.Message ?? "", @"^\S*[-_]\S*\d\S* ", "It ")) ?? "It can't go here.",
            _ => Own(issue.Message) ?? Own(Regex.Replace(issue.Message ?? "", @"^\S*[-_]\S*\d\S* (?=(is|has|needs|must|does|cannot|overlaps|stands)\b)", "It ")) ?? (issue.Code == "not-found" ? "That is not there any more." : "It can't go here."),
        };

        // The building's own words, where they are words: none with the name of a part in them ("wall-3").
        static string? Own(string? said) =>
            string.IsNullOrWhiteSpace(said) || Regex.IsMatch(said, @"\w[-_]\w|[A-Za-z]\d") ? null : said.TrimEnd().TrimEnd('.') + ".";
    }

    /// <summary>One plain player-facing sentence for the first validator issue (used by preview, commit and drag alike).</summary>
    public static string PlainReasons(IEnumerable<BuildingIssue>? issues, HouseholdModel model, string? newPieceId = null)
    {
        var first = issues?.FirstOrDefault();
        return first != null ? PlainReason(first, model, newPieceId) : "It can't go here.";
    }

    public static readonly Dictionary<string, string> FinishColor = new()
    {
        ["oak"] = "#c4922a",
        ["tile"] = "#d7ddd8",
        ["painted"] = "#efe6c9",
        ["brick"] = "#a85e4a",
        ["clapboard"] = WallMaterials.EXTERIOR_COLOR["clapboard"],
        ["stone"] = WallMaterials.EXTERIOR_COLOR["stone"],
        ["timber"] = WallMaterials.EXTERIOR_COLOR["timber"],
        ["plaster"] = WallMaterials.INTERIOR_COLOR["plaster"],
        ["limewash"] = WallMaterials.INTERIOR_COLOR["limewash"],
        ["paper"] = WallMaterials.INTERIOR_COLOR["paper"],
        ["board"] = WallMaterials.INTERIOR_COLOR["board"],
        ["clay"] = WallMaterials.INTERIOR_COLOR["clay"],
        ["sage"] = WallMaterials.INTERIOR_COLOR["sage"],
        ["milk"] = WallMaterials.INTERIOR_COLOR["milk"],
        ["soot"] = WallMaterials.INTERIOR_COLOR["soot"],
        ["ochre"] = WallMaterials.INTERIOR_COLOR["ochre"],
        ["walnut"] = "#6b4226",
        ["cloth"] = "#6e8f86",
        ["paint"] = "#efe6c9",
    };

    public static string? NamedExterior(string id) =>
        id.StartsWith("exterior-") ? WallMaterials.EXTERIOR_MATERIALS.FirstOrDefault((f) => f == id["exterior-".Length..]) : null;

    public static string? NamedInterior(string id) =>
        id.StartsWith("interior-") ? WallMaterials.INTERIOR_PAINTS.FirstOrDefault((f) => f == id["interior-".Length..]) : null;

    // ---- Flat chips for finishes, heights and slabs (on transparent ground for paper/furniture_ground)

    const int W = 256, H = 232;
    static readonly Color Line = new(42 / 255f, 33 / 255f, 28 / 255f, 0.45f);
    static readonly Color Rim = new(1f, 0.96f, 0.88f, 0.65f);

    /// <summary>A flat picture for a card that has no kit mesh (a wall height, skin or paint, the slab), or null.</summary>
    public static Image? Chip(string id)
    {
        if (id == "slab") return FloorChip();
        if (id == "terrain") return GroundChip();
        var rise = id switch { "wall-low" => 0.42f, "wall-story" => 0.66f, "wall-tall" => 0.78f, "wall-high" => 0.92f, _ => 0f };
        if (rise > 0) return RiseChip(rise);
        var exterior = NamedExterior(id);
        var interior = NamedInterior(id);
        var hex = exterior != null ? WallMaterials.EXTERIOR_COLOR[exterior] : interior != null ? WallMaterials.INTERIOR_COLOR[interior] : null;
        if (hex == null) return null;
        var image = Blank();
        Fill(image, 28, 34, 200, 164, Godot.Color.FromHtml(hex));
        switch (exterior)
        {
            case "clapboard":
                for (var y = 52; y < 192; y += 18) Fill(image, 28, y, 200, 2, Line);
                break;
            case "stone":
                Rect(image, 48, 52, 70, 52); Rect(image, 118, 52, 86, 52); Rect(image, 40, 104, 90, 56); Rect(image, 130, 104, 78, 56);
                break;
            case "timber":
                Rect(image, 48, 50, 160, 128);
                for (var i = 0; i <= 160; i++)
                {
                    var y = 50 + i * 128 / 160;
                    Fill(image, 48 + i, y, 2, 2, Line);
                    Fill(image, 208 - i, y, 2, 2, Line);
                }
                break;
            case "brick":
                for (var row = 0; row < 7; row++)
                {
                    var y = 44 + row * 22;
                    for (var x = row % 2 == 0 ? 28 : 48; x < 220; x += 40) Rect(image, x, y, 36, 18);
                }
                break;
        }
        Border(image, 28, 34, 200, 164, Rim);
        return image;
    }

    static Image Blank()
    {
        var image = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
        image.Fill(new Color(0, 0, 0, 0));
        return image;
    }

    static void Fill(Image image, int x, int y, int w, int h, Color color)
    {
        for (var yy = Mathf.Max(0, y); yy < Mathf.Min(H, y + h); yy++)
            for (var xx = Mathf.Max(0, x); xx < Mathf.Min(W, x + w); xx++)
                image.SetPixel(xx, yy, color.A >= 0.99f ? color : image.GetPixel(xx, yy).Blend(color));
    }

    static void Border(Image image, int x, int y, int w, int h, Color color)
    {
        Fill(image, x, y, w, 2, color);
        Fill(image, x, y + h - 2, w, 2, color);
        Fill(image, x, y, 2, h, color);
        Fill(image, x + w - 2, y, 2, h, color);
    }

    static void Rect(Image image, int x, int y, int w, int h) => Border(image, x, y, w, h, Line);

    static Image FloorChip()
    {
        var image = Blank();
        Fill(image, 28, 52, 200, 128, Godot.Color.FromHtml("#c4a574"));
        for (var x = 28; x <= 228; x += 25) Fill(image, x, 52, 2, 128, Line);
        Border(image, 28, 52, 200, 128, Rim);
        return image;
    }

    /// <summary>Ground cut through: a hill, and a dip beside it.</summary>
    static Image GroundChip()
    {
        var image = Blank();
        for (var x = 28; x < 228; x++)
        {
            var along = (x - 28) / 200f;
            var top = 92 - Mathf.RoundToInt(34 * Mathf.Sin(along * Mathf.Tau) * (along < .5f ? 1.3f : .8f));
            Fill(image, x, top, 1, 148 - top, Godot.Color.FromHtml("#9c7b55"));
            Fill(image, x, top, 1, 12, Godot.Color.FromHtml("#7fa650"));
        }
        return image;
    }

    static Image RiseChip(float portion)
    {
        var image = Blank();
        var top = 200 - Mathf.RoundToInt(160 * portion);
        Fill(image, 76, top, 104, 200 - top, Godot.Color.FromHtml("#e4d0bc"));
        Rect(image, 76, top, 104, 200 - top);
        Fill(image, 44, 198, 168, 3, Rim);
        return image;
    }
}
