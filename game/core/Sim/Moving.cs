using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Economy;
using Hearth.Core.Relationships;
using Catalog = Hearth.Core.Economy.Catalog;

namespace Hearth.Core.Sim;

/// <summary>One quote for the household. Due is net of the sale of the old home and any furnishings.</summary>
public sealed record HomeOffer(string Lot, string Name, double Price, double Rent, int Beds, double Due, string? Reason,
    int Residents, double Sale, double Furniture, double Fee, bool Purchase)
{
    public string BedLabel => (Beds == 1 ? "1 bed" : $"{Beds} beds") + (Beds < Residents ? $" for {Residents}" : "");
    public string Breakdown => string.Join("  ·  ", new[]
    {
        Sale > 0 ? FormattableString.Invariant($"Sale +{Sale}") : null, Furniture > 0 ? FormattableString.Invariant($"Furniture +{Furniture}") : null,
        Fee > 0 ? FormattableString.Invariant($"{(Purchase ? "Buy" : "Move")} −{Fee}") : null,
    }.Where(x => x != null));
}

public sealed record MoveProgress(string Stage, int Done, int Total);

public static partial class HomeHousing
{
    static IEnumerable<FurniturePiece> Belongings(HouseholdModel? shell) =>
        shell?.Furniture.Where(p => p.Paid > 0 || p.Builtin == null && p.Paid == null) ?? Enumerable.Empty<FurniturePiece>();

    static double Proceeds(World world, Household home, bool sell)
    {
        var house = home.Tenure == "own" ? SaleOf(world, home.HomeChunkId) : 0;
        var pieces = Belongings(world.Buildings.GetValueOrDefault(home.HomeChunkId));
        return house + (sell ? Math.Floor(pieces.Sum(p => p.Paid ?? 0) * 0.75) : 0);
    }

    public static List<HomeOffer> Homes(World world, string householdId, bool buy = false, bool sell = false) => Believed.In(world, () => HomesNow(world, householdId, buy, sell));

    static List<HomeOffer> HomesNow(World world, string householdId, bool buy, bool sell)
    {
        var home = Households.HouseholdById(world, householdId);
        var purse = world.Economy.Households.FirstOrDefault(h => h.Id == householdId);
        if (home == null || purse == null) return new();
        var credit = Proceeds(world, home, sell);
        var offers = new List<HomeOffer>();
        foreach (var id in Lodging.HOUSES.Concat(HomePlots.Sites.Select(s => s.Id).Where(world.Buildings.ContainsKey)))
        {
            var name = Layout.StructureById(id)!.Name;
            var price = PriceOf(world, id);
            var rent = RentMarks(id);
            var owned = HomePlots.Owned(world, id, householdId);
            var due = (owned ? 0 : buy ? price : Catalog.MOVE_COST_MARKS) - credit;
            var beds = world.Objects.Count(o => o.ChunkId == id && o.Unreachable != true && ObjectActions.FixtureOf(o) == "bed");
            string? reason = null;
            if (home.HomeChunkId == id) reason = "You live here";
            else if (world.Households.Any(h => h.HomeChunkId == id && h.MemberIds.Count > 0) || Crime.Unfound(world, id)) reason = "Occupied";
            else if (world.PlotOwners.ContainsKey(id) && !owned) reason = "Already owned";
            else if (HomePlots.Find(id) != null && HomePlots.Missing(world.Buildings[id]) is { } missing) reason = missing;
            else if (home.MemberIds.Count == 0) reason = "Nobody to move";
            else if (purse.Marks < due) reason = FormattableString.Invariant($"Need {due - purse.Marks} more marks");
            else if (purse.Arrears > 0 && !owned && !buy && rent >= purse.WeeklyRentMarks) reason = "Pay the overdue rent first";
            else if (beds == 0 && world.Buildings.ContainsKey(id)) reason = "No usable bed";
            var sale = Proceeds(world, home, false);
            offers.Add(new(id, name, price, rent, beds, due, reason, home.MemberIds.Count, sale, credit - sale, due + credit, buy && !owned));
        }
        return offers;
    }

    // Pack into copies. A refusal must leave both houses and the purse untouched.
    static bool Pack(World world, Household home, string lot, bool sell, Action<MoveProgress>? progress, out double refund, out int fitted)
    {
        refund = 0;
        fitted = 0;
        var old = world.Buildings.GetValueOrDefault(home.HomeChunkId);
        var infant = Family.InfantsAt(world, home.Id).Any();
        var items = Belongings(old).OrderByDescending(p => p.Footprint.Width * p.Footprint.Depth).ToList();
        progress?.Invoke(new("Packing", 0, items.Count));
        var take = !sell && items.Count > 0;
        if (!infant && items.Count == 0) return true;
        var source = old == null ? null : Model.CloneModel(old);
        var target = take || (infant && world.Buildings.ContainsKey(lot)) ? BuildLife.ShellFor(world, home.Id, lot) : null;
        if (infant && target != null && !target.Furniture.Any(p => BuildLife.FixtureOfPiece(p) == "cot"))
        {
            target = Furnish.FreePlace(target, lot, "cot");
            if (target == null) return false;
        }
        var carried = new Dictionary<string, string>();
        var plan = take && target != null ? new Furnish.Unloading(target) : null;
        for (int i = 0; i < items.Count; ++i)
        {
            var piece = items[i];
            progress?.Invoke(new(sell ? "Selling" : "Finding places", i, items.Count));
            if (take && target != null)
            {
                var id = piece.Id;
                for (var n = 2; target.Furniture.Any(p => p.Id == id); n++) id = $"{piece.Id}-{n}";
                var packed = piece.DeepCopy() with { Id = id, Builtin = null };
                Hearth.Core.Js.JsJson.DeleteKey(packed, "builtin");
                if (Furnish.FindSpace(target, packed, plan) is { } next)
                {
                    target = next;
                    if (source!.Storage.TryGetValue(piece.Id, out var storage)) target.Storage[id] = storage;
                    if (source.Beds.TryGetValue(piece.Id, out var bed)) target.Beds[id] = bed with { OccupantId = null };
                    carried[Builtins.SimId(piece, source)] = Builtins.SimId(packed, target);
                }
                else if (piece.Paid is > 0)
                {
                    refund += piece.Paid.Value;
                }
                else return false;
            }
            source!.Furniture.RemoveAll(p => p.Id == piece.Id);
            source!.Storage.Remove(piece.Id);
            source.Beds.Remove(piece.Id);
        }
        if (target != null && HomePlots.Find(lot) != null && HomePlots.Missing(target) != null) return false;
        fitted = carried.Count;
        progress?.Invoke(new("Unpacking", items.Count, items.Count));
        if (source != null)
        {
            if (infant) source.Furniture.RemoveAll(p => p.Paid == 0 &&
                (p.Id.StartsWith("newcomer-cot-", StringComparison.Ordinal) || Furnish.COTS.Any(c => c.Id == p.Builtin)));
            world.Buildings[home.HomeChunkId] = source;
        }
        if (target != null) world.Building = target;
        var before = world.Objects.Where(o => carried.ContainsKey(o.Id)).ToList();
        world.BuildRevision++;
        BuildLife.PublishHousehold(world);
        foreach (var obj in before)
        {
            var id = carried[obj.Id];
            if (world.Objects.FirstOrDefault(o => o.Id == id) is not { } next) continue;
            next.Servings = obj.Servings;
            next.Lit = obj.Lit;
            if (world.Life?.Purse?.Better is { } better && better.TryGetValue(obj.Id, out var grade))
            {
                better.Remove(obj.Id);
                better[id] = grade;
            }
        }
        return true;
    }

    static Spot Arrival(World world, Agent person)
    {
        var door = Commute.HomeDoor(person);
        for (var ring = 0; ring <= 3; ring++)
        for (var i = 0; i < Math.Max(1, ring * 8); i++)
        {
            var angle = i * Math.PI / (4 * Math.Max(1, ring));
            var x = door.X + 0.95 * ring * Math.Cos(angle);
            var z = door.Z + 0.95 * ring * Math.Sin(angle);
            if (Layout.InsideClosedHouse(x, z)?.Id != person.HomeChunkId || Grid.BodyBlocked(x, z)) continue;
            if (world.Agents.Any(a => a != person && a.Story == 0 && (a.X - x) * (a.X - x) + (a.Z - z) * (a.Z - z) < 0.81)) continue;
            if (ring == 0 || Grid.FindPath(door.X, door.Z, x, z) != null) return new(x, z);
        }
        return door;
    }

    public static TenureResult MoveHome(World world, string householdId, string lot, bool buy = false, bool sell = false, Action<MoveProgress>? progress = null)
    {
        BuildLife.PublishHousehold(world);
        var offer = Homes(world, householdId, buy, sell).FirstOrDefault(o => o.Lot == lot);
        if (offer == null) return TenureResult.Refused("No such home or household");
        if (offer.Reason != null) return TenureResult.Refused(offer.Reason);
        var home = Households.HouseholdById(world, householdId)!;
        var from = home.HomeChunkId;
        buy |= HomePlots.Owned(world, lot, home.Id);
        var house = Layout.StructureById(lot)!;
        var place = new CityPlace { Id = lot, Kind = "residence", Name = offer.Name,
            X = (house.MinX + house.MaxX) / 2, Z = (house.MinZ + house.MaxZ) / 2, Radius = 8 };
        var purse = world.Economy.Households.Single(h => h.Id == home.Id);
        var credit = Proceeds(world, home, sell);
        int count = Belongings(world.Buildings.GetValueOrDefault(from)).Count();
        if (!Pack(world, home, lot, sell, progress, out var refund, out var fitted)) return TenureResult.Refused("The furniture won't fit. Sell it or make more room");
        var economy = Housing.MoveOnLane(world.Economy, Money.CreditMarks(purse, credit + refund), place, buy ? 0 : offer.Rent, offer.Due + credit);

        var withBaby = Family.InfantsAt(world, home.Id).Any();
        if (withBaby) Furnish.PackCot(world, home.Id);
        if (world.Buildings.TryGetValue(from, out var vacated)) Cost.Transfer(vacated);
        // A vacant household record (the original household can outlive its last member) has no claim on the lot.
        world.Economy = economy;
        HomePlots.RetireVacancies(world, lot);
        world.PlotOwners.Remove(lot);
        home.HomeChunkId = lot;
        home.Name = offer.Name;
        home.Tenure = buy ? "own" : "rent";
        MirrorPurses(world);

        if (Bonds.FindPlace(world.BondCity, from) is { } previous) previous.HouseholdId = null;
        if (Bonds.FindPlace(world.BondCity, lot) is { } address) address.HouseholdId = home.Id;
        else world.BondCity = Bonds.AddPlace(world.BondCity, lot, offer.Name, "residence", home.Id);
        foreach (var visit in world.Visits.Where(v => v.HostHouseholdId == home.Id))
        {
            var guest = world.Agents.FirstOrDefault(a => a.Id == visit.GuestId);
            if (guest == null || Layout.InsideClosedHouse(guest.X, guest.Z)?.Id != from) continue;
            Actions.CancelAction(world, guest);
            var outside = Households.DoorStep(from);
            if (outside != null) (guest.X, guest.Z, guest.Story) = (outside.Value.X, outside.Value.Z, 0);
        }
        world.Visits.RemoveAll(v => home.MemberIds.Contains(v.GuestId) || v.HostHouseholdId == home.Id);
        foreach (var person in world.Agents.Where(a => a.HouseholdId == home.Id))
        {
            person.HomeChunkId = lot;
            if (person.Life != null) Life.Remember(world, person, "own_home", $"Moved into {offer.Name}", null, 0.8, 76);
            // A move changes the address for the return journey. Do not interrupt work,
            // school, a conversation or any trip that still has a valid destination.
            if (Channels.ActivitiesOf(person).Any(a =>
                    a.Type is "shift" or "talk" or "event" or "ride" || a is { Type: "linger", WorkplaceId: not null } ||
                    (a.Type == "go" && a.Next?.Type is "shift" or "talk" or "event" or "ride" or "board" or "arrive")) ||
                Upbringing.AtSchool(person))
            {
                Actions.RedirectHomeWalk(world, person);
                person.Queue?.RemoveAll(q => world.Objects.All(o => o.Id != q.ObjectId || o.ChunkId == from));
                continue;
            }
            Actions.CancelAction(world, person);
            // (What they were to do was to be done in the house they have left.)
            if (person.Life != null) person.Life.Aside = null;
            person.Commute = null;
            var door = Arrival(world, person);
            (person.X, person.Z, person.Story) = (door.X, door.Z, 0);
            if (world.BondCity.People.FirstOrDefault(p => p.Id == person.Id) is { } member)
                world.BondCity = Bonds.Arrive(world.BondCity, person.Id, lot, Math.Max(member.PlaceSinceSeconds ?? 0, Link.ClockSeconds(world)));
        }
        foreach (var gathering in world.Town?.Events ?? new())
        {
            if (gathering.State is not ("planned" or "on") || gathering.Venue != from || gathering.HostId == null || !home.MemberIds.Contains(gathering.HostId)) continue;
            (gathering.Venue, gathering.Place, gathering.X, gathering.Z) = (lot, offer.Name, place.X, place.Z);
        }
        if (withBaby) Furnish.Cot(world, home.Id);
        Furnish.SettleAfterMove(world, home.Id);
        Streams.ApplyStream(world);
        var summary = count == 0 ? "" : sell ? FormattableString.Invariant($" · Sold {count} for {offer.Furniture} marks") : $" · Fitted {fitted} of {count}";
        return TenureResult.Done($"Moved into {offer.Name}{summary}" +
            (refund > 0 ? FormattableString.Invariant($" · Refunded {refund} marks for {count - fitted} that did not fit") : ""));
    }
}
