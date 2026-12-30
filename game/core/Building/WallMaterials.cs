using System.Collections.Generic;

namespace Hearth.Core.Building;

/// <summary>wall-materials.ts</summary>
public static class WallMaterials
{
    /// <summary>Street-facing skins already in the wall kit.</summary>
    public static readonly IReadOnlyList<string> EXTERIOR_MATERIALS = new[] { "clapboard", "stone", "timber", "brick" };

    /// <summary>Inside faces. The first four are the older finishes. The rest are paint.</summary>
    public static readonly IReadOnlyList<string> INTERIOR_PAINTS = new[]
    {
        "plaster", "limewash", "paper", "board", "clay", "sage", "milk", "soot", "ochre",
        "ink", "rose", "mist", "forest", "linen", "plum", "peach", "stripe", "reed", "delft", "panel",
    };

    public static readonly IReadOnlyDictionary<string, string> EXTERIOR_COLOR = new Dictionary<string, string>
    {
        ["clapboard"] = "#e4d0bc",
        ["stone"] = "#b7b2a8",
        ["timber"] = "#6b4226",
        ["brick"] = "#a85e4a",
    };

    public static readonly IReadOnlyDictionary<string, string> INTERIOR_COLOR = new Dictionary<string, string>
    {
        ["plaster"] = "#efe6d8",
        ["limewash"] = "#f7f3e6",
        ["paper"] = "#d9c7b0",
        ["board"] = "#c4a574",
        ["clay"] = "#c4785a",
        ["sage"] = "#8fa58a",
        ["milk"] = "#f4f1ea",
        ["soot"] = "#4a463f",
        ["ochre"] = "#d4a24a",
        ["ink"] = "#34435a",
        ["rose"] = "#cd8986",
        ["mist"] = "#a8c4c8",
        ["forest"] = "#3a6659",
        ["linen"] = "#e9d0ad",
        ["plum"] = "#72546a",
        ["peach"] = "#e9ac85",
        ["stripe"] = "#e5bcb4",
        ["reed"] = "#8caa96",
        ["delft"] = "#9cb8cc",
        ["panel"] = "#78849b",
    };

    public static readonly IReadOnlyDictionary<string, string> WALL_LABEL = new Dictionary<string, string>
    {
        ["clapboard"] = "Clapboard",
        ["stone"] = "Stone",
        ["timber"] = "Timber",
        ["brick"] = "Brick",
        ["plaster"] = "Plaster",
        ["limewash"] = "Limewash",
        ["paper"] = "Paper",
        ["board"] = "Board",
        ["clay"] = "Clay",
        ["sage"] = "Sage",
        ["milk"] = "Milk",
        ["soot"] = "Soot",
        ["ochre"] = "Ochre",
        ["ink"] = "Ink",
        ["rose"] = "Rose",
        ["mist"] = "Mist",
        ["forest"] = "Forest",
        ["linen"] = "Linen",
        ["plum"] = "Plum",
        ["peach"] = "Peach",
        ["stripe"] = "Stripe",
        ["reed"] = "Reed",
        ["delft"] = "Delft",
        ["panel"] = "Panel",
    };
}
