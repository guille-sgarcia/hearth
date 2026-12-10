using System.Collections.Generic;
using System.Text.Json.Serialization;
using Hearth.Core.Sim.Deps.Js;

namespace Hearth.Core.Sim.Deps.Economy;

// TODO(merge): ported by the sim agent from src/economy/types.ts; replace with Hearth.Core.Economy.
// Marks are integers held in doubles, as JavaScript numbers are.

public sealed record BudgetShares : JsonRecord
{
    public double Shelter { get; set; }
    public double Provisions { get; set; }
    public double Leisure { get; set; }

    public double this[string id] => id switch { "shelter" => Shelter, "provisions" => Provisions, _ => Leisure };
}

public sealed record Envelopes : JsonRecord
{
    public double Shelter { get; set; }
    public double Provisions { get; set; }
    public double Leisure { get; set; }

    public double this[string id]
    {
        get => id switch { "shelter" => Shelter, "provisions" => Provisions, _ => Leisure };
        set
        {
            if (id == "shelter") Shelter = value;
            else if (id == "provisions") Provisions = value;
            else Leisure = value;
        }
    }
}

public sealed record CareerStep : JsonRecord
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public double Marks { get; set; }
    public double BlockSimSeconds { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public double? BlocksToPromote { get; set; }
}

public sealed record Career : JsonRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public double ShiftStartSeconds { get; set; }
    public double ShiftEndSeconds { get; set; }
    public List<CareerStep> Steps { get; set; } = new();
}

public sealed record CityPlace : JsonRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>'residence' | 'workplace' | 'shop'.</summary>
    public string Kind { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Radius { get; set; }
}

public sealed record City : JsonRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<CityPlace> Places { get; set; } = new();
}

public sealed record Employment : JsonRecord
{
    public string CharacterId { get; set; } = "";
    public string CareerId { get; set; } = "";
    public string WorkplacePlaceId { get; set; } = "";
    public double StepIndex { get; set; }
    public double BlocksOnStep { get; set; }
    public double BankedSimSeconds { get; set; }
}

public sealed record Household : JsonRecord
{
    public string Id { get; set; } = "";
    public string ResidencePlaceId { get; set; } = "";
    public List<string> MemberIds { get; set; } = new();
    public double Marks { get; set; }
    public double Arrears { get; set; }
    public double WeeklyRentMarks { get; set; }
    public BudgetShares BudgetShares { get; set; } = new();
    public Envelopes Envelopes { get; set; } = new();
    public List<Employment> Employments { get; set; } = new();
}

public sealed record SpendAction : JsonRecord
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public double Cost { get; set; }
    public string Envelope { get; set; } = "";
    public string PlaceKind { get; set; } = "";
    public bool Essential { get; set; }
    public string? ShopPlaceId { get; set; }
    public string? HomePlaceId { get; set; }
    public double? MinWeeklyIncome { get; set; }
    public double? WageHours { get; set; }
}

public sealed record ResidenceLease : JsonRecord
{
    public string PlaceId { get; set; } = "";
    public double WeeklyRentMarks { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? OccupantHouseholdId { get; set; }
}

public sealed record Stall : JsonRecord
{
    public string Id { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public string OwnerHouseholdId { get; set; } = "";
    public string ClerkId { get; set; } = "";
    public string CareerId { get; set; } = "";
    public double StepIndex { get; set; }
    public double Purse { get; set; }
    public bool Open { get; set; }
    public double WorkedSimSeconds { get; set; }
}

/// <summary>Every kind of ledger line in one record; `Kind` says which fields it carries.</summary>
public sealed record LedgerEntry : JsonRecord
{
    public string Kind { get; set; } = "";
    public double At { get; set; }
    public string? HouseholdId { get; set; }
    public string? CharacterId { get; set; }
    public string? ResidencePlaceId { get; set; }
    public string? ActionId { get; set; }
    public string? PlaceId { get; set; }
    public string? StepId { get; set; }
    public string? StallId { get; set; }
    public string? OwnerHouseholdId { get; set; }
    public string? ClerkId { get; set; }
    public string? FromPlaceId { get; set; }
    public string? ToPlaceId { get; set; }
    public double? WeeklyRentMarks { get; set; }
    public double? Marks { get; set; }
    public double? SimSeconds { get; set; }
    public double? Unpaid { get; set; }
    public string? Cause { get; set; }
    public double? Owed { get; set; }
    public double? Purse { get; set; }

    public LedgerEntry Ordered(params string[] keys)
    {
        KeyOrder(keys);
        return this;
    }
}

public sealed record EconomyState : JsonRecord
{
    public double SchemaVersion { get; set; } = 1;
    public double ClockSimSeconds { get; set; }
    public double RentPeriodSimSeconds { get; set; }
    public City City { get; set; } = new();
    public List<Career> Careers { get; set; } = new();
    public List<SpendAction> Actions { get; set; } = new();
    public List<ResidenceLease> Leases { get; set; } = new();
    public List<Stall> Stalls { get; set; } = new();
    public List<Household> Households { get; set; } = new();
    public List<LedgerEntry> Ledger { get; set; } = new();
}

public readonly record struct Presence(string CharacterId, double X, double Z);
