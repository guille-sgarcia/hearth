using System;
using System.Linq;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

public class LaneWardrobeTests
{
    [Fact]
    public void FirstMorningAndOldSavesKeepDifferentWardrobes()
    {
        var lane = NewGames.Begin(7, "ash");
        Assert.Equal(9, lane.Agents.Select(a => a.Appearance.Top).Distinct().Count());
        Assert.Equal(9, lane.Agents.Select(a => a.Appearance.Hair).Distinct().Count());
        foreach (var agent in lane.Agents)
        {
            Assert.Empty(LookValidate.ValidateLook(agent.Look, LookData.CATALOGUE).Issues);
            Assert.Equal("everyday-1", agent.Wearing.Outfit);
            Assert.Contains(agent.Look.Outfits["everyday"], o => o.Id == PlayWardrobe.Cold);
            Assert.Equal("shoe.bare", agent.Look.Outfits["sleep"][0].Wear["shoes"].Id);
            Assert.NotEmpty(agent.Look.Outfits["party"]);
        }
        var old = Worlds.CreateWorld(7);
        var restored = SaveFormat.LoadWorld(SaveFormat.SaveWorld(old));
        Assert.Equal("long", restored.Agents[0].Appearance.Hair);
        Assert.Equal("croptop", restored.Agents[0].Appearance.TopStyle);
        Assert.Equal("waves", lane.Agents[0].Appearance.Hair);
        Assert.Equal("cardigan", lane.Agents[0].Appearance.TopStyle);
        var saved = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane));
        Assert.Equal(lane.Agents.Select(a => a.Appearance.Top), saved.Agents.Select(a => a.Appearance.Top));
    }

    [Fact]
    public void WeatherDoesNotSpendTheSimStreamOrBreakPlayerLocks()
    {
        var lane = Worlds.CreateLane(7);
        var mira = lane.Agents[0];
        var rng = lane.Rng;
        lane.Clock.Day = Enumerable.Range(1, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) < 8);
        Dress.Redress(lane, mira);
        Assert.Equal(PlayWardrobe.Cold, mira.Wearing.Outfit);
        Assert.Equal("boots", mira.Appearance.ShoeStyle);
        Dress.ChangeInto(lane, mira, "everyday", "player", "everyday-1");
        Assert.False(Dress.Redress(lane, mira));
        Assert.Equal("everyday-1", mira.Wearing.Outfit);
        Assert.Equal(rng, lane.Rng);
    }

    [Theory]
    [InlineData(21)]
    [InlineData(42)]
    public void RandomAndInheritedLooksResolveClashesAtAdmission(int seed)
    {
        var lane = Worlds.CreateLane(seed);
        var next = new RngStream(seed).Next;
        var cat = LookData.CATALOGUE;
        foreach (var a in lane.Agents)
        {
            var look = a == lane.Agents[^1]
                ? Genetics.ChildOf(lane.Agents[0].Look.Person, lane.Agents[1].Look.Person, cat, next)
                : LookRandom.RandomLook(cat, next);
            PlayWardrobe.Arriving(lane, look, a == lane.Agents[^1] ? 7 : 30, next);
            Assert.Empty(LookValidate.ValidateLook(look, cat).Issues);
            LookApply.SetLook(a, look);
        }
        Assert.Equal(9, lane.Agents.Select(a => a.Appearance.Top).Distinct().Count());
        Assert.All(lane.Agents, a => Assert.Contains(a.Look.Outfits["everyday"], o => o.Id == PlayWardrobe.Cold));
    }
}
