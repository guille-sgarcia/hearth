using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/mind.test.ts.</summary>
public class MindTests
{
    static Agent Resident(World world, string id) => world.Agents.First((person) => person.Id == id);

    static void HoldStill(Agent agent)
    {
        agent.Action = new SimAction { Type = "use", ObjectId = "ash-sofa", Verb = "sit", Clip = "sit", Remaining = 800, Stage = "hold" };
        agent.SocialCooldown = 400;
    }

    static Motives M(double fun, double hygiene, double? comfort = null) => new() { Fun = fun, Hygiene = hygiene, Comfort = comfort };

    [Fact]
    public void DecaysWhileIdleAndRecoversThroughTheAction()
    {
        var world = Worlds.CreateWorld(3);
        var jonah = Resident(world, "jonah");
        jonah.Needs.Hunger = 80;
        jonah.Motives = M(80, 80, 30);
        world.Clock.Minute = 20 * 60;
        HoldStill(jonah);
        var hunger = jonah.Needs.Hunger;
        var comfort = Needs.MotiveLevelsOf(jonah).Comfort;
        SimLoop.Simulate(world, 12);
        Assert.True(jonah.Needs.Hunger < hunger);
        Assert.True(Needs.MotiveLevelsOf(jonah).Comfort > comfort);
    }

    [Fact]
    public void LetsThePlayerKeepTheSimpleSetAndAResidentTheWellbeingSet()
    {
        var world = Worlds.CreateWorld(1);
        var mira = Resident(world, "mira");
        var adele = Resident(world, "adele");
        Assert.Equal(new[] { "hunger", "energy", "fun", "hygiene" }, Needs.ShownNeedIds(mira));
        Assert.Equal(new[] { "hunger", "energy", "fun", "hygiene", "social", "purpose", "comfort" }, Needs.ShownNeedIds(adele));
        Needs.SetNeedSet(adele, "simple");
        Assert.Equal(new[] { "hunger", "energy", "fun", "hygiene" }, Needs.ShownNeedIds(adele));
    }

    [Fact]
    public void MakesTwoPeopleInTheSameRoomWantDifferentActions()
    {
        var world = Worlds.CreateWorld(4);
        world.Clock.Minute = 15 * 60;
        var playful = Resident(world, "jonah");
        var neat = Resident(world, "adele");
        foreach (var agent in new[] { playful, neat })
        {
            agent.X = 12.7;
            agent.Z = 11.2;
            agent.Action = null;
            agent.Goals = new List<Goal>();
            agent.LastAct = null;
            agent.SocialCooldown = 400;
            agent.NeedSet = "wellbeing";
            agent.Needs = SimulateTests.N(92, 92, 92, 92);
            agent.Motives = M(40, 40, 90);
            agent.Traits.Sociability = 0.5;
            agent.Traits.Diligence = 0.5;
            agent.Traits.NightOwl = false;
        }
        playful.Traits.Playfulness = 0.92;
        playful.Traits.Neatness = 0.12;
        neat.Traits.Playfulness = 0.12;
        neat.Traits.Neatness = 0.92;
        Assert.Equal("fun", Decisions.ChooseIntent(world, playful).Type);
        Assert.Equal("wash", Decisions.ChooseIntent(world, neat).Type);
        var playfulDays = string.Join(",", Goals.SeedGoals(playful, Goals.ClockMinute(world)).Select((goal) => goal.Action));
        var neatDays = string.Join(",", Goals.SeedGoals(neat, Goals.ClockMinute(world)).Select((goal) => goal.Action));
        Assert.NotEqual(playfulDays, neatDays);
    }

    [Fact]
    public void CanChooseEitherHighScoreAndKeepsAClearWinner()
    {
        var seen = new HashSet<string>();
        for (var seed = 1; seed <= 40; seed++)
        {
            var world = Worlds.CreateWorld(seed);
            var picked = Decisions.PickIntent(world, new List<ScoredIntent>
            {
                new(20, Intent.Use("fun", "ash-television", "watch")),
                new(18, Intent.Use("wash", "ash-shower", "rinse")),
            });
            seen.Add(picked.Type);
        }
        Assert.Contains("fun", seen);
        Assert.Contains("wash", seen);
        for (var seed = 1; seed <= 12; seed++)
        {
            var world = Worlds.CreateWorld(seed);
            var picked = Decisions.PickIntent(world, new List<ScoredIntent>
            {
                new(40, Intent.Use("eat", "ash-fridge")),
                new(12, Intent.Wander()),
            });
            Assert.Equal("eat", picked.Type);
        }
    }

    [Fact]
    public void CoversEveryHorizonAndIsPursuedWithNoClickFromThePlayer()
    {
        var world = Worlds.CreateWorld(5);
        var adele = Resident(world, "adele");
        Assert.Equal(new[] { "now", "today", "week", "month", "year", "life" }, Goals.SeedGoals(adele, 0).Select((goal) => goal.Horizon));
        Assert.Equal(double.PositiveInfinity, Goals.HorizonMinutes("life"));

        world.Clock.Minute = 6 * 60 + 30;
        adele.X = 13.15;
        adele.Z = 7.15;
        adele.Action = null;
        adele.ThinkAt = 0;
        adele.SocialCooldown = 400;
        adele.NeedSet = "wellbeing";
        adele.LastAct = null;
        adele.Traits.Diligence = 0.5;
        adele.Traits.Playfulness = 0.5;
        adele.Traits.Neatness = 0.5;
        adele.Traits.Sociability = 0.5;
        adele.Traits.NightOwl = false;
        adele.Needs = SimulateTests.N(96, 95, 95, 88);
        adele.Motives = M(95, 95, 95);
        Goal Week() => new() { Id = "adele:week", Horizon = "week", Action = "work", Progress = 0, Weight = 40, Since = 0 };
        adele.Goals = new List<Goal> { Week() };
        var intent = Decisions.ChooseIntent(world, adele);
        Assert.Equal("work", intent.Type);
        Assert.Equal("ash-desk", intent.ObjectId);

        adele.Goals = new List<Goal>();
        Assert.NotEqual("work", Decisions.ChooseIntent(world, adele).Type);

        adele.Goals = new List<Goal> { Week() };
        adele.Action = null;
        var mira = Resident(world, "mira");
        Autonomy.Set(world, mira, "off");
        var startX = mira.X;
        SimLoop.Simulate(world, 28);
        Assert.Null(mira.Action);
        Assert.Equal(startX, mira.X, 1);
        Assert.True(adele.Goals[0].Progress > 0);
    }

    [Fact]
    public void ResetsAFinishedPeriodAndLeavesALifeGoalInPlace()
    {
        var world = Worlds.CreateWorld(2);
        var ren = Resident(world, "ren");
        var today = new Goal { Id = "ren:today", Horizon = "today", Action = "eat", Progress = 0.8, Weight = 9, Since = 0 };
        var life = new Goal { Id = "ren:life", Horizon = "life", Action = "fun", Progress = 0.4, Weight = 4, Since = 0 };
        ren.Goals = new List<Goal> { today, life };
        world.Clock.Day = 4;
        world.Clock.Minute = 20;
        Goals.MaintainGoals(world);
        Assert.Equal(0, today.Progress);
        Assert.Equal(4 * 1440 + 20, today.Since);
        Assert.Equal(0.4, life.Progress);
    }

    [Fact]
    public void StoresParticipantsPlaceTimeAndWeightAndTwoPeopleDisagree()
    {
        var world = Worlds.CreateWorld(6);
        var jonah = Resident(world, "jonah");
        var ren = Resident(world, "ren");
        foreach (var agent in world.Agents)
        {
            agent.Action = null;
            agent.Memory = new List<Memory>();
        }
        jonah.X = 4;
        jonah.Z = 3;
        ren.X = 4.4;
        ren.Z = 3.1;
        jonah.Action = new SimAction { Type = "talk", PartnerId = "ren", Remaining = 0.01 };
        ren.Action = new SimAction { Type = "talk", PartnerId = "jonah", Remaining = 0.01 };
        SimLoop.Simulate(world, 0.05);
        var jonahTalk = jonah.Memory.FirstOrDefault((item) => item.Participants?.Contains("ren") == true);
        var renTalk = ren.Memory.FirstOrDefault((item) => item.Participants?.Contains("jonah") == true);
        Assert.NotNull(jonahTalk);
        Assert.NotNull(renTalk);
        Assert.NotEqual(jonahTalk!.Text, renTalk!.Text);
        Assert.NotEqual(jonahTalk.Slant, renTalk.Slant);
        Assert.Equal(new[] { "jonah", "ren" }, jonahTalk.Participants!.OrderBy((id) => id, StringComparer.Ordinal));
        Assert.Equal(new[] { "jonah", "ren" }, renTalk.Participants!.OrderBy((id) => id, StringComparer.Ordinal));
        Assert.True(jonahTalk.Place?.Length > 0);
        Assert.Equal(jonahTalk.Place, renTalk.Place);
        Assert.Equal(world.Clock.Day, jonahTalk.Day);
        Assert.NotNull(jonahTalk.Weight);
        Assert.NotEqual(jonahTalk.Weight, renTalk.Weight);
    }

    [Fact]
    public void FadesUntilItIsGone()
    {
        var world = Worlds.CreateWorld(1);
        var mira = Resident(world, "mira");
        mira.Memory = new List<Memory>();
        Memories.RecordMemory(world, mira, new MemoryInput { Text = "A small thing", Weight = 40, Slant = 0.2, Place = "ash-house" });
        Memories.FadeMemories(mira, 100);
        Assert.True(mira.Memory[0].Weight < 40);
        Memories.FadeMemories(mira, 2000);
        Assert.Empty(mira.Memory);
    }

    [Fact]
    public void KeepsAnOlderNoteThatHadNoWeightYet()
    {
        var world = Worlds.CreateWorld(1);
        var raw = JsonNode.Parse(SaveFormat.SaveWorld(world))!;
        var agent0 = raw["world"]!["agents"]![0]!.AsObject();
        agent0["memory"] = JsonNode.Parse("[{\"minute\":12,\"day\":2,\"text\":\"Old note\"}]");
        agent0.Remove("goals");
        var loaded = SaveFormat.LoadWorld(raw.ToJsonString());
        var memory = loaded.Agents[0].Memory[0];
        Assert.Equal(12, memory.Minute);
        Assert.Equal(2, memory.Day);
        Assert.Equal("Old note", memory.Text);
        Assert.Null(memory.Weight);
        Assert.Equal(new[] { "now", "today", "week", "month", "year", "life" }, loaded.Agents[0].Goals?.Select((goal) => goal.Horizon));
    }

    [Fact]
    public void LetsResidentsActWhileThePlayerHasAutonomyOff()
    {
        var world = Worlds.CreateWorld(7);
        var mira = Resident(world, "mira");
        Autonomy.Set(world, mira, "off");
        mira.Action = null;
        var (x, z) = (mira.X, mira.Z);
        SimLoop.Simulate(world, 6);
        Assert.Null(mira.Action);
        Assert.Equal(x, mira.X, 4);
        Assert.Equal(z, mira.Z, 4);
        Assert.Contains(world.Agents, (agent) => agent.Role == "resident" && agent.Action != null);
    }

    [Fact]
    public void DropsCompanyPurposeAndComfortFromASimpleResidentsChoice()
    {
        var world = Worlds.CreateWorld(8);
        var jonah = Resident(world, "jonah");
        foreach (var agent in world.Agents)
        {
            if (agent.Id == jonah.Id) continue;
            agent.Action = null;
            agent.X = 40;
            agent.Z = 20;
        }
        jonah.Action = null;
        jonah.Goals = new List<Goal>();
        jonah.SocialCooldown = 0;
        jonah.Needs = SimulateTests.N(95, 95, 5, 5);
        jonah.Motives = M(95, 95, 95);
        Needs.SetNeedSet(jonah, "simple");
        var simple = Decisions.ChooseIntent(world, jonah).Type;
        Assert.False(simple == "seek" || simple == "social" || simple == "work");
        Needs.SetNeedSet(jonah, "wellbeing");
        var full = Decisions.ChooseIntent(world, jonah).Type;
        Assert.True(full == "seek" || full == "social" || full == "work");
    }
}
