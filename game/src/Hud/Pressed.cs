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

    /// <summary>What runs now is what was pressed: the same, what that walk was for, the next stretch of the same trip, or a talk with the same person.</summary>
    static bool Same(SimAction was, SimAction now)
    {
        if (ReferenceEquals(was, now)) return true;
        if (Commute.CommuteLabel(was) != null && Commute.CommuteLabel(now) != null) return true;
        static (string, string?, string?, string?, string?) For(SimAction a) =>
            a is { Type: "go", Next: { } next } ? (next.Type, next.ObjectId, next.Verb, next.PartnerId, next.WorkplaceId) : (a.Type, a.ObjectId, a.Verb, a.PartnerId, a.WorkplaceId);
        // (Two walks to nowhere in particular have nothing that tells them apart.)
        return was.Type is "go" or "talk" && For(was).Item1 != "idle" && For(was) == For(now);
    }
}
