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
        // (A house of three beds, and no place for a fourth. The lane's own have more by now.)
        var ash = new StartHouse("ash-house", "Ash House", "", 3);
        Assert.StartsWith("Ash House has three beds for eight people. Five of them", NewGames.Beds(ash, Plan(40, 38, 30, 29, 28, 27, 26, 25)));
        Assert.Equal("", NewGames.Beds(ash, Plan(40, 38, 9)));
        var three = NewGames.Beds(ash, Plan(40, 38, 1, 2, 3));
        Assert.Contains("three little ones want a bed at five", three);
        Assert.Contains("two more will go without", three);
        Assert.Contains("share one cot", three);
        Assert.Contains("there is only one to spare: one more will go without", NewGames.Beds(ash with { Sleeps = 4 }, Plan(40, 38, 9, 1, 2)));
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
        // (A cab gives way to whoever is in the road, and sets off gently.)
        for (var i = 0; i < 60 && rider.X <= 10; i++) SimLoop.Simulate(world, 0.5);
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

    [Fact]
    public void ACotPutAwayInAnEditedHouseStaysAwayWithAndWithoutALoad()
    {
        // (Fresh lane 115: the household had moved it; put away, it came back the next time the house was put up, but not in a loaded game.)
        var world = Casts.CreateLane(115);
        var home = world.Households.First((one) => one.HomeChunkId == "willow-house");
        Furnish.Cot(world, home.Id);
        var model = Builtins.Adopt(BuildLife.AdoptStructure(world.Building, "willow-house", BuildLife.AshBathOn(world)), world);
        var cot = model.Furniture.Single((piece) => Builtins.ById(piece.Builtin)?.ObjectId == "willow-cot");
        model = model with { Furniture = model.Furniture.Select((piece) => piece == cot ? piece with { Position = new Hearth.Core.Building.Vec2(piece.Position.X + 0.5, piece.Position.Z) } : piece).ToList() };
        world.Buildings["willow-house"] = model;
        world.BuildRevision += 1;
        BuildLife.PublishHousehold(world);
        Assert.Contains(world.Objects, (piece) => piece.Id == "willow-cot");
        Furnish.PackCot(world, home.Id);
        var copy = SaveFormat.LoadWorld(Text(world));
        foreach (var one in new[] { world, copy })
        {
            one.BuildRevision += 1;
            BuildLife.PublishHousehold(one);
            Assert.DoesNotContain(one.Objects, (piece) => piece.Id == "willow-cot");
        }
    }

    /// <summary>Somebody a long way from home, getting hungry, and how far from the cupboard there after so many minutes.</summary>
    static double Gone(World world, Agent agent, double minutes)
    {
        var larder = world.Objects.First((piece) => piece.ChunkId == agent.HomeChunkId && piece.Kind == "cupboard" && piece.Fixture != "bookcase");
        for (var end = Life.Now(world) + minutes; Life.Now(world) < end;) SimLoop.Simulate(world, 0.5);
        return Math.Abs(agent.X - larder.UseX) + Math.Abs(agent.Z - larder.UseZ);
    }

    static (World World, Agent Agent, SimObject Larder) FarOff()
    {
        var world = Casts.CreateLane(42);
        world.Clock.Day = 13;
        world.Clock.Minute = 19 * 60;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        // (Somebody of the far end, with nothing but the cupboard to eat at.)
        var agent = world.Agents.Where((one) => one.Role != "player" && Grown.Is(one)).OrderBy((one) => world.Objects.Where((piece) => piece.ChunkId == one.HomeChunkId && piece.Kind == "cupboard" && piece.Fixture != "bookcase").Select((piece) => piece.X).DefaultIfEmpty(1e9).First()).First();
        world.Objects = world.Objects.Where((piece) => piece.Id != "green-counter" && (piece.ChunkId != agent.HomeChunkId || ObjectActions.FixtureOf(piece) != "table")).ToList();
        (agent.X, agent.Z, agent.Story, agent.Action, agent.Channels, agent.Needs.Hunger, agent.Needs.Energy) = (32, 16.5, 0, null, null, 19, 80);
        return (world, agent, world.Objects.First((piece) => piece.ChunkId == agent.HomeChunkId && piece.Kind == "cupboard" && piece.Fixture != "bookcase"));
    }

    [Fact]
    public void HungerAndAnErrandDoNotCallThemBackFromEachOther()
    {
        // (Lane 42: too hungry for the errand, not hungry enough to be let off it, she was turned round every minute for an hour and a half.)
        var (world, agent, _) = FarOff();
        var state = Director.StateOf(world);
        state.Errands.Clear();
        state.Errands.Add(new StoryErrand { Id = "s900", Kind = "late_lamp", Key = Situations.Def("late_lamp")!.Errands[0].Key, Me = agent.Id, Other = world.Agents.First((one) => one != agent && Grown.Is(one)).Id, Who = new() { agent.Id }, At = "spot", X = 40, Z = 16.5, Label = "A long way the other way", Act = "stay", Minutes = 30, From = Life.Now(world), Until = Life.Now(world) + 600 });
        var before = Gone(world, agent, 0);
        var after = Gone(world, agent, 30);
        Assert.True(after < before - 12, $"{before:0} {after:0} {agent.HomeChunkId} {agent.Action?.Type} {agent.Action?.Next?.Label} hunger {agent.Needs.Hunger:0}");
    }

    [Fact]
    public void WithTheCupboardSpokenForTheyStartForHomeAllTheSame()
    {
        // (Own lane 26, eight to a cupboard: the one before her was still walking to it too, and she waited, at a fair at the far end, till he had been.)
        var (world, agent, larder) = FarOff();
        var other = world.Agents.First((one) => one != agent && one.Role != "player");
        (other.HomeChunkId, other.HouseholdId, other.Needs.Hunger, larder.OccupantId) = (agent.HomeChunkId, agent.HouseholdId, 3, other.Id);
        other.Action = new SimAction { Type = "use", ObjectId = larder.Id, Verb = "eat", Clip = "dish", Remaining = 200, Stage = "hold", Label = "Grab a dish" };
        (other.X, other.Z, other.Story, other.Channels) = (larder.UseX, larder.UseZ, 0, null);
        for (var i = 0; i < 10 && agent.Action?.Next?.Label != "Home for something to eat"; i++) SimLoop.Simulate(world, 0.5);
        Assert.True(agent.Action?.Next?.Label == "Home for something to eat", $"{agent.Id} of {agent.HomeChunkId} at {agent.X:0.0},{agent.Z:0.0} hunger {agent.Needs.Hunger:0} {agent.Action?.Type} {agent.Action?.Next?.Label} {agent.Action?.Next?.Verb} food {string.Join(" ", world.Objects.Where((p) => p.ChunkId == agent.HomeChunkId).Select((p) => p.Kind + p.UseX.ToString("0") + ":" + p.Servings + p.OccupantId))} clock {world.Clock.Minute:0} think {agent.ThinkAt - Life.Now(world):0} level {agent.Life?.Autonomy}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACoupleAtTheirOwnWeddingAreNotCalledHomeToEat(bool taken)
    {
        // (Own lane 242: called home for food from beside her, and called back to the wedding at the first step, he walked on the spot for an hour and a half.)
        var (world, agent, larder) = FarOff();
        var other = world.Agents.First((one) => one != agent && one.Role != "player" && one.HouseholdId != agent.HouseholdId && Grown.Is(one));
        if (taken) larder.OccupantId = other.Id;
        Assert.True(Hunger.Calls(world, agent));
        world.Clock.Minute = 18 * 60 + 5;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        Life.Couple(world, agent, other, "partners");
        var item = Happenings.HostGathering(world, agent.Id, "wedding", "Their wedding", world.Clock.Day, 1080, 1260, "cinder-green", world.Agents.Select((one) => one.Id))!;
        item.State = "on";
        Life.BondOf(world, agent.Id, other.Id)!.MeetingId = item.Id;
        foreach (var one in new[] { agent, other })
        {
            one.Action = new SimAction { Type = "linger", EventId = item.Id, Remaining = 50, Clip = "idle" };
            one.Channels = null;
        }
        Assert.True(WeddingReception.WithPartner(world, agent));
        Assert.False(Hunger.Calls(world, agent));
        // (On nothing at all they go, wedding or no.)
        agent.Needs.Hunger = 1;
        larder.OccupantId = null;
        Assert.True(Hunger.Calls(world, agent));
    }

    [Fact]
    public void SomebodyAsleepIsNotStillAtTheCupboard()
    {
        // (Own lane 124: a boy of nine went to bed on the last bite, and the cupboard was his till the morning.)
        var (world, agent, larder) = FarOff();
        var bed = world.Objects.First((piece) => piece.Kind == "bed" && piece.ChunkId == agent.HomeChunkId);
        (agent.X, agent.Z, agent.Needs.Hunger, larder.OccupantId, bed.OccupantId) = (bed.UseX, bed.UseZ, 90, agent.Id, agent.Id);
        agent.Action = new SimAction { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Remaining = 400, Stage = "hold", UntilRested = false };
        Channels.EnsureChannels(agent).Paused.Add(new PausedActivity { Channel = "hands", Action = new SimAction { Type = "use", ObjectId = larder.Id, Verb = "eat", Clip = "dish", Remaining = 0, Stage = "exit" } });
        for (var i = 0; i < 8; i++) SimLoop.Simulate(world, 0.5);
        Assert.Equal("sleep", SocialModel.PostureOf(agent));
        Assert.NotEqual(agent.Id, larder.OccupantId);
        Assert.False(ObjectActions.ReservedBy(world, larder.Id, "somebody"));
    }

    [Fact]
    public void BetweenTwoAtTheirWorkThereIsAWayThrough()
    {
        // (Own lane 136: at the school, one on each side and neither to step aside, he stood till the shift was over.)
        var world = Casts.CreateLane(136);
        world.Clock.Day = 14;
        world.Clock.Minute = 10 * 60;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        var grown = world.Agents.Where((one) => Grown.Is(one)).Take(4).ToList();
        foreach (var one in world.Agents) one.Role = one == grown[0] ? "player" : "resident";
        (grown[0].X, grown[0].Z, grown[0].Story, grown[0].Action, grown[0].Channels) = (20, -4.2, 0, null, null);
        if (grown[0].Life is { } life) life.Autonomy = "off";
        var spots = new[] { (20.55, -4.2), (20.1, -3.7), (20.1, -4.7) };
        void Hold()
        {
            for (var i = 0; i < 3; i++)
                (grown[i + 1].X, grown[i + 1].Z, grown[i + 1].Story, grown[i + 1].Channels, grown[i + 1].Needs.Hunger, grown[i + 1].Action) = (spots[i].Item1, spots[i].Item2, 0, null, 80, new SimAction { Type = "shift", WorkplaceId = "school", Label = "Shift" });
        }
        Hold();
        var walk = new SimAction { Type = "go", Waypoints = new() { new Waypoint(24, -4.2) }, Next = Followup.Idle("Go here") };
        for (var i = 0; i < 25; i++)
        {
            Hold();
            (grown[0].Action, grown[0].Channels) = (walk, null);
            Headway.Tick(world);
        }
        Assert.True(grown[0].X > 20.8, $"{grown[0].X:0.0},{grown[0].Z:0.0}");
    }

    [Fact]
    public void NobodyStandsInsideAPiecePutDownOverThem()
    {
        // (Own lane 148: a bed had been brought in over where she slept, and she walked on the spot in it all morning.)
        var world = Casts.CreateLane(42);
        var one = world.Agents.First((agent) => agent.Role != "player" && Grown.Is(agent) && world.Objects.Any((piece) => piece.ChunkId == agent.HomeChunkId && piece.Kind == "bed" && piece.Block != null && (piece.Story ?? 0) == 0));
        var bed = world.Objects.First((piece) => piece.ChunkId == one.HomeChunkId && piece.Kind == "bed" && piece.Block != null && (piece.Story ?? 0) == 0);
        (one.X, one.Z, one.Story, one.Channels) = (bed.X, bed.Z, 0, null);
        one.Action = new SimAction { Type = "go", Waypoints = new() { new Waypoint(bed.X + 9, bed.Z) }, Next = Followup.Idle("Out") };
        Assert.True(Grid.BodyBlocked(one.X, one.Z, 0.05));
        world.Clock.Minute = 10 * 60;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        Headway.Tick(world);
        Assert.False(Grid.BodyBlocked(one.X, one.Z, 0.05));
        Assert.InRange(Math.Abs(one.X - bed.X) + Math.Abs(one.Z - bed.Z), 0.1, 4.3);
    }

    [Theory]
    [InlineData(-16.33, 1.70)]
    [InlineData(-20.5, 1.6)]
    public void TheWayRoundSomebodyIsNotCutOffStraightThroughThem(double x, double z)
    {
        // (Fresh lane 162: a neighbour the player had switched off stood between the hedge and the tree. The way round the tree was
        // found every time, and straightened out through him again, for an hour and a half.)
        var world = Casts.CreateLane(162);
        world.Clock.Day = 13;
        world.Clock.Minute = 20 * 60;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        var (walker, post) = (world.Agents.First((agent) => agent.HomeChunkId == "birch-house" && Grown.Is(agent)), world.Agents.First((agent) => agent.HomeChunkId != "birch-house" && Grown.Is(agent)));
        foreach (var other in world.Agents) (other.X, other.Z, other.Story, other.Role) = (60 + world.Agents.IndexOf(other) * 1.5, -4.2, 0, "resident");
        (post.X, post.Z, post.Action, post.Channels, post.Life!.Autonomy) = (-15.84, 1.46, null, null, "off");
        (walker.X, walker.Z, walker.Action, walker.Channels, walker.Needs.Hunger) = (x, z, null, null, 5);
        for (var i = 0; i < 24 && walker.X < -13.5; i++) SimLoop.Simulate(world, 0.5);
        Assert.Equal((-15.84, 1.46), (post.X, post.Z));
        Assert.True(walker.X >= -13.5, $"{walker.X:0.00},{walker.Z:0.00} {walker.Action?.Type} {walker.Action?.Next?.Label}");
    }

    [Fact]
    public void OnTheWayHomeToBedIsNotCalledHomeForFood()
    {
        // (Own lanes 124, 128 and 136: every minute the one walk home was given up for the other, till one in the morning.)
        var (world, agent, larder) = FarOff();
        world.Clock.Minute = 22.5 * 60;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        var other = world.Agents.First((one) => one != agent && one.Role != "player");
        (other.HomeChunkId, other.HouseholdId, other.X, other.Z, other.Story, other.Channels, larder.OccupantId) = (agent.HomeChunkId, agent.HouseholdId, larder.UseX, larder.UseZ, 0, null, other.Id);
        other.Action = new SimAction { Type = "use", ObjectId = larder.Id, Verb = "eat", Clip = "dish", Remaining = 200, Stage = "hold" };
        var bed = world.Objects.First((piece) => piece.Kind == "bed" && piece.ChunkId == agent.HomeChunkId);
        var walk = new SimAction { Type = "go", Waypoints = new() { new Waypoint(bed.UseX, bed.UseZ) }, Next = new Followup { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Label = "Sleep" }, Stuck = 0 };
        (agent.Action, agent.Channels, agent.Needs.Hunger) = (walk, null, 16);
        Hunger.Tick(world);
        Assert.Equal("Sleep", agent.Action?.Next?.Label);
        // Going anywhere else, they are.
        (agent.Action, agent.Channels) = (new SimAction { Type = "go", Waypoints = new() { new Waypoint(agent.X + 9, agent.Z) }, Next = Followup.Idle("Along the lane"), Stuck = 0 }, null);
        Hunger.Tick(world);
        Assert.Equal("Home for something to eat", agent.Action?.Next?.Label);
    }

    [Fact]
    public void UpInTheNightTheySitDownWithSomething()
    {
        // (Own lane 113: a nap too many, and a neighbour at everything: he stood at the kitchen wall from eleven till four.)
        var world = Casts.CreateLane(42);
        var agent = world.Agents.First((one) => one.Role != "player" && Grown.Is(one) && world.Objects.Any((piece) => piece.ChunkId == one.HomeChunkId && ObjectActions.FixtureOf(piece) is "seat" or "lounge" && piece.ChunkId == one.HomeChunkId));
        world.Clock.Minute = 23 * 60;
        world.Life!.Minute = Math.Floor(Life.Now(world));
        var door = Commute.HomeDoor(agent);
        foreach (var one in world.Agents.Where((one) => one != agent)) (one.X, one.Z) = (60, -4.2);
        (agent.X, agent.Z, agent.Story, agent.Action, agent.Channels, agent.Needs.Energy, agent.Needs.Hunger) = (door.X, door.Z, 0, null, null, 92, 80);
        Rhythm.AfterIntent(world, agent, Intent.Use("wash", "no-such-sink"));
        var going = agent.Action?.Next?.ObjectId ?? agent.Action?.ObjectId;
        Assert.Contains(ObjectActions.FixtureOf(world.Objects.Single((piece) => piece.Id == going)), new[] { "seat", "lounge", "bookcase", "desk" });
    }
}
