using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Gone in the night. Somebody who leaves the lane because of what they did is alive and away: the tree says so, the house stands
/// empty, those who loved them are left with it, and the case is put away without a hearing.
/// </summary>
public static class Flight
{
    /// <summary>May they go? Nobody leaves a child who has only them; and the player goes on as somebody.</summary>
    public static string? MayGo(World world, Agent who)
    {
        if (!Grown.Is(who)) return "No";
        if (Law.Kept(world, who.Id)) return "They are locked in";
        if (Plots.OnlyCarer(world, who)) return "There is a child who has only them";
        return world.Agents.Exists((other) => other.Id != who.Id && Grown.Is(other) && !Law.Kept(world, other.Id)) ? null : "There would be nobody left to go on as";
    }

    internal static void Go(World world, Agent who, Case item)
    {
        if (MayGo(world, who) != null) return;
        var (id, name, now) = (who.Id, Life.First(who), Life.Now(world));
        var close = Passing.MoveAway(world, who);
        (item.Fled, item.State, item.Closed, item.Errand, item.Press, item.Hush) = (true, item.State == "solved" ? "solved" : "closed", now, null, null, null);
        // Going like that says it aloud: whoever sat for it, or waits to, goes free.
        if (item.Hearing is { } hearing && hearing.Who != id)
        {
            if (Crime.StateOf(world).Custody.Find((row) => row.CaseId == item.Id && row.Who == hearing.Who && row.State is "held" or "jail" or "parole") is { } sits)
            {
                Law.Release(world, sits.Id, Crime.TOWN, true);
                (item.State, item.Closed) = ("closed", now);
            }
        }
        Crime.Note(world, "fled", item, $"{name} has left the lane, and nobody knows where to", id);
        foreach (var (other, how, _) in close)
        {
            if (other.Life == null || !Grown.Is(other)) continue;
            if (how >= 40)
            {
                Life.Remember(world, other, "dark_fled", $"{name} went in the night, without a word", null, -0.6, 74, 0.002);
                Life.AddMoodlet(world, other, "dark:fled", $"{name} is gone, and did not say why", -9, "sad", 2880);
            }
            else Life.Remember(world, other, "dark_fled", $"{name} went in the night. So it was them", null, -0.2, 46);
        }
        Crime.Say(world, $"{name} has left the lane in the night", new() { id }, 96, $"{name} left the lane in the night. Nobody has to ask why any more");
    }
}
