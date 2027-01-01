using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>Everyday outfits made of ordinary catalogue pieces. In particular, a preset
/// changes neither the wearer's face nor hair, and every colour remains editable.</summary>
public sealed record PlayWardrobe(string Name, string Top, string Main, string Contrast, string Bottom, string Base, string Shoes, string Leather, string Night, string Print = "none")
{
    public static readonly PlayWardrobe[] Collection =
    [
        new("Marigold", "cardigan", "#cd762d", "#fff0d5", "jeans", "#304964", "boots", "#763d2d", "#5b7fa8"),
        new("Harbour", "collar", "#275964", "#b6d8cf", "trousers", "#c1a37c", "sneakers", "#efe5d4", "#7466a8"),
        new("Crabapple", "hoodie", "#bd3e48", "#ffdf9c", "shorts", "#33415c", "sneakers", "#fff3d4", "#4f8fa0", "star"),
        new("Juniper", "dress", "#237d6c", "#fbd995", "leggings", "#21344a", "flats", "#8c473a", "#6a86b8", "dots"),
        new("Mulberry", "sweater", "#7c3f62", "#ffd38a", "trousers", "#39415a", "boots", "#4d3333", "#3d7f86"),
        new("Sailcloth", "tee", "#f7e8c8", "#31578c", "jeans", "#436179", "sneakers", "#b24232", "#4a8f8a", "stripes"),
        new("Periwinkle", "croptop", "#7678b0", "#fff0dd", "skirt", "#353351", "boots", "#763d30", "#5a6fae"),
        new("Canyon", "tank", "#d86143", "#fce5a9", "shorts", "#305654", "sneakers", "#f2dfc1", "#2f6f8f"),
        new("Birch", "cardigan", "#374d48", "#f1b462", "trousers", "#865436", "boots", "#392d30", "#7466a8"),
        new("Kingfisher", "hoodie", "#387ca0", "#b8ded5", "leggings", "#35344d", "sneakers", "#eee0c5", "#6a86b8"),
        new("Poppy", "tee", "#9f2933", "#ffdb95", "mini", "#38384e", "flats", "#513739", "#5a6fae", "heart"),
        new("Oat milk", "sweater", "#e9cda4", "#774e42", "jeans", "#3c5262", "boots", "#693f31", "#4f8fa0"),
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
        // (Night clothes are one cool colour from neck to ankle, far from every skin: the day's colours made paler were skin themselves.)
        Paint(top, "primary", sleep ? Night : Main);
        Paint(top, "accent", Contrast);
        Paint(wear.Get("full"), "under", sleep ? Night : Base);
        // The tan work trousers read as bare legs on short or close-fitting cuts.
        var bottom = wear.Get("bottom");
        bool shortOrFitted = bottom?.Id is "bottom.shorts" or "bottom.mini" or "bottom.leggings";
        Paint(bottom, "primary", sleep ? Night : shortOrFitted && Base is "#865436" or "#c1a37c" ? "#304964" : Base);
        Paint(wear.Get("shoes"), "primary", Leather);
        if (Print != "none" && occasion != "formal" && HasPrint(top))
            (top.V ??= new())["print"] = Print;
    }

    /// <summary>What the game itself used to paint night clothes with: the day's colour, halfway to cream. No swatch of the catalogue is one of these.</summary>
    static readonly Dictionary<string, string> Faded = Collection.Select(s => (s.Main, s.Night))
        .Concat([("#493852", "#7466a8"), ("#b33d5a", "#4f8fa0"), ("#9c4535", "#3d7f86")])
        .ToDictionary(c => LookColour.Mix(c.Item1, "#fff5df", 0.49), c => c.Item2, StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> OldLegs = new(Collection.Select(s => s.Base).Append("#423744"), StringComparer.OrdinalIgnoreCase);

    /// <summary>Night clothes from before they had a colour of their own get it. What the player picked stays as it is.</summary>
    public static void RefreshNight(LookV2 look)
    {
        foreach (var outfit in look.Outfits.Get("sleep") ?? [])
        {
            var top = outfit.Wear.Get("top") ?? outfit.Wear.Get("full");
            if (top?.C?.Get("primary") is not { } was || !Faded.TryGetValue(was, out var night)) continue;
            top.C["primary"] = night;
            if (top.C.Get("under") is { } under && OldLegs.Contains(under)) top.C["under"] = night;
            if (outfit.Wear.Get("bottom")?.C is { } legs && legs.Get("primary") is { } leg && OldLegs.Contains(leg)) legs["primary"] = night;
        }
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

    // The V1 conversion has no cut axis. Carry the fit across when the
    // replacement garment supports it.
    static void KeepCut(OrderedMap<Pick> original, OrderedMap<Pick> replacement)
    {
        if (replacement.Get("bottom") is not { Id: "bottom.jeans" or "bottom.trousers" } leg) return;
        var cut = original.Get("bottom")?.V?.Get("cut");
        (leg.V ??= new())["cut"] = cut is "skinny" or "wide" ? cut : "straight";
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
        KeepCut(days[0].Wear, coat.Wear);
        coat.Name = "Cold days";
        days.Add(coat);
    }

    // Only at admission, never while refreshing a snapshot or repairing a save.
    public static void Arriving(IEnumerable<Agent> neighbours, LookV2 look, double years, Func<double> next)
    {
        var first = look.Outfits["everyday"][0];
        if (first.Wear.Get("top") == null && first.Wear.Get("full") == null)
            first.Wear = LookMigrate.FallbackOutfit(look.Person, "everyday", LookData.CATALOGUE, next, first.Id).Wear;

        static Appearance Day(LookV2 who, double age) => YoungLook.Apply(LookProject.WornLook(who,
            new Wearing { Occasion = "everyday", Outfit = who.Outfits["everyday"][0].Id }, LookData.CATALOGUE), age);
        var lane = neighbours.Select(a => Day(a.Look, Aging.YearsOf(a))).ToList();
        var used = lane.Select(a => a.Top).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var outfit = Day(look, years);
        if (first.Hair == null && lane.Any(a => a.Hair == outfit.Hair))
        {
            var styles = LookDefaults.Candidates(LookData.CATALOGUE, "hair", true)
                .Where(h => (years >= 18 || h.Id != "hair.bald") && !lane.Any(a => h.Id == "hair." + a.Hair)).ToList();
            var style = LookDefaults.Weighted(next, styles, h => LookDefaults.LeanWeight(h, look.Person.WearPref));
            if (style != null) look.Person.Hair = new Pick { Id = style.Id };
        }
        // A recoloured uniform still reads as a pair. Keep accessories, but
        // choose another silhouette before resolving palette collisions.
        if (lane.Any(a => a.TopStyle == outfit.TopStyle && a.BottomStyle == outfit.BottomStyle))
        {
            var options = Collection.Where(s => years >= 18 || s.Top is not ("tank" or "croptop") && s.Bottom != "mini")
                .Where(s => look.Person.WearPref != "masculine" || s.Top != "dress" && s.Bottom is not ("mini" or "skirt"))
                .ToList();
            int Clashes(PlayWardrobe set) => lane.Sum(a =>
                a.TopStyle != set.Top ? 0 : 1 + (a.BottomStyle == set.Bottom ? 4 : 0) +
                (a.Print == set.Print ? 1 : 0) + (a.ShoeStyle == set.Shoes ? 1 : 0));
            var fewest = options.Min(Clashes);
            var set = LookDefaults.OneOf(next, options.Where(s => Clashes(s) == fewest).ToArray());
            set.Dress(outfit);
            var replacement = LookMigrate.OutfitFromV1(outfit, LookData.CATALOGUE, first.Id).Wear;
            KeepCut(first.Wear, replacement);
            first.Wear = replacement;
        }
        var own = outfit.Top;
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
