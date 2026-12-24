using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>How the young are drawn (<see cref="YoungLook"/>) and what the view is told of the smallest (<see cref="LittleView"/>).</summary>
public class YoungLookTests
{
    static World Lane()
    {
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        return world;
    }

    static (Agent A, Agent B) Couple(World world)
    {
        var (one, two) = (world.Agents.First((a) => a.Id == "adele"), world.Agents.First((a) => a.Id == "ren"));
        (one.AgeYears, two.AgeYears) = (32, 34);
        Life.Couple(world, one, two, "living");
        return (one, two);
    }

    static Appearance Bold() => Appearance.FromRender(Appearances.DEFAULT_APPEARANCE.ToRender()).With((look) =>
    {
        (look.TopStyle, look.BottomStyle, look.ShoeStyle, look.Hair, look.Earrings, look.Chest, look.LipTint) = ("croptop", "mini", "heels", "bald", "hoops", 0.9, 1);
        foreach (var (key, value) in new (string, object)[] { ("topNeck", "deep-vee"), ("bottomLength", "micro"), ("tights", "sheer"), ("facialHair", "full"), ("septum", "ring"), ("tattoos", "x"), ("shadowStyle", "smoky"), ("shadowAmount", 1.0) }) look.Set(key, value);
    });

    [Fact]
    public void WhateverIsPickedAYoungPersonWearsOrdinaryClothes()
    {
        for (var years = 2; years < 18; years++)
        {
            var look = YoungLook.Apply(Bold(), years);
            Assert.Equal("tee", look.TopStyle);
            Assert.Equal("skirt", look.BottomStyle);
            Assert.Equal("flats", look.ShoeStyle);
            Assert.Equal("studs", look.Earrings);
            Assert.NotEqual("bald", look.Hair);
            Assert.Equal(0, look.LipTint);
            Assert.True(look.Chest <= 0.3);
            Assert.Equal("crew", look.Get("topNeck"));
            foreach (var key in new[] { "facialHair", "septum", "shadowStyle" }) Assert.Equal("none", look.Get(key));
            Assert.Equal("", look.Get("tattoos"));
            Assert.Equal((double)years, YoungLook.YearsOf(look));
        }
    }

    [Fact]
    public void AGrownLookIsLeftExactlyAsItIs()
    {
        var before = Bold().ToRender();
        var after = YoungLook.Apply(Bold(), 18).ToRender();
        Assert.Equal(before.Keys, after.Keys);
        foreach (var key in before.Keys) Assert.Equal(before[key], after[key]);
        foreach (var agent in Lane().Agents) Assert.Null(YoungLook.YearsOf(agent.Appearance));
    }

    [Fact]
    public void TheyGrowATallerBodyAndASmallerHeadForItEachYear()
    {
        for (var years = 1; years <= 18; years++)
        {
            Assert.True(YoungLook.Size(years) > YoungLook.Size(years - 1));
            Assert.True(YoungLook.Head(years) < YoungLook.Head(years - 1));
        }
        Assert.Equal(1, YoungLook.Size(18));
        Assert.Equal(1, YoungLook.Head(18));
    }

    [Fact]
    public void AChildTakesLessRoomGrowsOnTheirBirthdayAndIsDrawnGrownAtEighteen()
    {
        var world = Lane();
        Couple(world);
        var id = Expect.Give(world, "adele", "ren", 7);
        var child = world.Agents.First((a) => a.Id == id);
        Assert.Equal(7, YoungLook.YearsOf(child.Appearance));
        var grown = LookProject.WornLook(child.Look, child.Wearing!, LookData.CATALOGUE);
        Assert.True(Bodies.BodyRadius(child.Appearance) < 0.8 * Bodies.BodyRadius(grown));
        child.AgeYears = 7.9999;
        SimLoop.Simulate(world, 120);
        Assert.Equal(8, YoungLook.YearsOf(child.Appearance));
        child.AgeYears = 17.9999;
        SimLoop.Simulate(world, 120);
        Assert.Null(YoungLook.YearsOf(child.Appearance));
        // And a save keeps them the size they are.
        child.AgeYears = 9.4;
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world)).Agents.First((a) => a.Id == child.Id);
        Assert.Equal(9, YoungLook.YearsOf(back.Appearance));
    }

    [Fact]
    public void TheViewIsToldOfABabyInArmsAndOfOneOnTheirFeet()
    {
        var world = Lane();
        var (a, _) = Couple(world);
        Expect.Give(world, "adele", "ren", 0.5);
        var infant = world.Life!.Family!.Infants[^1];
        var seen = new List<InfantSnapshot>();
        LittleView.Fill(world, seen);
        Assert.True(seen.Single().Swaddled);
        Assert.NotNull(seen[0].CotId);
        Assert.StartsWith("#", seen[0].Skin);
        (infant.Held, a.Life!.Carry, a.Life.CarryUntil, a.Action) = (a.Id, "baby", Life.Now(world) + 10, null);
        Assert.Equal("baby", Hearth.Core.Sim.Live.Held(world, a));
        infant.Years = 3;
        Assert.NotEqual("baby", Hearth.Core.Sim.Live.Held(world, a));
        LittleView.Fill(world, seen);
        Assert.False(seen[0].Swaddled);
        Assert.InRange(Math.Sqrt(Math.Pow(seen[0].X - a.X, 2) + Math.Pow(seen[0].Z - a.Z, 2)), 0.3, 0.6);
        infant.Held = null;
        LittleView.Fill(world, seen);
        var cot = world.Objects.First((obj) => obj.Id == seen[0].CotId);
        Assert.InRange(Math.Sqrt(Math.Pow(seen[0].X - cot.X, 2) + Math.Pow(seen[0].Z - cot.Z, 2)), 0.5, 2);
    }

    [Fact]
    public void SomeoneMadeInTheCreatorIsGrownEvenBesideAChild()
    {
        var world = Lane();
        Couple(world);
        var id = Expect.Give(world, "adele", "ren", 8);
        var child = world.Agents.First((a) => a.Id == id);
        world.Agents.Remove(child);
        world.Agents.Insert(0, child);
        var home = world.Households.First((h) => h.Id == child.HouseholdId);
        var made = CreatorDraft.AddAgent(world, home.Id, CreatorDraft.MembersOf(world, home.Id)[0]);
        Assert.True(Grown.Is(made!));
    }
}

static class LookWith
{
    public static Appearance With(this Appearance look, Action<Appearance> change) { change(look); return look; }
}
