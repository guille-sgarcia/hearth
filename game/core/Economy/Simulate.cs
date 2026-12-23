using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Economy;

public sealed record EconomyOptions
{
    public double? ClockSimSeconds { get; init; }
    public double? RentPeriodSimSeconds { get; init; }
    public City? City { get; init; }
    public List<Career>? Careers { get; init; }
    public List<SpendAction>? Actions { get; init; }
    public List<Household>? Households { get; init; }
    public List<ResidenceLease>? Leases { get; init; }
    public List<Stall>? Stalls { get; init; }
}

// simulate.ts
public static class Simulate
{
    public static EconomyState CreateEconomy(EconomyOptions? options = null)
    {
        options ??= new EconomyOptions();
        var households = JsJson.Clone(options.Households ?? new List<Household> { Catalog.EllisonHousehold(), Catalog.KeelHousehold() });
        var state = new EconomyState
        {
            SchemaVersion = Types.ECONOMY_SCHEMA_VERSION,
            ClockSimSeconds = options.ClockSimSeconds ?? 0,
            RentPeriodSimSeconds = options.RentPeriodSimSeconds ?? Time.WEEK_SIM_SECONDS,
            City = JsJson.Clone(options.City ?? Catalog.CINDER_REACH),
            Careers = JsJson.Clone(options.Careers ?? Catalog.CAREERS),
            Actions = JsJson.Clone(options.Actions ?? Catalog.SPEND_ACTIONS),
            Leases = Catalog.LeasesFor(households, options.Leases),
            Stalls = Catalog.StallsFor(households, options.Stalls),
            Households = households,
            Ledger = new List<LedgerEntry>(),
        };
        Validate.ValidateEconomy(state);
        return state;
    }

    private static Dictionary<string, Presence> PresenceMap(IReadOnlyList<Presence> presences)
    {
        var map = new Dictionary<string, Presence>(StringComparer.Ordinal);
        foreach (var presence in presences)
        {
            if (map.ContainsKey(presence.CharacterId))
            {
                throw new InvalidOperationException($"duplicate presence for {presence.CharacterId}");
            }
            map[presence.CharacterId] = presence;
        }
        return map;
    }

    private sealed record PaidBlock(string StepId, double Marks, double SimSeconds);

    private static (Employment Job, List<PaidBlock> Wages) PayBlocks(Employment job, Career career, double seconds)
    {
        var banked = job.BankedSimSeconds + seconds;
        var stepIndex = job.StepIndex;
        var blocksOnStep = job.BlocksOnStep;
        var wages = new List<PaidBlock>();

        while (banked > 0)
        {
            var step = Prices.Step(career, stepIndex);
            if (step == null || banked < step.BlockSimSeconds) break;
            banked -= step.BlockSimSeconds;
            wages.Add(new PaidBlock(step.Id, step.Marks, step.BlockSimSeconds));
            blocksOnStep += 1;
            var next = Prices.Step(career, stepIndex + 1);
            if (step.BlocksToPromote != null && blocksOnStep >= step.BlocksToPromote.Value && next != null)
            {
                stepIndex += 1;
                blocksOnStep = 0;
            }
        }

        return (job with { BankedSimSeconds = banked, StepIndex = stepIndex, BlocksOnStep = blocksOnStep }, wages);
    }

    private static bool AnyoneEarns(EconomyState state, IReadOnlyList<Presence> presences, double from, double to)
    {
        for (var i = 0; i < presences.Count; i++)
            for (var j = i + 1; j < presences.Count; j++)
                if (string.Equals(presences[i].CharacterId, presences[j].CharacterId, StringComparison.Ordinal))
                    throw new InvalidOperationException($"duplicate presence for {presences[j].CharacterId}");
        foreach (var household in state.Households)
        {
            foreach (var job in household.Employments)
            {
                Presence? presence = null;
                for (var i = 0; i < presences.Count && presence == null; i++) if (string.Equals(presences[i].CharacterId, job.CharacterId, StringComparison.Ordinal)) presence = presences[i];
                if (presence == null) continue;
                Career? career = null;
                foreach (var item in state.Careers) if (item.Id == job.CareerId) { career = item; break; }
                if (career == null || Time.ShiftSecondsInInterval(from, to, career.ShiftStartSeconds, career.ShiftEndSeconds) == 0) continue;
                var place = Places.PlaceById(state.City, job.WorkplacePlaceId);
                if (place != null && place.Kind == "workplace" && Places.IsInsidePlace(place, new Point(presence.X, presence.Z))) return true;
            }
        }
        return false;
    }

    private static EconomyState ApplyWork(EconomyState state, IReadOnlyList<Presence> presences, double from, double to)
    {
        if (to <= from) return state;
        // Nobody at a workplace in its hours (most of the day): nothing changes, and the ledger, which
        // grows for as long as the city runs, is not copied to find that out.
        if (!AnyoneEarns(state, presences, from, to)) return state;
        var where = PresenceMap(presences);
        var ledger = state.Ledger.ToList();
        var any = false;

        var households = state.Households.Select((household) =>
        {
            var marks = household.Marks;
            var envelopes = household.Envelopes;
            var employmentChanged = false;

            var employments = household.Employments.Select((job) =>
            {
                var career = state.Careers.FirstOrDefault((item) => item.Id == job.CareerId);
                var place = Places.PlaceById(state.City, job.WorkplacePlaceId);
                if (career == null || place == null || place.Kind != "workplace") return job;

                where.TryGetValue(job.CharacterId, out var presence);
                var atWorkplace = presence != null && Places.IsInsidePlace(place, new Point(presence.X, presence.Z));
                var seconds = atWorkplace
                    ? Time.ShiftSecondsInInterval(from, to, career.ShiftStartSeconds, career.ShiftEndSeconds)
                    : 0;
                if (seconds == 0) return job;

                var paid = PayBlocks(job, career, seconds);
                if (paid.Wages.Count == 0 && paid.Job.BankedSimSeconds == job.BankedSimSeconds) return job;
                employmentChanged = true;
                any = true;

                foreach (var wage in paid.Wages)
                {
                    marks += wage.Marks;
                    envelopes = Money.AddEnvelopes(envelopes, Money.Allocate(wage.Marks, household.BudgetShares));
                    ledger.Add(new WageEntry
                    {
                        At = to,
                        HouseholdId = household.Id,
                        CharacterId = job.CharacterId,
                        PlaceId = place.Id,
                        StepId = wage.StepId,
                        Marks = wage.Marks,
                        SimSeconds = wage.SimSeconds,
                    });
                }
                return paid.Job;
            }).ToList();

            if (!employmentChanged) return household;
            var next = household with { Marks = marks, Envelopes = envelopes, Employments = employments };
            Money.AssertFunds(next);
            return next;
        }).ToList();

        if (!any) return state;
        return state with { Households = households, Ledger = ledger };
    }

    private static EconomyState ChargeRent(EconomyState state, string householdId, double at)
    {
        var household = state.Households.FirstOrDefault((item) => item.Id == householdId);
        if (household == null || household.WeeklyRentMarks <= 0) return state;
        var drawn = Money.DrawMarks(household, household.WeeklyRentMarks);
        var charged = drawn.Household with { Arrears = drawn.Household.Arrears + drawn.Unpaid };
        // With this week paid in full, what is left in the purse goes to the back rent.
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
            Households = Ledger.Replace(state.Households, (item) => item.Id == householdId, charged),
            Ledger = Ledger.Concat<LedgerEntry>(state.Ledger, new RentEntry
            {
                At = at,
                HouseholdId = householdId,
                ResidencePlaceId = household.ResidencePlaceId,
                Marks = drawn.Paid + backPaid,
                Unpaid = drawn.Unpaid,
            }),
        };
        if (drawn.Unpaid == 0) return billed;
        return Housing.SettleHousing(billed, householdId, at, "arrears");
    }

    private static EconomyState ApplyRent(EconomyState state, double at)
    {
        var next = state;
        foreach (var household in state.Households)
        {
            next = ChargeRent(next, household.Id, at);
        }
        return next;
    }

    /// <summary>
    /// Move the city clock forward by `elapsedSimSeconds`.
    /// `presences` are positions on the same city plane for this whole interval.
    /// Wages count only while someone is inside their workplace during the shift.
    /// Rent is taken when the clock reaches a due time, before later wages.
    /// </summary>
    /// <summary>
    /// Whether <see cref="Advance"/> over this interval could only move the clock, wherever anyone stands: no
    /// rent or day turning, no stall open and no career in its hours. True for much of the day and all night,
    /// and it saves working out who is where.
    /// </summary>
    public static bool OnlyTimePasses(EconomyState state, double elapsedSimSeconds)
    {
        if (!JsMath.IsSafeInteger(elapsedSimSeconds) || elapsedSimSeconds <= 0) return false;
        var from = state.ClockSimSeconds;
        var end = from + elapsedSimSeconds;
        if (Time.RentDueWithin(from, end, state.RentPeriodSimSeconds) || Time.RentDueWithin(from, end, Time.DAY_SIM_SECONDS)) return false;
        foreach (var stall in state.Stalls) if (stall.Open) return false;
        foreach (var career in state.Careers) if (Time.ShiftSecondsInInterval(from, end, career.ShiftStartSeconds, career.ShiftEndSeconds) != 0) return false;
        return true;
    }

    public static EconomyState Advance(EconomyState state, IReadOnlyList<Presence> presences, double elapsedSimSeconds)
    {
        if (!JsMath.IsSafeInteger(elapsedSimSeconds) || elapsedSimSeconds < 0)
        {
            throw new InvalidOperationException("elapsedSimSeconds must be a non-negative integer");
        }
        if (elapsedSimSeconds == 0) return state;

        var end = state.ClockSimSeconds + elapsedSimSeconds;
        // Most calls are a fraction of a sim minute with no day or rent period turning in it.
        if (!Time.RentDueWithin(state.ClockSimSeconds, end, state.RentPeriodSimSeconds) && !Time.RentDueWithin(state.ClockSimSeconds, end, Time.DAY_SIM_SECONDS))
        {
            var worked = ApplyWork(state, presences, state.ClockSimSeconds, end);
            worked = Stalls.AccrueStallWork(worked, presences, state.ClockSimSeconds, end);
            return worked with { ClockSimSeconds = end };
        }
        var dues = new HashSet<double>(Time.RentDueTimes(state.ClockSimSeconds, end, state.RentPeriodSimSeconds));
        var mornings = new HashSet<double>(Time.RentDueTimes(state.ClockSimSeconds, end, Time.DAY_SIM_SECONDS));
        var marks = dues.Concat(mornings).Distinct().OrderBy((value) => value).ToList();
        var next = state;
        var cursor = state.ClockSimSeconds;
        foreach (var at in marks)
        {
            next = ApplyWork(next, presences, cursor, at);
            next = Stalls.AccrueStallWork(next, presences, cursor, at);
            // A stall shut by an earlier payroll opens again at the start of a day its owner can fund it.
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

// validate.ts
public static class Validate
{
    private static readonly string[] ENVELOPES = { "shelter", "provisions", "leisure" };
    private static readonly string[] PLACE_KINDS = { "residence", "workplace", "shop" };

    private static void Bad(string message) => throw new InvalidOperationException(message);

    public static void ValidateEconomy(EconomyState state)
    {
        if (state.SchemaVersion != 1) Bad("economy schemaVersion must be 1");
        if (!JsMath.IsSafeInteger(state.ClockSimSeconds) || state.ClockSimSeconds < 0)
        {
            Bad("clockSimSeconds must be a non-negative integer");
        }
        if (!JsMath.IsSafeInteger(state.RentPeriodSimSeconds) || state.RentPeriodSimSeconds <= 0)
        {
            Bad("rentPeriodSimSeconds must be a positive integer");
        }

        var placeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var place in state.City.Places)
        {
            if (placeIds.Contains(place.Id)) Bad($"duplicate place {place.Id}");
            placeIds.Add(place.Id);
            if (!PLACE_KINDS.Contains(place.Kind)) Bad($"place {place.Id} has an unknown kind");
            if (!double.IsFinite(place.X) || !double.IsFinite(place.Z)) Bad($"place {place.Id} is not on the city plane");
            if (!(place.Radius > 0)) Bad($"place {place.Id} needs a positive radius");
        }

        var careerIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var career in state.Careers)
        {
            if (careerIds.Contains(career.Id)) Bad($"duplicate career {career.Id}");
            careerIds.Add(career.Id);
            if (career.Steps.Count == 0) Bad($"career {career.Id} has no steps");
            if (
                !JsMath.IsSafeInteger(career.ShiftStartSeconds) ||
                !JsMath.IsSafeInteger(career.ShiftEndSeconds) ||
                career.ShiftStartSeconds < 0 ||
                career.ShiftEndSeconds > Time.DAY_SIM_SECONDS ||
                career.ShiftStartSeconds >= career.ShiftEndSeconds)
            {
                Bad($"career {career.Id} shift must sit inside one day");
            }
            var stepIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var step in career.Steps)
            {
                if (stepIds.Contains(step.Id)) Bad($"duplicate step {step.Id} on {career.Id}");
                stepIds.Add(step.Id);
                if (!JsMath.IsSafeInteger(step.Marks) || step.Marks <= 0) Bad($"step {step.Id} wage must be a positive integer");
                if (!JsMath.IsSafeInteger(step.BlockSimSeconds) || step.BlockSimSeconds <= 0)
                {
                    Bad($"step {step.Id} block must be a positive integer");
                }
                if (step.BlocksToPromote != null && (!JsMath.IsSafeInteger(step.BlocksToPromote.Value) || step.BlocksToPromote.Value <= 0))
                {
                    Bad($"step {step.Id} promotion threshold must be a positive integer or null");
                }
            }
        }

        var actionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var action in state.Actions)
        {
            if (actionIds.Contains(action.Id)) Bad($"duplicate action {action.Id}");
            actionIds.Add(action.Id);
            if (!JsMath.IsSafeInteger(action.Cost) || action.Cost <= 0) Bad($"action {action.Id} cost must be a positive integer");
            if (!ENVELOPES.Contains(action.Envelope)) Bad($"action {action.Id} envelope is unknown");
            if (!PLACE_KINDS.Contains(action.PlaceKind)) Bad($"action {action.Id} place kind is unknown");
            if (action.HomePlaceId != null)
            {
                var home = state.City.Places.FirstOrDefault((place) => place.Id == action.HomePlaceId);
                if (home == null || home.Kind != "residence") Bad($"action {action.Id} home is not a residence in the city");
            }
            if (action.ShopPlaceId != null)
            {
                var shop = state.City.Places.FirstOrDefault((place) => place.Id == action.ShopPlaceId);
                if (shop == null || shop.Kind != "shop") Bad($"action {action.Id} shop is not a shop in the city");
            }
            if (action.MinWeeklyIncome != null && (!JsMath.IsSafeInteger(action.MinWeeklyIncome.Value) || action.MinWeeklyIncome.Value < 0))
            {
                Bad($"action {action.Id} income gate must be a non-negative integer");
            }
            if (action.WageHours != null && (!JsMath.IsSafeInteger(action.WageHours.Value) || action.WageHours.Value <= 0))
            {
                Bad($"action {action.Id} wage hours must be a positive integer");
            }
        }

        var residences = state.City.Places.Where((place) => place.Kind == "residence").ToList();
        if (state.Leases.Count != residences.Count) Bad("every residence needs one lease");
        var leased = new HashSet<string>(StringComparer.Ordinal);
        var housed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var lease in state.Leases)
        {
            var place = state.City.Places.FirstOrDefault((item) => item.Id == lease.PlaceId);
            if (place == null || place.Kind != "residence") Bad($"lease {lease.PlaceId} is not a residence");
            if (leased.Contains(lease.PlaceId)) Bad($"duplicate lease {lease.PlaceId}");
            leased.Add(lease.PlaceId);
            if (!JsMath.IsSafeInteger(lease.WeeklyRentMarks) || lease.WeeklyRentMarks < 0)
            {
                Bad($"lease {lease.PlaceId} rent must be a non-negative integer");
            }
            if (lease.OccupantHouseholdId != null)
            {
                if (housed.Contains(lease.OccupantHouseholdId)) Bad($"household {lease.OccupantHouseholdId} has two homes");
                housed.Add(lease.OccupantHouseholdId);
            }
        }

        var members = new HashSet<string>(StringComparer.Ordinal);
        foreach (var household in state.Households)
        {
            if (!placeIds.Contains(household.ResidencePlaceId)) Bad($"household {household.Id} residence is not in the city");
            var home = state.City.Places.FirstOrDefault((place) => place.Id == household.ResidencePlaceId);
            if (home?.Kind != "residence") Bad($"household {household.Id} residence is not a residence place");
            var lease = state.Leases.FirstOrDefault((item) => item.PlaceId == household.ResidencePlaceId);
            if (lease == null || lease.OccupantHouseholdId != household.Id || lease.WeeklyRentMarks != household.WeeklyRentMarks)
            {
                Bad($"household {household.Id} is not the occupant of its residence lease");
            }
            if (!JsMath.IsSafeInteger(household.WeeklyRentMarks) || household.WeeklyRentMarks < 0)
            {
                Bad($"household {household.Id} rent must be a non-negative integer");
            }
            if (Money.EnvelopeSum(household.Envelopes) != household.Marks)
            {
                Bad($"household {household.Id} envelopes do not match its marks");
            }
            var shareTotal = household.BudgetShares.Shelter + household.BudgetShares.Provisions + household.BudgetShares.Leisure;
            if (shareTotal != 100) Bad($"household {household.Id} budget shares must sum to 100");
            foreach (var memberId in household.MemberIds)
            {
                if (members.Contains(memberId)) Bad($"character {memberId} is in more than one household");
                members.Add(memberId);
            }
            foreach (var job in household.Employments)
            {
                if (!household.MemberIds.Contains(job.CharacterId))
                {
                    Bad($"{job.CharacterId} works but is not a member of {household.Id}");
                }
                var career = state.Careers.FirstOrDefault((item) => item.Id == job.CareerId);
                if (career == null) Bad($"employment {job.CharacterId} career is missing");
                if (job.StepIndex < 0 || job.StepIndex >= (career?.Steps.Count ?? 0))
                {
                    Bad($"employment {job.CharacterId} step is outside the career");
                }
                var workplace = state.City.Places.FirstOrDefault((place) => place.Id == job.WorkplacePlaceId);
                if (workplace == null || workplace.Kind != "workplace")
                {
                    Bad($"{job.CharacterId} workplace must be a workplace place in the city");
                }
                if (!JsMath.IsSafeInteger(job.BankedSimSeconds) || job.BankedSimSeconds < 0)
                {
                    Bad($"{job.CharacterId} banked time must be a non-negative integer");
                }
                if (!JsMath.IsSafeInteger(job.BlocksOnStep) || job.BlocksOnStep < 0)
                {
                    Bad($"{job.CharacterId} blocks on step must be a non-negative integer");
                }
            }
        }

        var stallIds = new HashSet<string>(StringComparer.Ordinal);
        var stallPlaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stall in state.Stalls)
        {
            if (stallIds.Contains(stall.Id)) Bad($"duplicate stall {stall.Id}");
            stallIds.Add(stall.Id);
            if (stallPlaces.Contains(stall.PlaceId)) Bad($"two stalls share {stall.PlaceId}");
            stallPlaces.Add(stall.PlaceId);
            var place = state.City.Places.FirstOrDefault((item) => item.Id == stall.PlaceId);
            if (place == null || place.Kind != "shop") Bad($"stall {stall.Id} is not a shop in the city");
            if (!state.Households.Any((household) => household.Id == stall.OwnerHouseholdId))
            {
                Bad($"stall {stall.Id} owner is not a household");
            }
            if (!members.Contains(stall.ClerkId)) Bad($"stall {stall.Id} clerk is not in a household");
            var career = state.Careers.FirstOrDefault((item) => item.Id == stall.CareerId);
            if (career == null) Bad($"stall {stall.Id} career is missing");
            if (stall.StepIndex < 0 || stall.StepIndex >= (career?.Steps.Count ?? 0))
            {
                Bad($"stall {stall.Id} step is outside the career");
            }
            if (!JsMath.IsSafeInteger(stall.Purse) || stall.Purse < 0) Bad($"stall {stall.Id} purse must be a non-negative integer");
            if (!JsMath.IsSafeInteger(stall.WorkedSimSeconds) || stall.WorkedSimSeconds < 0)
            {
                Bad($"stall {stall.Id} worked time must be a non-negative integer");
            }
            // `typeof stall.open !== 'boolean'` cannot fail: Open is a bool, and a save with another type does not load.
        }
    }
}
