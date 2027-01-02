using System.Linq;
using Hearth.Core.Sim;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Hud;

/// <summary>
/// A press is for what stood there when it was made. The day goes on meanwhile: by the time it gets to the sim that may be over, and the next
/// thing stands in its place (<see cref="HudQueueItem.What"/>).
/// </summary>
public static class Pressed
{
    /// <summary>Where on the list the thing is now that was at <paramref name="index"/> when it was pressed; -1: it is not there any more.</summary>
    public static int Place(Agent agent, int index, object? what) => what is QueuedUse use ? agent.Queue?.IndexOf(use) ?? -1 : index;

    /// <summary>
    /// The channel on which the thing runs now that was pressed on <paramref name="channel"/> (empty: all they do): a walk to a meal goes on
    /// as the meal, on another one. Null: it is over. Where nobody said what was pressed, the channel itself.
    /// </summary>
    public static string? On(Agent agent, string channel, object? what)
    {
        if (what is not SimAction pressed) return channel;
        var body = Channels.ReadChannels(agent);
        var now = new[] { ("posture", body.Posture), ("hands", body.Hands), ("attention", body.Attention) }
            .Where((one) => one.Item2 != null && Same(pressed, one.Item2)).Select((one) => one.Item1).ToList();
        return now.Count == 0 ? null : channel.Length == 0 || now.Contains(channel) ? channel : now[0];
    }

    /// <summary>
    /// The player's Stop on what was pressed (<see cref="On"/>). It may have been put aside meanwhile for something short, a walk for a hug: then it is
    /// stopped there, or they would go on with it afterwards. Over already: nothing is stopped in its place.
    /// </summary>
    public static void Stop(World world, Agent agent, string channel, object? what)
    {
        if (ReferenceEquals(agent, Believed.Unfound(world, agent.Id)))
        {
            // Only change the saved activity on their card. Stopping a real shift,
            // conversation or journey would affect pay, partners or the world twice.
            if (On(agent, channel, what) is not { } part) return;
            var body = Channels.EnsureChannels(agent);
            if (part.Length > 0 && body.Get(part) == null) return;
            var all = part.Length == 0 || Channels.RunningActivities(agent).Count < 2;
            if (all)
            {
                agent.Queue = new();
                if (agent.Life is { } life) (life.Told, life.Aside) = (null, null);
            }
            body.Paused.RemoveAll(item => all || item.Channel == part);
            foreach (var slot in new[] { "posture", "hands", "attention" })
            {
                if (!all && slot != part) continue;
                // As in Actions.StopAction, standing up from a use keeps its label while exiting.
                if (body.Get(slot) is { Type: "use", Clip: not "answer" } use) use.Stage = "exit";
                else body.Set(slot, null);
            }
            Channels.Mirror(agent);
            return;
        }
        if (On(agent, channel, what) is { } now) Consent.Stop(world, agent, now);
        else if (what is SimAction pressed && agent.Channels?.Paused.Find((item) => Same(pressed, item.Action)) is { } aside) Consent.StopPaused(world, agent, aside.Action, channel);
    }

    /// <summary>The way to work, on foot or by cab and whoever sent them, the wait for the shift there and the shift itself are one thing; so is the way home.</summary>
    static string? Bound(SimAction action)
    {
        var aim = action.Type == "ride" ? action.Aim : action is { Type: "go", Next: { Type: "board" or "arrive" } next } ? next.Aim : null;
        if (aim != null) return aim.Place == "work" ? aim.WorkplaceId : aim.Place;
        return action.Type == "shift" || action is { Type: "linger", EventId: null } ? action.WorkplaceId : action is { Type: "go", Next.Type: "shift" } ? action.Next.WorkplaceId : null;
    }

    /// <summary>What runs now is what was pressed: the same, what that walk was for, a later part of the same trip, or a talk with the same person.</summary>
    static bool Same(SimAction was, SimAction now)
    {
        if (ReferenceEquals(was, now)) return true;
        if (Bound(was) is { } there) return there == Bound(now);
        static (string, string?, string?, string?, string?) For(SimAction a) =>
            a is { Type: "go", Next: { } next } ? (next.Type, next.ObjectId, next.Verb, next.PartnerId, next.WorkplaceId) : (a.Type, a.ObjectId, a.Verb, a.PartnerId, a.WorkplaceId);
        // (Two walks to nowhere in particular have nothing that tells them apart.)
        return was.Type is "go" or "talk" && For(was).Item1 != "idle" && For(was) == For(now);
    }
}
