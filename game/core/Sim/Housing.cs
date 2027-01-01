using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using EconHousehold = Hearth.Core.Economy.Household;

namespace Hearth.Core.Sim;

/// <summary>`{ ok: true, detail } | { ok: false, reason }`.</summary>
public sealed record TenureResult(bool Ok, string? Detail, string? Reason)
{
    public static TenureResult Done(string detail) => new(true, detail, null);
    public static TenureResult Refused(string reason) => new(false, null, reason);
}

/// <summary>housing.ts: rent or own the house a household already lives in.</summary>
public static partial class HomeHousing
{
    /// <summary>How often the neighbourhood clock bills a rented home.</summary>
    public const double HOME_RENT_PERIOD = Hearth.Core.Economy.Time.DAY_SIM_SECONDS;

    public static double HouseSpan(string homeChunkId)
    {
        var structure = Layout.StructureById(homeChunkId);
        if (structure?.Kind != "house") return 0;
        var width = structure.MaxX - structure.MinX;
        var depth = structure.MaxZ - structure.MinZ;
        return JsMath.Round(width * depth);
    }

    public static double RentMarks(string homeChunkId)
    {
        var span = HouseSpan(homeChunkId);
        if (span <= 0) return 1;
        return Math.Max(1, JsMath.Round(span / 12));
    }

    public static double PurchaseMarks(string homeChunkId) => RentMarks(homeChunkId) * 4;

    static double Market(World world, string lot)
    {
        var land = HomePlots.Find(lot) != null ? HomePlots.Price :
            HomePurse.Costs(world) ? RentMarks(lot) * HomePurse.PRICE_DAYS : PurchaseMarks(lot);
        return land + (world.Buildings.TryGetValue(lot, out var shell) ? Building.Cost.Improvements(shell) : 0);
    }

    /// <summary>The incumbent tenant has already paid for their own additions.</summary>
    public static double PriceOf(World world, string homeChunkId)
    {
        var credit = world.Buildings.TryGetValue(homeChunkId, out var shell) &&
            world.Households.Any(h => h.HomeChunkId == homeChunkId && h.Tenure == "rent" && h.MemberIds.Count > 0)
                ? Building.Cost.Investment(shell) : 0;
        return Market(world, homeChunkId) - credit;
    }

    public static double SaleOf(World world, string homeChunkId)
    {
        // Old saves did not charge for the original lane home. New work and land still have value.
        var worth = HomePurse.Costs(world) || HomePlots.Find(homeChunkId) != null ? Market(world, homeChunkId) :
            world.Buildings.TryGetValue(homeChunkId, out var shell) ? Building.Cost.Improvements(shell) : 0;
        return Math.Floor(worth * .75);
    }

    public static string RentPeriodLabel(double periodSeconds)
    {
        if (periodSeconds == Hearth.Core.Economy.Time.DAY_SIM_SECONDS) return "a day";
        if (periodSeconds == Hearth.Core.Economy.Time.WEEK_SIM_SECONDS) return "a week";
        return "each bill";
    }

    public static string RentNote(World world, string householdId)
    {
        var home = world.Households.FirstOrDefault((item) => item.Id == householdId);
        if (home == null || home.Tenure != "rent") return "";
        var shared = world.Economy?.Households.FirstOrDefault((item) => item.Id == householdId);
        if (shared == null || shared.WeeklyRentMarks <= 0 || shared.Arrears <= 0) return "";
        var player = world.Agents.FirstOrDefault((agent) => agent.Role == "player" && agent.HouseholdId == householdId);
        if (player == null || Layout.InsideClosedHouse(player.X, player.Z)?.Id != home.HomeChunkId) return "";
        return $"Rent unpaid · {JsNumber.Format(shared.Arrears)}";
    }

    static void MirrorPurses(World world)
    {
        foreach (var home in world.Economy.Households)
        {
            foreach (var agent in world.Agents)
            {
                if (agent.HouseholdId == home.Id) agent.Money = home.Marks;
            }
        }
    }

    public static TenureResult SetTenure(World world, string householdId, string tenure)
    {
        var home = world.Households.FirstOrDefault((item) => item.Id == householdId);
        var economyHome = world.Economy?.Households.FirstOrDefault((item) => item.Id == householdId);
        if (home == null || economyHome == null) return TenureResult.Refused("No such household");
        var rent = RentMarks(home.HomeChunkId);
        var already = home.Tenure == tenure && (tenure == "own" ? economyHome.WeeklyRentMarks == 0 : economyHome.WeeklyRentMarks == rent);
        if (already) return TenureResult.Done(tenure == "own" ? $"{home.Name} is owned" : $"{home.Name} is rented");

        var next = economyHome;
        if (tenure == "own")
        {
            var cost = PriceOf(world, home.HomeChunkId);
            if (next.Marks < cost) return TenureResult.Refused($"The purse cannot buy {home.Name}");
            next = Money.DrawMarks(next, cost).Household with { WeeklyRentMarks = 0 };
        }
        else
        {
            var back = home.Tenure == "own" ? SaleOf(world, home.HomeChunkId) : 0;
            if (home.Tenure == "own" && world.Buildings.TryGetValue(home.HomeChunkId, out var sold))
                Building.Cost.Transfer(sold);
            next = next with { WeeklyRentMarks = rent };
            if (back > 0) next = next with { Marks = next.Marks + back, Envelopes = Money.AddEnvelopes(next.Envelopes, Money.Allocate(back, next.BudgetShares)) };
        }
        world.Economy = world.Economy! with
        {
            Leases = world.Economy.Leases.Select((lease) => lease.PlaceId == next.ResidencePlaceId ? lease with { WeeklyRentMarks = next.WeeklyRentMarks } : lease).ToList(),
            Households = world.Economy.Households.Select((item) => item.Id == next.Id ? next : item).ToList(),
        };
        home.Tenure = tenure;
        MirrorPurses(world);
        return TenureResult.Done(tenure == "own" ? $"Bought {home.Name}" : $"{home.Name} is rented");
    }

    /// <summary>housing.ts switchHousehold: play another household in the same city.</summary>
    public static TenureResult SwitchHousehold(World world, string householdId)
    {
        var home = world.Households.FirstOrDefault((item) => item.Id == householdId);
        if (home == null) return TenureResult.Refused("No such household");
        var next = world.Agents.Where((agent) => home.MemberIds.Contains(agent.Id)).OrderBy((agent) => Grown.Is(agent) ? 0 : 1).FirstOrDefault();
        if (next == null) return TenureResult.Refused($"{home.Name} is empty");
        if (next.Role != "player")
        {
            foreach (var agent in world.Agents)
            {
                if (agent.Role == "player") agent.Role = "resident";
            }
            next.Role = "player";
            Actions.CancelAction(world, next);
            next.Queue = null;
        }
        Streams.ApplyStream(world);
        return TenureResult.Done($"Playing {home.Name}");
    }

    public static void EnsureTenure(World world)
    {
        foreach (var home in world.Households)
        {
            if (home.Tenure == "rent" || home.Tenure == "own") continue;
            var shared = world.Economy?.Households.FirstOrDefault((item) => item.Id == home.Id);
            home.Tenure = shared != null && shared.WeeklyRentMarks == 0 ? "own" : "rent";
        }
    }
}

public sealed record HostDoor(string HouseholdId, string Name, double X, double Z);

/// <summary>households.ts: visits between households.</summary>
public static class Households
{
    public const double WELCOME_AFFINITY = 8;
    public const double VISIT_MINUTES = 180;

    public static Household? HouseholdById(World world, string id) => world.Households.FirstOrDefault((home) => home.Id == id);

    public static Household? HouseholdOf(World world, string agentId)
    {
        var agent = world.Agents.FirstOrDefault((person) => person.Id == agentId);
        return world.Households.FirstOrDefault((home) => home.Id == agent?.HouseholdId || home.MemberIds.Contains(agentId));
    }

    public static bool IsGuest(World world, string guestId, string hostHouseholdId)
    {
        foreach (var visit in world.Visits) if (visit.GuestId == guestId && visit.HostHouseholdId == hostHouseholdId) return true;
        return false;
    }

    public static bool MayEnter(World world, Agent agent, SimObject obj)
    {
        // (What is in the club is for its visitors: Club.Offer proposes it, and nothing else does.)
        if (Club.Is(obj)) return false;
        if (!obj.ChunkId.EndsWith("-house", StringComparison.Ordinal)) return true;
        if (obj.ChunkId == agent.HomeChunkId) return true;
        var host = world.Households.FirstOrDefault((home) => home.HomeChunkId == obj.ChunkId);
        return host != null && IsGuest(world, agent.Id, host.Id);
    }

    public static Spot? DoorStep(string chunkId)
    {
        if (Hearth.Core.Building.Occupy.WalkField().Entries.TryGetValue(chunkId, out var entry)) return entry.Outside;
        var house = Layout.StructureById(chunkId);
        if (house == null || house.DoorX == null) return null;
        var northOfLane = house.MinZ > 0;
        return new Spot(house.DoorX.Value, northOfLane ? house.MinZ - 1.15 : house.MaxZ + 1.15);
    }

    public static bool Welcome(World world, Agent guest, string hostHouseholdId)
    {
        var home = HouseholdById(world, hostHouseholdId);
        if (home == null || home.MemberIds.Contains(guest.Id)) return false;
        if (Happenings.Expected(world, guest, home.HomeChunkId)) return true;
        double best = 0;
        foreach (var id in home.MemberIds) best = Math.Max(best, Relationships.AffinityBetween(world, guest.Id, id));
        return best >= WELCOME_AFFINITY;
    }

    public static bool ArriveGuest(World world, Agent guest, string hostHouseholdId)
    {
        if (!Welcome(world, guest, hostHouseholdId)) return false;
        var home = HouseholdById(world, hostHouseholdId);
        world.Visits = world.Visits.FindAll((visit) => visit.GuestId != guest.Id);
        world.Visits.Add(new Visit { GuestId = guest.Id, HostHouseholdId = hostHouseholdId, Since = NowMinutes(world) });
        guest.Memory.Add(new Memory { Minute = world.Clock.Minute, Day = world.Clock.Day, Text = $"Visiting {home?.Name ?? "a household"}" });
        if (guest.Memory.Count > 10) Family.Forget(guest);
        return true;
    }

    public static void LeaveGuest(World world, string guestId)
    {
        world.Visits = world.Visits.FindAll((visit) => visit.GuestId != guestId);
    }

    static double NowMinutes(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    public static bool VisitingHours(double minute) => Time.PhaseOf(minute) != "night";

    public static void EndVisits(World world)
    {
        if (world.Visits.Count == 0) return;
        var now = NowMinutes(world);
        var late = !VisitingHours(world.Clock.Minute);
        var kept = new List<Visit>();
        foreach (var visit in world.Visits)
        {
            if (visit.Since == null || !double.IsFinite(visit.Since.Value)) visit.Since = now;
            if (!late && now - visit.Since.Value < VISIT_MINUTES)
            {
                kept.Add(visit);
                continue;
            }
            var guest = world.Agents.FirstOrDefault((agent) => agent.Id == visit.GuestId);
            if (guest?.Role == "player") Actions.Notify(world, $"Time to head home from {HouseholdById(world, visit.HostHouseholdId)?.Name ?? "the visit"}");
        }
        if (kept.Count != world.Visits.Count) world.Visits = kept;
    }

    public static HostDoor? NearestHostDoor(World world, Agent agent, double reach = 1.8)
    {
        HostDoor? best = null;
        var bestDistance = reach;
        foreach (var home in world.Households)
        {
            if (home.Id == agent.HouseholdId || IsGuest(world, agent.Id, home.Id)) continue;
            var step = DoorStep(home.HomeChunkId);
            if (step == null) continue;
            var distance = JsMath.Hypot(step.Value.X - agent.X, step.Value.Z - agent.Z);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = new HostDoor(home.Id, home.Name, step.Value.X, step.Value.Z);
            }
        }
        return best;
    }

    /// <summary>households.ts switchHousehold. Returns the person now controlled.</summary>
    public static Agent? SwitchHousehold(World world, string householdId)
    {
        var home = HouseholdById(world, householdId);
        if (home == null) return null;
        var next = home.MemberIds.Select((id) => world.Agents.FirstOrDefault((agent) => agent.Id == id)).Where((agent) => agent != null).OrderBy((agent) => Grown.Is(agent!) ? 0 : 1).FirstOrDefault();
        if (next == null) return null;
        var current = world.Agents.FirstOrDefault((agent) => agent.Role == "player");
        if (current != null && current.Id != next.Id)
        {
            current.Role = "resident";
            if (current.Action?.Type == "go" && current.Action.Next!.Type == "idle") current.Action = null;
        }
        if (next.Action?.Type == "go") Actions.CancelAction(world, next);
        next.Role = "player";
        world.Control ??= new Control();
        world.Control.WishX = 0;
        world.Control.WishZ = 0;
        return next;
    }
}
