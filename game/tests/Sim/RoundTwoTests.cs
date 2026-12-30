using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Economy;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>What a second pair of eyes found in the beginnings: families that could not be, seeds that did not hold, days that forked on loading.</summary>
[Collection("Walk field")]
public class RoundTwoTests
{
    static string Text(World world) => SaveFormat.SaveWorld(world, "x");
    static HouseholdPlan Plan(params double[] ages) => WantTests.House(3, 60, null, ages);
    static World Begin(HouseholdPlan plan, string lane = NewGames.CLASSIC, double seed = 7) => NewGames.Begin(new NewGame(lane, seed) { Own = plan });
    static string IdOf(World world, HouseholdPlan plan, int at) => world.Life!.Family!.People.Single((person) => person.Came == 1 && person.Name == plan.People[at].Name).Id;

    // ---- the family graph

    [Theory]
    [InlineData("partners")]
    [InlineData("exes")]
    public void ACoupleCannotBeMadeBrotherAndSisterByWayOfAParent(string kind)
    {
        var plan = Plan(30, 30, 50).Relate(0, 1, kind).Relate(2, 0, "parent");
        Assert.Equal("parent", plan.TieOf(2, 0));
        Assert.DoesNotContain("parent", plan.Options(2, 1));
        Assert.Same(plan, plan.Relate(2, 1, "parent"));
        // Nor the other way about, nor handed in whole.
        var kin = Plan(30, 30, 50).Relate(2, 0, "parent").Relate(2, 1, "parent");
        Assert.DoesNotContain(kind, kin.Options(0, 1));
        Assert.Contains("family", (plan with { Ties = plan.Ties.Append(new CastTie(2, 1, "parent")).ToList() }).Problem());
    }

    [Fact]
    public void ABrothersBrotherIsABrotherInThePlanAndOnTheLane()
    {
        var plan = Plan(27, 26, 25).Relate(0, 1, "siblings").Relate(1, 2, "siblings");
        Assert.Equal("siblings", plan.KinOf(0, 2));
        Assert.DoesNotContain("partners", plan.Options(0, 2));
        var world = Begin(plan);
        var (a, c) = (world.Agents.Single((one) => one.Id == IdOf(world, plan, 0)), world.Agents.Single((one) => one.Id == IdOf(world, plan, 2)));
        Assert.Contains(Family.Relation(world, a.Id, c.Id), new[] { "sister", "brother" });
        Assert.True(SocialModel.IsKin(world, a.Id, c.Id));
        Assert.False(LifeStages.RomanceFits(world, a, c));
    }

    [Fact]
    public void ALittleOnesSisterIsStillTheirSister()
    {
        var plan = Plan(30, 9, 2).Relate(1, 2, "siblings");
        var world = Begin(plan);
        var (sister, little) = (IdOf(world, plan, 1), IdOf(world, plan, 2));
        Assert.Contains(world.Life!.Family!.Infants, (infant) => infant.Id == little);
        Assert.Contains(Family.Relation(world, little, sister), new[] { "sister", "brother" });
        var back = SaveFormat.LoadWorld(Text(world));
        Assert.Contains(Family.Relation(back, sister, little), new[] { "sister", "brother" });
        // And once they are on their own feet.
        back.Life!.Family!.Infants.Single((infant) => infant.Id == little).Years = 4.9999;
        SimLoop.Simulate(back, 60);
        Assert.Contains(back.Agents, (agent) => agent.Id == little);
        Assert.True(SocialModel.IsKin(back, sister, little));
    }

    [Fact]
    public void WhateverIsPressedThePlanHoldsAndTheLaneHasTheSameFamily()
    {
        var kinds = HouseholdPlan.KINDS.Select((row) => row.Kind).ToList();
        for (var seed = 1; seed <= 60; seed++)
        {
            var random = new Random(seed * 31);
            var plan = WantTests.House(seed, 60, null, Enumerable.Range(0, random.Next(3, 9)).Select((i) => i == 0 ? 40.0 : random.Next(0, 85)).ToArray());
            for (var i = 0; i < 40; i++)
            {
                var (a, b) = (random.Next(plan.People.Count), random.Next(plan.People.Count));
                if (random.NextDouble() < 0.15) plan = plan.Edit(a, (person) => person with { Years = person.Years + random.Next(-15, 16) });
                else plan = plan.Relate(a, b, kinds[random.Next(kinds.Count)]);
                if (plan.People.Any((person) => Grown.Is(person.Years))) Assert.Null(plan.Problem());
            }
            if (plan.Problem() != null || seed > 24) continue;
            var world = Begin(plan, NewGames.FRESH, 400 + seed);
            for (var a = 0; a < plan.People.Count; a++)
            for (var b = a + 1; b < plan.People.Count; b++)
            {
                var (one, two) = (IdOf(world, plan, a), IdOf(world, plan, b));
                var word = Family.Relation(world, one, two);
                var said = plan.KinOf(a, b) ?? plan.TieOf(a, b);
                var kin = plan.KinOf(a, b) != null || said is "parent" or "child" or "siblings" or "family";
                Assert.True(kin == word is not ("" or "partner"), $"seed {seed}: {plan.People[a].First} and {plan.People[b].First} are {said ?? "nothing"} in the plan and \"{word}\" on the lane");
                if (said == "siblings") Assert.Contains(word, new[] { "sister", "brother" });
                if (said == "parent") Assert.Contains(word, new[] { "daughter", "son" });
                Assert.Equal(said == "partners", Life.RomanceOf(world, one, two) == "living");
                if (world.Agents.Find((agent) => agent.Id == one) is { } first && world.Agents.Find((agent) => agent.Id == two) is { } second && kin) Assert.False(LifeStages.RomanceFits(world, first, second));
            }
        }
    }

    // ---- the same seed, the same lane; the same day after a load

    [Fact]
    public void WhereTheyStandDoesNotHangOnWhatWasPlayedBefore()
    {
        // Another game first, whose player had moved a bed and a table about in one of the houses.
        var other = Samir();
        for (var seed = 1; seed <= 60; seed++)
        {
            BuildLife.PublishHousehold(Worlds.CreateLane(7));
            var clean = Text(Casts.CreateLane(seed));
            BuildLife.PublishHousehold(other);
            var after = Soak.Difference(clean, Text(Casts.CreateLane(seed)));
            Assert.True(after == null, $"seed {seed}: {after}");
        }
    }

    [Fact]
    public void WhatTheyFeelIsNotWorkedOutAfreshOnLoading()
    {
        var world = Worlds.CreateLane(5);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        var nia = world.Agents.First((agent) => agent.Id == "nia");
        // As the last minute had it, though the sum would now come out sad.
        nia.Life!.Feeling = new Emotion { Name = "cheerful", Strength = 0.32 };
        nia.Emotion = new Emotion { Name = "cheerful", Strength = 0.32 };
        Life.AddMoodlet(world, nia, "woe", "Woe", -28, "sad", 600);
        var back = SaveFormat.LoadWorld(Text(world)).Agents.First((agent) => agent.Id == "nia");
        Assert.Equal(("cheerful", 0.32), (back.Life!.Feeling!.Name, back.Life.Feeling.Strength));
        // An older save has none, and is given one.
        nia.Life.Feeling = null;
        Assert.Equal("sad", SaveFormat.LoadWorld(Text(world)).Agents.First((agent) => agent.Id == "nia").Life!.Feeling!.Name);
    }

    // ---- the bed beside a sleeper

    static World Samir()
    {
        using var file = new System.IO.Compression.GZipStream(System.IO.File.OpenRead(Snapshots.PathOf("samir-between-sleepers.json.gz")), System.IO.Compression.CompressionMode.Decompress);
        return SaveFormat.LoadWorld(new System.IO.StreamReader(file).ReadToEnd());
    }

    /// <summary>The night it happened, as saved: between two sleepers, with the other way round shut off by a bed the player had moved.</summary>
    [Theory]
    [InlineData("player")]
    [InlineData("resident")]
    public void ASleeperDoesNotKeepSomebodyFromTheNextBed(string role)
    {
        var world = Samir();
        var samir = world.Agents.Single((agent) => agent.Role == "player");
        if (role == "resident") (samir.Role, world.Agents.First((agent) => agent.HouseholdId != samir.HouseholdId && Grown.Is(agent)).Role) = ("resident", "player");
        Assert.Equal("orchard-spare-bed-4", samir.Action?.Next?.ObjectId);
        var bed = world.Objects.Single((obj) => obj.Id == "orchard-spare-bed-4");
        // (Which way they turn once there is their own affair.)
        var nearest = double.PositiveInfinity;
        for (var i = 0; i < 5; i++)
        {
            SimLoop.Simulate(world, 1);
            nearest = Math.Min(nearest, Math.Abs(samir.X - bed.UseX) + Math.Abs(samir.Z - bed.UseZ));
        }
        Assert.True(nearest < 0.5, $"no nearer than {nearest:0.00} m in {5 * world.Clock.TimeScale:0} minutes");
    }

    // ---- beds, posts and years

    [Fact]
    public void ShortOfBedsIsSaidPlainlyAndTheLittleOnesAreCounted()
    {
        var world = NewGames.Lane(NewGames.CLASSIC, 7);
        var ash = NewGames.Houses(world).Single((house) => house.Id == "ash-house");
        Assert.Equal(3, ash.Sleeps);
        Assert.StartsWith("Ash House has three beds for eight people. Five of them", NewGames.Beds(ash, Plan(40, 38, 30, 29, 28, 27, 26, 25)));
        Assert.Equal("", NewGames.Beds(ash, Plan(40, 38, 9)));
        var three = NewGames.Beds(ash, Plan(40, 38, 1, 2, 3));
        Assert.Contains("three little ones want a bed at five", three);
        Assert.Contains("two more will go without", three);
        Assert.Contains("share one cot", three);
    }

    [Fact]
    public void AWorkplaceHasTwoPosts()
    {
        var plan = Plan(40, 38, 30, 29);
        for (var i = 0; i < 4; i++) plan = plan.Edit(i, (person) => person with { Career = "bakery" });
        Assert.Equal(new[] { "bakery", "bakery", null, null }, plan.People.Select((person) => person.Career));
        var forced = plan with { People = plan.People.Select((person) => person with { Career = "bakery" }).ToList() };
        Assert.Contains("work for 2, not 4", forced.Problem());
        Assert.Throws<ArgumentException>(() => Begin(forced));
        foreach (var lane in new[] { NewGames.CLASSIC, NewGames.FRESH })
            for (var seed = 60; seed < 66; seed++)
            {
                var world = Begin(plan, lane, seed);
                var held = world.Economy.Households.SelectMany((home) => home.Employments).Where((job) => job.CareerId == "bakery").Select((job) => job.CharacterId).ToList();
                Assert.Equal(2, held.Count);
                Assert.All(held, (id) => Assert.Equal(world.Agents.Single((agent) => agent.Role == "player").HouseholdId, world.Agents.Single((agent) => agent.Id == id).HouseholdId));
            }
    }

    [Fact]
    public void SomebodyOldAtTheStartHasThreeWeeksAtTheLeast()
    {
        for (var seed = 1; seed <= 40; seed++)
        {
            var world = Begin(WantTests.House(seed, 60, null, 90), NewGames.FRESH, seed);
            var me = world.Agents.Single((agent) => agent.Role == "player");
            var days = Lifespan.DaysUntil(world, Aging.YearsOf(me), Lifespan.LastYear(world, me.Id));
            Assert.InRange(days, Lifespan.AT_LEAST - 1, 60);
            Assert.Equal(Lifespan.LastYear(world, me.Id), Lifespan.LastYear(SaveFormat.LoadWorld(Text(world)), me.Id));
            foreach (var agent in world.Agents) Assert.True(Aging.YearsOf(agent) < Lifespan.LastYear(world, agent.Id) - 5);
        }
    }

    [Fact]
    public void TheFirstScreenKnowsWhoIsFamily()
    {
        Assert.Equal("Brother and sister", NewGames.Homes(NewGames.Lane(NewGames.CLASSIC, 7)).Single((home) => home.Id == "ash").About);
        for (var seed = 1; seed <= 60; seed++)
        {
            var world = Casts.CreateLane(seed);
            foreach (var home in NewGames.Homes(world))
            {
                var people = home.People.Select((person) => person.Id).ToList();
                if (home.About == "Friends sharing") Assert.DoesNotContain(people, (a) => people.Any((b) => a != b && SocialModel.IsKin(world, a, b)));
            }
        }
    }

    [Fact]
    public void WantedInTwoPlacesTheyGoToOneAndThenTheOther()
    {
        // (Classic lane 75: a lesson and a promise on the Green, each calling her back from the other every minute till dark.)
        var world = SituationsTests.Set("late_lamp", out var me);
        Assert.True(Director.Start(world, "late_lamp", me));
        var going = Situations.Def("late_lamp")!.Answers.First((answer) => answer.Goes != null);
        Assert.True(Director.Answer(world, Director.Waiting(world)!.Id, going.Id).Ok);
        var state = Director.StateOf(world);
        var first = state.Errands.Single();
        StoryErrand At(string label, double x) => new()
        {
            Id = first.Id, Kind = first.Kind, Key = first.Key, Me = first.Me, Other = first.Other, Third = first.Third, What = first.What, Ref = first.Ref, Since = first.Since,
            Who = new() { me }, At = "spot", X = x, Z = -4.2, Label = label, Act = "stay", Minutes = 10, From = Life.Now(world), Until = Life.Now(world) + 600,
        };
        state.Errands.Clear();
        state.Errands.AddRange(new[] { At("To the one end", -14), At("To the other end", 24) });
        var goer = world.Agents.Single((agent) => agent.Id == me);
        goer.Role = "resident";
        var met = new HashSet<string>();
        SituationsTests.Until(world, 0.4, () =>
        {
            foreach (var errand in state.Errands) if (errand.Met != null) met.Add(errand.Label);
            return state.Errands.Count == 0;
        });
        Assert.Equal(2, met.Count);
    }

    [Fact]
    public void WhoeverRidesToWorkHasLeftTheConversation()
    {
        // (Own lane 53: the ring called him back at every step, and he rode on the spot all morning.)
        var world = Casts.CreateLane(53);
        world.Clock.Minute = 10 * 60;
        var three = world.Agents.Where((agent) => Grown.Is(agent)).Take(3).ToList();
        for (var i = 0; i < 3; i++) (three[i].X, three[i].Z, three[i].Story, three[i].Action, three[i].Channels) = (-12 + i * 1.2, -4.2 - i % 2, 0, null, null);
        foreach (var agent in three) agent.Role = "resident";
        SocialModel.FormGroup(world, three.Select((agent) => agent.Id).ToList(), "stand", "chat", three[0].Id, three[1].Id, 60);
        var rider = three[2];
        rider.Action = new SimAction { Type = "ride", Waypoints = new() { new Waypoint(60, -4.2) }, Aim = new CommuteAim { Place = "work", WorkplaceId = "reading-room" } };
        for (var i = 0; i < 16; i++) SimLoop.Simulate(world, 0.5);
        Assert.Null(SocialModel.GroupOf(world, rider.Id));
        Assert.True(rider.X > 10, $"got as far as {rider.X:0.0}");
    }

    [Fact]
    public void ACardIsNotTakenBackBecauseAMemorySlippedTheirMind()
    {
        // (Fresh lane 415: it came up and was gone in the same minute, and nothing else did for eleven days.)
        var world = SituationsTests.Set("rumour", out var me);
        Assert.True(Director.Start(world, "rumour", me));
        world.Agents.Single((agent) => agent.Id == me).Memory.RemoveAll((memory) => memory.Kind == "heard");
        SituationsTests.Until(world, 0.1, () => false);
        Assert.Equal("rumour", Director.Waiting(world)?.Kind);
    }

    [Fact]
    public void NobodyWaitsUpAllNightForSomebodyAsleep()
    {
        // (Own lane 98: ill, at home, waiting to be looked after by somebody who had gone to bed, till twenty past four.)
        var world = SituationsTests.Set("late_lamp", out var me);
        Assert.True(Director.Start(world, "late_lamp", me));
        var going = Situations.Def("late_lamp")!.Answers.First((answer) => answer.Goes != null);
        Assert.True(Director.Answer(world, Director.Waiting(world)!.Id, going.Id).Ok);
        foreach (var agent in world.Agents) agent.Role = agent.Id == "nobody" ? "player" : "resident";
        var other = world.Agents.First((agent) => agent.Id != me && Grown.Is(agent));
        var (one, errand) = (world.Agents.Single((agent) => agent.Id == me), Director.StateOf(world).Errands.Single());
        (errand.Who, errand.At, errand.X, errand.Z, errand.Act, errand.From, errand.Until) = (new() { me, other.Id }, "spot", one.X, one.Z, "stay", Life.Now(world), Life.Now(world) + 900);
        var bed = world.Objects.First((piece) => piece.Kind == "bed" && piece.ChunkId == other.HomeChunkId);
        var held = 0;
        for (var i = 0; i < 180; i++)
        {
            (one.X, one.Z, one.Action, one.Channels, one.Needs.Hunger, one.Needs.Energy) = (errand.X, errand.Z, null, null, 70, 70);
            other.Needs.Hunger = 70;
            other.Action = new SimAction { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Remaining = 400, Stage = "hold", UntilRested = false };
            other.Channels = null;
            Errands.Tick(world, Director.StateOf(world));
            if (Errands.Holds(world, one)) held++;
        }
        Assert.InRange(held, 1, 60);
    }

    [Fact]
    public void AnEveningOutEndsWhileThereIsStillTimeToWalkHomeToEat()
    {
        // (Own lane 421: she stayed till six from starving, with an hour's walk to the cupboard, and got there with nothing left.)
        var world = Casts.CreateLane(42);
        var (a, b) = (world.Agents.First((agent) => agent.Role != "player" && Grown.Is(agent)), world.Agents.Last((agent) => agent.Role != "player" && Grown.Is(agent)));
        var larder = world.Objects.First((piece) => piece.ChunkId == a.HomeChunkId && piece.Kind == "cupboard" && piece.Fixture != "bookcase");
        foreach (var agent in world.Agents) if (agent.Role != "player") agent.Life ??= new AgentLife();
        world.Clock.Minute = 18 * 60;
        var date = Happenings.HostGathering(world, a.Id, "plan_date", "Out", world.Clock.Day, 18 * 60, 21 * 60)!;
        world.Life!.Bonds.Add(new PairBond { A = a.Id, B = b.Id, MeetingId = date.Id });
        a.Needs.Hunger = 16;
        (a.X, a.Z) = (larder.UseX + 45, larder.UseZ + 30);
        Assert.NotNull(Hunger.Seek(world, a));
        (a.X, a.Z) = (larder.UseX, larder.UseZ);
        Assert.Null(Hunger.Seek(world, a));
    }
}
