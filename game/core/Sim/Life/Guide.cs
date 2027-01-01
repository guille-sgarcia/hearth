using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>How far a new player has got. Only a new game has one; it is gone once done or dismissed.</summary>
public sealed class GuideState : JsObject
{
    public List<string> Done { get; set; } = new();
}

/// <summary>A thing to try: its id, what it is, and how.</summary>
public sealed record GuideStep(string Id, string Title, string How);

/// <summary>
/// The first day's list of things to try. Each is ticked when the player does the thing itself, in any order;
/// nothing waits for it and nothing is locked behind it.
/// </summary>
public static class Guide
{
    public static readonly GuideStep[] STEPS =
    {
        // (Short lines so they stand cleanly on one line over the player's portrait.)
        new("look", "Look around", "Hold the right button and drag"),
        new("use", "Use something", "Click a chair or a bed"),
        new("talk", "Talk to someone", "Click a person, then choose"),
        new("pace", "Change the pace", "Use the buttons by the clock"),
        new("needs", "See how they feel", "Click the portrait"),
        new("goal", "Pick a goal", "The star at the lower right"),
        new("homes", "Look at homes", FormattableString.Invariant($"The house at the top right, then Move house: a home with land from {HomePlots.Price + StarterHome.Price} marks")),
        new("build", "Try build mode", "Press B, or Build"),
    };

    /// <summary>Start it (a new game only).</summary>
    public static void Begin(World world)
    {
        if (!world.LifeOff) Life.Ensure(world).Guide = new GuideState();
    }

    public static bool Showing(World world) => world.Life?.Guide != null;

    /// <summary>The player did this. Returns true the first time it counts.</summary>
    public static bool Do(World world, string id)
    {
        var state = world.Life?.Guide;
        if (state == null || state.Done.Contains(id) || STEPS.All((step) => step.Id != id)) return false;
        state.Done.Add(id);
        if (state.Done.Count >= STEPS.Length)
        {
            world.Life!.Guide = null;
            Actions.Notify(world, "That is all of it. The rest is up to you");
        }
        return true;
    }

    public static void Dismiss(World world)
    {
        if (world.Life != null) world.Life.Guide = null;
    }

    public static void Clean(LifeState state)
    {
        if (state.Guide == null) return;
        state.Guide.Done = (state.Guide.Done ?? new()).Where((id) => STEPS.Any((step) => step.Id == id)).Distinct().ToList();
        if (state.Guide.Done.Count >= STEPS.Length) state.Guide = null;
    }
}
