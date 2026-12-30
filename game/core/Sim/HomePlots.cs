using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Economy;

namespace Hearth.Core.Sim;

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
            var reason = purse == null ? "Choose a household" : !owned && purse.Marks < price ? FormattableString.Invariant($"Need {price - purse.Marks} more marks") : null;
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

    public static string? Missing(HouseholdModel model)
    {
        var rooms = Rooms.DeriveRooms(model);
        if (rooms.Count == 0) return "Build a closed room";
        var door = Entrance(model);
        if (door == null) return "Add an outside door";
        var map = Reach.Of(model);
        if (map == null || !map.ReachedAt(door.Inside.X, door.Inside.Z) || !map.ReachedAt(door.Outside.X, door.Outside.Z))
            return "Clear the doorway";
        var fixtures = model.Furniture.Where(p => (p.Story ?? 0) == 0 && rooms.Any(r => Geom.PointInPolygon(p.Position, r.Polygon)) && Reach.Usable(map, p))
            .Select(BuildLife.FixtureOfPiece).ToHashSet();
        if (!fixtures.Contains("bed")) return "Add a reachable bed";
        if (!fixtures.Contains("larder")) return "Add a reachable fridge";
        if (!fixtures.Contains("toilet")) return "Add a reachable toilet";
        return null;
    }
}
