using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Economy;

/// <summary>`{ household, paid, unpaid }` from <see cref="Money.DrawMarks"/>.</summary>
public sealed record DrawResult(Household Household, double Paid, double Unpaid);

public sealed record HouseholdDraft
{
    public string Id { get; init; } = "";
    public string ResidencePlaceId { get; init; } = "";
    public List<string> MemberIds { get; init; } = new();
    public double Marks { get; init; }
    public double WeeklyRentMarks { get; init; }
    public BudgetShares BudgetShares { get; init; } = new();
    public List<Employment> Employments { get; init; } = new();
    public double? Arrears { get; init; }
}

// money.ts
public static class Money
{
    private static readonly string[] ENVELOPES = { "shelter", "provisions", "leisure" };

    public static double EnvelopeSum(Envelopes envelopes) => envelopes.Shelter + envelopes.Provisions + envelopes.Leisure;

    /// <summary>Split `amount` across envelopes. Shares are percents and must sum to 100.</summary>
    public static Envelopes Allocate(double amount, BudgetShares shares)
    {
        if (!JsMath.IsSafeInteger(amount) || amount < 0)
        {
            throw new InvalidOperationException("amount must be a non-negative integer");
        }
        var weights = ENVELOPES.Select(shares.Get).ToArray();
        if (weights.Any((weight) => !JsMath.IsSafeInteger(weight) || weight < 0))
        {
            throw new InvalidOperationException("budget shares must be non-negative integers");
        }
        if (weights.Aggregate(0d, (sum, weight) => sum + weight) != 100)
        {
            throw new InvalidOperationException("budget shares must sum to 100");
        }

        var floors = weights.Select((weight) => Math.Floor((amount * weight) / 100)).ToArray();
        var remainders = weights.Select((weight, index) => (Index: index, Remainder: (amount * weight) % 100)).ToList();
        JsMath.StableSort(remainders, (a, b) =>
        {
            var byRemainder = b.Remainder - a.Remainder;
            return byRemainder != 0 ? byRemainder : a.Index - b.Index;
        });

        var marks = floors.ToArray();
        var used = floors.Aggregate(0d, (sum, value) => sum + value);
        var cursor = 0;
        while (used < amount)
        {
            var target = remainders[cursor % remainders.Count];
            marks[target.Index] += 1;
            used += 1;
            cursor += 1;
        }

        return new Envelopes(marks[0], marks[1], marks[2]);
    }

    public static Envelopes AddEnvelopes(Envelopes left, Envelopes right) =>
        new(left.Shelter + right.Shelter, left.Provisions + right.Provisions, left.Leisure + right.Leisure);

    public static void AssertFunds(Household household)
    {
        if (EnvelopeSum(household.Envelopes) != household.Marks)
        {
            throw new InvalidOperationException($"household {household.Id} envelopes do not match its marks");
        }
        if (household.Marks < 0 || household.Arrears < 0)
        {
            throw new InvalidOperationException($"household {household.Id} has negative funds");
        }
    }

    /// <summary>Put marks back into shelter, the envelope a house is bought from.</summary>
    public static Household CreditMarks(Household household, double amount)
    {
        if (!JsMath.IsSafeInteger(amount) || amount < 0)
        {
            throw new InvalidOperationException("credit amount must be a non-negative integer");
        }
        var next = household with
        {
            Marks = household.Marks + amount,
            Envelopes = household.Envelopes with { Shelter = household.Envelopes.Shelter + amount },
        };
        AssertFunds(next);
        return next;
    }

    /// <summary>Take marks from shelter, then provisions, then leisure. Shortfall is unpaid.</summary>
    public static DrawResult DrawMarks(Household household, double amount)
    {
        if (!JsMath.IsSafeInteger(amount) || amount < 0)
        {
            throw new InvalidOperationException("draw amount must be a non-negative integer");
        }
        var remaining = amount;
        var envelopes = household.Envelopes with { };
        foreach (var envelope in ENVELOPES)
        {
            var take = Math.Min(envelopes.Get(envelope), remaining);
            envelopes = envelopes.With(envelope, envelopes.Get(envelope) - take);
            remaining -= take;
        }
        var paid = amount - remaining;
        var next = household with { Envelopes = envelopes, Marks = household.Marks - paid };
        AssertFunds(next);
        return new DrawResult(next, paid, remaining);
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

// time.ts
public static class Time
{
    public const double HOUR_SIM_SECONDS = 60 * 60;
    public const double DAY_SIM_SECONDS = 24 * HOUR_SIM_SECONDS;
    public const double WEEK_SIM_SECONDS = 7 * DAY_SIM_SECONDS;

    /// <summary>
    /// Sim seconds inside [from, to) that also fall in each day's shift window.
    /// The window is half-open and does not wrap past midnight.
    /// </summary>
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

    /// <summary>Due instants in (from, to]. The first due is one period after zero, not at zero.</summary>
    /// <summary>Whether <see cref="RentDueTimes"/> holds any time.</summary>
    public static bool RentDueWithin(double from, double to, double period)
    {
        if (!JsMath.IsSafeInteger(period) || period <= 0 || to <= from) return false;
        var due = (Math.Floor(from / period) + 1) * period;
        while (due <= from) due += period;
        return due <= to;
    }

    public static List<double> RentDueTimes(double from, double to, double period)
    {
        if (!JsMath.IsSafeInteger(period) || period <= 0 || to <= from) return new List<double>();
        var times = new List<double>();
        var due = (Math.Floor(from / period) + 1) * period;
        while (due <= to)
        {
            if (due > from) times.Add(due);
            due += period;
        }
        return times;
    }
}

// places.ts
public static class Places
{
    public static CityPlace? PlaceById(City city, string id) => city.Places.FirstOrDefault((place) => place.Id == id);

    /// <summary>Squared distance keeps the radius boundary exact for integer coordinates.</summary>
    public static bool IsInsidePlace(CityPlace place, Point point)
    {
        var dx = point.X - place.X;
        var dz = point.Z - place.Z;
        return dx * dx + dz * dz <= place.Radius * place.Radius;
    }

    public static double DistanceBetween(CityPlace left, CityPlace right) => JsMath.Hypot(left.X - right.X, left.Z - right.Z);
}

// prices.ts
public static class Prices
{
    /// <summary>Marks per hour of a career step, rounded down.</summary>
    public static double HourlyMarks(CareerStep step)
    {
        if (step.BlockSimSeconds <= 0) return 0;
        return Math.Floor((step.Marks * Time.HOUR_SIM_SECONDS) / step.BlockSimSeconds);
    }

    private static CareerStep? StepAt(Career? career, double index) =>
        career != null && index >= 0 && index < career.Steps.Count && JsMath.IsInteger(index) ? career.Steps[(int)index] : null;

    /// <summary>
    /// Mean hourly wage of everyone currently earning, in marks, rounded down.
    /// That is each household job, plus the keeper of every stall that is still open.
    /// Wage-priced goods follow this. Other shops keep their listed cost.
    /// </summary>
    public static double CityHourlyWage(EconomyState state)
    {
        double sum = 0;
        double count = 0;
        void Add(CareerStep? step)
        {
            if (step == null) return;
            var hourly = HourlyMarks(step);
            if (hourly <= 0) return;
            sum += hourly;
            count += 1;
        }
        foreach (var household in state.Households)
        {
            foreach (var job in household.Employments)
            {
                var career = state.Careers.FirstOrDefault((item) => item.Id == job.CareerId);
                Add(StepAt(career, job.StepIndex));
            }
        }
        foreach (var stall in state.Stalls)
        {
            if (!stall.Open) continue;
            var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
            Add(StepAt(career, stall.StepIndex));
        }
        if (count == 0) return 0;
        return Math.Floor(sum / count);
    }

    /// <summary>What a purchase costs right now. Goods with wage hours follow the city wage.</summary>
    public static double QuotedPrice(EconomyState state, SpendAction action)
    {
        if (action.WageHours == null) return action.Cost;
        var hourly = CityHourlyWage(state);
        var rate = hourly > 0 ? hourly : 1;
        return action.WageHours.Value * rate;
    }

    /// <summary>`career.steps[index]`, undefined when out of range.</summary>
    internal static CareerStep? Step(Career? career, double index) => StepAt(career, index);
}
