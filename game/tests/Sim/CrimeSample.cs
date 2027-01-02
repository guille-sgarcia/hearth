using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// A staged case for tests, of either side: Maren has gone for Hugo at home, one evening. Everything the records say of it is
/// set up here as the deed itself will leave it: where people were, who saw what, what was dropped. Never used by the game.
/// </summary>
public static class CrimeSample
{
    public const string DOER = "maren", VICTIM = "hugo", NEIGHBOUR = "nia", BYSTANDER = "tess", HEARER = "adele";

    public static World Lane(double seed = 7)
    {
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        return world;
    }

    /// <summary>A new game as it begins once dark stories and the small cases are for everybody (<see cref="Crime.NEW_GAMES"/>).</summary>
    public static World NewGame(double seed, string? household = null)
    {
        var world = Hearth.Core.Menu.NewGames.Begin(seed, household);
        Crime.SetDark(world, "everyone");
        Crime.SetPetty(world, true);
        return world;
    }

    public static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);

    /// <summary>The case, told to the police unless <paramref name="report"/> is false.</summary>
    public static Case Stage(World world, string kind = "attempt", bool report = true)
    {
        var at = Life.Now(world);
        var home = P(world, VICTIM).HomeChunkId;
        var item = Crime.Happened(world, kind, home, 26, -17, 0, VICTIM, DOER);
        void Was(string who, string place) => item.Stays.Add(new Stay { Who = who, Place = place, From = at - 60, Until = at + 60 });
        Was(DOER, home);
        Was(VICTIM, home);
        Was(NEIGHBOUR, "maple-house");
        Was(BYSTANDER, "cinder-green");
        Was(HEARER, "cinder-green");
        Clue Trace(string what, string shows, double strength, string text) => new()
        {
            CaseId = item.Id, Kind = what, Shows = shows, Strength = strength, Text = text, Place = home, X = 26, Z = -17, Spot = $"{home}/ground", Points = DOER, Maker = DOER, Source = "test",
        };
        var cloth = Trace("cloth", "means", 0.8, "A torn bit of russet wool");
        (cloth.Lab, cloth.Reading) = (true, "It is from Maren's cardigan");
        Crime.Leave(world, cloth);
        var step = Trace("trace", "chance", 0.3, "A boot print in the flower bed");
        (step.Spot, step.Fades, step.Reading) = ($"{home}/way", at + 2 * 1440, "Maren's boots fit it");
        Crime.Leave(world, step);
        var seen = Trace("seen", "chance", 0.8, "I saw Maren by Hugo's gate, about then");
        seen.Holder = NEIGHBOUR;
        Crime.Leave(world, seen);
        var row = Trace("quarrel", "motive", 0.7, "Maren and Hugo had it out last week. She said he would be sorry");
        row.Holder = HEARER;
        Crime.Leave(world, row);
        if (report) Crime.Report(world, item.Id, NEIGHBOUR);
        return item;
    }
}
