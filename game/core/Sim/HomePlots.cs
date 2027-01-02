using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Economy;

namespace Hearth.Core.Sim;

public sealed record HomeChecklist(bool Room, bool Door, bool Bed, bool Food, bool Toilet, bool Wash,
    double Total, string? Missing, int Beds, int Residents, bool Dining)
{
    public string BedLabel => $"{Beds} {(Beds == 1 ? "bed" : "beds")} for {Residents}";
    public bool Ready => Missing == null;
    public string NextStep => Missing ?? "Move in from Homes";
}

public sealed record PlotDoor(Spot Inside, Spot Outside);
public sealed record PlotOffer(string Lot, string Name, double Cost, bool Owned, bool Renovation, string? Reason)
{
    public double StarterTotal => Cost + StarterHome.Price;
    public bool Ready { get; init; }
    public double SellFor { get; init; }
    public string NextStep => Ready ? "Move in" : Owned ? "Build" : Renovation ? "Buy to renovate" :
        FormattableString.Invariant($"Plot {Cost} + cottage {StarterHome.Price} · {StarterTotal} marks");
}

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
                world.Households.Any(h => h.HomeChunkId == site.Id && h.MemberIds.Count > 0) || Crime.Unfound(world, site.Id) || Missing(existing) == null)) continue;
            var price = existing == null ? Price : HomeHousing.PriceOf(world, site.Id);
            var reason = purse == null ? "Choose a household" : !owned && purse.Marks < price ? FormattableString.Invariant($"Need {price - purse.Marks} more marks") : null;
            offers.Add(new(site.Id, site.Name, price, owned, existing != null && existing.Walls.Count > 0, reason)
            {
                Ready = owned && existing != null && Missing(existing) == null,
                SellFor = owned && existing != null ? PlotSale(world, site.Id, existing) : 0,
            });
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
        return TenureResult.Done($"Bought the plot for {offer.Name}. Press Build now to build on it");
    }

    static double PlotSale(World world, string lot, HouseholdModel shell) =>
        HomeHousing.SaleOf(world, lot) + Math.Floor(.75 * shell.Furniture.Sum(p => p.Paid ?? 0));

    public static TenureResult Sell(World world, string householdId, string lot)
    {
        if (!Owned(world, lot, householdId) || !world.Buildings.TryGetValue(lot, out var shell) ||
            world.Households.Any(h => h.HomeChunkId == lot && h.MemberIds.Count > 0) || Crime.Unfound(world, lot))
            return TenureResult.Refused("Choose an unoccupied plot you own");
        var purse = world.Economy.Households.FirstOrDefault(h => h.Id == householdId);
        if (purse == null) return TenureResult.Refused("Choose a household");
        var sale = PlotSale(world, lot, shell);
        var credited = Money.CreditMarks(purse, sale);
        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Select(h => h.Id == householdId ? credited : h).ToList(),
        };
        foreach (var a in world.Agents.Where(a => a.HouseholdId == householdId)) a.Money = credited.Marks;
        Cost.Transfer(shell, contents: true);
        world.PlotOwners.Remove(lot);
        world.BuildRevision++;
        return TenureResult.Done(FormattableString.Invariant($"Sold the plot and its contents for {sale} marks"));
    }

    public static PlotDoor? Entrance(HouseholdModel model) =>
        Find(model.AdoptedStructureId) == null ? null : OutsideDoor(model);

    static PlotDoor? OutsideDoor(HouseholdModel model)
    {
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
    public static HomeChecklist Check(HouseholdModel model, int residents = 1) => Check(model, Inspect(model), residents);

    internal static HomeChecklist Check(HouseholdModel model, Access access, int residents = 1)
    {
        var rooms = Rooms.DeriveRooms(model);
        var door = OutsideDoor(model);
        var map = Reach.Of(model);
        var clear = door != null && map != null && map.ReachedAt(door.Inside.X, door.Inside.Z) && map.ReachedAt(door.Outside.X, door.Outside.Z);
        clear &= door != null && access.CanStand(door.Inside.X, door.Inside.Z, 0);
        var fixtures = model.Furniture.Where(p => (p.Story ?? 0) == 0 && rooms.Any(r => Geom.PointInPolygon(p.Position, r.Polygon)) &&
                map != null && Reach.Usable(map, p) && access.Usable.Contains(p.Id)).Select(BuildLife.FixtureOfPiece).ToList();
        var beds = fixtures.Count(f => f == "bed");
        var bed = beds > 0;
        var food = fixtures.Contains("larder");
        var toilet = fixtures.Contains("toilet");
        var wash = fixtures.Any(f => f is "sink" or "tub" or "shower");
        var issue = rooms.Count == 0 ? "Build a closed room" : door == null ? "Add an outside door" : !clear ? "Clear the doorway" :
            !bed ? "Add a reachable bed" : !food ? "Add a reachable fridge" : !toilet ? "Add a reachable toilet" : null;
        var total = Price + Cost.Improvements(model) + model.Furniture.Sum(p => p.Paid ?? 0);
        return new(rooms.Count > 0, clear, bed, food, toilet, wash, total, issue, beds, residents, fixtures.Contains("table"));
    }

    public static string? Missing(HouseholdModel model) => Check(model).Missing;

    // The first two strides inside the door have to leave room for a turn.
    // A long bed or a partition straight across this approach can make the
    // cell path turn more sharply than a walking body can.
    internal static IEnumerable<Vec2> Approach(HouseholdModel model)
    {
        var door = Entrance(model);
        if (door == null && Layout.StructureById(model.ResidencePlaceId) is { DoorX: double x } site)
        {
            var z = site.MinZ > 0 ? site.MinZ : site.MaxZ;
            var sign = site.MinZ > 0 ? 1 : -1;
            door = new(new Spot(x, z + .75 * sign), new Spot(x, z - .85 * sign));
        }
        if (door == null) yield break;
        for (int i = 0; i <= 5; ++i)
            yield return new Vec2(door.Inside.X + (door.Inside.X - door.Outside.X) * i / 5,
                door.Inside.Z + (door.Inside.Z - door.Outside.Z) * i / 5);
    }

    internal sealed record Access(IReach? Routes, HashSet<string> Usable, bool EntryClear)
    {
        internal bool CanStand(double x, double z, double story) => Routes?.Has(x, z, story) ?? true;
    }

    // Share the sim's flood and use positions. A geometrically clear side of
    // a bed is not enough if the game has no walk to its actual use position.
    internal static Access Inspect(HouseholdModel model, HashSet<Vec2>? keepClear = null) => Occupy.Preview(model, () =>
    {
        var routes = BuildLife.HouseReach(model);
        var usable = model.Furniture.Where(p => BuildLife.FixtureOfPiece(p) is
                "bed" or "larder" or "cupboard" or "toilet" or "sink" or "tub" or "shower" or "cot" or "table")
            .Where(p => BuildLife.Usable(model, p, routes, keepClear)).Select(p => p.Id).ToHashSet();
        return new Access(routes, usable, Approach(model).All(p => !Grid.BodyBlocked(p.X, p.Z)));
    });

    // A lane house can predate plumbing, have an open gap for a front door or keep
    // a bed in the loft. Preserve what was usable when this editing session began.
    static HashSet<string?> ReachableFixtures(HouseholdModel model, Dictionary<double, Reach.Map>? floors, Access access) =>
        model.Furniture.Where(p => floors != null && access.Usable.Contains(p.Id) &&
            floors.TryGetValue(Stories.StoryOf(p.Story), out var map) && Reach.Usable(map, p))
            .Select(BuildLife.FixtureOfPiece).ToHashSet();

    static bool CanLeave(Agent person, HouseholdModel model, Dictionary<double, Reach.Map>? floors)
    {
        var story = Stories.StoryOf(person.Story);
        var at = Geom.CityToLocal(model.CityAnchor, new Vec2(person.X, person.Z));
        if (floors == null || !floors.TryGetValue(story, out var floor) || floor.Index(at.X, at.Z) < 0)
            return story == 0;
        return floor.Near(at).Any(i => floor.Reached[i]);
    }

    public static string? ExitRefusal(World world, HouseholdModel model, HouseholdModel? entry = null)
    {
        var home = world.Households.FirstOrDefault(h => h.HomeChunkId == model.ResidencePlaceId && h.MemberIds.Count > 0);
        entry ??= home == null ? null : BuildLife.ShellFor(world, home.Id, home.HomeChunkId);
        var original = entry == null ? null : Reach.Every(entry);
        var proposed = Reach.Every(model);
        var old = entry == null ? null : Inspect(entry);
        var next = Inspect(model);
        // Build pauses the whole lane. Check everyone at their actual position, even
        // visitors and sleeping children. Painting must not inherit an older obstruction.
        foreach (var person in world.Agents)
            if ((!CanLeave(person, model, proposed) || !next.CanStand(person.X, person.Z, person.Story ?? 0)) &&
                (entry == null ? (person.Story ?? 0) == 0 : CanLeave(person, entry, original) &&
                    old!.CanStand(person.X, person.Z, person.Story ?? 0)))
                return (person.Story ?? 0) == 0 ? $"Give {person.Name} a way out through a door" :
                    $"Give {person.Name} a way out by the stairs";
        if (home != null)
        {
            var before = ReachableFixtures(entry!, original, old!);
            var after = ReachableFixtures(model, proposed, next);
            if (Find(model.AdoptedStructureId) != null)
            {
                if (Check(model, next).Missing is { } missing) return missing;
            }
            else
            {
                if (proposed == null) return "Keep a room and an outside door";
                var gap = model.AdoptedWindows != true && Layout.StructureById(model.ResidencePlaceId) is { DoorX: double x } structure &&
                    proposed[0].ReachedAt(x, structure.MinZ >= 0 ? structure.MinZ : structure.MaxZ);
                if (!gap && !Check(model, next).Door) return "Keep a clear outside door";
                if (before.Contains("bed") && !after.Contains("bed")) return "Keep a reachable bed";
                if ((before.Contains("larder") || before.Contains("cupboard")) && !after.Contains("larder") && !after.Contains("cupboard"))
                    return "Keep a reachable fridge or food cupboard";
                if (before.Contains("toilet") && !after.Contains("toilet")) return "Keep a reachable toilet";
            }
            if (old!.EntryClear && !next.EntryClear) return "Leave space to turn inside the front door";
            if (before.Contains("cot") && !after.Contains("cot") && Family.InfantsAt(world, home.Id).Any())
                return "Keep a reachable cot";
        }
        return null;
    }
}
