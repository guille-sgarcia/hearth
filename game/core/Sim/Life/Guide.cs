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
        new("look", "Look around", "Drag with the right button to turn, the wheel to come closer"),
        new("use", "Use something", "Click the fridge, a chair, a bed, and pick what to do"),
        new("talk", "Talk to someone", "Click a person, then one of the topics under their name"),
        new("pace", "Change the pace", "The buttons under the clock; Space stops the day"),
        new("needs", "See how they feel", "Open the mood, top left, for what is behind it"),
        new("goal", "Pick a goal", "Goals, top left: something to live toward"),
        new("homes", "Look at homes", $"Open Move to see plots and starter cottages from {HomePlots.Price + StarterHome.Price} marks including land"),
        new("build", "Try build mode", "Press B: move a chair, hang a picture"),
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
