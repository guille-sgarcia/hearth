using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Tests.Sim.Look.LookFixture;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>test/look-edit.test.ts. (deepFreeze has no C# twin: purity is checked by reference and by value.)</summary>
public class LookEditTests
{
    internal static LookV2 Fresh()
    {
        var a = Appearances.DEFAULT_APPEARANCE;
        a.Earrings = "studs";
        return LookMigrate.LookFromV1(a, FIXTURE, Seq(4));
    }

    internal static readonly Wearing AT = new() { Occasion = "everyday", Outfit = "everyday-1" };
    internal static LookV2 Edit(LookV2 look, LookEdit e) => LookEdits.EditLook(look, e, FIXTURE);
    internal static Outfit Ev(LookV2 look) => look.Outfits["everyday"][0];
    internal static Pick P(string id) => new() { Id = id };
    internal static OrderedMap<double> Patch(params (string, double)[] kv)
    {
        var map = new OrderedMap<double>();
        foreach (var (k, v) in kv) map[k] = v;
        return map;
    }

    [Fact]
    public void FullAndSeparates()
    {
        var look = Fresh();
        var before = Ev(look).Wear;
        var dressed = Edit(look, new LookEdit.Wear(AT, "full", P("full.fixture-gown")));
        Assert.Equal("full.fixture-gown", Ev(dressed).Wear.Get("full")?.Id);
        Assert.Null(Ev(dressed).Wear.Get("top"));
        Assert.Null(Ev(dressed).Wear.Get("bottom"));
        var back = Edit(dressed, new LookEdit.Wear(AT, "top", P("top.hoodie"), new Dictionary<string, Pick> { ["bottom"] = before["bottom"] }));
        Assert.Null(Ev(back).Wear.Get("full"));
        Assert.Equal("top.hoodie", Ev(back).Wear.Get("top")?.Id);
        Assert.Equal(LookCheck.Canon(before["bottom"]), LookCheck.Canon(Ev(back).Wear.Get("bottom")));
        var plain = Edit(dressed, new LookEdit.Wear(AT, "top", P("top.hoodie")));
        Assert.NotNull(Ev(plain).Wear.Get("bottom"));
        var off = Edit(dressed, new LookEdit.Wear(AT, "full", null, before.ToDictionary((kv) => kv.Key, (kv) => kv.Value)));
        Assert.Equal(LookCheck.Canon(before["top"]), LookCheck.Canon(Ev(off).Wear.Get("top")));
        Assert.Null(Ev(off).Wear.Get("full"));
    }

    [Fact]
    public void FollowsAnItemsClears()
    {
        var look = Edit(Fresh(), new LookEdit.Acc(AT, "belt", P("belt.plain")));
        Assert.NotNull(Ev(look).Acc.Get("belt"));
        look = Edit(look, new LookEdit.Wear(AT, "top", P("top.fixture-tee")));
        Assert.Null(Ev(look).Acc.Get("belt"));
    }

    [Fact]
    public void RefusesToTakeOffRequiredPiecesOrPutAnItemInTheWrongSlot()
    {
        var look = Fresh();
        Assert.Same(look, Edit(look, new LookEdit.Wear(AT, "shoes", null)));
        Assert.Same(look, Edit(look, new LookEdit.Wear(AT, "top", null)));
        Assert.Same(look, Edit(look, new LookEdit.Wear(AT, "top", P("bottom.jeans"))));
        Assert.Same(look, Edit(look, new LookEdit.Wear(AT, "top", P("top.nope"))));
    }

    [Fact]
    public void WearsAnAccessoryInEveryOutfitOrTakesItOffEverywhere()
    {
        var look = Edit(Fresh(), new LookEdit.Acc(AT, "hat", P("hat.fixture-knit"), true));
        foreach (var o in LookSlots.OCCASIONS) foreach (var outfit in look.Outfits[o]) Assert.Equal("hat.fixture-knit", outfit.Acc.Get("hat")?.Id);
        look = Edit(look, new LookEdit.Acc(AT, "hat", P("hat.none"), true));
        foreach (var o in LookSlots.OCCASIONS) foreach (var outfit in look.Outfits[o]) Assert.Null(outfit.Acc.Get("hat"));
    }

    [Fact]
    public void RefusesRemovingTheLastOutfitAndAddingASixth()
    {
        var look = Fresh();
        Assert.Same(look, Edit(look, new LookEdit.OutfitRemove("party", look.Outfits["party"][0].Id)));
        for (var i = 1; i < LookSlots.MAX_OUTFITS; i++) look = Edit(look, new LookEdit.OutfitAdd("party", "copy", Seq(i)));
        Assert.Equal(LookSlots.MAX_OUTFITS, look.Outfits["party"].Count);
        Assert.Equal(LookSlots.MAX_OUTFITS, look.Outfits["party"].Select((o) => o.Id).Distinct().Count());
        Assert.Same(look, Edit(look, new LookEdit.OutfitAdd("party", "default", Seq(9))));
        var fewer = Edit(look, new LookEdit.OutfitRemove("party", look.Outfits["party"][2].Id));
        Assert.Equal(LookSlots.MAX_OUTFITS - 1, fewer.Outfits["party"].Count);
        var moved = Edit(fewer, new LookEdit.OutfitMove("party", fewer.Outfits["party"][0].Id, 9));
        Assert.Equal(fewer.Outfits["party"][0].Id, moved.Outfits["party"][^1].Id);
        var named = Edit(moved, new LookEdit.OutfitRename("party", moved.Outfits["party"][0].Id, "  Night  "));
        Assert.Equal("Night", named.Outfits["party"][0].Name);
        var added = Edit(Fresh(), new LookEdit.OutfitAdd("sleep", "default", Seq(3)));
        Assert.Equal(2, added.Outfits["sleep"].Count);
        Assert.Empty(LookValidate.ValidateLook(added, FIXTURE).Issues);
    }

    [Fact]
    public void ClampsValues()
    {
        var look = Fresh();
        Assert.Equal(1, Edit(look, new LookEdit.Shape("weight", 7)).Person.Shape["weight"]);
        Assert.Equal(0, Edit(look, new LookEdit.Shape("weight", -1)).Person.Shape["weight"]);
        Assert.Equal(1, Edit(look, new LookEdit.Skin(Shade: 4)).Person.Skin.Shade);
        var shapes = Edit(look, new LookEdit.Shapes(Patch(("muscle", 2), ("hips", 0.3)), "body"));
        Assert.Equal(1, shapes.Person.Shape["muscle"]);
        Assert.Equal(0.3, shapes.Person.Shape["hips"]);
        Assert.Equal(0.5, shapes.Person.Shape["weight"]);
        Assert.Same(look, Edit(look, new LookEdit.Skin(Tone: "not a colour")));
    }

    [Fact]
    public void ReDefaultsOnlyUntouchedOccasionsOnAFrameChange()
    {
        var look = Fresh();
        var touched = new HashSet<string> { "outfits.party", "outfits.everyday.everyday-1.wear.top" };
        var next = Edit(look, new LookEdit.Frame("masculine", touched));
        Assert.Equal("masculine", next.Person.Frame);
        Assert.Equal("masculine", next.Person.WearPref);
        Assert.Same(look.Outfits["party"], next.Outfits["party"]);
        Assert.Same(look.Outfits["everyday"], next.Outfits["everyday"]);
        Assert.NotSame(look.Outfits["formal"], next.Outfits["formal"]);
        Assert.Equal(look.Outfits["formal"][0].Id, next.Outfits["formal"][0].Id);
        Assert.Same(look.Person.Shape, next.Person.Shape);
        Assert.Empty(LookValidate.ValidateLook(next, FIXTURE).Issues);
    }

    [Fact]
    public void AppliesAStyledLookWithoutTouchingShapeSkinEyesPiercingsOrTattoos()
    {
        var look = Edit(Fresh(), new LookEdit.TattooAt("nape", new Tattoo { Id = "tattoo.fixture-rose", Amount = 0.8, Scale = 1, Turn = 0 }));
        var styled = new StyledLook
        {
            Id = "s", Label = "Market morning", Moods = new() { "casual" },
            Hair = P("hair.bob"), HairColor = new HairColor { Base = "#8a5a2e" },
            Makeup = new OrderedMap<Layer> { ["blush"] = new Layer { Id = "makeup.blush", Amount = 0.2 } },
            Outfits = new OrderedMap<OutfitPart> { ["everyday"] = new OutfitPart { Wear = new OrderedMap<Pick> { ["full"] = P("full.fixture-gown"), ["shoes"] = P("shoe.flats") } } },
        };
        var next = Edit(look, new LookEdit.Styled(styled, null));
        Assert.Equal("hair.bob", next.Person.Hair.Id);
        Assert.Equal("#8a5a2e", next.Person.HairColor.Base);
        Assert.Equal("full.fixture-gown", Ev(next).Wear.Get("full")?.Id);
        Assert.Equal("everyday-1", Ev(next).Id);
        foreach (var part in new object[] { next.Person.Shape, next.Person.Skin, next.Person.Eyes, next.Person.Piercings, next.Person.Tattoos, next.Person.Frame }.Zip(
                     new object[] { look.Person.Shape, look.Person.Skin, look.Person.Eyes, look.Person.Piercings, look.Person.Tattoos, look.Person.Frame }))
            Assert.Equal(LookCheck.Canon(part.Second), LookCheck.Canon(part.First));
    }

    [Fact]
    public void EditsColoursVariantsAndAmountsAtAnAddress()
    {
        var look = Edit(Fresh(), new LookEdit.Wear(AT, "top", P("top.fixture-tee")));
        look = Edit(look, new LookEdit.Colour(new SlotAddress("top", AT), "primary", "#00ff00"));
        look = Edit(look, new LookEdit.Variant(new SlotAddress("top", AT), "print", "dots"));
        var r = LookProject.WornLook(look, AT, FIXTURE);
        Assert.Equal("#00ff00", r.Top);
        Assert.Equal("dots", r.Print);
        Assert.Same(look, Edit(look, new LookEdit.Variant(new SlotAddress("top", AT), "print", "plaid")));
        Assert.Same(look, Edit(look, new LookEdit.Colour(new SlotAddress("top", AT), "metal", "#00ff00")));
        look = Edit(look, new LookEdit.Amount(new SlotAddress("lips", null), 0.9));
        Assert.Equal(0.9, look.Person.Makeup.Get("lips")?.Amount);
        var party = new Wearing { Occasion = "party", Outfit = look.Outfits["party"][0].Id };
        var over = Edit(look, new LookEdit.Amount(new SlotAddress("lips", party), 0.1));
        Assert.Equal(0.9, over.Person.Makeup.Get("lips")?.Amount);
        Assert.Equal(0.1, LookProject.WornLook(over, party, FIXTURE).LipTint);
        Assert.Equal(0.9, LookProject.WornLook(over, AT, FIXTURE).LipTint);
    }

    [Fact]
    public void HairOverridesPerOutfitAndNullClearsThem()
    {
        var look = Edit(Fresh(), new LookEdit.Hair(AT, P("hair.pony")));
        Assert.Equal("pony", LookProject.WornLook(look, AT, FIXTURE).Hair);
        look = Edit(look, new LookEdit.Hair(AT, null));
        Assert.Null(Ev(look).Hair);
        Assert.Equal("long", LookProject.WornLook(look, AT, FIXTURE).Hair);
    }

    [Fact]
    public void IsPureAndSharesUntouchedBranches()
    {
        var look = Fresh();
        var text = JsJson.Stringify(look);
        var next = Edit(look, new LookEdit.Shape("jaw", 0.2));
        Assert.NotSame(look, next);
        Assert.Same(look.Outfits, next.Outfits);
        Assert.Same(look.Person.Makeup, next.Person.Makeup);
        Assert.Same(look, Edit(look, new LookEdit.Shape("jaw", look.Person.Shape["jaw"])));
        var worn = Edit(look, new LookEdit.Wear(AT, "shoes", P("shoe.boots")));
        Assert.Same(look.Person, worn.Person);
        Assert.Same(look.Outfits["sleep"], worn.Outfits["sleep"]);
        Assert.Equal(text, JsJson.Stringify(look));
    }

    [Fact]
    public void ResetScopePutsAGroupBackToDefaults()
    {
        var look = Edit(Fresh(), new LookEdit.Shapes(Patch(("noseSize", 0.9), ("noseWidth", 0.1), ("weight", 0.9))));
        var reset = LookEdits.ResetScope(look, "nose");
        foreach (var key in ShapeKeys.ShapesIn("nose")) Assert.Equal(0.5, reset.Person.Shape[key]);
        Assert.Equal(0.9, reset.Person.Shape["weight"]);
        var body = LookEdits.ResetScope(look, "body");
        foreach (var key in ShapeKeys.BODY_KEYS) Assert.Equal(0.5, body.Person.Shape[key]);
    }

    [Fact]
    public void LimitsTattoosToTheBudget()
    {
        var look = Fresh();
        foreach (var zone in new[] { "upperArmL", "upperArmR", "forearmL", "forearmR", "handL", "handR", "chestL", "chestR", "ribsL" })
            look = Edit(look, new LookEdit.TattooAt(zone, new Tattoo { Id = "tattoo.fixture-rose", Amount = 1, Scale = 3, Turn = 0 }));
        Assert.Equal(8, look.Person.Tattoos.Count);
        Assert.Equal(1.5, look.Person.Tattoos.Get("upperArmL")?.Scale);
    }
}
