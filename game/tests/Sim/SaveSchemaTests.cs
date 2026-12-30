using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/save.test.ts.</summary>
public class SaveSchemaTests
{
    static Agent Person(World world, string id) => SimulateTests.Person(world, id);

    /// <summary>vitest toEqual: the same JSON values, keys in any order.</summary>
    internal static void SameValue<T>(T expected, T actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(JsJson.Stringify(expected)), JsonNode.Parse(JsJson.Stringify(actual))), $"{JsJson.Stringify(expected)}\n!=\n{JsJson.Stringify(actual)}");

    static string V1(Appearance look) => look.ToV1Json().GetRawText();

    static string V1(JsonElement flat) => Appearances.NormalizeAppearance(flat).ToV1Json().GetRawText();

    /// <summary>A schema-1 save as the game wrote it before looks: a flat `appearance` per agent and no look.</summary>
    static JsonObject V1Envelope(World world, IReadOnlyList<JsonElement>? looks = null)
    {
        var envelope = JsonNode.Parse(SaveFormat.SaveWorld(world))!.AsObject();
        envelope["schemaVersion"] = 1;
        var saved = envelope["world"]!.AsObject();
        saved["schemaVersion"] = 1;
        var agents = saved["agents"]!.AsArray();
        for (var i = 0; i < agents.Count; i++)
        {
            var agent = agents[i]!.AsObject();
            var flat = looks != null ? looks[i] : world.Agents[i].Appearance.ToV1Json();
            agent["appearance"] = JsonNode.Parse(flat.GetRawText());
            agent.Remove("look");
            agent.Remove("wearing");
            agent.Remove("lastWorn");
            agent.Remove("dressLock");
        }
        return envelope;
    }

    [Fact]
    public void LoadsAV1EnvelopeWithEachPersonLookingExactlyAsBefore()
    {
        var world = Worlds.CreateWorld(3);
        var next = new RngStream(7).AsFunc();
        var looks = world.Agents.Select((_, i) => i == 0 ? world.Agents[0].Appearance.ToV1Json() : Appearances.RandomAppearance(next).ToV1Json()).ToList();
        var loaded = SaveFormat.LoadWorld(V1Envelope(world, looks).ToJsonString());
        Assert.Equal(SimSchema.SCHEMA_VERSION, loaded.SchemaVersion);
        for (var i = 0; i < loaded.Agents.Count; i++)
        {
            var agent = loaded.Agents[i];
            Assert.Equal(V1(looks[i]), V1(agent.Appearance));
            Assert.Equal("everyday", agent.Wearing.Occasion);
            Assert.Equal(agent.Look.Outfits["everyday"][0].Id, agent.Wearing.Outfit);
            Assert.Equal(2, agent.Look.V);
        }
        var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(loaded));
        for (var i = 0; i < again.Agents.Count; i++) Assert.Equal(V1(looks[i]), V1(again.Agents[i].Appearance));
    }

    [Fact]
    public void RoundTripsLookWearingAndLastWornAndNeverSavesTheAppearance()
    {
        var world = Worlds.CreateWorld(4);
        var mira = world.Agents[0];
        mira.LastWorn = new OrderedMap<string> { ["sleep"] = mira.Look.Outfits["sleep"][0].Id };
        LookApply.SetLook(mira, mira.Look);
        var raw = SaveFormat.SaveWorld(world);
        foreach (var agent in JsonNode.Parse(raw)!["world"]!["agents"]!.AsArray()) Assert.False(agent!.AsObject().ContainsKey("appearance"));
        var loaded = SaveFormat.LoadWorld(raw);
        for (var i = 0; i < loaded.Agents.Count; i++)
        {
            SameValue(world.Agents[i].Look, loaded.Agents[i].Look);
            SameValue(world.Agents[i].Wearing, loaded.Agents[i].Wearing);
            SameValue(world.Agents[i].Appearance.ToRender(), loaded.Agents[i].Appearance.ToRender());
        }
        Assert.Equal(JsJson.Stringify(mira.LastWorn), JsJson.Stringify(loaded.Agents[0].LastWorn));
    }

    [Fact]
    public void RepairsABrokenWearingInAV2SaveInsteadOfFailing()
    {
        // (The TypeScript test also breaks the look's shape, `outfits: 7`; the typed C# reader refuses that.)
        var world = Worlds.CreateWorld(5);
        var envelope = JsonNode.Parse(SaveFormat.SaveWorld(world))!.AsObject();
        envelope["world"]!["agents"]![0]!["look"] = JsonNode.Parse("{\"v\":2,\"person\":null}");
        envelope["world"]!["agents"]![1]!["wearing"] = JsonNode.Parse("{\"occasion\":\"moon\",\"outfit\":\"3\"}");
        var loaded = SaveFormat.LoadWorld(envelope.ToJsonString());
        Assert.True(loaded.Agents[0].Look.Outfits["everyday"].Count > 0);
        Assert.False(string.IsNullOrEmpty(loaded.Agents[0].Appearance.TopStyle));
        Assert.Equal("everyday", loaded.Agents[1].Wearing.Occasion);
    }

    [Fact]
    public void BringsAnOlderSavesFurnitureUpToTheCurrentHouseKeepingWhatHappenedToIt()
    {
        var world = Worlds.CreateWorld(3);
        var envelope = V1Envelope(world);
        var objects = envelope["world"]!["objects"]!.AsArray();
        var older = new JsonArray();
        foreach (var node in objects.ToList())
        {
            var obj = node!.AsObject();
            var id = (string)obj["id"]!;
            if (id is "ash-washer" or "ash-lamp" or "ash-tub") continue;
            var copy = JsonNode.Parse(obj.ToJsonString())!.AsObject();
            copy.Remove("fixture");
            copy.Remove("lit");
            if (id == "ash-bed")
            {
                copy["block"] = JsonNode.Parse("{\"sx\":1.15,\"sz\":1.85}");
                copy["occupantId"] = "mira";
            }
            older.Add(copy);
        }
        older.Add(JsonNode.Parse("{\"id\":\"raised-shelf\",\"kind\":\"cupboard\",\"chunkId\":\"ash-house\",\"label\":\"Shelf\",\"x\":1,\"z\":1,\"yaw\":0,\"useX\":1,\"useZ\":2,\"block\":null,\"servings\":3,\"occupantId\":null}"));
        envelope["world"]!["objects"] = older;
        var loaded = SaveFormat.LoadWorld(envelope.ToJsonString());
        var ids = loaded.Objects.Select((obj) => obj.Id).ToList();
        foreach (var id in new[] { "ash-washer", "ash-lamp", "ash-tub", "raised-shelf" }) Assert.Contains(id, ids);
        var bed = loaded.Objects.First((obj) => obj.Id == "ash-bed");
        var freshBed = world.Objects.First((obj) => obj.Id == "ash-bed");
        Assert.Equal(JsJson.Stringify(freshBed.Block), JsJson.Stringify(bed.Block));
        Assert.Equal("mira", bed.OccupantId);
        Assert.Equal(freshBed.Fixture, bed.Fixture);
        Assert.True(loaded.Objects.First((obj) => obj.Id == "ash-lamp").Lit);
        loaded.Objects.First((obj) => obj.Id == "ash-lamp").Lit = false;
        var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(loaded));
        Assert.False(again.Objects.First((obj) => obj.Id == "ash-lamp").Lit);
        Assert.Single(again.Objects, (obj) => obj.Id == "raised-shelf");
    }

    [Fact]
    public void StillRejectsAnUnknownVersion()
    {
        var envelope = JsonNode.Parse(SaveFormat.SaveWorld(Worlds.CreateWorld(1)))!.AsObject();
        envelope["schemaVersion"] = 0;
        Assert.Contains("schema", Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld(envelope.ToJsonString())).Message);
        envelope["schemaVersion"] = SimSchema.SCHEMA_VERSION + 1;
        Assert.Contains("schema", Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld(envelope.ToJsonString())).Message);
    }

    [Fact]
    public void RoundTripsNeedsBondsMoneyAndHouseholdAfterTimePasses()
    {
        var world = Worlds.CreateWorld(5);
        SimLoop.Simulate(world, 20);
        var raw = SaveFormat.SaveWorld(world, "2026-11-10T00:00:00.000Z");
        var loaded = SaveFormat.LoadWorld(raw);
        Assert.Equal(SimSchema.SCHEMA_VERSION, loaded.SchemaVersion);
        Assert.Equal(world.Clock.Day, loaded.Clock.Day);
        Assert.Equal(world.Clock.Minute, loaded.Clock.Minute, 5);
        Assert.Equal(JsJson.Stringify(world.Relationships), JsJson.Stringify(loaded.Relationships));
        string People(World w) => string.Join(";", w.Agents.Select((a) => $"{a.Id},{JsJson.Stringify(a.Needs)},{a.Money},{a.X},{a.Z}"));
        Assert.Equal(People(world), People(loaded));
        Assert.Equal("ash:mira,jonah;birch:adele,ren;maple:nia;cedar:soren;willow:maren;moss:tess;orchard:hugo", string.Join(";", loaded.Households.Select((h) => $"{h.Id}:{string.Join(",", h.MemberIds)}")));
        Assert.Equal(JsJson.Stringify(world.Visits), JsJson.Stringify(loaded.Visits));
        Assert.Equal(world.Objects.First((o) => o.Id == "ash-fridge").Servings, loaded.Objects.First((o) => o.Id == "ash-fridge").Servings);
        Assert.Equal("{\"wishX\":0,\"wishZ\":0,\"interact\":false}", JsJson.Stringify(loaded.Control));
        // The look is the saved truth; the appearance is derived from it. (editLook is not ported: the
        // shape keys and the person's hair are set on the look directly.)
        var mira = Person(world, "mira");
        var look = JsJson.Clone(mira.Look);
        look.Person.Shape["height"] = 0.9;
        look.Person.Shape["eyeSize"] = 0.15;
        look.Person.Hair = new Pick { Id = "hair.crop" };
        LookApply.SetLook(mira, look);
        var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-11-10T00:00:00.000Z"));
        var appearance = Person(again, "mira").Appearance;
        Assert.Equal(0.9, appearance.Height);
        Assert.Equal(0.15, appearance.EyeSize);
        Assert.Equal("crop", appearance.Hair);
    }

    [Fact]
    public void CarriesALookSavedInWordsOverToSliders()
    {
        var world = Worlds.CreateWorld(1);
        var envelope = V1Envelope(world);
        var agents = envelope["world"]!["agents"]!.AsArray();
        agents[0]!["appearance"] = JsonNode.Parse("""
            {"skin":"#8c5a3c","hair":"bob","hairColor":"#1c1a1a","top":"#2c3e6b","bottom":"#4a3a32","shoes":"#241c18","eye":"#6a4328",
             "face":"angular","clothes":"collar","build":"slight","height":"tall","sex":"male","fat":"heavy","muscle":"muscular",
             "shoulders":"wide","chest":"flat","waist":"narrow","hips":"average","eyes":"wide","nose":"button","mouth":"full"}
            """);
        agents[1]!.AsObject().Remove("appearance");
        var loaded = SaveFormat.LoadWorld(envelope.ToJsonString());
        var look = loaded.Agents[0].Appearance;
        Assert.Equal("masculine", look.Frame);
        Assert.True(look.Height > 0.7);
        Assert.True(look.Weight > 0.7);
        Assert.True(look.Waist < 0.3);
        Assert.Equal(0.5, look.Hips);
        Assert.True(look.EyeSize > 0.7);
        Assert.True(look.NoseSize < 0.3);
        Assert.Equal("collar", look.TopStyle);
        Assert.Equal("bob", look.Hair);
        Assert.Equal("#8c5a3c", look.Skin);
        Assert.False(string.IsNullOrEmpty(loaded.Agents[1].Appearance.Hair));
        Assert.Equal(0.5, loaded.Agents[1].Appearance.Height);
        Assert.Equal("none", look.Print);
        Assert.Equal("none", look.Belt);
        Assert.Equal("none", look.Necklace);
        Assert.Equal("none", look.Earrings);
        Assert.Equal(0, look.Freckles);
    }

    [Fact]
    public void RejectsADifferentSchema()
    {
        var raw = SaveFormat.SaveWorld(Worlds.CreateWorld(1)).Replace("\"schemaVersion\":3", "\"schemaVersion\":99");
        Assert.Contains("schema", Assert.Throws<InvalidDataException>(() => SaveFormat.LoadWorld(raw)).Message);
    }

    [Fact]
    public void KeepsBondsWhenTheResidentChunkSetChanges()
    {
        var world = Worlds.CreateWorld(2);
        var before = JsJson.Stringify(world.Relationships);
        var mira = Person(world, "mira");
        mira.X = -29;
        mira.Z = 8;
        Streams.ApplyStream(world, 9, 2);
        Assert.Contains("cedar-house", world.ActiveChunks);
        Assert.DoesNotContain("ash-house", world.ActiveChunks);
        Assert.Equal(before, JsJson.Stringify(world.Relationships));
        Assert.Equal("ash-house", world.Households[0].HomeChunkId);
    }
}
