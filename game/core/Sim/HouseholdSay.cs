using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Who the played person may call off, besides themselves: someone of their own household, while that person is busy with
/// something that can be stopped. (Neighbours' trips are their own.) The person's card offers it.
/// </summary>
public static class HouseholdSay
{
    public static bool Shares(Agent player, Agent other) =>
        other.Id == player.Id || (!string.IsNullOrEmpty(player.HouseholdId) && other.HouseholdId == player.HouseholdId);

    /// <summary>They are asked to stop, and do; and do not take it up again by themselves a moment later.</summary>
    public static void Stop(World world, Agent agent)
    {
        Actions.StopAction(world, agent);
        Plots.Stopped(world, agent);
    }

    /// <summary>What <paramref name="other"/> is doing now that the played person can stop, or null.</summary>
    public static Action? Stoppable(Agent player, Agent other)
    {
        if (other.Id == player.Id || !Shares(player, other)) return null;
        var body = Channels.ReadChannels(other);
        return new[] { body.Posture, body.Hands, body.Attention }.FirstOrDefault((action) => action != null && action.Stage != "exit" && action.Type is "go" or "use" or "ride" or "talk");
    }
}
