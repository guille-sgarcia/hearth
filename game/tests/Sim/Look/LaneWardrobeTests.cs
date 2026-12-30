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
        lane.Clock.Day = Enumerable.Range(2, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) < 8);
        Dress.Redress(lane, mira);
        Assert.Equal(PlayWardrobe.Cold, mira.Wearing.Outfit);
        Assert.Equal("boots", mira.Appearance.ShoeStyle);
        double coldDay = lane.Clock.Day;
        lane.Clock.Day = Enumerable.Range(2, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) >= 8);
        Assert.True(Dress.Redress(lane, mira));
        Assert.Equal("everyday-1", mira.Wearing.Outfit);
        lane.Clock.Day = coldDay;
        Dress.ChangeInto(lane, mira, "everyday", "player", "everyday-1");
        Assert.False(Dress.Redress(lane, mira));
        Assert.Equal("everyday-1", mira.Wearing.Outfit);
        Assert.Equal(rng, lane.Rng);
    }

    [Fact]
    public void NativeDefaultsAndRandomPeopleDrawFromTheWardrobeBeforeAdmission()
    {
        var cat = LookData.CATALOGUE;
        var next = new RngStream(21).Next;
        var palette = PlayWardrobe.Collection.Select(set => set.Main).ToHashSet();
        for (int i = 0; i < 32; i++)
        {
            var look = i % 2 == 0 ? LookDefaults.NewLook("feminine", cat, next) : LookRandom.RandomLook(cat, next);
            var wear = look.Outfits["everyday"][0].Wear;
            var top = wear.TryGetValue("top", out var item) ? item : wear["full"];
            Assert.Contains(top.C!["primary"], palette);
            if (wear.TryGetValue("bottom", out var bottom) && bottom.Id is "bottom.mini" or "bottom.shorts" or "bottom.leggings")
                Assert.DoesNotContain(bottom.C!["primary"], new[] { "#865436", "#c1a37c" });
        }
    }

    [Theory]
    [InlineData(21)]
    [InlineData(42)]
    public void RandomAndInheritedLooksResolveClashesAtAdmission(int seed)
    {
        var lane = Worlds.CreateLane(seed);
        var next = new RngStream(seed).Next;
        var cat = LookData.CATALOGUE;
        for (int i = 0; i < lane.Agents.Count; i++)
        {
            var a = lane.Agents[i];
            var look = a == lane.Agents[^1]
                ? Genetics.ChildOf(lane.Agents[0].Look.Person, lane.Agents[1].Look.Person, cat, next)
                : LookRandom.RandomLook(cat, next);
            PlayWardrobe.Arriving(lane.Agents.Take(i), look, a == lane.Agents[^1] ? 7 : 30, next);
            Assert.Empty(LookValidate.ValidateLook(look, cat).Issues);
            LookApply.SetLook(a, look);
        }
        Assert.Equal(9, lane.Agents.Select(a => a.Appearance.Top).Distinct().Count());
        Assert.All(lane.Agents, a => Assert.Contains(a.Look.Outfits["everyday"], o => o.Id == PlayWardrobe.Cold));
    }

    [Fact]
    public void RepeatedDrawsStillGiveAFullLaneDistinctColours()
    {
        var lane = Worlds.CreateLane(7);
        while (lane.Agents.Count < Expect.ROOM_PLAYED)
        {
            var next = new RngStream(17).Next;
            var look = LookRandom.RandomLook(LookData.CATALOGUE, next);
            PlayWardrobe.Arriving(lane.Agents, look, 30, next);
            var agent = new Agent { AgeYears = 30 };
            LookApply.SetLook(agent, look);
            Assert.DoesNotContain(lane.Agents, other => other.Appearance.Top == agent.Appearance.Top);
            lane.Agents.Add(agent);
        }
    }

    [Fact]
    public void NativeChoicesSurviveProjectionAndSave()
    {
        var lane = Worlds.CreateLane(7);
        lane.Agents[0].Look.Person.Hair.Id = "hair.coils";
        lane.Agents[1].Look.Person.Hair.Id = "hair.locs";
        foreach (var a in lane.Agents) LookApply.SetLook(a, a.Look);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane));
        Assert.Equal("coils", loaded.Agents[0].Appearance.Hair);
        Assert.Equal("locs", loaded.Agents[1].Appearance.Hair);
        foreach (var (id, cut) in new[] { ("mira", "skinny"), ("jonah", "straight"), ("hugo", "wide") })
            Assert.Equal(cut, loaded.Agents.Single(a => a.Id == id).Appearance.Get("bottomCut"));
    }
}
