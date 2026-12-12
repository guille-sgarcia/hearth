using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Economy;

// catalog.ts
public static class Catalog
{
    public static BudgetShares DEFAULT_BUDGET_SHARES => new(50, 30, 20);

    /// <summary>A nonessential purchase closes when rent is more than this percent of job income.</summary>
    public const double RENT_LOAD_LIMIT_PERCENT = 60;

    /// <summary>Paid from the household purse when they choose a new home. Forced moves are free.</summary>
    public const double MOVE_COST_MARKS = 24;

    public const double CINDER_LANE_RENT = 180;
    public const double BRIAR_RENT = 40;
    public const double ORCHARD_RENT = 400;
    public const double HIGH_GABLE_RENT = 900;
    /// <summary>Above one harbor wage, so a missed Cinder Lane bill still moves to the Briar room.</summary>
    public const double MILL_LOFT_RENT = 350;

    private static CityPlace Place(string id, string name, string kind, double x, double z, double radius) =>
        new() { Id = id, Name = name, Kind = kind, X = x, Z = z, Radius = radius };

    /// <summary>
    /// One district of the continuous city. Homes, jobs, and shops share this plane.
    /// Going to work or moving house is travel, not a lot load.
    /// </summary>
    public static readonly City CINDER_REACH = new()
    {
        Id = "cinder-reach",
        Name = "Cinder Reach",
        Places = new List<CityPlace>
        {
            Place("wharf-cot", "Wharf cot", "residence", 240, -120, 10),
            Place("briar-room", "Briar room", "residence", -200, -140, 12),
            Place("cinder-lane-house", "Ellison house on Cinder Lane", "residence", 0, 0, 16),
            Place("orchard-house", "Orchard house", "residence", 120, -180, 14),
            Place("high-gable", "High Gable", "residence", 400, -220, 12),
            Place("harbor-desk", "Harbor desk", "workplace", 240, 60, 8),
            Place("press-room", "Press room", "workplace", -180, 90, 6),
            Place("kiln-market", "Kiln market", "shop", 48, -36, 10),
            Place("harbor-stall", "Harbor stall", "shop", 320, 60, 8),
            Place("ellison-stall", "Ellison stall", "shop", -320, 40, 8),
            Place("bakery-oven", "Bakery oven", "workplace", 61.6, 5.85, 3),
            Place("ferry-landing", "Ferry landing", "workplace", 70, 5.85, 3),
            Place("dye-vats", "Dye vats", "workplace", 78.4, 5.85, 3),
            Place("orchard-rows", "Orchard rows", "workplace", 86.8, 5.85, 3),
            Place("kiln-yard", "Kiln yard", "workplace", 95.2, 5.85, 3),
            Place("mill-loft", "Mill loft", "residence", 0, 440, 10),
            Place("ferry-shed", "Ferry shed", "workplace", -160, 440, 8),
            Place("dye-works", "Dye works", "workplace", 0, 600, 8),
            Place("oven-counter", "Oven counter", "shop", 160, 520, 8),
            Place("ferry-kiosk", "Ferry kiosk", "shop", -160, 520, 8),
            Place("dye-stall", "Dye stall", "shop", 80, 600, 8),
        },
    };

    private static ResidenceLease Lease(string placeId, double rent) =>
        new() { PlaceId = placeId, WeeklyRentMarks = rent, OccupantHouseholdId = null };

    public static readonly List<ResidenceLease> DEFAULT_LEASES = new()
    {
        Lease("wharf-cot", 0),
        Lease("briar-room", BRIAR_RENT),
        Lease("cinder-lane-house", CINDER_LANE_RENT),
        Lease("orchard-house", ORCHARD_RENT),
        Lease("high-gable", HIGH_GABLE_RENT),
        Lease("mill-loft", MILL_LOFT_RENT),
    };

    /// <summary>Occupants follow the households unless the caller passes an explicit lease table.</summary>
    public static List<ResidenceLease> LeasesFor(IReadOnlyList<Household> households, IReadOnlyList<ResidenceLease>? leases = null)
    {
        var next = JsJson.Clone((leases ?? DEFAULT_LEASES).ToList());
        if (leases != null) return next;
        foreach (var lease in next) lease.OccupantHouseholdId = null;
        foreach (var household in households)
        {
            var lease = next.FirstOrDefault((item) => item.PlaceId == household.ResidencePlaceId);
            if (lease != null) lease.OccupantHouseholdId = household.Id;
        }
        return next;
    }

    private static CareerStep Step(string id, string title, double marks, double? blocksToPromote) =>
        new() { Id = id, Title = title, Marks = marks, BlockSimSeconds = Time.HOUR_SIM_SECONDS, BlocksToPromote = blocksToPromote };

    private static Career Career(string id, string name, double startHour, double endHour, params CareerStep[] steps) =>
        new()
        {
            Id = id,
            Name = name,
            ShiftStartSeconds = startHour * Time.HOUR_SIM_SECONDS,
            ShiftEndSeconds = endHour * Time.HOUR_SIM_SECONDS,
            Steps = steps.ToList(),
        };

    public static readonly List<Career> CAREERS = new()
    {
        Career("harbor-clerk", "Harbor clerk", 8, 16,
            // Ten shifts. A seven-day week of shifts is 56 hours, so a week does not promote.
            Step("slip-runner", "Slip runner", 6, 80),
            Step("desk-clerk", "Desk clerk", 9, 80),
            Step("tide-officer", "Tide officer", 13, null)),
        Career("print-shop", "Print shop", 8, 16,
            Step("apprentice", "Apprentice", 4, 400),
            Step("compositor", "Compositor", 7, null)),
        Career("stall-keeper", "Stall keeper", 8, 16,
            Step("keeper", "Keeper", 3, null)),
        Career("bakery", "Bakery", 5, 13,
            Step("oven-hand", "Oven hand", 5, 20),
            Step("loaf-baker", "Loaf baker", 8, 24),
            Step("master-baker", "Master baker", 12, null)),
        Career("ferry", "Ferry", 9, 17,
            Step("pole-hand", "Pole hand", 4, 40),
            Step("coxswain", "Coxswain", 7, 48),
            Step("ferry-pilot", "Ferry pilot", 11, null)),
        Career("dye-works", "Dye works", 10, 18,
            Step("vat-hand", "Vat hand", 5, 32),
            Step("colorist", "Colorist", 9, 40),
            Step("master-dyer", "Master dyer", 14, null)),
        Career("orchard", "Orchard", 8, 16,
            Step("picker", "Picker", 4, null)),
        Career("kiln-tender", "Kiln market", 8, 16,
            Step("kiln-hand", "Kiln hand", 6, null)),
        Career("clinic", "Lane clinic", 9, 17,
            Step("visitor", "Visitor", 7, null)),
        Career("reading-room", "Reading room", 10, 16,
            Step("reader", "Reader", 5, null)),
    };

    private static SpendAction Action(
        string id,
        string label,
        double cost,
        string envelope,
        string placeKind,
        bool essential,
        string? shopPlaceId = null,
        string? homePlaceId = null,
        double? minWeeklyIncome = null,
        double? wageHours = null) =>
        new()
        {
            Id = id,
            Label = label,
            Cost = cost,
            Envelope = envelope,
            PlaceKind = placeKind,
            Essential = essential,
            ShopPlaceId = shopPlaceId,
            HomePlaceId = homePlaceId,
            MinWeeklyIncome = minWeeklyIncome,
            WageHours = wageHours,
        };

    public static readonly List<SpendAction> SPEND_ACTIONS = new()
    {
        Action("buy-bread", "Buy a loaf", 8, "provisions", "shop", true),
        Action("stock-staples", "Stock staples", 30, "provisions", "shop", true),
        Action("fill-the-pantry", "Fill the pantry", 100, "provisions", "shop", true),
        Action("ride-the-loop", "Ride the loop", 70, "leisure", "shop", false),
        Action("lay-a-table", "Lay a table for guests", 500, "leisure", "residence", false),
        Action("wharf-tea", "Buy wharf tea", 1, "leisure", "shop", false, shopPlaceId: "harbor-stall", wageHours: 1),
        Action("tide-glass", "Buy a tide glass", 1, "leisure", "shop", false, shopPlaceId: "harbor-stall", minWeeklyIncome: 500, wageHours: 1),
        Action("lane-mat", "Buy a lane mat", 4, "leisure", "residence", false, homePlaceId: "cinder-lane-house"),
        Action("orchard-lamp", "Buy an orchard lamp", 4, "leisure", "residence", false, homePlaceId: "orchard-house"),
        // Listed cost is unused. The quote is one hour of the city wage.
        Action("stall-broth", "Buy stall broth", 1, "provisions", "shop", true, shopPlaceId: "ellison-stall", wageHours: 1),
        Action("morning-loaf", "Buy a morning loaf", 12, "provisions", "shop", true, shopPlaceId: "oven-counter"),
        Action("seed-cake", "Buy a seed cake", 28, "provisions", "shop", true, shopPlaceId: "oven-counter"),
        Action("oven-tart", "Buy an oven tart", 1, "provisions", "shop", true, shopPlaceId: "oven-counter", wageHours: 2),
        Action("ferry-pass", "Buy a ferry pass", 1, "leisure", "shop", true, shopPlaceId: "ferry-kiosk", wageHours: 1),
        Action("vat-skein", "Buy a dyed skein", 16, "provisions", "shop", true, shopPlaceId: "dye-stall"),
    };

    public const double ELLISON_STARTING_MARKS = 40;
    public const double ELLISON_WEEKLY_RENT = CINDER_LANE_RENT;

    /// <summary>The Ellisons own this stall and pay Bram Keel from its takings.</summary>
    public static readonly List<Stall> DEFAULT_STALLS = new()
    {
        new Stall
        {
            Id = "ellison-stall",
            PlaceId = "ellison-stall",
            OwnerHouseholdId = "ellison",
            ClerkId = "bram-keel",
            CareerId = "stall-keeper",
            StepIndex = 0,
            Purse = 0,
            Open = true,
            WorkedSimSeconds = 0,
        },
    };

    /// <summary>Drop a stall whose owner or clerk is not in this set of households.</summary>
    public static List<Stall> StallsFor(IReadOnlyList<Household> households, IReadOnlyList<Stall>? stalls = null)
    {
        var next = JsJson.Clone((stalls ?? DEFAULT_STALLS).ToList());
        if (stalls != null) return next;
        var owners = new HashSet<string>(households.Select((household) => household.Id));
        var members = new HashSet<string>(households.SelectMany((household) => household.MemberIds));
        return next.Where((stall) => owners.Contains(stall.OwnerHouseholdId) && members.Contains(stall.ClerkId)).ToList();
    }

    /// <summary>Bram keeps the Ellison stall. The cot is free, so the job does not change their rent.</summary>
    public static Household KeelHousehold() =>
        Money.BuildHousehold(new HouseholdDraft
        {
            Id = "keel",
            ResidencePlaceId = "wharf-cot",
            MemberIds = new List<string> { "bram-keel" },
            Marks = 0,
            WeeklyRentMarks = 0,
            BudgetShares = DEFAULT_BUDGET_SHARES,
            Employments = new List<Employment>(),
        });

    public static Household EllisonHousehold() =>
        Money.BuildHousehold(new HouseholdDraft
        {
            Id = "ellison",
            ResidencePlaceId = "cinder-lane-house",
            MemberIds = new List<string> { "mira-ellison", "jonah-ellison" },
            Marks = ELLISON_STARTING_MARKS,
            WeeklyRentMarks = ELLISON_WEEKLY_RENT,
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
                new()
                {
                    CharacterId = "jonah-ellison",
                    CareerId = "print-shop",
                    WorkplacePlaceId = "press-room",
                    StepIndex = 0,
                    BlocksOnStep = 0,
                    BankedSimSeconds = 0,
                },
            },
        });
}
