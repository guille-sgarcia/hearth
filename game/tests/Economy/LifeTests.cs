using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Xunit;
using static Hearth.Core.Economy.Catalog;
using static Hearth.Core.Economy.Time;

namespace Hearth.Core.Tests.Economy;

// life.test.ts: jobs and rent across the city
public class LifeTests
{
    private static double LeaseRent(EconomyState state, string placeId) =>
        state.Leases.First((item) => item.PlaceId == placeId).WeeklyRentMarks;

    [Fact]
    public void ClosesTheTideGlassAndTheOrchardWhenOnePaycheckIsGone()
    {
        var both = Simulate.CreateEconomy();
        var stall = Econ.At("harbor-stall", both);
        var income = Housing.WeeklyJobIncome(both, Econ.Ellison(both));
        var tide = both.Actions.First((action) => action.Id == "tide-glass");
        Assert.NotNull(tide.MinWeeklyIncome);
        Assert.True(income >= tide.MinWeeklyIncome!.Value);
        Assert.Contains("tide-glass", Spend.OpenActions(both, "mira-ellison", stall));
        Assert.Contains("wharf-tea", Spend.OpenActions(both, "mira-ellison", stall));
        Assert.Contains("orchard-house", Housing.OpenHomes(both, "ellison"));
        Assert.DoesNotContain("high-gable", Housing.OpenHomes(both, "ellison"));

        var oneJob = Housing.ReleaseJob(both, "jonah-ellison");
        var reduced = Housing.WeeklyJobIncome(oneJob, Econ.Ellison(oneJob));
        Assert.True(reduced < tide.MinWeeklyIncome.Value);
        Assert.True(LeaseRent(oneJob, "orchard-house") > reduced);
        Assert.True(LeaseRent(oneJob, "cinder-lane-house") <= reduced);
        Assert.Equal("cinder-lane-house", Housing.HomeOf(oneJob, "mira-ellison")?.Id);
        Assert.Equal("cinder-lane-house", Housing.HomeOf(oneJob, "jonah-ellison")?.Id);
        Assert.Equal("job", Spend.BlockReason(oneJob, "mira-ellison", "tide-glass", stall));
        Assert.Null(Spend.BlockReason(oneJob, "mira-ellison", "wharf-tea", stall));
        Assert.DoesNotContain("orchard-house", Housing.OpenHomes(oneJob, "ellison"));
        var moved = Housing.TryMoveHome(oneJob, "ellison", "orchard-house");
        Assert.False(moved.Accepted);
        Assert.Equal("job", moved.Reason);
        Assert.Same(oneJob, moved.State);
        var gable = Housing.TryMoveHome(both, "ellison", "high-gable");
        Assert.False(gable.Accepted);
        Assert.Equal("job", gable.Reason);
    }

    [Fact]
    public void MovesHouseWhenTheJobsCanCarryItThenMovesAgainWhenTheyCannot()
    {
        var start = Simulate.CreateEconomy();
        var bothIncome = Housing.WeeklyJobIncome(start, Econ.Ellison(start));
        var orchardRent = LeaseRent(start, "orchard-house");
        var laneRent = LeaseRent(start, "cinder-lane-house");
        Assert.True(orchardRent <= bothIncome);
        Assert.True(orchardRent * 100 > bothIncome * RENT_LOAD_LIMIT_PERCENT);
        Assert.True(laneRent * 100 <= bothIncome * RENT_LOAD_LIMIT_PERCENT);

        var stall = Econ.At("harbor-stall", start);
        var lane = Econ.At("cinder-lane-house", start);
        var market = Econ.At("kiln-market", start);
        Assert.Null(Spend.BlockReason(start, "mira-ellison", "wharf-tea", stall));
        Assert.Null(Spend.BlockReason(start, "mira-ellison", "buy-bread", market));
        Assert.Equal("home", Spend.BlockReason(start, "mira-ellison", "orchard-lamp", Econ.At("orchard-house", start)));

        var choice = Housing.TryMoveHome(start, "ellison", "orchard-house");
        Assert.True(choice.Accepted);
        var state = choice.State;
        var orchard = Econ.At("orchard-house", state);
        Assert.Equal("orchard-house", Housing.HomeOf(state, "mira-ellison")?.Id);
        Assert.Equal(orchard.X, Housing.HomeOf(state, "jonah-ellison")?.X);
        Assert.Equal(orchard.Z, Housing.HomeOf(state, "jonah-ellison")?.Z);
        Assert.NotEqual(lane.X, orchard.X);
        Assert.Equal(orchardRent, Econ.Ellison(state).WeeklyRentMarks);
        Assert.Equal(Econ.Ellison(start).Marks - MOVE_COST_MARKS, Econ.Ellison(state).Marks);
        Assert.Equal("rent", Spend.BlockReason(state, "mira-ellison", "wharf-tea", stall));
        Assert.Equal("rent", Spend.BlockReason(state, "mira-ellison", "tide-glass", stall));
        Assert.Null(Spend.BlockReason(state, "mira-ellison", "buy-bread", market));
        Assert.Equal("rent", Spend.BlockReason(state, "mira-ellison", "orchard-lamp", orchard));
        Assert.Equal("home", Spend.BlockReason(state, "mira-ellison", "lane-mat", lane));
        Assert.Null(state.Leases.First((item) => item.PlaceId == "cinder-lane-house").OccupantHouseholdId);
        Assert.Equal("ellison", state.Leases.First((item) => item.PlaceId == "orchard-house").OccupantHouseholdId);

        var harbor = Places.PlaceById(state.City, "harbor-desk")!;
        var press = Places.PlaceById(state.City, "press-room")!;
        state = Simulate.Advance(
            state,
            new[] { new Presence("mira-ellison", harbor.X, harbor.Z), new Presence("jonah-ellison", press.X, press.Z) },
            WEEK_SIM_SECONDS);
        Assert.Equal("orchard-house", Econ.Ellison(state).ResidencePlaceId);
        Assert.Equal(0, Econ.Ellison(state).Arrears);
        var paidRent = state.Ledger.OfType<RentEntry>().ToList();
        Assert.Single(paidRent);
        Assert.Equal("orchard-house", paidRent[0].ResidencePlaceId);
        Assert.Equal(orchardRent, paidRent[0].Marks);
        Assert.Equal(0, paidRent[0].Unpaid);
        Assert.Equal(Econ.Ellison(start).Marks - MOVE_COST_MARKS + bothIncome - orchardRent, Econ.Ellison(state).Marks);

        state = Housing.ReleaseJob(state, "jonah-ellison");
        var oneIncome = Housing.WeeklyJobIncome(state, Econ.Ellison(state));
        Assert.True(oneIncome < orchardRent);
        Assert.True(laneRent <= oneIncome);
        Assert.Equal("cinder-lane-house", Housing.HomeOf(state, "mira-ellison")?.Id);
        Assert.Equal(lane.X, Housing.HomeOf(state, "jonah-ellison")?.X);
        Assert.Equal(lane.Z, Housing.HomeOf(state, "jonah-ellison")?.Z);
        Assert.Equal(laneRent, Econ.Ellison(state).WeeklyRentMarks);
        Assert.Equal(0, Econ.Ellison(state).Arrears);
        Assert.Equal(Econ.Ellison(start).Marks - MOVE_COST_MARKS + bothIncome - orchardRent, Econ.Ellison(state).Marks);
        Assert.Equal("job", Spend.BlockReason(state, "mira-ellison", "tide-glass", stall));
        Assert.Null(Spend.BlockReason(state, "mira-ellison", "wharf-tea", stall));
        Assert.Null(Spend.BlockReason(state, "mira-ellison", "lane-mat", lane));
        Assert.Equal("home", Spend.BlockReason(state, "jonah-ellison", "orchard-lamp", orchard));
        Assert.Null(Spend.BlockReason(state, "mira-ellison", "buy-bread", market));

        var moves = state.Ledger.OfType<MoveEntry>().Select((entry) => new[] { entry.Cause, entry.FromPlaceId, entry.ToPlaceId }).ToList();
        Assert.Equal(
            new List<string[]>
            {
                new[] { "choice", "cinder-lane-house", "orchard-house" },
                new[] { "job", "orchard-house", "cinder-lane-house" },
            },
            moves);
        Assert.Equal(WEEK_SIM_SECONDS, state.ClockSimSeconds);
        Validate.ValidateEconomy(state);
    }
}

// trades.test.ts: more jobs and shops on the same city plane
public class TradesTests
{
    private const double STARTING_MARKS = 40;

    private static Household HouseholdById(EconomyState state, string id) =>
        Assert.Single(state.Households, (item) => item.Id == id);

    internal static Household Worker(string id, string memberId, string careerId, string workplacePlaceId) =>
        Money.BuildHousehold(new HouseholdDraft
        {
            Id = id,
            ResidencePlaceId = "mill-loft",
            MemberIds = new List<string> { memberId },
            Marks = STARTING_MARKS,
            WeeklyRentMarks = MILL_LOFT_RENT,
            BudgetShares = DEFAULT_BUDGET_SHARES,
            Employments = new List<Employment>
            {
                new()
                {
                    CharacterId = memberId,
                    CareerId = careerId,
                    WorkplacePlaceId = workplacePlaceId,
                    StepIndex = 0,
                    BlocksOnStep = 0,
                    BankedSimSeconds = 0,
                },
            },
        });

    /// <summary>Stand one character on their workplace for `hours` of that career's shift.</summary>
    internal static EconomyState WorkHours(EconomyState state, string characterId, string careerId, string placeId, double hours)
    {
        var career = Econ.Career(state, careerId);
        var place = Places.PlaceById(state.City, placeId)!;
        var atWork = new Presence(characterId, place.X, place.Z);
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
            next = Simulate.Advance(next, new[] { atWork }, slice);
            left -= slice;
        }
        return next;
    }

    private static List<WageEntry> WagesFor(EconomyState state, string characterId) =>
        state.Ledger.OfType<WageEntry>().Where((entry) => entry.CharacterId == characterId).ToList();

    private static EconomyState Create(Household household) =>
        Simulate.CreateEconomy(new EconomyOptions { Households = new List<Household> { household } });

    [Fact]
    public void PaysABakeryWeekAcrossThreeStepsAndRepricesTheFerryPassFromThatWage()
    {
        var start = Create(Worker("moss", "lina-moss", "bakery", "bakery-oven"));
        Assert.Equal("cinder-reach", start.City.Id);
        var bakery = Econ.Career(start, "bakery");
        var loaf = start.Actions.First((action) => action.Id == "morning-loaf");
        var cake = start.Actions.First((action) => action.Id == "seed-cake");
        var tart = start.Actions.First((action) => action.Id == "oven-tart");
        var pass = start.Actions.First((action) => action.Id == "ferry-pass");
        var counter = Places.PlaceById(start.City, "oven-counter")!;
        var kiosk = Places.PlaceById(start.City, "ferry-kiosk")!;
        Assert.NotNull(Places.PlaceById(start.City, "bakery-oven"));
        var ovenHand = bakery.Steps[0];
        var loafBaker = bakery.Steps[1];
        var master = bakery.Steps[2];
        var shiftHours = (bakery.ShiftEndSeconds - bakery.ShiftStartSeconds) / HOUR_SIM_SECONDS;
        var firstHours = ovenHand.BlocksToPromote!.Value;
        var secondHours = loafBaker.BlocksToPromote!.Value;
        var weekHours = shiftHours * 7;
        var thirdHours = weekHours - firstHours - secondHours;
        Assert.True(thirdHours > 0);
        Assert.Null(master.BlocksToPromote);

        var openingWage = Prices.HourlyMarks(ovenHand);
        Assert.Equal(openingWage, Prices.CityHourlyWage(start));
        Assert.Equal(openingWage * (pass.WageHours ?? 1), Prices.QuotedPrice(start, pass));
        Assert.Equal(openingWage * (tart.WageHours ?? 1), Prices.QuotedPrice(start, tart));
        Assert.Equal(2, tart.WageHours);
        Assert.Equal(loaf.Cost, Prices.QuotedPrice(start, loaf));
        Assert.Equal(cake.Cost, Prices.QuotedPrice(start, cake));
        Assert.NotEqual(pass.Cost, Prices.QuotedPrice(start, pass));

        var boughtPass = Spend.TrySpend(start, "lina-moss", "ferry-pass", new Point(kiosk.X, kiosk.Z));
        Assert.True(boughtPass.Accepted);
        Assert.Equal(STARTING_MARKS - openingWage, HouseholdById(boughtPass.State, "moss").Marks);

        var state = WorkHours(boughtPass.State, "lina-moss", "bakery", "bakery-oven", weekHours);
        var paid = WagesFor(state, "lina-moss");
        Assert.Equal(weekHours, paid.Count);
        Assert.All(paid.Take((int)firstHours), (entry) =>
            Assert.True(entry.Marks == ovenHand.Marks && entry.StepId == ovenHand.Id && entry.PlaceId == "bakery-oven"));
        Assert.All(paid.Skip((int)firstHours).Take((int)secondHours), (entry) =>
            Assert.True(entry.Marks == loafBaker.Marks && entry.StepId == loafBaker.Id));
        Assert.All(paid.Skip((int)(firstHours + secondHours)), (entry) =>
            Assert.True(entry.Marks == master.Marks && entry.StepId == master.Id));
        var earned = firstHours * ovenHand.Marks + secondHours * loafBaker.Marks + thirdHours * master.Marks;
        Assert.Equal(earned, paid.Sum((entry) => entry.Marks));
        var job = HouseholdById(state, "moss").Employments[0];
        Assert.Equal(2, job.StepIndex);
        Assert.Equal(thirdHours, job.BlocksOnStep);
        Assert.Equal(STARTING_MARKS - openingWage + earned, HouseholdById(state, "moss").Marks);
        Assert.Equal("mill-loft", HouseholdById(state, "moss").ResidencePlaceId);

        var masterWage = Prices.HourlyMarks(master);
        Assert.Equal(masterWage, Prices.CityHourlyWage(state));
        Assert.True(masterWage > openingWage);
        Assert.Equal(masterWage, Prices.QuotedPrice(state, pass));
        Assert.Equal(masterWage * 2, Prices.QuotedPrice(state, tart));
        Assert.Equal(loaf.Cost, Prices.QuotedPrice(state, loaf));
        Assert.Equal(cake.Cost, Prices.QuotedPrice(state, cake));

        var beforeLoaf = HouseholdById(state, "moss").Marks;
        var boughtLoaf = Spend.TrySpend(state, "lina-moss", "morning-loaf", new Point(counter.X, counter.Z));
        Assert.True(boughtLoaf.Accepted);
        Assert.Equal(beforeLoaf - loaf.Cost, HouseholdById(boughtLoaf.State, "moss").Marks);
        var tartPrice = Prices.QuotedPrice(boughtLoaf.State, tart);
        var boughtTart = Spend.TrySpend(boughtLoaf.State, "lina-moss", "oven-tart", new Point(counter.X, counter.Z));
        Assert.True(boughtTart.Accepted);
        Assert.Equal(beforeLoaf - loaf.Cost - tartPrice, HouseholdById(boughtTart.State, "moss").Marks);
        Assert.Equal(masterWage * 2, tartPrice);
    }

    [Fact]
    public void PromotesTheFerryAndTheDyeWorksAndKeepsTheSkeinAtItsListedPrice()
    {
        var ferryStart = Create(Worker("voss", "edder-voss", "ferry", "ferry-shed"));
        var ferry = Econ.Career(ferryStart, "ferry");
        var pass = ferryStart.Actions.First((action) => action.Id == "ferry-pass");
        var skein = ferryStart.Actions.First((action) => action.Id == "vat-skein");
        var kiosk = Places.PlaceById(ferryStart.City, "ferry-kiosk")!;
        var dyeStall = Places.PlaceById(ferryStart.City, "dye-stall")!;
        var pole = ferry.Steps[0];
        var coxswain = ferry.Steps[1];
        var pilot = ferry.Steps[2];
        var poleHours = pole.BlocksToPromote!.Value;
        Assert.Equal(Prices.HourlyMarks(pole), Prices.CityHourlyWage(ferryStart));
        Assert.Equal(Prices.HourlyMarks(pole), Prices.QuotedPrice(ferryStart, pass));
        Assert.Equal(skein.Cost, Prices.QuotedPrice(ferryStart, skein));

        var ferried = WorkHours(ferryStart, "edder-voss", "ferry", "ferry-shed", poleHours + 1);
        var ferryWages = WagesFor(ferried, "edder-voss");
        Assert.Equal(poleHours + 1, ferryWages.Count);
        Assert.All(ferryWages.Take((int)poleHours), (entry) =>
            Assert.True(entry.Marks == pole.Marks && entry.StepId == pole.Id && entry.PlaceId == "ferry-shed"));
        var lastFerry = ferryWages.Last();
        Assert.Equal(coxswain.Id, lastFerry.StepId);
        Assert.Equal(coxswain.Marks, lastFerry.Marks);
        Assert.Equal(1, HouseholdById(ferried, "voss").Employments[0].StepIndex);
        Assert.NotEqual(pilot.Id, lastFerry.StepId);
        var ferryEarned = poleHours * pole.Marks + coxswain.Marks;
        Assert.Equal(STARTING_MARKS + ferryEarned, HouseholdById(ferried, "voss").Marks);
        Assert.Equal(Prices.HourlyMarks(coxswain), Prices.CityHourlyWage(ferried));
        Assert.Equal(Prices.HourlyMarks(coxswain), Prices.QuotedPrice(ferried, pass));
        Assert.True(Prices.QuotedPrice(ferried, pass) > Prices.QuotedPrice(ferryStart, pass));
        Assert.Equal(skein.Cost, Prices.QuotedPrice(ferried, skein));

        var passPrice = Prices.QuotedPrice(ferried, pass);
        var boughtPass = Spend.TrySpend(ferried, "edder-voss", "ferry-pass", new Point(kiosk.X, kiosk.Z));
        Assert.True(boughtPass.Accepted);
        Assert.Equal(STARTING_MARKS + ferryEarned - passPrice, HouseholdById(boughtPass.State, "voss").Marks);

        var dyeStart = Create(Worker("quill", "sera-quill", "dye-works", "dye-works"));
        var dye = Econ.Career(dyeStart, "dye-works");
        var vat = dye.Steps[0];
        var colorist = dye.Steps[1];
        var master = dye.Steps[2];
        var vatHours = vat.BlocksToPromote!.Value;
        Assert.Equal(Prices.HourlyMarks(vat), Prices.CityHourlyWage(dyeStart));
        Assert.Equal(skein.Cost, Prices.QuotedPrice(dyeStart, skein));

        var dyed = WorkHours(dyeStart, "sera-quill", "dye-works", "dye-works", vatHours + 1);
        var dyeWages = WagesFor(dyed, "sera-quill");
        Assert.Equal(vatHours + 1, dyeWages.Count);
        Assert.All(dyeWages.Take((int)vatHours), (entry) =>
            Assert.True(entry.Marks == vat.Marks && entry.StepId == vat.Id && entry.PlaceId == "dye-works"));
        var lastDye = dyeWages.Last();
        Assert.Equal(colorist.Id, lastDye.StepId);
        Assert.Equal(colorist.Marks, lastDye.Marks);
        Assert.Equal(1, HouseholdById(dyed, "quill").Employments[0].StepIndex);
        Assert.True((colorist.BlocksToPromote ?? 0) > 1);
        Assert.True(master.Marks > colorist.Marks);
        var dyeEarned = vatHours * vat.Marks + colorist.Marks;
        Assert.Equal(STARTING_MARKS + dyeEarned, HouseholdById(dyed, "quill").Marks);
        Assert.Equal(skein.Cost, Prices.QuotedPrice(dyed, skein));
        Assert.Equal(Prices.HourlyMarks(colorist), Prices.CityHourlyWage(dyed));

        var boughtSkein = Spend.TrySpend(dyed, "sera-quill", "vat-skein", new Point(dyeStall.X, dyeStall.Z));
        Assert.True(boughtSkein.Accepted);
        Assert.Equal(STARTING_MARKS + dyeEarned - skein.Cost, HouseholdById(boughtSkein.State, "quill").Marks);
    }
}
