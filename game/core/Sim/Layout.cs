using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>An axis-aligned rectangle on the ground plane.</summary>
public sealed record Aabb(double MinX, double MinZ, double MaxX, double MaxZ);

/// <summary>A named rectangle of the neighbourhood: "house", "street" or "public".</summary>
public sealed record Chunk(string Id, string Name, string Kind, Aabb Bounds);

/// <summary>A baked wall box. Facing is "n", "s", "e" or "w"; Surface is "plaster" or "hedge".</summary>
public sealed record Wall(string StructureId, double X, double Z, double Sx, double Sz, double H, string Facing, bool Exterior, string Surface, bool Window);

/// <summary>A house or pavilion shell. Kind is "house" or "pavilion".</summary>
public sealed record Structure(
    string Id, string ChunkId, string Name, string Kind,
    double MinX, double MinZ, double MaxX, double MaxZ,
    string Plaster, string Roof, string Door, string Trim, string Floor, double? DoorX);

public sealed record BlockSize(double Sx, double Sz);

/// <summary>An authored furnishing. Story is the floor it stands on (null: the ground).</summary>
public sealed record PropTemplate(
    string Id, string Kind, string ChunkId, string Label,
    double X, double Z, double Yaw, double UseX, double UseZ,
    BlockSize? Block, double? Servings, double? Story);

public readonly record struct Box(double X, double Z, double Sx, double Sz);

public readonly record struct Tree(double X, double Z, double Scale);

public readonly record struct Spot(double X, double Z);

public readonly record struct Hedge(double X0, double X1, double Z);

public readonly record struct Band(double MinZ, double MaxZ);

/// <summary>
/// layout.ts: Cinder Lane is one continuous neighbourhood. The tables are generated into
/// LayoutData.g.cs by game/tools/gen-sim-data.ts; the functions are ported here.
/// </summary>
public static partial class Layout
{
    public const double CELL = 0.5;

    public static readonly Aabb BOUNDS = new(-46, -32, 140, 36);

    public static readonly Aabb ASPHALT = new(-42, -9.5, 120, -3.18);
    public static readonly Band NORTH_WALK = new(-3.18, -1.0);
    public static readonly Band SOUTH_WALK = new(-10.55, -9.5);
    public static readonly Band NORTH_VERGE = new(-1.0, 0.7);
    public static readonly Band SOUTH_VERGE = new(-11.85, -10.6);

    public const double PLAY_STREAM_RADIUS = 70;
    public const double PLAY_STREAM_MARGIN = 12;

    /// <summary>How far a footprint must stay clear of a wall face.</summary>
    const double WALL_CLEAR = 0.16;

    /// <summary>The authored pieces that stand on the ground story.</summary>
    /// (Derived tables live in a nested class: static initialisers of partial classes across files run in no set order.)
    public static IReadOnlyList<PropTemplate> GROUND_PROPS => Derived.GroundProps;

    /// <summary>
    /// The web build's three flower beds and planter pot on Ash House's front lawn. The lane has no model of them, so there
    /// they are open ground (an id for <c>omitPieces</c>). The curb bin is drawn, and stays.
    /// </summary>
    public const string UNDRAWN = "ash-lawn-undrawn";

    static class Derived
    {
        public static readonly PropTemplate[] GroundProps = PROP_TEMPLATES.Where((prop) => (prop.Story ?? 0) == 0).ToArray();

        public static readonly Box[] SolidFootprints = GroundProps
            .Where((prop) => prop.Block != null)
            .Select((prop) => new Box(prop.X, prop.Z, prop.Block!.Sx, prop.Block.Sz))
            .Concat(ASH_SOLIDS)
            .Concat(Station.Pieces.Select(p => p.Bounds))
            .ToArray();

        /// <summary>The layout piece each solid footprint is (null: one of Ash's extra solids), by index.</summary>
        public static readonly string?[] FootprintIds = GroundProps
            .Where((prop) => prop.Block != null)
            .Select((prop) => (string?)prop.Id)
            .Concat(ASH_SOLIDS.Select((box) => box.X == 6.55 || ASH_FLOWER_BEDS.Any((bed) => bed.X == box.X && bed.Z == box.Z) ? UNDRAWN : null))
            .Concat(Station.Pieces.Select(_ => (string?)null))
            .ToArray();
    }

    /// <summary>
    /// Whether a footprint is skipped: the edited shell carries these pieces of the house itself (moved, cleared
    /// or where they were, <see cref="Builtins"/>), so their baked boxes go.
    /// </summary>
    static bool SkipBox(int i, IReadOnlyCollection<string>? omitPieces) =>
        omitPieces != null && omitPieces.Count > 0 && Derived.FootprintIds[i] is { } id && omitPieces.Contains(id);

    /// <summary>
    /// The baked footprints that touch a rectangle of the ground (city metres), but for <paramref name="omitPieces"/>:
    /// what the walk grid sees and an edited shell does not hold.
    /// </summary>
    public static IEnumerable<Box> FootprintsIn(double minX, double minZ, double maxX, double maxZ, IReadOnlyCollection<string>? omitPieces)
    {
        for (var i = 0; i < Derived.SolidFootprints.Length; i++)
        {
            var box = Derived.SolidFootprints[i];
            if (SkipBox(i, omitPieces) || Derived.FootprintIds[i] == UNDRAWN || box.X + box.Sx / 2 < minX || box.X - box.Sx / 2 > maxX || box.Z + box.Sz / 2 < minZ || box.Z - box.Sz / 2 > maxZ) continue;
            yield return box;
        }
    }

    static double Sign(double value) => value > 0 ? 1 : value < 0 ? -1 : value;

    /// <summary>Slide a footprint out of every wall of its house, toward the room.</summary>
    public static (double X, double Z) SeatFootprint(double x, double z, double sx, double sz, string structureId)
    {
        var cx = x;
        var cz = z;
        var walls = WALLS.Where((wall) => wall.StructureId == structureId && wall.Surface != "hedge").ToArray();
        for (var pass = 0; pass < 6; pass += 1)
        {
            foreach (var wall in walls)
            {
                var hx = (sx + wall.Sx) / 2 + WALL_CLEAR;
                var hz = (sz + wall.Sz) / 2 + WALL_CLEAR;
                var dx = cx - wall.X;
                var dz = cz - wall.Z;
                var overlapX = hx - Math.Abs(dx);
                var overlapZ = hz - Math.Abs(dz);
                if (overlapX <= 0 || overlapZ <= 0) continue;
                if (wall.Sx <= wall.Sz)
                {
                    var buried = Math.Abs(dx) <= wall.Sx / 2 + 0.02;
                    var signX = Sign(dx);
                    var inward = buried
                        ? wall.Facing == "e" ? -1 : wall.Facing == "w" ? 1 : (signX != 0 && !double.IsNaN(signX) ? signX : -1)
                        : (signX != 0 && !double.IsNaN(signX) ? signX : -1);
                    cx += inward * overlapX;
                }
                else
                {
                    var buried = Math.Abs(dz) <= wall.Sz / 2 + 0.02;
                    var signZ = Sign(dz);
                    var inward = buried
                        ? wall.Facing == "n" ? -1 : wall.Facing == "s" ? 1 : (signZ != 0 && !double.IsNaN(signZ) ? signZ : 1)
                        : (signZ != 0 && !double.IsNaN(signZ) ? signZ : 1);
                    cz += inward * overlapZ;
                }
            }
        }
        return (cx, cz);
    }

    static bool CircleHitsFootprint(double x, double z, double radius, Box box)
    {
        var nearestX = Math.Max(box.X - box.Sx / 2, Math.Min(x, box.X + box.Sx / 2));
        var nearestZ = Math.Max(box.Z - box.Sz / 2, Math.Min(z, box.Z + box.Sz / 2));
        var dx = x - nearestX;
        var dz = z - nearestZ;
        return dx * dx + dz * dz <= radius * radius;
    }

    /// <summary>True when a body overlaps a furnishing footprint. Radius 0 is the box itself.</summary>
    public static bool FootprintBlocks(double x, double z, double radius = 0)
    {
        foreach (var box in Derived.SolidFootprints)
        {
            if (radius <= 0)
            {
                if (Math.Abs(x - box.X) <= box.Sx / 2 && Math.Abs(z - box.Z) <= box.Sz / 2) return true;
            }
            else if (CircleHitsFootprint(x, z, radius, box)) return true;
        }
        return false;
    }

    public static Structure? StructureById(string id)
    {
        foreach (var s in STRUCTURES) if (s.Id == id) return s;
        return HomePlots.Find(id);
    }

    public static Chunk? ChunkById(string id)
    {
        if (id == Station.Id) return Station.Chunk;
        foreach (var c in CHUNKS) if (c.Id == id) return c;
        return HomePlots.Find(id) is { } plot ? HomePlots.Chunk(plot) : null;
    }

    public static double DistanceToAabb(double x, double z, Aabb box)
    {
        var dx = x < box.MinX ? box.MinX - x : x > box.MaxX ? x - box.MaxX : 0;
        var dz = z < box.MinZ ? box.MinZ - z : z > box.MaxZ ? z - box.MaxZ : 0;
        return JsMath.Hypot(dx, dz);
    }

    public static Chunk? ChunkContaining(double x, double z)
    {
        if (DistanceToAabb(x, z, Station.Chunk.Bounds) == 0) return Station.Chunk;
        Chunk? best = null;
        var bestArea = double.PositiveInfinity;
        foreach (var chunk in CHUNKS)
        {
            var b = chunk.Bounds;
            if (x >= b.MinX && x <= b.MaxX && z >= b.MinZ && z <= b.MaxZ)
            {
                var area = (b.MaxX - b.MinX) * (b.MaxZ - b.MinZ);
                if (area < bestArea)
                {
                    best = chunk;
                    bestArea = area;
                }
            }
        }
        if (best == null && InsideClosedHouse(x, z) is { } house && HomePlots.Find(house.Id) != null) return HomePlots.Chunk(house);
        return best;
    }

    public static Structure? InsidePavilion(double x, double z)
    {
        foreach (var s in STRUCTURES)
        {
            if (s.Kind != "pavilion") continue;
            if (x > s.MinX && x < s.MaxX && z > s.MinZ && z < s.MaxZ) return s;
        }
        return null;
    }

    public static Structure? InsideClosedHouse(double x, double z)
    {
        foreach (var s in STRUCTURES)
        {
            if (s.Kind != "house") continue;
            if (x > s.MinX + 0.2 && x < s.MaxX - 0.2 && z > s.MinZ + 0.28 && z < s.MaxZ - 0.2) return s;
        }
        if (z <= -12 && x >= 36)
            foreach (var plot in HomePlots.Sites)
                if (x >= plot.MinX && x <= plot.MaxX && z >= plot.MinZ && z <= plot.MaxZ &&
                    Hearth.Core.Building.Occupy.PlateTopAt(x, z, 0) != null) return plot;
        return null;
    }

    public static bool PointBlocked(double x, double z) => PointBlockedExcept(x, z, null);

    static bool CircleHits(double x, double z, double radius, double cx, double cz, double sx, double sz)
    {
        var dx = Math.Max(Math.Abs(x - cx) - sx / 2, 0);
        var dz = Math.Max(Math.Abs(z - cz) - sz / 2, 0);
        return dx * dx + dz * dz <= radius * radius;
    }

    /// <summary>
    /// A coarse grid over the city listing the baked obstacles near each cell, so a body test looks
    /// at the few walls, pieces, trees and lamps near it instead of all of them. Every obstacle is
    /// listed in each cell its box (grown by <see cref="NEAR_REACH"/>) touches, so for any radius up to
    /// that reach the answer is the same as testing every obstacle.
    /// </summary>
    sealed class NearIndex
    {
        public const double CELL = 2;
        public readonly int Cols, Rows;
        public readonly int[][] Walls, Boxes, Trees, Shrubs, Lamps;

        public NearIndex()
        {
            Cols = (int)Math.Ceiling((BOUNDS.MaxX - BOUNDS.MinX) / CELL);
            Rows = (int)Math.Ceiling((BOUNDS.MaxZ - BOUNDS.MinZ) / CELL);
            Walls = Fill(WALLS.Count, i => (WALLS[i].X, WALLS[i].Z, WALLS[i].Sx / 2, WALLS[i].Sz / 2));
            Boxes = Fill(Derived.SolidFootprints.Length, i => (Derived.SolidFootprints[i].X, Derived.SolidFootprints[i].Z, Derived.SolidFootprints[i].Sx / 2, Derived.SolidFootprints[i].Sz / 2));
            Trees = Fill(TREES.Count + 1, i => (TreeAt(i).X, TreeAt(i).Z, 0.32, 0.32));
            Shrubs = Fill(SHRUBS.Count, i => (SHRUBS[i].X, SHRUBS[i].Z, 0.12, 0.12));
            Lamps = Fill(LAMPS.Count, i => (LAMPS[i].X, LAMPS[i].Z, 0.18, 0.18));
        }

        int[][] Fill(int count, Func<int, (double X, double Z, double HalfX, double HalfZ)> box)
        {
            var cells = new List<int>[Cols * Rows];
            for (var i = 0; i < count; i++)
            {
                var (x, z, hx, hz) = box(i);
                var c0 = Math.Max(0, (int)Math.Floor((x - hx - NEAR_REACH - BOUNDS.MinX) / CELL));
                var c1 = Math.Min(Cols - 1, (int)Math.Floor((x + hx + NEAR_REACH - BOUNDS.MinX) / CELL));
                var r0 = Math.Max(0, (int)Math.Floor((z - hz - NEAR_REACH - BOUNDS.MinZ) / CELL));
                var r1 = Math.Min(Rows - 1, (int)Math.Floor((z + hz + NEAR_REACH - BOUNDS.MinZ) / CELL));
                for (var r = r0; r <= r1; r++)
                {
                    for (var c = c0; c <= c1; c++) (cells[r * Cols + c] ??= new List<int>()).Add(i);
                }
            }
            return cells.Select(list => list?.ToArray() ?? Array.Empty<int>()).ToArray();
        }

        /// <summary>The cell of a point inside BOUNDS.</summary>
        public int CellOf(double x, double z)
        {
            var c = Math.Min(Cols - 1, (int)Math.Floor((x - BOUNDS.MinX) / CELL));
            var r = Math.Min(Rows - 1, (int)Math.Floor((z - BOUNDS.MinZ) / CELL));
            return r * Cols + c;
        }
    }

    /// <summary>
    /// The street tree that stood before the door of the Bellows and hid its sign, and where it stands on a lane that has the
    /// club (<see cref="ClubPlan.Stands"/>). In the parity world it is where it was.
    /// </summary>
    public const int MOVED_TREE = 15;
    public static Tree MOVED_TO => Moved.To;

    /// <summary>The trees as they stand on the played lane.</summary>
    public static IReadOnlyList<Tree> LANE_TREES => Moved.Trees;

    // (A class of its own: the layout's data is set up in another file, in no order that can be relied on.)
    static class Moved
    {
        public static readonly Tree To = TREES[MOVED_TREE] with { X = 39.4 };
        public static readonly Tree[] Trees = TREES.Select((tree, i) => i == MOVED_TREE ? To : tree).ToArray();
    }

    /// <summary>The layout's trees, and after them the moved one in its new place; one of the two stands.</summary>
    static Tree TreeAt(int i) => i == TREES.Count ? MOVED_TO : TREES[i];
    static bool TreeStands(int i) => i != MOVED_TREE && i != TREES.Count || i == TREES.Count == ClubPlan.Stands;

    /// <summary>Whether a cell's baked answer may be the moved tree's.</summary>
    internal static bool ByMovedTree(double x, double z) =>
        Math.Abs(z - MOVED_TO.Z) < 1 && (Math.Abs(x - MOVED_TO.X) < 1 || Math.Abs(x - TREES[MOVED_TREE].X) < 1);

    /// <summary>The widest radius the near index answers for; wider tests look at every obstacle.</summary>
    const double NEAR_REACH = 1.0;

    static NearIndex? near;
    static NearIndex Near => near ??= new NearIndex();

    /// <summary>The figure's body overlaps a baked obstacle. Door gaps stay open.</summary>
    public static bool CircleBlocked(double x, double z, double radius, string? structureId = null, IReadOnlyCollection<string>? omitPieces = null, HashSet<string>? structures = null)
    {
        if (radius <= 0) return PointBlockedExcept(x, z, structureId, omitPieces, structures);
        if (x < BOUNDS.MinX || x >= BOUNDS.MaxX || z < BOUNDS.MinZ || z >= BOUNDS.MaxZ) return true;
        if (radius > NEAR_REACH) return CircleBlockedEverywhere(x, z, radius, structureId, omitPieces, structures);
        var index = Near;
        var cell = index.CellOf(x, z);
        var skip = !string.IsNullOrEmpty(structureId);
        foreach (var i in index.Walls[cell])
        {
            var w = WALLS[i];
            if (skip && w.StructureId == structureId || structures?.Contains(w.StructureId) == true) continue;
            if (CircleHits(x, z, radius, w.X, w.Z, w.Sx, w.Sz)) return true;
        }
        foreach (var i in index.Boxes[cell])
        {
            if (SkipBox(i, omitPieces)) continue;
            if (CircleHitsFootprint(x, z, radius, Derived.SolidFootprints[i])) return true;
        }
        foreach (var i in index.Trees[cell])
        {
            if (JsMath.Hypot(x - TreeAt(i).X, z - TreeAt(i).Z) < 0.32 + radius && TreeStands(i)) return true;
        }
        foreach (var i in index.Lamps[cell])
        {
            if (JsMath.Hypot(x - LAMPS[i].X, z - LAMPS[i].Z) < 0.18 + radius) return true;
        }
        return false;
    }

    static bool CircleBlockedEverywhere(double x, double z, double radius, string? structureId, IReadOnlyCollection<string>? omitPieces, HashSet<string>? structures)
    {
        foreach (var w in WALLS)
        {
            if (!string.IsNullOrEmpty(structureId) && w.StructureId == structureId || structures?.Contains(w.StructureId) == true) continue;
            if (CircleHits(x, z, radius, w.X, w.Z, w.Sx, w.Sz)) return true;
        }
        for (var i = 0; i < Derived.SolidFootprints.Length; i++)
        {
            if (!SkipBox(i, omitPieces) && CircleHitsFootprint(x, z, radius, Derived.SolidFootprints[i])) return true;
        }
        for (var i = 0; i <= TREES.Count; i++)
        {
            if (JsMath.Hypot(x - TreeAt(i).X, z - TreeAt(i).Z) < 0.32 + radius && TreeStands(i)) return true;
        }
        foreach (var lamp in LAMPS)
        {
            if (JsMath.Hypot(x - lamp.X, z - lamp.Z) < 0.18 + radius) return true;
        }
        return false;
    }

    /// <summary>Skip adopted structures’ baked walls. The edited shell supplies those instead.</summary>
    public static bool PointBlockedExcept(double x, double z, string? structureId, IReadOnlyCollection<string>? omitPieces = null, HashSet<string>? structures = null)
    {
        if (x < BOUNDS.MinX || x >= BOUNDS.MaxX || z < BOUNDS.MinZ || z >= BOUNDS.MaxZ) return true;
        var index = Near;
        var cell = index.CellOf(x, z);
        var skip = !string.IsNullOrEmpty(structureId);
        foreach (var i in index.Walls[cell])
        {
            var w = WALLS[i];
            if (skip && w.StructureId == structureId || structures?.Contains(w.StructureId) == true) continue;
            if (Math.Abs(x - w.X) <= w.Sx / 2 && Math.Abs(z - w.Z) <= w.Sz / 2) return true;
        }
        foreach (var i in index.Boxes[cell])
        {
            if (SkipBox(i, omitPieces)) continue;
            var box = Derived.SolidFootprints[i];
            if (Math.Abs(x - box.X) <= box.Sx / 2 && Math.Abs(z - box.Z) <= box.Sz / 2) return true;
        }
        foreach (var i in index.Trees[cell])
        {
            if (JsMath.Hypot(x - TreeAt(i).X, z - TreeAt(i).Z) < 0.32 && TreeStands(i)) return true;
        }
        foreach (var i in index.Shrubs[cell])
        {
            if (JsMath.Hypot(x - SHRUBS[i].X, z - SHRUBS[i].Z) < 0.12) return true;
        }
        foreach (var i in index.Lamps[cell])
        {
            if (JsMath.Hypot(x - LAMPS[i].X, z - LAMPS[i].Z) < 0.18) return true;
        }
        return false;
    }
}
