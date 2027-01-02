using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Whose say it is. The one place that knows who may be moved, or signed up for something, without being asked:
/// <list type="bullet">
/// <item>What the player has told somebody to do is done to the end, also after the player has gone on to control somebody else. Only hunger or tiredness at its worst, a danger, or a later
/// order breaks into it (<see cref="Yields"/>, asked by all that would), and whatever does, what was left is taken up again after (<see cref="SetAside"/>, where every stop goes through).</item>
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
        // (A walk of their own choosing ends here. What the player told them to do before is still what the player told them.)
        var told = Told(next);
        if (!told && next.Action?.Type == "go") Actions.CancelAction(world, next);
        next.Role = "player";
        if (next.Life is { } life)
        {
            var left = life.Aside;
            (life.Told, life.Aside) = (null, null);
            if (left is { Count: > 0 }) next.Queue = left.Concat(next.Queue ?? new()).ToList();
        }
        if (told && Channels.RunningActivities(next).Count == 0) Actions.PromoteQueue(world, next, true);
        world.Control ??= new Control();
        (world.Control.WishX, world.Control.WishZ) = (0, 0);
    }

    /// <summary>
    /// Who is next by Tab: the people of <paramref name="home"/> first, where the player set out from, then house by house. The order does not go by who is
    /// controlled, or one step back would not undo one forward.
    /// </summary>
    public static string? Next(IEnumerable<(string Id, string Household)> people, string? controlled, string? home, int step)
    {
        var ring = people.Where((one) => one.Household.Length > 0).OrderBy((one) => one.Household == home ? 0 : 1).ThenBy((one) => one.Household, StringComparer.Ordinal).Select((one) => one.Id).ToList();
        if (ring.Count == 0) return null;
        var at = controlled == null ? -1 : ring.IndexOf(controlled);
        return ring[((at < 0 ? 0 : at + step) % ring.Count + ring.Count) % ring.Count];
    }

    /// <summary>No longer the one controlled: a stroll of their own ends, and what they are at by the player's order, a walk too, is marked as that.</summary>
    internal static void Leave(Agent agent)
    {
        var self = Autonomy.PlayingSelf(agent);
        agent.Role = "resident";
        if (self && agent.Action?.Type == "go" && agent.Action.Next?.Type == "idle") agent.Action = null;
        if (agent.Life != null) agent.Life.Told = !self && Busy(agent) ? true : null;
    }

    static bool Busy(Agent agent) => agent.Queue is { Count: > 0 } || Channels.RunningActivities(agent).Count > 0;

    /// <summary>At something the player told them to do before going on to somebody else, or with more of it to come.</summary>
    public static bool Told(Agent agent) => agent.Role != "player" && agent.Life is { } life && (life.Told == true && Busy(agent) || life.Aside is { Count: > 0 });

    /// <summary>They choose for themselves: the orders are done, or what comes next on the list is not to be had yet.</summary>
    internal static void Free(Agent agent)
    {
        if (agent.Life is not { Told: not null } life) return;
        if (life.Told == true && agent.Role != "player" && agent.Queue is { Count: > 0 } list) (life.Aside, agent.Queue) = ((life.Aside ?? new()).Concat(list).ToList(), new());
        life.Told = null;
    }

    /// <summary>What would break into what somebody is at.</summary>
    internal enum Breaks { Need, Danger, Wish }

    /// <summary>So hungry or so tired that it comes before what anybody has told them.</summary>
    internal static bool Critical(Agent agent) => agent.Needs.Hunger < Hunger.STARVING || agent.Needs.Energy < 6;

    /// <summary>Does what they are at give way to this? Anything of their own choosing does; what the player told them only to a need at its worst, or a danger.</summary>
    internal static bool Yields(Agent agent, Breaks why) => !Told(agent) && !(agent.Role == "player" && !Autonomy.PlayingSelf(agent) && Busy(agent)) || why == Breaks.Danger || why == Breaks.Need && Critical(agent);

    /// <summary>What they were told to do next is at a piece somebody else is using: until it is free there is time for work, or school.</summary>
    internal static bool Waits(World world, Agent agent) => agent.Role != "player" && agent.Life is { Aside: { Count: > 0 } left } life && life.Told != true
        && (Upbringing.Out(world, agent) || left.Find((one) => Ready(world, one)) is not { } first || first.To == null && ObjectActions.ReservedBy(world, first.ObjectId, agent.Id));

    static bool Ready(World world, QueuedUse one) => !(one.From > Life.Now(world));

    /// <summary>
    /// What the player told somebody other than the one they control could not be got to: somebody stands in the way, or sits on the only side of it. Nobody hears of that, so
    /// it is not dropped: they try again after a while, and each time after a longer one. Only when that has come to nothing too is it let go, and said.
    /// </summary>
    internal static void Later(World world, Agent agent, QueuedUse one)
    {
        if (agent.Role == "player" || agent.Life is not { Told: true } life) return;
        one.Tries = (one.Tries ?? 0) + 1;
        if (one.Tries > TRIES)
        {
            if (LifeGoals.Played(world, agent)) Actions.Notify(world, $"{Life.First(agent)} could not get to the {world.Objects.Find((obj) => obj.Id == one.ObjectId)?.Label.ToLowerInvariant() ?? "place"}");
            return;
        }
        one.From = Life.Now(world) + 15 * Math.Pow(2, one.Tries.Value - 1);
        (life.Aside ??= new()).Add(one);
    }

    const double TRIES = 4;

    /// <summary>The same for a walk given up on the way.</summary>
    internal static void Balked(World world, Agent agent, Action walk) { if (walk.Next?.Type == "use" && agent.Role != "player" && agent.Life?.Told == true && Order(walk) is { } one) Later(world, agent, one); }

    /// <summary>They are being stopped, whoever by: what the player had told them, and is not done, is kept for after.</summary>
    internal static void SetAside(Agent agent)
    {
        if (agent.Role == "player" || agent.Life is not { Told: true } life || !Busy(agent)) return;
        life.Told = null;
        var left = Channels.ActivitiesOf(agent).Select(Order).Where((one) => one != null).Select((one) => one!).Concat(agent.Queue ?? new()).Concat(life.Aside ?? new()).ToList();
        if (left.Count > 0) life.Aside = left;
    }

    /// <summary>
    /// The player's own Stop, on whoever's card it is; every button for it comes here. What they are at and all that was to come after it is done with, and nothing is
    /// kept for later. With a <paramref name="channel"/>, on one of several things they do at once: that one ends, and the rest and the list stand (<see cref="Actions.StopOne"/>).
    /// </summary>
    public static void Stop(World world, Agent agent, string channel = "")
    {
        var one = channel.Length > 0;
        // (It ended by itself a moment before: then there is nothing to stop, and the list is not dropped for it.)
        if (one && Channels.EnsureChannels(agent).Get(channel) == null) return;
        if ((!one || Channels.RunningActivities(agent).Count < 2) && agent.Life is { } life) (life.Told, life.Aside) = (null, null);
        if (one) Actions.StopOne(world, agent, channel);
        else Actions.StopAction(world, agent, asked: true);
        if (!one || channel == "posture") Plots.Stopped(world, agent);
    }

    /// <summary>
    /// The player's Stop on something that is paused just now, for a hug on the way: it is over, and the hug goes on. The list behind it goes with it as in
    /// <see cref="Stop"/>: from a card always, and from one of several things only when there was nothing else.
    /// </summary>
    public static void StopPaused(World world, Agent agent, Action action, string channel = "")
    {
        var list = channel.Length == 0 || !Channels.ActivitiesOf(agent).Exists((one) => one != action && one is not { Type: "talk", Stage: "touch" or "greeting" });
        if (list && agent.Life is { } life) (life.Told, life.Aside) = (null, null);
        Actions.StopPaused(world, agent, action, list);
    }

    /// <summary>One thing they were at is over, and the rest of the list stands.</summary>
    internal static void Ended(World world, Agent agent)
    {
        var (list, told) = (agent.Queue, agent.Life?.Told);
        if (agent.Life != null) agent.Life.Told = null;
        Actions.StopAction(world, agent);
        if (list is not { Count: > 0 }) return;
        agent.Queue = list;
        if (agent.Life != null) agent.Life.Told = told;
    }

    /// <summary>What somebody is doing, or on the way to do, as it would stand on their list. Null: nothing that can be taken up again.</summary>
    static QueuedUse? Order(Action action)
    {
        if (action.Type == "use" && action.Clip != "answer" && action.Stage != "exit" && action.ObjectId != null && action.Verb != null)
            return new() { ObjectId = action.ObjectId, Verb = action.Verb, Clip = action.Clip ?? "", Label = action.Label ?? "", Hold = Math.Max(1, action.Remaining ?? 1), UntilRested = action.UntilRested, PantryId = action.PantryId };
        if (action.Type != "go" || action.Next is not { } next) return null;
        if (next.Type == "use" && next.ObjectId != null && next.Verb != null)
            return new() { ObjectId = next.ObjectId, Verb = next.Verb, Clip = next.Clip ?? "", Label = next.Label ?? "", Hold = next.Hold ?? 1, UntilRested = next.UntilRested, PantryId = next.PantryId, Tries = next.Tries };
        return next.Type == "idle" && next.Label != null && next.Label.StartsWith("Go ", StringComparison.Ordinal) && action.Waypoints is { Count: > 0 } way ? new() { ObjectId = "", Verb = "sit", Clip = "sit", Label = next.Label, To = new() { X = way[^1].X, Z = way[^1].Z, Story = way[^1].Story ?? 0 } } : null;
    }

    /// <summary>Each life minute: whoever had to leave what they were told, and has seen to what could not wait, goes back to it.</summary>
    internal static void Tick(World world)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Role == "player" || agent.Life is not { Aside: { Count: > 0 } left } life) continue;
            // (What is not there any more cannot be done to the end.)
            left.RemoveAll((one) => one.To == null && world.Objects.All((obj) => obj.Id != one.ObjectId || obj.Unreachable == true));
            if (left.Count == 0) { life.Aside = null; continue; }
            if (Critical(agent) || Hunger.Eating(world, agent) || SocialModel.PostureOf(agent) is "sleep" or "work" || life.Tend > Life.Now(world) || SocialModel.GroupOf(world, agent.Id) != null) continue;
            var running = Channels.RunningActivities(agent);
            if (running.Any((action) => action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board" or "arrive")) continue;
            // (Nor out of class, as not from a shift: it is for after school.)
            if (Upbringing.Out(world, agent)) continue;
            // (Somebody is at it still, or they could not get there a moment ago: until then there is time for something else.)
            var ready = left.FindAll((one) => Ready(world, one));
            if (ready.Count == 0 || ready[0].To == null && ObjectActions.ReservedBy(world, ready[0].ObjectId, agent.Id)) continue;
            if (running.Any((action) => action.Type == "go" && action.Next?.Type == "idle")) Actions.CancelAction(world, agent);
            left.RemoveAll(ready.Contains);
            agent.Queue = ready.Concat(agent.Queue ?? new()).ToList();
            (life.Aside, life.Told) = (left.Count > 0 ? left : null, true);
            Actions.PromoteQueue(world, agent, true);
        }
    }

    /// <summary>May what <paramref name="whose"/> has begun send this person somewhere now?</summary>
    internal static bool Moves(World world, string whose, Agent agent, bool asked = false)
    {
        if (Told(agent)) return false;
        // (Set to do nothing, they go where the player has answered that they go, whoever is being played by now, and nowhere else.)
        if (!Autonomy.Acts(agent) && agent.Role != "player") return asked && agent.Id == whose;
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
        // (Nor anything that would walk about somebody who has been set to do nothing.)
        foreach (var key in new[] { answer.Goes, answer.Ends }.Distinct())
            if (key != null && view.Def.Doing(key)?.Go(view)?.Who.Any((agent) => !Autonomy.Acts(agent)) == true) return false;
        if (LifeGoals.Played(view.World, view.Me) || !Theirs(view.Other) && !Theirs(view.Third)) return true;
        if (answer.Asks) return false;
        foreach (var key in new[] { answer.Goes, answer.Ends }.Distinct())
            if (key != null && view.Def.Doing(key)?.Go(view)?.Who.Any(Theirs) == true) return false;
        return true;
    }

    /// <summary>Is a card of theirs one for the player now?</summary>
    internal static bool Ours(World world, string id) => Director.Find(world, id) is { } who && LifeGoals.Played(world, who);
}
