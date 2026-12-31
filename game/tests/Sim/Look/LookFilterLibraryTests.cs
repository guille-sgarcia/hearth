using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>test/look-filter.test.ts.</summary>
public class LookFilterTests
{
    static readonly Catalogue CAT = LookData.CATALOGUE;
    static List<string> Ids(ItemQuery q) => LookFilter.FilterItems(CAT, q).Select((i) => i.Id).ToList();

    [Fact]
    public void ReturnsOnlyTheSlotsItemsLiveOnlyWhenAsked()
    {
        Assert.Contains("wrist.bangle", Ids(new ItemQuery { Slot = "wristL" }));
        Assert.Equal(new[] { "wrist.none" }, Ids(new ItemQuery { Slot = "wristL", LiveOnly = true }));
        foreach (var item in LookFilter.FilterItems(CAT, new ItemQuery { Slot = "top", LiveOnly = true }))
        {
            Assert.Equal("top", item.Slot);
            Assert.True(Support.ItemLive(item));
        }
    }

    [Fact]
    public void KeepsTheNoneTileFirstWhateverTheFilters()
    {
        Assert.Equal(new[] { "neck.none" }, Ids(new ItemQuery { Slot = "neck", LiveOnly = true, Text = "zzz", Moods = new[] { "sporty" } }));
        Assert.Equal("ear.none", Ids(new ItemQuery { Slot = "earL", LiveOnly = true })[0]);
    }

    [Fact]
    public void FiltersByOccasionUnlessShowingEverything()
    {
        Assert.Equal(new[] { "shoe.bare" }, Ids(new ItemQuery { Slot = "shoes", Occasion = "sleep", LiveOnly = true }));
        var every = Ids(new ItemQuery { Slot = "shoes", Occasion = "sleep", Everything = true, LiveOnly = true });
        Assert.Equal(6, every.Count);
        Assert.Equal("shoe.bare", every[0]);
    }

    [Fact]
    public void OrdersByClosenessOfFormalityThenLabel()
    {
        var formal = LookFilter.FilterItems(CAT, new ItemQuery { Slot = "top", Occasion = "formal", Everything = true, LiveOnly = true });
        var suiting = formal.Where((i) => i.Occasions == null || i.Occasions.Contains("formal")).ToList();
        Assert.Equal(suiting.Select((i) => i.Id), formal.Take(suiting.Count).Select((i) => i.Id));
        for (var i = 1; i < suiting.Count; i++) Assert.True(Math.Abs(suiting[i - 1].Formality - 2.5) <= Math.Abs(suiting[i].Formality - 2.5));
    }

    [Fact]
    public void OrsWithinAGroupAndAndsAcrossGroups()
    {
        var shortHair = Ids(new ItemQuery { Slot = "hair", Facets = new[] { "short" }, LiveOnly = true });
        var curly = Ids(new ItemQuery { Slot = "hair", Facets = new[] { "curly" }, LiveOnly = true });
        var either = Ids(new ItemQuery { Slot = "hair", Facets = new[] { "short", "curly" }, LiveOnly = true });
        Assert.True(new HashSet<string>(either).SetEquals(shortHair.Concat(curly)));
        Assert.NotEmpty(Ids(new ItemQuery { Slot = "hair", Facets = new[] { "short" }, Lean = "masc", LiveOnly = true }));
        Assert.Equal(new[] { "hair.locs" }, Ids(new ItemQuery { Slot = "hair", Facets = new[] { "long" }, Lean = "masc", LiveOnly = true }));
        Assert.Equal(new[] { "hair.pony" }, Ids(new ItemQuery { Slot = "hair", Facets = new[] { "tied" }, Moods = new[] { "sporty" }, LiveOnly = true }));
    }

    [Fact]
    public void SearchesLabelWordsAndFacetsByWordPrefixIgnoringCaseAndDiacritics()
    {
        Assert.Equal(new[] { "top.sweater" }, Ids(new ItemQuery { Slot = "top", Text = "JUMP", LiveOnly = true }));
        Assert.Equal(new[] { "top.sweater" }, Ids(new ItemQuery { Slot = "top", Text = "jümper", LiveOnly = true }));
        Assert.Equal(new[] { "top.hoodie" }, Ids(new ItemQuery { Slot = "top", Text = "hoodie", LiveOnly = true }));
        Assert.True(Ids(new ItemQuery { Slot = "hair", Text = "hat safe", LiveOnly = true }).Count > 3);
        Assert.Empty(Ids(new ItemQuery { Slot = "top", Text = "umper", LiveOnly = true }));
        Assert.Equal("creme brulee", LookFilter.Fold("Crème Brûlée"));
    }

    [Fact]
    public void FiltersByColourFamilyOfTheItemsColours()
    {
        var blue = Ids(new ItemQuery { Slot = "bottom", Family = "blue", LiveOnly = true });
        Assert.Contains("bottom.jeans", blue);
        Assert.DoesNotContain("bottom.shorts", blue);
    }

    static ItemQuery Hair(string? lean = null, params string[] facets) => new() { Slot = "hair", LiveOnly = true, Lean = lean, Facets = facets.Length > 0 ? facets : null };

    [Fact]
    public void FacetCountsCountEachValueAsIfItWereItsGroupsOnlyChoice()
    {
        var counts = LookFilter.FacetCounts(CAT, Hair());
        Assert.Equal(12, counts["total"]);
        Assert.Equal(Ids(Hair(null, "short")).Count, counts["facet:short"]);
        Assert.Equal(6, counts["facet:hatSafe"]);
        Assert.Equal(Ids(Hair("masc")).Count, counts["lean:masc"]);
        var narrowed = LookFilter.FacetCounts(CAT, Hair("masc", "curly"));
        Assert.Equal(Ids(Hair("masc", "short")).Count, narrowed["facet:short"]);
        Assert.Equal(1, narrowed["facet:long"]);
        Assert.Equal(1, narrowed["total"]);
    }

    [Fact]
    public void FacetCountsHaveACountForEveryFacetMoodLeanAndFamily()
    {
        var counts = LookFilter.FacetCounts(CAT, new ItemQuery { Slot = "top", Occasion = "everyday", LiveOnly = true });
        Assert.Equal(13, counts.Keys.Count((k) => k.StartsWith("facet:")));
        Assert.Equal(10, counts.Keys.Count((k) => k.StartsWith("mood:")));
        Assert.Equal(3, counts.Keys.Count((k) => k.StartsWith("lean:")));
        Assert.Equal(12, counts.Keys.Count((k) => k.StartsWith("family:")));
        Assert.Equal(2, counts["mood:cosy"]);
    }
}

/// <summary>test/look-library.test.ts.</summary>
public class LookLibraryTests
{
    sealed class MemoryStore : ILibraryStore
    {
        public string? Text;
        public int Writes;
        public MemoryStore(string? initial = null) => Text = initial;
        public string? Read() => Text;
        public void Write(string text)
        {
            Text = text;
            Writes++;
        }
    }

    sealed class ThrowingStore : ILibraryStore
    {
        public string? Read() => throw new InvalidOperationException("denied");
        public void Write(string text) => throw new InvalidOperationException("full");
    }

    static readonly Catalogue CAT = LookData.CATALOGUE;
    static readonly DateTimeOffset NOW = DateTimeOffset.Parse("2026-12-03T10:00:00Z");
    static readonly LookV2 LOOK = LookDefaults.NewLook("feminine", CAT, new RngStream(1).Next);
    static string J(object? v) => LookCheck.Canon(v);
    static OutfitPart Part(Outfit o) => new() { Wear = o.Wear, Acc = new OrderedMap<Pick>() };

    [Fact]
    public void SavesLoadsAndRemovesPeopleOutfitsAndStyles()
    {
        var store = new MemoryStore();
        Assert.Empty(LookLibrary.LoadLibrary(store, CAT));
        var p = LookLibrary.SaveToLibrary(store, SavedLook.Person("Ada", LOOK, "Ada Marsh"), NOW);
        var o = LookLibrary.SaveToLibrary(store, SavedLook.OfOutfit("Night", "party", Part(LOOK.Outfits["party"][0])), NOW);
        var s = LookLibrary.SaveToLibrary(store, SavedLook.OfStyled("Mine", LookData.STYLED_LOOKS[0]), NOW);
        Assert.Equal(3, new HashSet<string> { p.Id, o.Id, s.Id }.Count);
        Assert.Equal("2026-12-03T10:00:00.000Z", p.SavedAt);
        var loaded = LookLibrary.LoadLibrary(store, CAT);
        Assert.Equal(new[] { "person", "outfit", "styled" }, loaded.Select((e) => e.Kind));
        Assert.Equal(J(p), J(loaded[0]));
        Assert.Equal(J(LOOK), J(loaded[0].Look));
        LookLibrary.RemoveFromLibrary(store, o.Id);
        Assert.Equal(new[] { p.Id, s.Id }, LookLibrary.LoadLibrary(store, CAT).Select((e) => e.Id));
        LookLibrary.RemoveFromLibrary(store, "missing");
        Assert.Equal(2, LookLibrary.LoadLibrary(store, CAT).Count);
    }

    [Fact]
    public void SavedEntriesAreCopiesNotAliases()
    {
        var store = new MemoryStore();
        var mine = JsJson.CloneExact(LOOK);
        LookLibrary.SaveToLibrary(store, SavedLook.Person("Copy", mine), NOW);
        mine.Person.Hair.Id = "hair.bob";
        Assert.Equal(LOOK.Person.Hair.Id, LookLibrary.LoadLibrary(store, CAT)[0].Look!.Person.Hair.Id);
    }

    [Fact]
    public void ReadsACorruptStoreAsEmptyAndDropsBrokenEntries()
    {
        Assert.Empty(LookLibrary.LoadLibrary(new MemoryStore("{not json"), CAT));
        Assert.Empty(LookLibrary.LoadLibrary(new MemoryStore("42"), CAT));
        Assert.Empty(LookLibrary.LoadLibrary(new MemoryStore("{\"v\":1,\"looks\":\"x\"}"), CAT));
        var wear = JsJson.Stringify(LOOK.Outfits["everyday"][0].Wear);
        var good = $"{{\"kind\":\"outfit\",\"id\":\"a\",\"name\":\"A\",\"savedAt\":\"2026-12-03T10:00:00.000Z\",\"occasion\":\"everyday\",\"outfit\":{{\"wear\":{wear},\"acc\":{{}}}}}}";
        var broken = new[]
        {
            "null", "3", "\"x\"", "{\"kind\":\"person\",\"id\":\"b\",\"name\":\"B\",\"savedAt\":\"t\",\"look\":{\"v\":2}}",
            $"{{\"kind\":\"outfit\",\"id\":\"c\",\"name\":\"C\",\"savedAt\":\"t\",\"occasion\":\"nowhere\",\"outfit\":{{\"wear\":{wear},\"acc\":{{}}}}}}",
            "{\"kind\":\"outfit\",\"id\":\"d\",\"name\":\"D\",\"savedAt\":\"t\",\"occasion\":\"everyday\",\"outfit\":{\"wear\":{\"top\":{\"id\":\"top.nope\"}},\"acc\":{}}}",
            "{\"kind\":\"outfit\",\"id\":\"e\",\"name\":\"E\",\"savedAt\":\"t\",\"occasion\":\"everyday\",\"outfit\":{\"wear\":{\"shoes\":{\"id\":\"shoe.boots\"}},\"acc\":{}}}",
            "{\"kind\":\"styled\",\"id\":\"f\",\"name\":\"F\",\"savedAt\":\"t\",\"styled\":{\"id\":\"x\"}}",
            "{\"kind\":\"elsewhere\",\"id\":\"g\",\"name\":\"G\",\"savedAt\":\"t\"}",
            good,
        };
        var text = $"{{\"v\":1,\"looks\":[{good},{string.Join(",", broken)}]}}";
        Assert.Equal(new[] { "a" }, LookLibrary.LoadLibrary(new MemoryStore(text), CAT).Select((e) => e.Id));
    }

    [Fact]
    public void SurvivesAStoreThatThrows()
    {
        var throwing = new ThrowingStore();
        Assert.Empty(LookLibrary.LoadLibrary(throwing, CAT));
        var ex = Assert.ThrowsAny<Exception>(() => LookLibrary.SaveToLibrary(throwing, SavedLook.OfStyled("x", LookData.STYLED_LOOKS[1]), NOW));
        Assert.Contains("full", ex.Message);
        LookLibrary.RemoveFromLibrary(throwing, "x");
    }

    [Fact]
    public void WrapsAKeyValueStorageUnderTheLibraryKey()
    {
        var map = new Dictionary<string, string>();
        LookLibrary.SaveToLibrary(new StorageStore(map), SavedLook.OfStyled("x", LookData.STYLED_LOOKS[2]), NOW);
        Assert.True(map.ContainsKey(LookLibrary.LIBRARY_KEY));
        Assert.Empty(LookLibrary.LoadLibrary(new StorageStore(null), CAT));
        Assert.ThrowsAny<Exception>(() => new StorageStore(null).Write("x"));
    }

    [Fact]
    public void ExportsAndImportsAsTextRoundTrip()
    {
        var store = new MemoryStore();
        var entries = new[]
        {
            LookLibrary.SaveToLibrary(store, SavedLook.Person("Zoë Ångström", LOOK), NOW),
            LookLibrary.SaveToLibrary(store, SavedLook.OfOutfit("Run", "active", Part(LOOK.Outfits["active"][0])), NOW),
            LookLibrary.SaveToLibrary(store, SavedLook.OfStyled("Fair", LookData.STYLED_LOOKS[7]), NOW),
        };
        foreach (var e in entries)
        {
            var text = LookLibrary.ExportLook(e);
            Assert.Matches("^hearth-look:[A-Za-z0-9_-]+$", text);
            Assert.Equal(J(e), J(LookLibrary.ImportLook(text, CAT)));
            Assert.Equal(J(e), J(LookLibrary.ImportLook($"  {text}\n", CAT)));
        }
        Assert.IsType<LibraryError>(LookLibrary.ImportLook("hello", CAT));
        Assert.IsType<LibraryError>(LookLibrary.ImportLook("hearth-look:!!!!", CAT));
        Assert.IsType<LibraryError>(LookLibrary.ImportLook("hearth-look:" + Convert.ToBase64String(Encoding.UTF8.GetBytes("{}")), CAT));
    }

    [Fact]
    public void MakesAStyleFromWhatThePersonWears()
    {
        var l = JsJson.CloneExact(LOOK);
        var party = l.Outfits["party"][0];
        party.Hair = new Pick { Id = "hair.bob" };
        party.Makeup = new OrderedMap<Layer?> { ["blush"] = null, ["lips"] = new Layer { Id = "makeup.lips", Amount = 0.9, C = new OrderedMap<string> { ["primary"] = "#a8323a" } } };
        var s = LookLibrary.StyledFrom(l, new Wearing { Occasion = "party", Outfit = party.Id });
        Assert.Equal("{\"id\":\"hair.bob\"}", J(s.Hair));
        Assert.Null(s.Makeup?.Get("blush"));
        Assert.Equal(0.9, s.Makeup?.Get("lips")?.Amount);
        Assert.Equal(J(l.Person.Makeup.Get("liner")), J(s.Makeup?.Get("liner")));
        Assert.Equal(new[] { "party" }, s.Outfits.Keys);
        Assert.Equal(J(new OutfitPart { Wear = party.Wear, Acc = party.Acc }), J(s.Outfits["party"]));
        Assert.DoesNotContain("\"shape\"", JsJson.Stringify(s));
        var store = new MemoryStore();
        LookLibrary.SaveToLibrary(store, SavedLook.OfStyled("Mine", s), NOW);
        Assert.Single(LookLibrary.LoadLibrary(store, CAT));
    }
}
