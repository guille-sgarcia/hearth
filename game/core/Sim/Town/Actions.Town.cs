using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Going to a happening and standing about at it (an action of type "linger").</summary>
public static partial class Actions
{
    /// <summary>Minutes a linger lasts before its person weighs what to do next.</summary>
    const double LINGER_MIN = 18;
    const double LINGER_SPREAD = 24;

    /// <summary>The "event" intent: walk to a spot at the happening, or, there already, stand and stay a while.</summary>
    public static void BeginEvent(World world, Agent agent, Intent intent)
    {
        var item = Happenings.EventById(world, intent.EventId);
        if (item == null || item.State is "over" or "off") return;
        var host = world.Households.FirstOrDefault((home) => home.HomeChunkId == item.Venue);
        var member = host != null && host.Id == agent.HouseholdId;
        // A gathering at someone's home: be let in at the door first.
        if (host != null && !member && !Households.IsGuest(world, agent.Id, host.Id))
        {
            BeginIntent(world, agent, new Intent { Type = "visit", HostHouseholdId = host.Id });
            return;
        }
        // PlanWalk fits the destination around people already there or on their way.
        // Compare with that same place on reconsideration, or a claimed spot sends
        // someone still near their house back to its curb every three minutes.
        var preferred = Happenings.SpotFor(world, item, agent);
        var spot = ClearSpot(world, agent, preferred.X, preferred.Z, 0);
        // (Kept from their place in class, by whoever stands in the way of it: they stay where they are in the room. Free to choose
        // something else, she went to see somebody down the street, was turned round at the gate, and so on for two hours.)
        var stay = item.Kind == "school" && Upbringing.AtSchool(agent) && Headway.Avoids(world, agent, intent);
        if (spot == null && !stay)
        {
            Headway.NoRoute(world, agent, Followup.Idle($"To {Happenings.Named(world, item)}"));
            return;
        }
        var label = item.Title;
        var reach = WeddingReception.Place(world, item, agent) != null || item.Kind == "school" ? 0.3 : 0.9;
        if (!stay && (JsMath.Hypot(spot!.X - agent.X, spot.Z - agent.Z) > reach || JsMath.Hypot(item.X - agent.X, item.Z - agent.Z) > item.Radius + 0.6))
        {
            var walk = Followup.Idle($"To {Happenings.Named(world, item)}");
            if (PostureOf(agent) is { Type: "go", Next.Type: "idle" } going && going.Next.Label == walk.Label &&
                going.Waypoints is { Count: > 0 } left && JsMath.Hypot(left[^1].X - spot!.X, left[^1].Z - spot.Z) < 0.3) return;
            Go(world, agent, spot!.X, spot.Z, walk);
            if (item.Kind == "wedding" && agent.Action is { Type: "go" } approach && approach.Next == walk)
                approach.EventId = item.Id;
            return;
        }
        var running = Channels.EnsureChannels(agent).Posture;
        if (running != null) Commit(world, agent, running, null);
        uint h = 2166136261;
        foreach (var ch in agent.Id) h = unchecked((h ^ ch) * 16777619);
        if (item.State == "planned" && item.Kind == "school") return;
        var minutes = LINGER_MIN + (h + (uint)Math.Floor(world.Clock.Minute)) % 100 / 100.0 * LINGER_SPREAD;
        Take(agent, new Action { Type = "linger", EventId = item.Id, Remaining = minutes, Label = label });
        agent.Yaw = OnTheGreen.Turned(item, agent.X, agent.Z);
        if (!item.Came.Contains(agent.Id))
        {
            item.Came.Add(agent.Id);
            if (item.Venue == Club.ID) Club.PutDown(agent);
            world.Town!.Revision++;
            if (item.Kind == "school" || Happenings.Private(item)) return;
            var others = Happenings.There(world, item).Where((other) => other.Id != agent.Id).Select((other) => other.Id).Take(3).ToList();
            var with = others.Count > 0 ? $" with {string.Join(" and ", others.Select((id) => FindAgent(world, id)?.Name.Split(' ')[0] ?? id))}" : "";
            Remember(world, agent, item.HostId == agent.Id ? $"Had people round for {Happenings.Named(world, item)}" : $"Went to {Happenings.Named(world, item)}{with}",
                participants: others.Count > 0 ? others : null, weight: 24, slant: 0.45);
        }
    }

    /// <summary>To a spot in the club, by the desk; or stand a few minutes until a machine is free.</summary>
    internal static bool WalkIn(World world, Agent agent, Spot to, string label)
    {
        var spot = ClearSpot(world, agent, to.X, to.Z, 0);
        if (spot == null) return false;
        Go(world, agent, spot.X, spot.Z, Followup.Idle(label));
        return PostureOf(agent)?.Type == "go";
    }

    internal static void StandBy(World world, Agent agent, double minutes, string label)
    {
        var running = Channels.EnsureChannels(agent).Posture;
        if (running != null) Commit(world, agent, running, null);
        Take(agent, new Action { Type = "linger", Label = label, Remaining = minutes });
    }

    /// <summary>No bed, no sofa, no chair: home, to a spot by the wall, and down (<see cref="Makeshift"/>).</summary>
    static void LieOnFloor(World world, Agent agent)
    {
        var spot = Makeshift.FloorSpot(world, agent);
        var there = spot == null ? null : Makeshift.LyingRoom(world, agent, spot.UseX, spot.UseZ, StoryOf(spot));
        var (x, z) = there is { } room ? (room.X, room.Z) : (spot?.UseX ?? agent.X, spot?.UseZ ?? agent.Z);
        if (spot != null && (JsMath.Hypot(x - agent.X, z - agent.Z) > 1.2 || StoryOf(spot) != StoryOf(agent)))
        {
            if (agent.Action is { Type: "go", Next: { Type: "idle", Label: HOME_TO_SLEEP } }) return;
            Go(world, agent, x, z, Followup.Idle(HOME_TO_SLEEP), null, StoryOf(spot));
            // (No way there: where they are, if that is indoors.)
            if (Channels.EnsureChannels(agent).Posture?.Type == "go" || Layout.InsideClosedHouse(agent.X, agent.Z)?.Id != agent.HomeChunkId) return;
        }
        var running = Channels.EnsureChannels(agent).Posture;
        if (running != null) Commit(world, agent, running, null);
        // Down where the whole body has room, a step aside if need be.
        if (Makeshift.LyingRoom(world, agent, agent.X, agent.Z, StoryOf(agent)) is { } down) (agent.X, agent.Z, agent.Yaw) = down;
        Take(agent, new Action { Type = "linger", Verb = "sleep", Clip = "sleep", Remaining = 60, UntilRested = true, Label = Makeshift.FLOOR });
        Dress.ChangeInto(world, agent, "sleep", "sleep");
    }

    /// <summary>A straight line a body squeezing past gets along.</summary>
    internal static bool WalkedStraight(double x0, double z0, double x1, double z1, double story) => SegmentClear(x0, z0, x1, z1, story, Grid.PINCH_RADIUS);

    static void SleepOnFloor(World world, Agent agent, Action action, double simMinutes)
    {
        var rest = Makeshift.Rest(action.Label)!.Value;
        if (agent.Needs.Energy < rest) agent.Needs.Energy = Math.Min(rest, agent.Needs.Energy + Makeshift.FLOOR_ENERGY * simMinutes);
        action.Remaining = (action.Remaining ?? 0) - simMinutes;
        if (action.Remaining > 0 && !(action.UntilRested != false && agent.Needs.Energy >= rest)) return;
        Remember(world, agent, "Slept on the floor", weight: 24, slant: -0.3);
        Dress.ChangeInto(world, agent, "everyday", "wake");
        Makeshift.Woke(world, agent, action.Label);
        NoteFinished(agent, "sleep");
        Commit(world, agent, action, null);
        PromoteQueue(world, agent);
    }

    /// <summary>
    /// Standing at a happening: company and fun come back, a fire warms, a market feeds a little.
    /// Now and then a person turns to someone else there and starts talking.
    /// </summary>
    static void ProgressLinger(World world, Agent agent, Action action, double simMinutes)
    {
        if (action.Label == Makeshift.FLOOR) { SleepOnFloor(world, agent, action, simMinutes); return; }
        if (Jail.InCell(action)) { if (!Law.Kept(world, agent.Id)) Commit(world, agent, action, null); return; }
        if (action.Label == Club.WAIT)
        {
            action.Remaining = (action.Remaining ?? 0) - simMinutes;
            if (action.Remaining > 0) return;
            Commit(world, agent, action, null);
            PromoteQueue(world, agent);
            return;
        }
        if (action.Label == WAIT_FOR_SHOWER)
        {
            action.Remaining -= simMinutes;
            if (action.Remaining <= 0 || agent.Queue is { Count: > 0 })
            {
                Commit(world, agent, action, null);
                PromoteQueue(world, agent);
            }
            return;
        }
        if (action.WorkplaceId is { } workplace)
        {
            var job = Commute.Today(world, agent);
            if (job?.Site.Id == workplace && Commute.AtWorkplace(agent, job.Site))
            {
                action.Remaining = job.Start - world.Clock.Minute;
                if (action.Remaining > 0) return;
                Commit(world, agent, action, null);
                StartOrWait(world, agent, job);
            }
            else Commit(world, agent, action, null);
            return;
        }
        var item = Happenings.EventById(world, action.EventId);
        if (item?.Kind == "wedding" && (WeddingReception.Urgent(agent) || agent.Queue is { Count: > 0 }))
        {
            Commit(world, agent, action, null);
            PromoteQueue(world, agent);
            return;
        }
        var waiting = item is { State: "planned", Kind: "plan_date" or "wedding" or "invite" };
        var on = item != null && item.State == "on";
        if (item != null)
        {
            item.Stay[agent.Id] = Happenings.Stayed(item, agent.Id) + simMinutes;
            agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + 0.9 * simMinutes);
            var side = agent.Motives ??= Needs.StartingMotives(agent.Needs);
            side.Fun = Needs.ClampNeed(side.Fun + (item.Kind == "market" ? 1.0 : 1.3) * simMinutes);
            if (item.Kind is "bonfire" or "lanterns" && side.Comfort is double comfort) side.Comfort = Needs.ClampNeed(comfort + 0.5 * simMinutes);
            if (on && item.Kind is "party" or "supper" && Rhythm.On(world))
            {
                if (agent.Needs.Hunger < 62 && Autonomy.Acts(agent) && agent.Channels?.Hands == null &&
                    agent.Queue is not { Count: > 0 } && !Care.InArms(world, agent))
                    TakePlate(agent, "Have supper", item.Venue, item.Id);
            }
            else if ((item.Kind is "market" or "picnic" or "cider" or "party" or "supper" || item.Kind == "wedding" && on) &&
                agent.Needs.Hunger < 80)
                agent.Needs.Hunger = Needs.ClampNeed(agent.Needs.Hunger + 0.7 * simMinutes);
            if (Channels.LiveTalk(agent) == null)
            {
                agent.Yaw = OnTheGreen.Turned(item, agent.X, agent.Z);
                if (on && item.Kind != "wedding") MaybeTurnToTalk(world, agent, item);
            }
        }
        if (item is { Covered: true, Kind: "wedding" or "plan_date" or "invite" } &&
            JsMath.Hypot(agent.X - item.X, agent.Z - item.Z) > item.Radius)
        {
            Commit(world, agent, action, null);
            if (waiting || on) BeginEvent(world, agent, new Intent { Type = "event", EventId = item.Id });
            return;
        }
        if (waiting || on && item!.Kind == "wedding" && world.Life?.Bonds.Any(b => b.MeetingId == item.Id) == true) return;
        action.Remaining = (action.Remaining ?? 0) - simMinutes;
        // (Something waits until this is over, so it is stayed out.)
        if (on && action.Remaining <= 0 && NeedOrder.Kept(item!.Kind) && agent.Queue is { Count: > 0 } list && list[0].After != null) action.Remaining = LINGER_MIN;
        if (action.Remaining <= 0 || !on)
        {
            Commit(world, agent, action, null);
            PromoteQueue(world, agent);
        }
    }

    /// <summary>About once in eight minutes, someone free nearby at the same happening.</summary>
    static void MaybeTurnToTalk(World world, Agent agent, TownEvent item)
    {
        if (agent.SocialCooldown > 0 || SocialStories.ReservedHour(world, agent)) return;
        var minute = Math.Floor(world.Clock.Day * 1440 + world.Clock.Minute);
        uint h = 2166136261;
        foreach (var ch in agent.Id) h = unchecked((h ^ ch) * 16777619);
        if ((h + (uint)minute) % 8 != 0) return;
        Agent? best = null;
        var bestScore = double.NegativeInfinity;
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.Role == "player" || Channels.LiveTalk(other) != null) continue;
            if (SocialStories.NeedsSpace(world, agent, other) || Headway.Avoids(world, agent, other.Id) || Headway.Avoids(world, other, agent.Id) || SocialStories.ReservedHour(world, other)) continue;
            if (other.Channels?.Posture is not { Type: "linger" } there || there.EventId != item.Id) continue;
            var distance = JsMath.Hypot(other.X - agent.X, other.Z - agent.Z);
            if (distance > 3.2) continue;
            var score = Relationships.AffinityBetween(world, agent.Id, other.Id) - distance * 4;
            if (score > bestScore)
            {
                bestScore = score;
                best = other;
            }
        }
        if (best == null) return;
        agent.SocialCooldown = Math.Max(agent.SocialCooldown, 6);
        StartSocial(world, agent, best.Id, "chat");
    }
}
