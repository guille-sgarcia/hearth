using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// Plants get thirsty. Every piece with the plant fixture (the Furnish shelf's plants) keeps the minute it
/// was last watered in <see cref="LifeState.Watered"/>. After <see cref="THIRSTY_AFTER"/> it is thirsty: its
/// card says so, the household's residents want to water it (the tidy and the diligent sooner), and a
/// plant left past <see cref="WILTING_AFTER"/> wilts and gets on the nerves of whoever lives with it.
/// </summary>
public static class Plants
{
    /// <summary>Two sim days.</summary>
    public const double THIRSTY_AFTER = 2880;
    /// <summary>Four sim days.</summary>
    public const double WILTING_AFTER = 5760;
    const string THIRSTY = " (thirsty)";
    const string WILTING = " (wilting)";

    static bool IsPlant(SimObject obj) => ObjectActions.FixtureOf(obj) == "plant";

    /// <summary>0 just watered, 1 thirsty, 2 wilting (and more past it).</summary>
    public static double Thirst(World world, SimObject obj)
    {
        var watered = world.Life?.Watered;
        if (watered == null || !watered.TryGetValue(obj.Id, out var at)) return 0;
        return Math.Max(0, (Life.Now(world) - at) / THIRSTY_AFTER);
    }

    public static bool Thirsty(World world, SimObject obj) => IsPlant(obj) && Thirst(world, obj) >= 1;

    /// <summary>Once a sim minute: note new plants, forget cleared ones, keep each card's label honest.</summary>
    public static void Tick(World world)
    {
        var state = world.Life;
        if (state == null) return;
        var now = Life.Now(world);
        HashSet<string>? seen = null;
        foreach (var obj in world.Objects)
        {
            if (!IsPlant(obj)) continue;
            (seen ??= new HashSet<string>()).Add(obj.Id);
            state.Watered ??= new OrderedMap<double>();
            if (!state.Watered.ContainsKey(obj.Id)) state.Watered[obj.Id] = now;
            Label(obj, Thirst(world, obj));
        }
        if (state.Watered == null) return;
        foreach (var id in state.Watered.Keys.ToList())
        {
            if (seen == null || !seen.Contains(id)) state.Watered.Remove(id);
        }
        if (state.Watered.Count == 0) state.Watered = null;
        // A wilting plant at home is a small, steady grumble for the household (the neat mind it more).
        if (seen == null || Math.Floor(now) % 60 != 0) return;
        foreach (var obj in world.Objects)
        {
            if (!IsPlant(obj) || Thirst(world, obj) < WILTING_AFTER / THIRSTY_AFTER) continue;
            foreach (var agent in world.Agents)
            {
                if (agent.Life == null || agent.HomeChunkId != obj.ChunkId || Layout.ChunkContaining(agent.X, agent.Z)?.Id != obj.ChunkId) continue;
                var neat = Needs.TraitAxis(agent.Traits.Neatness, 0.5);
                Life.AddMoodlet(world, agent, "wilting", "The plant is wilting", neat > 0.2 ? -3 : -1, "tense", 90);
            }
        }
    }

    static void Label(SimObject obj, double thirst)
    {
        var bare = obj.Label.Replace(THIRSTY, "").Replace(WILTING, "");
        var next = thirst >= WILTING_AFTER / THIRSTY_AFTER ? bare + WILTING : thirst >= 1 ? bare + THIRSTY : bare;
        if (next != obj.Label) obj.Label = next;
    }

    /// <summary>A plant was watered: its thirst starts again, and a thirsty one is a small satisfaction.</summary>
    public static void Watered(World world, Agent agent, SimObject obj)
    {
        var state = world.Life ?? Life.Ensure(world);
        var was = Thirst(world, obj);
        state.Watered ??= new OrderedMap<double>();
        state.Watered[obj.Id] = Life.Now(world);
        Label(obj, 0);
        if (was >= 1) Life.AddMoodlet(world, agent, "watered", was >= WILTING_AFTER / THIRSTY_AFTER ? "Saved the plant" : "Watered the plant", 3, "content", 180);
    }

    /// <summary>A resident's own wish to water a thirsty plant at home (<see cref="LiveOffers.Offer"/>).</summary>
    public static double Want(World world, Agent agent, SimObject obj)
    {
        var thirst = Thirst(world, obj);
        if (thirst < 1) return double.NegativeInfinity;
        var care = Needs.TraitAxis(agent.Traits.Neatness, 0.5) * 10 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 5;
        // A visibly wilting plant competes with routine chores even when
        // the resident has already met their own need for purpose.
        var wilting = thirst >= WILTING_AFTER / THIRSTY_AFTER;
        return 12 + Math.Min(2, thirst) * 9 + care + (wilting ? 30 : 0);
    }
}
