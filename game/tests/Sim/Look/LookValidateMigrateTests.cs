using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;
using static Hearth.Core.Tests.Sim.Look.LookFixture;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>
/// test/look-validate.test.ts. The C# validator takes a typed LookV2, so raw values are read the way
/// a save is (JsJson.Lenient): wrong-typed values become null/NaN and a non-object is null.
/// </summary>
public class LookValidateTests
{
    static LookV2 Good() => LookMigrate.LookFromV1(Appearances.DEFAULT_APPEARANCE, FIXTURE, Seq(3));

    static LookV2? Raw(string json)
    {
        var node = JsonNode.Parse(json);
        return node is JsonObject ? node.Deserialize<LookV2>(JsJson.Lenient) : null;
    }

    static LookV2? Broken(Action<JsonObject> fn)
    {
        var raw = JsonNode.Parse(JsJson.Stringify(Good()))!.AsObject();
        fn(raw);
        return Raw(raw.ToJsonString());
    }

    static JsonNode N(string json) => JsonNode.Parse(json)!;
    static JsonObject Ev(JsonObject r) => r["outfits"]!["everyday"]![0]!.AsObject();

    static readonly Dictionary<string, Func<LookV2?>> FIXTURES = new()
    {
        ["not-object"] = () => Raw("42"),
        ["bad-version"] = () => Broken((r) => r["v"] = 1),
        ["shape-range"] = () => Broken((r) => r["person"]!["shape"]!["weight"] = 3),
        ["shape-missing"] = () => Broken((r) => r["person"]!["shape"]!.AsObject().Remove("jaw")),
        ["bad-colour"] = () => Broken((r) => r["person"]!["skin"]!["tone"] = "pink"),
        ["unknown-item"] = () => Broken((r) => r["person"]!["hair"] = N("{\"id\":\"hair.nope\"}")),
        ["wrong-slot"] = () => Broken((r) => Ev(r)["wear"]!["top"] = N("{\"id\":\"bottom.jeans\"}")),
        ["variant-unknown"] = () => Broken((r) => Ev(r)["wear"]!["top"] = N("{\"id\":\"top.fixture-tee\",\"v\":{\"print\":\"plaid\"}}")),
        ["planned-item"] = () => Broken((r) => r["person"]!["piercings"]!["noseL"] = N("{\"id\":\"pierce.fixture-stud\"}")),
        ["full-with-separates"] = () => Broken((r) => Ev(r)["wear"]!["full"] = N("{\"id\":\"full.fixture-gown\"}")),
        ["required-empty"] = () => Broken((r) => Ev(r)["wear"]!.AsObject().Remove("shoes")),
        ["occasion-empty"] = () => Broken((r) => r["outfits"]!["party"] = new JsonArray()),
        ["too-many-outfits"] = () => Broken((r) =>
        {
            var first = r["outfits"]!["active"]![0]!;
            var list = new JsonArray();
            for (var i = 0; i < 7; i++)
            {
                var copy = first.DeepClone().AsObject();
                copy["id"] = $"a{i}";
                list.Add(copy);
            }
            r["outfits"]!["active"] = list;
        }),
        ["duplicate-outfit-id"] = () => Broken((r) =>
        {
            var first = r["outfits"]!["formal"]![0]!;
            r["outfits"]!["formal"] = new JsonArray(first.DeepClone(), first.DeepClone());
        }),
        ["too-many-tattoos"] = () => Broken((r) =>
        {
            foreach (var zone in LookSlots.TATTOO_ZONES) r["person"]!["tattoos"]![zone] = N("{\"id\":\"tattoo.fixture-rose\",\"amount\":1,\"scale\":1,\"turn\":0}");
        }),
    };

    public static IEnumerable<object[]> Codes() => FIXTURES.Keys.Select((k) => new object[] { k });

    [Fact]
    public void AcceptsAGoodLookWithNoIssuesAndCopiesIt()
    {
        var look = Good();
        var (value, issues) = LookValidate.ValidateLook(look, FIXTURE);
        Assert.Empty(issues);
        Assert.Equal(LookCheck.Canon(look), LookCheck.Canon(value));
        Assert.NotSame(look, value);
        Assert.NotSame(look.Person.Shape, value.Person.Shape);
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void ReportsAndRepairs(string code)
    {
        var (value, issues) = LookValidate.ValidateLook(FIXTURES[code](), FIXTURE);
        Assert.Contains(code, issues.Select((i) => i.Code));
        Assert.Empty(LookValidate.ValidateLook(value, FIXTURE).Issues);
    }

    static LookV2 Fixed(string code) => LookValidate.ValidateLook(FIXTURES[code](), FIXTURE).Value;

    [Fact]
    public void RepairsInTheExpectedWays()
    {
        Assert.Equal(5, Fixed("too-many-outfits").Outfits["active"].Count);
        Assert.Equal(2, Fixed("duplicate-outfit-id").Outfits["formal"].Select((o) => o.Id).Distinct().Count());
        Assert.Equal(8, Fixed("too-many-tattoos").Person.Tattoos.Count);
        var full = Fixed("full-with-separates").Outfits["everyday"][0].Wear;
        Assert.Equal("full.fixture-gown", full.Get("full")?.Id);
        Assert.Null(full.Get("top"));
        Assert.Null(full.Get("bottom"));
        Assert.Equal(1, Fixed("shape-range").Person.Shape["weight"]);
        Assert.NotNull(Fixed("required-empty").Outfits["everyday"][0].Wear.Get("shoes"));
    }

    [Fact]
    public void NeverThrowsOnJunkAndIsIdempotent()
    {
        // NaN and undefined have no JSON form: they read as null, as a wrong-typed value does.
        var junk = new[]
        {
            "null", "0", "\"look\"", "[]", "[1,2]", "{\"v\":2}", "{\"v\":2,\"person\":[],\"outfits\":[]}",
            "{\"v\":2,\"person\":{\"shape\":\"x\",\"skin\":4,\"hair\":[],\"brows\":null,\"makeup\":{\"lips\":7}},\"outfits\":{\"everyday\":[null,3,{\"wear\":5}]}}",
            "{\"v\":2,\"person\":{\"tattoos\":{\"nape\":{\"id\":\"tattoo.fixture-rose\",\"amount\":\"x\",\"scale\":9,\"turn\":null}}},\"outfits\":{\"swim\":\"x\"},\"rotate\":5}",
        };
        foreach (var raw in junk)
        {
            var once = LookValidate.ValidateLook(Raw(raw), FIXTURE);
            Assert.NotEmpty(once.Issues);
            var twice = LookValidate.ValidateLook(once.Value, FIXTURE);
            Assert.Empty(twice.Issues);
            Assert.Equal(LookCheck.Canon(once.Value), LookCheck.Canon(twice.Value));
        }
    }

    [Fact]
    public void ReturnsIndependentResults()
    {
        var raw = Good();
        var a = LookValidate.ValidateLook(raw, FIXTURE).Value;
        var b = LookValidate.ValidateLook(raw, FIXTURE).Value;
        a.Person.Shape["weight"] = 0.01;
        a.Outfits["everyday"][0].Wear["top"].Id = "x";
        Assert.Equal(raw.Person.Shape["weight"], b.Person.Shape["weight"]);
        Assert.Equal(raw.Outfits["everyday"][0].Wear["top"].Id, b.Outfits["everyday"][0].Wear["top"].Id);
    }

    [Fact]
    public void ValidateWearingKeepsAGoodWearingAndRepairsABadOne()
    {
        var look = Good();
        string W(Wearing w) => $"{w.Occasion}/{w.Outfit}";
        Assert.Equal($"sleep/{look.Outfits["sleep"][0].Id}", W(LookApply.ValidateWearing(new Wearing { Occasion = "sleep", Outfit = look.Outfits["sleep"][0].Id }, look)));
        Assert.Equal($"sleep/{look.Outfits["sleep"][0].Id}", W(LookApply.ValidateWearing(new Wearing { Occasion = "sleep", Outfit = "zzz" }, look)));
        Assert.Equal($"everyday/{look.Outfits["everyday"][0].Id}", W(LookApply.ValidateWearing(JsonNode.Parse("{\"occasion\":\"moon\"}").Deserialize<Wearing>(JsJson.Lenient), look)));
        Assert.Equal($"everyday/{look.Outfits["everyday"][0].Id}", W(LookApply.ValidateWearing(null, look)));
    }
}

/// <summary>test/look-migrate.test.ts.</summary>
public class LookMigrateTests
{
    static readonly string[] WORLD_PEOPLE =
    {
        """{ "frame": "feminine", "height": 0.48, "weight": 0.42, "muscle": 0.35, "chest": 0.55, "waist": 0.42, "hips": 0.6, "skin": "#e2ab85", "eye": "#5d7a3c", "hair": "long", "hairColor": "#b5522a", "eyeSize": 0.62, "lips": 0.6, "cheeks": 0.55, "jaw": 0.42, "browArch": 0.6, "blush": 0.4, "lipTint": 0.5, "liner": 0.5, "lipColor": "#b8615c", "topStyle": "croptop", "top": "#c8202c", "topAccent": "#f4f1ec", "bottomStyle": "jeans", "bottom": "#4a5a7a", "shoeStyle": "sneakers", "shoes": "#f4f1ec", "belt": "pink", "necklace": "pendant", "earrings": "studs", "freckles": 0.7, "smile": 0.6 }""",
        """{ "frame": "masculine", "height": 0.72, "weight": 0.36, "muscle": 0.7, "shoulders": 0.68, "chest": 0.6, "waist": 0.42, "hips": 0.4, "skin": "#efc4a4", "eye": "#4f7fae", "hair": "sidepart", "hairColor": "#d9a860", "jaw": 0.62, "chin": 0.6, "browWeight": 0.6, "noseSize": 0.55, "lips": 0.45, "blush": 0.05, "lipTint": 0.05, "liner": 0.05, "topStyle": "tee", "top": "#2f6f8f", "topAccent": "#f4f1ec", "print": "star", "belt": "brown", "bottomStyle": "trousers", "bottom": "#4b4f44", "shoeStyle": "sneakers", "shoes": "#2a2a2e" }""",
        """{ "frame": "feminine", "height": 0.3, "weight": 0.3, "muscle": 0.45, "shoulders": 0.4, "chest": 0.4, "waist": 0.4, "hips": 0.45, "skin": "#94603c", "eye": "#4a2c17", "hair": "bob", "hairColor": "#17120f", "jaw": 0.36, "cheeks": 0.42, "eyeSize": 0.55, "eyeTilt": 0.62, "noseWidth": 0.55, "lips": 0.66, "blush": 0.2, "lipTint": 0.6, "liner": 0.6, "lipColor": "#8a3d52", "topStyle": "collar", "top": "#f4f1ec", "topAccent": "#2c3e6b", "bottomStyle": "skirt", "bottom": "#2c3e6b", "shoeStyle": "flats", "shoes": "#1f1d22", "necklace": "pearls", "earrings": "hoops" }""",
        """{ "frame": "masculine", "height": 0.5, "weight": 0.5, "muscle": 0.4, "shoulders": 0.5, "chest": 0.45, "waist": 0.52, "hips": 0.5, "skin": "#e8c4a4", "eye": "#3f7f6a", "hair": "crop", "hairColor": "#3a2619", "jaw": 0.5, "cheeks": 0.58, "eyeSize": 0.5, "eyeTilt": 0.58, "noseSize": 0.42, "lips": 0.5, "blush": 0.05, "lipTint": 0.05, "liner": 0.05, "topStyle": "hoodie", "top": "#f0c94a", "topAccent": "#f4f1ec", "bottomStyle": "shorts", "bottom": "#4a5a7a", "shoeStyle": "boots", "shoes": "#5a3a22" }""",
        """{ "frame": "feminine", "height": 0.58, "weight": 0.48, "muscle": 0.4, "shoulders": 0.46, "chest": 0.5, "waist": 0.46, "hips": 0.55, "skin": "#c48862", "eye": "#6a3a28", "hair": "pony", "hairColor": "#1c140f", "jaw": 0.4, "cheeks": 0.5, "eyeSize": 0.58, "lips": 0.55, "blush": 0.25, "lipTint": 0.35, "topStyle": "sweater", "top": "#6e8f72", "topAccent": "#f4f1ec", "bottomStyle": "trousers", "bottom": "#3d342c", "shoeStyle": "flats", "shoes": "#2a2420" }""",
        """{ "frame": "masculine", "height": 0.62, "weight": 0.52, "muscle": 0.62, "shoulders": 0.62, "chest": 0.55, "waist": 0.48, "hips": 0.44, "skin": "#d7a57a", "eye": "#6b4a26", "hair": "crop", "hairColor": "#3a2618", "jaw": 0.6, "chin": 0.55, "browWeight": 0.58, "noseSize": 0.5, "lips": 0.45, "blush": 0.05, "lipTint": 0.05, "liner": 0.05, "freckles": 0.3, "topStyle": "tee", "top": "#6a8f4a", "topAccent": "#f4f1ec", "belt": "brown", "bottomStyle": "jeans", "bottom": "#4a4034", "shoeStyle": "boots", "shoes": "#5a3a22" }""",
        """{ "frame": "feminine", "height": 0.44, "weight": 0.46, "muscle": 0.42, "shoulders": 0.44, "chest": 0.5, "waist": 0.44, "hips": 0.56, "skin": "#e8c4a4", "eye": "#3f7f6a", "hair": "long", "hairColor": "#6b3a28", "jaw": 0.4, "cheeks": 0.52, "eyeSize": 0.56, "browArch": 0.55, "lips": 0.55, "blush": 0.3, "lipTint": 0.4, "liner": 0.3, "lipColor": "#d98a7e", "topStyle": "cardigan", "top": "#c47a52", "topAccent": "#f4f1ec", "bottomStyle": "trousers", "bottom": "#3d342c", "shoeStyle": "boots", "shoes": "#2a2420", "earrings": "studs" }""",
        """{ "frame": "feminine", "height": 0.36, "weight": 0.4, "muscle": 0.4, "shoulders": 0.42, "chest": 0.46, "waist": 0.42, "hips": 0.5, "skin": "#c48862", "eye": "#4a2c17", "hair": "bob", "hairColor": "#1c140f", "jaw": 0.38, "cheeks": 0.55, "eyeSize": 0.6, "lips": 0.6, "smile": 0.6, "blush": 0.25, "lipTint": 0.45, "liner": 0.4, "lipColor": "#b8615c", "topStyle": "collar", "top": "#f4f1ea", "topAccent": "#5e8a84", "bottomStyle": "trousers", "bottom": "#5e8a84", "shoeStyle": "flats", "shoes": "#1f1d22", "necklace": "chain" }""",
        """{ "frame": "masculine", "height": 0.55, "weight": 0.58, "muscle": 0.4, "shoulders": 0.52, "chest": 0.52, "waist": 0.6, "hips": 0.5, "skin": "#efc4a4", "eye": "#7f8e9c", "hair": "sidepart", "hairColor": "#2a241c", "jaw": 0.55, "chin": 0.5, "browWeight": 0.66, "noseSize": 0.6, "lips": 0.42, "ears": 0.55, "blush": 0.05, "lipTint": 0.05, "liner": 0.05, "topStyle": "sweater", "top": "#3e4c66", "topAccent": "#f4f1ec", "bottomStyle": "trousers", "bottom": "#c4a574", "shoeStyle": "flats", "shoes": "#5a3a22" }""",
    };

    static readonly string[] STUDIO =
    {
        """{ "hair": "bob", "hairColor": "#17120f", "skin": "#f6d7c3", "topStyle": "sweater", "top": "#f2a7c0", "bottomStyle": "mini", "bottom": "#e86a9a", "shoeStyle": "heels", "shoes": "#c9416b", "weight": 0.3, "earrings": "hoops", "print": "heart", "topAccent": "#c9416b", "lipColor": "#c9425a", "lipTint": 0.75 }""",
        """{ "weight": 0.8, "skin": "#f6d7c3", "chest": 0.8, "hips": 0.8, "hair": "long", "hairColor": "#efe0b4", "topStyle": "cardigan", "top": "#f2a7c0", "topAccent": "#f4f1ec", "bottomStyle": "mini", "bottom": "#1f1d22", "shoeStyle": "heels", "shoes": "#f2a7c0", "necklace": "pearls", "earrings": "studs" }""",
        """{ "hair": "pony", "topStyle": "dress", "top": "#2c3e6b", "topAccent": "#f0c94a", "shoeStyle": "heels", "shoes": "#1f1d22", "skin": "#b57a4f", "eyeSize": 0.7, "lipColor": "#b8615c", "lipTint": 0.55 }""",
        """{ "frame": "masculine", "hair": "buzz", "topStyle": "collar", "top": "#f4f1ec", "topAccent": "#2c3e6b", "bottomStyle": "jeans", "shoeStyle": "boots", "shoes": "#3a2619", "ears": 0.65 }""",
    };

    static Appearance Make(string json) => Appearances.MakeAppearance(JsonDocument.Parse(json).RootElement.EnumerateObject()
        .Select((p) => (p.Name, p.Value.ValueKind == JsonValueKind.Number ? (object)p.Value.GetDouble() : p.Value.GetString()!)));

    static Appearance Norm(string json) => Appearances.NormalizeAppearance(JsonDocument.Parse(json).RootElement);
    static Appearance Norm(Appearance a) => Appearances.NormalizeAppearance(a.ToV1Json());
    static string V1(Appearance a) => a.ToV1Json().GetRawText();
    static string Q(string s) => JsonSerializer.Serialize(s);

    static IEnumerable<string> Legacy()
    {
        foreach (var b in Appearances.BOTTOM_STYLES) yield return $"{{\"topStyle\":\"dress\",\"bottomStyle\":{Q(b)},\"top\":\"#123456\",\"topAccent\":\"#654321\",\"bottom\":\"#abcdef\",\"print\":\"stripes\"}}";
        foreach (var t in Appearances.TOP_STYLES) foreach (var p in Appearances.PRINTS) yield return $"{{\"topStyle\":{Q(t)},\"print\":{Q(p)}}}";
        foreach (var s in Appearances.SHOE_STYLES) yield return $"{{\"shoeStyle\":{Q(s)},\"shoes\":\"#334455\"}}";
        foreach (var h in Appearances.HAIR_STYLES) yield return $"{{\"hair\":{Q(h)}}}";
        foreach (var b in Appearances.BELTS) yield return $"{{\"belt\":{Q(b)}}}";
        foreach (var n in Appearances.NECKLACES) yield return $"{{\"necklace\":{Q(n)}}}";
        foreach (var e in Appearances.EARRINGS) yield return $"{{\"earrings\":{Q(e)}}}";
        yield return """{"clothes":"wrap","sex":"male","fat":"heavy","height":"tall","face":"angular","eyes":"wide","nose":"button","mouth":"full"}""";
        yield return """{"clothes":"tunic","build":"slight","lipTint":0,"blush":0,"liner":0,"freckles":0}""";
        yield return """{"blush":1,"lipTint":1,"liner":1,"freckles":1,"lipColor":"#000000"}""";
        yield return "null";
        yield return "{}";
        yield return """{"topStyle":"gown","hair":3}""";
    }

    static List<Appearance> Cases()
    {
        var output = new List<Appearance> { Appearances.DEFAULT_APPEARANCE };
        output.AddRange(WORLD_PEOPLE.Concat(STUDIO).Select(Make));
        output.AddRange(Legacy().Select(Norm));
        for (var seed = 1; seed <= 500; seed++) output.Add(Appearances.RandomAppearance(Seq(seed * 7919)));
        return output;
    }

    static Appearance RoundTrip(Appearance a, Catalogue cat, double seed = 1)
    {
        var look = LookMigrate.LookFromV1(a, cat, Seq(seed));
        return LookProject.WornLook(look, new Wearing { Occasion = "everyday", Outfit = look.Outfits["everyday"][0].Id }, cat);
    }

    [Fact]
    public void RoundTripsEveryV1KeyExactlyWithTheCatalogue()
    {
        foreach (var a in Cases()) Assert.Equal(V1(Norm(a)), V1(RoundTrip(a, LookData.CATALOGUE)));
    }

    [Fact]
    public void RoundTripsEveryV1KeyExactlyWithTheFixture()
    {
        foreach (var a in Cases()) Assert.Equal(V1(Norm(a)), V1(RoundTrip(a, FIXTURE)));
    }

    [Fact]
    public void PutsTheWorldsPeopleBackExactlyAsTheyWere()
    {
        var world = Worlds.CreateWorld(1);
        for (var i = 0; i < world.Agents.Count; i++) Assert.Equal(V1(Norm(Make(WORLD_PEOPLE[i]))), V1(world.Agents[i].Appearance));
    }

    [Fact]
    public void LeavesNewKeysAtTheirDefaults()
    {
        var a = Appearances.RandomAppearance(Seq(42));
        var look = LookMigrate.LookFromV1(a, LookData.CATALOGUE, Seq(1));
        var r = LookProject.WornLook(look, new Wearing { Occasion = "everyday", Outfit = "everyday-1" }, LookData.CATALOGUE).ToRender();
        foreach (var key in Render.RENDER_KEYS)
        {
            if (Appearance.IsField(key) || key == "earL" || key == "earR") continue;
            Assert.Equal($"{key}={LookData.DEFAULT_RENDER[key]}", $"{key}={r[key]}");
        }
        foreach (var key in ShapeKeys.NEW_SHAPE_KEYS) Assert.Equal(Convert.ToDouble(LookData.DEFAULT_RENDER[key]), look.Person.Shape[key]);
    }

    [Fact]
    public void IsDeterministicPerSeedFillsEveryOccasionAndValidatesCleanly()
    {
        var a = Appearances.RandomAppearance(Seq(99));
        Assert.Equal(LookCheck.Canon(LookMigrate.LookFromV1(a, LookData.CATALOGUE, Seq(5))), LookCheck.Canon(LookMigrate.LookFromV1(a, LookData.CATALOGUE, Seq(5))));
        var look = LookMigrate.LookFromV1(a, LookData.CATALOGUE, Seq(5));
        foreach (var o in LookSlots.OCCASIONS) Assert.NotEmpty(look.Outfits[o]);
        foreach (var o in new[] { "sleep", "swim" })
            Assert.Equal("barefoot", LookProject.WornLook(look, new Wearing { Occasion = o, Outfit = look.Outfits[o][0].Id }, LookData.CATALOGUE).ShoeStyle);
        Assert.Empty(LookValidate.ValidateLook(look, LookData.CATALOGUE).Issues);
    }

    [Fact]
    public void MapsADressToAFullPieceAndEmptySlotsToNothing()
    {
        var cat = LookData.CATALOGUE;
        var dress = Norm("""{"topStyle":"dress","bottomStyle":"shorts"}""");
        Assert.Equal("full.day-dress", LookMigrate.ItemForFlat("full", dress, cat)?.Id);
        Assert.Equal("shorts", LookMigrate.ItemForFlat("full", dress, cat)?.V?.Get("under"));
        Assert.Null(LookMigrate.ItemForFlat("top", dress, cat));
        Assert.Null(LookMigrate.ItemForFlat("bottom", dress, cat));
        Assert.Null(LookMigrate.ItemForFlat("neck", Appearances.DEFAULT_APPEARANCE, cat));
        Assert.Equal("{\"id\":\"belt.plain\",\"v\":{\"colour\":\"white\"}}", LookCheck.Canon(LookMigrate.ItemForFlat("belt", Norm("""{"belt":"white"}"""), cat)));
    }
}

/// <summary>test/look-encode.test.ts and test/look-guard.test.ts.</summary>
public class LookEncodeGuardTests
{
    [Fact]
    public void RoundTripsTattoosAndKeepsZoneOrderWhateverTheInsertionOrder()
    {
        var nape = new Tattoo { Id = "tattoo.fixture-rose", Amount = 0.5, Scale = 1.2, Turn = -0.25, Mirror = true };
        var arm = new Tattoo { Id = "tattoo.fixture-rose", Amount = 1, Scale = 1, Turn = 0, C = new OrderedMap<string> { ["ink"] = "#AA0000" } };
        var a = new OrderedMap<Tattoo> { ["nape"] = nape, ["upperArmL"] = arm };
        var b = new OrderedMap<Tattoo> { ["upperArmL"] = arm, ["nape"] = nape };
        var text = LookEncode.EncodeTattoos(a, FIXTURE);
        Assert.Equal(text, LookEncode.EncodeTattoos(b, FIXTURE));
        Assert.Equal(new[]
        {
            new DecodedTattoo("upperArmL", "tattoo.fixture-rose", "#aa0000", 1, 1, 0, false),
            new DecodedTattoo("nape", "tattoo.fixture-rose", "#1a1a1a", 0.5, 1.2, -0.25, true),
        }, LookEncode.DecodeTattoos(text));
        Assert.Equal("", LookEncode.EncodeTattoos(new OrderedMap<Tattoo>(), FIXTURE));
        Assert.Empty(LookEncode.DecodeTattoos(""));
    }

    [Fact]
    public void RoundTripsMarksWithoutFrecklesInSlotOrder()
    {
        var scar = new Layer { Id = "detail.fixture-mole", Amount = 0.33333, C = new OrderedMap<string> { ["primary"] = "#102030" } };
        var moles = new Layer { Id = "detail.fixture-mole", Amount = 0.7 };
        var freckles = new Layer { Id = "detail.freckles", Amount = 0.4 };
        var text = LookEncode.EncodeMarks(new OrderedMap<Layer> { ["scar"] = scar, ["moles"] = moles, ["freckles"] = freckles }, FIXTURE);
        Assert.Equal(text, LookEncode.EncodeMarks(new OrderedMap<Layer> { ["moles"] = moles, ["freckles"] = freckles, ["scar"] = scar }, FIXTURE));
        Assert.Equal(new[]
        {
            new DecodedMark("moles", "detail.fixture-mole", "#3a2a20", 0.7),
            new DecodedMark("scar", "detail.fixture-mole", "#102030", 0.333),
        }, LookEncode.DecodeMarks(text));
    }

    /// <summary>
    /// Writers the TS guard's regex does not see there: draft.ts builds the new agent in an object
    /// literal and restores on rollback through a key loop; the C# writes those as assignments.
    /// </summary>
    static readonly HashSet<string> SAME_AS_TS = new() { "game/core/Creator/Draft.cs" };

    [Fact]
    public void OnlyLookApplyWritesAgentAppearance()
    {
        var root = Hearth.Core.Tests.Building.Gltf.RepoRoot();
        var offenders = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "game", "core"), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (SAME_AS_TS.Contains(rel)) continue;
            foreach (var line in File.ReadLines(path))
            {
                if (!Regex.IsMatch(line, @"\.Appearance\s*=(?!=)")) continue;
                // LookApply (in Project.cs) is the one writer.
                if (rel == "game/core/Sim/Look/Project.cs" && line.Contains("LookProject.WornLook(")) continue;
                offenders.Add($"{rel}: {line.Trim()}");
            }
        }
        Assert.Empty(offenders);
    }
}
