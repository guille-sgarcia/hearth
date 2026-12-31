using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Whose say it is. The one place that knows who may be moved, or signed up for something, without being asked:
/// <list type="bullet">
/// <item>What the player has told somebody to do is done first, also after the player has gone on to control somebody else.</item>
/// <item>Nobody of the played household is sent anywhere, or made the host of anything, by a neighbour's story: a neighbour may come to them.</item>
/// <item>Whoever is set to do nothing by themselves goes only where the player has answered that they go.</item>
/// <item>A card is for the household it came to, while that is the one being played.</item>
/// </list>
/// </summary>
public static class Consent
{
    /// <summary>Control this person instead. What the one before was told to do goes on, and stays theirs to finish.</summary>
    public static void Control(World world, Agent next)
    {
        if (next.Role == "player") return;
        foreach (var agent in world.Agents) if (agent.Role == "player") Leave(agent);
        if (next.Action?.Type == "go") Actions.CancelAction(world, next);
        next.Role = "player";
        if (next.Life != null) next.Life.Told = null;
        world.Control ??= new Control();
        (world.Control.WishX, world.Control.WishZ) = (0, 0);
    }

    /// <summary>No longer the one controlled: a walk to nowhere ends, and what else they are at by the player's order is marked as that.</summary>
    internal static void Leave(Agent agent)
    {
        var self = Autonomy.PlayingSelf(agent);
        agent.Role = "resident";
        if (agent.Action?.Type == "go" && agent.Action.Next?.Type == "idle") agent.Action = null;
        if (agent.Life != null) agent.Life.Told = !self && Busy(agent) ? true : null;
    }

    static bool Busy(Agent agent) => agent.Queue is { Count: > 0 } || Channels.RunningActivities(agent).Count > 0;

    /// <summary>At something the player told them to do before going on to somebody else, or with more of it to come.</summary>
    public static bool Told(Agent agent) => agent.Role != "player" && agent.Life?.Told == true && Busy(agent);

    /// <summary>They choose for themselves again: the orders are done.</summary>
    internal static void Free(Agent agent) { if (agent.Life is { Told: not null } life) life.Told = null; }

    /// <summary>May what <paramref name="whose"/> has begun send this person somewhere now?</summary>
    internal static bool Moves(World world, string whose, Agent agent)
    {
        if (Told(agent)) return false;
        if (!LifeGoals.Played(world, agent)) return true;
        if (Director.Find(world, whose) is not { } owner || !LifeGoals.Played(world, owner)) return false;
        return agent.Role == "player" || agent.Id == whose || Autonomy.Acts(agent);
    }

    /// <summary>May something be put on the calendar in this person's name, by what <paramref name="by"/> does?</summary>
    internal static bool Hosts(World world, Agent by, Agent host) => by == host || !LifeGoals.Played(world, host) || LifeGoals.Played(world, by);

    /// <summary>What somebody left to themselves may settle on: nothing that needs a yes from the played household, who have not been asked.</summary>
    internal static bool Settles(StoryView view, StoryAnswer answer)
    {
        bool Theirs(Agent? agent) => agent != null && LifeGoals.Played(view.World, agent);
        if (LifeGoals.Played(view.World, view.Me) || !Theirs(view.Other) && !Theirs(view.Third)) return true;
        if (answer.Asks) return false;
        foreach (var key in new[] { answer.Goes, answer.Ends }.Distinct())
            if (key != null && view.Def.Doing(key)?.Go(view)?.Who.Any(Theirs) == true) return false;
        return true;
    }

    /// <summary>Is a card of theirs one for the player now?</summary>
    internal static bool Ours(World world, string id) => Director.Find(world, id) is { } who && LifeGoals.Played(world, who);
}
