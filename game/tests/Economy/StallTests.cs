using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Xunit;
using static Hearth.Core.Economy.Catalog;
using static Hearth.Core.Economy.Time;

namespace Hearth.Core.Tests.Economy;

// stall.test.ts: player-owned stall, and a stall short of payroll
public class StallTests
{
    private const double BUYER_MARKS = 2000;

    private static Household HouseholdById(EconomyState state, string id) =>
        Assert.Single(state.Households, (item) => item.Id == id);

    private static Stall StallOf(EconomyState state) =>
        Assert.Single(state.Stalls, (item) => item.Id == "ellison-stall");

    private static Household BuyerHousehold() =>
        Money.BuildHousehold(new HouseholdDraft
        {
            Id = "buyer",
            ResidencePlaceId = "briar-room",
            MemberIds = new List<string> { "ada-vell" },
            Marks = BUYER_MARKS,
            WeeklyRentMarks = BRIAR_RENT,
            BudgetShares = new BudgetShares(0, 100, 0),
            Employments = new List<Employment>(),
        });

    private static EconomyState World() =>
        Simulate.CreateEconomy(new EconomyOptions
        {
            Households = new List<Household> { EllisonHousehold(), KeelHousehold(), BuyerHousehold() },
        });

    private static double MeanOf(params CareerStep[] steps)
    {
        var rates = steps.Select(Prices.HourlyMarks).ToList();
        return System.Math.Floor(rates.Sum() / rates.Count);
    }

    /// <summary>Stand Bram on the stall for `shifts` full shifts. Nights are empty.</summary>
    private static EconomyState WorkStallShifts(EconomyState state, double shifts)
    {
        var career = Econ.Career(state, "stall-keeper");
        var place = Places.PlaceById(state.City, "ellison-stall")!;
        var atStall = new Presence("bram-keel", place.X, place.Z);
        var next = state;
        var left = shifts * (career.ShiftEndSeconds - career.ShiftStartSeconds);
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
            next = Simulate.Advance(next, new[] { atStall }, slice);
            left -= slice;
        }
        return next;
    }

    private static EconomyState SellBroth(EconomyState state, double sales)
    {
        var place = Places.PlaceById(state.City, "ellison-stall")!;
        var next = state;
        for (var sold = 0; sold < sales; sold += 1)
        {
            var result = Spend.TrySpend(next, "ada-vell", "stall-broth", new Point(place.X, place.Z));
            Assert.True(result.Accepted);
            next = result.State;
        }
        return next;
    }

    private static EconomyState FinishWeek(EconomyState state)
    {
        var rest = WEEK_SIM_SECONDS - state.ClockSimSeconds;
        Assert.True(rest > 0);
        var next = Simulate.Advance(state, new Presence[0], rest);
        Assert.Equal(WEEK_SIM_SECONDS, next.ClockSimSeconds);
        return next;
    }

    /// <summary>Marks in every household purse and every stall purse.</summary>
    private static double HeldMarks(EconomyState state) =>
        state.Households.Sum((item) => item.Marks) + state.Stalls.Sum((item) => item.Purse);

    /// <summary>Marks that came into or left the city's purses, from the ledger. Stall takings stay inside.</summary>
    private static double LedgerFlow(EconomyState state)
    {
        var stallPlaces = state.Stalls.Select((stall) => stall.PlaceId).ToHashSet();
        double flow = 0;
        foreach (var entry in state.Ledger)
        {
            if (entry is WageEntry wage) flow += wage.Marks;
            else if (entry is RentEntry rent) flow -= rent.Marks;
            else if (entry is MoveEntry move) flow -= move.Marks;
            else if (entry is SpendEntry spend && !stallPlaces.Contains(spend.PlaceId)) flow -= spend.Marks;
        }
        return flow;
    }

    [Fact]
    public void PaysTheHiredKeeperFromAProfitableWeekOfTakings()
    {
        var start = World();
        var broth = start.Actions.First((action) => action.Id == "stall-broth");
        var tea = start.Actions.First((action) => action.Id == "wharf-tea");
        var keeper = Econ.Career(start, "stall-keeper").Steps[0];
        var runner = Econ.Career(start, "harbor-clerk").Steps[0];
        var apprentice = Econ.Career(start, "print-shop").Steps[0];
        var owned = StallOf(start);
        Assert.Equal("ellison", owned.OwnerHouseholdId);
        Assert.Equal("bram-keel", owned.ClerkId);
        Assert.True(owned.Open);
        Assert.Equal(0, owned.Purse);
        Assert.Empty(HouseholdById(start, "keel").Employments);

        var price = Prices.QuotedPrice(start, broth);
        Assert.Equal(Prices.CityHourlyWage(start), price);
        Assert.Equal(MeanOf(runner, apprentice, keeper), price);
        Assert.NotEqual(broth.Cost, price);
        Assert.Equal(price, Prices.QuotedPrice(start, tea));

        const double shiftHours = 8;
        var payroll = Prices.HourlyMarks(keeper) * shiftHours * 7;
        var sales = System.Math.Floor(payroll / price) + 1;
        var revenue = sales * price;
        Assert.True(revenue > payroll);
        Assert.True(HouseholdById(start, "buyer").Marks >= revenue + BRIAR_RENT);

        var state = WorkStallShifts(start, 7);
        Assert.Equal(shiftHours * 7 * HOUR_SIM_SECONDS, StallOf(state).WorkedSimSeconds);
        Assert.True(StallOf(state).Open);
        state = SellBroth(state, sales);
        Assert.Equal(revenue, StallOf(state).Purse);
        Assert.Equal(BUYER_MARKS - revenue, HouseholdById(state, "buyer").Marks);
        Assert.Equal(ELLISON_STARTING_MARKS, HouseholdById(state, "ellison").Marks);

        state = FinishWeek(state);
        var stall = StallOf(state);
        Assert.True(stall.Open);
        Assert.Equal(revenue - payroll, stall.Purse);
        Assert.True(stall.Purse > 0);
        Assert.Equal(payroll, HouseholdById(state, "keel").Marks);
        Assert.Equal(0, HouseholdById(state, "ellison").Marks);
        Assert.Equal(ELLISON_WEEKLY_RENT - ELLISON_STARTING_MARKS, HouseholdById(state, "ellison").Arrears);
        Assert.Equal("cinder-lane-house", HouseholdById(state, "ellison").ResidencePlaceId);
        Assert.Equal("wharf-cot", HouseholdById(state, "keel").ResidencePlaceId);
        Assert.Equal(Prices.CityHourlyWage(state), Prices.QuotedPrice(state, broth));

        var payrolls = state.Ledger.OfType<PayrollEntry>().ToList();
        var paid = Assert.Single(payrolls);
        Assert.Equal(payroll, paid.Marks);
        Assert.Equal("bram-keel", paid.ClerkId);
        Assert.Equal("keel", paid.HouseholdId);
        Assert.Equal("ellison", paid.OwnerHouseholdId);
        Assert.Equal("ellison-stall", paid.PlaceId);
        Assert.DoesNotContain(state.Ledger, (entry) => entry is WageEntry wage && wage.CharacterId == "bram-keel");
        Assert.DoesNotContain(state.Ledger, (entry) => entry.Kind == "close");
    }

    [Fact]
    public void ClosesTheStallWhenAWeekOfWagesIsMoreThanThePurse()
    {
        var start = World();
        var broth = start.Actions.First((action) => action.Id == "stall-broth");
        var tea = start.Actions.First((action) => action.Id == "wharf-tea");
        var keeper = Econ.Career(start, "stall-keeper").Steps[0];
        var runner = Econ.Career(start, "harbor-clerk").Steps[0];
        var apprentice = Econ.Career(start, "print-shop").Steps[0];

        var price = Prices.QuotedPrice(start, broth);
        var payroll = Prices.HourlyMarks(keeper) * 8 * 7;
        Assert.True(payroll > 0);
        Assert.True(price > 0);

        var state = WorkStallShifts(start, 7);
        Assert.Equal(0, StallOf(state).Purse);
        state = FinishWeek(state);

        var closed = StallOf(state);
        Assert.False(closed.Open);
        Assert.Equal(0, closed.Purse);
        Assert.Equal("bram-keel", closed.ClerkId);
        Assert.Equal(0, HouseholdById(state, "keel").Marks);
        Assert.Equal(0, HouseholdById(state, "ellison").Marks);
        Assert.Equal("cinder-lane-house", HouseholdById(state, "ellison").ResidencePlaceId);
        Assert.Equal(MeanOf(runner, apprentice), Prices.CityHourlyWage(state));
        Assert.Equal(Prices.CityHourlyWage(state), Prices.QuotedPrice(state, tea));
        Assert.Equal(Prices.CityHourlyWage(state), Prices.QuotedPrice(state, broth));
        Assert.NotEqual(price, Prices.QuotedPrice(state, tea));

        var closing = Assert.Single(state.Ledger.OfType<CloseEntry>());
        Assert.Equal(payroll, closing.Owed);
        Assert.Equal(0, closing.Purse);
        Assert.Equal("ellison-stall", closing.StallId);
        Assert.DoesNotContain(state.Ledger, (entry) => entry.Kind == "payroll");

        var place = Places.PlaceById(state.City, "ellison-stall")!;
        var refused = Spend.TrySpend(state, "ada-vell", "stall-broth", new Point(place.X, place.Z));
        Assert.False(refused.Accepted);
        Assert.Equal("closed", refused.Reason);
        Assert.Same(state, refused.State);
        Assert.Equal(BUYER_MARKS - BRIAR_RENT, HouseholdById(refused.State, "buyer").Marks);
    }

    [Fact]
    public void PaysTheKeeperWhatThePurseHoldsClosesAndReopensOnceItsOwnerCanFundIt()
    {
        var rich = EllisonHousehold();
        const double richMarks = 5000;
        var start = Simulate.CreateEconomy(new EconomyOptions
        {
            Households = new List<Household>
            {
                Money.BuildHousehold(new HouseholdDraft
                {
                    Id = rich.Id,
                    ResidencePlaceId = rich.ResidencePlaceId,
                    MemberIds = rich.MemberIds,
                    Marks = richMarks,
                    WeeklyRentMarks = rich.WeeklyRentMarks,
                    BudgetShares = rich.BudgetShares,
                    Employments = rich.Employments,
                    Arrears = rich.Arrears,
                }),
                KeelHousehold(),
                BuyerHousehold(),
            },
        });
        var initial = HeldMarks(start);
        var broth = start.Actions.First((action) => action.Id == "stall-broth");
        var keeper = Econ.Career(start, "stall-keeper").Steps[0];
        var price = Prices.QuotedPrice(start, broth);
        var payroll = Prices.HourlyMarks(keeper) * 8 * 7;
        var sales = System.Math.Max(1, System.Math.Floor(payroll / price / 2));
        var revenue = sales * price;
        Assert.True(revenue < payroll);

        var state = WorkStallShifts(start, 7);
        state = SellBroth(state, sales);
        Assert.Equal(initial + LedgerFlow(state), HeldMarks(state));
        state = FinishWeek(state);

        var closed = StallOf(state);
        Assert.False(closed.Open);
        Assert.Equal(0, closed.Purse);
        // The keeper gets every mark the purse held, not nothing.
        Assert.Equal(revenue, HouseholdById(state, "keel").Marks);
        var closing = state.Ledger.OfType<CloseEntry>().First();
        Assert.Equal(revenue, closing.Purse);
        Assert.Equal(payroll - revenue, closing.Unpaid);
        Assert.Equal(initial + LedgerFlow(state), HeldMarks(state));

        // The next morning the owners, who can still cover rent, stake a shift and it opens again.
        state = Simulate.Advance(state, new Presence[0], DAY_SIM_SECONDS);
        var reopened = StallOf(state);
        Assert.True(reopened.Open);
        Assert.True(reopened.Purse > 0);
        var reopen = state.Ledger.OfType<ReopenEntry>().First();
        Assert.Equal("ellison", reopen.HouseholdId);
        Assert.Equal(reopened.Purse, reopen.Marks);
        Assert.Equal(initial + LedgerFlow(state), HeldMarks(state));

        var place = Places.PlaceById(state.City, "ellison-stall")!;
        Assert.True(Spend.TrySpend(state, "ada-vell", "stall-broth", new Point(place.X, place.Z)).Accepted);
    }

    [Fact]
    public void StaysShutWhileItsOwnerCannotFundIt()
    {
        var state = FinishWeek(WorkStallShifts(World(), 7));
        Assert.False(StallOf(state).Open);
        var before = HeldMarks(state) - LedgerFlow(state);
        state = Simulate.Advance(state, new Presence[0], DAY_SIM_SECONDS * 3);
        Assert.False(StallOf(state).Open);
        Assert.DoesNotContain(state.Ledger, (entry) => entry.Kind == "reopen");
        Assert.Equal(before, HeldMarks(state) - LedgerFlow(state));
    }
}
