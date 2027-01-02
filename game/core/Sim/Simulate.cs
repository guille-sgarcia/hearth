using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Hearth.Core.Sim;

/// <summary>simulate.ts: the fixed-step loop.</summary>
public static class SimLoop
{
    static double NowMinutes(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    /// <summary>A stroll can be cut short for a meal, a bed, or something fun.</summary>
    static bool MotivePull(World world, Agent agent)
    {
        if (agent.Needs.Hunger < 35) return true;
        if (Needs.MotiveLevelsOf(agent).Fun < 30) return true;
        if (agent.Needs.Energy > 88) return false;
        if (Time.IsNight(world.Clock.Minute)) return true;
        return agent.Needs.Energy < 45;
    }

    /// <summary>
    /// When a stroller's pressing need last asked for a fresh plan that came to nothing (sim minutes).
    /// Module state in the TypeScript (keyed by agent id, one per process); kept per world here.
    /// </summary>
    static readonly ConditionalWeakTable<World, Dictionary<string, double>> PULLED_AT = new();
    const double PULL_WAIT = 1;

    internal static double? PulledAt(World world, Agent agent) => PULLED_AT.TryGetValue(world, out var all) && all.TryGetValue(agent.Id, out var at) && NowMinutes(world) < at + PULL_WAIT ? at : null;
    internal static void SetPulled(World world, Agent agent, double at) => PULLED_AT.GetValue(world, _ => new Dictionary<string, double>())[agent.Id] = at;

    static void MaybeDecide(World world, Agent agent)
    {
        var played = agent.Role == "player";
        if (!played && agent.Life is { } previous)
        {
            // Control can change in the HUD, in a script or by moving house.
            previous.SelfDirected = null;
            previous.IdleSince = null;
        }
        if (played ? !Autonomy.Ready(world, agent) : agent.Role != "resident") return;
        if (Moments.Speaking(world, agent)) return;
        var (running, only) = Channels.Running(agent);
        var stroll = running == 1 && only!.Type == "go" && only.Next!.Type == "idle" &&
            (only.Next.Label != Actions.SENT && !Consent.Told(agent) || !Rhythm.On(world)) ? only : null;
        var due = NowMinutes(world) >= agent.ThinkAt;
        var pulledAt = PULLED_AT.GetValue(world, _ => new Dictionary<string, double>());
        var last = pulledAt.TryGetValue(agent.Id, out var at) ? at : double.NegativeInfinity;
        var pulled = !due && stroll != null && NowMinutes(world) >= last + PULL_WAIT && MotivePull(world, agent);
        if (running > 0 && !(stroll != null && (due || pulled))) return;
        // Live mode: a person whose autonomy is off chooses nothing; low takes only pressing needs.
        if (!world.LifeOff && running == 0 && NowMinutes(world) < agent.ThinkAt && Autonomy.LevelOf(agent) == "low") return;
        if (!Autonomy.MayThink(world, agent) && !Care.Unasked(world, agent))
        {
            agent.ThinkAt = NowMinutes(world) + 5;
            return;
        }
        // (Out on something a dark plan has them do.)
        if (!world.LifeOff && Plots.Holds(world, agent)) return;
        // Out on something a story has them do: it goes before whatever they might fancy, after what they need.
        if (Errands.Holds(world, agent))
        {
            agent.ThinkAt = NowMinutes(world) + 1;
            return;
        }
        Consent.Free(agent);
        var intent = Decisions.ChooseIntent(world, agent);
        if (!Autonomy.Allows(world, agent, intent))
        {
            agent.ThinkAt = NowMinutes(world) + 5;
            return;
        }
        if (stroll != null && !due && intent.Type != "eat" && intent.Type != "sleep" && intent.Type != "fun")
        {
            agent.ThinkAt = NowMinutes(world) + 3;
            pulledAt[agent.Id] = NowMinutes(world);
            return;
        }
        if (played)
        {
            agent.Life!.SelfDirected = true;
            agent.Life.IdleSince = null;
        }
        // Even a failed approach spends this discretionary outing. A blocked chair shouldn't
        // send someone back to pack a lunch at the same table for hours.
        if (intent.OfferId?.StartsWith("trait:", StringComparison.Ordinal) == true)
            Works.Note(world, $"{intent.OfferId}:{agent.Id}");
        Leisure.Start(world, agent, intent);
        Actions.BeginIntent(world, agent, intent);
        if (!played || Autonomy.Full(agent)) Rhythm.AfterIntent(world, agent, intent);
        Decisions.NoteDawn(world, agent, intent);
        if (stroll != null && agent.Action == stroll) agent.ThinkAt = NowMinutes(world) + 3;
        if (agent.Action?.Type == "go" && agent.Action.Next!.Type == "idle")
        {
            agent.ThinkAt = NowMinutes(world) + 3;
        }
    }

    /// <summary>Sim-minutes for a larder or cupboard to get one serving back (the household shops).</summary>
    public const double RESTOCK_MINUTES = 40;

    static void Restock(World world, double before)
    {
        var now = NowMinutes(world);
        var crossed = Math.Floor(now / RESTOCK_MINUTES) - Math.Floor(before / RESTOCK_MINUTES);
        if (crossed <= 0) return;
        foreach (var obj in world.Objects)
        {
            if (obj.Servings == null) continue;
            var full = ObjectActions.ServingsHeld(obj);
            if (obj.Servings < full) obj.Servings = Math.Min(full, obj.Servings.Value + crossed);
        }
    }

    static void Substep(World world, double realSeconds)
    {
        BuildLife.PublishHousehold(world);
        var pace = world.Clock.TimeScale;
        if (pace <= 0) return;
        var simMinutes = realSeconds * pace;
        var residentMotion = realSeconds * (pace / Time.DEFAULT_TIMESCALE);
        var before = NowMinutes(world);
        var day = world.Clock.Day;
        Time.AdvanceClock(world.Clock, realSeconds);
        var newDay = world.Clock.Day != day;
        if (newDay) Duties.RollDuties(world);
        Aging.AgePeople(world, simMinutes);
        BlockLife.DriftNeighborhood(world, simMinutes, newDay);
        Goals.MaintainGoals(world);
        Households.EndVisits(world);
        Restock(world, before);
        if ((int)(before / 10) != (int)(NowMinutes(world) / 10)) Stranded.Check(world);
        Town.Tick(world, simMinutes, before, newDay);
        SocialModel.MarkSpeaking(world);
        Agent? player = null;
        if (world.Control is { Interact: true }) foreach (var agent in world.Agents) if (agent.Role == "player") { player = agent; break; }
        if (player != null && world.Control != null && world.Control.Interact)
        {
            world.Control.Interact = false;
            Actions.StartPlayerUse(world);
        }
        Actions.UpdateCommutes(world);
        foreach (var agent in world.Agents)
        {
            if (agent.SocialCooldown > 0) agent.SocialCooldown = Math.Max(0, agent.SocialCooldown - simMinutes);
            var seen = Away.InCameraRange(world, agent);
            if (agent.Role == "player") Actions.NoteLateOrder(world, agent, simMinutes);
            MaybeDecide(world, agent);
            // Booked trips follow the timetable even at fast speed, a manual Follow order
            // and a routed shift duty too. Direct steering and ordinary clicks still run in real time. (Not whoever rides: others drive behind them.)
            var step = agent.Role == "player" && !Autonomy.PlayingSelf(agent) &&
                agent.Action is not { Type: "shift", Waypoints: not null } && !Plots.Booked(world, agent) &&
                !(Rhythm.On(world) && (Commute.WorkTrip(agent.Action) ||
                    agent.Action is { Type: "ride" } or { Type: "go", EventId: not null })) ? realSeconds : residentMotion;
            if (seen)
            {
                // (With nothing in hand, what is listed still has to be looked at: a bed that was taken when they came to it,
                // or a list made before a ride home, waited for the player's next word for ever.)
                if (agent.Action != null || agent.Queue is { Count: > 0 } && Rhythm.On(world)) Actions.ProgressAction(world, agent, step, simMinutes);
            }
            else
            {
                Away.CatchUpDay(world, agent);
                Away.AdvanceAway(world, agent, step, simMinutes);
            }
            Actions.SyncHands(agent);
            Needs.DecayNeeds(agent, simMinutes);
            Memories.FadeMemories(agent, simMinutes);
        }
        foreach (var groupId in SocialModel.TickConversations(world, simMinutes)) Actions.FinishSocial(world, groupId);
        Actions.ApplyGroupShift(world);
        if (Rhythm.On(world)) Actions.TalkOffTheRoad(world);
        LaneShop.OperateShop(world, simMinutes);
        Study.PracticeSkill(world, simMinutes);
        Jobs.SettleRunningShifts(world, simMinutes);
        Link.SyncPurse(world, simMinutes * 60);
        Duties.AdvanceDuties(world, simMinutes);
        Streams.ApplyStream(world);
        if (!world.LifeOff) Life.Tick(world, simMinutes);
    }

    /// <summary>simulate(world, realSeconds): run whole substeps of the real time given.</summary>
    public static void Simulate(World world, double realSeconds)
    {
        if (realSeconds <= 0) return;
        if (world.Clock.TimeScale <= 0)
        {
            world.Clock.Accumulator = 0;
            if (world.Control != null) world.Control.Interact = false;
            return;
        }
        world.Clock.Accumulator += realSeconds;
        var guard = 0;
        var guardMax = Math.Ceiling(realSeconds / Time.SUBSTEP) + 2;
        while (world.Clock.Accumulator >= Time.SUBSTEP - 1e-9 && guard < guardMax)
        {
            Substep(world, Time.SUBSTEP);
            world.Clock.Accumulator -= Time.SUBSTEP;
            guard += 1;
        }
    }
}
