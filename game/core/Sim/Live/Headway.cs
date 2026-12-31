using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>How a walk is getting on (<see cref="Headway"/>). Saved with the walker's life, so a loaded day gives up when the saved one would.</summary>
public sealed class WalkWatch : JsObject
{
    /// <summary>What they are after, by <see cref="Headway.KeyOf"/>.</summary>
    public string Key { get; set; } = "";
    /// <summary>The least way left to it so far, and the most since then (a new route may go round).</summary>
    public double Left { get; set; }
    public double Round { get; set; }
    /// <summary>Minutes walked since the way left was last at its least.</summary>
    public double Lost { get; set; }
    /// <summary>The spot they last got away from, and minutes walked, after anything at all, without leaving it again.</summary>
    public double X { get; set; }
    public double Z { get; set; }
    public double Story { get; set; }
    public double Pressed { get; set; }
}

/// <summary>
/// The net under every walk on the lane. A walk gives up by itself after some seconds without getting nearer, but whoever
/// gave up may choose the same thing again, for hours. Counted here across all of that, once a sim minute: whoever walks and
/// gets nowhere for a while lets that errand go and leaves it out of what they choose from for some time. Nobody is moved.
/// Each use says there is a fault somewhere else, so each is noted (<see cref="UsesOf"/>) and the soak lists them.
/// </summary>
public static class Headway
{
    /// <summary>Sim minutes of walking without headway before an errand is let go: longer than one walk's own patience (twelve), so the walk gives up first.</summary>
    public const double PATIENCE = 15;
    /// <summary>Sim minutes a thing, a visit or a happening is left alone after that; a person or a workplace, less.</summary>
    public const double AVOID = 120, AVOID_SHORT = 30;
    /// <summary>Metres that count as having got somewhere.</summary>
    const double AWAY = 1, NEARER = 0.25;
    /// <summary>Metres walked in a sim minute, at the fastest pace.</summary>
    const double PER_MINUTE = 1;

    /// <summary>One use of the net.</summary>
    public sealed record Use(double Day, double Minute, string Who, string Key, double X, double Z, double Story, string Why)
    {
        public override string ToString() => FormattableString.Invariant($"day {Day:0} {Time.FormatClock(Minute)} {Who} let go of {Key} at {X:0.00},{Z:0.00} s{Story:0}: {Why}");
    }

    static readonly ConditionalWeakTable<World, List<Use>> USES = new();

    /// <summary>Every use of the net in this world since it was made or loaded (the last 200).</summary>
    public static IReadOnlyList<Use> UsesOf(World world) => USES.TryGetValue(world, out var list) ? list : Array.Empty<Use>();

    /// <summary>What a walk is for: a piece, a person, a household, a workplace, home, or a happening by its walk's label. Null for a stroll.</summary>
    static string? KeyOf(Followup next) =>
        next.ObjectId ?? next.PartnerId ?? next.HostHouseholdId ?? next.WorkplaceId ?? (next.Aim is { } aim ? aim.WorkplaceId ?? aim.Place : null) ?? next.Label;

    static string? KeyOf(World world, Intent intent)
    {
        if (intent.OfferId == Makeshift.FLOOR_ID) return Actions.HOME_TO_SLEEP;
        if (intent.OfferId == Actions.WAIT_FOR_KITCHEN) return Actions.WAIT_FOR_KITCHEN;
        if (intent.OfferId == "day-walk") return Actions.GREEN_WALK;
        if (intent.OfferId == Club.GO_ID) return Club.GO;
        if (intent.OfferId == Club.WAIT_ID) return Club.WAIT;
        if (intent.Type == "study") return Study.TRAINING_ROOM_OBJECT;
        if (intent.Type == "tend") return LaneShop.LANE_SHOP_ID;
        return intent.ObjectId ?? intent.PartnerId ?? intent.HostHouseholdId ?? intent.WorkplaceId ??
            (intent.EventId is { } id && Happenings.EventById(world, id) is { } item ? $"To {Happenings.Named(world, item)}" : null);
    }

    /// <summary>Let go of lately for getting nowhere.</summary>
    public static bool Avoids(World world, Agent agent, string? key) =>
        key != null && agent.Life?.Avoid is { } avoid && avoid.TryGetValue(key, out var until) && Life.Now(world) < until;

    public static bool Avoids(World world, Agent agent, Intent intent)
    {
        if (agent.Life?.Avoid == null) return false;
        if (Avoids(world, agent, KeyOf(world, intent))) return true;
        // A house party can start with a failed walk to the host's front door.
        return intent.EventId is { } id && Happenings.EventById(world, id) is { } item &&
            world.Households.Any(h => h.HomeChunkId == item.Venue && h.Id != agent.HouseholdId && Avoids(world, agent, h.Id));
    }

    /// <summary>Once a sim minute.</summary>
    public static void Tick(World world)
    {
        if (!Rhythm.On(world)) return;
        foreach (var agent in world.Agents)
        {
            if (agent.Life is not { } life) continue;
            var walk = agent.Channels?.Posture ?? agent.Action;
            if ((walk == null || walk.Type == "go") && Grid.BodyBlocked(agent.X, agent.Z, 0.02, agent.Story ?? 0))
                Actions.StepClear(world, agent);
            if (agent.Role == "player" && !Autonomy.PlayingSelf(agent))
            {
                life.Walk = null;
                continue;
            }
            if (walk?.Type != "go")
            {
                // (Nothing in hand between two tries does not count as getting somewhere; doing something does.)
                if (walk != null) life.Walk = null;
                continue;
            }
            if (walk.Waypoints is not { Count: > 0 } way || KeyOf(walk.Next!) is not { } key) continue;
            var left = JsMath.Hypot(way[0].X - agent.X, way[0].Z - agent.Z);
            for (var i = 1; i < way.Count; i++) left += JsMath.Hypot(way[i].X - way[i - 1].X, way[i].Z - way[i - 1].Z);
            var story = agent.Story ?? 0;
            var watch = life.Walk ??= new WalkWatch { X = agent.X, Z = agent.Z, Story = story };
            if (watch.Key != key || left < watch.Left - NEARER) (watch.Key, watch.Left, watch.Round, watch.Lost) = (key, left, left, 0);
            else (watch.Round, watch.Lost) = (Math.Max(watch.Round, left), watch.Lost + 1);
            if (watch.Story != story || JsMath.Hypot(watch.X - agent.X, watch.Z - agent.Z) > AWAY) (watch.X, watch.Z, watch.Story, watch.Pressed) = (agent.X, agent.Z, story, 0);
            else watch.Pressed += 1;
            var pressed = watch.Pressed >= PATIENCE;
            // (Sent another way round, they first walk back what that adds.)
            // Someone walked after goes on moving: how often they are followed is counted elsewhere (Live.CHASE_TRIES).
            if (!pressed && (walk.Next!.PartnerId != null || watch.Lost < PATIENCE + (watch.Round - watch.Left) / PER_MINUTE)) continue;
            var why = pressed ? FormattableString.Invariant($"{watch.Pressed:0} min walking on the spot") : FormattableString.Invariant($"{watch.Lost:0} min and no nearer than {watch.Left:0.0} m");
            LetGo(world, agent, walk, key, why);
        }
    }

    static void LetGo(World world, Agent agent, Action walk, string key, string why)
    {
        var now = Life.Now(world);
        var uses = USES.GetValue(world, _ => new List<Use>());
        if (uses.Count >= 200) uses.RemoveAt(0);
        uses.Add(new Use(world.Clock.Day, world.Clock.Minute, agent.Id, key, agent.X, agent.Z, agent.Story ?? 0, why));
        Avoid(world, agent, walk.Next!, key);
        Actions.LetGo(world, agent, walk);
        agent.ThinkAt = now;
    }

    // A planner failure is known immediately. It need not spend a quarter hour walking
    // in place to be left out of the next decision, and isn't a use of the walk watchdog.
    internal static void NoRoute(World world, Agent agent, Followup next)
    {
        if (!Rhythm.On(world) || agent.Life == null || KeyOf(next) is not { } key) return;
        if (agent.Role == "player" && !Avoids(world, agent, key))
        {
            var destination = next.ObjectId != null ? world.Objects.FirstOrDefault(o => o.Id == key)?.Label
                : next.WorkplaceId != null ? Workplaces.WorkSiteById(key)?.Name
                : next.HostHouseholdId != null ? Households.HouseholdById(world, key)?.Name
                : next.PartnerId != null ? world.Agents.FirstOrDefault(a => a.Id == key)?.Name : null;
            Actions.Notify(world, $"Can't find a way to {destination ?? "that spot"}");
        }
        Avoid(world, agent, next, key);
        agent.ThinkAt = Life.Now(world);
    }

    internal static void BusyApproach(World world, Agent agent, Followup next)
    {
        if (agent.Life == null || next.ObjectId == null) return;
        Avoid(world, agent, next, next.ObjectId, AVOID_SHORT);
        agent.ThinkAt = Life.Now(world);
    }

    static void Avoid(World world, Agent agent, Followup next, string key, double? minutes = null)
    {
        var now = Life.Now(world);
        var avoid = agent.Life!.Avoid ??= new Dictionary<string, double>();
        foreach (var old in avoid.Where((row) => row.Value <= now).Select((row) => row.Key).ToList()) avoid.Remove(old);
        // Failing to get out of another house says nothing about access to
        // our bed. Allow the short retry once we've had time to walk home.
        if (next.Verb == "sleep" && !Commute.AtHome(agent)) minutes ??= AVOID_SHORT;
        avoid[key] = now + (minutes ?? (next.ObjectId != null || next.HostHouseholdId != null || next.Type == "idle" ? AVOID : AVOID_SHORT));
        agent.Life.Walk = null;
        // (What is listed there would only send them off again.)
        agent.Queue?.RemoveAll((item) => item.ObjectId == key);
    }
}
