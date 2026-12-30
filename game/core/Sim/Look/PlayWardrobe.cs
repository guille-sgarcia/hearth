using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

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

    // Keep the colours together even when the catalogue chooses a different
    // garment for the occasion. Do not touch accessories, overrides or locks.
    public void Colour(OrderedMap<Pick> wear, string occasion)
    {
        var top = wear.Get("top") ?? wear.Get("full");
        if (top == null) return;
        bool sleep = occasion == "sleep";
        void Paint(Pick? pick, string channel, string colour)
        {
            if (pick != null && LookData.CATALOGUE.ById[pick.Id].Channels.Any(c => c.Id == channel))
                (pick.C ??= new())[channel] = colour;
        }
        Paint(top, "primary", sleep ? LookColour.Mix(Main, "#fff5df", 0.49) : Main);
        Paint(top, "accent", Contrast);
        Paint(wear.Get("full"), "under", Base);
        // The tan work trousers read as bare legs on short or close-fitting cuts.
        var bottom = wear.Get("bottom");
        bool shortOrFitted = bottom?.Id is "bottom.shorts" or "bottom.mini" or "bottom.leggings";
        Paint(bottom, "primary", shortOrFitted && Base is "#865436" or "#c1a37c" ? "#304964" : Base);
        Paint(wear.Get("shoes"), "primary", Leather);
        if (Print != "none" && occasion != "formal" && HasPrint(top))
            (top.V ??= new())["print"] = Print;
    }

    static bool HasPrint(Pick pick) => LookData.CATALOGUE.ById[pick.Id].Variants?.Any(v => v.Id == "print") == true;

    public const string Cold = "lane-cold";

    public static void Classic(Agent agent)
    {
        // Harbour ledger, baker, press, dye works, ferry, orchard, kiln, clinic, library.
        var (hair, day) = agent.Id switch
        {
            "mira" => ("waves", Collection[0]),
            "jonah" => ("sidepart", Collection[5]),
            "adele" => ("tie", Collection[1] with { Main = "#493852", Contrast = "#f5dbbf", Bottom = "skirt", Shoes = "flats" }),
            "ren" => ("crop", Collection[2] with { Main = "#b33d5a", Bottom = "jeans" }),
            "nia" => ("pony", Collection[9] with { Bottom = "trousers", Shoes = "boots", Leather = "#60382c" }),
            "soren" => ("buzz", Collection[8] with { Bottom = "jeans" }),
            "maren" => ("long", Collection[4] with { Main = "#9c4535", Base = "#423744" }),
            "tess" => ("curls", Collection[3]),
            "hugo" => ("bald", Collection[11]),
            _ => throw new ArgumentException("Not a classic resident", nameof(agent))
        };
        var look = agent.Look;
        look.Person.Hair = new Pick { Id = $"hair.{hair}" };
        var flat = new Appearance();
        day.Dress(flat);
        var everyday = look.Outfits["everyday"][0];
        everyday.Wear = LookMigrate.OutfitFromV1(flat, LookData.CATALOGUE, everyday.Id).Wear;
        foreach (string occasion in new[] { "formal", "party", "sleep", "active" })
            day.Colour(look.Outfits[occasion][0].Wear, occasion);
        if (everyday.Wear.Get("bottom") is { Id: "bottom.jeans" or "bottom.trousers" } leg)
            leg.V = new() { ["cut"] = agent.Id switch { "mira" or "ren" => "skinny", "maren" or "hugo" => "wide", _ => "straight" } };
        ForCold(look);
        LookApply.SetLook(agent, look);
    }

    static void ForCold(LookV2 look)
    {
        var days = look.Outfits["everyday"];
        if (days.Count >= LookSlots.MAX_OUTFITS || days.Any(o => o.Id == Cold)) return;
        var day = LookProject.WornLook(look, new Wearing { Occasion = "everyday", Outfit = days[0].Id }, LookData.CATALOGUE);
        day.TopStyle = day.TopStyle == "sweater" ? "cardigan" : "sweater";
        day.Top = LookColour.Mix(day.Top, "#28293d", 0.22);
        day.Print = "none";
        day.BottomStyle = "trousers";
        day.ShoeStyle = "boots";
        day.Shoes = "#56352b";
        var coat = LookMigrate.OutfitFromV1(day, LookData.CATALOGUE, Cold);
        coat.Name = "Cold days";
        days.Add(coat);
    }

    // Only at admission, never while refreshing a snapshot or repairing a save.
    public static void Arriving(IEnumerable<Agent> neighbours, LookV2 look, double years, Func<double> next)
    {
        var first = look.Outfits["everyday"][0];
        static string MainColour(LookV2 who) => LookProject.WornLook(who,
            new Wearing { Occasion = "everyday", Outfit = who.Outfits["everyday"][0].Id }, LookData.CATALOGUE).Top;
        var used = neighbours.Select(a => MainColour(a.Look)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var own = MainColour(look);
        if (used.Contains(own))
        {
            var available = Collection.Where(s => !used.Contains(s.Main)).ToArray();
            if (available.Length > 0) LookDefaults.OneOf(next, available).Colour(first.Wear, "everyday");
            else
            {
                // Beyond twelve, alternate a warmer and cooler version of the palette.
                var top = first.Wear.Get("top") ?? first.Wear["full"];
                var colour = Enumerable.Range(1, 20)
                    .Select(i => LookColour.Mix(own, i % 2 == 0 ? "#fff2db" : "#192136", 0.08 * ((i + 1) / 2)))
                    .FirstOrDefault(c => !used.Contains(c)) ?? own;
                (top.C ??= new())["primary"] = colour;
            }
        }
        if (years < 13 && first.Wear.Get("top") is { } school && HasPrint(school))
            (school.V ??= new())["print"] = LookDefaults.OneOf(next, new[] { "star", "heart", "stripes", "dots" });
        ForCold(look);
    }
}
