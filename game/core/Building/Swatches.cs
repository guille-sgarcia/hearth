using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>
/// A finish a placed piece can wear: a wood tone, a fabric or a paint. The id is what the piece stores
/// (<see cref="FurniturePiece.Finish"/>), so it is saved with the house and drawn the same in play.
/// <c>Decor</c> is what the finish adds to the piece's decor value (a plain oak table adds nothing, a
/// walnut one a little).
/// </summary>
public sealed record Swatch(string Id, string Label, string Group, string Hex, double Decor);

/// <summary>The finishes on the build shelf. The first four (oak, walnut, cloth, paint) are the ones old saves hold.</summary>
public static class Swatches
{
    public const string WOOD = "wood";
    public const string FABRIC = "fabric";
    public const string PAINT = "paint";

    public static readonly IReadOnlyList<Swatch> ALL = new[]
    {
        new Swatch("oak", "Oak", WOOD, "#c4922a", 0),
        new Swatch("walnut", "Walnut", WOOD, "#6b4226", 0.5),
        new Swatch("cloth", "Sage cloth", FABRIC, "#6e8f86", 0.5),
        new Swatch("paint", "Cream paint", PAINT, "#efe6c9", 0),
        new Swatch("ash", "Pale ash", WOOD, "#dcc6a0", 0.25),
        new Swatch("cherry", "Cherry", WOOD, "#9a4a32", 0.5),
        new Swatch("ebony", "Ebony", WOOD, "#2e2420", 0.5),
        new Swatch("linen", "Linen", FABRIC, "#e6dccb", 0.25),
        new Swatch("rust", "Rust", FABRIC, "#b0552e", 0.5),
        new Swatch("navy", "Navy", FABRIC, "#2f3e5c", 0.5),
        new Swatch("mustard", "Mustard", FABRIC, "#c99a2e", 0.5),
        new Swatch("chalk", "Chalk white", PAINT, "#f4f2ee", 0),
        new Swatch("slate", "Slate", PAINT, "#5c6670", 0.25),
        new Swatch("berry", "Berry", PAINT, "#8a3d52", 0.5),
    };

    /// <summary>
    /// The id of "no finish": the piece as it was authored. It is never stored (the piece's finish key goes), so a
    /// piece put back is saved exactly as one never recoloured.
    /// </summary>
    public const string ORIGINAL = "original";

    static readonly Dictionary<string, Swatch> BY_ID = ALL.ToDictionary((s) => s.Id, StringComparer.Ordinal);

    public static bool Has(string? id) => id != null && BY_ID.ContainsKey(id);

    public static Swatch? Of(string? id) => id != null && BY_ID.TryGetValue(id, out var swatch) ? swatch : null;

    /// <summary>The swatches in the given groups ("wood", "fabric+wood"...), in shelf order.</summary>
    public static List<Swatch> InGroups(string? groups)
    {
        if (string.IsNullOrEmpty(groups)) return new List<Swatch>();
        var wanted = groups.Split('+');
        return ALL.Where((s) => wanted.Contains(s.Group)).ToList();
    }
}
