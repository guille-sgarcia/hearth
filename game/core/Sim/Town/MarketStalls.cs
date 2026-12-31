using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>One market stall: the middle of its frame in the city, and its turn (its counter faces local +z).</summary>
public readonly record struct MarketStall(double X, double Z, double Yaw);

/// <summary>
/// Where the stalls of a market or a cider afternoon stand. The view draws them from here and people walk round them
/// from here, so what is seen and what is solid are the same thing.
/// </summary>
public static class MarketStalls
{
    /// <summary>What a stall takes up on the ground, from its middle: posts and counter, not the awning overhead.</summary>
    public const double HALF_WIDTH = 0.9, BACK = -0.34, FRONT = 0.64;

    /// <summary>The nearest anybody stands to one: a body's own room.</summary>
    const double ROOM = Grid.BODY_RADIUS;

    static readonly List<MarketStall> NONE = new();

    /// <summary>The stalls a happening puts up, each facing its middle. Under the pavilion there are two, across from each other, clear of the cafe counter.</summary>
    public static List<MarketStall> For(string kind, double x, double z, double radius, bool covered)
    {
        if (kind == "cider") return new() { new(x, z, 0) };
        if (kind != "market") return NONE;
        var count = covered ? 2 : 3;
        var ring = Math.Min(2.6, radius * 0.62);
        var stalls = new List<MarketStall>(count);
        for (var i = 0; i < count; i++)
        {
            var angle = i * Math.PI * 2 / count + (covered ? Math.PI / 2 : 0.17);
            stalls.Add(new(x + JsTrig.Sin(angle) * ring, z + JsTrig.Cos(angle) * ring, angle + Math.PI));
        }
        return stalls;
    }

    public static List<MarketStall> For(TownEvent item) => For(item.Kind, item.X, item.Z, item.Radius, item.Covered);

    /// <summary>How far a point is from a stall's footprint: 0 inside it.</summary>
    public static double Distance(MarketStall stall, double x, double z)
    {
        var (dx, dz) = (x - stall.X, z - stall.Z);
        var (s, c) = (JsTrig.Sin(stall.Yaw), JsTrig.Cos(stall.Yaw));
        var across = Math.Max(0, Math.Abs(dx * c - dz * s) - HALF_WIDTH);
        var along = dx * s + dz * c;
        return Math.Sqrt(across * across + Math.Pow(Math.Max(0, Math.Max(BACK - along, along - FRONT)), 2));
    }

    /// <summary>Whether somebody standing here would be in one of this happening's stalls, put up yet or not.</summary>
    public static bool Takes(TownEvent item, double x, double z)
    {
        foreach (var stall in For(item)) if (Distance(stall, x, z) < ROOM) return true;
        return false;
    }

    /// <summary>Open ground in front of the counters, for when nothing on the ring is free.</summary>
    public static Spot InFront(TownEvent item, double inner) =>
        item.Kind == "cider" ? new Spot(item.X, item.Z + FRONT + 0.8) : new Spot(item.X + inner, item.Z);

    /// <summary>The footprint as solid ground: three strips side by side, so that the corners are nearly square.</summary>
    static IEnumerable<SolidSpan> Solid(MarketStall stall)
    {
        const double strip = (FRONT - BACK) / 3;
        var (s, c) = (JsTrig.Sin(stall.Yaw), JsTrig.Cos(stall.Yaw));
        Vec2 At(double x, double z) => new(stall.X + x * c + z * s, stall.Z - x * s + z * c);
        for (var i = 0; i < 3; i++)
        {
            var z = BACK + strip * (i + 0.5);
            yield return new SolidSpan(0, At(strip / 2 - HALF_WIDTH, z), At(HALF_WIDTH - strip / 2, z), strip);
        }
    }

    /// <summary>
    /// Make the stalls that are up now part of the ground people walk on, and take away those that are not. Whoever is on
    /// the spot when one goes up, or was saved standing in one, steps out of it. Asked before every step; it costs
    /// something only when a market opens or packs up.
    /// </summary>
    internal static void Publish(World world)
    {
        List<MarketStall>? up = null;
        if (world.Town is { } town)
            foreach (var item in town.Events)
                if (item.State == "on" && (item.Kind is "market" or "cider")) (up ??= new()).AddRange(For(item));
        up ??= NONE;
        if (Occupy.WalkField().Stalls.SequenceEqual(up)) return;
        Occupy.PutUpStalls(up, up.SelectMany(Solid).ToList());
        if (up.Count > 0) Actions.StepOutOfStalls(world, up);
    }
}

public static partial class Actions
{
    /// <summary>Everybody in a stall that has just gone up moves to the nearest clear ground, and walks that led through one go round it.</summary>
    internal static void StepOutOfStalls(World world, List<MarketStall> up)
    {
        foreach (var agent in world.Agents)
        {
            if (StoryOf(agent) != 0) continue;
            // (Nearer than this only if they were there first: a walk may brush past a stall, and loading a save then must not move them.)
            if (up.Exists((stall) => MarketStalls.Distance(stall, agent.X, agent.Z) < 0.2) && ClearSpot(world, agent, agent.X, agent.Z, 0) is { } clear)
                (agent.X, agent.Z) = (clear.X, clear.Z);
            if (PostureOf(agent) is not { Type: "go", Waypoints: { Count: > 0 } route } walk) continue;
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

    static bool Crosses(List<MarketStall> up, double ax, double az, double bx, double bz)
    {
        var slices = Math.Max(1, Math.Ceiling(JsMath.Hypot(bx - ax, bz - az) / 0.1));
        for (var i = 0; i <= slices; i++)
        {
            var (x, z) = (ax + (bx - ax) * i / slices, az + (bz - az) * i / slices);
            if (up.Exists((stall) => MarketStalls.Distance(stall, x, z) <= 0)) return true;
        }
        return false;
    }
}
