using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Relationships;
using Xunit;
using static Hearth.Core.Relationships.Bonds;
using static Hearth.Core.Relationships.CityPersist;
using static Hearth.Core.Relationships.Neighborhood;
using static Hearth.Core.Relationships.Showcase;
using static Hearth.Core.Tests.Relationships.R;

namespace Hearth.Core.Tests.Relationships;

static class SceneX
{
    public static Presence? Of(this NeighborhoodScene scene, string personId) => scene.Presence.FirstOrDefault((row) => row.PersonId == personId);
    public static List<string> Beside(this NeighborhoodScene scene, string personId) =>
        scene.Seats.FirstOrDefault((seat) => seat.PersonId == personId)?.Beside ?? new List<string>();
}

/// <summary>relationships/test/neighborhood.test.ts.</summary>
public class NeighborhoodTests
{
    static readonly string[] AB = { "ada", "beck" };

    [Fact]
    public void SendsWarmPeopleToVisitAndSitOnTheSameSofa()
    {
        var city = FriendsVisit();
        var before = SerializeCity(city);
        var scene = ArrangeNeighborhood(city, ShowcaseMap(AB));
        Assert.Equal(before, SerializeCity(city));
        Assert.Contains("ada visits beck at Cinder Court house", scene.Lines);
        Assert.Contains("ada sits with beck at Cinder Court house", scene.Lines);
        Assert.Empty(scene.Avoidances);
        Assert.Contains("affection", scene.Visits[0].Reasons);
        Assert.Contains("affection", scene.Together[0].Reasons);
        Assert.Equal(("beck-home", "visiting"), (scene.Of("ada")!.PlaceId, scene.Of("ada")!.Posture));
        Assert.Equal(("beck-home", "hosting"), (scene.Of("beck")!.PlaceId, scene.Of("beck")!.Posture));
        Assert.Contains("beck", scene.Beside("ada"));
    }

    [Fact]
    public void KeepsTheHarmedPersonOutOfTheVisitAndOffTheSharedSeat()
    {
        var scene = ArrangeNeighborhood(AfterBetrayal(), ShowcaseMap(AB));
        Assert.Contains("beck avoids ada", scene.Lines);
        Assert.DoesNotContain(scene.Lines, (line) => line.StartsWith("ada visits") || line.StartsWith("beck visits"));
        Assert.Empty(scene.Together);
        Assert.Equal("ada-home", scene.Of("ada")?.PlaceId);
        Assert.Equal("beck-home", scene.Of("beck")?.PlaceId);
        Assert.Contains("betrayal-scar", scene.Avoidances[0].Reasons);
    }

    [Fact]
    public void SeatsColleaguesTogetherAtWorkWithoutAHomeVisit()
    {
        var scene = ArrangeNeighborhood(Colleagues(), ShowcaseMap(AB));
        Assert.Empty(scene.Visits);
        Assert.Contains(scene.Lines, (line) => line.Contains("sits with") && line.Contains("Harbor desk"));
        Assert.Contains("respect", scene.Together[0].Reasons);
        Assert.All(scene.Presence, (row) => Assert.Equal(("harbor-desk", "gathered"), (row.PlaceId, row.Posture)));
        Assert.Contains("beck", scene.Beside("ada"));
    }

    [Fact]
    public void DrawsTheThreeNeighborhoodReadingsIntoOnePicture()
    {
        var svg = RenderShowcaseSvg();
        foreach (var part in new[] { "Who visits", "Who avoids", "Who sits together", "data-visit=\"ada beck\"", "data-avoid=\"beck ada\"",
                     "data-posture=\"visiting\"", "data-posture=\"gathered\"", "Harbor desk", "Cinder Court house" })
            Assert.Contains(part, svg);
    }
}

/// <summary>relationships/test/persistence.test.ts.</summary>
public class PersistenceTests
{
    static CityRelationships LivedInCity()
    {
        var city = Interact(At(BlankCity(), "kiln-market", new[] { "ada", "beck" }, 100), "kiln-market", "ada", "beck", "pleasant_talk", 120).City;
        city = AddPerson(city, "cho", "east-lane", null);
        return Arrive(city, "ada", "ada-home", 200);
    }

    static string TempDir()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hearth-relationships-" + Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        return directory;
    }

    [Fact]
    public void RoundTripsOneCityDocumentAndTheBehaviorThatDocumentImplies()
    {
        var city = LivedInCity();
        var directory = TempDir();
        try
        {
            var filePath = Path.Combine(directory, "cinder.relationships.json");
            SaveCity(city, filePath);
            var loaded = LoadCity(filePath);
            Assert.Equal(SerializeCity(city), SerializeCity(loaded));
            Same(InfluenceOn(city, "beck", "ada"), InfluenceOn(loaded, "beck", "ada"));
            Same(GetBond(city, "beck", "ada"), GetBond(loaded, "beck", "ada"));
            Assert.Equal(2, BondsCrossingHouseholds(loaded).Count);
            Assert.Equal("ada-home", loaded.People.First((p) => p.Id == "ada").PlaceId);
            Assert.Equal("cinder-court", loaded.People.First((p) => p.Id == "beck").HouseholdId);

            using var saved = JsonDocument.Parse(SerializeCity(loaded));
            Assert.Equal("cinder-reach", saved.RootElement.GetProperty("cityId").GetString());
            Assert.Equal(new[] { "residence", "residence", "shop" },
                saved.RootElement.GetProperty("places").EnumerateArray().Select((p) => p.GetProperty("kind").GetString()).OrderBy((k) => k, System.StringComparer.Ordinal));
            Assert.DoesNotMatch("lotId|activeLot|switchLot|householdGraph", saved.RootElement.GetRawText());
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void IsStableAcrossASecondSaveAndDoesNotMutateTheCityItSerialized()
    {
        var city = LivedInCity();
        var once = SerializeCity(city);
        Assert.Equal(once, SerializeCity(DeserializeCity(once)));
        Assert.Equal(once, SerializeCity(city));
        var directory = TempDir();
        try
        {
            var filePath = Path.Combine(directory, "again.json");
            SaveCity(city, filePath);
            SaveCity(AdvanceCity(city, 0), filePath);
            Assert.Equal(once, SerializeCity(LoadCity(filePath)));
        }
        finally { Directory.Delete(directory, true); }
    }

    static string With(string json, string key, string rawValue)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        node[key] = System.Text.Json.Nodes.JsonNode.Parse(rawValue);
        return node.ToJsonString();
    }

    [Fact]
    public void RejectsASaveThatIsNotThisCitySchema()
    {
        var good = SerializeCity(LivedInCity());
        Assert.Throws<CityRelationshipError>(() => DeserializeCity(With(good, "schemaVersion", "2")));
        Throws(() => DeserializeCity(With(good, "lotId", "\"ellison\"")), "unknown field lotId");
        Throws(() => DeserializeCity("{"), "not valid JSON");
        using var doc = JsonDocument.Parse(good);
        var first = doc.RootElement.GetProperty("bonds")[0].GetRawText();
        Throws(() => DeserializeCity(With(good, "bonds", $"[{first}]")), "missing its pair");
    }
}

/// <summary>Every scripted scenario in fixtures/relationships.json, replayed in C# and compared to the TypeScript text.</summary>
public class RelationshipsFixtureTests
{
    static JsonElement Fixture()
    {
        var path = Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", "relationships.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement;
    }

    static CityRelationships Run(JsonElement ops)
    {
        var city = CreateCity("x");
        foreach (var op in ops.EnumerateArray())
        {
            var a = op.EnumerateArray().ToArray();
            string S(int i) => a[i].GetString()!;
            double N(int i) => a[i].GetDouble();
            city = S(0) switch
            {
                "city" => CreateCity(S(1)),
                "person" => Person(city, S(1), S(2), a.Length > 3 ? N(3) : null),
                "place" => AddPlace(city, S(1), S(2), S(3), a.Length > 4 ? S(4) : null),
                "arrive" => Arrive(city, S(1), S(2), N(3)),
                "meet" => Interact(city, S(1), S(2), S(3), S(4), N(5)).City,
                "advance" => AdvanceCity(city, N(1)),
                "home" => SetHomeHousehold(city, S(1), S(2)),
                var k => throw new System.InvalidOperationException(k),
            };
        }
        return city;
    }

    static void Match(JsonElement want, BehaviorInfluence got, string label)
    {
        var fields = typeof(BehaviorInfluence).GetFields().ToDictionary((f) => char.ToLowerInvariant(f.Name[0]) + f.Name[1..]);
        Assert.Equal(fields.Keys.OrderBy((k) => k, System.StringComparer.Ordinal), want.EnumerateObject().Select((p) => p.Name).OrderBy((k) => k, System.StringComparer.Ordinal));
        foreach (var property in want.EnumerateObject())
        {
            var value = fields[property.Name].GetValue(got);
            string text = property.Value.ValueKind switch
            {
                JsonValueKind.Number => Hearth.Core.Js.JsNumber.Format((double)value!),
                JsonValueKind.True or JsonValueKind.False => ((bool)value!) ? "true" : "false",
                JsonValueKind.Null => value == null ? "null" : "set",
                JsonValueKind.Array => string.Join(",", (List<string>)value!),
                _ => (string)value!,
            };
            string expected = property.Value.ValueKind switch
            {
                JsonValueKind.Number => Hearth.Core.Js.JsNumber.Format(property.Value.GetDouble()),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null => "null",
                JsonValueKind.Array => string.Join(",", property.Value.EnumerateArray().Select((e) => e.GetString())),
                _ => property.Value.GetString()!,
            };
            Assert.True(expected == text, $"{label}.{property.Name}: want {expected}, got {text}");
        }
    }

    [Fact]
    public void EveryScenarioMatchesTheTypeScriptPackage()
    {
        var fixture = Fixture();
        var count = 0;
        foreach (var scenario in fixture.GetProperty("scenarios").EnumerateArray())
        {
            var name = scenario.GetProperty("name").GetString()!;
            var city = Run(scenario.GetProperty("ops"));
            var saved = SerializeCity(city);
            var want = scenario.GetProperty("saved").GetString()!;
            Assert.True(want == saved, $"{name} saved: {Hearth.Core.Tests.Sim.SaveTests.FirstDifference(want, saved)}");
            Assert.Equal(want, SerializeCity(DeserializeCity(saved)));

            foreach (var row in scenario.GetProperty("influence").EnumerateArray())
            {
                var a = row.GetProperty("a").GetString()!;
                var b = row.GetProperty("b").GetString()!;
                Match(row.GetProperty("social"), InfluenceOn(city, a, b, Ctx("social")), $"{name} {a}->{b} social");
                Match(row.GetProperty("meal"), InfluenceOn(city, a, b, Ctx("meal", "kiln-market")), $"{name} {a}->{b} meal");
            }

            var people = scenario.GetProperty("people").EnumerateArray().Select((e) => e.GetString()!).ToList();
            var map = ShowcaseMap(people);
            var gathering = scenario.GetProperty("gathering");
            if (gathering.ValueKind == JsonValueKind.Object)
                map.Gathering = new GatheringPlan(gathering.GetProperty("hostId").GetString()!, gathering.GetProperty("placeId").GetString()!);
            var scene = ArrangeNeighborhood(city, map);
            Assert.Equal(scenario.GetProperty("lines").EnumerateArray().Select((e) => e.GetString()), scene.Lines);
            var svg = RenderNeighborhoodSvg(scene, map, name);
            var wantSvg = scenario.GetProperty("svg").GetString()!;
            Assert.True(wantSvg == svg, $"{name} svg: {Hearth.Core.Tests.Sim.SaveTests.FirstDifference(wantSvg, svg)}");
            count++;
        }
        Assert.Equal(15, count);
        Assert.Equal(fixture.GetProperty("showcase").GetString(), RenderShowcaseSvg());
    }
}
