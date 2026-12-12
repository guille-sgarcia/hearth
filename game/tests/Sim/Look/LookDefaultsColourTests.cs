using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>test/look-defaults.test.ts.</summary>
public class LookDefaultsTests
{
    static readonly Catalogue CAT = LookData.CATALOGUE;
    static Func<double> S(double seed) => new RngStream(seed).Next;
    static CatalogueItem Item(string? id) => CAT.ById[id ?? ""];
    static IEnumerable<CatalogueItem> Pieces(Outfit o) => o.Wear.Values.Concat(o.Acc.Values).Select((p) => Item(p.Id));
    static readonly string[] FRAMES = { "feminine", "masculine" };

    [Fact]
    public void FillsAllSixOccasionsWithOneValidOutfitEachForBothFrames()
    {
        foreach (var frame in FRAMES)
            for (var seed = 1; seed <= 40; seed++)
            {
                var look = LookDefaults.NewLook(frame, CAT, S(seed));
                Assert.Equal(LookSlots.OCCASIONS.OrderBy((o) => o, StringComparer.Ordinal), look.Outfits.Keys.OrderBy((o) => o, StringComparer.Ordinal));
                foreach (var occ in LookSlots.OCCASIONS)
                {
                    Assert.Single(look.Outfits[occ]);
                    Assert.Equal($"{occ}-1", look.Outfits[occ][0].Id);
                }
                Assert.Empty(LookCheck.ValidIssues(look, CAT));
            }
    }

    [Fact]
    public void DressesSleepAndSwimBarefoot()
    {
        for (var seed = 1; seed <= 60; seed++)
        {
            var look = LookDefaults.NewLook(seed % 2 == 1 ? "feminine" : "masculine", CAT, S(seed));
            Assert.Equal("shoe.bare", look.Outfits["sleep"][0].Wear.Get("shoes")?.Id);
            Assert.Equal("shoe.bare", look.Outfits["swim"][0].Wear.Get("shoes")?.Id);
            foreach (var occ in new[] { "everyday", "formal", "active", "party" }) Assert.NotEqual("shoe.bare", look.Outfits[occ][0].Wear.Get("shoes")?.Id);
        }
    }

    [Fact]
    public void PicksPiecesThatSuitTheOccasionInsideItsFormalityRangeAndWithinOneStepOfEachOther()
    {
        foreach (var frame in FRAMES)
        {
            var person = LookDefaults.DefaultPerson(frame);
            for (var seed = 1; seed <= 80; seed++)
                foreach (var occ in LookSlots.OCCASIONS)
                {
                    var o = LookDefaults.DefaultOutfit(person, occ, CAT, S(seed * 7 + 1), "x");
                    var tpl = LookDefaults.OCCASION_TEMPLATE[occ];
                    foreach (var it in Pieces(o))
                    {
                        Assert.True(it.Occasions == null || it.Occasions.Contains(occ), $"{occ}: {it.Id}");
                        Assert.InRange(it.Formality, tpl.Lo, tpl.Hi);
                    }
                    var main = Item((o.Wear.Get("full") ?? o.Wear.Get("top"))?.Id);
                    foreach (var g in o.Wear.Values.Select((p) => Item(p.Id)))
                        Assert.True(Math.Abs(g.Formality - main.Formality) <= 1, $"{occ}: {g.Id} vs {main.Id}");
                }
        }
    }

    [Fact]
    public void IsDeterministicForASeed()
    {
        var a = LookCheck.Canon(LookDefaults.NewLook("feminine", CAT, S(99)));
        Assert.Equal(a, LookCheck.Canon(LookDefaults.NewLook("feminine", CAT, S(99))));
        Assert.NotEqual(a, LookCheck.Canon(LookDefaults.NewLook("feminine", CAT, S(100))));
    }

    [Fact]
    public void KeepsOccasionsPassedInKeepAndFillsTheRest()
    {
        var person = LookDefaults.DefaultPerson("masculine");
        var kept = new Outfit
        {
            Id = "mine",
            Wear = new OrderedMap<Pick> { ["top"] = new() { Id = "top.tee" }, ["bottom"] = new() { Id = "bottom.jeans" }, ["shoes"] = new() { Id = "shoe.boots" } },
        };
        var output = LookDefaults.DefaultOutfits(person, CAT, S(5), new Dictionary<string, List<Outfit>> { ["party"] = new() { kept } });
        Assert.Equal(LookCheck.Canon(new[] { kept }), LookCheck.Canon(output["party"]));
        Assert.Equal("everyday-1", output["everyday"][0].Id);
    }

    [Fact]
    public void AFreshPersonIsTodaysDefaultPerson()
    {
        var look = LookDefaults.NewLook("feminine", CAT, S(1));
        Assert.Equal("hair.long", look.Person.Hair.Id);
        Assert.Equal("{\"follow\":true,\"id\":\"brow.natural\"}", LookCheck.Canon(look.Person.Brows));
        Assert.Equal("#c2525a", look.Person.Makeup.Get("lips")?.C?.Get("primary"));
        Assert.Empty(LookCheck.LookIssues(LookDefaults.NewLook("masculine", CAT, S(2)), CAT));
    }

    [Fact]
    public void LeansClothingTowardTheWearPreference()
    {
        var fem = 0;
        var total = 0;
        for (var seed = 1; seed <= 300; seed++)
        {
            var look = LookDefaults.NewLook("masculine", CAT, S(seed));
            foreach (var occ in LookSlots.OCCASIONS)
                foreach (var p in look.Outfits[occ][0].Wear.Values)
                {
                    total++;
                    if (Item(p.Id).Lean == "fem") fem++;
                }
        }
        Assert.True((double)fem / total < 0.15);
    }

    [Fact]
    public void SwimSleepAndDressyOutfitsDrawFromFittingPieces()
    {
        var swimTops = new HashSet<string> { "top.tank", "full.swimsuit" };
        var sleepTops = new HashSet<string> { "top.tee", "top.tank", "full.sleep-set" };
        foreach (var frame in FRAMES)
            for (var seed = 1; seed <= 60; seed++)
            {
                var look = LookDefaults.NewLook(frame, CAT, S(seed));
                var swim = look.Outfits["swim"][0].Wear;
                Assert.Contains((swim.Get("full") ?? swim.Get("top"))!.Id, swimTops);
                Assert.Equal("shoe.bare", swim.Get("shoes")?.Id);
                var sleep = look.Outfits["sleep"][0].Wear;
                Assert.Contains((sleep.Get("full") ?? sleep.Get("top"))!.Id, sleepTops);
                var formal = look.Outfits["formal"][0].Wear;
                Assert.NotEqual("top.cardigan", formal.Get("top")?.Id);
                Assert.NotEqual("shoe.boots", formal.Get("shoes")?.Id);
            }
    }
}

/// <summary>test/look-colour.test.ts.</summary>
public class LookColourTests
{
    [Fact]
    public void ConvertsHexAndHslRoundTrip()
    {
        foreach (var hex in new[] { "#000000", "#ffffff", "#c8202c", "#3f8a5c", "#2c3e6b", "#f0c94a", "#7a5a9a", "#808080" })
        {
            var (h, s, l) = LookColour.HexToHsl(hex);
            Assert.InRange(h, 0, 359.999999);
            Assert.Equal(hex, LookColour.HslToHex(h, s, l));
        }
        Assert.Equal((0.0, 1.0, 0.5), LookColour.HexToHsl("#ff0000"));
        Assert.Equal("#00ff00", LookColour.HslToHex(120, 1, 0.5));
        Assert.True(Appearances.IsColor(LookColour.HslToHex(double.NaN, 2, -1)));
    }

    [Theory]
    [InlineData("#c8202c", "red")]
    [InlineData("#ff7a3d", "orange")]
    [InlineData("#f0c94a", "yellow")]
    [InlineData("#3f8a5c", "green")]
    [InlineData("#1fb58f", "teal")]
    [InlineData("#2c3e6b", "blue")]
    [InlineData("#4f7fae", "blue")]
    [InlineData("#7a5a9a", "purple")]
    [InlineData("#e86a9a", "pink")]
    [InlineData("#f2a7c0", "pink")]
    [InlineData("#5a3a22", "brown")]
    [InlineData("#8a5a3a", "brown")]
    [InlineData("#8a8a8a", "neutral")]
    [InlineData("#1f1d22", "dark")]
    [InlineData("#f4f1ec", "light")]
    public void NamesColourFamilies(string hex, string family) => Assert.Equal(family, LookColour.FamilyOf(hex));

    [Fact]
    public void MeasuresDistanceInOklab()
    {
        Assert.Equal(0, LookColour.Distance("#123456", "#123456"));
        Assert.Equal(1, LookColour.Distance("#000000", "#ffffff"), 2);
        Assert.True(LookColour.Distance("#c8202c", "#c8302c") < LookColour.Distance("#c8202c", "#2c3e6b"));
    }

    [Fact]
    public void ShadesSkinMonotonically()
    {
        var tone = "#cf9468";
        Assert.Equal(tone, LookColour.Shade(tone, 0.5));
        double L(string h) => LookColour.HexToHsl(h).L;
        var prev = -1.0;
        for (var t = 0.0; t <= 1.0001; t += 0.1)
        {
            var now = L(LookColour.Shade(tone, t));
            Assert.True(now >= prev - 1e-9);
            prev = now;
        }
        Assert.True(L(LookColour.Shade(tone, 0)) < L(tone));
        Assert.True(L(LookColour.Shade(tone, 1)) > L(tone));
        Assert.True(LookColour.Distance(LookColour.Shade(tone, 0.4), tone) < 0.05);
    }

    [Fact]
    public void MixesInOklab()
    {
        Assert.Equal("#000000", LookColour.Mix("#000000", "#ffffff", 0));
        Assert.Equal("#ffffff", LookColour.Mix("#000000", "#ffffff", 1));
        Assert.True(Appearances.IsColor(LookColour.Mix("#c8202c", "#2c3e6b", 0.5)));
    }

    [Fact]
    public void DrawsSchemesAndScoresSwatchesByHarmony()
    {
        var next = new RngStream(42).Next;
        var seen = new HashSet<string>();
        for (var i = 0; i < 200; i++)
        {
            var s = LookColour.DrawScheme(next);
            seen.Add(s.Harmony);
            Assert.InRange(s.Anchor, 0, 359.999999);
            Assert.True(Appearances.IsColor(s.Neutral));
        }
        Assert.Equal(4, seen.Count);
        var blue = new LookColour.Scheme(220, "mono", "#f4f1ec");
        Assert.True(LookColour.ScoreSwatch("#2c3e6b", blue) > LookColour.ScoreSwatch("#c8202c", blue));
        var comp = new LookColour.Scheme(220, "complement", "#f4f1ec");
        Assert.Equal(new double[] { 220, 40 }, LookColour.SchemeHues(comp));
        Assert.True(LookColour.ScoreSwatch("#ff9a3d", comp) > LookColour.ScoreSwatch("#3f8a5c", comp));
        Assert.True(LookColour.IsNeutral("#1f1d22"));
        Assert.True(LookColour.ScoreSwatch("#1f1d22", blue) >= 0.5);
        foreach (var h in new[] { "#c8202c", "#1f1d22", "#ffffff" }) Assert.InRange(LookColour.ScoreSwatch(h, comp), double.Epsilon, 1);
        Assert.Equal(0, LookColour.ScoreSwatch("nope", blue));
    }
}
