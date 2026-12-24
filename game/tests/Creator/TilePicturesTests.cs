using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Creator.Fakes;

namespace Hearth.Core.Tests.Creator;

public class TilePicturesTests
{
    static (CreatorSession S, VMContext C) Open()
    {
        var members = new[] { FakeMember() };
        var s = new CreatorSession(members, cat: LookData.CATALOGUE);
        var c = new VMContext(LookData.CATALOGUE, false, null, members.Select((m) => (LookV2?)JsJson.CloneExact(m.Look)).ToList());
        return (s, c);
    }

    static Section.Tiles Tiles(CreatorSession s, VMContext c, string zone, string tab, string slot)
    {
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = zone, Tab = tab }));
        var vm = CreatorVM.BuildVM(s.Draft(), SessionFlags.Of(s), UiState.Initial(), c);
        return vm.Drawer.Sections.OfType<Section.Tiles>().FirstOrDefault((t) => t.Slot == slot)
            ?? throw new Xunit.Sdk.XunitException($"no tiles for {slot} in {zone}/{tab}: {string.Join(", ", vm.Drawer.Sections.Select((x) => x.Id))}");
    }

    static string Text(Hearth.Core.Sim.Appearance a, string key) => JsJson.Stringify(a.ToRender()[key]);

    [Fact]
    public void EachHairTileIsPicturedAsThePersonWearingThatStyle()
    {
        var (s, c) = Open();
        var tiles = Tiles(s, c, "hair", "hair", "hair");
        Assert.True(TilePictures.Pictured("hair"));
        Assert.Equal("hair", TilePictures.Framing("hair"));
        var (look, wearing, render) = s.Current();
        var keys = new HashSet<string>();
        foreach (var tile in tiles.List.Where((t) => !t.None && !t.Selected))
        {
            var with = TilePictures.LookWith(look, wearing, LookData.CATALOGUE, tiles.Choose(tile.Id));
            Assert.NotNull(with);
            var style = LookData.CATALOGUE.ById[tile.Id].Wear.First((kv) => kv.Key == "hair").Value;
            Assert.Equal(JsJson.Stringify(style), Text(with!, "hair"));
            // Everything else stays the person's own.
            Assert.Equal(Text(render, "skin"), Text(with!, "skin"));
            Assert.True(keys.Add(TilePictures.Key(with!, "hair")));
        }
        Assert.True(keys.Count >= 5);
        // The same look keys the same picture; another framing does not.
        Assert.Equal(TilePictures.Key(render, "hair"), TilePictures.Key(Hearth.Core.Sim.Appearance.FromRender(render.ToRender()), "hair"));
        Assert.NotEqual(TilePictures.Key(render, "hair"), TilePictures.Key(render, "face"));
    }

    [Fact]
    public void MakeupAndAccessoryTilesPictureWhatTheyPutOn()
    {
        var (s, c) = Open();
        var (look, wearing, _) = s.Current();
        void Check(string zone, string tab, string slot, string id, string key, Func<string, bool> on)
        {
            var tiles = Tiles(s, c, zone, tab, slot);
            var with = TilePictures.LookWith(look, wearing, LookData.CATALOGUE, tiles.Choose(id));
            Assert.NotNull(with);
            var value = Text(with!, key);
            Assert.True(on(value), $"{id}: {key} = {value}");
        }
        Check("makeup", "eyes", "liner", "makeup.liner-wing", "linerStyle", (v) => v == "\"wing\"");
        Check("extras", "glasses", "glasses", "glasses.cat", "glasses", (v) => v == "\"cat\"");
        Check("extras", "neck", "neck", "neck.pearls", "necklace", (v) => v == "\"pearls\"");
        // Slots the figure does not draw keep their glyphs.
        Assert.False(TilePictures.Pictured("wristL"));
        Assert.False(TilePictures.Pictured("tattoo"));
        // What it draws now is pictured, and each choice has a picture of its own.
        Check("extras", "hat", "hat", "hat.brim", "hat", (v) => v == "\"brim\"");
        Check("extras", "piercings", "septum", "pierce.septum-ring", "septum", (v) => v == "\"ring\"");
        Check("makeup", "paint", "paint", "makeup.paint-stars", "faceArt", (v) => v == "\"stars\"");
        foreach (var slot in new[] { "facialHair", "paint", "hat", "noseL", "noseR", "septum", "browL", "browR", "lip", "earUpL", "earUpR", "earL", "earR" })
            Assert.True(TilePictures.Pictured(slot), slot);
    }

    [Fact]
    public void ClothesAreKeyedByWhatTheirPictureShows()
    {
        var (s, c) = Open();
        var (look, wearing, render) = s.Current();
        foreach (var (tab, slot) in new[] { ("top", "top"), ("bottom", "bottom"), ("shoes", "shoes") })
        {
            var tiles = Tiles(s, c, "clothes", tab, slot);
            var framing = TilePictures.Framing(slot)!;
            var keys = tiles.List.Where((t) => !t.None && !t.Planned && !t.Selected)
                .Select((t) => TilePictures.Key(TilePictures.LookWith(look, wearing, LookData.CATALOGUE, tiles.Choose(t.Id))!, framing)).ToList();
            Assert.True(keys.Count >= 2, slot);
            Assert.Equal(keys.Count, keys.Distinct().Count());
            // New lipstick leaves every garment's picture as it was; a new skin or build does not.
            Assert.Equal(TilePictures.Key(render, framing), TilePictures.Key(With(render, "lipColor", "#112233"), framing));
            Assert.NotEqual(TilePictures.Key(render, framing), TilePictures.Key(With(render, "skin", "#4a2f22"), framing));
            Assert.NotEqual(TilePictures.Key(render, framing), TilePictures.Key(With(render, "weight", 0.9), framing));
        }
        Assert.NotEqual(TilePictures.Key(render, "face"), TilePictures.Key(With(render, "lipColor", "#112233"), "face"));
    }

    [Fact]
    public void EveryBeardHatPiercingAndFaceArtHasItsOwnPicture()
    {
        var (s, c) = Open();
        var (look, wearing, _) = s.Current();
        foreach (var (zone, tab, slot) in new[] { ("hair", "facialHair", "facialHair"), ("extras", "hat", "hat"), ("extras", "piercings", "noseL"), ("extras", "piercings", "lip"), ("makeup", "paint", "paint") })
        {
            var tiles = Tiles(s, c, zone, tab, slot);
            var keys = tiles.List.Where((t) => !t.None && !t.Planned && !t.Selected)
                .Select((t) => TilePictures.Key(TilePictures.LookWith(look, wearing, LookData.CATALOGUE, tiles.Choose(t.Id))!, TilePictures.Framing(slot)!)).ToList();
            Assert.True(keys.Count >= 2, slot);
            Assert.Equal(keys.Count, keys.Distinct().Count());
        }
    }

    static Hearth.Core.Sim.Appearance With(Hearth.Core.Sim.Appearance look, string key, object value)
    {
        var next = Hearth.Core.Sim.Appearance.FromRender(look.ToRender());
        next.Set(key, value);
        return next;
    }

    [Fact]
    public void AnEarringIsPicturedOnlyWhenTheFigureDrawsIt()
    {
        var (s, _) = Open();
        var render = s.Current().Render;
        Assert.Null(TilePictures.Shown(With(render, "earrings", "none"), "earL", "ear"));
        // Worn, it is shown with long hair tied back off the ear.
        var shown = TilePictures.Shown(With(With(render, "earrings", "hoops"), "hair", "long"), "earL", "ear");
        Assert.Equal("\"tie\"", Text(shown!, "hair"));
    }

    [Fact]
    public void EachEarIsPicturedByWhatItWears()
    {
        var (s, _) = Open();
        var render = With(With(s.Current().Render, "earrings", "none"), "earL", "drop");
        render = With(render, "earR", "none");
        Assert.NotNull(TilePictures.Shown(render, "earL", TilePictures.Framing("earL")!));
        Assert.Null(TilePictures.Shown(render, "earR", TilePictures.Framing("earR")!));
        Assert.NotEqual(TilePictures.Framing("earL"), TilePictures.Framing("earR"));
        // A ring at the top of the ear needs the hair off it too.
        Assert.Equal("\"tie\"", Text(TilePictures.Shown(With(render, "hair", "long"), "earUpR", TilePictures.Framing("earUpR")!)!, "hair"));
    }

    [Fact]
    public void PresetsAndSavedLooksArePicturedOnThePerson()
    {
        var (s, c) = Open();
        var (look, wearing, render) = s.Current();
        s.Dispatch(new Op.ViewOp(new ViewPatch { Zone = "body", Tab = "presets" }));
        var vm = CreatorVM.BuildVM(s.Draft(), SessionFlags.Of(s), UiState.Initial(), c with { Presets = CreatorPresets.Game() });
        Assert.Contains(vm.Drawer.Sections, (x) => x is Section.Presets { List.Count: > 3 });
        foreach (var pr in vm.Drawer.Sections.OfType<Section.Presets>())
        {
            Assert.Equal("full", TilePictures.PresetFraming(pr.Id));
            foreach (var p in pr.List.Where((p) => !p.Selected))
            {
                var with = TilePictures.LookWith(look, wearing, LookData.CATALOGUE, pr.Choose(p.Id));
                Assert.NotNull(with);
                Assert.Equal(Text(render, "topStyle"), Text(with!, "topStyle"));
            }
        }
        // An outfit saved for another occasion is pictured worn, and nothing about the person moves.
        var saved = new SavedLook { Kind = "outfit", Id = "x", Name = "x", Occasion = "formal", Outfit = OutfitPart.Of(look.Outfits.Get(wearing.Occasion)![0]) };
        var worn = TilePictures.LookWith(look, wearing, LookData.CATALOGUE, saved);
        Assert.NotNull(worn);
        Assert.Equal(Text(render, "topStyle"), Text(worn!, "topStyle"));
    }
}
