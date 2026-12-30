using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Building;

/// <summary>Sizes are in metres. Panel is the fraction below the glass on a door.</summary>
public sealed record OpeningDesign(string Kind, string Style, string Label, double Width, double Height, double Sill,
    string Color, int Columns, int Rows, float Panel = 0)
{
    public string Id => Style is "glazed" or "sash" ? Kind : $"{Kind}-{Style}";
    public Opening Make(string id, string wall, double center) => new()
    {
        Id = id, WallId = wall, Kind = Kind, Style = Style, Along = System.Math.Max(0.2, center - Width / 2),
        Width = Width, Height = Height, Sill = Sill, Paid = Cost.OpeningPrice(Kind),
    };
}

public static class Joinery
{
    public static readonly IReadOnlyList<OpeningDesign> All = new OpeningDesign[]
    {
        new("door", "glazed", "Glazed", .9, 2.05, 0, "#7e5941", 2, 2),
        new("door", "plank", "Plank", 1, 2.05, 0, "#865a40", 4, 1),
        new("door", "harbour", "Harbour", 1, 2.15, 0, "#31586a", 3, 2, .58f),
        new("door", "orchard", "Orchard", 1.1, 2.15, 0, "#426350", 2, 3, .36f),
        new("door", "cottage", "Cottage", .95, 2, 0, "#a64d3b", 1, 1, .64f),
        new("door", "studio", "Studio", 1.2, 2.2, 0, "#303b43", 3, 5, .08f),
        new("door", "library", "Library", 1, 2.1, 0, "#6c4234", 2, 3, 1),
        new("door", "sunroom", "Sunroom", 1.25, 2.2, 0, "#efe3c9", 2, 4, .1f),
        new("door", "mustard", "Mustard", .95, 2.05, 0, "#c18b37", 3, 1, .76f),
        new("door", "linen", "Linen", .9, 2, 0, "#e5d5c0", 1, 2, 1),
        new("door", "cedar", "Cedar", 1, 2.1, 0, "#965133", 1, 4, .24f),
        new("door", "slate", "Slate", 1.15, 2.18, 0, "#414d57", 4, 1, 1),
        new("window", "sash", "Sash", .8, 1, .9, "#f2eadb", 2, 3),
        new("window", "casement", "Casement", 1.2, 1.2, .85, "#f2eadb", 2, 1),
        new("window", "picture", "Picture", 2.3, 1.5, .6, "#a56337", 1, 1),
        new("window", "ribbon", "Ribbon", 2.6, .55, 1.55, "#454b52", 4, 1),
        new("window", "attic", "Attic", .65, .65, 1.35, "#8b5636", 2, 2),
        new("window", "garden", "Garden", 1.65, 1.5, .55, "#e8daba", 3, 3),
        new("window", "factory", "Factory", 2.4, 1.65, .55, "#313a40", 5, 4),
        new("window", "lake", "Lake", 1.6, .85, 1, "#336a72", 2, 2),
        new("window", "tower", "Tower", .65, 1.7, .45, "#44434c", 1, 4),
        new("window", "kitchen", "Kitchen", 1.8, .9, 1.15, "#c59c68", 3, 1),
        new("window", "pantry", "Pantry", .75, .85, 1.2, "#5b745c", 1, 2),
        new("window", "mill", "Mill", 1.35, 1.5, .6, "#8c4035", 2, 4),
        new("window", "gallery", "Gallery", 3, 1.6, .55, "#3a4e56", 3, 1),
        new("window", "porch", "Porch", 1.1, 1.35, .8, "#e7e2ce", 3, 4),
        new("window", "lookout", "Lookout", 1.1, .5, 1.6, "#b78047", 1, 1),
        new("window", "hearth", "Hearth", 1.8, 1.4, .75, "#734834", 4, 2),
    };

    public static OpeningDesign Card(string id) => All.First(d => d.Id == id);
    public static OpeningDesign? Find(string kind, string? style) => All.FirstOrDefault(d => d.Kind == kind && d.Style == style);
}
