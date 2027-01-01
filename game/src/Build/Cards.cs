using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Catalog = Hearth.Core.Building.Catalog;

namespace Hearth.Build;

/// <summary>
/// One card on the build shelf: a catalogue entry (<see cref="ShelfEntry"/>) or one of build-mode.ts's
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

/// <summary>The shelf and its categories, as build-mode.ts lays them out.</summary>
public static class Cards
{
    public static readonly (string Id, string Label, string Glyph)[] Categories =
    {
        ("shell", "Shell", "⌂"),
        ("walls", "Walls", "▦"),
        ("openings", "Openings", "◫"),
        ("cover", "Cover", "⏶"),
        ("yard", "Yard", "✿"),
        ("lane", "Lane", "◠"),
        ("pieces", "Pieces", "▭"),
        ("furnish", "Furnish", "❦"),
    };

    /// <summary>The hands (tools that are not a shelf card) and the shelf cards two of them arm.</summary>
    public static readonly (string Id, string Label, string Glyph, string Keys)[] Hands =
    {
        ("move", "Move", "✥", "Drag a piece, a stair, a wall end or a door along its wall"),
        ("wall", "Draw wall", "╱", "Drag to draw a wall (15° steps; Shift draws free)"),
        ("room", "Draw room", "▢", "Drag a rectangle to close a room"),
        ("sample", "Sample", "⚲", "Pick up a finish from a floor, wall or piece"),
        ("finish", "Finish", "✎", "Paint the sampled finish"),
        ("clear", "Clear", "⌫", "Remove a piece, stair, opening, floor, roof or wall"),
        ("turn", "Turn", "↻", "Turn a piece or stair a quarter (R)"),
    };

    static List<Card>? _shelf;

    /// <summary>Every catalogue entry (props: the top-level stems under models/props, as the web build globs).</summary>
    public static List<Card> Shelf => _shelf ??= Catalog.BuildShelf(PropStems()).Select(Card.From).ToList();

    static IEnumerable<string> PropStems()
    {
        var dir = DirAccess.Open("res://models/props");
        if (dir == null) return Enumerable.Empty<string>();
        return dir.GetFiles().Where((f) => f.EndsWith(".glb")).Select((f) => f[..^4]).ToList();
    }

    public static readonly Card[] WallHeights =
    {
        new() { Id = "wall-low", Label = "Low", Tool = "wall-height", RunHeight = 1.1 },
        new() { Id = "wall-story", Label = "Story", Tool = "wall-height", RunHeight = 2.4 },
        new() { Id = "wall-tall", Label = "Tall", Tool = "wall-height", RunHeight = 2.7 },
        new() { Id = "wall-high", Label = "High", Tool = "wall-height", RunHeight = 3.6 },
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

    public static List<Card> In(string category)
    {
        List<Card> Pick(params string[] ids) => ids.Select((id) => Shelf.FirstOrDefault((c) => c.Id == id)).Where((c) => c != null).Select((c) => c!).ToList();
        return category switch
        {
            "shell" => Pick("wall", "slab", "foundation", "stairs", "copy").Concat(Floors).ToList(),
            "walls" => WallHeights.Concat(WallSkins).ToList(),
            "openings" => Shelf.Where(c => c.Tool is "door" or "window").ToList(),
            "cover" => Pick("roof").Concat(Roofs).ToList(),
            "yard" => Pick(Catalog.YARD_SHELF.ToArray()),
            "lane" => Pick("address"),
            "furnish" => HomeShelf.DECOR.Select((e) => e.Id).Concat(Catalog.FURNISH_SHELF.Where((e) => e.Catalog?.StartsWith("home/") != true).Select((e) => e.Id))
                .Select((id) => Shelf.First((c) => c.Id == id)).ToList(),
            // The home set in its three grades, then the kit's.
            _ => HomeShelf.GRADED.Select((e) => Shelf.First((c) => c.Id == e.Id)).Concat(Shelf.Where((c) => c.Kind != null && !Catalog.FURNISH_SHELF.Any((e) => e.Id == c.Id))).ToList(),
        };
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

    // ---- Flat chips (build-mode.ts wallChip / riseChip / floorChip) -----------------------------

    const int W = 256, H = 176;
    static readonly Color Paper = Godot.Color.FromHtml("#f3ecdf");
    static readonly Color Line = new(42 / 255f, 33 / 255f, 28 / 255f, 0.4f);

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
        Fill(image, 28, 18, 200, 140, Godot.Color.FromHtml(hex));
        switch (exterior)
        {
            case "clapboard":
                for (var y = 36; y < 150; y += 16) Fill(image, 28, y, 200, 2, Line);
                break;
            case "stone":
                Rect(image, 48, 36, 70, 48); Rect(image, 118, 36, 86, 48); Rect(image, 40, 84, 90, 52); Rect(image, 130, 84, 78, 52);
                break;
            case "timber":
                Rect(image, 48, 34, 160, 108);
                for (var i = 0; i <= 160; i++)
                {
                    var y = 34 + i * 108 / 160;
                    Fill(image, 48 + i, y, 2, 2, Line);
                    Fill(image, 208 - i, y, 2, 2, Line);
                }
                break;
            case "brick":
                for (var row = 0; row < 6; row++)
                {
                    var y = 28 + row * 20;
                    for (var x = row % 2 == 0 ? 28 : 48; x < 220; x += 40) Rect(image, x, y, 36, 16);
                }
                break;
        }
        return image;
    }

    static Image Blank()
    {
        var image = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
        image.Fill(Paper);
        return image;
    }

    static void Fill(Image image, int x, int y, int w, int h, Color color)
    {
        for (var yy = Mathf.Max(0, y); yy < Mathf.Min(H, y + h); yy++)
            for (var xx = Mathf.Max(0, x); xx < Mathf.Min(W, x + w); xx++)
                image.SetPixel(xx, yy, image.GetPixel(xx, yy).Blend(color));
    }

    static void Rect(Image image, int x, int y, int w, int h)
    {
        Fill(image, x, y, w, 2, Line);
        Fill(image, x, y + h - 2, w, 2, Line);
        Fill(image, x, y, 2, h, Line);
        Fill(image, x + w - 2, y, 2, h, Line);
    }

    static Image FloorChip()
    {
        var image = Blank();
        Fill(image, 28, 36, 200, 104, Godot.Color.FromHtml("#c4a574"));
        for (var x = 28; x <= 228; x += 25) Fill(image, x, 36, 2, 104, Line);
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
        var top = 156 - Mathf.RoundToInt(124 * portion);
        Fill(image, 78, top, 100, 156 - top, Godot.Color.FromHtml("#e4d0bc"));
        Rect(image, 78, top, 100, 156 - top);
        Fill(image, 48, 155, 160, 2, Line);
        return image;
    }
}
