using System.Collections.Generic;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.People;

/// <summary>Everyday outfits made of ordinary catalogue pieces. In particular, a preset
/// changes neither the wearer's face nor hair, and every colour remains editable.</summary>
public sealed record PlayWardrobe(string Name, string Top, string Main, string Contrast, string Bottom, string Base, string Shoes, string Leather, string Print = "none")
{
    public static readonly PlayWardrobe[] Collection =
    [
        new("Marigold", "cardigan", "#cd762d", "#fff0d5", "jeans", "#304964", "boots", "#763d2d"),
        new("Harbour", "collar", "#275964", "#b6d8cf", "trousers", "#c1a37c", "sneakers", "#efe5d4"),
        new("Crabapple", "hoodie", "#bd3e48", "#ffdf9c", "shorts", "#33415c", "sneakers", "#fff3d4", "star"),
        new("Juniper", "dress", "#237d6c", "#fbd995", "leggings", "#21344a", "flats", "#8c473a", "dots"),
        new("Mulberry", "sweater", "#7c3f62", "#ffd38a", "trousers", "#39415a", "boots", "#4d3333"),
        new("Sailcloth", "tee", "#f7e8c8", "#31578c", "jeans", "#436179", "sneakers", "#b24232", "stripes"),
        new("Periwinkle", "croptop", "#7678b0", "#fff0dd", "skirt", "#353351", "boots", "#763d30"),
        new("Canyon", "tank", "#d86143", "#fce5a9", "shorts", "#305654", "sneakers", "#f2dfc1"),
        new("Birch", "cardigan", "#374d48", "#f1b462", "trousers", "#865436", "boots", "#392d30"),
        new("Kingfisher", "hoodie", "#387ca0", "#b8ded5", "leggings", "#35344d", "sneakers", "#eee0c5"),
        new("Poppy", "tee", "#9f2933", "#ffdb95", "mini", "#38384e", "flats", "#513739", "heart"),
        new("Oat milk", "sweater", "#e9cda4", "#774e42", "jeans", "#3c5262", "boots", "#693f31"),
    ];

    public void Dress(Appearance a)
    {
        (a.TopStyle, a.Top, a.TopAccent) = (Top, Main, Contrast);
        a.Print = Print;
        (a.BottomStyle, a.Bottom, a.ShoeStyle, a.Shoes) = (Bottom, Base, Shoes, Leather);
    }

    public static IEnumerable<StyledLook> Presets(Catalogue catalog)
    {
        foreach (var set in Collection)
        {
            var a = new Appearance();
            set.Dress(a);
            var outfit = LookMigrate.OutfitFromV1(a, catalog, "everyday");
            yield return new StyledLook
            {
                Id = "lane." + set.Name.ToLowerInvariant().Replace(' ', '-'), Label = set.Name,
                Outfits = new() { ["everyday"] = OutfitPart.Of(outfit) }
            };
        }
    }
}
