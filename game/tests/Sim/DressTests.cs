using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/dress.test.ts.</summary>
public class DressTests
{
    static (World World, Agent Mira) Setup(double seed = 1)
    {
        var world = Worlds.CreateWorld(seed);
        return (world, SimulateTests.Person(world, "mira"));
    }

    /// <summary>
    /// Give the agent n outfits for an occasion (copies) and random rotation. The TypeScript adds them
    /// with editLook's outfitAdd, which is not ported; the copies here get fresh ids the same way.
    /// </summary>
    static void Many(Agent agent, string occasion, int n)
    {
        var look = JsJson.Clone(agent.Look);
        var list = look.Outfits[occasion];
        for (var i = 1; i < n; i++)
        {
            var copy = JsJson.Clone(list[0]);
            var k = list.Count + 1;
            while (list.Any((o) => o.Id == $"{occasion}-{k}")) k += 1;
            copy.Id = $"{occasion}-{k}";
            list.Add(copy);
        }
        look.Rotate = "random";
        LookApply.SetLook(agent, look);
    }

    static SimObject Bed(World world) => world.Objects.First((o) => o.Kind == "bed");

    [Fact]
    public void ChangesIntoSleepwearForBedAndBackToEverydayOnWaking()
    {
        var (world, mira) = Setup();
        var before = JsJson.Stringify(mira.Appearance.ToRender());
        mira.Action = new SimAction { Type = "use", ObjectId = Bed(world).Id, Verb = "sleep", Remaining = 1 };
        Assert.Equal("sleep", Dress.OccasionFor(world, mira));
        Assert.True(Dress.Redress(world, mira));
        Assert.Equal("sleep", mira.Wearing.Occasion);
        Assert.Equal("barefoot", mira.Appearance.ShoeStyle);
        Actions.ProgressAction(world, mira, 0.1, 5);
        Assert.Equal("use", mira.Action?.Type);
        Assert.Equal("exit", mira.Action!.Stage);
        Assert.Equal("sleep", mira.Wearing.Occasion);
        for (var i = 0; i < 100 && mira.Action != null; i++) Actions.ProgressAction(world, mira, 0.1, 0);
        Assert.Null(mira.Action);
        Assert.Equal("everyday", mira.Wearing.Occasion);
        Assert.Equal(before, JsJson.Stringify(mira.Appearance.ToRender()));
    }

    [Fact]
    public void WakesIntoEverydayWhenSleepIsCancelled()
    {
        var (world, mira) = Setup();
        mira.Action = new SimAction { Type = "use", ObjectId = Bed(world).Id, Verb = "sleep", Remaining = 60 };
        Dress.Redress(world, mira);
        Actions.CancelAction(world, mira);
        Assert.Equal("everyday", mira.Wearing.Occasion);
    }

    [Fact]
    public void WearsActiveClothesForAPhysicalShiftAndEverydayForADeskOne()
    {
        var (world, mira) = Setup();
        var physical = Workplaces.WORK_SITES.First((s) => s.Dress == "active");
        var desk = Workplaces.WORK_SITES.First((s) => s.Dress == null);
        Shift.BeginShift(mira, physical.Id, world);
        Assert.Equal("active", mira.Wearing.Occasion);
        Actions.CancelAction(world, mira);
        Assert.Equal("everyday", mira.Wearing.Occasion);
        Shift.BeginShift(mira, desk.Id, world);
        Assert.Equal("everyday", mira.Wearing.Occasion);
    }

    [Fact]
    public void RespectsAPlayersChoiceUntilTheNextSleep()
    {
        var (world, mira) = Setup();
        Assert.True(Dress.ChangeInto(world, mira, "party", "player"));
        Assert.Equal("party", mira.Wearing.Occasion);
        mira.Action = new SimAction { Type = "use", ObjectId = "ash-fridge", Verb = "eat", Remaining = 5 };
        Assert.False(Dress.Redress(world, mira));
        Assert.Equal("party", mira.Wearing.Occasion);
        mira.Action = new SimAction { Type = "use", ObjectId = Bed(world).Id, Verb = "sleep", Remaining = 5 };
        Assert.True(Dress.Redress(world, mira));
        Assert.Equal("sleep", mira.Wearing.Occasion);
        Assert.Null(mira.DressLock);
        Dress.ChangeInto(world, mira, "formal", "player");
        world.Clock.Day += 2;
        mira.Action = null;
        Assert.True(Dress.Redress(world, mira));
        Assert.Equal("everyday", mira.Wearing.Occasion);
    }

    [Fact]
    public void DoesNotRepeatTheLastOutfitWhenThereIsAChoice()
    {
        var (world, mira) = Setup();
        Many(mira, "sleep", 3);
        var last = "";
        for (var i = 0; i < 30; i++)
        {
            Dress.ChangeInto(world, mira, "sleep", "sleep");
            Assert.NotEqual(last, mira.Wearing.Outfit);
            last = mira.Wearing.Outfit;
            Dress.ChangeInto(world, mira, "everyday", "wake");
        }
    }

    [Fact]
    public void IsDeterministicThroughTheWorldRngAndDrawsNothingWithOneOutfit()
    {
        (List<string> Picks, double Rng) Run()
        {
            var (world, mira) = Setup(9);
            Many(mira, "sleep", 4);
            var picks = new List<string>();
            for (var i = 0; i < 10; i++)
            {
                Dress.ChangeInto(world, mira, "sleep", "sleep");
                picks.Add(mira.Wearing.Outfit);
                Dress.ChangeInto(world, mira, "everyday", "wake");
            }
            return (picks, world.Rng);
        }
        var a = Run();
        var b = Run();
        Assert.Equal(a.Picks, b.Picks);
        Assert.Equal(a.Rng, b.Rng);
        var (w, m) = Setup(9);
        var rng = w.Rng;
        Dress.ChangeInto(w, m, "sleep", "sleep");
        Assert.Equal(rng, w.Rng);
    }

    [Fact]
    public void IsANoOpWhenAlreadyDressedForTheOccasion()
    {
        var (world, mira) = Setup();
        Assert.False(Dress.ChangeInto(world, mira, "everyday", "context"));
        Assert.False(Dress.Redress(world, mira));
        Dress.ChangeInto(world, mira, "sleep", "sleep");
        var appearance = mira.Appearance;
        Assert.False(Dress.ChangeInto(world, mira, "sleep", "sleep"));
        Assert.Same(appearance, mira.Appearance);
    }

    [Fact]
    public void CanChangeIntoANamedOutfit()
    {
        var (world, mira) = Setup();
        Many(mira, "everyday", 2);
        var second = mira.Look.Outfits["everyday"][1].Id;
        Assert.True(Dress.ChangeInto(world, mira, "everyday", "player", second));
        Assert.Equal("everyday", mira.Wearing.Occasion);
        Assert.Equal(second, mira.Wearing.Outfit);
    }
}
