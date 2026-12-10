using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Economy;
using Hearth.Core.Tests.Building;
using Xunit;
using BuildingValidate = Hearth.Core.Building.Validate;

namespace Hearth.Core.Tests.Fixtures;

/// <summary>
/// Saves written by the TypeScript build (game/tools/export-fixtures.ts) read into the port and
/// written back must give the same text. The same steps replayed in C# must also give that text.
/// </summary>
public class FixtureTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(Gltf.RepoRoot(), "game", "tests", "fixtures", name));

    public static IEnumerable<object[]> BuildingFixtures() => new[]
    {
        new object[] { "building-sample.json" },
        new object[] { "building-stone.json" },
        new object[] { "building-timber.json" },
        new object[] { "building-brick.json" },
        new object[] { "building-ash-loft.json" },
        new object[] { "building-edited.json" },
    };

    public static IEnumerable<object[]> EconomyFixtures() => new[]
    {
        new object[] { "economy-start.json" },
        new object[] { "economy-week.json" },
    };

    [Theory]
    [MemberData(nameof(BuildingFixtures))]
    public void ABuildingSaveFromTheTypeScriptBuildRoundTripsToTheSameJson(string name)
    {
        var raw = Fixture(name);
        var model = BuildingIndex.DeserializeBuilding(raw);
        Assert.Equal(raw, BuildingIndex.SerializeBuilding(model));
        Assert.Equal(raw, BuildingIndex.SerializeBuilding(Model.CloneModel(model)));
    }

    [Theory]
    [MemberData(nameof(EconomyFixtures))]
    public void AnEconomySaveFromTheTypeScriptBuildRoundTripsToTheSameJson(string name)
    {
        var raw = Fixture(name);
        var state = EconomyJson.Deserialize(raw);
        Assert.Equal(raw, EconomyJson.Serialize(state));
        Simulate.CreateEconomy(new EconomyOptions
        {
            ClockSimSeconds = state.ClockSimSeconds,
            City = state.City,
            Careers = state.Careers,
            Actions = state.Actions,
            Households = state.Households,
            Leases = state.Leases,
            Stalls = state.Stalls,
        });
    }

    [Fact]
    public void TheSampleHousesBuiltInCSharpMatchTheTypeScriptSaves()
    {
        Assert.Equal(Fixture("building-sample.json"), BuildingIndex.SerializeBuilding(Sample.SampleHousehold()));
        Assert.Equal(Fixture("building-stone.json"), BuildingIndex.SerializeBuilding(Sample.StoneNeighbor()));
        Assert.Equal(Fixture("building-timber.json"), BuildingIndex.SerializeBuilding(Sample.TimberHouse()));
        Assert.Equal(Fixture("building-brick.json"), BuildingIndex.SerializeBuilding(Sample.BrickHouse()));
        Assert.Equal(Fixture("building-ash-loft.json"), BuildingIndex.SerializeBuilding(AshLoft.AddAshLoft(Sample.SampleHousehold())));
    }

    private static HouseholdModel Must(BuildingResult<HouseholdModel> result)
    {
        Assert.True(result.Ok, string.Join("; ", result.Issues.Select((item) => item.Message)));
        return result.Value!;
    }

    /// <summary>`editedHouse()` in export-fixtures.ts, step for step.</summary>
    private static HouseholdModel EditedHouse()
    {
        var m = Sample.CreateHousehold("fixture", "cinder-lane-house");
        m = Must(BuildingValidate.TryAddRoom(m, "hall", B.P(0, 0), B.P(6, 5)));
        m = Must(BuildingValidate.TryAddRoom(m, "loft", B.P(0, 0), B.P(6, 5), 2.2, 1));
        m = Stories.CoverClosedRooms(m);
        m = Must(BuildingValidate.TryAddOpening(m, B.Opening("door", "hall-south", "door", 1, 0.9, 2.05, 0)));
        m = Must(BuildingValidate.TrySetOpeningStyle(m, "door", "plank"));
        m = Must(BuildingValidate.TryAddFurniture(m, B.Piece("bed", "bed", 1.2, 3.5, 1.4, 2)));
        m = Must(BuildingValidate.TryAddFurniture(m, B.Piece("pantry", "food_storage", 5.4, 0.6, 0.8, 0.6, Math.PI / 2)));
        m = Must(BuildingValidate.TryAddStair(m, new StairRun { Id = "stair", Position = B.P(4, 3.5), Rotation = 0, Width = 0.9, Run = 2.4, Rise = 2.88, Steps = 16 }));
        m = Stories.RaiseForStair(m);
        var ground = Rooms.DeriveRooms(m).First((room) => room.Story == 0);
        m = Must(BuildingValidate.TrySetFloor(m, ground.Id, "tile"));
        m = Must(Revise.TrySetInterior(m, "hall-north", "limewash"));
        if (m.Roofs.Count > 0) m = Must(BuildingValidate.TrySetRoofColor(m, m.Roofs[0].Id, "slate-dark"));
        Func<Vec2, bool> street = (_) => false;
        m = Must(Revise.TryAddPath(m, new YardPath { Id = "walk", A = B.P(1.45, -0.5), B = B.P(1.45, -4), Width = 1.1 }, street));
        m = Must(Revise.TryAddFence(m, new YardFence { Id = "pickets", A = B.P(-2, -4), B = B.P(0.5, -4), Kind = "picket" }, street));
        m = Must(Revise.TryAddHedge(m, new YardHedge { Id = "box", A = B.P(3, -4), B = B.P(6, -4) }, street));
        m = Must(Revise.TrySetPlant(m, "lawn"));
        m = Must(Revise.TrySetPlant(m, null));
        m = Must(Revise.TryAddTerrain(m, new TerrainPatch { Id = "mound", Kind = "rise", X = 10, Z = 10, Radius = 3, Height = 0.5 }));
        m = Must(Revise.TryClaimAddress(m, new AddressClaim { Id = "addr", Name = "Ash Row", X = 20, Z = 0 }, (_) => null));
        m = Must(Revise.TrySetFoundation(m, 0.4));
        m = Must(Revise.TrySetFoundation(m, null));
        m.Storage["pantry"] = new FoodStorageState { Capacity = 10, Items = new List<StoredFood>() };
        m.Beds["bed"] = new BedState { OccupantId = null, RestPerMinute = 3 };
        m = Must(Interact.StoreFood(m, "pantry", new StoredFood { Id = "loaf", Name = "Oat loaf", Portions = 3 }));
        var slept = Interact.SleepInBed(m, "bed", "resident", 12);
        Assert.True(slept.Ok);
        return slept.Value!.Model;
    }

    [Fact]
    public void AnEditedHouseBuiltInCSharpMatchesTheTypeScriptSave()
    {
        Assert.Equal(Fixture("building-edited.json"), BuildingIndex.SerializeBuilding(EditedHouse()));
    }

    /// <summary>`economyWeek()` in export-fixtures.ts, step for step.</summary>
    private static EconomyState EconomyWeek()
    {
        var state = Simulate.CreateEconomy(new EconomyOptions
        {
            Households = new List<Household> { Hearth.Core.Economy.Catalog.EllisonHousehold(), Hearth.Core.Economy.Catalog.KeelHousehold() },
        });
        CityPlace Place(string id) => state.City.Places.First((item) => item.Id == id);
        var desk = Place("harbor-desk");
        var press = Place("press-room");
        var stall = Place("ellison-stall");
        var market = Place("kiln-market");
        var working = new[]
        {
            new Presence("mira-ellison", desk.X, desk.Z),
            new Presence("jonah-ellison", press.X, press.Z),
            new Presence("bram-keel", stall.X, stall.Z),
        };
        for (var day = 0; day < 7; day += 1)
        {
            state = Simulate.Advance(state, new Presence[0], 8 * Time.HOUR_SIM_SECONDS);
            state = Simulate.Advance(state, working, 8 * Time.HOUR_SIM_SECONDS);
            if (day == 2 || day == 5)
            {
                var bread = Spend.TrySpend(state, "mira-ellison", "buy-bread", new Point(market.X, market.Z));
                if (bread.Accepted) state = bread.State;
                var broth = Spend.TrySpend(state, "jonah-ellison", "stall-broth", new Point(stall.X, stall.Z));
                if (broth.Accepted) state = broth.State;
            }
            state = Simulate.Advance(state, new Presence[0], Time.DAY_SIM_SECONDS - 16 * Time.HOUR_SIM_SECONDS);
        }
        var moved = Housing.TryMoveHome(state, "ellison", "orchard-house");
        if (moved.Accepted) state = moved.State;
        state = Simulate.Advance(state, new Presence[0], Time.WEEK_SIM_SECONDS);
        return state;
    }

    [Fact]
    public void AnEconomyRunInCSharpMatchesTheTypeScriptSave()
    {
        Assert.Equal(Fixture("economy-start.json"), EconomyJson.Serialize(Simulate.CreateEconomy()));
        Assert.Equal(Fixture("economy-week.json"), EconomyJson.Serialize(EconomyWeek()));
    }
}
