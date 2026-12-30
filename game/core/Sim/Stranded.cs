using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Hearth.Core.Building;

namespace Hearth.Core.Sim;

/// <summary>Last resort for old saves and changed surroundings. A refused destination
/// alone is never a reason to move someone. They must have stayed put and lost
/// their own way out. No route search runs in the normal per-step loop.</summary>
public static class Stranded
{
    sealed class Watch
    {
        public double X, Z, Story, Since;
        public int Failures;
    }

    sealed class Record
    {
        public int Count;
        public readonly Dictionary<string, (double X, double Z, double Time)> Last = new();
        public readonly Dictionary<Agent, Watch> Attempts = new();
    }

    static readonly ConditionalWeakTable<World, Record> records = new();
    public static int Recoveries(World world) => records.TryGetValue(world, out var log) ? log.Count : 0;

    internal static void Failed(World world, Agent a)
    {
        if (!Rhythm.On(world)) return;
        var attempts = records.GetOrCreateValue(world).Attempts;
        if (!attempts.TryGetValue(a, out var watch))
            attempts[a] = watch = new Watch { X = a.X, Z = a.Z, Story = a.Story ?? 0, Since = Life.Now(world) };
        watch.Failures++;
    }

    internal static void Check(World world)
    {
        if (!Rhythm.On(world)) return;
        var log = records.GetOrCreateValue(world);
        var now = Life.Now(world);
        foreach (var a in world.Agents)
        {
            var story = a.Story ?? 0;
            if (a.Action?.Type is not (null or "go") ||
                log.Attempts.TryGetValue(a, out var previous) && (previous.Story != story ||
                    Math.Abs(a.X - previous.X) + Math.Abs(a.Z - previous.Z) > 1.5))
            {
                log.Attempts.Remove(a);
                continue;
            }
            if (!log.Attempts.TryGetValue(a, out var watch))
            {
                if (story == 0 && !Grid.BodyBlocked(a.X, a.Z, Grid.PINCH_RADIUS) && a.Needs.Hunger > 25) continue;
                log.Attempts[a] = new Watch { X = a.X, Z = a.Z, Story = story, Since = now };
                continue;
            }
            if (now - watch.Since < 45) continue;
            log.Attempts.Remove(a);
            var blocked = Grid.BodyBlocked(a.X, a.Z, Grid.PINCH_RADIUS, story);
            if (!blocked && watch.Failures < 2 && a.Needs.Hunger > 25) continue;
            var house = Layout.InsideClosedHouse(a.X, a.Z);
            IReach? map = null;
            if (house != null)
            {
                var model = world.Buildings.GetValueOrDefault(house.Id) ?? BuildLife.ShellFor(world, a.HouseholdId, house.Id);
                map = BuildLife.HouseReach(model);
            }
            if (!blocked && (map?.Has(a.X, a.Z, story) ?? story == 0)) continue;
            // If the nearest cell led right back into this corner, use
            // open ground outside the house, clear of the stair and door.
            (double X, double Z, double Story)? best = null;
            if (log.Last.TryGetValue(a.Id, out var last) && now - last.Time < 360 &&
                Geom.Dist(new(a.X, a.Z), new(last.X, last.Z)) < 3 &&
                Households.DoorStep(house?.Id ?? a.HomeChunkId) is { } door &&
                Actions.ClearSpot(world, a, door.X, door.Z, 0) is { } clear)
                best = (clear.X, clear.Z, 0);
            best ??= Nearest(world, a, story, map);
            if (best == null && story != 0) best = Nearest(world, a, 0, map);
            if (best is not { } spot) continue;
            log.Last[a.Id] = (a.X, a.Z, now);
            Actions.CancelAction(world, a);
            (a.X, a.Z, a.Story) = spot;
            a.ThinkAt = now;
            log.Count++;
        }
    }

    static (double X, double Z, double Story)? Nearest(World world, Agent a, double story, IReach? map)
    {
        var (cx, cz) = Grid.CellOf(a.X, a.Z);
        double distance = double.PositiveInfinity;
        (double, double, double)? best = null;
        for (int ring = 0; ring <= 32 && ring * Layout.CELL <= distance + Layout.CELL; ring++)
        for (var dx = -ring; dx <= ring; dx++)
        for (var dz = -ring; dz <= ring; dz++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            var p = Grid.CellCenter(cx + dx, cz + dz);
            var d = Geom.Dist(p, new Vec2(a.X, a.Z));
            if (d >= distance || map?.Has(p.X, p.Z, story) == false ||
                Grid.BodyBlocked(p.X, p.Z, Grid.BODY_RADIUS, story) || Occupy.OnStair(p, story) != null) continue;
            if (world.Agents.Exists(other => a != other && (other.Story ?? 0) == story &&
                Geom.Dist(p, new Vec2(other.X, other.Z)) < Bodies.BodyClearance(a.Appearance, other.Appearance))) continue;
            distance = d;
            best = (p.X, p.Z, story);
        }
        return best;
    }
}
