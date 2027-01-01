using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// The lane the game opens. <see cref="CreateWorld"/> already houses all nine people (Ash, Birch,
/// Maple, Cedar, Willow, Moss and Orchard); it is the parity world the golden snapshots replay, so it
/// keeps the base sim's compressed day. <see cref="CreateLane"/> is that same world with the town's
/// daily rhythm on (night sleep to a wake time, meals at their hours) and the beds and sinks the four
/// newer houses were missing (<see cref="Furnish"/>), something to enjoy in each (<see cref="Furnish.Enjoy"/>), and with Ash House's bathroom walled in
/// (<see cref="TownState.AshBath"/>). Nobody is added here.
/// </summary>
public static partial class Worlds
{
    /// <summary>Start a new game. Saves already contain their own layouts.</summary>
    public static World CreateFurnishedLane(double seed = 1)
    {
        var world = CreateLane(seed);
        LaneInteriors.Arrange(world);
        return world;
    }

    /// <summary>The original lane before fitting out the houses, also used to replay older scenarios.</summary>
    public static World CreateLane(double seed = 1)
    {
        var world = CreateWorld(seed);
        foreach (var resident in world.Agents) PlayWardrobe.Classic(resident);
        Furnish.Ensure(world);
        Furnish.Enjoy(world);
        var town = Town.Ensure(world);
        town.Rhythm = true;
        town.AshBath = true;
        town.Costs = true;
        town.FairStart = true;
        BuildLife.SettleBath(world);
        Club.Ensure(world);
        Furnish.Settle(world, "ash");
        SocialStories.FirstImpressions(world);
        return world;
    }

    /// <summary>A look dressed the way a resident's is (for people who are drawn but not simulated).</summary>
    internal static Appearance DressedLook(double seed, string id, Appearance flat) => Dressed(seed, id, flat).Appearance;
}
