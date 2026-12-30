using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Economy;

internal static class Ledger
{
    /// <summary>`list.concat(item)`.</summary>
    public static List<T> Concat<T>(List<T> list, T item)
    {
        var next = new List<T>(list.Count + 1);
        next.AddRange(list);
        next.Add(item);
        return next;
    }

    /// <summary>`list.map((item) => item.id === id ? next : item)`.</summary>
    public static List<T> Replace<T>(List<T> list, Func<T, bool> match, T next) =>
        list.Select((item) => match(item) ? next : item).ToList();
}

// housing.ts
public static class Housing
{
    public static Household? HouseholdOf(EconomyState state, string characterId) =>
        state.Households.FirstOrDefault((household) => household.MemberIds.Contains(characterId));

    public static CityPlace? HomeOf(EconomyState state, string characterId)
    {
        var household = HouseholdOf(state, characterId);
        if (household == null) return null;
        return Places.PlaceById(state.City, household.ResidencePlaceId);
    }

    /// <summary>Marks the household's jobs would pay for a full shift on every day of the rent period.</summary>
    public static double WeeklyJobIncome(EconomyState state, Household household)
    {
        var days = state.RentPeriodSimSeconds / Time.DAY_SIM_SECONDS;
        if (!JsMath.IsInteger(days) || days <= 0)
        {
            throw new InvalidOperationException("rent period must cover a whole number of days");
        }
        double total = 0;
        foreach (var job in household.Employments)
        {
            var career = state.Careers.FirstOrDefault((item) => item.Id == job.CareerId);
            var step = Prices.Step(career, job.StepIndex);
            if (career == null || step == null) continue;
            var shift = career.ShiftEndSeconds - career.ShiftStartSeconds;
            var blocks = Math.Floor(shift / step.BlockSimSeconds);
            total += blocks * step.Marks * days;
        }
        return total;
    }

    /// <summary>Nonessential goods close when the lease eats too much of what the jobs pay.</summary>
    public static bool RentBlocksPurchase(EconomyState state, Household household)
    {
        if (household.WeeklyRentMarks <= 0) return false;
        var income = WeeklyJobIncome(state, household);
        if (income <= 0) return true;
        return household.WeeklyRentMarks * 100 > income * Catalog.RENT_LOAD_LIMIT_PERCENT;
    }

    private static Household? RequireHousehold(EconomyState state, string householdId) =>
        state.Households.FirstOrDefault((household) => household.Id == householdId);

    private static EconomyState CommitMove(EconomyState state, Household household, string placeId, double at, string cause, double cost)
    {
        var destination = state.Leases.FirstOrDefault((lease) => lease.PlaceId == placeId)
            ?? throw new InvalidOperationException($"no lease for {placeId}");
        var leases = state.Leases.Select((lease) =>
        {
            if (lease.PlaceId == household.ResidencePlaceId) return lease with { OccupantHouseholdId = null };
            if (lease.PlaceId == placeId) return lease with { OccupantHouseholdId = household.Id };
            return lease;
        }).ToList();
        var nextHousehold = household with
        {
            ResidencePlaceId = placeId,
            WeeklyRentMarks = destination.WeeklyRentMarks,
        };
        if (cost > 0)
        {
            var drawn = Money.DrawMarks(nextHousehold, cost);
            if (drawn.Unpaid > 0) throw new InvalidOperationException($"household {household.Id} cannot pay the move");
            nextHousehold = drawn.Household;
        }
        return state with
        {
            Leases = leases,
            Households = Ledger.Replace(state.Households, (item) => item.Id == household.Id, nextHousehold),
            Ledger = Ledger.Concat<LedgerEntry>(state.Ledger, new MoveEntry
            {
                At = at,
                HouseholdId = household.Id,
                FromPlaceId = household.ResidencePlaceId,
                ToPlaceId = placeId,
                WeeklyRentMarks = destination.WeeklyRentMarks,
                Marks = cost,
                Cause = cause,
            }),
        };
    }

    /// <summary>The lane has already checked occupancy, furniture and the sale of the old home.</summary>
    internal static EconomyState MoveOnLane(EconomyState state, Household household, CityPlace place, double rent, double cost)
    {
        // Only active leases are in the lane economy. Otherwise arrears could move a purse without its residents.
        var city = state.City;
        if (city.Places.All(p => p.Id != place.Id)) city = city with { Places = city.Places.Append(place).ToList() };
        var leases = state.Leases.Where(l => l.PlaceId != household.ResidencePlaceId && l.PlaceId != place.Id)
            .Append(new ResidenceLease { PlaceId = place.Id, WeeklyRentMarks = rent }).ToList();
        return CommitMove(state with { City = city, Leases = leases }, household, place.Id, state.ClockSimSeconds, "choice", cost);
    }

    /// <summary>
    /// Leave a home the jobs can no longer carry, or a home the purse just failed to pay.
    /// The next home is the dearest vacant place that is cheaper than the old one and
    /// still within job income. Coordinates change; nobody loads a new lot.
    /// </summary>
    /// <param name="cause">'arrears' or 'job'.</param>
    public static EconomyState SettleHousing(EconomyState state, string householdId, double at, string cause)
    {
        var household = RequireHousehold(state, householdId);
        if (household == null) return state;
        var income = WeeklyJobIncome(state, household);
        if (cause == "job" && household.WeeklyRentMarks <= income) return state;

        var candidates = state.Leases
            .Where((lease) =>
                lease.OccupantHouseholdId == null &&
                lease.WeeklyRentMarks < household.WeeklyRentMarks &&
                lease.WeeklyRentMarks <= income)
            .ToList();
        JsMath.StableSort(candidates, (left, right) =>
        {
            var byRent = right.WeeklyRentMarks - left.WeeklyRentMarks;
            return byRent != 0 ? byRent : JsMath.LocaleCompare(left.PlaceId, right.PlaceId);
        });
        if (candidates.Count == 0) return state;
        return CommitMove(state, household, candidates[0].PlaceId, at, cause, 0);
    }

    /// <summary>Drop a job. If the remaining wages cannot carry the lease, the household moves the same hour.</summary>
    public static EconomyState ReleaseJob(EconomyState state, string characterId)
    {
        var household = HouseholdOf(state, characterId) ?? throw new InvalidOperationException($"no household for {characterId}");
        if (!household.Employments.Any((job) => job.CharacterId == characterId))
        {
            throw new InvalidOperationException($"{characterId} does not hold a job");
        }
        var nextHousehold = household with
        {
            Employments = household.Employments.Where((job) => job.CharacterId != characterId).ToList(),
        };
        var stripped = state with
        {
            Households = Ledger.Replace(state.Households, (item) => item.Id == household.Id, nextHousehold),
        };
        return SettleHousing(stripped, household.Id, state.ClockSimSeconds, "job");
    }

    public static MoveResult TryMoveHome(EconomyState state, string householdId, string placeId)
    {
        var household = RequireHousehold(state, householdId);
        if (household == null) return new MoveResult(false, "unknown-household", state);
        var lease = state.Leases.FirstOrDefault((item) => item.PlaceId == placeId);
        var place = Places.PlaceById(state.City, placeId);
        if (lease == null || place == null || place.Kind != "residence") return new MoveResult(false, "unknown-home", state);
        if (placeId == household.ResidencePlaceId) return new MoveResult(false, "same", state);
        if (lease.OccupantHouseholdId != null) return new MoveResult(false, "occupied", state);
        if (lease.WeeklyRentMarks > WeeklyJobIncome(state, household)) return new MoveResult(false, "job", state);
        if (household.Arrears > 0 && lease.WeeklyRentMarks >= household.WeeklyRentMarks)
        {
            return new MoveResult(false, "arrears", state);
        }
        if (household.Marks < Catalog.MOVE_COST_MARKS) return new MoveResult(false, "purse", state);
        return new MoveResult(true, null, CommitMove(state, household, placeId, state.ClockSimSeconds, "choice", Catalog.MOVE_COST_MARKS));
    }

    /// <summary>Homes this household can move into right now.</summary>
    public static List<string> OpenHomes(EconomyState state, string householdId) =>
        state.Leases
            .Where((lease) => TryMoveHome(state, householdId, lease.PlaceId).Accepted)
            .Select((lease) => lease.PlaceId)
            .ToList();
}

// spend.ts
public static class Spend
{
    private static CityPlace? Locate(EconomyState state, Household household, SpendAction action, Point where)
    {
        if (action.ShopPlaceId != null)
        {
            var shop = Places.PlaceById(state.City, action.ShopPlaceId);
            if (shop == null || !Places.IsInsidePlace(shop, where)) return null;
            return shop;
        }
        if (action.PlaceKind == "residence")
        {
            var home = Places.PlaceById(state.City, household.ResidencePlaceId);
            if (home == null || !Places.IsInsidePlace(home, where)) return null;
            return home;
        }
        return state.City.Places.FirstOrDefault((place) => place.Kind == action.PlaceKind && Places.IsInsidePlace(place, where));
    }

    /// <summary>A SpendRefusal, or null when the purchase is open.</summary>
    public static string? BlockReason(EconomyState state, string characterId, string actionId, Point where)
    {
        var household = Housing.HouseholdOf(state, characterId);
        if (household == null) return "unknown-character";
        var action = state.Actions.FirstOrDefault((item) => item.Id == actionId);
        if (action == null) return "unknown-action";
        if (action.HomePlaceId != null && household.ResidencePlaceId != action.HomePlaceId) return "home";
        if (Locate(state, household, action, where) == null) return "away";
        if (action.ShopPlaceId != null)
        {
            var stall = state.Stalls.FirstOrDefault((item) => item.PlaceId == action.ShopPlaceId);
            if (stall != null && !stall.Open) return "closed";
        }
        if (action.MinWeeklyIncome != null && Housing.WeeklyJobIncome(state, household) < action.MinWeeklyIncome.Value) return "job";
        if (!action.Essential && Housing.RentBlocksPurchase(state, household)) return "rent";
        if (!action.Essential && household.Arrears > 0) return "arrears";
        var price = Prices.QuotedPrice(state, action);
        if (household.Marks < price) return "purse";
        if (household.Envelopes.Get(action.Envelope) < price) return "budget";
        return null;
    }

    /// <summary>Actions this character can take here. Decisions elsewhere should filter on this.</summary>
    public static List<string> OpenActions(EconomyState state, string characterId, Point where) =>
        state.Actions
            .Where((action) => BlockReason(state, characterId, action.Id, where) == null)
            .Select((action) => action.Id)
            .ToList();

    /// <summary>Spend household marks. A refusal returns the same state.</summary>
    public static SpendResult TrySpend(EconomyState state, string characterId, string actionId, Point where)
    {
        var reason = BlockReason(state, characterId, actionId, where);
        if (reason != null) return new SpendResult(false, reason, state);

        var household = Housing.HouseholdOf(state, characterId);
        var action = state.Actions.FirstOrDefault((item) => item.Id == actionId);
        if (household == null || action == null) return new SpendResult(false, "unknown-action", state);
        var place = Locate(state, household, action, where);
        if (place == null) return new SpendResult(false, "away", state);
        var price = Prices.QuotedPrice(state, action);

        var envelopes = household.Envelopes.With(action.Envelope, household.Envelopes.Get(action.Envelope) - price);
        var nextHousehold = household with { Marks = household.Marks - price, Envelopes = envelopes };
        Money.AssertFunds(nextHousehold);
        var stalls = state.Stalls
            .Select((stall) => stall.PlaceId == place.Id && stall.Open ? stall with { Purse = stall.Purse + price } : stall)
            .ToList();

        return new SpendResult(true, null, state with
        {
            Stalls = stalls,
            Households = Ledger.Replace(state.Households, (item) => item.Id == household.Id, nextHousehold),
            Ledger = Ledger.Concat<LedgerEntry>(state.Ledger, new SpendEntry
            {
                At = state.ClockSimSeconds,
                HouseholdId = household.Id,
                CharacterId = characterId,
                ActionId = actionId,
                PlaceId = place.Id,
                Marks = price,
            }),
        });
    }
}

// stall.ts
public static class Stalls
{
    /// <summary>Shift time the hired clerk actually stood an open stall.</summary>
    public static EconomyState AccrueStallWork(EconomyState state, IReadOnlyList<Presence> presences, double from, double to)
    {
        var open = false;
        foreach (var stall in state.Stalls) if (stall.Open) { open = true; break; }
        if (!open) return state;
        var present = new Dictionary<string, Presence>(StringComparer.Ordinal);
        foreach (var presence in presences) present[presence.CharacterId] = presence;
        var changed = false;
        var stalls = state.Stalls.Select((stall) =>
        {
            if (!stall.Open) return stall;
            var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
            var place = Places.PlaceById(state.City, stall.PlaceId);
            present.TryGetValue(stall.ClerkId, out var where);
            if (career == null || place == null || where == null || !Places.IsInsidePlace(place, new Point(where.X, where.Z))) return stall;
            var seconds = Time.ShiftSecondsInInterval(from, to, career.ShiftStartSeconds, career.ShiftEndSeconds);
            if (seconds <= 0) return stall;
            changed = true;
            return stall with { WorkedSimSeconds = stall.WorkedSimSeconds + seconds };
        }).ToList();
        if (!changed) return state;
        return state with { Stalls = stalls };
    }

    private static EconomyState PayClerk(EconomyState state, Stall stall, double marks, double at)
    {
        if (marks <= 0) return state;
        var household = state.Households.FirstOrDefault((item) => item.MemberIds.Contains(stall.ClerkId))
            ?? throw new InvalidOperationException($"stall {stall.Id} clerk has no household");
        var paid = household with
        {
            Marks = household.Marks + marks,
            Envelopes = Money.AddEnvelopes(household.Envelopes, Money.Allocate(marks, household.BudgetShares)),
        };
        Money.AssertFunds(paid);
        return state with
        {
            Households = Ledger.Replace(state.Households, (item) => item.Id == household.Id, paid),
            Ledger = Ledger.Concat<LedgerEntry>(state.Ledger, new PayrollEntry
            {
                At = at,
                StallId = stall.Id,
                OwnerHouseholdId = stall.OwnerHouseholdId,
                ClerkId = stall.ClerkId,
                HouseholdId = household.Id,
                PlaceId = stall.PlaceId,
                Marks = marks,
            }),
        };
    }

    private static EconomyState SettleOne(EconomyState state, string stallId, double at)
    {
        var stall = state.Stalls.FirstOrDefault((item) => item.Id == stallId);
        if (stall == null || !stall.Open) return state;
        var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
        var step = Prices.Step(career, stall.StepIndex);
        if (step == null) return state;
        var hourly = Prices.HourlyMarks(step);
        var hours = Math.Floor(stall.WorkedSimSeconds / Time.HOUR_SIM_SECONDS);
        if (hours <= 0 || hourly <= 0) return state;
        var owed = hours * hourly;
        if (stall.Purse < owed)
        {
            // The clerk takes everything the purse holds as part pay; the rest of the wage is written
            // down as unpaid. The stall shuts until its owner can stake it again (`ReopenStalls`).
            var partPaid = PayClerk(state, stall, stall.Purse, at);
            var closed = stall with
            {
                Open = false,
                Purse = 0,
                WorkedSimSeconds = stall.WorkedSimSeconds - hours * Time.HOUR_SIM_SECONDS,
            };
            return partPaid with
            {
                Stalls = Ledger.Replace(partPaid.Stalls, (item) => item.Id == stallId, closed),
                Ledger = Ledger.Concat<LedgerEntry>(partPaid.Ledger, new CloseEntry
                {
                    At = at,
                    StallId = stallId,
                    Owed = owed,
                    Purse = stall.Purse,
                    Unpaid = owed - stall.Purse,
                }),
            };
        }

        var paid = PayClerk(state, stall, owed, at);
        var settled = stall with
        {
            Purse = stall.Purse - owed,
            WorkedSimSeconds = stall.WorkedSimSeconds - hours * Time.HOUR_SIM_SECONDS,
        };
        return paid with { Stalls = Ledger.Replace(paid.Stalls, (item) => item.Id == stallId, settled) };
    }

    /// <summary>Pay each open stall's clerk from its takings. A short purse pays what it holds and closes the stall.</summary>
    public static EconomyState SettleStallPayroll(EconomyState state, double at)
    {
        var next = state;
        foreach (var stall in state.Stalls)
        {
            next = SettleOne(next, stall.Id, at);
        }
        return next;
    }

    /// <summary>Marks a closed stall needs in its purse to open again: one full shift of its clerk's wage.</summary>
    public static double StallStake(EconomyState state, Stall stall)
    {
        var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
        var step = Prices.Step(career, stall.StepIndex);
        if (career == null || step == null) return 0;
        var shiftHours = Math.Max(0, Math.Floor((career.ShiftEndSeconds - career.ShiftStartSeconds) / Time.HOUR_SIM_SECONDS));
        return shiftHours * Prices.HourlyMarks(step);
    }

    /// <summary>
    /// Open a closed stall again when its owner can stake a shift's wage and still cover the week's
    /// rent with nothing owing. The stake moves from the owner's purse into the stall's, so no money is
    /// made or lost. Returns the same state when the stall stays shut.
    /// </summary>
    public static EconomyState ReopenStall(EconomyState state, string stallId, double at)
    {
        var stall = state.Stalls.FirstOrDefault((item) => item.Id == stallId);
        if (stall == null || stall.Open) return state;
        var owner = state.Households.FirstOrDefault((item) => item.Id == stall.OwnerHouseholdId);
        if (owner == null || owner.Arrears > 0) return state;
        var stake = Math.Max(0, StallStake(state, stall) - stall.Purse);
        if (owner.Marks - stake < owner.WeeklyRentMarks) return state;
        var drawn = Money.DrawMarks(owner, stake);
        if (drawn.Unpaid > 0) return state;
        var opened = stall with { Open = true, Purse = stall.Purse + drawn.Paid };
        return state with
        {
            Stalls = Ledger.Replace(state.Stalls, (item) => item.Id == stallId, opened),
            Households = Ledger.Replace(state.Households, (item) => item.Id == owner.Id, drawn.Household),
            Ledger = Ledger.Concat<LedgerEntry>(state.Ledger, new ReopenEntry
            {
                At = at,
                StallId = stallId,
                HouseholdId = owner.Id,
                Marks = drawn.Paid,
            }),
        };
    }

    /// <summary>Each morning, a closed stall whose owner can fund it opens again.</summary>
    public static EconomyState ReopenStalls(EconomyState state, double at)
    {
        var next = state;
        foreach (var stall in state.Stalls)
        {
            if (!stall.Open) next = ReopenStall(next, stall.Id, at);
        }
        return next;
    }
}
