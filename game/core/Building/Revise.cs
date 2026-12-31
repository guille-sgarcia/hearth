using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using static Hearth.Core.Building.Model;

namespace Hearth.Core.Building;

/// <summary>revise.ts</summary>
public static class Revise
{
    private static bool SameYaw(double left, double right)
    {
        var turn = Math.Atan2(Math.Sin(left - right), Math.Cos(left - right));
        return Math.Abs(turn) < 0.35 || Math.Abs(Math.Abs(turn) - Math.PI) < 0.35;
    }

    private static bool EdgesMeet(FurniturePiece left, FurniturePiece right)
    {
        var dx = right.Position.X - left.Position.X;
        var dz = right.Position.Z - left.Position.Z;
        var c = Math.Cos(-left.Rotation);
        var s = Math.Sin(-left.Rotation);
        var lx = dx * c + dz * s;
        var lz = -dx * s + dz * c;
        var hx = (left.Footprint.Width + right.Footprint.Width) / 2;
        var hz = (left.Footprint.Depth + right.Footprint.Depth) / 2;
        var gapX = Math.Abs(lx) - hx;
        var gapZ = Math.Abs(lz) - hz;
        var alongX = gapX >= -0.08 && gapX <= 0.22 && gapZ < -0.04;
        var alongZ = gapZ >= -0.08 && gapZ <= 0.22 && gapX < -0.04;
        return alongX || alongZ;
    }

    private static bool Joinable(string kind) => kind == "seat" || kind == "bench" || kind == "sofa" || kind == "counter";

    /// <summary>`end` is "a" or "b".</summary>
    public static BuildingResult<HouseholdModel> TryMoveWallEnd(HouseholdModel model, string wallId, string end, Vec2 point)
    {
        var wall = model.Walls.FirstOrDefault((item) => item.Id == wallId);
        if (wall == null) return Fail("not-found", $"No wall {wallId}");
        var next = CloneModel(model);
        next.Walls = next.Walls.Where((item) => item.Id != wallId).ToList();
        var moved = wall with
        {
            A = end == "a" ? point : wall.A,
            B = end == "b" ? point : wall.B,
        };
        // A longer wall costs more, a shorter one is refunded: the price follows the new length.
        Cost.Reprice(moved, Cost.WallPrice(moved) - Cost.WallPrice(wall));
        return Validate.TryAddWall(next, moved);
    }

    public static BuildingResult<HouseholdModel> TryMoveOpeningAlong(HouseholdModel model, string openingId, double along)
    {
        var opening = model.Openings.FirstOrDefault((item) => item.Id == openingId);
        if (opening == null) return Fail("not-found", $"No opening {openingId}");
        var next = CloneModel(model);
        next.Openings = next.Openings.Where((item) => item.Id != openingId).ToList();
        return Validate.TryAddOpening(next, opening with { Along = along });
    }

    public static BuildingResult<HouseholdModel> TryMoveFurniture(HouseholdModel model, string furnitureId, Vec2 position, double? rotation = null)
    {
        var piece = model.Furniture.FirstOrDefault((item) => item.Id == furnitureId);
        if (piece == null) return Fail("not-found", $"No furnishing {furnitureId}");
        var removed = Validate.TryRemoveFurniture(model, furnitureId);
        if (!removed.Ok) return removed;
        // Pick up the whole group before placing any of it. A rotation can exchange
        // the positions of two objects. Validate the final positions as one edit.
        var carried = Catalog.CarriedBy(model, piece).ToArray();
        if (carried.Length > 0)
            removed.Value.Furniture.RemoveAll(p => carried.Any(item => item.Id == p.Id));
        var placed = Validate.TryAddFurniture(removed.Value, piece.DeepCopy() with
        {
            Position = position,
            Rotation = rotation ?? piece.Rotation,
        }, model);
        var turn = (rotation ?? piece.Rotation) - piece.Rotation;
        foreach (var item in carried)
        {
            if (!placed.Ok) return placed;
            var dx = item.Position.X - piece.Position.X;
            var dz = item.Position.Z - piece.Position.Z;
            placed = Validate.TryAddFurniture(placed.Value, item.DeepCopy() with
            {
                Position = new Vec2(position.X + dx * Math.Cos(turn) + dz * Math.Sin(turn),
                                    position.Z - dx * Math.Sin(turn) + dz * Math.Cos(turn)),
                Rotation = item.Rotation + turn,
            }, model);
        }
        return placed;
    }

    public static BuildingResult<HouseholdModel> TryTurnFurniture(HouseholdModel model, string furnitureId, double rotation)
    {
        var piece = model.Furniture.FirstOrDefault((item) => item.Id == furnitureId);
        if (piece == null) return Fail("not-found", $"No furnishing {furnitureId}");
        return TryMoveFurniture(model, furnitureId, piece.Position, rotation);
    }

    public static BuildingResult<HouseholdModel> TryMoveStair(HouseholdModel model, string stairId, Vec2 position, double? rotation = null)
    {
        var stair = model.Stairs.FirstOrDefault((item) => item.Id == stairId);
        if (stair == null) return Fail("not-found", $"No stair {stairId}");
        var next = CloneModel(model);
        next.Stairs = next.Stairs.Where((item) => item.Id != stairId).ToList();
        var moved = stair with { Position = position, Rotation = rotation ?? stair.Rotation };
        return Validate.TryAddStair(next, moved);
    }

    public static BuildingResult<HouseholdModel> TryTurnStair(HouseholdModel model, string stairId, double rotation)
    {
        var stair = model.Stairs.FirstOrDefault((item) => item.Id == stairId);
        if (stair == null) return Fail("not-found", $"No stair {stairId}");
        return TryMoveStair(model, stairId, stair.Position, rotation);
    }

    public static BuildingResult<HouseholdModel> TrySetInterior(HouseholdModel model, string wallId, string interior)
    {
        if (!WallMaterials.INTERIOR_COLOR.ContainsKey(interior)) return Fail("wall-interior", "That paint is not in the Hearth wall set");
        if (!model.Walls.Any((wall) => wall.Id == wallId)) return Fail("not-found", $"No wall {wallId}");
        var next = CloneModel(model);
        var wall = next.Walls.FirstOrDefault((item) => item.Id == wallId);
        if (wall == null) return Fail("not-found", $"No wall {wallId}");
        JsJson.AddKey(wall, "interior");
        wall.Interior = interior;
        return Ok(next);
    }

    /// <summary>Finish a piece in a swatch, or (null or <see cref="Swatches.ORIGINAL"/>) give it back its authored colours.</summary>
    public static BuildingResult<HouseholdModel> TrySetPieceFinish(HouseholdModel model, string furnitureId, string? finish)
    {
        if (finish == Swatches.ORIGINAL) finish = null;
        if (finish != null && !Swatches.Has(finish)) return Fail("piece-finish", "That finish is not on the swatch card");
        if (!model.Furniture.Any((piece) => piece.Id == furnitureId)) return Fail("not-found", $"No furnishing {furnitureId}");
        var next = CloneModel(model);
        var piece = next.Furniture.FirstOrDefault((item) => item.Id == furnitureId);
        if (piece == null) return Fail("not-found", $"No furnishing {furnitureId}");
        if (finish == null) JsJson.DeleteKey(piece, "finish");
        else JsJson.AddKey(piece, "finish");
        piece.Finish = finish;
        return Ok(next);
    }

    /// <summary>`height` null takes the foundation away (it saves as `null`).</summary>
    public static BuildingResult<HouseholdModel> TrySetFoundation(HouseholdModel model, double? height)
    {
        if (height is { } lift && (!double.IsFinite(lift) || lift < 0.12 || lift > 1.4))
        {
            return Fail("foundation", "A foundation sits between 0.12 and 1.4 m");
        }
        var next = CloneModel(model);
        if (next.Foundation == null) JsJson.AddKey(next, "foundation");
        if (height == null) next.Foundation = Foundation.Cleared;
        else next.Foundation = new Foundation { Height = height.Value, Paid = next.Foundation?.Paid ?? 0, Transferred = next.Foundation?.Transferred };
        return Ok(next);
    }

    /// <summary>`next.yard ?? { paths: [], rails: [], hedges: [] }`, keys in that order.</summary>
    private static Yard YardOf(HouseholdModel next, bool hedges = true)
    {
        if (next.Yard != null) return next.Yard;
        JsJson.AddKey(next, "yard");
        var yard = new Yard { Paths = new(), Rails = new(), Hedges = hedges ? new() : null };
        yard.JsonKeyOrder = hedges ? new[] { "paths", "rails", "hedges" } : new[] { "paths", "rails" };
        return yard;
    }

    private static void EnsureHedges(Yard yard)
    {
        if (yard.Hedges != null) return;
        JsJson.AddKey(yard, "hedges");
        yard.Hedges = new List<YardHedge>();
    }

    public static BuildingResult<HouseholdModel> TryAddPath(HouseholdModel model, YardPath path, Func<Vec2, bool> onSharedLane)
    {
        if (string.IsNullOrWhiteSpace(path.Id)) return Fail("path", "A path needs an id");
        if (Geom.Dist(path.A, path.B) < 0.4) return Fail("path", $"{path.Id} is shorter than a step");
        if (path.Width < 0.4 || path.Width > 2.4) return Fail("path", $"{path.Id} is not a yard path");
        var mid = new Vec2((path.A.X + path.B.X) / 2, (path.A.Z + path.B.Z) / 2);
        if (onSharedLane(mid)) return Fail("lane-shared", "The lane stays the shared street");
        if (model.Yard?.Paths.Any((item) => item.Id == path.Id) == true) return Fail("duplicate-id", $"{path.Id} is already in this house");
        var next = CloneModel(model);
        var yard = YardOf(next);
        EnsureHedges(yard);
        yard.Paths = yard.Paths.Append(path with { }).ToList();
        next.Yard = yard;
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryAddRail(HouseholdModel model, YardRail rail, Func<Vec2, bool> onSharedLane)
    {
        if (string.IsNullOrWhiteSpace(rail.Id)) return Fail("rail", "A rail needs an id");
        if (Geom.Dist(rail.A, rail.B) < 0.4) return Fail("rail", $"{rail.Id} is shorter than a rail");
        var mid = new Vec2((rail.A.X + rail.B.X) / 2, (rail.A.Z + rail.B.Z) / 2);
        if (onSharedLane(mid)) return Fail("lane-shared", "The lane stays the shared street");
        if (model.Yard?.Rails.Any((item) => item.Id == rail.Id) == true) return Fail("duplicate-id", $"{rail.Id} is already in this house");
        var next = CloneModel(model);
        var yard = YardOf(next);
        EnsureHedges(yard);
        yard.Rails = yard.Rails.Append(rail with { }).ToList();
        next.Yard = yard;
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryAddFence(HouseholdModel model, YardFence fence, Func<Vec2, bool> onSharedLane)
    {
        if (string.IsNullOrWhiteSpace(fence.Id)) return Fail("fence", "A fence needs an id");
        if (fence.Kind != "picket" && fence.Kind != "wood") return Fail("fence", "A fence is picket or wood");
        if (Geom.Dist(fence.A, fence.B) < 0.4) return Fail("fence", $"{fence.Id} is shorter than a fence");
        var mid = new Vec2((fence.A.X + fence.B.X) / 2, (fence.A.Z + fence.B.Z) / 2);
        if (onSharedLane(mid)) return Fail("lane-shared", "The lane stays the shared street");
        if (model.Yard?.Fences?.Any((item) => item.Id == fence.Id) == true) return Fail("duplicate-id", $"{fence.Id} is already in this house");
        var next = CloneModel(model);
        var yard = YardOf(next, hedges: false);
        if (yard.Fences == null) JsJson.AddKey(yard, "fences");
        yard.Fences = (yard.Fences ?? new List<YardFence>()).Append(fence with { }).ToList();
        next.Yard = yard;
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TryAddHedge(HouseholdModel model, YardHedge hedge, Func<Vec2, bool> onSharedLane)
    {
        if (string.IsNullOrWhiteSpace(hedge.Id)) return Fail("hedge", "A hedge needs an id");
        if (Geom.Dist(hedge.A, hedge.B) < 0.4) return Fail("hedge", $"{hedge.Id} is shorter than a hedge");
        var mid = new Vec2((hedge.A.X + hedge.B.X) / 2, (hedge.A.Z + hedge.B.Z) / 2);
        if (onSharedLane(mid)) return Fail("lane-shared", "The lane stays the shared street");
        if (model.Yard?.Hedges?.Any((item) => item.Id == hedge.Id) == true) return Fail("duplicate-id", $"{hedge.Id} is already in this house");
        var next = CloneModel(model);
        var yard = YardOf(next);
        if (yard.Hedges == null) JsJson.AddKey(yard, "hedges");
        yard.Hedges = (yard.Hedges ?? new List<YardHedge>()).Append(hedge with { }).ToList();
        next.Yard = yard;
        return Ok(next);
    }

    /// <summary>`plant` is "lawn", "herb", or null to clear the bed.</summary>
    public static BuildingResult<HouseholdModel> TrySetPlant(HouseholdModel model, string? plant)
    {
        var next = CloneModel(model);
        var yard = YardOf(next);
        EnsureHedges(yard);
        if (plant == null)
        {
            JsJson.AddKey(yard, "plant");
            yard.Plant = null;
            JsJson.AddKey(yard, "plantPaid");
            yard.PlantPaid = 0;
            yard.PlantTransferred = null;
        }
        else
        {
            JsJson.AddKey(yard, "plant");
            yard.Plant = plant;
            JsJson.AddKey(yard, "plantPaid");
            yard.PlantPaid ??= 0;
        }
        next.Yard = yard;
        return Ok(next);
    }

    public static Vec2 PlantCenter(HouseholdModel model)
    {
        var lot = model.AdoptedStructureId is { } id ? Sim.HomePlots.Find(id) ?? Sim.Layout.StructureById(id) : null;
        return lot == null ? new(0, 0) : new((lot.MinX + lot.MaxX) / 2, (lot.MinZ + lot.MaxZ) / 2);
    }

    /// <summary>Remove one yard feature under the pointer, preferring a narrow edge over a broad patch.</summary>
    public static BuildingResult<HouseholdModel> TryEraseYard(HouseholdModel model, Vec2 point)
    {
        var next = CloneModel(model);
        bool Hit(Vec2 a, Vec2 b, double reach = .24) => Geom.DistToSegment(a, b, point) <= reach;
        if (next.Yard is { } yard)
        {
            if (yard.Fences?.FindLast(f => Hit(f.A, f.B)) is { } fence) yard.Fences.Remove(fence);
            else if (yard.Rails.FindLast(r => Hit(r.A, r.B)) is { } rail) yard.Rails.Remove(rail);
            else if (yard.Hedges?.FindLast(h => Hit(h.A, h.B)) is { } hedge) yard.Hedges.Remove(hedge);
            else if (yard.Paths.FindLast(p => Hit(p.A, p.B, p.Width / 2)) is { } path) yard.Paths.Remove(path);
            else if (yard.Plant != null && Math.Abs(point.X - PlantCenter(model).X) <= 3 && Math.Abs(point.Z - PlantCenter(model).Z) <= 3) return TrySetPlant(next, null);
            else yard = null;
            if (yard != null) return Ok(next);
        }
        var city = Geom.LocalToCity(model.CityAnchor, point);
        if (next.Terrain?.FindLast(t => Geom.Dist(new(t.X, t.Z), city) <= t.Radius) is { } patch)
        {
            next.Terrain.Remove(patch);
            return Ok(next);
        }
        return Fail("yard", "Nothing to clear here");
    }

    public static BuildingResult<HouseholdModel> TryAddTerrain(HouseholdModel model, TerrainPatch patch)
    {
        if (string.IsNullOrWhiteSpace(patch.Id)) return Fail("terrain", "The ground needs an id");
        if (patch.Kind != "rise" && patch.Kind != "dip" && patch.Kind != "terrace")
        {
            return Fail("terrain", "The ground is a rise, a dip, or a terrace");
        }
        if (patch.Radius < 1.2 || patch.Radius > 14) return Fail("terrain", $"{patch.Id} covers between 1.2 and 14 m");
        if (!double.IsFinite(patch.Height) || Math.Abs(patch.Height) < 0.08 || Math.Abs(patch.Height) > 2.2)
        {
            return Fail("terrain", $"{patch.Id} rises or falls between 0.08 and 2.2 m");
        }
        if (patch.Kind == "dip" && patch.Height > 0) return Fail("terrain", "A dip sits below the street");
        if (patch.Kind != "dip" && patch.Height < 0) return Fail("terrain", "A rise sits above the street");
        if ((model.Terrain ?? new List<TerrainPatch>()).Any((item) => item.Id == patch.Id)) return Fail("duplicate-id", $"{patch.Id} is already shaped");
        var next = CloneModel(model);
        if (next.Terrain == null) JsJson.AddKey(next, "terrain");
        next.Terrain = (next.Terrain ?? new List<TerrainPatch>()).Append(patch with { }).ToList();
        return Ok(next);
    }

    /// <summary>`refusal` says why a point cannot hold an address, or null when it can.</summary>
    public static BuildingResult<HouseholdModel> TryClaimAddress(HouseholdModel model, AddressClaim claim, Func<Vec2, string?> refusal)
    {
        if (string.IsNullOrWhiteSpace(claim.Id) || string.IsNullOrWhiteSpace(claim.Name)) return Fail("address", "An address needs a name");
        var why = refusal(new Vec2(claim.X, claim.Z));
        if (!string.IsNullOrEmpty(why)) return Fail("address", why);
        if ((model.Addresses ?? new List<AddressClaim>()).Any((item) => JsMath.Hypot(item.X - claim.X, item.Z - claim.Z) < 6))
        {
            return Fail("address", "Too close to another address");
        }
        if ((model.Addresses ?? new List<AddressClaim>()).Any((item) => item.Id == claim.Id)) return Fail("duplicate-id", $"{claim.Id} is already claimed");
        var next = CloneModel(model);
        if (next.Addresses == null) JsJson.AddKey(next, "addresses");
        next.Addresses = (next.Addresses ?? new List<AddressClaim>()).Append(claim with { }).ToList();
        return Ok(next);
    }

    private static bool WallOnRoom(WallSegment wall, Room room)
    {
        bool Near(Vec2 point) =>
            room.Polygon.Select((corner, index) => (corner, index)).Any((item) =>
            {
                var next = room.Polygon[(item.index + 1) % room.Polygon.Count];
                return Geom.DistToSegment(item.corner, next, point) < 0.45;
            });
        return Stories.StoryOf(wall.Story) == room.Story && Near(wall.A) && Near(wall.B);
    }

    /// <summary>Place a finished room beside itself, shifted by its own width.</summary>
    public static BuildingResult<HouseholdModel> TryCopyRoom(HouseholdModel model, string roomId)
    {
        var room = Rooms.RoomById(model, roomId);
        if (room == null) return Fail("copy", $"No room {roomId}");
        var minX = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        foreach (var point in room.Polygon)
        {
            minX = Math.Min(minX, point.X);
            maxX = Math.Max(maxX, point.X);
        }
        var shift = Math.Max(0.8, maxX - minX) + 0.45;
        var stamp = $"copy-{roomId}-{model.Walls.Count}";
        var next = CloneModel(model);
        var wallMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var wall in model.Walls)
        {
            if (!WallOnRoom(wall, room)) continue;
            var id = $"{stamp}-{wall.Id}";
            wallMap[wall.Id] = id;
            var moved = wall with
            {
                Id = id,
                A = new Vec2(wall.A.X + shift, wall.A.Z),
                B = new Vec2(wall.B.X + shift, wall.B.Z),
            };
            var added = Validate.TryAddWall(next, Cost.WithPaid(moved, Cost.WallPrice(moved)));
            if (!added.Ok) return added;
            next = added.Value;
        }
        if (wallMap.Count < 3) return Fail("copy", $"{roomId} has no closed shell to copy");
        foreach (var opening in model.Openings)
        {
            if (!wallMap.TryGetValue(opening.WallId, out var wallId)) continue;
            var copy = Cost.WithPaid(opening with { Id = $"{stamp}-{opening.Id}", WallId = wallId }, Cost.OpeningPrice(opening));
            var added = Validate.TryAddOpening(next, copy);
            if (!added.Ok) return added;
            next = added.Value;
        }
        // (Worked out once: the rooms were derived again for every piece in the house.)
        var center = Geom.Centroid(room.Polygon);
        var minZ = JsMath.Min(room.Polygon.Select((point) => point.Z));
        var maxZ = JsMath.Max(room.Polygon.Select((point) => point.Z));
        foreach (var piece in model.Furniture)
        {
            if (Stories.StoryOf(piece.Story) != room.Story) continue;
            if (JsMath.Hypot(piece.Position.X - center.X, piece.Position.Z - center.Z) > Math.Max(4, shift)) continue;
            if (piece.Position.X < minX - 0.2 || piece.Position.X > maxX + 0.2) continue;
            if (piece.Position.Z < minZ - 0.2 || piece.Position.Z > maxZ + 0.2) continue;
            var price = Catalog.EntryOf(piece)?.Price ?? Cost.FurniturePrice(piece.Kind);
            var copy = Cost.WithPaid(piece.DeepCopy() with { Id = $"{stamp}-{piece.Id}", Builtin = null }, price);
            JsJson.DeleteKey(copy, "builtin");
            copy.Position = new Vec2(piece.Position.X + shift, piece.Position.Z);
            var added = Validate.TryAddFurniture(next, copy);
            if (!added.Ok) return added;
            next = added.Value;
        }
        foreach (var roof in model.Roofs ?? new List<RoofSpan>())
        {
            // Only the room's own roof: any roof on the story was copied (and charged) before.
            if (roof.RoomId != room.Id) continue;
            var copy = Cost.WithPaid(roof with { Id = $"{stamp}-{roof.Id}", RoomId = null }, Cost.RoofPrice(roof));
            copy.A = new Vec2(roof.A.X + shift, roof.A.Z);
            copy.B = new Vec2(roof.B.X + shift, roof.B.Z);
            var added = Validate.TryAddRoof(next, copy);
            if (added.Ok) next = added.Value;
        }
        return Ok(next);
    }

    /// <summary>A counter or a seat that meets another of the same kind shares one run.</summary>
    public static BuildingResult<HouseholdModel> TryJoinNeighbors(HouseholdModel model, string furnitureId)
    {
        var piece = model.Furniture.FirstOrDefault((item) => item.Id == furnitureId);
        if (piece == null || !Joinable(piece.Kind)) return Fail("join", "Only a counter or a seat joins along an edge");
        var next = CloneModel(model);
        var target = next.Furniture.FirstOrDefault((item) => item.Id == furnitureId);
        if (target == null) return Fail("not-found", $"No furnishing {furnitureId}");
        var joined = false;
        foreach (var other in next.Furniture)
        {
            if (other.Id == target.Id || other.Kind != target.Kind) continue;
            if (Stories.StoryOf(other.Story) != Stories.StoryOf(target.Story)) continue;
            if (!SameYaw(other.Rotation, target.Rotation)) continue;
            if (!EdgesMeet(target, other)) continue;
            var id = other.Join ?? target.Join ?? $"join-{target.Id}";
            JsJson.AddKey(target, "join");
            target.Join = id;
            JsJson.AddKey(other, "join");
            other.Join = id;
            joined = true;
        }
        if (!joined) return Fail("join", $"{furnitureId} does not meet another {piece.Kind}");
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TrySetDormer(HouseholdModel model, string roofId, bool dormer)
    {
        if (!model.Roofs.Any((roof) => roof.Id == roofId)) return Fail("not-found", $"No roof {roofId}");
        var next = CloneModel(model);
        var roof = next.Roofs.FirstOrDefault((item) => item.Id == roofId);
        if (roof == null) return Fail("not-found", $"No roof {roofId}");
        var before = Cost.RoofPrice(roof);
        JsJson.AddKey(roof, "dormer");
        roof.Dormer = dormer;
        Cost.Reprice(roof, Cost.RoofPrice(roof) - before);
        return Ok(next);
    }

    public static BuildingResult<HouseholdModel> TrySetChimney(HouseholdModel model, string roofId, bool chimney)
    {
        if (!model.Roofs.Any((roof) => roof.Id == roofId)) return Fail("not-found", $"No roof {roofId}");
        var next = CloneModel(model);
        var roof = next.Roofs.FirstOrDefault((item) => item.Id == roofId);
        if (roof == null) return Fail("not-found", $"No roof {roofId}");
        var before = Cost.RoofPrice(roof);
        JsJson.AddKey(roof, "chimney");
        roof.Chimney = chimney;
        Cost.Reprice(roof, Cost.RoofPrice(roof) - before);
        return Ok(next);
    }
}
