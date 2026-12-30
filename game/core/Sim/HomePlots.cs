using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Economy;

namespace Hearth.Core.Sim;

public sealed record HomeChecklist(bool Room, bool Door, bool Bed, bool Food, bool Toilet, bool Wash,
    double Total, string? Missing);

public sealed record PlotDoor(Spot Inside, Spot Outside);
public sealed record PlotOffer(string Lot, string Name, double Cost, bool Owned, bool Renovation, string? Reason);

/// <summary>The clear ground across from the harbour. Only a purchased plot enters the walk field.</summary>
public static class HomePlots
{
    public const double Price = 12;
    public static readonly Structure[] Sites = { Site("alder-house", "Alder", 42), Site("hazel-house", "Hazel", 58) };
    static Structure Site(string id, string name, double x) =>
        new(id, id, name + " House", "house", x - 6, -24, x + 6, -12, "#efe6d8", "#6b4226", "#2f5c49", "#f4efe6", "#c4a574", x);
    public static Structure? Find(string? id) => id == Sites[0].Id ? Sites[0] : id == Sites[1].Id ? Sites[1] : null;
    internal static readonly Chunk[] Chunks = Sites.Select(site =>
        new Chunk(site.Id, site.Name, "house", new(site.MinX, site.MinZ, site.MaxX, site.MaxZ))).ToArray();
    public static Chunk Chunk(Structure site) => Chunks.First(c => c.Id == site.Id);

    public static bool Owned(World world, string lot, string household) =>
        Find(lot) != null && world.PlotOwners.GetValueOrDefault(lot) == household;

    public static void Release(World world, Household home)
    {
        if (home.MemberIds.Count > 0) return;
        foreach (var id in world.PlotOwners.Where(p => p.Value == home.Id).Select(p => p.Key).ToList())
        {
            world.PlotOwners.Remove(id);
            if (world.Buildings.TryGetValue(id, out var lot)) Cost.Transfer(lot, contents: true);
        }
        if (world.Buildings.TryGetValue(home.HomeChunkId, out var house)) Cost.Transfer(house, contents: true);
    }

    internal static void RetireVacancies(World world, string lot)
    {
        var retired = world.Households.Where(h => h.HomeChunkId == lot && h.MemberIds.Count == 0).Select(h => h.Id).ToHashSet();
        if (retired.Count == 0) return;
        world.Households.RemoveAll(h => retired.Contains(h.Id));
        world.Visits.RemoveAll(v => retired.Contains(v.HostHouseholdId));
        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Where(h => !retired.Contains(h.Id)).ToList(),
            Leases = world.Economy.Leases.Where(l => l.OccupantHouseholdId == null || !retired.Contains(l.OccupantHouseholdId)).ToList(),
        };
    }

    public static List<PlotOffer> Offers(World world, string householdId)
    {
        var purse = world.Economy.Households.FirstOrDefault(h => h.Id == householdId);
        var offers = new List<PlotOffer>();
        foreach (var site in Sites)
        {
            var owned = Owned(world, site.Id, householdId);
            // Moving away can leave an unfurnished shell. Let the next buyer finish it.
            var existing = world.Buildings.GetValueOrDefault(site.Id);
            if (!owned && existing != null && (world.PlotOwners.ContainsKey(site.Id) ||
                world.Households.Any(h => h.HomeChunkId == site.Id && h.MemberIds.Count > 0) || Missing(existing) == null)) continue;
            var price = existing == null ? Price : HomeHousing.PriceOf(world, site.Id);
            var reason = purse == null ? "Choose a household" : !owned && purse.Marks < price ? $"Need {price - purse.Marks} more marks" : null;
            offers.Add(new(site.Id, site.Name, price, owned, existing != null && existing.Walls.Count > 0, reason));
        }
        return offers;
    }

    public static TenureResult Buy(World world, string householdId, string lot)
    {
        var offer = Offers(world, householdId).FirstOrDefault(p => p.Lot == lot);
        if (offer == null || offer.Owned) return TenureResult.Refused("That plot is already taken");
        if (offer.Reason != null) return TenureResult.Refused(offer.Reason);
        var person = world.Agents.FirstOrDefault(a => a.HouseholdId == householdId);
        if (person == null || !Link.SpendPurse(world, person, offer.Cost, lot, "plot")) return TenureResult.Refused("The purse cannot buy this plot");
        RetireVacancies(world, lot);
        world.PlotOwners[lot] = householdId;
        world.Buildings[lot] = BuildLife.ShellFor(world, householdId, lot);
        world.BuildRevision++;
        return TenureResult.Done($"Bought the plot for {offer.Name}. Open Move to build");
    }

    public static PlotDoor? Entrance(HouseholdModel model)
    {
        if (Find(model.AdoptedStructureId) == null) return null;
        var rooms = Rooms.DeriveRooms(model);
        foreach (var opening in model.Openings.Where(o => o.Kind == "door"))
        {
            var wall = model.Walls.FirstOrDefault(w => w.Id == opening.WallId && (w.Story ?? 0) == 0);
            if (wall == null || Geom.PointAlong(wall.A, wall.B, opening.Along + opening.Width / 2) is not { } at) continue;
            var length = Geom.Dist(wall.A, wall.B);
            Vec2 Side(double distance) => new(at.X + distance * (wall.B.Z - wall.A.Z) / length, at.Z - distance * (wall.B.X - wall.A.X) / length);
            foreach (var sign in new[] { 1, -1 })
            {
                var inside = Side(sign * 0.75);
                var outside = Side(sign * -0.85);
                if (!rooms.Any(r => Geom.PointInPolygon(inside, r.Polygon)) || rooms.Any(r => Geom.PointInPolygon(outside, r.Polygon))) continue;
                return new(new(inside.X, inside.Z), new(outside.X, outside.Z));
            }
        }
        return null;
    }

    /// <summary>The same assessment drives the move offer, build shelf and occupied-home exit guard.</summary>
    public static HomeChecklist Check(HouseholdModel model)
    {
        var rooms = Rooms.DeriveRooms(model);
        var door = Entrance(model);
        var map = Reach.Of(model);
        var clear = door != null && map != null && map.ReachedAt(door.Inside.X, door.Inside.Z) && map.ReachedAt(door.Outside.X, door.Outside.Z);
        var fixtures = model.Furniture.Where(p => (p.Story ?? 0) == 0 && rooms.Any(r => Geom.PointInPolygon(p.Position, r.Polygon)) &&
                map != null && Reach.Usable(map, p)).Select(BuildLife.FixtureOfPiece).ToHashSet();
        var bed = fixtures.Contains("bed");
        var food = fixtures.Contains("larder");
        var toilet = fixtures.Contains("toilet");
        var wash = fixtures.Overlaps(new[] { "sink", "tub", "shower" });
        var issue = rooms.Count == 0 ? "Build a closed room" : door == null ? "Add an outside door" : !clear ? "Clear the doorway" :
            !bed ? "Add a reachable bed" : !food ? "Add a reachable fridge" : !toilet ? "Add a reachable toilet" : null;
        var total = Price + Cost.Improvements(model) + model.Furniture.Sum(p => p.Paid ?? 0);
        return new(rooms.Count > 0, clear, bed, food, toilet, wash, total, issue);
    }

    public static string? Missing(HouseholdModel model) => Check(model).Missing;

    public static string? ExitRefusal(World world, HouseholdModel model) =>
        Find(model.AdoptedStructureId) != null && world.Households.Any(h => h.HomeChunkId == model.ResidencePlaceId && h.MemberIds.Count > 0)
            ? Missing(model) : null;
}
