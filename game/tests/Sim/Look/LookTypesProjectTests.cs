using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Tests.Sim.Look.LookFixture;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>test/look-types.test.ts: the look contracts.</summary>
public class LookTypesTests
{
    static OrderedMap<object> With(params (string Key, object Value)[] changes)
    {
        var r = Render.DefaultRender();
        foreach (var (k, v) in changes) r[k] = v;
        return r;
    }

    [Fact]
    public void KeyStageHasEveryRenderKeyAndNothingElse()
    {
        Assert.Equal(Render.RENDER_KEYS.OrderBy((k) => k, StringComparer.Ordinal), Stages.KEY_STAGE.Keys.OrderBy((k) => k, StringComparer.Ordinal));
        foreach (var key in Render.RENDER_KEYS) Assert.Contains(Stages.KEY_STAGE[key], Stages.STAGE_ORDER);
    }

    [Fact]
    public void RenderKeysAreTheKeysOfDefaultRenderAndTheV1KeysComeFirstUnchanged()
    {
        Assert.Equal(Render.RENDER_KEYS.Count, Render.RENDER_KEYS.Distinct().Count());
        var v1 = Appearances.DEFAULT_APPEARANCE.ToV1Json().EnumerateObject().ToList();
        Assert.Equal(v1.Select((p) => p.Name), Render.RENDER_KEYS.Take(v1.Count));
        var render = JsJson.Stringify(LookData.DEFAULT_RENDER);
        foreach (var p in v1) Assert.Contains($"\"{p.Name}\":{p.Value.GetRawText()}", render);
    }

    [Fact]
    public void ShapeDefsCoverEveryShapeKeyOnceWithDefaultsByPolarity()
    {
        Assert.Equal(ShapeKeys.SHAPE_KEYS, ShapeKeys.SHAPE_DEFS.Select((d) => d.Key));
        Assert.Equal(ShapeKeys.SHAPE_KEYS.Length, ShapeKeys.SHAPE_KEYS.Distinct().Count());
        Assert.Equal(ShapeKeys.SHAPE_KEYS.Length, ShapeKeys.SHAPE_DEF.Count);
        foreach (var def in ShapeKeys.SHAPE_DEFS)
        {
            Assert.NotEmpty(def.Label);
            Assert.True(def.Spread > 0);
            Assert.Equal(ShapeKeys.UNIPOLAR.Contains(def.Key), def.Unipolar);
        }
        foreach (var key in ShapeKeys.NEW_SHAPE_KEYS) Assert.Equal(ShapeKeys.ShapeDefault(key), Convert.ToDouble(LookData.DEFAULT_RENDER[key]));
    }

    [Fact]
    public void SlotRulesCoverEverySlot()
    {
        Assert.Equal(SlotRules.SLOTS.OrderBy((s) => s, StringComparer.Ordinal), SlotRules.SLOT_RULES.Keys.OrderBy((s) => s, StringComparer.Ordinal));
        foreach (var slot in SlotRules.SLOTS)
        {
            var pair = SlotRules.SLOT_RULES[slot].Pair;
            if (pair != null) Assert.Equal(slot, SlotRules.SLOT_RULES[pair].Pair);
        }
    }

    [Fact]
    public void ExtraDefaultsFitEachEnumAndColourRule()
    {
        foreach (var (key, values) in Render.RENDER_ENUMS) Assert.Contains((string)LookData.DEFAULT_RENDER[key], values);
        foreach (var key in Render.COLOUR_KEYS)
        {
            var value = LookData.DEFAULT_RENDER[key];
            if (value is string s && s == "") Assert.Contains(key, LookData.COLOUR_MAY_BE_EMPTY);
            else Assert.True(Appearances.IsColor(value), key);
        }
    }

    [Fact]
    public void OccasionsOrderIsStable()
    {
        Assert.Equal(new[] { "everyday", "formal", "active", "sleep", "party", "swim" }, LookSlots.OCCASIONS);
    }

    [Fact]
    public void ChangeStagePicksTheCostliestChangedStage()
    {
        var d = LookData.DEFAULT_RENDER;
        Assert.Null(Stages.ChangeStage(d, With()));
        Assert.Equal("colour", Stages.ChangeStage(d, With(("top", "#000000"))));
        Assert.Equal("jewel", Stages.ChangeStage(d, With(("top", "#000000"), ("earL", "stud"))));
        Assert.Equal("shape", Stages.ChangeStage(d, With(("top", "#000000"), ("weight", 0.9))));
        Assert.Equal("head", Stages.ChangeStage(d, With(("jaw", 0.9), ("hair", "bob"))));
        Assert.Contains("colour", Stages.PREVIEWABLE);
        Assert.DoesNotContain("shape", Stages.PREVIEWABLE);
        Assert.Contains("top", Stages.KeysAt("colour"));
    }

    [Fact]
    public void SupportListsExactlyTodaysLiveKeys()
    {
        foreach (var p in Appearances.DEFAULT_APPEARANCE.ToV1Json().EnumerateObject()) Assert.Contains(p.Name, Support.LIVE_KEYS);
        Assert.Contains("upperArmFat", Support.LIVE_KEYS);
        Assert.True(Support.ShapeLive("weight"));
        Assert.True(Support.ShapeLive("thighFat"));
        foreach (var key in new[] { "neckLength", "armLength", "breastFirmness" }) Assert.False(Support.ShapeLive(key));
        foreach (var stage in Support.LIVE_FAST) Assert.Contains(stage, Stages.PREVIEWABLE);
        // Built through a Catalogue, as makeCatalogue does, so the live flags are filled in.
        CatalogueItem Item(Wear wear, string status = "live", List<VariantAxis>? variants = null) => new Catalogue(new List<CatalogueItem> { new()
        {
            Id = "top.tee", Slot = "top", Label = "Plain tee", Status = status, Occasions = null, Moods = new(), Lean = "any", Formality = 1,
            Channels = new(), Icon = new IconSpec { Kind = "glyph", Glyph = "x" }, Wear = wear, Variants = variants,
        } }, new OrderedMap<List<Swatch>>()).ById["top.tee"];
        Assert.True(Support.ItemLive(Item(W(("topStyle", "tee")))));
        Assert.False(Support.ItemLive(Item(W(("topStyle", "tee")), "planned")));
        Assert.False(Support.ItemLive(Item(W(("topSleeve", "long")))));
        var sleeve = new VariantAxis
        {
            Id = "sleeve", Label = "Sleeves", Default = "std",
            Options = new() { new() { Id = "std", Label = "Short", Wear = W() }, new() { Id = "long", Label = "Long", Status = "planned", Wear = W(("topSleeve", "long")) } },
        };
        Assert.True(Support.ItemLive(Item(W(("topStyle", "tee")), variants: new() { sleeve })));
        Assert.False(Support.ItemLive(Item(W(("topStyle", "tee")), variants: new() { sleeve }), new Dictionary<string, string> { ["sleeve"] = "long" }));
    }

    [Fact]
    public void StreamFromFollowsTheWorldsMulberry32Stream()
    {
        var s = new RngStream(1234);
        var a = Rng.NextRng(1234);
        var b = Rng.NextRng(a.State);
        Assert.Equal(a.Value, s.Next());
        Assert.Equal(b.Value, s.Next());
        Assert.Equal(b.State, s.State);
    }
}

/// <summary>test/look-project.test.ts.</summary>
[Collection("Timing")]
public class LookProjectTests
{
    static readonly Wearing AT = new() { Occasion = "everyday", Outfit = "everyday-1" };
    static LookV2 Fresh() => LookMigrate.LookFromV1(Appearances.DEFAULT_APPEARANCE, FIXTURE, Seq(1));
    static Pick P(string id) => new() { Id = id };
    static OrderedMap<Pick> M(params (string, Pick)[] kv)
    {
        var map = new OrderedMap<Pick>();
        foreach (var (k, v) in kv) map[k] = v;
        return map;
    }

    static LookV2 WithOutfit(LookV2 look, Action<Outfit> patch)
    {
        var copy = JsJson.CloneExact(look);
        var ev = copy.Outfits["everyday"][0];
        patch(ev);
        copy.Outfits["everyday"] = new List<Outfit> { ev };
        return copy;
    }

    static string Render(Appearance a) => LookCheck.Canon(a.ToRender());
    static Appearance Worn(LookV2 look, Wearing? at = null) => LookProject.WornLook(look, at ?? AT, FIXTURE);

    [Fact]
    public void ProjectsTheDefaultLookToDefaultRender()
    {
        var want = LookCheck.Canon(LookData.DEFAULT_RENDER);
        Assert.Equal(want, Render(Worn(Fresh())));
        Assert.Equal(want, Render(LookProject.WornLook(LookMigrate.LookFromV1(Appearances.DEFAULT_APPEARANCE, LookData.CATALOGUE, Seq(2)), AT, LookData.CATALOGUE)));
    }

    [Fact]
    public void WritesChannelColoursAndVariantWears()
    {
        var look = WithOutfit(Fresh(), (o) => o.Wear = M(
            ("top", new Pick { Id = "top.fixture-tee", C = new OrderedMap<string> { ["primary"] = "#abcdef" }, V = new OrderedMap<string> { ["print"] = "dots" } }),
            ("bottom", P("bottom.jeans")), ("shoes", P("shoe.boots"))));
        var r = Worn(look).ToRender();
        Assert.Equal("tee", r["topStyle"]);
        Assert.Equal("#abcdef", r["top"]);
        Assert.Equal("#222222", r["topAccent"]);
        Assert.Equal("dots", r["print"]);
        Assert.Equal("std", r["topSleeve"]);
        Assert.Equal("boots", r["shoeStyle"]);
    }

    [Fact]
    public void LetsAFullPieceBeatSeparates()
    {
        var look = WithOutfit(Fresh(), (o) => o.Wear = M(("full", P("full.fixture-gown")), ("top", P("top.hoodie")), ("bottom", P("bottom.shorts")), ("shoes", P("shoe.flats"))));
        var r = Worn(look);
        Assert.Equal("dress", r.TopStyle);
        Assert.Equal("leggings", r.BottomStyle);
        Assert.Equal("#333333", r.Top);
    }

    [Fact]
    public void UsesAnOutfitHairOverrideAndThePersonsHairWithoutOne()
    {
        var look = Fresh();
        Assert.Equal("bob", Worn(WithOutfit(look, (o) => o.Hair = P("hair.bob"))).Hair);
        Assert.Equal(look.Person.Hair.Id.Replace("hair.", ""), Worn(WithOutfit(look, (o) => o.Hair = null)).Hair);
    }

    [Fact]
    public void CompactsLongHairUnderACompactingHat()
    {
        var look = WithOutfit(Fresh(), (o) => o.Acc = M(("hat", P("hat.fixture-knit"))));
        Assert.Equal("hair.long", look.Person.Hair.Id);
        var r = Worn(look).ToRender();
        Assert.Equal("tie", r["hair"]);
        Assert.Equal("knit", r["hat"]);
        Assert.Equal("#444444", r["hatColor"]);
    }

    [Fact]
    public void ShimsEarringsFromTheTwoEars()
    {
        Assert.Equal("hoops", Worn(WithOutfit(Fresh(), (o) => o.Acc = M(("earL", P("ear.hoop")), ("earR", P("ear.hoop.r"))))).Earrings);
        Assert.Equal("studs", Worn(WithOutfit(Fresh(), (o) => o.Acc = M(("earL", P("ear.stud")), ("earR", P("ear.stud.r"))))).Earrings);
        Assert.Equal("none", Worn(WithOutfit(Fresh(), (o) => o.Acc = M(("earL", P("ear.stud"))))).Earrings);
        var r = Worn(WithOutfit(Fresh(), (o) => o.Acc = M(("earL", P("ear.fixture-drop")), ("earR", P("ear.stud.r")))));
        Assert.Equal("none", r.Earrings);
        Assert.Equal("drop", r.ToRender()["earL"]);
    }

    [Fact]
    public void FallsBackOnABadWearing()
    {
        var look = Fresh();
        var good = Render(Worn(look));
        Assert.Equal(good, Render(Worn(look, new Wearing { Occasion = "everyday", Outfit = "nope" })));
        Assert.Equal(good, Render(Worn(look, new Wearing { Occasion = "bogus", Outfit = "x" })));
        Assert.Equal(look.Outfits["sleep"][0].Id, LookProject.OutfitOf(look, new Wearing { Occasion = "sleep", Outfit = "nope" }).Id);
    }

    [Fact]
    public void NeverLetsARecipeWriteAShapeKey()
    {
        var look = WithOutfit(Fresh(), (o) => o.Acc = M(("belt", P("belt.fixture-wide"))));
        var r = Worn(look);
        Assert.Equal("black", r.Belt);
        Assert.Equal(look.Person.Shape["weight"], r.Weight);
    }

    [Fact]
    public void IsPureAndEveryRenderKeyIsPresent()
    {
        var look = Fresh();
        var before = JsJson.Stringify(look);
        var r = Worn(look).ToRender();
        Assert.Equal(Hearth.Core.Sim.Render.RENDER_KEYS.OrderBy((k) => k, StringComparer.Ordinal), r.Keys.OrderBy((k) => k, StringComparer.Ordinal));
        foreach (var key in ShapeKeys.SHAPE_KEYS) Assert.Equal(look.Person.Shape[key], Convert.ToDouble(r[key]));
        Assert.Equal("barefoot", LookProject.LookFor(look.Person, look.Outfits["sleep"][0], FIXTURE)["shoeStyle"]);
        Assert.Equal(before, JsJson.Stringify(look));
    }

    [Fact]
    public void Projects1000LooksInWellUnder50Ms()
    {
        var look = Fresh();
        // The budget is for settled code, as V8 is by then in the TS. The JIT compiles its fast version in the background, and on a
        // busy two-core runner that took longer than the fixed warm-up here (about 18 ms once settled, 55 to 75 before). So runs go
        // on until one is inside the budget, for three seconds at most: code that is really slower never gets there.
        var best = double.MaxValue;
        var all = Stopwatch.StartNew();
        while (best >= 50 && all.Elapsed.TotalSeconds < 3)
        {
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 1000; i++) Worn(look);
            best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
        }
        Assert.True(best < 50, $"{best} ms");
    }
}
