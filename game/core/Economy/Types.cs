using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hearth.Core.Js;

namespace Hearth.Core.Economy;

// types.ts. Marks are integer household currency held in doubles, as JavaScript holds them.
// String unions (EnvelopeId, PlaceKind, MoveCause, refusals) stay strings so saves match.

public sealed record BudgetShares : JsonRecord
{
    public double Shelter { get; set; }
    public double Provisions { get; set; }
    public double Leisure { get; set; }

    public BudgetShares() { }

    public BudgetShares(double shelter, double provisions, double leisure)
    {
        Shelter = shelter;
        Provisions = provisions;
        Leisure = leisure;
    }

    public double Get(string envelope) => envelope switch
    {
        "shelter" => Shelter,
        "provisions" => Provisions,
        "leisure" => Leisure,
        _ => double.NaN,
    };
}

public sealed record Envelopes : JsonRecord
{
    public double Shelter { get; set; }
    public double Provisions { get; set; }
    public double Leisure { get; set; }

    public Envelopes() { }

    public Envelopes(double shelter, double provisions, double leisure)
    {
        Shelter = shelter;
        Provisions = provisions;
        Leisure = leisure;
    }

    /// <summary>`envelopes[id]`.</summary>
    public double Get(string envelope) => envelope switch
    {
        "shelter" => Shelter,
        "provisions" => Provisions,
        "leisure" => Leisure,
        _ => double.NaN,
    };

    /// <summary>`{ ...envelopes, [id]: value }`.</summary>
    public Envelopes With(string envelope, double value) => envelope switch
    {
        "shelter" => this with { Shelter = value },
        "provisions" => this with { Provisions = value },
        "leisure" => this with { Leisure = value },
        _ => throw new ArgumentException($"unknown envelope {envelope}"),
    };
}

public sealed record CareerStep : JsonRecord
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Marks paid each time `blockSimSeconds` accrue at the workplace.</summary>
    public double Marks { get; set; }
    public double BlockSimSeconds { get; set; }
    /// <summary>Completed blocks on this step before the next step. `null` stays here.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public double? BlocksToPromote { get; set; }
}

public sealed record Career : JsonRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Shift window in sim seconds after local midnight. Half-open, same every day.</summary>
    public double ShiftStartSeconds { get; set; }
    public double ShiftEndSeconds { get; set; }
    public List<CareerStep> Steps { get; set; } = new();
}

public sealed record CityPlace : JsonRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>'residence', 'workplace' or 'shop'.</summary>
    public string Kind { get; set; } = "";
    /// <summary>Meters on the single city plane.</summary>
    public double X { get; set; }
    public double Z { get; set; }
    /// <summary>Inside this radius the character is at the place.</summary>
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
    /// <summary>An EnvelopeId.</summary>
    public string Envelope { get; set; } = "";
    /// <summary>A PlaceKind.</summary>
    public string PlaceKind { get; set; } = "";
    /// <summary>Essentials stay available while the household is behind on rent.</summary>
    public bool Essential { get; set; }
    /// <summary>When set, the character must be inside this shop, not just any shop.</summary>
    public string? ShopPlaceId { get; set; }
    /// <summary>When set, the household must live at this residence.</summary>
    public string? HomePlaceId { get; set; }
    /// <summary>Closed unless weekly job income is at least this many marks.</summary>
    public double? MinWeeklyIncome { get; set; }
    /// <summary>When set, the price is this many hours of the city's current hourly wage. `cost` is not used.</summary>
    public double? WageHours { get; set; }
}

public sealed record ResidenceLease : JsonRecord
{
    public string PlaceId { get; set; } = "";
    public double WeeklyRentMarks { get; set; }
    /// <summary>Household living here, or null when the home is empty.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? OccupantHouseholdId { get; set; }
}

/// <summary>
/// A shop owned by one household. The clerk is an NPC. Their wage is paid from
/// `purse` (sales), not from the owner's household. If a payroll cannot be met,
/// the stall closes and stops selling.
/// </summary>
public sealed record Stall : JsonRecord
{
    public string Id { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public string OwnerHouseholdId { get; set; } = "";
    public string ClerkId { get; set; } = "";
    public string CareerId { get; set; } = "";
    public double StepIndex { get; set; }
    /// <summary>Takings not yet paid out. This is not the owner's household purse.</summary>
    public double Purse { get; set; }
    public bool Open { get; set; }
    /// <summary>Shift seconds the clerk has stood the stall since the last payroll.</summary>
    public double WorkedSimSeconds { get; set; }
}

/// <summary>One line of the ledger. `Kind` is the discriminant, written first.</summary>
[JsonConverter(typeof(LedgerEntryConverter))]
public abstract record LedgerEntry : JsonRecord
{
    public abstract string Kind { get; }
}

public sealed record WageEntry : LedgerEntry
{
    public override string Kind => "wage";
    public double At { get; set; }
    public string HouseholdId { get; set; } = "";
    public string CharacterId { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public string StepId { get; set; } = "";
    public double Marks { get; set; }
    public double SimSeconds { get; set; }
}

public sealed record RentEntry : LedgerEntry
{
    public override string Kind => "rent";
    public double At { get; set; }
    public string HouseholdId { get; set; } = "";
    public string ResidencePlaceId { get; set; } = "";
    /// <summary>Marks actually taken from the household.</summary>
    public double Marks { get; set; }
    public double Unpaid { get; set; }
}

public sealed record SpendEntry : LedgerEntry
{
    public override string Kind => "spend";
    public double At { get; set; }
    public string HouseholdId { get; set; } = "";
    public string CharacterId { get; set; } = "";
    public string ActionId { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public double Marks { get; set; }
}

public sealed record MoveEntry : LedgerEntry
{
    public override string Kind => "move";
    public double At { get; set; }
    public string HouseholdId { get; set; } = "";
    public string FromPlaceId { get; set; } = "";
    public string ToPlaceId { get; set; } = "";
    /// <summary>Rent of the home they moved into.</summary>
    public double WeeklyRentMarks { get; set; }
    /// <summary>Marks paid to move. A forced move costs nothing.</summary>
    public double Marks { get; set; }
    /// <summary>A MoveCause: 'arrears', 'job' or 'choice'.</summary>
    public string Cause { get; set; } = "";
}

public sealed record PayrollEntry : LedgerEntry
{
    public override string Kind => "payroll";
    public double At { get; set; }
    public string StallId { get; set; } = "";
    public string OwnerHouseholdId { get; set; } = "";
    public string ClerkId { get; set; } = "";
    public string HouseholdId { get; set; } = "";
    public string PlaceId { get; set; } = "";
    public double Marks { get; set; }
}

public sealed record CloseEntry : LedgerEntry
{
    public override string Kind => "close";
    public double At { get; set; }
    public string StallId { get; set; } = "";
    /// <summary>Wage the stall owed and could not pay.</summary>
    public double Owed { get; set; }
    /// <summary>Takings on hand when payroll failed. They went to the clerk as part pay.</summary>
    public double Purse { get; set; }
    /// <summary>Wage the clerk worked for and was not paid. Older saves lack it.</summary>
    public double? Unpaid { get; set; }
}

public sealed record ReopenEntry : LedgerEntry
{
    public override string Kind => "reopen";
    public double At { get; set; }
    public string StallId { get; set; } = "";
    /// <summary>The owner household that staked the purse.</summary>
    public string HouseholdId { get; set; } = "";
    /// <summary>Marks moved from the owner's purse into the stall's.</summary>
    public double Marks { get; set; }
}

public sealed record EconomyState : JsonRecord
{
    public double SchemaVersion { get; set; } = Types.ECONOMY_SCHEMA_VERSION;
    /// <summary>Absolute sim seconds from an arbitrary epoch.</summary>
    public double ClockSimSeconds { get; set; }
    /// <summary>Rent comes due each time the clock reaches a multiple of this period.</summary>
    public double RentPeriodSimSeconds { get; set; }
    public City City { get; set; } = new();
    public List<Career> Careers { get; set; } = new();
    public List<SpendAction> Actions { get; set; } = new();
    /// <summary>Every residence in the city. Rent and who lives there.</summary>
    public List<ResidenceLease> Leases { get; set; } = new();
    /// <summary>Player-owned shops. Empty when this city has none.</summary>
    public List<Stall> Stalls { get; set; } = new();
    public List<Household> Households { get; set; } = new();
    public List<LedgerEntry> Ledger { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LedgerTotals? Archived { get; set; }
}

public sealed record Presence(string CharacterId, double X, double Z);

public readonly record struct Point(double X, double Z);

/// <summary>`{ accepted: true, state } | { accepted: false, reason, state }`; Reason is a MoveRefusal.</summary>
public sealed record MoveResult(bool Accepted, string? Reason, EconomyState State);

/// <summary>`{ accepted: true, state } | { accepted: false, reason, state }`; Reason is a SpendRefusal.</summary>
public sealed record SpendResult(bool Accepted, string? Reason, EconomyState State);

public static class Types
{
    public const double ECONOMY_SCHEMA_VERSION = 1;
}

/// <summary>Reads a ledger line by its `kind`; writes it as its own type.</summary>
public sealed class LedgerEntryConverter : JsonConverter<LedgerEntry>
{
    private static Type TypeOf(string? kind) => kind switch
    {
        "wage" => typeof(WageEntry),
        "rent" => typeof(RentEntry),
        "spend" => typeof(SpendEntry),
        "move" => typeof(MoveEntry),
        "payroll" => typeof(PayrollEntry),
        "close" => typeof(CloseEntry),
        "reopen" => typeof(ReopenEntry),
        _ => throw new JsonException($"Unknown ledger kind {kind}"),
    };

    public override LedgerEntry? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var kind = document.RootElement.TryGetProperty("kind", out var value) ? value.GetString() : null;
        return (LedgerEntry?)document.RootElement.Deserialize(TypeOf(kind), options);
    }

    public override void Write(Utf8JsonWriter writer, LedgerEntry value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, value.GetType(), options);
}

/// <summary>Saves of the economy part: `JSON.stringify(state)` and back.</summary>
public static class EconomyJson
{
    public static string Serialize(EconomyState state) => JsJson.Stringify(state);

    public static EconomyState Deserialize(string raw) => JsJson.Parse<EconomyState>(raw);
}
