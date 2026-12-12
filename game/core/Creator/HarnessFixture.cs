using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>
/// harness-fixture.ts: a small stand-in catalogue and preset set for the creator UI's own tests
/// and preview. Development only: the game uses LookData.CATALOGUE. Every label here is our own wording.
/// </summary>
public static class HarnessFixture
{
    sealed class Opt
    {
        public string Status = "live";
        public string[]? Occasions;
        public string[] Moods = { "casual" };
        public string Lean = "any";
        public double Formality = 1;
        public string[]? Facets;
        public Channel[] Channels = Array.Empty<Channel>();
        public VariantAxis[]? Variants;
        public string[]? Clears;
        public bool None;
        public IconSpec? Icon;
    }

    static Wear W(params (string Key, object Value)[] kv)
    {
        var w = new Wear();
        foreach (var (k, v) in kv) w.Add(new KeyValuePair<string, object>(k, v));
        return w;
    }

    static CatalogueItem Item(string id, string slot, string label, Wear wear, Opt? o = null)
    {
        o ??= new Opt();
        return new CatalogueItem
        {
            Id = id, Slot = slot, Label = label, Status = o.Status, Occasions = o.Occasions?.ToList(), Moods = o.Moods.ToList(), Lean = o.Lean,
            Formality = o.Formality, Wear = wear, Channels = o.Channels.ToList(), Icon = o.Icon ?? new IconSpec { Kind = "glyph", Glyph = slot },
            Facets = o.Facets?.ToList(), Variants = o.Variants?.ToList(), Clears = o.Clears?.ToList(), None = o.None,
        };
    }

    static Channel Main(string key, string def, string sw = "cloth") => new() { Id = "primary", Key = key, Label = "Main", SwatchSet = sw, Default = def };
    static Channel Trim(string def) => new() { Id = "accent", Key = "topAccent", Label = "Trim", SwatchSet = "cloth", Default = def };
    static Channel Metal(string key, string def = "#d4b26a") => new() { Id = "metal", Key = key, Label = "Metal", SwatchSet = "metal", Default = def };
    static Channel Ch(string id, string key, string label, string sw, string def) => new() { Id = id, Key = key, Label = label, SwatchSet = sw, Default = def };

    static VariantOption Option(string id, string label, Wear wear, string? status = null) => new() { Id = id, Label = label, Wear = wear, Status = status };

    static VariantAxis Print() => new()
    {
        Id = "print", Label = "Print", Default = "none", Options = new()
        {
            Option("none", "Plain", W(("print", "none"))), Option("stripes", "Stripes", W(("print", "stripes"))),
            Option("dots", "Dots", W(("print", "dots"))), Option("star", "Star", W(("print", "star"))),
        },
    };

    static VariantAxis Sleeve() => new()
    {
        Id = "sleeve", Label = "Sleeves", Default = "std", Options = new() { Option("std", "Short", W()), Option("long", "Long", W(("topSleeve", "long")), "planned") },
    };

    static IconSpec Garment(string shape, double? sleeve = null) => new() { Kind = "garment", Shape = shape, Sleeve = sleeve };
    static IconSpec Glyph(string glyph) => new() { Kind = "glyph", Glyph = glyph };

    static readonly string[] EVERY = { "everyday", "formal", "active", "sleep", "party", "swim" };

    static List<CatalogueItem> Items()
    {
        var items = new List<CatalogueItem>
        {
            // tops
            Item("top.tee", "top", "Plain tee", W(("topStyle", "tee")), new Opt { Occasions = new[] { "everyday", "active", "sleep" }, Facets = new[] { "plain" }, Channels = new[] { Main("top", "#e8e2d6"), Trim("#3b3f4a") }, Variants = new[] { Print(), Sleeve() }, Clears = new[] { "full" }, Icon = Garment("tee", 0.3) }),
            Item("top.tank", "top", "Easy tank", W(("topStyle", "tank")), new Opt { Occasions = new[] { "everyday", "active", "sleep", "swim" }, Moods = new[] { "sporty" }, Channels = new[] { Main("top", "#5d7f8f"), Trim("#f4f1ec") }, Variants = new[] { Print() }, Clears = new[] { "full" }, Icon = Garment("tank") }),
            Item("top.sweater", "top", "Soft knit", W(("topStyle", "sweater")), new Opt { Occasions = new[] { "everyday", "formal" }, Moods = new[] { "cosy" }, Channels = new[] { Main("top", "#b36b4a"), Trim("#f4f1ec") }, Clears = new[] { "full" }, Icon = Garment("knit", 1) }),
            Item("top.croptop", "top", "Short top", W(("topStyle", "croptop")), new Opt { Occasions = new[] { "everyday", "party", "swim" }, Lean = "fem", Moods = new[] { "bold" }, Channels = new[] { Main("top", "#d98a7e"), Trim("#2b2b30") }, Clears = new[] { "full" }, Icon = Garment("crop") }),
            Item("top.cardigan", "top", "Open layer", W(("topStyle", "cardigan")), new Opt { Occasions = new[] { "everyday", "formal" }, Moods = new[] { "classic" }, Channels = new[] { Main("top", "#6c7a5a"), Trim("#f4f1ec") }, Clears = new[] { "full" }, Icon = Garment("open", 1) }),
            Item("top.collar", "top", "Button shirt", W(("topStyle", "collar")), new Opt { Occasions = new[] { "everyday", "formal", "party" }, Formality = 2, Moods = new[] { "smart" }, Channels = new[] { Main("top", "#f4f1ec"), Trim("#3b3f4a") }, Clears = new[] { "full" }, Icon = Garment("shirt", 1) }),
            Item("top.hoodie", "top", "Hooded top", W(("topStyle", "hoodie")), new Opt { Occasions = new[] { "everyday", "active" }, Moods = new[] { "sporty", "cosy" }, Channels = new[] { Main("top", "#3f4a5c"), Trim("#f4f1ec") }, Clears = new[] { "full" }, Icon = Garment("hood", 1) }),
            // bottoms
            Item("bottom.jeans", "bottom", "Straight jeans", W(("bottomStyle", "jeans")), new Opt { Occasions = new[] { "everyday", "party" }, Channels = new[] { Main("bottom", "#3f5f8a", "denim") }, Clears = new[] { "full" }, Icon = Garment("jeans") }),
            Item("bottom.trousers", "bottom", "Pressed trousers", W(("bottomStyle", "trousers")), new Opt { Occasions = new[] { "everyday", "formal", "party" }, Formality = 2, Channels = new[] { Main("bottom", "#2b2b30") }, Clears = new[] { "full" }, Icon = Garment("trousers") }),
            Item("bottom.leggings", "bottom", "Stretch leggings", W(("bottomStyle", "leggings")), new Opt { Occasions = new[] { "everyday", "active", "sleep" }, Moods = new[] { "sporty" }, Channels = new[] { Main("bottom", "#1f1d22") }, Clears = new[] { "full" }, Icon = Garment("leggings") }),
            Item("bottom.shorts", "bottom", "Shorts", W(("bottomStyle", "shorts")), new Opt { Occasions = new[] { "everyday", "active", "sleep", "swim" }, Channels = new[] { Main("bottom", "#7a8a6a") }, Clears = new[] { "full" }, Icon = Garment("shorts") }),
            Item("bottom.mini", "bottom", "Short skirt", W(("bottomStyle", "mini")), new Opt { Occasions = new[] { "everyday", "party", "swim" }, Lean = "fem", Channels = new[] { Main("bottom", "#2b2b30") }, Clears = new[] { "full" }, Icon = Garment("mini") }),
            Item("bottom.skirt", "bottom", "Swing skirt", W(("bottomStyle", "skirt")), new Opt { Occasions = new[] { "everyday", "formal", "party" }, Lean = "fem", Formality = 2, Channels = new[] { Main("bottom", "#8a3d52") }, Clears = new[] { "full" }, Icon = Garment("skirt") }),
            // full
            Item("full.day-dress", "full", "Day dress", W(("topStyle", "dress")), new Opt
            {
                Occasions = new[] { "everyday", "formal", "party" }, Lean = "fem", Formality = 2, Moods = new[] { "romantic" },
                Channels = new[] { Main("top", "#b5534a"), Trim("#f4f1ec"), Ch("under", "bottom", "Under", "cloth", "#2b2b30") },
                Variants = new[] { new VariantAxis { Id = "under", Label = "Underneath", Default = "leggings", Options = new() { Option("leggings", "Leggings", W(("bottomStyle", "leggings"))), Option("shorts", "Shorts", W(("bottomStyle", "shorts"))) } } },
                Clears = new[] { "top", "bottom" }, Icon = Garment("dress"),
            }),
            Item("full.jumpsuit", "full", "One-piece", W(("topStyle", "dress")), new Opt { Status = "planned", Occasions = new[] { "everyday", "party" }, Channels = new[] { Main("top", "#3f4a5c") }, Clears = new[] { "top", "bottom" }, Icon = Garment("dress") }),
            // shoes
            Item("shoe.sneakers", "shoes", "Trainers", W(("shoeStyle", "sneakers")), new Opt { Occasions = new[] { "everyday", "active" }, Channels = new[] { Main("shoes", "#f4f1ec") }, Icon = Garment("shoe") }),
            Item("shoe.flats", "shoes", "Flat pumps", W(("shoeStyle", "flats")), new Opt { Occasions = new[] { "everyday", "formal" }, Channels = new[] { Main("shoes", "#2b2b30", "leather") }, Icon = Garment("flat") }),
            Item("shoe.heels", "shoes", "Heeled shoes", W(("shoeStyle", "heels")), new Opt { Occasions = new[] { "formal", "party" }, Lean = "fem", Formality = 3, Channels = new[] { Main("shoes", "#1f1d22", "leather") }, Icon = Garment("heel") }),
            Item("shoe.boots", "shoes", "Ankle boots", W(("shoeStyle", "boots")), new Opt { Occasions = new[] { "everyday", "formal", "party" }, Channels = new[] { Main("shoes", "#5a3a22", "leather") }, Icon = Garment("boot") }),
            Item("shoe.bare", "shoes", "Barefoot", W(("shoeStyle", "barefoot")), new Opt { Occasions = EVERY, Icon = Garment("bare") }),
            // legwear
            Item("sock.none", "socks", "No socks", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("sock.crew", "socks", "Crew socks", W(("socks", "crew")), new Opt { Status = "planned", Channels = new[] { Main("socksColor", "#f4f1ec") }, Icon = Garment("sock") }),
            Item("tights.none", "tights", "No tights", W(), new Opt { None = true, Icon = Glyph("none") }),
        };
        // hair
        foreach (var (style, label, facets, lean) in new (string, string, string[], string)[]
        {
            ("long", "Long and loose", new[] { "long", "straight" }, "fem"), ("waves", "Loose waves", new[] { "long", "wavy" }, "fem"),
            ("bob", "Rounded bob", new[] { "medium", "straight", "hatSafe" }, "fem"), ("pony", "High tail", new[] { "long", "tied", "hatSafe" }, "fem"),
            ("tie", "Low knot", new[] { "medium", "tied", "hatSafe" }, "any"), ("curls", "Springy curls", new[] { "medium", "curly" }, "any"),
            ("crop", "Short crop", new[] { "short", "straight", "hatSafe" }, "masc"), ("sidepart", "Side sweep", new[] { "short", "straight", "hatSafe" }, "masc"),
            ("buzz", "Close clip", new[] { "short", "hatSafe" }, "masc"), ("bald", "Shaved", new[] { "short", "hatSafe" }, "any"),
        })
        {
            items.Add(Item($"hair.{style}", "hair", label, W(("hair", style)), new Opt { Facets = facets, Lean = lean, Icon = new IconSpec { Kind = "hair", Style = style } }));
        }
        items.AddRange(new[]
        {
            // brows and facial hair
            Item("brow.natural", "brows", "As grown", W(("browShape", "natural")), new Opt { Channels = new[] { Main("browColor", "#3a2619", "hair") }, Icon = Glyph("brow") }),
            Item("brow.arched", "brows", "High arch", W(("browShape", "arched")), new Opt { Status = "planned", Icon = Glyph("brow") }),
            Item("beard.none", "facialHair", "Clean shaven", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("beard.stubble", "facialHair", "Shadow", W(("facialHair", "stubble")), new Opt { Status = "planned", Lean = "masc", Icon = Glyph("beard") }),
            // makeup
            Item("makeup.blush", "blush", "Soft flush", W(("blush", 0.3)), new Opt { Channels = new[] { Ch("primary", "blushColor", "Colour", "blush", "#d98a7e") }, Icon = Glyph("blush") }),
            Item("makeup.liner", "liner", "Fine line", W(("liner", 0.4)), new Opt { Icon = Glyph("liner") }),
            Item("makeup.lips", "lips", "Lip tint", W(("lipTint", 0.4)), new Opt { Channels = new[] { Ch("primary", "lipColor", "Colour", "lip", "#b8615c") }, Icon = Glyph("lips") }),
            Item("makeup.shadow-wash", "shadow", "All-over wash", W(("shadowStyle", "wash")), new Opt { Status = "planned", Channels = new[] { Ch("primary", "shadowColor", "Colour", "shadow", "#8a6a5a") }, Icon = Glyph("shadow") }),
            // details
            Item("detail.freckles", "freckles", "Sun freckles", W(("freckles", 0.4)), new Opt { Icon = Glyph("freckles") }),
            Item("detail.mole", "moles", "Cheek mole", W(("marks", "m")), new Opt { Status = "planned", Icon = Glyph("mole") }),
            // tattoos (planned)
            Item("tattoo.vine", "tattoo", "Climbing vine", W(("tattoos", "v")), new Opt { Status = "planned", Channels = new[] { Ch("ink", "tattoos", "Ink", "ink", "#1f2a33") }, Icon = Glyph("vine") }),
            Item("tattoo.wave", "tattoo", "Rolling wave", W(("tattoos", "w")), new Opt { Status = "planned", Channels = new[] { Ch("ink", "tattoos", "Ink", "ink", "#1f2a33") }, Icon = Glyph("wave") }),
            // jewellery
            Item("neck.none", "neck", "No necklace", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("neck.chain", "neck", "Fine chain", W(("necklace", "chain")), new Opt { Moods = new[] { "minimal" }, Icon = Glyph("chain") }),
            Item("neck.pendant", "neck", "Drop pendant", W(("necklace", "pendant")), new Opt { Moods = new[] { "classic" }, Icon = Glyph("pendant") }),
            Item("neck.pearls", "neck", "Pearl strand", W(("necklace", "pearls")), new Opt { Formality = 2, Moods = new[] { "classic" }, Icon = Glyph("pearls") }),
            Item("ear.none", "earL", "Bare", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("ear.none.r", "earR", "Bare", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("ear.stud", "earL", "Small stud", W(("earL", "stud")), new Opt { Channels = new[] { Metal("earLColor") }, Icon = Glyph("stud") }),
            Item("ear.stud.r", "earR", "Small stud", W(("earR", "stud")), new Opt { Channels = new[] { Metal("earRColor") }, Icon = Glyph("stud") }),
            Item("ear.hoop", "earL", "Round hoop", W(("earL", "hoop")), new Opt { Channels = new[] { Metal("earLColor") }, Icon = Glyph("hoop") }),
            Item("ear.hoop.r", "earR", "Round hoop", W(("earR", "hoop")), new Opt { Channels = new[] { Metal("earRColor") }, Icon = Glyph("hoop") }),
            Item("belt.none", "belt", "No belt", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("belt.plain", "belt", "Plain belt", W(("belt", "brown")), new Opt
            {
                Variants = new[] { new VariantAxis { Id = "colour", Label = "Colour", Default = "brown", Options = new[] { "brown", "black", "white", "pink" }.Select((c) => Option(c, char.ToUpperInvariant(c[0]) + c[1..], W(("belt", c)))).ToList() } },
                Icon = Glyph("belt"),
            }),
            Item("hat.none", "hat", "No hat", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("hat.knit", "hat", "Knit cap", W(("hat", "knit")), new Opt { Status = "planned", Channels = new[] { Main("hatColor", "#2c3e6b") }, Icon = Glyph("hat") }),
            Item("glasses.none", "glasses", "No glasses", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("glasses.round", "glasses", "Round frames", W(("glasses", "round")), new Opt { Status = "planned", Channels = new[] { Main("glassesColor", "#1f1d22") }, Icon = Glyph("glasses") }),
            Item("wrist.none", "wristL", "Bare", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("wrist.none.r", "wristR", "Bare", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("ring.none", "ringL", "Bare", W(), new Opt { None = true, Icon = Glyph("none") }),
            Item("ring.none.r", "ringR", "Bare", W(), new Opt { None = true, Icon = Glyph("none") }),
        });
        // piercings
        foreach (var slot in new[] { "earUpL", "earUpR", "noseL", "noseR", "septum", "browL", "browR", "lip" })
            items.Add(Item($"pierce.none{(slot.EndsWith("R") ? ".r" : "")}.{slot.ToLowerInvariant()}", slot, "None", W(), new Opt { None = true, Icon = Glyph("none") }));
        items.Add(Item("pierce.nose-stud", "noseL", "Side stud", W(("noseL", "stud")), new Opt { Status = "planned", Channels = new[] { Metal("facePierceColor", "#c9ccd2") }, Icon = Glyph("stud") }));
        items.Add(Item("pierce.nose-stud.r", "noseR", "Side stud", W(("noseR", "stud")), new Opt { Status = "planned", Channels = new[] { Metal("facePierceColor", "#c9ccd2") }, Icon = Glyph("stud") }));
        return items;
    }

    static string Fam(string hex)
    {
        var n = int.Parse(hex[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int r = n >> 16, g = (n >> 8) & 255, b = n & 255;
        int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        if (max < 60) return "dark";
        if (min > 200) return "light";
        if (max - min < 30) return "neutral";
        if (r >= g && r >= b) return g > 120 && b < 120 ? "orange" : b > g ? "pink" : r - g < 90 ? "brown" : "red";
        if (g >= r && g >= b) return "green";
        return r > g ? "purple" : "blue";
    }

    static List<Swatch> Set(IEnumerable<string> hexes) => hexes.Select((hex, i) => new Swatch($"c{i + 1}", hex, Fam(hex))).ToList();

    static readonly string[] METALS = { "#d4b26a", "#e2c98f", "#c9ccd2", "#b88a6e", "#8a8f99", "#2a2a2e" };

    static OrderedMap<List<Swatch>> Sets() => new()
    {
        ["cloth"] = Set(Appearances.CLOTH_COLORS), ["clothBright"] = Set(Appearances.CLOTH_COLORS), ["denim"] = Set(new[] { "#3f5f8a", "#2a3d5c", "#6b8bb5", "#1f2633", "#a9bcd6" }),
        ["leather"] = Set(new[] { "#2b2b30", "#5a3a22", "#8a5a2e", "#b5884f", "#f4f1ec" }), ["knit"] = Set(Appearances.CLOTH_COLORS), ["metal"] = Set(METALS),
        ["hair"] = Set(Appearances.HAIR_COLORS), ["eyes"] = Set(Appearances.EYE_COLORS), ["skin"] = Set(Appearances.SKIN_TONES), ["lip"] = Set(Appearances.LIP_COLORS),
        ["shadow"] = Set(new[] { "#8a6a5a", "#5a6a8a", "#6a8a5a", "#a87a9a" }), ["liner"] = Set(new[] { "#1f1d22", "#3a2619", "#2c3e6b" }),
        ["blush"] = Set(new[] { "#d98a7e", "#e06a8c", "#c97a5a" }), ["nail"] = Set(Appearances.LIP_COLORS),
        ["ink"] = Set(new[] { "#1f2a33", "#5a2a2a", "#2a4a3a" }), ["lens"] = Set(new[] { "#a8b8c8", "#3a3a3a" }), ["paint"] = Set(new[] { "#f4f1ec", "#2c3e6b", "#c9416b" }),
    };

    static readonly Lazy<Catalogue> CAT = new(() => new Catalogue(Items(), Sets()));

    public static Catalogue FIXTURE_CATALOGUE => CAT.Value;

    static OrderedMap<double> P(params (string, double)[] kv)
    {
        var m = new OrderedMap<double>();
        foreach (var (k, v) in kv) m[k] = v;
        return m;
    }

    static Pick Pk(string id, string? primary = null) => primary == null ? new Pick { Id = id } : new Pick { Id = id, C = new OrderedMap<string> { ["primary"] = primary } };

    static StyledLook Styled(string id, string label, string mood, Pick? hair, string occasion, OutfitPart outfit)
    {
        var s = new StyledLook { Id = id, Label = label, Moods = new List<string> { mood }, Hair = hair, Outfits = new OrderedMap<OutfitPart> { [occasion] = outfit } };
        return JsJson.Parse<StyledLook>(JsJson.Stringify(s));
    }

    static readonly Lazy<CreatorPresets> PRESETS = new(() => new CreatorPresets(
        new ShapePreset[]
        {
            new("body.slight", "Slight", "body", null, null, P(("weight", 0.2), ("muscle", 0.3), ("shoulders", 0.4))),
            new("body.even", "Even", "body", null, null, P()),
            new("body.sturdy", "Sturdy", "body", null, null, P(("weight", 0.7), ("muscle", 0.6), ("shoulders", 0.6))),
            new("body.athletic", "Athletic", "body", null, null, P(("weight", 0.35), ("muscle", 0.85), ("shoulders", 0.65), ("waist", 0.4))),
            new("body.soft", "Soft", "body", null, null, P(("weight", 0.85), ("muscle", 0.3), ("hips", 0.65))),
            new("body.curvy", "Curvy", "body", null, new[] { "feminine" }, P(("weight", 0.6), ("chest", 0.7), ("hips", 0.75), ("waist", 0.4))),
        },
        new ShapePreset[]
        {
            new("face.calm", "Calm", "face", null, null, P(("jaw", 0.45), ("eyeSize", 0.55))),
            new("face.bright", "Bright", "face", null, null, P(("eyeSize", 0.7), ("smile", 0.7), ("cheeks", 0.6))),
        },
        new ShapePreset[]
        {
            new("nose.button", "Button", "feature", "nose", null, P(("noseSize", 0.3), ("noseWidth", 0.45))),
            new("nose.strong", "Strong", "feature", "nose", null, P(("noseSize", 0.75), ("noseWidth", 0.6))),
            new("eyes.wide", "Wide set", "feature", "eyes", null, P(("eyeSpacing", 0.75))),
        },
        new[]
        {
            Styled("styled.market", "Market morning", "casual", new Pick { Id = "hair.tie" }, "everyday", new OutfitPart
            {
                Wear = new OrderedMap<Pick> { ["top"] = Pk("top.sweater", "#6c7a5a"), ["bottom"] = Pk("bottom.jeans"), ["shoes"] = Pk("shoe.boots") }, Acc = new(),
            }),
            Styled("styled.harbour", "Harbour evening", "smart", null, "party", new OutfitPart
            {
                Wear = new OrderedMap<Pick> { ["top"] = Pk("top.collar"), ["bottom"] = Pk("bottom.trousers"), ["shoes"] = Pk("shoe.boots") },
                Acc = new OrderedMap<Pick> { ["neck"] = Pk("neck.chain") },
            }),
        }));

    public static CreatorPresets FIXTURE_PRESETS => PRESETS.Value;
}
