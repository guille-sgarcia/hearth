using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim.Deps.Js;

namespace Hearth.Core.Sim.Deps.Economy;

// TODO(merge): ported by the sim agent from src/economy (time, prices, money, places, stall, housing,
// simulate, and the catalog data the sim reads); replace with Hearth.Core.Economy.

/// <summary>time.ts</summary>
public static class Time
{
    public const double ECONOMY_SCHEMA_VERSION = 1;
    public const double HOUR_SIM_SECONDS = 60 * 60;
    public const double DAY_SIM_SECONDS = 24 * HOUR_SIM_SECONDS;
    public const double WEEK_SIM_SECONDS = 7 * DAY_SIM_SECONDS;

    public static double ShiftSecondsInInterval(double from, double to, double shiftStartSeconds, double shiftEndSeconds)
    {
        if (to <= from) return 0;
        double total = 0;
        var firstDay = Math.Floor(from / DAY_SIM_SECONDS);
        var lastDay = Math.Floor((to - 1) / DAY_SIM_SECONDS);
        for (var day = firstDay; day <= lastDay; day += 1)
        {
            var open = day * DAY_SIM_SECONDS + shiftStartSeconds;
            var close = day * DAY_SIM_SECONDS + shiftEndSeconds;
            var lo = Math.Max(from, open);
            var hi = Math.Min(to, close);
            if (hi > lo) total += hi - lo;
        }
        return total;
    }

    public static List<double> RentDueTimes(double from, double to, double period)
    {
        var times = new List<double>();
        if (!JsMath.IsSafeInteger(period) || period <= 0 || to <= from) return times;
        var due = (Math.Floor(from / period) + 1) * period;
        while (due <= to)
        {
            if (due > from) times.Add(due);
            due += period;
        }
        return times;
    }
}

/// <summary>prices.ts</summary>
public static class Prices
{
    public static double HourlyMarks(CareerStep step)
    {
        if (step.BlockSimSeconds <= 0) return 0;
        return Math.Floor((step.Marks * Time.HOUR_SIM_SECONDS) / step.BlockSimSeconds);
    }
}

/// <summary>places.ts</summary>
public static class Places
{
    public static CityPlace? PlaceById(City city, string id) => city.Places.FirstOrDefault((place) => place.Id == id);

    public static bool IsInsidePlace(CityPlace place, double x, double z)
    {
        var dx = x - place.X;
        var dz = z - place.Z;
        return dx * dx + dz * dz <= place.Radius * place.Radius;
    }
}

public readonly record struct Drawn(Household Household, double Paid, double Unpaid);

/// <summary>money.ts</summary>
public static class Money
{
    private static readonly string[] ENVELOPES = { "shelter", "provisions", "leisure" };

    public static double EnvelopeSum(Envelopes envelopes) => envelopes.Shelter + envelopes.Provisions + envelopes.Leisure;

    public static Envelopes Allocate(double amount, BudgetShares shares)
    {
        if (!JsMath.IsSafeInteger(amount) || amount < 0) throw new InvalidOperationException("amount must be a non-negative integer");
        var weights = ENVELOPES.Select((id) => shares[id]).ToArray();
        if (weights.Any((weight) => !JsMath.IsSafeInteger(weight) || weight < 0)) throw new InvalidOperationException("budget shares must be non-negative integers");
        if (weights.Sum() != 100) throw new InvalidOperationException("budget shares must sum to 100");
        var floors = weights.Select((weight) => Math.Floor((amount * weight) / 100)).ToArray();
        var remainders = weights.Select((weight, index) => (Index: index, Remainder: (amount * weight) % 100)).ToList();
        JsMath.StableSort(remainders, (a, b) =>
        {
            var d = b.Remainder - a.Remainder;
            return d != 0 ? d : a.Index - b.Index;
        });
        var marks = floors.ToArray();
        var used = floors.Sum();
        var cursor = 0;
        while (used < amount)
        {
            var target = remainders[cursor % remainders.Count];
            marks[target.Index] += 1;
            used += 1;
            cursor += 1;
        }
        return new Envelopes { Shelter = marks[0], Provisions = marks[1], Leisure = marks[2] };
    }

    public static Envelopes AddEnvelopes(Envelopes left, Envelopes right) => new()
    {
        Shelter = left.Shelter + right.Shelter,
        Provisions = left.Provisions + right.Provisions,
        Leisure = left.Leisure + right.Leisure,
    };

    public static void AssertFunds(Household household)
    {
        if (EnvelopeSum(household.Envelopes) != household.Marks) throw new InvalidOperationException($"household {household.Id} envelopes do not match its marks");
        if (household.Marks < 0 || household.Arrears < 0) throw new InvalidOperationException($"household {household.Id} has negative funds");
    }

    public static Household CreditMarks(Household household, double amount)
    {
        if (!JsMath.IsSafeInteger(amount) || amount < 0) throw new InvalidOperationException("credit amount must be a non-negative integer");
        var next = household with
        {
            Marks = household.Marks + amount,
            Envelopes = household.Envelopes with { Shelter = household.Envelopes.Shelter + amount },
        };
        AssertFunds(next);
        return next;
    }

    public static Drawn DrawMarks(Household household, double amount)
    {
        if (!JsMath.IsSafeInteger(amount) || amount < 0) throw new InvalidOperationException("draw amount must be a non-negative integer");
        var remaining = amount;
        var envelopes = household.Envelopes with { };
        foreach (var envelope in ENVELOPES)
        {
            var take = Math.Min(envelopes[envelope], remaining);
            envelopes[envelope] -= take;
            remaining -= take;
        }
        var paid = amount - remaining;
        var next = household with { Envelopes = envelopes, Marks = household.Marks - paid };
        AssertFunds(next);
        return new Drawn(next, paid, remaining);
    }

    public sealed class HouseholdDraft
    {
        public string Id = "";
        public string ResidencePlaceId = "";
        public List<string> MemberIds = new();
        public double Marks;
        public double WeeklyRentMarks;
        public BudgetShares BudgetShares = new();
        public List<Employment> Employments = new();
        public double? Arrears;
    }

    public static Household BuildHousehold(HouseholdDraft draft)
    {
        var household = new Household
        {
            Id = draft.Id,
            ResidencePlaceId = draft.ResidencePlaceId,
            MemberIds = draft.MemberIds.ToList(),
            Marks = draft.Marks,
            Arrears = draft.Arrears ?? 0,
            WeeklyRentMarks = draft.WeeklyRentMarks,
            BudgetShares = draft.BudgetShares with { },
            Envelopes = Allocate(draft.Marks, draft.BudgetShares),
            Employments = draft.Employments.Select((job) => job with { }).ToList(),
        };
        AssertFunds(household);
        return household;
    }
}

/// <summary>stall.ts</summary>
public static class Stalls
{
    public static EconomyState AccrueStallWork(EconomyState state, IReadOnlyList<Presence> presences, double from, double to)
    {
        if (state.Stalls.Count == 0) return state;
        var present = new Dictionary<string, Presence>();
        foreach (var p in presences) present[p.CharacterId] = p;
        var changed = false;
        var stalls = state.Stalls.Select((stall) =>
        {
            if (!stall.Open) return stall;
            var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
            var place = Places.PlaceById(state.City, stall.PlaceId);
            if (career == null || place == null || !present.TryGetValue(stall.ClerkId, out var where) || !Places.IsInsidePlace(place, where.X, where.Z)) return stall;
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
            Households = state.Households.Select((item) => item.Id == household.Id ? paid : item).ToList(),
            Ledger = state.Ledger.Append(new LedgerEntry
            {
                Kind = "payroll", At = at, StallId = stall.Id, OwnerHouseholdId = stall.OwnerHouseholdId, ClerkId = stall.ClerkId,
                HouseholdId = household.Id, PlaceId = stall.PlaceId, Marks = marks,
            }.Ordered("kind", "at", "stallId", "ownerHouseholdId", "clerkId", "householdId", "placeId", "marks")).ToList(),
        };
    }

    private static EconomyState SettleOne(EconomyState state, string stallId, double at)
    {
        var stall = state.Stalls.FirstOrDefault((item) => item.Id == stallId);
        if (stall == null || !stall.Open) return state;
        var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
        var step = career != null && stall.StepIndex < career.Steps.Count ? career.Steps[(int)stall.StepIndex] : null;
        if (step == null) return state;
        var hourly = Prices.HourlyMarks(step);
        var hours = Math.Floor(stall.WorkedSimSeconds / Time.HOUR_SIM_SECONDS);
        if (hours <= 0 || hourly <= 0) return state;
        var owed = hours * hourly;
        if (stall.Purse < owed)
        {
            var paidState = PayClerk(state, stall, stall.Purse, at);
            var closed = stall with { Open = false, Purse = 0, WorkedSimSeconds = stall.WorkedSimSeconds - hours * Time.HOUR_SIM_SECONDS };
            return paidState with
            {
                Stalls = paidState.Stalls.Select((item) => item.Id == stallId ? closed : item).ToList(),
                Ledger = paidState.Ledger.Append(new LedgerEntry { Kind = "close", At = at, StallId = stallId, Owed = owed, Purse = stall.Purse, Unpaid = owed - stall.Purse }
                    .Ordered("kind", "at", "stallId", "owed", "purse", "unpaid")).ToList(),
            };
        }
        var paid = PayClerk(state, stall, owed, at);
        var settled = stall with { Purse = stall.Purse - owed, WorkedSimSeconds = stall.WorkedSimSeconds - hours * Time.HOUR_SIM_SECONDS };
        return paid with { Stalls = paid.Stalls.Select((item) => item.Id == stallId ? settled : item).ToList() };
    }

    public static EconomyState SettleStallPayroll(EconomyState state, double at)
    {
        var next = state;
        foreach (var stall in state.Stalls) next = SettleOne(next, stall.Id, at);
        return next;
    }

    public static double StallStake(EconomyState state, Stall stall)
    {
        var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
        var step = career != null && stall.StepIndex < career.Steps.Count ? career.Steps[(int)stall.StepIndex] : null;
        if (career == null || step == null) return 0;
        var shiftHours = Math.Max(0, Math.Floor((career.ShiftEndSeconds - career.ShiftStartSeconds) / Time.HOUR_SIM_SECONDS));
        return shiftHours * Prices.HourlyMarks(step);
    }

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
            Stalls = state.Stalls.Select((item) => item.Id == stallId ? opened : item).ToList(),
            Households = state.Households.Select((item) => item.Id == owner.Id ? drawn.Household : item).ToList(),
            Ledger = state.Ledger.Append(new LedgerEntry { Kind = "reopen", At = at, StallId = stallId, HouseholdId = owner.Id, Marks = drawn.Paid }
                .Ordered("kind", "at", "stallId", "householdId", "marks")).ToList(),
        };
    }

    public static EconomyState ReopenStalls(EconomyState state, double at)
    {
        var next = state;
        foreach (var stall in state.Stalls) if (!stall.Open) next = ReopenStall(next, stall.Id, at);
        return next;
    }
}

/// <summary>housing.ts (the parts rent settling needs).</summary>
public static class Housing
{
    public static Household? HouseholdOf(EconomyState state, string characterId) =>
        state.Households.FirstOrDefault((household) => household.MemberIds.Contains(characterId));

    public static double WeeklyJobIncome(EconomyState state, Household household)
    {
        var days = state.RentPeriodSimSeconds / Time.DAY_SIM_SECONDS;
        if (!JsMath.IsInteger(days) || days <= 0) throw new InvalidOperationException("rent period must cover a whole number of days");
        double total = 0;
        foreach (var job in household.Employments)
        {
            var career = state.Careers.FirstOrDefault((item) => item.Id == job.CareerId);
            var step = career != null && job.StepIndex < career.Steps.Count ? career.Steps[(int)job.StepIndex] : null;
            if (career == null || step == null) continue;
            var shift = career.ShiftEndSeconds - career.ShiftStartSeconds;
            var blocks = Math.Floor(shift / step.BlockSimSeconds);
            total += blocks * step.Marks * days;
        }
        return total;
    }

    public static bool RentBlocksPurchase(EconomyState state, Household household)
    {
        if (household.WeeklyRentMarks <= 0) return false;
        var income = WeeklyJobIncome(state, household);
        if (income <= 0) return true;
        return household.WeeklyRentMarks * 100 > income * Catalog.RENT_LOAD_LIMIT_PERCENT;
    }

    private static EconomyState CommitMove(EconomyState state, Household household, string placeId, double at, string cause, double cost)
    {
        var destination = state.Leases.FirstOrDefault((lease) => lease.PlaceId == placeId) ?? throw new InvalidOperationException($"no lease for {placeId}");
        var leases = state.Leases.Select((lease) =>
        {
            if (lease.PlaceId == household.ResidencePlaceId) return lease with { OccupantHouseholdId = null };
            if (lease.PlaceId == placeId) return lease with { OccupantHouseholdId = household.Id };
            return lease;
        }).ToList();
        var nextHousehold = household with { ResidencePlaceId = placeId, WeeklyRentMarks = destination.WeeklyRentMarks };
        if (cost > 0)
        {
            var drawn = Money.DrawMarks(nextHousehold, cost);
            if (drawn.Unpaid > 0) throw new InvalidOperationException($"household {household.Id} cannot pay the move");
            nextHousehold = drawn.Household;
        }
        return state with
        {
            Leases = leases,
            Households = state.Households.Select((item) => item.Id == household.Id ? nextHousehold : item).ToList(),
            Ledger = state.Ledger.Append(new LedgerEntry
            {
                Kind = "move", At = at, HouseholdId = household.Id, FromPlaceId = household.ResidencePlaceId, ToPlaceId = placeId,
                WeeklyRentMarks = destination.WeeklyRentMarks, Marks = cost, Cause = cause,
            }.Ordered("kind", "at", "householdId", "fromPlaceId", "toPlaceId", "weeklyRentMarks", "marks", "cause")).ToList(),
        };
    }

    public static EconomyState SettleHousing(EconomyState state, string householdId, double at, string cause)
    {
        var household = state.Households.FirstOrDefault((item) => item.Id == householdId);
        if (household == null) return state;
        var income = WeeklyJobIncome(state, household);
        if (cause == "job" && household.WeeklyRentMarks <= income) return state;
        var candidates = state.Leases.Where((lease) =>
            lease.OccupantHouseholdId == null && lease.WeeklyRentMarks < household.WeeklyRentMarks && lease.WeeklyRentMarks <= income).ToList();
        JsMath.StableSort(candidates, (l, r) =>
        {
            var d = r.WeeklyRentMarks - l.WeeklyRentMarks;
            return d != 0 ? d : JsMath.LocaleCompare(l.PlaceId, r.PlaceId);
        });
        if (candidates.Count == 0) return state;
        return CommitMove(state, household, candidates[0].PlaceId, at, cause, 0);
    }
}

/// <summary>catalog.ts (the data the sim reads).</summary>
public static class Catalog
{
    public static BudgetShares DEFAULT_BUDGET_SHARES => new() { Shelter = 50, Provisions = 30, Leisure = 20 };
    public const double RENT_LOAD_LIMIT_PERCENT = 60;
    public const double MOVE_COST_MARKS = 24;
    public const double CINDER_LANE_RENT = 180;
    public const double BRIAR_RENT = 40;
    public const double ORCHARD_RENT = 400;
    public const double HIGH_GABLE_RENT = 900;
    public const double MILL_LOFT_RENT = 350;
    public const double ELLISON_STARTING_MARKS = 40;
    public const double ELLISON_WEEKLY_RENT = CINDER_LANE_RENT;

    private const double H = Time.HOUR_SIM_SECONDS;

    private static CareerStep Step(string id, string title, double marks, double? promote) =>
        new() { Id = id, Title = title, Marks = marks, BlockSimSeconds = H, BlocksToPromote = promote };

    private static Career C(string id, string name, double start, double end, params CareerStep[] steps) =>
        new() { Id = id, Name = name, ShiftStartSeconds = start * H, ShiftEndSeconds = end * H, Steps = steps.ToList() };

    public static readonly IReadOnlyList<Career> CAREERS = new[]
    {
        C("harbor-clerk", "Harbor clerk", 8, 16, Step("slip-runner", "Slip runner", 6, 80), Step("desk-clerk", "Desk clerk", 9, 80), Step("tide-officer", "Tide officer", 13, null)),
        C("print-shop", "Print shop", 8, 16, Step("apprentice", "Apprentice", 4, 400), Step("compositor", "Compositor", 7, null)),
        C("stall-keeper", "Stall keeper", 8, 16, Step("keeper", "Keeper", 3, null)),
        C("bakery", "Bakery", 5, 13, Step("oven-hand", "Oven hand", 5, 20), Step("loaf-baker", "Loaf baker", 8, 24), Step("master-baker", "Master baker", 12, null)),
        C("ferry", "Ferry", 9, 17, Step("pole-hand", "Pole hand", 4, 40), Step("coxswain", "Coxswain", 7, 48), Step("ferry-pilot", "Ferry pilot", 11, null)),
        C("dye-works", "Dye works", 10, 18, Step("vat-hand", "Vat hand", 5, 32), Step("colorist", "Colorist", 9, 40), Step("master-dyer", "Master dyer", 14, null)),
        C("orchard", "Orchard", 8, 16, Step("picker", "Picker", 4, null)),
        C("kiln-tender", "Kiln market", 8, 16, Step("kiln-hand", "Kiln hand", 6, null)),
        C("clinic", "Lane clinic", 9, 17, Step("visitor", "Visitor", 7, null)),
        C("reading-room", "Reading room", 10, 16, Step("reader", "Reader", 5, null)),
    };

    public static List<ResidenceLease> DEFAULT_LEASES => new()
    {
        new() { PlaceId = "wharf-cot", WeeklyRentMarks = 0, OccupantHouseholdId = null },
        new() { PlaceId = "briar-room", WeeklyRentMarks = BRIAR_RENT, OccupantHouseholdId = null },
        new() { PlaceId = "cinder-lane-house", WeeklyRentMarks = CINDER_LANE_RENT, OccupantHouseholdId = null },
        new() { PlaceId = "orchard-house", WeeklyRentMarks = ORCHARD_RENT, OccupantHouseholdId = null },
        new() { PlaceId = "high-gable", WeeklyRentMarks = HIGH_GABLE_RENT, OccupantHouseholdId = null },
        new() { PlaceId = "mill-loft", WeeklyRentMarks = MILL_LOFT_RENT, OccupantHouseholdId = null },
    };

    public static List<ResidenceLease> LeasesFor(IReadOnlyList<Household> households, IReadOnlyList<ResidenceLease>? leases)
    {
        if (leases != null) return leases.Select((lease) => lease with { }).ToList();
        var next = DEFAULT_LEASES;
        foreach (var lease in next) lease.OccupantHouseholdId = null;
        foreach (var household in households)
        {
            var lease = next.FirstOrDefault((item) => item.PlaceId == household.ResidencePlaceId);
            if (lease != null) lease.OccupantHouseholdId = household.Id;
        }
        return next;
    }

    public static List<Stall> DEFAULT_STALLS => new()
    {
        new() { Id = "ellison-stall", PlaceId = "ellison-stall", OwnerHouseholdId = "ellison", ClerkId = "bram-keel", CareerId = "stall-keeper", StepIndex = 0, Purse = 0, Open = true, WorkedSimSeconds = 0 },
    };

    public static List<Stall> StallsFor(IReadOnlyList<Household> households, IReadOnlyList<Stall>? stalls)
    {
        if (stalls != null) return stalls.Select((stall) => stall with { }).ToList();
        var owners = households.Select((h) => h.Id).ToHashSet();
        var members = households.SelectMany((h) => h.MemberIds).ToHashSet();
        return DEFAULT_STALLS.Where((stall) => owners.Contains(stall.OwnerHouseholdId) && members.Contains(stall.ClerkId)).ToList();
    }
}

/// <summary>simulate.ts</summary>
public static class EconomySimulate
{
    public sealed class EconomyOptions
    {
        public double? ClockSimSeconds;
        public double? RentPeriodSimSeconds;
        public City? City;
        public IReadOnlyList<Career>? Careers;
        public IReadOnlyList<SpendAction>? Actions;
        public IReadOnlyList<Household>? Households;
        public IReadOnlyList<ResidenceLease>? Leases;
        public IReadOnlyList<Stall>? Stalls;
    }

    /// <summary>TODO(merge): the default city, households and spend actions are not ported here; pass them.</summary>
    public static EconomyState CreateEconomy(EconomyOptions options)
    {
        var households = JsJson.Clone((options.Households ?? Array.Empty<Household>()).ToList());
        return new EconomyState
        {
            SchemaVersion = Time.ECONOMY_SCHEMA_VERSION,
            ClockSimSeconds = options.ClockSimSeconds ?? 0,
            RentPeriodSimSeconds = options.RentPeriodSimSeconds ?? Time.WEEK_SIM_SECONDS,
            City = JsJson.Clone(options.City ?? new City()),
            Careers = JsJson.Clone((options.Careers ?? Catalog.CAREERS).ToList()),
            Actions = JsJson.Clone((options.Actions ?? Array.Empty<SpendAction>()).ToList()),
            Leases = Catalog.LeasesFor(households, options.Leases),
            Stalls = Catalog.StallsFor(households, options.Stalls),
            Households = households,
            Ledger = new(),
        };
    }

    private readonly record struct PaidBlock(string StepId, double Marks, double SimSeconds);

    private static (Employment Job, List<PaidBlock> Wages) PayBlocks(Employment job, Career career, double seconds)
    {
        var banked = job.BankedSimSeconds + seconds;
        var stepIndex = job.StepIndex;
        var blocksOnStep = job.BlocksOnStep;
        var wages = new List<PaidBlock>();
        while (banked > 0)
        {
            var step = stepIndex < career.Steps.Count ? career.Steps[(int)stepIndex] : null;
            if (step == null || banked < step.BlockSimSeconds) break;
            banked -= step.BlockSimSeconds;
            wages.Add(new PaidBlock(step.Id, step.Marks, step.BlockSimSeconds));
            blocksOnStep += 1;
            var hasNext = stepIndex + 1 < career.Steps.Count;
            if (step.BlocksToPromote != null && blocksOnStep >= step.BlocksToPromote && hasNext)
            {
                stepIndex += 1;
                blocksOnStep = 0;
            }
        }
        return (job with { BankedSimSeconds = banked, StepIndex = stepIndex, BlocksOnStep = blocksOnStep }, wages);
    }

    private static EconomyState ApplyWork(EconomyState state, IReadOnlyList<Presence> presences, double from, double to)
    {
        if (to <= from) return state;
        var where = new Dictionary<string, Presence>();
        foreach (var presence in presences)
        {
            if (where.ContainsKey(presence.CharacterId)) throw new InvalidOperationException($"duplicate presence for {presence.CharacterId}");
            where[presence.CharacterId] = presence;
        }
        List<LedgerEntry>? ledger = null;
        var any = false;
        var households = new List<Household>(state.Households.Count);
        foreach (var household in state.Households)
        {
            var marks = household.Marks;
            var envelopes = household.Envelopes;
            var employmentChanged = false;
            var employments = new List<Employment>(household.Employments.Count);
            foreach (var job in household.Employments)
            {
                var career = state.Careers.FirstOrDefault((item) => item.Id == job.CareerId);
                var place = Places.PlaceById(state.City, job.WorkplacePlaceId);
                if (career == null || place == null || place.Kind != "workplace") { employments.Add(job); continue; }
                var atWorkplace = where.TryGetValue(job.CharacterId, out var presence) && Places.IsInsidePlace(place, presence.X, presence.Z);
                var seconds = atWorkplace ? Time.ShiftSecondsInInterval(from, to, career.ShiftStartSeconds, career.ShiftEndSeconds) : 0;
                if (seconds == 0) { employments.Add(job); continue; }
                var paid = PayBlocks(job, career, seconds);
                if (paid.Wages.Count == 0 && paid.Job.BankedSimSeconds == job.BankedSimSeconds) { employments.Add(job); continue; }
                employmentChanged = true;
                any = true;
                foreach (var wage in paid.Wages)
                {
                    marks += wage.Marks;
                    envelopes = Money.AddEnvelopes(envelopes, Money.Allocate(wage.Marks, household.BudgetShares));
                    ledger ??= state.Ledger.ToList();
                    ledger.Add(new LedgerEntry
                    {
                        Kind = "wage", At = to, HouseholdId = household.Id, CharacterId = job.CharacterId, PlaceId = place.Id,
                        StepId = wage.StepId, Marks = wage.Marks, SimSeconds = wage.SimSeconds,
                    }.Ordered("kind", "at", "householdId", "characterId", "placeId", "stepId", "marks", "simSeconds"));
                }
                employments.Add(paid.Job);
            }
            if (!employmentChanged) { households.Add(household); continue; }
            var next = household with { Marks = marks, Envelopes = envelopes, Employments = employments };
            Money.AssertFunds(next);
            households.Add(next);
        }
        if (!any) return state;
        return state with { Households = households, Ledger = ledger ?? state.Ledger.ToList() };
    }

    private static EconomyState ChargeRent(EconomyState state, string householdId, double at)
    {
        var household = state.Households.FirstOrDefault((item) => item.Id == householdId);
        if (household == null || household.WeeklyRentMarks <= 0) return state;
        var drawn = Money.DrawMarks(household, household.WeeklyRentMarks);
        var charged = drawn.Household with { Arrears = drawn.Household.Arrears + drawn.Unpaid };
        double backPaid = 0;
        if (drawn.Unpaid == 0 && charged.Arrears > 0)
        {
            var back = Money.DrawMarks(charged, charged.Arrears);
            backPaid = back.Paid;
            charged = back.Household with { Arrears = back.Unpaid };
        }
        Money.AssertFunds(charged);
        var billed = state with
        {
            Households = state.Households.Select((item) => item.Id == householdId ? charged : item).ToList(),
            Ledger = state.Ledger.Append(new LedgerEntry
            {
                Kind = "rent", At = at, HouseholdId = householdId, ResidencePlaceId = household.ResidencePlaceId,
                Marks = drawn.Paid + backPaid, Unpaid = drawn.Unpaid,
            }.Ordered("kind", "at", "householdId", "residencePlaceId", "marks", "unpaid")).ToList(),
        };
        if (drawn.Unpaid == 0) return billed;
        return Housing.SettleHousing(billed, householdId, at, "arrears");
    }

    private static EconomyState ApplyRent(EconomyState state, double at)
    {
        var next = state;
        foreach (var household in state.Households) next = ChargeRent(next, household.Id, at);
        return next;
    }

    public static EconomyState Advance(EconomyState state, IReadOnlyList<Presence> presences, double elapsedSimSeconds)
    {
        if (!JsMath.IsSafeInteger(elapsedSimSeconds) || elapsedSimSeconds < 0) throw new InvalidOperationException("elapsedSimSeconds must be a non-negative integer");
        if (elapsedSimSeconds == 0) return state;
        var end = state.ClockSimSeconds + elapsedSimSeconds;
        var dues = Time.RentDueTimes(state.ClockSimSeconds, end, state.RentPeriodSimSeconds);
        var mornings = Time.RentDueTimes(state.ClockSimSeconds, end, Time.DAY_SIM_SECONDS);
        var marks = dues.Concat(mornings).Distinct().OrderBy((x) => x).ToList();
        var next = state;
        var cursor = state.ClockSimSeconds;
        foreach (var at in marks)
        {
            next = ApplyWork(next, presences, cursor, at);
            next = Stalls.AccrueStallWork(next, presences, cursor, at);
            if (mornings.Contains(at)) next = Stalls.ReopenStalls(next, at);
            if (dues.Contains(at))
            {
                next = ApplyRent(next, at);
                next = Stalls.SettleStallPayroll(next, at);
            }
            cursor = at;
        }
        next = ApplyWork(next, presences, cursor, end);
        next = Stalls.AccrueStallWork(next, presences, cursor, end);
        return next with { ClockSimSeconds = end };
    }
}
