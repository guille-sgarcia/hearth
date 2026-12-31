using System.Collections.Generic;
using System.Linq;
using Xunit;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Tests.Sim;

public class WoolsTests
{
    [Fact]
    public void ThePeopleOfTheLaneHaveTheirOwnAndNobodyAtHomeSharesOne()
    {
        var world = Worlds.CreateWorld(7);
        foreach (var agent in world.Agents) Assert.NotNull(Wools.Of(Wools.For(world, agent).Name));
        Assert.Equal("berry", world.Agents.First((a) => a.Id == "mira").Wool);
        foreach (var home in world.Agents.GroupBy((a) => a.HouseholdId)) Assert.Equal(home.Count(), home.Select((a) => a.Wool).Distinct().Count());
    }

    [Fact]
    public void AStrangersWoolIsTheNearestFreeToTheirTop()
    {
        Assert.Equal("teal", Wools.Nearest("#2b6d67", new HashSet<string>()).Name);
        Assert.NotEqual("teal", Wools.Nearest("#2b6d67", new HashSet<string> { "teal" }).Name);
        // (No colour, half a colour and no free wool are all answered.)
        Assert.NotNull(Wools.Nearest("", new HashSet<string>()));
        Assert.NotNull(Wools.Nearest("#777777", Wools.ALL.Select((w) => w.Name).ToHashSet()));
    }

    [Fact]
    public void AWoolIsKeptWithTheSaveAndABrokenOneDropped()
    {
        var world = Worlds.CreateWorld(7);
        // (A lane nobody has looked at yet has none, and saves as it always did.)
        Assert.DoesNotContain("\"wool\"", SaveFormat.SaveWorld(world, "x"));
        world.Agents[0].Wool = "orchid";
        world.Agents[1].Wool = "mauve";
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        Assert.Equal("orchid", back.Agents[0].Wool);
        Assert.Equal("orchid", Wools.For(back, back.Agents[0]).Name);
        Assert.Null(back.Agents[1].Wool);
    }
}
