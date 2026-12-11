using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Xunit;
using static Hearth.Core.Economy.Catalog;
using static Hearth.Core.Economy.Time;

namespace Hearth.Core.Tests.Economy;

internal static class Econ
{
    public static Household Ellison(EconomyState state) =>
        Assert.Single(state.Households, (item) => item.Id == "ellison");

    public static Point At(string placeId, EconomyState state)
    {
        var place = Places.PlaceById(state.City, placeId);
        Assert.NotNull(place);
        return new Point(place!.X, place.Z);
    }

    public static Presence Stand(string characterId, Point point) => new(characterId, point.X, point.Z);

    public static List<WageEntry> Wages(EconomyState state) => state.Ledger.OfType<WageEntry>().ToList();

    public static Career Career(EconomyState state, string id)
    {
        var career = state.Careers.FirstOrDefault((item) => item.Id == id);
        Assert.NotNull(career);
        return career!;
    }
}

// week.test.ts
public class WeekTests
{
    private static EconomyState LiveWeek(bool atWork)
    {
        var state = Simulate.CreateEconomy();
        var career = Econ.Career(state, "harbor-clerk");
        var home = Econ.Stand("mira-ellison", Econ.At("cinder-lane-house", state));
        var desk = Econ.Stand("mira-ellison", Econ.At("harbor-desk", state));
        var duringShift = atWork ? desk : home;
        var morning = career.ShiftStartSeconds;
        var shift = career.ShiftEndSeconds - career.ShiftStartSeconds;
        var evening = DAY_SIM_SECONDS - career.ShiftEndSeconds;

        for (var day = 0; day < 7; day += 1)
        {
            state = Simulate.Advance(state, new[] { home }, morning);
            state = Simulate.Advance(state, new[] { duringShift }, shift);
            state = Simulate.Advance(state, new[] { home }, evening);
        }
        return state;
    }

    private static string? BlockAway(EconomyState state, Point market)
    {
        var bread = Spend.TrySpend(state, "mira-ellison", "buy-bread", new Point(market.X + 1000, market.Z));
        return bread.Accepted ? null : bread.Reason;
    }

    [Fact]
    public void PaysTheHarborShiftChargesTheHouseRentOnceAndBlocksAnUnaffordableTable()
    {
        var started = Simulate.CreateEconomy();
        var career = Econ.Career(started, "harbor-clerk");
        var step = career.Steps[0];

        var state = LiveWeek(true);
        var home = Econ.At("cinder-lane-house", state);
        var market = Econ.At("kiln-market", state);
        var ellison = Econ.Ellison(state);
        var desk = Places.PlaceById(state.City, "harbor-desk")!;
        var house = Places.PlaceById(state.City, "cinder-lane-house")!;
        Assert.True(JsMath.Hypot(desk.X - house.X, desk.Z - house.Z) > desk.Radius + house.Radius);

        var shiftSeconds = career.ShiftEndSeconds - career.ShiftStartSeconds;
        var blocks = (shiftSeconds / step.BlockSimSeconds) * 7;
        var expectedWages = blocks * step.Marks;
        var paid = Econ.Wages(state);
        Assert.Equal(WEEK_SIM_SECONDS, state.ClockSimSeconds);
        Assert.Equal(7 * DAY_SIM_SECONDS, WEEK_SIM_SECONDS);
        Assert.Equal(expectedWages, paid.Sum((entry) => entry.Marks));
        Assert.All(paid, (entry) => Assert.True(entry.PlaceId == "harbor-desk" && entry.StepId == step.Id));
        Assert.All(paid, (entry) => Assert.Equal("mira-ellison", entry.CharacterId));

        var rent = state.Ledger.OfType<RentEntry>().ToList();
        Assert.Single(rent);
        Assert.Equal("rent", rent[0].Kind);
        Assert.Equal(ELLISON_WEEKLY_RENT, rent[0].Marks);
        Assert.Equal(0, rent[0].Unpaid);
        Assert.Equal(WEEK_SIM_SECONDS, rent[0].At);
        Assert.Equal("cinder-lane-house", rent[0].ResidencePlaceId);

        Assert.Equal(ELLISON_STARTING_MARKS + expectedWages - ELLISON_WEEKLY_RENT, ellison.Marks);
        Assert.Equal(0, ellison.Arrears);
        Assert.Equal("cinder-lane-house", ellison.ResidencePlaceId);
        Assert.DoesNotContain(state.Ledger, (entry) => entry.Kind == "move");
        Assert.Equal(8, ellison.Envelopes.Shelter);
        Assert.Equal(124, ellison.Envelopes.Provisions);
        Assert.Equal(64, ellison.Envelopes.Leisure);
        Assert.Equal(196, ellison.Marks);

        var saved = EconomyJson.Deserialize(EconomyJson.Serialize(state));
        Assert.Equal(1, saved.SchemaVersion);
        Assert.Equal(ellison.Marks, saved.Households[0].Marks);
        Assert.Equal(desk.X, saved.City.Places.First((place) => place.Id == "harbor-desk").X);
        Assert.Equal(EconomyJson.Serialize(state), EconomyJson.Serialize(saved));

        var atHome = Spend.OpenActions(state, "mira-ellison", home);
        Assert.DoesNotContain("lay-a-table", atHome);
        var blocked = Spend.TrySpend(state, "mira-ellison", "lay-a-table", home);
        Assert.False(blocked.Accepted);
        Assert.Equal("purse", blocked.Reason);
        Assert.Same(state, blocked.State);
        Assert.Equal(ellison.Marks, Econ.Ellison(blocked.State).Marks);
        Assert.DoesNotContain(blocked.State.Ledger, (entry) => entry is SpendEntry spend && spend.ActionId == "lay-a-table");

        Assert.Equal("away", BlockAway(state, market));
        var atMarket = Spend.OpenActions(state, "mira-ellison", market);
        Assert.Contains("buy-bread", atMarket);
        Assert.Contains("stock-staples", atMarket);
        Assert.Contains("fill-the-pantry", atMarket);
        Assert.DoesNotContain("ride-the-loop", atMarket);
        var loop = Spend.TrySpend(state, "mira-ellison", "ride-the-loop", market);
        Assert.False(loop.Accepted);
        Assert.Equal("budget", loop.Reason);

        var beforePantry = Spend.OpenActions(state, "jonah-ellison", market);
        Assert.Contains("stock-staples", beforePantry);
        var pantry = Spend.TrySpend(state, "mira-ellison", "fill-the-pantry", market);
        Assert.True(pantry.Accepted);
        var after = Econ.Ellison(pantry.State);
        Assert.Equal(ellison.Marks - 100, after.Marks);
        Assert.Equal(24, after.Envelopes.Provisions);
        var jonah = Spend.OpenActions(pantry.State, "jonah-ellison", market);
        Assert.DoesNotContain("stock-staples", jonah);
        Assert.Contains("buy-bread", jonah);
        var staples = Spend.TrySpend(pantry.State, "jonah-ellison", "stock-staples", market);
        Assert.False(staples.Accepted);
        Assert.Equal("budget", staples.Reason);
        Assert.Equal(after.Marks, Econ.Ellison(staples.State).Marks);
    }

    [Fact]
    public void MovesTheHouseholdToACheaperCityHomeWhenRentGoesUnpaid()
    {
        var state = LiveWeek(false);
        var ellison = Econ.Ellison(state);
        Assert.Empty(Econ.Wages(state));
        Assert.Equal(0, ellison.Marks);
        Assert.Equal(ELLISON_WEEKLY_RENT - ELLISON_STARTING_MARKS, ellison.Arrears);
        Assert.Equal("briar-room", ellison.ResidencePlaceId);
        Assert.Equal(BRIAR_RENT, ellison.WeeklyRentMarks);
        var rent = state.Ledger.OfType<RentEntry>().ToList();
        Assert.Single(rent);
        Assert.Equal(ELLISON_STARTING_MARKS, rent[0].Marks);
        Assert.Equal(ELLISON_WEEKLY_RENT - ELLISON_STARTING_MARKS, rent[0].Unpaid);
        Assert.Equal("cinder-lane-house", rent[0].ResidencePlaceId);
        var move = state.Ledger.OfType<MoveEntry>().FirstOrDefault();
        Assert.NotNull(move);
        Assert.Equal("cinder-lane-house", move!.FromPlaceId);
        Assert.Equal("briar-room", move.ToPlaceId);
        Assert.Equal("arrears", move.Cause);
        Assert.Equal(0, move.Marks);
        var briar = Places.PlaceById(state.City, "briar-room")!;
        var lane = Places.PlaceById(state.City, "cinder-lane-house")!;
        Assert.True(JsMath.Hypot(briar.X - lane.X, briar.Z - lane.Z) > briar.Radius + lane.Radius);
        Assert.Equal("ellison", state.Leases.First((lease) => lease.PlaceId == "briar-room").OccupantHouseholdId);
        Assert.Null(state.Leases.First((lease) => lease.PlaceId == "cinder-lane-house").OccupantHouseholdId);
        var market = Econ.At("kiln-market", state);
        var bread = Spend.TrySpend(state, "mira-ellison", "buy-bread", market);
        Assert.False(bread.Accepted);
        Assert.Equal("purse", bread.Reason);
        var loop = Spend.TrySpend(state, "mira-ellison", "ride-the-loop", market);
        Assert.False(loop.Accepted);
        Assert.Equal("arrears", loop.Reason);
    }
}

// arrears.test.ts
public class ArrearsTests
{
    [Fact]
    public void BackRentIsPaidOffOnceWagesComeInAgain()
    {
        var state = Simulate.CreateEconomy();
        // A week with nobody at work: the rent falls short.
        state = Simulate.Advance(state, new Presence[0], WEEK_SIM_SECONDS);
        Assert.True(Econ.Ellison(state).Arrears > 0);
        var desk = state.City.Places.First((place) => place.Id == "harbor-desk");
        var press = state.City.Places.First((place) => place.Id == "press-room");
        state = Simulate.Advance(
            state,
            new[] { new Presence("mira-ellison", desk.X, desk.Z), new Presence("jonah-ellison", press.X, press.Z) },
            WEEK_SIM_SECONDS * 3 - 10);
        Assert.Equal(0, Econ.Ellison(state).Arrears);
        Assert.True(Econ.Ellison(state).Marks >= 0);
    }
}
