using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>dress.ts: changes of clothes at action boundaries.</summary>
public static class Dress
{
    public const double PLAYER_LOCK_MINUTES = 24 * 60;

    static double Now(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    /// <summary>Which occasion fits what the agent is doing now.</summary>
    public static string OccasionFor(World world, Agent agent)
    {
        var action = agent.Action;
        if (action?.Type == "use" && action.Verb == "sleep") return "sleep";
        if (action?.Type == "use" && Club.Active(world, agent, action)) return "active";
        if (action?.Type == "shift") return Workplaces.WorkSiteById(action.WorkplaceId)?.Dress ?? "everyday";
        return "everyday";
    }

    public static bool DressLocked(World world, Agent agent) => agent.DressLock != null && agent.DressLock.Value > Now(world);

    public static bool Redress(World world, Agent agent, Func<double>? next = null)
    {
        var occasion = OccasionFor(world, agent);
        // From the Bellows in their training things: what they came in goes back on, on the way out, or before a shift or bed.
        if (occasion != "active" && Club.InKit(world, agent))
        {
            if (occasion == "everyday" && agent.Action?.Type != "shift" && Club.VisitOf(world, agent) != null) return false;
            Club.ChangeBack(world, agent);
            if (occasion == "everyday") return true;
        }
        if (occasion == "sleep") return ChangeInto(world, agent, "sleep", "sleep", null, next);
        if (DressLocked(world, agent)) return false;
        return ChangeInto(world, agent, occasion, "context", null, next);
    }

    /// <summary>Change into `occasion`. Reason "player" locks the choice; "sleep" clears it.</summary>
    public static bool ChangeInto(World world, Agent agent, string occasion, string reason, string? outfitId = null, Func<double>? next = null)
    {
        if (reason == "wake" && DressLocked(world, agent)) return false;
        if (reason is "sleep" or "player") Club.Forget(world, agent);
        if (reason == "sleep") { agent.DressLock = null; JsJson.DeleteKey(agent, "dressLock"); }
        if (!agent.Look.Outfits.TryGetValue(occasion, out var list) || list.Count == 0) return false;
        if (reason == "player") agent.DressLock = Now(world) + PLAYER_LOCK_MINUTES;
        var hasCoat = occasion == "everyday" && list.Any(o => o.Id == PlayWardrobe.Cold);
        if (hasCoat && outfitId == null && reason != "player" && Seasons.TemperatureOf(world) < 8)
            outfitId = PlayWardrobe.Cold;
        var named = outfitId == null ? null : list.FirstOrDefault((o) => o.Id == outfitId);
        var current = agent.Wearing.Outfit;
        bool special = occasion == "everyday" && current is WorkWear.POST or PlayWardrobe.Cold;
        if (agent.Wearing.Occasion == occasion &&
            (named != null ? named.Id == current : !special && list.Any(o => o.Id == current))) return false;
        var chosen = named;
        if (chosen == null)
        {
            // Everyday takes off the coat and uses the normal waking rotation.
            if (hasCoat)
            {
                var casual = list.Where(o => o.Id is not (PlayWardrobe.Cold or WorkWear.POST)).ToList();
                if (casual.Count > 0) list = casual;
            }
            if (agent.Look.Rotate == "first" || list.Count == 1) chosen = list[0];
            else
            {
                var last = agent.LastWorn?.Get(occasion);
                var pool = list.Where((o) => o.Id != last && o.Id != WorkWear.POST).ToList();
                var from = pool.Count > 0 ? pool : list;
                double roll;
                if (next != null) roll = next();
                else
                {
                    var stream = new RngStream(world.Rng);
                    roll = stream.Next();
                    world.Rng = stream.State;
                }
                chosen = from[(int)(Math.Floor(roll * from.Count) % from.Count)];
            }
        }
        if (chosen.Id != PlayWardrobe.Cold)
        {
            var worn = agent.LastWorn != null ? agent.LastWorn.Clone((id) => id) : new OrderedMap<string>();
            worn[occasion] = chosen.Id;
            agent.LastWorn = worn;
        }
        LookApply.SetWearing(agent, new Wearing { Occasion = occasion, Outfit = chosen.Id });
        return true;
    }
}

/// <summary>away.ts: people the camera cannot see keep one life on the same ground.</summary>
public static class Away
{
    public const double VIEW_NEAR = 16;
    public const double VIEW_FAR = 21;

    sealed class Seen { public bool Value; }
    sealed record Stamp(double Day, double Band, string Sky);

    static readonly ConditionalWeakTable<Agent, Seen> presence = new();
    static readonly ConditionalWeakTable<Agent, Stamp> posed = new();
    static readonly string[] CHANNELS = { "posture", "hands", "attention" };

    internal static void Note(Agent agent, RunNote note)
    {
        if (presence.TryGetValue(agent, out var seen) && !seen.Value) note.Away = true;
        if (posed.TryGetValue(agent, out var was)) (note.PosedDay, note.PosedBand, note.PosedSky) = (was.Day, was.Band, was.Sky);
    }

    internal static void Restore(Agent agent, bool away, (double Day, double Band, string Sky)? was)
    {
        if (away) presence.AddOrUpdate(agent, new Seen { Value = false });
        if (was is { } at) posed.AddOrUpdate(agent, new Stamp(at.Day, at.Band, at.Sky));
    }

    static Stamp StampOf(World world) => new(
        world.Clock.Day,
        Math.Floor(Calendar.HourClock(world.Clock.Minute)),
        Weathers.WeatherOf(world).Kind);

    static Spot? SpotOf(World world, Action action)
    {
        if (action.Type == "use")
        {
            var obj = world.Objects.FirstOrDefault((item) => item.Id == action.ObjectId);
            return obj != null ? new Spot(obj.UseX, obj.UseZ) : null;
        }
        if (action.Type == "go")
        {
            var next = action.Next!;
            if (next.Type == "use")
            {
                var obj = world.Objects.FirstOrDefault((item) => item.Id == next.ObjectId);
                return obj != null ? new Spot(obj.UseX, obj.UseZ) : null;
            }
        }
        if (action.Type == "go" && action.Waypoints!.Count > 0)
        {
            var last = action.Waypoints[^1];
            return new Spot(last.X, last.Z);
        }
        return null;
    }

    static bool OnCommute(Action action) => action.Type == "ride" || action.Type == "shift" || Commute.WorkTrip(action);

    static bool Sleeping(Action action) =>
        (action.Type == "use" && action.Verb == "sleep") ||
        (action.Type == "go" && action.Next!.Type == "use" && action.Next.Verb == "sleep");

    static bool PoseFits(World world, Agent agent)
    {
        var running = Channels.RunningActivities(agent);
        if (running.Count == 0) return true;
        if (running.Any(OnCommute)) return true;
        var plan = Calendar.DayPlanOf(world.Clock.Day, world.Clock.Minute);
        var weather = Weathers.WeatherOf(world);
        if (running.All((action) => action.Type == "go" && action.Next!.Type == "idle")) return false;
        if (weather.Wet)
        {
            foreach (var action in running)
            {
                var at = SpotOf(world, action);
                if (at != null && !Weathers.IsSheltered(at.Value.X, at.Value.Z)) return false;
            }
        }
        // (Hungry and on the way to a meal, they get there: turned round on the hour, someone far from home went to and fro all night.)
        if (Rhythm.On(world) && agent.Needs.Hunger < 50 && running.Any((action) => action is { Type: "go", Next: { Type: "use", Verb: "eat" } })) return true;
        if (plan.NightRest > 10 && !running.Any(Sleeping)) return false;
        foreach (var action in running)
        {
            if (action.Type == "use" && (action.Clip == "read" || action.Clip == "call") && action.Stage == "hold" && action.Remaining > 0) return true;
            if (Sleeping(action) && (plan.NightRest > 0 || agent.Needs.Energy < 40)) return true;
        }
        return true;
    }

    public static void CatchUpDay(World world, Agent agent)
    {
        var now = StampOf(world);
        if (!posed.TryGetValue(agent, out var was))
        {
            posed.AddOrUpdate(agent, now);
            return;
        }
        if (was.Day == now.Day && was.Band == now.Band && was.Sky == now.Sky) return;
        if (PoseFits(world, agent))
        {
            posed.AddOrUpdate(agent, now);
            return;
        }
        var intent = Decisions.ChooseIntent(world, agent);
        Actions.BeginIntent(world, agent, intent);
        Decisions.NoteDawn(world, agent, intent);
        posed.AddOrUpdate(agent, now);
    }

    public static bool InCameraRange(World world, Agent agent)
    {
        var seen = presence.GetValue(agent, (_) => new Seen { Value = true });
        if (agent.Role == "player" || world.Watch == null)
        {
            seen.Value = true;
            return true;
        }
        var distance = JsMath.Hypot(agent.X - world.Watch.X, agent.Z - world.Watch.Z);
        var known = presence.TryGetValue(agent, out _);
        seen.Value = !seen.Value ? distance <= VIEW_NEAR : distance <= VIEW_FAR;
        return seen.Value;
    }

    public static void AdvanceAway(World world, Agent agent, double realSeconds, double simMinutes)
    {
        Channels.EnsureChannels(agent);
        var channels = agent.Channels ?? Channels.EmptyChannels();
        agent.Channels = channels;
        foreach (var id in CHANNELS)
        {
            var action = channels.Get(id);
            if (action?.Type == "go" && action.Waypoints!.Count > 0) StepAlong(agent, action, realSeconds);
        }
        var parked = new List<(string Id, Action Action)>();
        foreach (var id in CHANNELS)
        {
            var action = channels.Get(id);
            if (action?.Type == "go" && action.Waypoints!.Count > 0)
            {
                channels.Set(id, null);
                parked.Add((id, action));
            }
        }
        bool IsParked(Action? action) => action != null && parked.Any((item) => ReferenceEquals(item.Action, action));
        if (agent.Action != null && IsParked(agent.Action))
        {
            var other = CHANNELS.Select((id) => channels.Get(id)).FirstOrDefault((action) => action != null && !IsParked(action));
            if (other != null) agent.Action = other;
        }
        // (With their walk set aside they look free: their list waits, or its next thing would take the walk's place each step.)
        var list = parked.Count > 0 ? agent.Queue : null;
        if (list != null) agent.Queue = new List<QueuedUse>();
        // (Nothing in hand but something listed: it is looked at, as it is for whoever is in view, or it would wait for ever.)
        var listed = Rhythm.On(world) && parked.Count == 0 && agent.Queue is { Count: > 0 };
        if (listed || CHANNELS.Any((id) => channels.Get(id) != null)) Actions.ProgressAction(world, agent, realSeconds, simMinutes);
        if (list != null) agent.Queue = agent.Queue is { Count: > 0 } added ? added.Concat(list).ToList() : list;
        var live = agent.Channels ?? Channels.EmptyChannels();
        agent.Channels = live;
        foreach (var item in parked)
        {
            if (live.Get(item.Id) == null) live.Set(item.Id, item.Action);
            else if (!ReferenceEquals(live.Get(item.Id), item.Action)) Actions.DropWalk(world, agent, item.Action);
        }
        Channels.Mirror(agent);
    }

    static void StepAlong(Agent agent, Action action, double realSeconds)
    {
        var left = Actions.WALK_SPEED * Math.Max(0, realSeconds);
        var waypoints = action.Waypoints!;
        while (left > 1e-6 && waypoints.Count > 0)
        {
            var target = waypoints[0];
            var dx = target.X - agent.X;
            var dz = target.Z - agent.Z;
            var distance = JsMath.Hypot(dx, dz);
            if (distance <= 0.02)
            {
                agent.X = target.X;
                agent.Z = target.Z;
                if (target.Story != null) agent.Story = target.Story;
                waypoints.RemoveAt(0);
                continue;
            }
            var step = Math.Min(left, distance);
            agent.X += (dx / distance) * step;
            agent.Z += (dz / distance) * step;
            agent.Yaw = Math.Atan2(dx, dz);
            left -= step;
            if (step >= distance - 1e-6)
            {
                agent.X = target.X;
                agent.Z = target.Z;
                if (target.Story != null) agent.Story = target.Story;
                waypoints.RemoveAt(0);
            }
        }
    }
}
