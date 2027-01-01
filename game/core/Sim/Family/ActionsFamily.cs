using System;

namespace Hearth.Core.Sim;

public static partial class Actions
{
    /// <summary>
    /// Along the lane to somewhere, as people go to work: on foot, or by ride when it is far. Keeps to a trip
    /// already under way, waits for a talk or a meal to end, and leaves a sleeper to wake.
    /// </summary>
    /// <summary>Home from wherever they are, by cab where it is far.</summary>
    internal static void GoHome(World world, Agent agent)
    {
        var aim = CommuteAim.Home();
        if (GoingTo(agent, aim)) return;
        if (Channels.RunningActivities(agent).Count > 0) CancelAction(world, agent);
        Depart(world, agent, aim, TripChoice(world, agent, aim, true));
    }

    internal static void Travel(World world, Agent agent, CommuteAim aim)
    {
        if (GoingTo(agent, aim)) return;
        if (agent.Role != "player" && !CanLeaveForWork(world, agent) && PostureOf(agent) is not { Type: "go" } and not { Type: "use", Clip: "work" or "read" or "watch" or "listen" or "dance" }) return;
        if (PostureOf(agent) != null) CancelAction(world, agent);
        Depart(world, agent, aim, TripChoice(world, agent, aim, false));
    }
}
