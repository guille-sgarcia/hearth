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
        Assert.False(TilePictures.Pictured("septum"));
        Assert.False(TilePictures.Pictured("earL"));
        Assert.False(TilePictures.Pictured("facialHair"));
        Assert.False(TilePictures.Pictured("top"));
    }
}
