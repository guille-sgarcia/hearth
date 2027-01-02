using System.Linq;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Menu;

[Collection("Walk field")]
public class NewGamesTests : System.IDisposable
{
    public void Dispose()
    {
        BuildLife.ResetPublished();
        Hearth.Core.Building.Occupy.SetWalkField(null);
    }

    [Fact]
    public void EveryHouseholdCanBeBegunByAnyoneInIt()
    {
        var homes = NewGames.Homes(Worlds.CreateLane(7));
        Assert.True(homes.Count >= 7);
        foreach (var home in homes)
            foreach (var person in home.People)
            {
                var world = NewGames.Begin(7, home.Id, person.Id);
                var player = Assert.Single(world.Agents.Where((agent) => agent.Role == "player"));
                Assert.Equal((person.Id, home.Id), (player.Id, player.HouseholdId));
            }
    }

    [Fact]
    public void StorySettingsCarryThroughNewGameAndLoad()
    {
        var game = new NewGame(NewGames.CLASSIC, 7) { Dark = "off", Petty = false };
        var world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(NewGames.Begin(game)));
        Assert.Equal("off", Crime.DarkOf(world));
        Assert.False(Crime.Petty(world));
        var player = world.Agents.Single(agent => agent.Role == "player");
        Hearth.Hud.HudSimCommands.Apply(world, new Hearth.Hud.JusticeRequest(player.Id, null, new("dark", "mine")));
        Assert.Equal("mine", Hearth.Hud.HudCapture.Capture(world)!.Justice!.Options.Dark);
        Assert.False(Crime.Petty(world));
    }

    [Fact]
    public void WithNothingChosenTheMenuAndDirectNewGameAgree()
    {
        var plain = Worlds.CreateFurnishedLane(7);
        Guide.Begin(plain);
        Crime.Begin(plain);
        Assert.Equal("everyone", Crime.DarkOf(plain));
        Assert.True(Crime.Petty(plain));
        Assert.Equal(SaveFormat.SaveWorld(plain, "x"), SaveFormat.SaveWorld(NewGames.Begin(7, null), "x"));
        // Someone from another house, or nobody at all, is not put in.
        var first = plain.Households[0].Id;
        var stranger = plain.Agents.First((agent) => agent.HouseholdId != first).Id;
        Assert.Equal(first, NewGames.Begin(7, first, stranger).Agents.First((agent) => agent.Role == "player").HouseholdId);
    }

    [Fact]
    public void TheDaysLuckDiffersButThePeopleDoNot()
    {
        World one = NewGames.Begin(7, null, chance: 0.2), two = NewGames.Begin(7, null, chance: 0.8);
        Assert.NotEqual(one.Rng, two.Rng);
        Assert.Equal(one.Agents.Select((agent) => agent.Name), two.Agents.Select((agent) => agent.Name));
        SimLoop.Simulate(one, 30);
        SaveFormat.LoadWorld(SaveFormat.SaveWorld(one));
    }
}
