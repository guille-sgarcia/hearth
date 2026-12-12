using System;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim;
using Xunit;
using EconomyHousehold = Hearth.Core.Economy.Household;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/housing.test.ts.</summary>
public class HousingTests
{
    static double MarksOf(World world, string householdId) =>
        world.Economy.Households.FirstOrDefault((item) => item.Id == householdId)?.Marks ?? -1;

    /// <summary>Put the economy clock just before the next rent bill and keep the day clock with it.</summary>
    static void ArmRent(World world, double secondsBefore)
    {
        var period = world.Economy.RentPeriodSimSeconds;
        var due = (Math.Floor(world.Economy.ClockSimSeconds / period) + 1) * period;
        var at = due - secondsBefore;
        world.Economy = world.Economy with { ClockSimSeconds = at };
        world.EconomyRemainder = 0;
        var minutes = at / 60;
        world.Clock.Day = 1 + Math.Floor(minutes / 1440);
        world.Clock.Minute = minutes % 1440;
        world.Clock.Accumulator = 0;
        world.Clock.TimeScale = 1;
    }

    [Fact]
    public void ChargesMoreForTheLargerHouse()
    {
        Assert.True(HomeHousing.RentMarks("maple-house") > HomeHousing.RentMarks("ash-house"));
        Assert.True(HomeHousing.PurchaseMarks("maple-house") > HomeHousing.PurchaseMarks("ash-house"));
        Assert.Equal(HomeHousing.RentMarks("maple-house") * 4, HomeHousing.PurchaseMarks("maple-house"));
    }

    [Fact]
    public void StartsAshRentingAndMapleOwning()
    {
        var world = Worlds.CreateWorld(1);
        Assert.Equal("rent", world.Households.First((item) => item.Id == "ash").Tenure);
        Assert.Equal("own", world.Households.First((item) => item.Id == "maple").Tenure);
        Assert.Equal(HomeHousing.RentMarks("ash-house"), world.Economy.Households.First((item) => item.Id == "ash").WeeklyRentMarks);
        Assert.Equal(0, world.Economy.Households.First((item) => item.Id == "maple").WeeklyRentMarks);
        Assert.True(MarksOf(world, "ash") < HomeHousing.PurchaseMarks("maple-house"));
        var nia = world.Agents.First((agent) => agent.Id == "nia");
        Assert.Equal("maple-house", Layout.InsideClosedHouse(nia.X, nia.Z)?.Id);
        Assert.False(Layout.PointBlocked(nia.X, nia.Z));
    }

    [Fact]
    public void TakesRentFromThePurseWhenTheClockIsDueAndLeavesAnOwnedHomeAlone()
    {
        var world = Worlds.CreateWorld(2);
        ArmRent(world, 20);
        var ashBefore = MarksOf(world, "ash");
        var mapleBefore = MarksOf(world, "maple");
        var mira = world.Agents.First((agent) => agent.Id == "mira");
        SimLoop.Simulate(world, 1);
        var rent = HomeHousing.RentMarks("ash-house");
        Assert.Equal(ashBefore - rent, MarksOf(world, "ash"));
        Assert.Equal(ashBefore - rent, mira.Money);
        Assert.Equal(mapleBefore, MarksOf(world, "maple"));
        var bill = world.Economy.Ledger.OfType<RentEntry>().FirstOrDefault((entry) => entry.HouseholdId == "ash");
        Assert.Equal(rent, bill?.Marks ?? 0);
        Assert.Equal(0, bill?.Unpaid ?? 1);
        Assert.DoesNotContain(world.Economy.Ledger.OfType<RentEntry>(), (entry) => entry.HouseholdId == "maple");
        Assert.Equal("", HomeHousing.RentNote(world, "ash"));
        Assert.Equal("", HomeHousing.RentNote(world, "maple"));
    }

    [Fact]
    public void ShowsAMissedRentPaymentInsideTheRentedHome()
    {
        var world = Worlds.CreateWorld(7);
        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Select((item) => item.Id == "ash" ? Money.DrawMarks(item, item.Marks).Household : item).ToList(),
        };
        ArmRent(world, 20);
        var mira = world.Agents.First((agent) => agent.Id == "mira");
        SimLoop.Simulate(world, 1);
        var rent = HomeHousing.RentMarks("ash-house");
        var ash = world.Economy.Households.First((item) => item.Id == "ash");
        Assert.Equal(0, ash.Marks);
        Assert.Equal(rent, ash.Arrears);
        Assert.Equal("ash-house", ash.ResidencePlaceId);
        Assert.Equal("rent", world.Households.First((item) => item.Id == "ash").Tenure);
        Assert.Equal($"Rent unpaid · {rent}", HomeHousing.RentNote(world, "ash"));
        Assert.Equal("", HomeHousing.RentNote(world, "maple"));
        var homeX = mira.X;
        var homeZ = mira.Z;
        mira.X = 10;
        mira.Z = 0;
        Assert.Equal("", HomeHousing.RentNote(world, "ash"));
        mira.X = homeX;
        mira.Z = homeZ;
        Assert.Equal($"Rent unpaid · {rent}", HomeHousing.RentNote(world, "ash"));
    }

    [Fact]
    public void StopsTheClockBillAfterThePurseBuysTheHouse()
    {
        var world = Worlds.CreateWorld(3);
        Assert.True(HomeHousing.SetTenure(world, "ash", "own").Ok);
        Assert.Equal(40 - HomeHousing.PurchaseMarks("ash-house"), MarksOf(world, "ash"));
        Assert.Equal("own", world.Households.First((item) => item.Id == "ash").Tenure);
        ArmRent(world, 20);
        var before = MarksOf(world, "ash");
        SimLoop.Simulate(world, 1);
        Assert.Equal(before, MarksOf(world, "ash"));
        Assert.DoesNotContain(world.Economy.Ledger.OfType<RentEntry>(), (entry) => entry.HouseholdId == "ash");
    }

    [Fact]
    public void RefusesAHouseThePurseCannotBuyAndCanGoBackToRent()
    {
        var world = Worlds.CreateWorld(4);
        Assert.True(HomeHousing.SetTenure(world, "maple", "rent").Ok);
        Assert.Equal(HomeHousing.RentMarks("maple-house"), world.Economy.Households.First((item) => item.Id == "maple").WeeklyRentMarks);
        var before = MarksOf(world, "maple");
        Assert.False(HomeHousing.SetTenure(world, "maple", "own").Ok);
        Assert.Equal(before, MarksOf(world, "maple"));
        Assert.Equal("rent", world.Households.First((item) => item.Id == "maple").Tenure);
    }

    [Fact]
    public void SwitchesHouseholdWithoutMovingAnyoneOrLoadingAnotherCity()
    {
        var world = Worlds.CreateWorld(5);
        var placed = world.Agents.Select((agent) => (agent.Id, agent.X, agent.Z)).ToList();
        var objects = world.Objects;
        var minute = world.Clock.Minute;
        var mira = world.Agents.First((agent) => agent.Id == "mira");
        var nia = world.Agents.First((agent) => agent.Id == "nia");
        Assert.True(HomeHousing.SwitchHousehold(world, "maple").Ok);
        Assert.Equal("nia", world.Agents.First((agent) => agent.Role == "player").Id);
        Assert.Equal("resident", mira.Role);
        Assert.Equal(placed, world.Agents.Select((agent) => (agent.Id, agent.X, agent.Z)).ToList());
        Assert.Same(objects, world.Objects);
        Assert.Equal(minute, world.Clock.Minute);
        Assert.Contains("maple-house", world.ActiveChunks);
        Assert.True(HomeHousing.SwitchHousehold(world, "ash").Ok);
        Assert.Equal("mira", world.Agents.First((agent) => agent.Role == "player").Id);
        Assert.Equal("resident", nia.Role);
    }

    [Fact]
    public void KeepsTenureAndTheOtherHouseholdInASave()
    {
        var world = Worlds.CreateWorld(6);
        HomeHousing.SetTenure(world, "ash", "own");
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "2026-12-07T00:00:00.000Z"));
        Assert.Equal("own", loaded.Households.First((item) => item.Id == "ash").Tenure);
        Assert.Equal("own", loaded.Households.First((item) => item.Id == "maple").Tenure);
        Assert.Equal("maple", loaded.Agents.First((agent) => agent.Id == "nia").HouseholdId);
        Assert.Equal(0, loaded.Economy.Households.First((item) => item.Id == "ash").WeeklyRentMarks);
    }
}
