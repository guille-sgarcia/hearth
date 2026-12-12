using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/link.test.ts and test/purse.test.ts.</summary>
public class LinkTests
{
    static Agent P(World world, string id) => SimulateTests.Person(world, id);

    static void HoldOthers(World world, string id)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Id == id) continue;
            agent.Action = new SimAction { Type = "talk", PartnerId = id, Remaining = 100000 };
        }
    }

    [Fact]
    public void ShowsTheHouseholdPurseAndDoesNotPayTheDeskAtHome()
    {
        var world = Worlds.CreateWorld(3);
        var mira = P(world, "mira");
        Assert.Equal(40, Link.PurseMarks(world));
        Assert.Equal(40, mira.Money);
        Assert.Equal("simple", world.MoneyMode);
        HoldOthers(world, "mira");
        mira.X = 13.15;
        mira.Z = 7.15;
        mira.Action = new SimAction { Type = "use", ObjectId = "ash-desk", Verb = "work", Remaining = 5000 };
        world.Clock.Minute = 20 * 60;
        world.Clock.TimeScale = 90;
        SimLoop.Simulate(world, 1.2);
        Assert.Equal(40, mira.Money);
        Assert.DoesNotContain(world.Economy.Ledger, (entry) => entry.Kind == "wage");
    }

    [Fact]
    public void ReadsBondsFromTheRelationshipGraphAndChangesThemWhenPeopleTalk()
    {
        var world = Worlds.CreateWorld(4);
        Assert.Equal("Close", Link.BondTitle(world, "mira", "jonah"));
        Assert.Equal("Acquaintance", Link.BondTitle(world, "mira", "ren"));
        var mira = P(world, "mira");
        var ren = P(world, "ren");
        mira.X = ren.X;
        mira.Z = ren.Z + 0.4;
        mira.Action = new SimAction { Type = "talk", PartnerId = "ren", Remaining = 0.2 };
        ren.Action = new SimAction { Type = "talk", PartnerId = "mira", Remaining = 0.2 };
        SimLoop.Simulate(world, 0.4);
        Assert.NotEqual("Acquaintance", Link.BondTitle(world, "mira", "ren"));
    }

    [Fact]
    public void WalksTheLaneFromCharacterMindInsteadOfCuttingAcrossTheBlock()
    {
        var points = StreetMap.RouteTo(new Spot(21.2, 3.3), new Spot(6.55, 4.15), "ash-fridge");
        Assert.NotNull(points);
        Assert.Contains(points!, (point) => point.Z < 0);
        var last = points![^1];
        Assert.Equal(6.55, last.X, 1);
        Assert.Equal(4.15, last.Z, 1);
    }

    [Fact]
    public void PlacesASeatOnTheStreetWithTheBuildingTools()
    {
        var world = Worlds.CreateWorld(2);
        Assert.Empty(world.Building.Walls);
        Assert.Contains("Seat placed", Link.CallStreetTool(world));
        Assert.Contains("lane-seat", world.Building.Furniture.Select((piece) => piece.Id));
        var seat = world.Building.Furniture.First((piece) => piece.Id == "lane-seat");
        var at = Link.StreetPieceCity(world.Building, seat.Position);
        Assert.True(at.X > 30);
        Assert.True(at.Z > 8);
        Assert.Contains("Table placed", Link.CallStreetTool(world));
        Assert.Contains("Floor changed to tile", Link.CallStreetTool(world));
    }

    [Fact]
    public void KeepsThePurseAndTheNewBondAfterASave()
    {
        var world = Worlds.CreateWorld(6);
        var mira = P(world, "mira");
        mira.X = 13.15;
        mira.Z = 7.15;
        mira.Action = new SimAction { Type = "use", ObjectId = "ash-desk", Verb = "work", Remaining = 5000 };
        world.Clock.TimeScale = 90;
        SimLoop.Simulate(world, 1.2);
        Link.CallStreetTool(world);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-11-10T00:00:00.000Z"));
        Assert.Equal(mira.Money, P(loaded, "mira").Money);
        Assert.Equal(Link.BondTitle(world, "mira", "jonah"), Link.BondTitle(loaded, "mira", "jonah"));
        Assert.Equal(world.Building.Furniture.Select((piece) => piece.Id), loaded.Building.Furniture.Select((piece) => piece.Id));
    }

    // ---- purse.test.ts

    static World HourAtWork(bool alone)
    {
        var world = Worlds.CreateWorld(1);
        var mira = P(world, "mira");
        var harbor = Workplaces.WORK_SITES.First((site) => site.Id == "harbor");
        HoldOthers(world, "mira");
        if (alone) Actions.AttendWork(world, mira, "harbor", "alone");
        mira.X = harbor.UseX;
        mira.Z = harbor.UseZ;
        mira.Action = new SimAction { Type = "use", ObjectId = "ash-desk", Verb = "work", Remaining = 5000 };
        world.Clock.TimeScale = 60;
        SimLoop.Simulate(world, 1);
        return world;
    }

    static double MarksOf(World world, string householdId) => world.Economy.Households.FirstOrDefault((home) => home.Id == householdId)?.Marks ?? -1;

    static double Wages(World world) => world.Economy.Ledger.OfType<WageEntry>().Sum((entry) => entry.Marks);

    [Fact]
    public void PaysAWorkplaceHourOnceWhenTheShiftIsAlsoLeftRunning()
    {
        var harbor = Workplaces.WORK_SITES.First((site) => site.Id == "harbor");
        var stall = Workplaces.WORK_SITES.First((site) => site.Id == "ellison-stall");
        var stood = HourAtWork(false);
        var both = HourAtWork(true);
        var hour = Workplaces.WageOf(harbor) + Workplaces.WageOf(stall);
        Assert.Equal(hour, Link.PurseMarks(stood) - 40);
        Assert.Equal(hour, Link.PurseMarks(both) - 40);
        Assert.Equal(Workplaces.WageOf(harbor), Wages(stood));
        var mira = P(both, "mira");
        var jonah = P(both, "jonah");
        Assert.Equal(Link.PurseMarks(both), mira.Money);
        Assert.Equal(mira.Money, jonah.Money);
        Assert.Equal(0, Wages(both));
    }

    [Fact]
    public void TakesAPurchaseAtTheOpenStallFromThatHouseholdsPurse()
    {
        var world = Worlds.CreateWorld(2);
        var nia = P(world, "nia");
        var stall = Workplaces.WORK_SITES.First((site) => site.Id == "ellison-stall");
        var price = LaneShop.ShopHourlyMarks();
        Assert.Equal(3, price);
        Assert.Equal(22, MarksOf(world, "maple"));
        nia.X = stall.UseX;
        nia.Z = stall.UseZ;
        Assert.Equal(price, LaneShop.BuyFromOpenStall(world, nia));
        Assert.Equal(22 - price, MarksOf(world, "maple"));
        Assert.Equal(22 - price, nia.Money);
        Assert.Equal(40, Link.PurseMarks(world));
        Assert.Contains(world.Economy.Ledger.OfType<SpendEntry>(), (entry) => entry.CharacterId == "nia" && entry.Marks == price);

        world.Clock.Minute = 22 * 60;
        Assert.Equal(0, LaneShop.BuyFromOpenStall(world, nia));
        Assert.Equal(22 - price, MarksOf(world, "maple"));

        world.Clock.Minute = 10 * 60;
        nia.X = 0;
        nia.Z = 0;
        Assert.Equal(0, LaneShop.BuyFromOpenStall(world, nia));
        Assert.Equal(22 - price, MarksOf(world, "maple"));

        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Select((home) =>
                home.Id == "maple" ? home with { Marks = 2, Envelopes = new Envelopes { Shelter = 2, Provisions = 0, Leisure = 0 } } : home).ToList(),
        };
        nia.X = stall.UseX;
        nia.Z = stall.UseZ;
        Assert.Equal(0, LaneShop.BuyFromOpenStall(world, nia));
        Assert.Equal(2, MarksOf(world, "maple"));
    }
}
