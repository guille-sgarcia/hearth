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
    };
}
