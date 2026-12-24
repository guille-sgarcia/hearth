using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>test/catalogue.test.ts.</summary>
public class CatalogueTests
{
    static readonly Catalogue CAT = LookData.CATALOGUE;
    static readonly Regex ID = new(@"^[a-z]+(\.[a-z0-9-]+)+$");

    static readonly Dictionary<string, string> PREFIX = new()
    {
        ["top"] = "top", ["bottom"] = "bottom", ["full"] = "full", ["shoes"] = "shoe", ["socks"] = "sock", ["tights"] = "tights",
        ["hat"] = "hat", ["glasses"] = "glasses", ["earL"] = "ear", ["earR"] = "ear", ["neck"] = "neck", ["wristL"] = "wrist", ["wristR"] = "wrist",
        ["ringL"] = "ring", ["ringR"] = "ring", ["belt"] = "belt",
        ["earUpL"] = "earup", ["earUpR"] = "earup", ["noseL"] = "pierce", ["noseR"] = "pierce", ["septum"] = "pierce", ["browL"] = "pierce", ["browR"] = "pierce", ["lip"] = "pierce",
        ["hair"] = "hair", ["brows"] = "brow", ["facialHair"] = "beard",
        ["shadow"] = "makeup", ["liner"] = "makeup", ["blush"] = "makeup", ["lips"] = "makeup", ["contour"] = "makeup", ["paint"] = "makeup", ["nails"] = "makeup",
        ["freckles"] = "detail", ["moles"] = "detail", ["beautyMark"] = "detail", ["birthmark"] = "detail", ["lines"] = "detail", ["underEye"] = "detail", ["scar"] = "detail",
        ["tattoo"] = "tattoo",
    };

    static IEnumerable<string> AllStrings(CatalogueItem item) =>
        new[] { item.Label }.Concat(item.Words ?? new List<string>()).Concat(item.Channels.Select((c) => c.Label))
            .Concat((item.Variants ?? new List<VariantAxis>()).SelectMany((a) => new[] { a.Label }.Concat(a.Options.Select((o) => o.Label))));

    static readonly string[] SHIPPED =
    {
        "top.tee", "top.tank", "top.sweater", "top.croptop", "top.cardigan", "top.collar", "top.hoodie",
        "bottom.jeans", "bottom.trousers", "bottom.leggings", "bottom.shorts", "bottom.mini", "bottom.skirt",
        "full.day-dress", "full.jumpsuit", "full.gown", "full.sleep-set", "full.swimsuit",
        "shoe.sneakers", "shoe.flats", "shoe.heels", "shoe.boots", "shoe.bare", "shoe.sandals", "shoe.slippers",
        "sock.none", "sock.trainer", "sock.crew", "sock.knee", "sock.over", "tights.none", "tights.sheer", "tights.opaque",
        "hair.long", "hair.waves", "hair.bob", "hair.pony", "hair.tie", "hair.curls", "hair.crop", "hair.sidepart", "hair.buzz", "hair.bald",
        "brow.natural", "brow.straight", "brow.arched", "brow.angled", "brow.thin", "brow.full", "brow.bare",
        "beard.none", "beard.stubble", "beard.moustache", "beard.goatee", "beard.strap", "beard.sideburns", "beard.short", "beard.full",
        "makeup.none-shadow", "makeup.shadow-wash", "makeup.shadow-crease", "makeup.shadow-halo", "makeup.shadow-smoky", "makeup.shadow-cut",
        "makeup.none-liner", "makeup.liner", "makeup.liner-tight", "makeup.liner-wing", "makeup.liner-graphic", "makeup.liner-lower",
        "makeup.none-blush", "makeup.blush", "makeup.none-lips", "makeup.lips", "makeup.none-contour", "makeup.contour",
        "makeup.none-paint", "makeup.paint-stripes", "makeup.paint-dots", "makeup.paint-stars", "makeup.paint-band", "makeup.paint-freckles",
        "makeup.none-nails", "makeup.nails",
        "detail.none-freckles", "detail.none-moles", "detail.none-beauty-mark", "detail.none-birthmark", "detail.none-lines",
        "detail.none-under-eye", "detail.none-scar", "detail.freckles", "detail.moles", "detail.beauty-mark", "detail.birthmark",
        "detail.lines", "detail.under-eye", "detail.scar-cheek", "detail.scar-brow",
        "tattoo.none", "tattoo.wave", "tattoo.fern", "tattoo.star-points", "tattoo.moon", "tattoo.crane", "tattoo.dot-band",
        "tattoo.heart", "tattoo.peaks", "tattoo.bloom", "tattoo.knot",
        "neck.none", "neck.chain", "neck.pendant", "neck.pearls",
        "ear.none", "ear.none.r", "ear.stud", "ear.stud.r", "ear.hoop", "ear.hoop.r", "ear.drop", "ear.drop.r", "ear.huggie", "ear.huggie.r",
        "ear.chain", "ear.chain.r",
        "wrist.none", "wrist.none.r", "wrist.bangle", "wrist.bangle.r", "wrist.cuff", "wrist.cuff.r", "wrist.beads", "wrist.beads.r",
        "wrist.watch-round", "wrist.watch-round.r", "wrist.watch-square", "wrist.watch-square.r",
        "ring.none", "ring.none.r", "ring.band", "ring.band.r", "ring.gem", "ring.gem.r", "belt.none", "belt.plain",
        "earup.none", "earup.none.r", "earup.helix", "earup.helix.r", "earup.cuff", "earup.cuff.r", "earup.tragus", "earup.tragus.r",
        "pierce.none-nose", "pierce.none-nose.r", "pierce.nose-stud", "pierce.nose-stud.r", "pierce.nose-ring", "pierce.nose-ring.r",
        "pierce.none-brow", "pierce.none-brow.r", "pierce.brow-bar", "pierce.brow-bar.r", "pierce.brow-ring", "pierce.brow-ring.r",
        "pierce.none-septum", "pierce.septum-ring", "pierce.septum-stud", "pierce.none-lip", "pierce.lip-stud", "pierce.lip-ring", "pierce.lip-side",
        "hat.none", "hat.knit", "hat.cap", "hat.brim", "glasses.none", "glasses.round", "glasses.rect", "glasses.cat", "glasses.aviator",
    };

    static string? CheckWearValue(string key, object? value)
    {
        if (!Render.RENDER_KEYS.Contains(key)) return $"unknown key {key}";
        if (ShapeKeys.SHAPE_KEYS.Contains(key)) return $"writes shape key {key}";
        if (Render.RENDER_ENUMS.TryGetValue(key, out var allowed)) return value is string s && allowed.Contains(s) ? null : $"{key}={value} not in enum";
        if (Render.COLOUR_KEYS.Contains(key)) return Appearances.IsColor(value) || (value is "" && LookData.COLOUR_MAY_BE_EMPTY.Contains(key)) ? null : $"{key} bad colour";
        if (value is double d) return d >= 0 && d <= 1 ? null : $"{key} out of range";
        if (value is string) return null;
        return $"{key} bad value";
    }

    static object? WearGet(Wear wear, string key) => wear.Where((kv) => kv.Key == key).Select((kv) => kv.Value).FirstOrDefault();
    static List<CatalogueItem> Live(string slot) => CAT.SlotItems(slot).Where((i) => !i.None && Support.ItemLive(i)).ToList();
    static bool LeanOk(CatalogueItem i, string lean) => i.Lean == "any" || i.Lean == lean;
    static bool Suits(CatalogueItem i, string o) => i.Occasions == null || i.Occasions.Contains(o);

    [Fact]
    public void HasUniqueIdsThatMatchTheIdRuleAndTheirSlotsPrefix()
    {
        Assert.Equal(CAT.Items.Count, CAT.Items.Select((i) => i.Id).Distinct().Count());
        foreach (var item in CAT.Items)
        {
            Assert.Matches(ID, item.Id);
            Assert.Equal(PREFIX[item.Slot], item.Id.Split('.')[0]);
            Assert.Same(item, CAT.ById[item.Id]);
        }
    }

    [Fact]
    public void IsFrozen()
    {
        // Object.freeze has no C# twin for the items (plain classes); the lists are read-only.
        Assert.IsType<ReadOnlyCollection<CatalogueItem>>(CAT.Items);
        Assert.Throws<NotSupportedException>(() => ((IList<CatalogueItem>)CAT.Items).Add(CAT.Items[0]));
    }

    [Fact]
    public void FillsOnlyColourKeysFromChannelsWithValidDefaultsAndKnownSwatchSets()
    {
        foreach (var item in CAT.Items)
        {
            Assert.Equal(item.Channels.Count, item.Channels.Select((c) => c.Id).Distinct().Count());
            foreach (var c in item.Channels)
            {
                if (item.Slot == "tattoo") Assert.Equal("tattoos", c.Key);
                else Assert.True(Render.COLOUR_KEYS.Contains(c.Key), $"{item.Id}.{c.Id} -> {c.Key}");
                Assert.True(Appearances.IsColor(c.Default), $"{item.Id}.{c.Id}");
                if (c.SwatchSet != null) Assert.Contains(c.SwatchSet, LookSlots.SWATCH_SETS);
                else foreach (var h in c.SwatchList ?? new List<string>()) Assert.True(Appearances.IsColor(h));
            }
        }
    }

    [Fact]
    public void WritesOnlyValidValuesInEveryWearAndVariantWearAndNeverAShapeKey()
    {
        var problems = new List<string>();
        foreach (var item in CAT.Items)
        {
            foreach (var (k, v) in item.Wear)
                if (CheckWearValue(k, v) is string p) problems.Add($"{item.Id}: {p}");
            foreach (var axis in item.Variants ?? new List<VariantAxis>())
            {
                Assert.Contains(axis.Options, (o) => o.Id == axis.Default);
                Assert.Equal(axis.Options.Count, axis.Options.Select((o) => o.Id).Distinct().Count());
                foreach (var o in axis.Options)
                    foreach (var (k, v) in o.Wear)
                        if (CheckWearValue(k, v) is string p) problems.Add($"{item.Id}.{axis.Id}.{o.Id}: {p}");
            }
        }
        Assert.Empty(problems);
    }

    [Fact]
    public void HasExactlyOneV1ItemPerV1EnumValue()
    {
        var v1 = CAT.Items.Where((i) => i.V1).ToList();
        void One(string key, IEnumerable<string> values)
        {
            foreach (var value in values)
            {
                if (value == "none") continue;
                var hits = v1.Where((i) => WearGet(i.Wear, key) as string == value).ToList();
                Assert.True(hits.Count == 1, $"{key}={value}: {string.Join(",", hits.Select((i) => i.Id))}");
                Assert.True(Support.ItemLive(hits[0]), hits[0].Id);
            }
        }
        One("hair", Appearances.HAIR_STYLES);
        One("topStyle", Appearances.TOP_STYLES);
        One("bottomStyle", Appearances.BOTTOM_STYLES);
        One("shoeStyle", Appearances.SHOE_STYLES);
        One("necklace", Appearances.NECKLACES);
        var ear = new Dictionary<string, string> { ["studs"] = "stud", ["hoops"] = "hoop" };
        foreach (var value in Appearances.EARRINGS)
        {
            if (value == "none") continue;
            var hits = v1.Where((i) => i.Slot == "earL" && WearGet(i.Wear, "earL") as string == ear[value]).ToList();
            Assert.Single(hits);
            Assert.Equal(ear[value], WearGet(CAT.ById[$"{hits[0].Id}.r"].Wear, "earR"));
        }
        var belt = v1.Where((i) => i.Slot == "belt").ToList();
        Assert.Single(belt);
        var beltValues = belt[0].Variants!.SelectMany((a) => a.Options.Select((o) => WearGet(o.Wear, "belt") as string)).ToHashSet();
        Assert.True(beltValues.SetEquals(Appearances.BELTS.Where((b) => b != "none")));
        foreach (var item in v1.Where((i) => i.Slot == "top" || i.Slot == "full"))
        {
            var print = item.Variants?.FirstOrDefault((a) => a.Id == "print");
            Assert.Equal(Appearances.PRINTS, print!.Options.Select((o) => WearGet(o.Wear, "print") as string));
        }
        var dress = CAT.ById["full.day-dress"];
        Assert.Equal(Appearances.BOTTOM_STYLES, dress.Variants!.First((a) => a.Id == "under").Options.Select((o) => WearGet(o.Wear, "bottomStyle") as string));
    }

    [Fact]
    public void HasExactlyOneNoneTilePerOptionalSlotAndNoneForRequiredSlots()
    {
        foreach (var slot in SlotRules.SLOTS)
        {
            var nones = CAT.SlotItems(slot).Where((i) => i.None).ToList();
            var combination = slot == "top" || slot == "bottom" || slot == "full";
            if (SlotRules.SLOT_RULES[slot].Required || combination) Assert.Empty(nones);
            else
            {
                Assert.Single(nones);
                Assert.Same(nones[0], CAT.None(slot));
                Assert.True(Support.ItemLive(nones[0]));
                Assert.Equal(0, nones[0].Weight);
                Assert.Same(nones[0], CAT.SlotItems(slot)[0]);
            }
        }
    }

    [Fact]
    public void CanDressEveryOccasionForEachLeanFromLiveItems()
    {
        foreach (var lean in new[] { "fem", "masc" })
            foreach (var occasion in LookSlots.OCCASIONS)
            {
                bool Ok(string slot) => Live(slot).Any((i) => LeanOk(i, lean) && Suits(i, occasion));
                Assert.True(Ok("shoes"), $"{occasion} shoes {lean}");
                Assert.True((Ok("top") && Ok("bottom")) || Ok("full"), $"{occasion} clothes {lean}");
                Assert.True(Ok("hair"), $"hair {lean}");
                Assert.True(Ok("brows"), $"brows {lean}");
            }
        foreach (var occasion in new[] { "sleep", "swim" })
            Assert.Equal(new[] { "shoe.bare" }, Live("shoes").Where((i) => Suits(i, occasion)).Select((i) => i.Id));
    }

    [Fact]
    public void HidesPlannedItemsThroughSupport()
    {
        var planned = CAT.Items.Where((i) => i.Status == "planned").ToList();
        Assert.True(planned.Count > 40);
        foreach (var item in planned) Assert.False(Support.ItemLive(item), item.Id);
        foreach (var slot in new[] { "tattoo", "wristL", "ringL" }) Assert.Empty(Live(slot));
        foreach (var slot in new[] { "noseL", "septum", "lip", "earUpL", "glasses", "hat" }) Assert.NotEmpty(Live(slot));
    }

    [Fact]
    public void HatsAreChosenNeverDealt()
    {
        foreach (var hat in Live("hat").Where((i) => !i.None)) Assert.Equal(0, hat.Weight ?? 1);
        Assert.Equal(new[] { "hat.brim", "hat.cap", "hat.knit" }, Live("hat").Where((i) => !i.None).Select((i) => i.Id).OrderBy((x) => x, StringComparer.Ordinal));
    }

    [Fact]
    public void MirrorsSidedItemsOntoTheRightSlot()
    {
        foreach (var item in CAT.Items.Where((i) => i.Id.EndsWith(".r")))
        {
            Assert.True(CAT.ById.TryGetValue(item.Id[..^2], out var left), item.Id);
            Assert.Equal(item.Slot, SlotRules.SLOT_RULES[left!.Slot].Pair);
            Assert.False(item.V1);
            Assert.Equal(left.Label, item.Label);
        }
        var bar = CAT.ById["pierce.brow-bar.r"].Wear;
        Assert.Equal(new[] { new KeyValuePair<string, object>("browPierceR", "stud") }, bar);
        Assert.Equal("earRColor", CAT.ById["ear.hoop.r"].Channels[0].Key);
    }

    [Fact]
    public void KeepsEveryShippedId()
    {
        foreach (var id in SHIPPED) Assert.True(CAT.ById.ContainsKey(LookRenames.ResolveId(id)), $"{id} was removed without a rename");
        foreach (var (from, to) in LookRenames.RENAMES)
        {
            Assert.False(CAT.ById.ContainsKey(from));
            Assert.True(CAT.ById.ContainsKey(LookRenames.ResolveId(to)));
        }
    }

    [Fact]
    public void UsesOnlyOurOwnWords()
    {
        var bad = new List<string>();
        foreach (var item in CAT.Items)
        {
            foreach (var s in AllStrings(item)) if (LookCheck.Denied(s)) bad.Add($"{item.Id}: {s}");
            Assert.NotEmpty(item.Label.Trim());
        }
        Assert.Empty(bad);
    }

    [Fact]
    public void HasEverySwatchSetFilledWithUniqueHexColoursKeepingTheV1PalettesFirst()
    {
        foreach (var id in LookSlots.SWATCH_SETS)
        {
            var set = CAT.Sets[id];
            Assert.True(set.Count > 3, id);
            Assert.Equal(set.Count, set.Select((s) => s.Hex).Distinct().Count());
            foreach (var s in set) Assert.True(Appearances.IsColor(s.Hex));
        }
        Assert.Equal(new[] { "#17120f", "#3a2619", "#5a3a22", "#8a5a2e", "#b5522a", "#d9a860", "#efe0b4", "#8c8c92", "#c9416b", "#3f6fb0" },
            CAT.Sets["hair"].Take(10).Select((s) => s.Hex));
        Assert.Equal(18, CAT.Sets["hair"].Count);
        foreach (var h in LookData.NATURAL_HAIR) Assert.Contains(CAT.Sets["hair"], (s) => s.Hex == h);
    }
}

/// <summary>test/presets.test.ts.</summary>
public class PresetsTests
{
    static readonly IReadOnlyList<ShapePreset> ALL = LookPresets.BODY_PRESETS.Concat(LookPresets.FACE_PRESETS).Concat(LookPresets.FEATURE_PRESETS).ToList();

    [Fact]
    public void ShapePresetsUseRealLiveShapeKeysInRangeWithUniqueIdsAndOurOwnNames()
    {
        Assert.Equal(ALL.Count, ALL.Select((p) => p.Id).Distinct().Count());
        foreach (var p in ALL)
        {
            Assert.NotEmpty(p.Patch);
            foreach (var (key, value) in p.Patch)
            {
                Assert.Contains(key, ShapeKeys.SHAPE_KEYS);
                Assert.InRange(value, 0, 1);
                Assert.True(Support.ShapeLive(key), $"{p.Id}.{key} is not live");
            }
            Assert.False(LookCheck.Denied(p.Label), p.Label);
        }
    }

    [Fact]
    public void BodyPresetsTouchBodyKeysOnlyAboutTenPerFrame()
    {
        foreach (var p in LookPresets.BODY_PRESETS)
        {
            Assert.Equal("body", p.Scope);
            foreach (var key in p.Patch.Keys) Assert.Contains(key, ShapeKeys.BODY_KEYS);
        }
        Assert.True(LookPresets.BodyPresetsFor("feminine").Count >= 8);
        Assert.True(LookPresets.BodyPresetsFor("masculine").Count >= 8);
    }

    [Fact]
    public void FacePresetsTouchFaceKeysOnlyTwelveOfThem()
    {
        Assert.Equal(12, LookPresets.FACE_PRESETS.Count);
        foreach (var p in LookPresets.FACE_PRESETS)
        {
            Assert.Equal("face", p.Scope);
            foreach (var key in p.Patch.Keys) Assert.Contains(key, ShapeKeys.FACE_KEYS);
        }
    }

    [Fact]
    public void FeaturePresetsTouchOnlyTheirOwnGroup()
    {
        foreach (var p in LookPresets.FEATURE_PRESETS)
        {
            Assert.Equal("feature", p.Scope);
            Assert.NotNull(p.Group);
            foreach (var key in p.Patch.Keys) Assert.Equal(p.Group, ShapeKeys.SHAPE_DEF[key].Group);
        }
        Assert.Equal(8, LookPresets.FeaturePresetsFor("eyes").Count);
        Assert.Equal(10, LookPresets.FeaturePresetsFor("nose").Count);
        Assert.Equal(8, LookPresets.FeaturePresetsFor("mouth").Count);
        Assert.Equal(6, LookPresets.FeaturePresetsFor("jaw").Count + LookPresets.FeaturePresetsFor("chin").Count);
        Assert.Equal(6, LookPresets.FeaturePresetsFor("brow").Count);
        Assert.Equal(5, LookPresets.FeaturePresetsFor("ears").Count);
    }

    [Fact]
    public void StyledHas12To16LooksWithUniqueIdsAndOurOwnNames()
    {
        var s = LookPresets.STYLED_LOOKS;
        Assert.InRange(s.Count, 12, 16);
        Assert.Equal(s.Count, s.Select((x) => x.Id).Distinct().Count());
        foreach (var x in s) Assert.False(LookCheck.Denied(x.Label), x.Label);
    }

    [Fact]
    public void StyledValidatesLiveItemsInTheRightSlotsDressedOutfitsGoodColours()
    {
        var cat = LookData.CATALOGUE;
        var issues = new List<string>();
        foreach (var s in LookPresets.STYLED_LOOKS)
        {
            issues.AddRange(LookCheck.PickIssues(s.Hair, "hair", cat, $"{s.Id}.hair", true));
            if (s.HairColor != null && !Appearances.IsColor(s.HairColor.Base)) issues.Add($"{s.Id}.hairColor");
            if (s.FacialHair != null) issues.AddRange(LookCheck.PickIssues(s.FacialHair, "facialHair", cat, $"{s.Id}.facialHair", true));
            foreach (var (layer, l) in s.Makeup ?? new OrderedMap<Layer>())
            {
                issues.AddRange(LookCheck.PickIssues(l, layer, cat, $"{s.Id}.makeup.{layer}", true));
                if (l != null && !(l.Amount >= 0 && l.Amount <= 1)) issues.Add($"{s.Id}.makeup.{layer}.amount");
            }
            if (s.Outfits.Count == 0) issues.Add($"{s.Id}: no outfits");
            foreach (var (occ, part) in s.Outfits)
            {
                if (!LookSlots.OCCASIONS.Contains(occ)) issues.Add($"{s.Id}: bad occasion {occ}");
                issues.AddRange(LookCheck.OutfitIssues(part.ToOutfit(occ), cat, $"{s.Id}.{occ}", true));
            }
        }
        Assert.Empty(issues);
    }

    [Fact]
    public void StyledNeverSetsShapeSkinEyesPiercingsOrTattoos()
    {
        foreach (var s in LookPresets.STYLED_LOOKS)
        {
            var keys = System.Text.Json.Nodes.JsonNode.Parse(JsJson.Stringify(s))!.AsObject().Select((kv) => kv.Key).ToList();
            foreach (var key in new[] { "shape", "skin", "eyes", "piercings", "tattoos", "details", "frame" }) Assert.DoesNotContain(key, keys);
        }
    }

    [Fact]
    public void StyledDressesSleepAndSwimBarefoot()
    {
        foreach (var s in LookPresets.STYLED_LOOKS)
            foreach (var occ in new[] { "sleep", "swim" })
                if (s.Outfits.Get(occ) is OutfitPart part) Assert.Equal("shoe.bare", part.Wear.Get("shoes")?.Id);
    }
}
