using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Tests.Sim.Look.LookFixture;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>
/// The C# look modules against the TypeScript, value for value (fixture written by
/// game/tools/look-modules-fixture.ts): random looks, re-rolls, children, frame edits, filters,
/// colours and library text.
/// </summary>
public class LookModulesTests
{
    static readonly Lazy<JsonElement> DATA = new(() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", "look-modules.json"))).RootElement);

    static JsonElement Data(string name) => DATA.Value.GetProperty(name);

    static readonly Catalogue CAT = LookData.CATALOGUE;
    static readonly Wearing AT = new() { Occasion = "everyday", Outfit = "everyday-1" };

    static void Same(JsonElement expected, object? actual)
    {
        var want = expected.GetRawText();
        var got = actual == null ? "null" : JsonSerializer.Serialize(actual, actual.GetType(), JsJson.Options);
        if (want == got) return;
        Assert.Null(SaveTests.FirstDifference(want, got));
        Assert.Equal(want, got);
    }

    static List<LookV2> RandomLooks() => Enumerable.Range(1, 8).Select((seed) => LookRandom.RandomLook(CAT, Stream(seed))).ToList();

    [Fact]
    public void RandomLooksMatchTheTypeScript()
    {
        var looks = RandomLooks();
        for (var i = 0; i < looks.Count; i++) Same(Data("randomLooks")[i], looks[i]);
        Same(Data("masculine"), LookRandom.RandomLook(CAT, Stream(3), "masculine"));
    }

    [Fact]
    public void RerollsMatchTheTypeScript()
    {
        var looks = RandomLooks();
        for (var i = 0; i < LookRandom.RANDOM_PARTS.Length; i++)
        {
            var part = LookRandom.RANDOM_PARTS[i];
            Same(Data("rerolled")[i], LookRandom.Randomize(looks[0], new HashSet<string> { part }, AT, CAT, Stream(100)));
        }
        Same(Data("everything"), LookRandom.Randomize(LookDefaults.NewLook("feminine", CAT, Stream(2)), new HashSet<string>(LookRandom.RANDOM_PARTS),
            new Wearing { Occasion = "party", Outfit = "party-1" }, CAT, Stream(9)));
        Same(Data("planned"), LookRandom.Randomize(LookDefaults.NewLook("masculine", CAT, Stream(4)), new HashSet<string>(LookRandom.RANDOM_PARTS), AT, CAT, Stream(4), false));
        Same(Data("kept"), LookRandom.Randomize(looks[1], new HashSet<string> { "face", "outfits", "accessories", "currentOutfit" }, AT, CAT, Stream(12), true,
            new HashSet<string> { "eyeShape", "currentOutfit" }));
        Same(Data("eyeShape"), LookRandom.Randomize(looks[2], new HashSet<string> { "eyeShape" }, AT, CAT, Stream(13)));
    }

    [Fact]
    public void ChildrenAndRandomPicksMatchTheTypeScript()
    {
        var looks = RandomLooks();
        Same(Data("child"), Genetics.ChildOf(looks[0].Person, looks[1].Person, CAT, Stream(4)));
        Same(Data("childM"), Genetics.ChildOf(looks[2].Person, looks[3].Person, CAT, Stream(5), "masculine"));
        var picks = new[] { 1, 2, 3, 4, 5 }.SelectMany((seed) => new[]
        {
            LookRandom.RandomPick("top", looks[0].Person, "everyday", CAT, Stream(seed)),
            LookRandom.RandomPick("neck", looks[1].Person, "party", CAT, Stream(seed)),
            LookRandom.RandomPick("hair", looks[2].Person, "formal", CAT, Stream(seed)),
        }).ToList();
        for (var i = 0; i < picks.Count; i++) Same(Data("picks")[i], picks[i]);
    }

    [Fact]
    public void FrameChangesAndAddedOutfitsMatchTheTypeScript()
    {
        Same(Data("framed"), LookEdits.EditLook(LookDefaults.NewLook("feminine", CAT, Stream(5)),
            new LookEdit.Frame("masculine", new HashSet<string> { "outfits.party" }), CAT));
        Same(Data("added"), LookEdits.EditLook(LookDefaults.NewLook("feminine", CAT, Stream(6)), new LookEdit.OutfitAdd("formal", "default", Stream(7)), CAT));
    }

    [Fact]
    public void FiltersMatchTheTypeScript()
    {
        var queries = new[]
        {
            new ItemQuery { Slot = "top", LiveOnly = true },
            new ItemQuery { Slot = "top", Occasion = "formal", Everything = true, LiveOnly = true },
            new ItemQuery { Slot = "top", Occasion = "party", LiveOnly = false },
            new ItemQuery { Slot = "hair", LiveOnly = true, Text = "hat" },
            new ItemQuery { Slot = "hair", Facets = new[] { "short", "curly" }, Lean = "masc", LiveOnly = true },
            new ItemQuery { Slot = "bottom", Family = "blue", LiveOnly = false },
            new ItemQuery { Slot = "shoes", Occasion = "sleep", Everything = true, LiveOnly = true },
            new ItemQuery { Slot = "earL", Moods = new[] { "bold", "classic" }, LiveOnly = false },
        };
        for (var i = 0; i < queries.Length; i++)
        {
            Same(Data("filters")[i].GetProperty("ids"), LookFilter.FilterItems(CAT, queries[i]).Select((x) => x.Id).ToList());
            Same(Data("filters")[i].GetProperty("counts"), LookFilter.FacetCounts(CAT, queries[i]));
        }
    }

    [Fact]
    public void ColoursMatchTheTypeScript()
    {
        var c = Data("colours");
        Assert.Equal(c.GetProperty("rgb").GetString(), LookColour.RgbToHex(0.2, 0.55, 0.999));
        Same(c.GetProperty("hsl"), new[] { LookColour.HslToHex(0, 0.5, 0.5), LookColour.HslToHex(200, 0.3, 0.7), LookColour.HslToHex(-30, 1, 0.2), LookColour.HslToHex(359.9, 0.8, 0.9) });
        Assert.Equal(c.GetProperty("oklab").GetString(), LookColour.OklabToHex(0.6, 0.1, -0.05));
        Same(c.GetProperty("mix"), new[] { LookColour.Mix("#e2ab85", "#5a3a22", 0.3), LookColour.Mix("#ffffff", "#000000", 0.5), LookColour.Mix("#ff0000", "#00ff00", 2) });
        Same(c.GetProperty("shade"), new[] { LookColour.Shade("#e2ab85", 0.1), LookColour.Shade("#e2ab85", 0.9), LookColour.Shade("#ABCDEF", 0.5), LookColour.Shade("nope", 0.5) });
    }

    [Fact]
    public void LibraryTextMatchesTheTypeScript()
    {
        var looks = RandomLooks();
        var saved = SavedLook.Person("Zoë Ångström", looks[4]);
        saved.Id = "person-x";
        saved.SavedAt = "2026-12-03T10:00:00.000Z";
        JsJson.WithKeys(saved, "kind", "name", "look", "id", "savedAt");
        Assert.Equal(Data("library").GetProperty("exported").GetString(), LookLibrary.ExportLook(saved));
        var look6 = JsJson.Parse<LookV2>(Data("library").GetProperty("look6").GetRawText());
        Same(Data("library").GetProperty("styled"), LookLibrary.StyledFrom(look6, new Wearing { Occasion = "party", Outfit = "party-1" }));
    }
}
