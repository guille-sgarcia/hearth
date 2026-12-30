using Hearth.Core.Js;
using System;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

/// <summary>What the view should pose on each channel.</summary>
public readonly record struct ChannelRead(Action? Posture, Action? Hands, Action? Attention);

/// <summary>channels.ts: posture, hands and attention.</summary>
public static class Channels
{
    static readonly string[] IDS = { "posture", "hands", "attention" };
    static readonly string[] NONE = Array.Empty<string>();
    static readonly string[] HANDS_ATTENTION = { "hands", "attention" };
    static readonly string[] POSTURE = { "posture" };

    public static BodyChannels EmptyChannels() => new() { Posture = null, Hands = null, Attention = null, Paused = new List<PausedActivity>() };

    public static string ChannelOf(Action action)
    {
        if (action.Type == "talk") return "attention";
        if (action.Type == "use" && action.Verb == "eat") return "hands";
        return "posture";
    }

    public static string[] BlocksOf(Action action)
    {
        if (action is { Type: "talk", Stage: "touch" or "greeting" }) return POSTURE;
        if (action.Type == "use" && action.Verb == "sleep") return HANDS_ATTENTION;
        if (action.Type == "go" && action.Next!.Type == "use" && action.Next.Verb == "sleep") return HANDS_ATTENTION;
        return NONE;
    }

    public static bool IsBlocked(BodyChannels channels, string channel)
    {
        foreach (var id in IDS)
        {
            var action = channels.Get(id);
            if (action != null && Array.IndexOf(BlocksOf(action), channel) >= 0) return true;
        }
        return false;
    }

    static void Remember(BodyChannels channels, string channel, Action action)
    {
        foreach (var item in channels.Paused) if (ReferenceEquals(item.Action, action)) return;
        channels.Paused.Add(new PausedActivity { Channel = channel, Action = action });
    }

    /// <summary>Put `action` on its channel, pausing what was there.</summary>
    public static void Place(BodyChannels channels, Action action, bool redirect = false)
    {
        var channel = ChannelOf(action);
        var current = channels.Get(channel);
        if (current != null && !ReferenceEquals(current, action))
        {
            var swappedWalk = redirect && current.Type == "go" && action.Type == "go";
            if (!swappedWalk) Remember(channels, channel, current);
            channels.Set(channel, null);
        }
        foreach (var blocked in BlocksOf(action))
        {
            if (blocked == channel) continue;
            var other = channels.Get(blocked);
            if (other == null) continue;
            Remember(channels, blocked, other);
            channels.Set(blocked, null);
        }
        if (IsBlocked(channels, channel))
        {
            Remember(channels, channel, action);
            return;
        }
        channels.Set(channel, action);
    }

    /// <summary>How many activities run, and the first of them, without making a list.</summary>
    public static (int Count, Action? First) Running(Agent agent)
    {
        var channels = agent.Channels;
        if (channels == null) return (agent.Action != null ? 1 : 0, agent.Action);
        var count = (channels.Posture != null ? 1 : 0) + (channels.Hands != null ? 1 : 0) + (channels.Attention != null ? 1 : 0);
        return (count, channels.Posture ?? channels.Hands ?? channels.Attention);
    }

    /// <summary>Running activities, posture then hands then attention.</summary>
    public static List<Action> RunningActivities(Agent agent)
    {
        var channels = agent.Channels;
        if (channels == null) return agent.Action != null ? new List<Action> { agent.Action } : new List<Action>();
        var list = new List<Action>(3);
        if (channels.Posture != null) list.Add(channels.Posture);
        if (channels.Hands != null) list.Add(channels.Hands);
        if (channels.Attention != null) list.Add(channels.Attention);
        return list;
    }

    /// <summary>Running and paused.</summary>
    public static List<Action> ActivitiesOf(Agent agent)
    {
        var channels = agent.Channels;
        if (channels == null) return agent.Action != null ? new List<Action> { agent.Action } : new List<Action>();
        var list = RunningActivities(agent);
        foreach (var item in channels.Paused) list.Add(item.Action);
        return list;
    }

    public static Action? TalkActivity(Agent agent)
    {
        var attention = agent.Channels?.Attention;
        if (attention?.Type == "talk") return attention;
        if (agent.Channels != null)
        {
            foreach (var item in agent.Channels.Paused)
            {
                if (item.Channel == "attention" && item.Action.Type == "talk") return item.Action;
            }
        }
        if (agent.Channels == null && agent.Action?.Type == "talk") return agent.Action;
        return null;
    }

    /// <summary>The running talk, not one sleep has paused.</summary>
    public static Action? LiveTalk(Agent agent)
    {
        var attention = agent.Channels?.Attention;
        if (attention?.Type == "talk") return attention;
        if (agent.Channels == null && agent.Action?.Type == "talk") return agent.Action;
        return null;
    }

    public static bool SameActivity(Action a, Action b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Type != b.Type) return false;
        if (a.Type == "use") return a.ObjectId == b.ObjectId && a.Verb == b.Verb && a.Clip == b.Clip && a.Label == b.Label;
        if (a.Type == "talk") return a.PartnerId == b.PartnerId;
        if (a.Type == "shift") return a.WorkplaceId == b.WorkplaceId;
        if (a.Type == "go") return a.Waypoints!.Count == b.Waypoints!.Count && a.Next!.Type == b.Next!.Type;
        return false;
    }

    static bool Known(BodyChannels channels, Action action)
    {
        if (ReferenceEquals(channels.Posture, action) || ReferenceEquals(channels.Hands, action) || ReferenceEquals(channels.Attention, action)) return true;
        foreach (var item in channels.Paused) if (ReferenceEquals(item.Action, action)) return true;
        return false;
    }

    /// <summary>`channels` wins when it already describes `action`.</summary>
    public static BodyChannels EnsureChannels(Agent agent)
    {
        if (agent.Channels == null)
        {
            agent.Channels = EmptyChannels();
            if (agent.Action != null) Place(agent.Channels, agent.Action);
            return agent.Channels;
        }
        if (agent.Action == null)
        {
            if (RunningActivities(agent).Count > 0) agent.Channels = EmptyChannels();
            return agent.Channels;
        }
        if (!Known(agent.Channels, agent.Action))
        {
            var current = agent.Channels.Get(ChannelOf(agent.Action));
            if (!(current != null && SameActivity(current, agent.Action))) Place(agent.Channels, agent.Action);
        }
        return agent.Channels;
    }

    /// <summary>`action` stays the posture.</summary>
    public static void Mirror(Agent agent)
    {
        var channels = agent.Channels;
        if (channels == null) return;
        agent.Action = channels.Posture ?? channels.Hands ?? channels.Attention;
        if (agent.Action == null && channels.Paused.Count == 0) { agent.Channels = null; JsJson.DeleteKey(agent, "channels"); }
    }

    public static ChannelRead ReadChannels(Agent agent)
    {
        var channels = agent.Channels;
        if (channels == null)
        {
            var action = agent.Action;
            if (action?.Type == "talk") return new ChannelRead(null, null, action);
            return new ChannelRead(action, null, null);
        }
        if (agent.Action != null && !Known(channels, agent.Action))
        {
            var channel = ChannelOf(agent.Action);
            return new ChannelRead(
                channel == "posture" ? agent.Action : null,
                channel == "hands" ? agent.Action : null,
                channel == "attention" ? agent.Action : null);
        }
        return new ChannelRead(channels.Posture, channels.Hands, channels.Attention);
    }

    public static void ClearChannels(Agent agent)
    {
        agent.Channels = null;
        JsJson.DeleteKey(agent, "channels");
        agent.Action = null;
    }

    public static void DropTargeted(Agent agent, IReadOnlySet<string> ids)
    {
        var channels = agent.Channels;
        if (channels == null) return;
        bool Hit(Action action)
        {
            if (action.Type == "use") return ids.Contains(action.ObjectId!);
            if (action.Type == "go" && action.Next!.Type == "use") return ids.Contains(action.Next.ObjectId!);
            return false;
        }
        foreach (var id in IDS)
        {
            var action = channels.Get(id);
            if (action != null && Hit(action)) channels.Set(id, null);
        }
        channels.Paused = channels.Paused.FindAll((item) => !Hit(item.Action));
        Mirror(agent);
    }

    public static bool HoldsObject(Agent agent, string objectId)
    {
        foreach (var action in ActivitiesOf(agent))
        {
            if (action.Type == "use" && action.ObjectId == objectId) return true;
            if (action.Type == "go" && action.Next!.Type == "use" && action.Next.ObjectId == objectId) return true;
        }
        return false;
    }

    /// <summary>Bring paused activities back, newest first, onto free channels.</summary>
    public static void ResumePaused(BodyChannels channels, bool wake, Func<Action, bool> far, Action<Action> drop)
    {
        var kept = new List<PausedActivity>();
        var dropped = new List<Action>();
        for (var i = channels.Paused.Count - 1; i >= 0; i--)
        {
            var item = channels.Paused[i];
            if (channels.Get(item.Channel) != null || IsBlocked(channels, item.Channel))
            {
                kept.Add(item);
                continue;
            }
            if (!wake && item.Channel == "posture" && (item.Action.Type is "use" or "shift") && far(item.Action))
            {
                dropped.Add(item.Action);
                continue;
            }
            channels.Set(item.Channel, item.Action);
        }
        kept.Reverse();
        channels.Paused = kept;
        foreach (var action in dropped) drop(action);
    }
}
