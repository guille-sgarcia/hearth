using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Creator.Fakes;

namespace Hearth.Core.Tests.Creator;

/// <summary>Helpers shared by the viewmodel suites (the TS tests' ctx, vmOf, run, go and find).</summary>
static class Vm
{
    public static VMContext Ctx(IReadOnlyList<Member> members, bool dev = false, Catalogue? cat = null, CreatorPresets? presets = null) =>
        new(cat ?? HarnessFixture.FIXTURE_CATALOGUE, dev, presets ?? HarnessFixture.FIXTURE_PRESETS, members.Select((m) => (LookV2?)JsJson.CloneExact(m.Look)).ToList());

    public static ShellVM Of(ISession s, UiState? ui = null, VMContext? c = null) =>
        CreatorVM.BuildVM(s.Draft(), SessionFlags.Of(s), ui ?? UiState.Initial(), c ?? Ctx(s.Draft().Members));

    /// <summary>The TS harness's run: the view first, then the ops (several as one group).</summary>
    public static void Run(ISession s, VmAction a)
    {
        if (a.View != null) s.Dispatch(new Op.ViewOp(a.View));
        var ops = a.Ops ?? Array.Empty<Op>();
        foreach (var op in ops) s.Dispatch(op, ops.Count > 1 ? "multi" : null);
        s.EndGroup();
    }

    public static ShellVM Go(ISession s, string zone, string tab)
    {
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = zone, Tab = tab }));
        return Of(s);
    }

    public static TSec Find<TSec>(ShellVM vm, string? id = null) where TSec : Section =>
        vm.Drawer.Sections.OfType<TSec>().FirstOrDefault((x) => id == null || x.Id == id)
        ?? throw new Xunit.Sdk.XunitException($"no {typeof(TSec).Name} {id} in {vm.Drawer.Zone}/{vm.Drawer.Tab}: {string.Join(", ", vm.Drawer.Sections.Select((x) => x.Id))}");

    public static LookEdit EditOf(Op op) => Assert.IsType<Op.Edit>(op).Value;
}

/// <summary>test/creator-viewmodel.test.ts.</summary>
public class CreatorViewModelTests
{
    static FakeSession Session(params Member[] members) => new(members.Length > 0 ? members : null);
    static Wearing At(string o, string id) => new() { Occasion = o, Outfit = id };

    [Fact]
    public void BuildsADrawerForEveryZoneAndVisibleTabWithoutThrowing()
    {
        foreach (var frame in new[] { "feminine", "masculine" })
        {
            foreach (var dev in new[] { false, true })
            {
                var s = Session(FakeMember("Ada", "Marsh", frame));
                foreach (var zone in Zones.ZONES)
                {
                    foreach (var tab in CreatorVM.TABS[zone])
                    {
                        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = zone, Tab = tab.Id }));
                        var vm = Vm.Of(s, null, Vm.Ctx(s.Draft().Members, dev));
                        Assert.Equal(zone, vm.Drawer.Zone);
                        Assert.NotEmpty(vm.Tabs);
                        Assert.Single(vm.Tabs, (t) => t.Selected);
                        Assert.NotEmpty(vm.Drawer.Sections);
                    }
                }
            }
        }
    }

    [Fact]
    public void BodyShapeHasThePadHeightAndProportionsAndOnePadReleaseIsOneEdit()
    {
        var s = Session();
        var vm = Vm.Go(s, "body", "build");
        var pad = Vm.Find<Section.Pad>(vm);
        Assert.Equal(s.Draft().Members[0].Look.Person.Shape["weight"], pad.X.Value);
        Assert.Contains(vm.Drawer.Sections, (x) => x is Section.Sliders sl && sl.Rows.Any((r) => r.Key == "height"));
        var prop = Vm.Find<Section.Sliders>(vm, "sl:proportions");
        Assert.Equal(new[] { "shoulders", "chest", "waist", "hips", "legs" }, prop.Rows.Select((r) => r.Key));
        Assert.Equal(0.9, pad.Preview(0.9, 0.8).Person.Shape["weight"]);
        Vm.Run(s, pad.Set(0.9, 0.8));
        Assert.Single(s.Ops, (o) => o.Op is Op.Edit);
        Assert.Equal(0.8, s.Current().Look.Person.Shape["muscle"]);
        Assert.True(Vm.Of(s).Top.CanUndo);
    }

    [Fact]
    public void UndoAndRedoFlagsFollowTheSession()
    {
        var s = Session();
        var vm = Vm.Of(s);
        Assert.False(vm.Top.CanUndo);
        Assert.False(vm.Top.CanRedo);
        Vm.Run(s, Vm.Find<Section.Sliders>(Vm.Go(s, "body", "build"), "sl:stature").Rows[0].Set(0.8));
        vm = Vm.Of(s);
        Assert.True(vm.Top.CanUndo);
        Assert.Contains("shape", vm.Top.UndoTitle);
        s.Undo();
        vm = Vm.Of(s);
        Assert.False(vm.Top.CanUndo);
        Assert.True(vm.Top.CanRedo);
    }

    [Fact]
    public void TheSelectedTileMatchesTheDraftAndChoosingAnotherDispatchesAWearEdit()
    {
        var s = Session();
        var vm = Vm.Go(s, "clothes", "top");
        var tiles = Vm.Find<Section.Tiles>(vm, "tiles:top");
        Assert.Equal(new[] { "top.tee" }, tiles.List.Where((t) => t.Selected).Select((t) => t.Id));
        var a = tiles.Choose("top.hoodie");
        Assert.Single(a.Ops!);
        var wear = Assert.IsType<LookEdit.Wear>(Vm.EditOf(a.Ops![0]));
        Assert.Equal("top", wear.Slot);
        Assert.Equal("top.hoodie", wear.Pick?.Id);
        Assert.True(tiles.Choose("top.tee").IsEmpty);
    }

    [Fact]
    public void TheSelectedSwatchMatchesTheItemColourAndACustomHexShowsAsCustom()
    {
        var look = FakeLook();
        var pal = HarnessFixture.FIXTURE_CATALOGUE.Sets["cloth"][2].Hex;
        look.Outfits["everyday"][0].Wear["top"] = new Pick { Id = "top.tee", C = new OrderedMap<string> { ["primary"] = pal.ToUpperInvariant() } };
        var s = Session(FakeMember() with { Look = look });
        var row = Vm.Find<Section.Swatches>(Vm.Go(s, "clothes", "top"), "swatch:top:primary");
        Assert.False(row.Custom);
        Assert.Equal(new[] { pal }, row.List.Where((x) => x.Selected).Select((x) => x.Hex));
        var look2 = FakeLook();
        look2.Outfits["everyday"][0].Wear["top"] = new Pick { Id = "top.tee", C = new OrderedMap<string> { ["primary"] = "#123456" } };
        var s2 = Session(FakeMember() with { Look = look2 });
        row = Vm.Find<Section.Swatches>(Vm.Go(s2, "clothes", "top"), "swatch:top:primary");
        Assert.True(row.Custom);
        Assert.Equal("#123456", row.Value);
        Assert.DoesNotContain(row.List, (x) => x.Selected);
        var colour = Assert.IsType<LookEdit.Colour>(Vm.EditOf(row.Choose("#abcdef").Ops![0]));
        Assert.Equal("#abcdef", colour.Hex);
    }

    [Fact]
    public void HairColourStaysOneSharedRowAndACustomHexIsCustom()
    {
        var s = Session();
        Vm.Run(s, VmAction.Of(new Op.Edit(new LookEdit.HairColor(Base: "#b5522a"))));
        var row = Vm.Find<Section.Swatches>(Vm.Go(s, "hair", "hair"), "swatch:hair");
        Assert.Equal("#b5522a", row.List.First((x) => x.Selected).Hex);
        Vm.Run(s, Vm.Find<Section.Tiles>(Vm.Of(s), "tiles:hair").Choose("hair.bob"));
        row = Vm.Find<Section.Swatches>(Vm.Of(s), "swatch:hair");
        Assert.Equal("#b5522a", row.Value);
        Vm.Run(s, row.Choose("#ff00aa"));
        Assert.True(Vm.Find<Section.Swatches>(Vm.Of(s), "swatch:hair").Custom);
    }

    [Fact]
    public void PlannedItemsAreHiddenWithoutDevModeAndShownMarkedWithIt()
    {
        var s = Session();
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "clothes", Tab = "full" }));
        var off = Vm.Find<Section.Tiles>(Vm.Of(s), "tiles:full");
        Assert.DoesNotContain("full.jumpsuit", off.List.Select((t) => t.Id));
        var on = Vm.Find<Section.Tiles>(Vm.Of(s, null, Vm.Ctx(s.Draft().Members, dev: true)), "tiles:full");
        Assert.True(on.List.First((t) => t.Id == "full.jumpsuit").Planned);
        // a planned variant option is hidden too
        s.Dispatch(new Op.ViewOp(new ViewPatch { Tab = "top" }));
        Assert.DoesNotContain(Vm.Of(s).Drawer.Sections, (x) => x.Id == "variant:top:sleeve");
    }

    [Fact]
    public void BustIsHiddenOnTheMasculineFrame()
    {
        var fem = Session(FakeMember("Ada", "Marsh", "feminine"));
        var masc = Session(FakeMember("Ben", "Marsh", "masculine"));
        var devF = Vm.Of(fem, null, Vm.Ctx(fem.Draft().Members, dev: true));
        var devM = Vm.Of(masc, null, Vm.Ctx(masc.Draft().Members, dev: true));
        Assert.Contains("bust", devF.Tabs.Select((t) => t.Id));
        Assert.DoesNotContain("bust", devM.Tabs.Select((t) => t.Id));
        Assert.Contains("arms", devM.Tabs.Select((t) => t.Id));
        // without dev, keys that are not live are hidden (neck length is tier C and still not live)
        Assert.Equal(new[] { "neckWidth" }, CreatorVM.VisibleShapes(new[] { "neckWidth", "neckLength" }, "masculine", false));
        Assert.Equal(new[] { "neckWidth", "neckLength" }, CreatorVM.VisibleShapes(new[] { "neckWidth", "neckLength" }, "masculine", true));
        Assert.Contains("arms", Vm.Of(masc).Tabs.Select((t) => t.Id));
        // torso sliders never list a bust key on the masculine frame
        masc.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "body", Tab = "torso" }));
        var rows = Vm.Find<Section.Sliders>(Vm.Of(masc, null, Vm.Ctx(masc.Draft().Members, dev: true))).Rows;
        Assert.All(rows, (r) => Assert.Null(ShapeKeys.SHAPE_DEF[r.Key].Frames));
    }

    [Fact]
    public void TheOccasionStripShowsEveryOccasionAndItsOutfitsWithAddDeleteLimits()
    {
        var s = Session();
        var vm = Vm.Go(s, "clothes", "overview");
        var strip = vm.Strip!;
        Assert.Equal(new[] { "everyday", "formal", "active", "sleep", "party", "swim" }, strip.Occasions.Select((o) => o.Id));
        Assert.Equal("everyday", strip.Occasions.First((o) => o.Selected).Id);
        Assert.Equal(1, strip.Current.Count);
        Assert.False(strip.CanDelete);
        Assert.True(strip.CanAdd);
        Assert.True(strip.IsDefault);
        var a = strip.Select("party", null);
        Assert.Equal(new ViewPatch { Occasion = "party", Outfit = "party-1" }, a.View);
        Vm.Run(s, a);
        vm = Vm.Of(s);
        Assert.Equal("party", vm.Strip!.Current.Occasion);
        var add = vm.Strip!.Add("copy", 7);
        Assert.Equal("party", add.SelectNew);
        Assert.Equal("party-1", Assert.IsType<LookEdit.OutfitAdd>(Vm.EditOf(add.Ops![0])).Source);
        Assert.True(vm.Strip!.Remove().IsEmpty);   // the last outfit cannot go
        Assert.Equal(new ViewPatch { Occasion = "swim", Outfit = "swim-1" }, vm.Strip!.Step(1).View);
        Assert.Equal(new ViewPatch { Occasion = "sleep", Outfit = "sleep-1" }, vm.Strip!.Step(-1).View);
        // body zones hide the strip
        Assert.Null(Vm.Go(s, "body", "build").Strip);
        // hair shows it only for "this outfit"
        Assert.Null(Vm.Go(s, "hair", "hair").Strip);
        s.Dispatch(new Op.ViewOp(new ViewPatch { Scope = "outfit" }));
        Assert.NotNull(Vm.Of(s).Strip);
    }

    [Fact]
    public void AStripWithSeveralOutfitsCanDeleteAndMakeDefault()
    {
        var look = FakeLook();
        var second = JsJson.CloneExact(look.Outfits["everyday"][0]);
        second.Id = "everyday-2";
        second.Name = "Weekend";
        look.Outfits["everyday"].Add(second);
        var s = Session(FakeMember() with { Look = look, Wearing = At("everyday", "everyday-2") });
        var strip = Vm.Go(s, "clothes", "top").Strip!;
        Assert.Equal(new StripCurrentVM("everyday", "everyday-2", "Weekend", 1, 2), strip.Current);
        Assert.True(strip.CanDelete);
        Assert.False(strip.IsDefault);
        Assert.Equal(new ViewPatch { Outfit = "everyday-1" }, strip.Remove().View);
        Assert.Equal(0, Assert.IsType<LookEdit.OutfitMove>(Vm.EditOf(strip.MakeDefault().Ops![0])).To);
    }

    [Fact]
    public void AFullBodyPieceMarksTopsAsReplaced()
    {
        var look = FakeLook();
        look.Outfits["everyday"][0].Wear = new OrderedMap<Pick> { ["full"] = new Pick { Id = "full.day-dress" }, ["shoes"] = new Pick { Id = "shoe.flats" } };
        var s = Session(FakeMember() with { Look = look });
        var vm = Vm.Go(s, "clothes", "top");
        Assert.Contains("full-body", Vm.Find<Section.Note>(vm, "note:full").Text);
        Assert.DoesNotContain(Vm.Find<Section.Tiles>(vm, "tiles:top").List, (t) => t.Selected);
        var dress = Vm.Find<Section.Tiles>(Vm.Go(s, "clothes", "full"), "tiles:full");
        Assert.Equal("full.day-dress", dress.List.First((t) => t.Selected).Id);
        // three channels → a channel switcher
        Assert.Contains(Vm.Of(s).Drawer.Sections, (x) => x.Id == "channel:full");
    }

    [Fact]
    public void EarringsOnBothSidesDispatchALeftAndAMirroredRightEdit()
    {
        var s = Session();
        var vm = Vm.Go(s, "extras", "ears");
        var tiles = Vm.Find<Section.Tiles>(vm, "tiles:earL");
        var a = tiles.Choose("ear.hoop");
        Assert.Equal(new[] { "earL:ear.hoop", "earR:ear.hoop.r" }, a.Ops!.Select((o) => Vm.EditOf(o) is LookEdit.Acc acc ? $"{acc.Slot}:{acc.Pick?.Id}" : "?"));
        var ui = UiState.Initial() with { Sides = new OrderedMap<string> { ["earL"] = "right" } };
        var right = Vm.Find<Section.Tiles>(Vm.Of(s, ui), "tiles:earR");
        Assert.Single(right.Choose("ear.stud.r").Ops!);
    }

    [Fact]
    public void TheShuffleMenuLeavesLockedPartsOut()
    {
        var s = Session();
        var ui = UiState.Initial() with { Locks = new[] { "hair" } };
        var vm = Vm.Of(s, ui);
        var hair = vm.Shuffle.Parts.First((p) => p.Id == "hair");
        Assert.True(hair.Locked);
        Assert.False(hair.On);
        var op = Assert.IsType<Op.Randomize>(vm.Shuffle.Run(5).Ops![0]);
        Assert.DoesNotContain("hair", op.Parts);
        Assert.Contains("body", op.Parts);
        // the drawer padlock toggles the part
        var hairVm = Vm.Go(s, "hair", "hair");
        Assert.Equal("hair", hairVm.Drawer.Part);
        Assert.Equal(new[] { "hair" }, hairVm.Drawer.ToggleLock!.Ui!.Locks);
    }

    [Fact]
    public void SectionResetPutsOnlyThatPartBack()
    {
        var s = Session();
        var c = Vm.Ctx(s.Draft().Members);
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "body", Tab = "build" }));
        Assert.False(Vm.Of(s, null, c).Drawer.CanReset);
        Vm.Run(s, VmAction.Of(new Op.Edit(new LookEdit.Shape("weight", 0.95)), new Op.Edit(new LookEdit.Shape("jaw", 0.1))));
        var vm = Vm.Of(s, null, c);
        Assert.True(vm.Drawer.CanReset);
        Vm.Run(s, vm.Drawer.Reset!);
        var shape = s.Current().Look.Person.Shape;
        Assert.Equal(c.Initial[0]!.Person.Shape["weight"], shape["weight"]);
        Assert.Equal(0.1, shape["jaw"]);
        var back = CreatorVM.ResetPart(s.Current().Look, c.Initial[0]!, "face", At("everyday", "everyday-1"));
        Assert.Equal(c.Initial[0]!.Person.Shape["jaw"], back.Person.Shape["jaw"]);
    }

    [Fact]
    public void PresetsMarkTheMatchingPresetAndDispatchAScopedPatch()
    {
        var s = Session();
        var pre = Vm.Find<Section.Presets>(Vm.Go(s, "body", "presets"));
        Assert.Contains("body.curvy", pre.List.Select((p) => p.Id));
        var a = pre.Choose("body.athletic");
        Assert.Equal("body", Assert.IsType<LookEdit.Shapes>(Vm.EditOf(a.Ops![0])).Reset);
        Vm.Run(s, a);
        Assert.Equal("body.athletic", Vm.Find<Section.Presets>(Vm.Of(s)).List.First((p) => p.Selected).Id);
        // feminine-only presets are hidden on the other frame
        var m = Session(FakeMember("Ben", "Marsh", "masculine"));
        Assert.DoesNotContain("body.curvy", Vm.Find<Section.Presets>(Vm.Go(m, "body", "presets")).List.Select((p) => p.Id));
        // feature presets on a face tab touch only their group
        var nose = Vm.Find<Section.Presets>(Vm.Go(s, "face", "nose"));
        Assert.Equal("nose", Assert.IsType<LookEdit.Shapes>(Vm.EditOf(nose.Choose("nose.button").Ops![0])).Reset);
    }

    [Fact]
    public void ZonesJumpTheCameraToTheirFramingAndRememberTheirLastTab()
    {
        Assert.Equal("head", CreatorVM.FramingFor("face", "nose"));
        Assert.Equal("feet", CreatorVM.FramingFor("clothes", "shoes"));
        Assert.Equal("hands", CreatorVM.FramingFor("extras", "rings"));
        Assert.Equal("legs", CreatorVM.FramingFor("body", "legs"));
        var s = Session();
        var a = Vm.Of(s).GoZone("face");
        Assert.Equal("face", a.View!.Zone);
        Assert.Equal("head", a.View!.Framing);
        var ui = UiState.Initial() with { LastTab = new OrderedMap<string> { ["clothes"] = "shoes" } };
        var v = Vm.Of(s, ui).GoZone("clothes").View!;
        Assert.Equal("shoes", v.Tab);
        Assert.Equal("feet", v.Framing);
    }

    [Fact]
    public void FrameTogglePassesTheSessionsTouchedKeysAndNamesApplyOnce()
    {
        var s = Session();
        Vm.Run(s, VmAction.Of(new Op.Edit(new LookEdit.Shape("weight", 0.2))));
        var vm = Vm.Of(s);
        var frame = Assert.IsType<LookEdit.Frame>(Vm.EditOf(vm.Top.SetFrame("masculine").Ops![0]));
        Assert.Contains("weight", frame.Touched);
        Assert.True(vm.Top.SetFrame("feminine").IsEmpty);
        Assert.True(vm.Top.SetName("Ada", "Marsh").IsEmpty);
        Assert.Equal(new Op[] { new Op.Name("Bea", "Marsh") }, vm.Top.SetName(" Bea ", "").Ops);
        var m0 = vm.Top.Members[0];
        Assert.Equal("AM", m0.Initials);
        Assert.True(m0.Selected);
        Assert.True(m0.IsNew);
    }

    [Fact]
    public void TattoosTheBodyMapPicksAZoneADesignPlacesItTheCapIsRespected()
    {
        var s = Session(FakeMember());
        var c = Vm.Ctx(s.Draft().Members, dev: true);
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "skin", Tab = "tattoo" }));
        Assert.Equal(20, Vm.Find<Section.Bodymap>(Vm.Of(s, null, c)).Regions.Count);
        var ui = UiState.Initial() with { TattooZone = "calfL" };
        var tiles = Vm.Find<Section.Tiles>(Vm.Of(s, ui, c), "tiles:tattoo");
        Assert.Equal("calfL", Assert.IsType<LookEdit.TattooAt>(Vm.EditOf(tiles.Choose("tattoo.vine").Ops![0])).Zone);
        var full = FakeLook();
        foreach (var z in new[] { "upperArmL", "upperArmR", "forearmL", "forearmR", "handL", "handR", "chestL", "chestR" })
            full.Person.Tattoos[z] = new Tattoo { Id = "tattoo.vine", Amount = 1, Scale = 1, Turn = 0 };
        var s2 = Session(FakeMember() with { Look = full });
        s2.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "skin", Tab = "tattoo" }));
        var t2 = Vm.Find<Section.Tiles>(Vm.Of(s2, ui, Vm.Ctx(s2.Draft().Members, dev: true)), "tiles:tattoo");
        Assert.True(t2.List.First((t) => t.Id == "tattoo.vine").Disabled);
        Assert.True(t2.Choose("tattoo.vine").IsEmpty);
    }

    [Fact]
    public void FiltersToggleWithinGroupsAndTheHairGridNarrowsByFacet()
    {
        var f = CreatorVM.ToggleFilter(FilterState.EMPTY, "facet", "curly");
        Assert.Equal(new[] { "curly" }, f.Facets);
        f = CreatorVM.ToggleFilter(f, "facet", "curly");
        Assert.Empty(f.Facets);
        Assert.Equal("fem", CreatorVM.ToggleFilter(FilterState.EMPTY, "lean", "fem").Lean);
        var s = Session();
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "hair", Tab = "hair" }));
        var ui = UiState.Initial() with { Filters = FilterState.EMPTY with { Facets = new[] { "short" } } };
        var vm = Vm.Of(s, ui);
        Assert.True(vm.Drawer.Filters!.Groups[0].Options.First((o) => o.Id == "short").On);
        var ids = Vm.Find<Section.Tiles>(vm, "tiles:hair").List.Select((t) => t.Id).ToList();
        Assert.Contains("hair.crop", ids);
        Assert.DoesNotContain("hair.long", ids);
        var text = Vm.Find<Section.Tiles>(Vm.Of(s, UiState.Initial() with { Filters = FilterState.EMPTY with { Text = "curl" } }), "tiles:hair").List.Select((t) => t.Id);
        Assert.Equal(new[] { "hair.curls" }, text);
    }

    [Fact]
    public void LibraryEntriesBecomeTheRightOps()
    {
        var look = FakeLook();
        var at = At("party", "party-1");
        var person = new SavedLook { Kind = "person", Id = "a", Name = "A", Look = look };
        Assert.IsType<LookEdit.Replace>(Vm.EditOf(CreatorVM.ApplySavedOp(person, look, at)!));
        Assert.IsType<Op.MemberOp>(CreatorVM.ApplySavedOp(person, look, at, true));
        var outfit = new SavedLook { Kind = "outfit", Id = "b", Name = "B", Occasion = "party", Outfit = new OutfitPart() };
        Assert.Equal("party-1", Assert.IsType<LookEdit.OutfitPut>(Vm.EditOf(CreatorVM.ApplySavedOp(outfit, look, at)!)).ReplaceId);
    }
}
