using System.Collections.Generic;
using Hearth.Core.Sim;

namespace Hearth.Core.View.Flora;

/// <summary>
/// Where nothing may grow: the road and its walks, the houses and shops, the way to every door, the Green's paving,
/// and whatever stands on the ground. Read from the sim's own layout, so a walker's way is a plant's bound.
/// </summary>
public sealed class FloraGround
{
    /// <summary>Half the width of the way kept clear to a door.</summary>
    public const double DoorWay = 1.0;
    /// <summary>The Green's painted paving (the lane's ground sheet).</summary>
    public static readonly Patch Paving = new(18, 2.9, 36, 18.1);
    /// <summary>The road with both walks, the whole length of the lane and past its ends.</summary>
    public static readonly Patch Street = new(-60, Layout.SOUTH_WALK.MinZ, 150, Layout.NORTH_WALK.MaxZ);

    /// <summary>Walls and paving: nothing roots here.</summary>
    public IReadOnlyList<Patch> Built => _built;
    /// <summary>The ways to the doors.</summary>
    public IReadOnlyList<Patch> Ways => _ways;

    readonly List<Patch> _built = new();
    readonly List<Patch> _ways = new();
    /// <summary>Lamp posts, furniture and fires.</summary>
    readonly List<(double X, double Z, double R)> _things = new();

    public FloraGround()
    {
        _built.Add(Street);
        _built.Add(Paving);
        foreach (var s in Layout.STRUCTURES)
        {
            // (The foundations stand 0.23 m out from the walls.)
            _built.Add(new Patch(s.MinX - 0.25, s.MinZ - 0.25, s.MaxX + 0.25, s.MaxZ + 0.25));
            if (s.DoorX is not { } door) continue;
            _ways.Add(s.MinZ > 0
                ? new Patch(door - DoorWay, Layout.NORTH_WALK.MaxZ, door + DoorWay, s.MinZ)
                : new Patch(door - DoorWay, s.MaxZ, door + DoorWay, Layout.SOUTH_WALK.MinZ));
        }
        // (The Green's own path up from the walk.)
        _ways.Add(new Patch(24.6, Layout.NORTH_WALK.MaxZ, 26.8, 6.2));
        foreach (var site in Workplaces.WORK_SITES)
        {
            _built.Add(new Patch(site.MinX - 0.3, site.MinZ - 0.35, site.MaxX + 0.3, site.MaxZ + 0.3));
            _ways.Add(new Patch(site.DoorX - 1.2, Layout.NORTH_WALK.MaxZ, site.DoorX + 1.2, site.MinZ));
        }
        // (The Bellows stands on the lane alone, and so does this garden.)
        _built.Add(new Patch(ClubPlan.MinX - 0.3, ClubPlan.MinZ - 0.35, ClubPlan.MaxX + 0.3, ClubPlan.MaxZ + 0.3));
        _ways.Add(new Patch(ClubPlan.DoorX - 1.2, Layout.NORTH_WALK.MaxZ, ClubPlan.DoorX + 1.2, ClubPlan.MinZ));
        foreach (var lamp in Layout.LAMPS) _things.Add((lamp.X, lamp.Z, 0.3));
        foreach (var box in Layout.FootprintsIn(-1000, -1000, 1000, 1000, null))
            _built.Add(new Patch(box.X - box.Sx / 2 - 0.05, box.Z - box.Sz / 2 - 0.05, box.X + box.Sx / 2 + 0.05, box.Z + box.Sz / 2 + 0.05));
        // Where people sit and stand at what is out of doors.
        foreach (var prop in Layout.GROUND_PROPS)
            if (!Indoors(prop.UseX, prop.UseZ)) _things.Add((prop.UseX, prop.UseZ, 0.45));
        _things.Add((Happenings.BONFIRE.X, Happenings.BONFIRE.Z, 2.2));
    }

    static bool Indoors(double x, double z)
    {
        foreach (var s in Layout.STRUCTURES) if (x > s.MinX && x < s.MaxX && z > s.MinZ && z < s.MaxZ) return true;
        foreach (var s in Workplaces.WORK_SITES) if (x > s.MinX && x < s.MaxX && z > s.MinZ && z < s.MaxZ) return true;
        return false;
    }

    /// <summary>Whether something <paramref name="radius"/> across its half would stand on a wall, a way or a thing.</summary>
    public bool Taken(double x, double z, double radius)
    {
        foreach (var p in _built) if (p.Holds(x, z, radius)) return true;
        foreach (var p in _ways) if (p.Holds(x, z, radius)) return true;
        foreach (var (tx, tz, r) in _things)
        {
            double dx = x - tx, dz = z - tz, d = r + radius;
            if (dx * dx + dz * dz < d * d) return true;
        }
        return false;
    }

    const double RoadZ = -6.34;

    /// <summary>
    /// How far a point is from the middle of the road, the whole way: straight past the houses, then bent up behind the shore
    /// at one end and away into the hills at the other (as the drawn land has it).
    /// </summary>
    public static double ToRoad(double x, double z)
    {
        if (x > 136)
        {
            var cz = RoadZ + 30;
            return z > cz ? System.Math.Abs(166 - x) : System.Math.Abs(30 - System.Math.Sqrt((x - 136) * (x - 136) + (z - cz) * (z - cz)));
        }
        if (x < -58)
        {
            var cz = RoadZ - 80;
            return z < cz ? System.Math.Abs(-138 - x) : System.Math.Abs(System.Math.Sqrt((x + 58) * (x + 58) + (z - cz) * (z - cz)) - 80);
        }
        return System.Math.Abs(z - RoadZ);
    }

    /// <summary>How far a point is from the nearest wall of a house or shop.</summary>
    public static double ToWall(double x, double z)
    {
        var best = double.MaxValue;
        void Try(double minX, double minZ, double maxX, double maxZ)
        {
            var dx = System.Math.Max(System.Math.Max(minX - x, x - maxX), 0);
            var dz = System.Math.Max(System.Math.Max(minZ - z, z - maxZ), 0);
            best = System.Math.Min(best, System.Math.Sqrt(dx * dx + dz * dz));
        }
        foreach (var s in Layout.STRUCTURES) Try(s.MinX, s.MinZ, s.MaxX, s.MaxZ);
        foreach (var s in Workplaces.WORK_SITES) Try(s.MinX, s.MinZ, s.MaxX, s.MaxZ);
        return best;
    }
}
