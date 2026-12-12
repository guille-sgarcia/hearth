using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Xunit;
using static Hearth.Core.Economy.Catalog;
using static Hearth.Core.Economy.Time;

namespace Hearth.Core.Tests.Economy;

// city.test.ts: workplaces in one city
public class CityTests
{
    [Fact]
    public void KeepsEveryJobSiteOnTheSamePlaneOutsideTheHouse()
    {
        var state = Simulate.CreateEconomy();
        var places = state.City.Places;
        Assert.Equal("cinder-reach", state.City.Id);
        Assert.True(places.Count((place) => place.Kind == "workplace") >= 2);
        for (var i = 0; i < places.Count; i += 1)
        {
            for (var j = i + 1; j < places.Count; j += 1)
            {
                Assert.True(Places.DistanceBetween(places[i], places[j]) > places[i].Radius + places[j].Radius);
            }
        }
    }

    [Fact]
    public void PaysOnlyInsideTheWorkplaceAndOnlyDuringTheShift()
    {
        var fresh = Simulate.CreateEconomy();
        var desk = Places.PlaceById(fresh.City, "harbor-desk")!;
        var onEdge = new Presence("mira-ellison", desk.X + desk.Radius, desk.Z);
        var outside = new Presence("mira-ellison", desk.X + desk.Radius + 1, desk.Z);
        Assert.True(Places.IsInsidePlace(desk, new Point(onEdge.X, onEdge.Z)));
        Assert.False(Places.IsInsidePlace(desk, new Point(outside.X, outside.Z)));

        var beforeShift = Simulate.Advance(fresh, new[] { onEdge }, 8 * HOUR_SIM_SECONDS);
        Assert.Equal(ELLISON_STARTING_MARKS, Econ.Ellison(beforeShift).Marks);
        Assert.Equal(0, Econ.Ellison(beforeShift).Employments[0].BankedSimSeconds);
        Assert.Empty(beforeShift.Ledger);

        var half = Simulate.Advance(beforeShift, new[] { onEdge }, HOUR_SIM_SECONDS / 2);
        Assert.Equal(ELLISON_STARTING_MARKS, Econ.Ellison(half).Marks);
        Assert.Equal(HOUR_SIM_SECONDS / 2, Econ.Ellison(half).Employments[0].BankedSimSeconds);

        var hour = Simulate.Advance(half, new[] { onEdge }, HOUR_SIM_SECONDS / 2);
        Assert.Equal(ELLISON_STARTING_MARKS + 6, Econ.Ellison(hour).Marks);
        Assert.Equal(0, Econ.Ellison(hour).Employments[0].BankedSimSeconds);
        var wage = Assert.IsType<WageEntry>(hour.Ledger[0]);
        Assert.Equal("harbor-desk", wage.PlaceId);
        Assert.Equal(6, wage.Marks);
        Assert.Equal(0, fresh.ClockSimSeconds);
        Assert.Equal(ELLISON_STARTING_MARKS, Econ.Ellison(fresh).Marks);

        var missed = Simulate.Advance(hour, new[] { outside }, HOUR_SIM_SECONDS);
        Assert.Equal(ELLISON_STARTING_MARKS + 6, Econ.Ellison(missed).Marks);
        Assert.Single(missed.Ledger.OfType<WageEntry>());
    }

    [Fact]
    public void PaysBothJobsIntoOneHouseholdBudget()
    {
        var state = Simulate.CreateEconomy();
        var harbor = Places.PlaceById(state.City, "harbor-desk")!;
        var press = Places.PlaceById(state.City, "press-room")!;
        state = Simulate.Advance(state, new Presence[0], 8 * HOUR_SIM_SECONDS);
        state = Simulate.Advance(
            state,
            new[] { new Presence("mira-ellison", harbor.X, harbor.Z), new Presence("jonah-ellison", press.X, press.Z) },
            8 * HOUR_SIM_SECONDS);
        var paid = Econ.Wages(state);
        var mira = paid.Where((entry) => entry.CharacterId == "mira-ellison").ToList();
        var jonah = paid.Where((entry) => entry.CharacterId == "jonah-ellison").ToList();
        Assert.Equal(48, mira.Sum((entry) => entry.Marks));
        Assert.Equal(32, jonah.Sum((entry) => entry.Marks));
        Assert.All(mira, (entry) => Assert.Equal("harbor-desk", entry.PlaceId));
        Assert.All(jonah, (entry) => Assert.Equal("press-room", entry.PlaceId));
        Assert.Equal(ELLISON_STARTING_MARKS + 48 + 32, Econ.Ellison(state).Marks);
        Assert.DoesNotContain(state.Ledger, (entry) => entry.Kind == "rent");
        Assert.True(state.ClockSimSeconds < WEEK_SIM_SECONDS);
    }

    [Fact]
    public void PromotesToTheNextCareerStepAndPaysTheNewWageAfterThat()
    {
        var career = new Career
        {
            Id = "harbor-clerk",
            Name = "Harbor clerk",
            ShiftStartSeconds = 8 * HOUR_SIM_SECONDS,
            ShiftEndSeconds = 16 * HOUR_SIM_SECONDS,
            Steps = new List<CareerStep>
            {
                new() { Id = "slip-runner", Title = "Slip runner", Marks = 6, BlockSimSeconds = HOUR_SIM_SECONDS, BlocksToPromote = 1 },
                new() { Id = "desk-clerk", Title = "Desk clerk", Marks = 9, BlockSimSeconds = HOUR_SIM_SECONDS, BlocksToPromote = null },
            },
        };
        var city = JsJson.Clone(CINDER_REACH);
        var state = Simulate.CreateEconomy(new EconomyOptions
        {
            Careers = new List<Career> { career },
            City = city,
            Households = new List<Household>
            {
                Money.BuildHousehold(new HouseholdDraft
                {
                    Id = "ellison",
                    ResidencePlaceId = "cinder-lane-house",
                    MemberIds = new List<string> { "mira-ellison" },
                    Marks = 40,
                    WeeklyRentMarks = 180,
                    BudgetShares = DEFAULT_BUDGET_SHARES,
                    Employments = new List<Employment>
                    {
                        new()
                        {
                            CharacterId = "mira-ellison",
                            CareerId = "harbor-clerk",
                            WorkplacePlaceId = "harbor-desk",
                            StepIndex = 0,
                            BlocksOnStep = 0,
                            BankedSimSeconds = 0,
                        },
                    },
                }),
            },
        });
        var desk = Places.PlaceById(state.City, "harbor-desk")!;
        state = Simulate.Advance(state, new[] { new Presence("mira-ellison", desk.X, desk.Z) }, 10 * HOUR_SIM_SECONDS);
        var paid = Econ.Wages(state);
        Assert.Equal(new[] { "slip-runner", "desk-clerk" }, paid.Select((entry) => entry.StepId));
        Assert.Equal(new double[] { 6, 9 }, paid.Select((entry) => entry.Marks));
        Assert.Equal(1, Econ.Ellison(state).Employments[0].StepIndex);
        Assert.Equal(40 + 6 + 9, Econ.Ellison(state).Marks);
        Assert.True(state.ClockSimSeconds < DAY_SIM_SECONDS);
    }
}

// ladder.test.ts: harbor ladder and stall prices
public class LadderTests
{
    private static Employment MiraJob(EconomyState state) =>
        Econ.Ellison(state).Employments.First((item) => item.CharacterId == "mira-ellison");

    private static List<WageEntry> Wages(EconomyState state) =>
        Econ.Wages(state).Where((entry) => entry.CharacterId == "mira-ellison").ToList();

    /// <summary>Stand Mira on the harbor desk for `hours` of shift time, and nowhere during the gaps.</summary>
    private static EconomyState WorkHarborHours(EconomyState state, double hours)
    {
        var career = Econ.Career(state, "harbor-clerk");
        var desk = Places.PlaceById(state.City, "harbor-desk")!;
        var atDesk = new Presence("mira-ellison", desk.X, desk.Z);
        var next = state;
        var left = hours * HOUR_SIM_SECONDS;
        while (left > 0)
        {
            var day = System.Math.Floor(next.ClockSimSeconds / DAY_SIM_SECONDS) * DAY_SIM_SECONDS;
            var into = next.ClockSimSeconds - day;
            if (into < career.ShiftStartSeconds)
            {
                next = Simulate.Advance(next, new Presence[0], career.ShiftStartSeconds - into);
                continue;
            }
            if (into >= career.ShiftEndSeconds)
            {
                next = Simulate.Advance(next, new Presence[0], DAY_SIM_SECONDS - into);
                continue;
            }
            var slice = System.Math.Min(career.ShiftEndSeconds - into, left);
            next = Simulate.Advance(next, new[] { atDesk }, slice);
            left -= slice;
        }
        return next;
    }

    [Fact]
    public void PromotesUpTheLadderRepricesTheStallFromTheNewWageAndStillAllowsAMove()
    {
        var start = Simulate.CreateEconomy();
        var harbor = Econ.Career(start, "harbor-clerk");
        var runner = harbor.Steps[0];
        var clerk = harbor.Steps[1];
        var officer = harbor.Steps[2];
        var tea = start.Actions.First((action) => action.Id == "wharf-tea");
        var glass = start.Actions.First((action) => action.Id == "tide-glass");
        var bread = start.Actions.First((action) => action.Id == "buy-bread");
        var apprentice = Econ.Career(start, "print-shop").Steps[0];
        var keeper = Econ.Career(start, "stall-keeper").Steps[0];
        var shiftHours = (harbor.ShiftEndSeconds - harbor.ShiftStartSeconds) / HOUR_SIM_SECONDS;
        Assert.True((runner.BlocksToPromote ?? 0) > shiftHours * 7);
        Assert.True(clerk.Marks > runner.Marks);
        Assert.True(officer.Marks > clerk.Marks);
        Assert.Null(bread.WageHours);
        Assert.Equal(bread.Cost, Prices.QuotedPrice(start, bread));
        Assert.Equal(1, tea.WageHours);
        Assert.Equal(1, glass.WageHours);
        Assert.Equal("harbor-stall", tea.ShopPlaceId);
        Assert.Equal("harbor-stall", glass.ShopPlaceId);

        var openingWage = Prices.CityHourlyWage(start);
        Assert.Equal(
            System.Math.Floor((Prices.HourlyMarks(runner) + Prices.HourlyMarks(apprentice) + Prices.HourlyMarks(keeper)) / 3),
            openingWage);
        Assert.Equal(openingWage, Prices.QuotedPrice(start, tea));
        Assert.Equal(openingWage, Prices.QuotedPrice(start, glass));
        Assert.NotEqual(tea.Cost, Prices.QuotedPrice(start, tea));
        Assert.DoesNotContain("high-gable", Housing.OpenHomes(start, "ellison"));
        Assert.True(Housing.WeeklyJobIncome(start, Econ.Ellison(start)) < HIGH_GABLE_RENT);

        var rung = runner.BlocksToPromote!.Value;
        var state = WorkHarborHours(start, rung);
        Assert.Equal(1, MiraJob(state).StepIndex);
        Assert.Equal(rung, Wages(state).Count);
        Assert.All(Wages(state), (entry) => Assert.True(entry.StepId == runner.Id && entry.Marks == runner.Marks));
        var clerkWage = Prices.CityHourlyWage(state);
        Assert.True(clerkWage > openingWage);
        Assert.Equal(clerkWage * (tea.WageHours ?? 1), Prices.QuotedPrice(state, tea));
        Assert.Equal("cinder-lane-house", Econ.Ellison(state).ResidencePlaceId);

        var second = clerk.BlocksToPromote!.Value;
        state = WorkHarborHours(state, second);
        Assert.Equal(2, MiraJob(state).StepIndex);
        var paid = Wages(state);
        Assert.Equal(rung + second, paid.Count);
        Assert.All(paid.Skip((int)rung), (entry) => Assert.True(entry.StepId == clerk.Id && entry.Marks == clerk.Marks));
        var officerWage = Prices.CityHourlyWage(state);
        Assert.True(officerWage > clerkWage);
        Assert.Equal(officerWage, Prices.QuotedPrice(state, tea));
        Assert.Equal(officerWage, Prices.QuotedPrice(state, glass));

        state = WorkHarborHours(state, 1);
        var last = Wages(state).Last();
        Assert.Equal(officer.Id, last.StepId);
        Assert.Equal(officer.Marks, last.Marks);
        Assert.Equal(2, MiraJob(state).StepIndex);
        Assert.True(Housing.WeeklyJobIncome(state, Econ.Ellison(state)) >= HIGH_GABLE_RENT);
        Assert.Contains("high-gable", Housing.OpenHomes(state, "ellison"));

        var rents = state.Ledger.OfType<RentEntry>().ToList();
        Assert.NotEmpty(rents);
        Assert.All(rents, (entry) => Assert.True(entry.Unpaid == 0 && entry.ResidencePlaceId == "cinder-lane-house"));
        Assert.DoesNotContain(state.Ledger, (entry) => entry.Kind == "move");
        Assert.Equal("cinder-lane-house", Econ.Ellison(state).ResidencePlaceId);

        var stall = Places.PlaceById(state.City, "harbor-stall")!;
        var price = Prices.QuotedPrice(state, tea);
        var before = Econ.Ellison(state).Marks;
        var bought = Spend.TrySpend(state, "mira-ellison", "wharf-tea", new Point(stall.X, stall.Z));
        Assert.True(bought.Accepted);
        state = bought.State;
        Assert.Equal(before - price, Econ.Ellison(state).Marks);
        var spend = state.Ledger.OfType<SpendEntry>().Last();
        Assert.Equal(price, spend.Marks);
        Assert.Equal("harbor-stall", spend.PlaceId);
        Assert.Equal(price, Prices.QuotedPrice(state, tea));

        var moved = Housing.TryMoveHome(state, "ellison", "high-gable");
        Assert.True(moved.Accepted);
        var home = Housing.HomeOf(moved.State, "mira-ellison")!;
        var gable = Places.PlaceById(moved.State.City, "high-gable")!;
        var lane = Places.PlaceById(moved.State.City, "cinder-lane-house")!;
        Assert.Equal("high-gable", home.Id);
        Assert.Equal(gable.X, home.X);
        Assert.Equal(gable.Z, home.Z);
        Assert.True(JsMath.Hypot(gable.X - lane.X, gable.Z - lane.Z) > gable.Radius + lane.Radius);
        Assert.Equal(HIGH_GABLE_RENT, Econ.Ellison(moved.State).WeeklyRentMarks);
        Assert.Equal("ellison", moved.State.Leases.First((lease) => lease.PlaceId == "high-gable").OccupantHouseholdId);
        Assert.Null(moved.State.Leases.First((lease) => lease.PlaceId == "cinder-lane-house").OccupantHouseholdId);
        var move = moved.State.Ledger.OfType<MoveEntry>().ToList();
        Assert.Single(move);
        Assert.Equal("choice", move[0].Cause);
        Assert.Equal("cinder-lane-house", move[0].FromPlaceId);
        Assert.Equal("high-gable", move[0].ToPlaceId);
    }
}
