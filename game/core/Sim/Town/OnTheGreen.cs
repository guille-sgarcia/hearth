using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// One thing a happening puts on the ground: the middle of its foot in the city, its turn (its front is local +z), and
/// what it takes up from there, to either side, behind and in front.
/// </summary>
public readonly record struct Standing(double X, double Z, double Yaw, double HalfWidth, double Back, double Front)
{
    /// <summary>A point given from its middle, in the city.</summary>
    public Vec2 At(double x, double z)
    {
        var (s, c) = (JsTrig.Sin(Yaw), JsTrig.Cos(Yaw));
        return new(X + x * c + z * s, Z - x * s + z * c);
    }
}

/// <summary>
/// Where the stalls of a market or a cider afternoon stand, the beds of a planting day, a picnic's blankets with
/// their hampers, the bonfire's ring of stones and the lantern posts. The view draws them from here and people walk round them from here, so what is seen and what is solid
/// are the same thing.
/// </summary>
public static class OnTheGreen
{
    /// <summary>The nearest anybody stands to one: a body's own room.</summary>
    const double ROOM = Grid.BODY_RADIUS;

    static readonly List<Standing> NONE = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, List<Standing>> TOLD = new();

    /// <summary>What is solid of what a happening puts up: its stalls, its beds, its hampers, its fire, its lantern posts.</summary>
    public static List<Standing> For(string kind, double x, double z, double radius, bool covered) => kind switch
    {
        // (Posts and counter, not the awning overhead.)
        "cider" => new() { Stall(x, z, 0) },
        "market" => Stalls(x, z, radius, covered),
        "planting" => Beds(x, z, covered),
        "picnic" => Blankets(x, z, covered).ConvertAll(Hamper),
        // (Under the pavilion there are lanterns instead of a fire.)
        "bonfire" => covered ? Posts(x, z, radius, 4, covered) : new() { new(x, z, 0, 0.68, -0.68, 0.68) },
        "lanterns" => Posts(x, z, radius, 6, covered),
        _ => NONE,
    };

    public static List<Standing> For(TownEvent item) => For(item.Kind, item.X, item.Z, item.Radius, item.Covered);

    static Standing Stall(double x, double z, double yaw) => new(x, z, yaw, 0.9, -0.34, 0.64);

    /// <summary>In a ring, each facing the middle. Under the pavilion there are two, across from each other, clear of the cafe counter.</summary>
    static List<Standing> Stalls(double x, double z, double radius, bool covered)
    {
        var count = covered ? 2 : 3;
        var ring = Math.Min(2.6, radius * 0.62);
        var stalls = new List<Standing>(count);
        for (var i = 0; i < count; i++)
        {
            var angle = i * Math.PI * 2 / count + (covered ? Math.PI / 2 : 0.17);
            stalls.Add(Stall(x + JsTrig.Sin(angle) * ring, z + JsTrig.Cos(angle) * ring, angle + Math.PI));
        }
        return stalls;
    }

    /// <summary>Raised beds, clear of the pine to the north-east, with room to kneel on both sides of each.</summary>
    static List<Standing> Beds(double x, double z, bool covered)
    {
        Standing Bed(double dx, double dz, double yaw) => new(x + dx, z + dz, yaw, 0.8, -0.4, 0.4);
        return covered
            ? new() { Bed(-1.0, -1.1, 0), Bed(1.0, 1.1, Math.PI) }
            : new() { Bed(-2.5, -1.2, 0), Bed(-0.6, -1.2, Math.PI), Bed(0.9, 1.3, 0.12) };
    }

    /// <summary>A picnic's blankets, the pine in the gap between two, or under the pavilion the way to the counter. They are for standing and sitting on: only the <see cref="Hamper"/> is solid.</summary>
    public static List<Standing> Blankets(double x, double z, bool covered)
    {
        var (ring, first) = covered ? (1.9, Math.PI / 4) : (2.4, 1.4);
        return Enumerable.Range(0, 4).Select((i) => i * Math.PI / 2 + first)
            .Select((angle) => new Standing(x + JsTrig.Sin(angle) * ring, z + JsTrig.Cos(angle) * ring, angle, 0.65, -0.5, 0.5)).ToList();
    }

    /// <summary>The hamper on a blanket, where the model has it.</summary>
    static Standing Hamper(Standing blanket)
    {
        var at = blanket.At(0.30, 0.10);
        return new(at.X, at.Z, blanket.Yaw + 0.35, 0.17, -0.13, 0.13);
    }

    /// <summary>Lantern posts in a ring, each facing the middle. Under the pavilion the ring is turned, to leave the cafe counter free.</summary>
    static List<Standing> Posts(double x, double z, double radius, int count, bool covered)
    {
        var ring = Math.Min(2.4, radius * 0.7);
        return Enumerable.Range(0, count).Select((i) => (i + (covered ? 0.5 : 0)) * Math.PI * 2 / count)
            .Select((angle) => new Standing(x + JsTrig.Sin(angle) * ring, z + JsTrig.Cos(angle) * ring, angle + Math.PI, 0.08, -0.08, 0.08)).ToList();
    }

    /// <summary>How far a point is from a thing's footprint: 0 inside it.</summary>
    public static double Distance(Standing thing, double x, double z)
    {
        var (dx, dz) = (x - thing.X, z - thing.Z);
        var (s, c) = (JsTrig.Sin(thing.Yaw), JsTrig.Cos(thing.Yaw));
        var across = Math.Max(0, Math.Abs(dx * c - dz * s) - thing.HalfWidth);
        var along = dx * s + dz * c;
        return Math.Sqrt(across * across + Math.Pow(Math.Max(0, Math.Max(thing.Back - along, along - thing.Front)), 2));
    }

    /// <summary>Whether somebody standing here would be in one of this happening's things, put up yet or not.</summary>
    public static bool Takes(TownEvent item, double x, double z)
    {
        foreach (var thing in For(item)) if (Distance(thing, x, z) < ROOM) return true;
        return false;
    }

    /// <summary>Open ground in front of what there is, for when nothing on the ring is free.</summary>
    public static Spot InFront(TownEvent item, double inner) =>
        item.Kind == "cider" ? new Spot(item.X, item.Z + 1.44) : new Spot(item.X + inner, item.Z);

    /// <summary>The places to plant from: two on either side of each bed, within reach of the soil.</summary>
    public static List<Spot> Places(TownEvent item)
    {
        var places = new List<Spot>();
        // (A class has its desks.)
        if (item.Kind == "school") foreach (var (x, z) in WorkSpots.Seats()) places.Add(new Spot(x, z));
        if (item.Kind != "planting") return places;
        foreach (var bed in For(item))
            foreach (var z in new[] { bed.Front + ROOM + 0.04, bed.Back - ROOM - 0.04 })
                foreach (var x in new[] { -0.4, 0.4 })
                {
                    var at = bed.At(x, z);
                    places.Add(new Spot(at.X, at.Z));
                }
        return places;
    }

    /// <summary>What somebody there turns to: the bed they plant in, or else the middle.</summary>
    public static Spot Faces(TownEvent item, double x, double z)
    {
        if (item.Kind != "planting") return new Spot(item.X, item.Z);
        var bed = For(item).MinBy((thing) => Distance(thing, x, z));
        // (Straight across at the soil, not slantwise at its middle.)
        var along = (x - bed.X) * JsTrig.Cos(bed.Yaw) - (z - bed.Z) * JsTrig.Sin(bed.Yaw);
        var at = bed.At(Math.Clamp(along, -0.6, 0.6), 0);
        return new Spot(at.X, at.Z);
    }

    /// <summary>The turn of somebody standing there.</summary>
    public static double Turned(TownEvent item, double x, double z)
    {
        var toward = Faces(item, x, z);
        return JsTrig.Atan2(toward.X - x, toward.Z - z);
    }

    /// <summary>The footprint as solid ground: strips side by side, so that the corners are nearly square.</summary>
    static IEnumerable<SolidSpan> Solid(Standing thing)
    {
        var strips = (int)Math.Ceiling((thing.Front - thing.Back) / 0.33);
        var strip = (thing.Front - thing.Back) / strips;
        for (var i = 0; i < strips; i++)
        {
            var z = thing.Back + strip * (i + 0.5);
            yield return new SolidSpan(0, thing.At(strip / 2 - thing.HalfWidth, z), thing.At(thing.HalfWidth - strip / 2, z), strip);
        }
    }

    /// <summary>
    /// Make the things that stand there now part of the ground people walk on, and take away those that are not. Whoever is on
    /// the spot when one goes up, or was saved standing in one, steps out of it. Asked before every step; it costs
    /// something only when a happening opens or packs up.
    /// </summary>
    internal static void Publish(World world)
    {
        List<Standing>? up = null;
        if (world.Town is { } town)
            foreach (var item in town.Events)
                if (item.State == "on" && For(item) is { Count: > 0 } things) (up ??= new()).AddRange(things);
        up ??= NONE;
        if (!Occupy.WalkField().Standing.SequenceEqual(up)) Occupy.PutUp(up, up.SelectMany(Solid).ToList());
        // (By what this lane has been told, and not by what stood on the ground before: a game loaded in the middle of a market finds the stalls up, as they were when it
        // was saved. Its people had walked round them already, and nobody is sent another way for it, or the loaded game went on differently from the one that was saved.)
        var known = TOLD.TryGetValue(world, out var was);
        if (known && was!.SequenceEqual(up)) return;
        TOLD.AddOrUpdate(world, up);
        if (up.Count > 0) Actions.StepOut(world, up, walks: known);
    }
}

public static partial class Actions
{
    /// <summary>Everybody in something that has just gone up moves to the nearest clear ground, and walks that led through one go round it.</summary>
    /// <param name="walks">Walks are sent round it too (not in a game just loaded: theirs were, when it went up).</param>
    internal static void StepOut(World world, List<Standing> up, bool walks = true)
    {
        foreach (var agent in world.Agents)
        {
            if (StoryOf(agent) != 0) continue;
            // (Nearer than this only if they were there first: a walk may brush past, and loading a save then must not move them.)
            if (up.Exists((thing) => OnTheGreen.Distance(thing, agent.X, agent.Z) < 0.2) && ClearSpot(world, agent, agent.X, agent.Z, 0) is { } clear)
                (agent.X, agent.Z) = (clear.X, clear.Z);
            if (!walks || PostureOf(agent) is not { Type: "go", Waypoints: { Count: > 0 } route } walk) continue;
            // Bound for a point inside one: aim beside it, or they press against it until they give up.
            var goal = route[^1];
            if ((goal.Story ?? 0) == 0 && up.Exists((thing) => OnTheGreen.Distance(thing, goal.X, goal.Z) < 0.2) && ClearSpot(world, agent, goal.X, goal.Z, 0) is { } beside)
            {
                route[^1] = new Waypoint(beside.X, beside.Z, goal.Story);
                ReplanAround(world, agent, walk);
                continue;
            }
            var (x, z) = (agent.X, agent.Z);
            foreach (var point in route)
            {
                if ((point.Story ?? 0) != 0) break;
                if (Crosses(up, x, z, point.X, point.Z))
                {
                    ReplanAround(world, agent, walk);
                    break;
                }
                (x, z) = (point.X, point.Z);
            }
        }
    }

    static bool Crosses(List<Standing> up, double ax, double az, double bx, double bz)
    {
        var slices = Math.Max(1, Math.Ceiling(JsMath.Hypot(bx - ax, bz - az) / 0.1));
        for (var i = 0; i <= slices; i++)
        {
            var (x, z) = (ax + (bx - ax) * i / slices, az + (bz - az) * i / slices);
            if (up.Exists((thing) => OnTheGreen.Distance(thing, x, z) <= 0)) return true;
        }
        return false;
    }
}
