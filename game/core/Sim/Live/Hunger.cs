using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Somebody starving eats. It comes before a bed to make, a chat, a bed to lie in and an evening out: they go to
/// the nearest food there is, wait their turn at it, and in a house with none (eight to a cupboard) somebody of the
/// lane who has some brings a plate over. They wake for it too. The played one is the player's to feed.
/// </summary>
public static class Hunger
{
    /// <summary>Below the first, food is the only thing chosen; below the second they get up for it, and go in the middle of a word.</summary>
    public const double STARVING = 12, WAKES = 8;
    const double FAR = 24;
    /// <summary>How much sooner than <see cref="WAKES"/> somebody breaks off an evening out when the food is right across the lane.</summary>
    internal const double LONG_WAY = 12;
    /// <summary>Minutes between two plates brought to the same person.</summary>
    const double PLATE_EVERY = 90;
    /// <summary>What a plate does.</summary>
    const double PLATE = 45;

    /// <summary>When company is left for food this far off: walking there costs its share too.</summary>
    static double Leaves(double far) => WAKES + Math.Min(LONG_WAY, far * 0.15);

    static bool Applies(World world, Agent agent) => Rhythm.On(world) && !world.LifeOff && agent.Life != null && Autonomy.Acts(agent);

    static bool Food(SimObject obj) => obj.Kind is "fridge" or "cupboard" && obj.Fixture != "bookcase";

    /// <summary>What they do about it, or null: they are not starving, or there is nothing they could go to now.</summary>
    public static Intent? Seek(World world, Agent agent) => Seek(world, agent, out _);

    static Intent? Seek(World world, Agent agent, out double far)
    {
        if (Larder(world, agent, out far) is not { } best) return null;
        // Somebody only on the way there, and not so hungry, lets them go first.
        if (GivesWay(world, agent, best) is { } first) { Actions.StopAction(world, first); first.ThinkAt = Life.Now(world) + 2; }
        return Intent.Use("eat", best.Id, Food(best) ? null : "eat");
    }

    /// <summary>It is time they went for something to eat, as far off as it is: whoever else wants them waits.</summary>
    internal static bool Calls(World world, Agent agent) => Larder(world, agent, out _) != null || Homeward(world, agent) != null;

    const string HOME = "Home for something to eat";

    /// <summary>
    /// The cupboard at home, when somebody else has spoken for it and it is a walk away: they start for home, and it will be free
    /// by the time they are there. (With eight to a cupboard one stood at a happening an hour off, waiting for it to be.)
    /// </summary>
    static SimObject? Homeward(World world, Agent agent)
    {
        if (agent.Role == "player" || agent.Needs.Hunger >= STARVING + FAR || !Applies(world, agent) || Upbringing.InClass(world, agent) != null || SocialStories.Appointment(world, agent) != null) return null;
        if (world.Objects.FirstOrDefault((obj) => obj.ChunkId == agent.HomeChunkId && Food(obj) && obj.Unreachable != true && obj.Servings is not <= 0 && !Headway.Avoids(world, agent, obj.Id)) is not { } piece) return null;
        var far = Math.Abs(piece.UseX - agent.X) + Math.Abs(piece.UseZ - agent.Z);
        return far > 20 && agent.Needs.Hunger < STARVING + Math.Min(FAR, far * 0.15) ? piece : null;
    }

    /// <summary>The nearest food they could go to, when it is time to; else null.</summary>
    static SimObject? Larder(World world, Agent agent, out double far)
    {
        far = double.PositiveInfinity;
        if (!(agent.Needs.Hunger < STARVING + FAR) || !Applies(world, agent)) return null;
        // (A promise is kept on an empty stomach, and a wedding on a very empty one.)
        var promised = SocialStories.Appointment(world, agent);
        if (promised != null && agent.Needs.Hunger >= (promised.Kind == "wedding" ? 3 : WAKES + LONG_WAY)) return null;
        // (In class there is something from home in their bag at noon, and nobody lets them out before: a hungry one set off for the
        // larder and was sat down again, over and over, until the bell.)
        if (agent.Needs.Hunger >= WAKES && Upbringing.InClass(world, agent) != null) return null;
        SimObject? best = null;
        foreach (var obj in world.Objects)
        {
            var home = obj.ChunkId == agent.HomeChunkId;
            var table = home && ObjectActions.FixtureOf(obj) == "table";
            if (!table && !Food(obj) || obj.Unreachable == true || Headway.Avoids(world, agent, obj.Id)) continue;
            if (!table && obj.Servings is <= 0 && agent.Carried?.Kind != "food") continue;
            if (!Households.MayEnter(world, agent, obj) || Actions.CafeShut(world, obj) || ObjectActions.ReservedBy(world, obj.Id, agent.Id) && !(home && GivesWay(world, agent, obj) != null)) continue;
            var way = Math.Abs(obj.UseX - agent.X) + Math.Abs(obj.UseZ - agent.Z) + ((obj.Story ?? 0) != (agent.Story ?? 0) ? 12 : 0) + (home ? 0 : 25);
            if (way >= far) continue;
            (best, far) = (obj, way);
        }
        // (Across the lane from the larder they set out while there is still time.)
        // The played one walks no faster for the day going by faster: sooner still.
        var slow = agent.Role == "player" ? Math.Clamp(world.Clock.TimeScale / Time.DEFAULT_TIMESCALE, 1, 6) : 1;
        if (best == null || agent.Needs.Hunger >= STARVING + Math.Min(FAR, far * 0.15 * slow)) return null;
        // (An evening out goes on while they would still get home in time: one stayed to the end of it, an hour's walk from the cupboard.)
        if (promised != null && promised.Kind != "wedding" && agent.Needs.Hunger >= Leaves(far)) return null;
        return best;
    }

    /// <summary>The one person who has spoken for this piece, if they are still walking to it, or have it further down their list, and can wait.</summary>
    static Agent? GivesWay(World world, Agent agent, SimObject obj)
    {
        Agent? one = null;
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id) continue;
            var running = Channels.RunningActivities(other);
            var at = running.Any((action) => action.Type == "use" && action.ObjectId == obj.Id);
            var coming = running.Any((action) => action.Type == "go" && action.Next?.ObjectId == obj.Id);
            if (!at && !coming && other.Queue?.Any((item) => item.ObjectId == obj.Id) != true) continue;
            if (at || one != null || other.Role == "player" || other.Needs.Hunger < agent.Needs.Hunger + 8 || running.Any((action) => action.Type is "shift" or "ride")) return null;
            one = other;
        }
        return one;
    }

    /// <summary>On the way to food, or at it.</summary>
    internal static bool Eating(World world, Agent agent) => Channels.RunningActivities(agent).Any((action) => Meal(world, action)) || agent.Queue?.Any((item) => item.Verb == "eat") == true;

    static bool Meal(World world, Action action)
    {
        if (action.Type == "use") return action.Verb == "eat" || action.Clip is "cook" or "snack" or "dish" or "eat";
        return action is { Type: "go", Next: { Type: "use" } next } && (next.Verb == "eat" || next.Clip is "cook" or "snack" or "dish" or "eat");
    }

    /// <summary>What nobody breaks off for a meal: a shift, a ride, what is ending anyway, and a little one being seen to.</summary>
    static bool Bound(Action action) => action.Type is "shift" or "ride" || action.Stage == "exit" || action.Next?.Type is "shift" or "board" or "arrive" ||
        Care.LABELS.Contains(action.Label ?? action.Next?.Label ?? "");

    /// <summary>Once a sim minute: whoever is starving drops what they are at, if there is food to be had for it.</summary>
    public static void Tick(World world)
    {
        if (!Rhythm.On(world) || world.LifeOff) return;
        foreach (var agent in world.Agents) LetGo(world, agent);
        foreach (var agent in world.Agents)
        {
            if (agent.Role == "player" || agent.Needs.Hunger >= STARVING + FAR || !Applies(world, agent) || Eating(world, agent)) continue;
            var running = Channels.RunningActivities(agent);
            if (running.Any(Bound)) continue;
            var asleep = SocialModel.PostureOf(agent) == "sleep";
            if (asleep && agent.Needs.Hunger >= WAKES) continue;
            if (Seek(world, agent, out var far) is { } food)
            {
                // (In company they finish the line first, while they can: Autonomy.Interrupts.)
                if (Channels.LiveTalk(agent) != null && agent.Needs.Hunger >= Leaves(far)) continue;
                if (running.Count == 0 && SocialModel.GroupOf(world, agent.Id) == null) { agent.ThinkAt = Math.Min(agent.ThinkAt, Life.Now(world)); continue; }
                if (SocialModel.GroupOf(world, agent.Id) != null) Chatter.Leave(world, agent);
                Actions.StopAction(world, agent);
                Autonomy.Note(world, agent, food, asleep ? "Woke up starving" : "Starving");
                agent.ThinkAt = Life.Now(world);
            }
            else if (Homeward(world, agent) is { } piece)
            {
                // (On their way there already, to bed or whatever else, is on their way there.)
                if (asleep || running.Any((action) => action.Type == "go" && action.Waypoints is { Count: > 0 } ahead && Math.Abs(ahead[^1].X - piece.UseX) + Math.Abs(ahead[^1].Z - piece.UseZ) < 14)) continue;
                var way = Math.Abs(piece.UseX - agent.X) + Math.Abs(piece.UseZ - agent.Z);
                if (Channels.LiveTalk(agent) != null && agent.Needs.Hunger >= Leaves(way)) continue;
                Actions.SendAbout(world, agent, piece.UseX, piece.UseZ, piece.Story ?? 0, HOME);
                agent.ThinkAt = Life.Now(world) + way;
            }
            else if (agent.Needs.Hunger < WAKES) Ask(world, agent);
        }
    }

    /// <summary>
    /// Asleep, nobody is still at the cupboard. (Gone to bed with the last of a meal in hand, it was only put by till the morning,
    /// and the cupboard with it: nobody else of the house could eat all night.)
    /// </summary>
    static void LetGo(World world, Agent agent)
    {
        if (agent.Channels?.Paused is not { Count: > 0 } paused || SocialModel.PostureOf(agent) != "sleep") return;
        foreach (var row in paused.Where((row) => row.Action.Type == "use").ToList())
        {
            if (world.Objects.FirstOrDefault((obj) => obj.Id == row.Action.ObjectId) is not { } piece || !Food(piece)) continue;
            paused.Remove(row);
            if (piece.OccupantId == agent.Id) piece.OccupantId = null;
        }
    }

    /// <summary>Nothing in the house they could get to: somebody who has some brings a plate over, out of their own larder.</summary>
    static void Ask(World world, Agent agent)
    {
        var now = Life.Now(world);
        if (!Commute.AtHome(agent) || now - (agent.Life!.Plate ?? double.NegativeInfinity) < PLATE_EVERY) return;
        // (A cupboard with somebody at it is a queue, and a queue moves.)
        if (world.Objects.Any((obj) => obj.ChunkId == agent.HomeChunkId && Food(obj) && obj.Unreachable != true && obj.Servings is not <= 0 && !Headway.Avoids(world, agent, obj.Id)) && agent.Needs.Hunger > 5) return;
        var helper = world.Agents.Where((other) => other.Id != agent.Id && other.Role != "player" && Grown.Is(other) && other.Life != null && SocialModel.PostureOf(other) is not ("sleep" or "work") && other.Action?.Type != "ride" && Stores(world, other) != null)
            .OrderBy((other) => other.HouseholdId == agent.HouseholdId ? 0 : 1).ThenBy((other) => -Family.Fondness(world, other, agent.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault()
            // In the small hours they knock somebody up.
            ?? world.Agents.Where((other) => other.Id != agent.Id && other.Role != "player" && Grown.Is(other) && other.Life != null && SocialModel.PostureOf(other) != "work" && Stores(world, other) != null)
                .OrderBy((other) => -Family.Fondness(world, other, agent.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
        if (helper == null) return;
        Stores(world, helper)!.Servings -= 1;
        agent.Life.Plate = now;
        if (SocialModel.PostureOf(agent) == "sleep") Actions.StopAction(world, agent);
        agent.Needs.Hunger = Needs.ClampNeed(agent.Needs.Hunger + PLATE);
        agent.Carried = new Carried { Kind = "dish", Dirty = true };
        agent.ThinkAt = now;
        var (me, them) = (Life.First(agent), Life.First(helper));
        SocialModel.Nudge(world, agent.Id, helper.Id, ("friendship", 3), ("trust", 3));
        Life.Remember(world, agent, "helped", helper.HouseholdId == agent.HouseholdId ? $"{them} gave me what there was" : $"{them} brought me a plate when we had nothing in", helper.Id, 0.35, 44);
        Life.Remember(world, helper, "helped", $"Took {me} a plate of something", agent.Id, 0.2, 36);
        if (Family.Played(world, agent.HouseholdId)) Actions.Notify(world, $"{them} brought {me} a plate");
    }

    /// <summary>What a grown-up has in at home to give.</summary>
    static SimObject? Stores(World world, Agent agent) => world.Objects.FirstOrDefault((obj) => obj.ChunkId == agent.HomeChunkId && Food(obj) && obj.Unreachable != true && obj.Servings is >= 1);
}
