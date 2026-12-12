using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using static Hearth.Core.Building.Model;

namespace Hearth.Core.Building;

public sealed record SleepValue(HouseholdModel Model, double EnergyRestored, string OccupantId);

public sealed record TakeValue(HouseholdModel Model, StoredFood Item);

/// <summary>interact.ts</summary>
public static class Interact
{
    private static double PortionsOf(IEnumerable<StoredFood> items) => items.Aggregate(0d, (sum, item) => sum + item.Portions);

    /// <summary>Lie down. A second person cannot take an occupied bed. The same sleeper may continue.</summary>
    public static BuildingResult<SleepValue> SleepInBed(HouseholdModel model, string bedId, string actorId, double minutes)
    {
        var piece = model.Furniture.FirstOrDefault((item) => item.Id == bedId);
        if (piece == null || piece.Kind != "bed") return Fail("not-found", $"No bed {bedId}");
        if (string.IsNullOrWhiteSpace(actorId)) return Fail("actor", "Sleep needs a resident");
        if (!double.IsFinite(minutes) || minutes <= 0) return Fail("duration", "Sleep needs a positive duration");
        var bed = model.Beds.Get(bedId);
        if (bed == null) return Fail("not-found", $"No bed {bedId}");
        if (!string.IsNullOrEmpty(bed.OccupantId) && bed.OccupantId != actorId) return Fail("occupied", $"{bed.OccupantId} is already asleep in {bedId}");
        var next = CloneModel(model);
        var state = next.Beds.Get(bedId);
        if (state == null) return Fail("not-found", $"No bed {bedId}");
        state.OccupantId = actorId;
        return Ok(new SleepValue(next, minutes * state.RestPerMinute, actorId));
    }

    public static BuildingResult<HouseholdModel> WakeFromBed(HouseholdModel model, string bedId, string actorId)
    {
        var bed = model.Beds.Get(bedId);
        if (bed == null) return Fail("not-found", $"No bed {bedId}");
        if (bed.OccupantId != actorId) return Fail("occupied", $"{actorId} is not asleep in {bedId}");
        var next = CloneModel(model);
        var state = next.Beds.Get(bedId);
        if (state == null) return Fail("not-found", $"No bed {bedId}");
        state.OccupantId = null;
        return Ok(next);
    }

    /// <summary>Put food into a pantry. Portions past capacity stay out.</summary>
    public static BuildingResult<HouseholdModel> StoreFood(HouseholdModel model, string storageId, StoredFood item)
    {
        var piece = model.Furniture.FirstOrDefault((entry) => entry.Id == storageId);
        if (piece == null || piece.Kind != "food_storage") return Fail("not-found", $"No food storage {storageId}");
        var bin = model.Storage.Get(storageId);
        if (bin == null) return Fail("not-found", $"No food storage {storageId}");
        if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Name)) return Fail("food", "Food needs an id and a name");
        if (!double.IsFinite(item.Portions) || item.Portions <= 0) return Fail("food", "Food portions must be positive");
        if (PortionsOf(bin.Items) + item.Portions > bin.Capacity)
        {
            return Fail("capacity", $"{storageId} holds {JsMath.Str(bin.Capacity)} portions");
        }
        var next = CloneModel(model);
        var stored = next.Storage.Get(storageId);
        if (stored == null) return Fail("not-found", $"No food storage {storageId}");
        var existing = stored.Items.FirstOrDefault((entry) => entry.Id == item.Id);
        if (existing != null) existing.Portions += item.Portions;
        else stored.Items.Add(new StoredFood { Id = item.Id, Name = item.Name, Portions = item.Portions });
        return Ok(next);
    }

    public static BuildingResult<TakeValue> TakeFood(HouseholdModel model, string storageId, string itemId, double portions)
    {
        var bin = model.Storage.Get(storageId);
        if (bin == null) return Fail("not-found", $"No food storage {storageId}");
        if (!double.IsFinite(portions) || portions <= 0) return Fail("food", "Take a positive number of portions");
        var existing = bin.Items.FirstOrDefault((entry) => entry.Id == itemId);
        if (existing == null || existing.Portions < portions) return Fail("empty", $"{storageId} does not have that much {itemId}");
        var next = CloneModel(model);
        var stored = next.Storage.Get(storageId);
        if (stored == null) return Fail("not-found", $"No food storage {storageId}");
        var item = stored.Items.FirstOrDefault((entry) => entry.Id == itemId);
        if (item == null) return Fail("empty", $"{storageId} does not have that much {itemId}");
        item.Portions -= portions;
        if (item.Portions <= 0) stored.Items = stored.Items.Where((entry) => entry.Id != itemId).ToList();
        return Ok(new TakeValue(next, new StoredFood { Id = itemId, Name = existing.Name, Portions = portions }));
    }

    public static FurniturePiece? NearestFurniture(HouseholdModel model, Vec2 cityPoint, double maxDistance)
    {
        var local = Geom.CityToLocal(model.CityAnchor, cityPoint);
        FurniturePiece? best = null;
        var bestDist = maxDistance;
        foreach (var piece in model.Furniture)
        {
            var gap = Geom.Dist(local, piece.Position);
            if (gap <= bestDist)
            {
                best = piece;
                bestDist = gap;
            }
        }
        return best;
    }
}
