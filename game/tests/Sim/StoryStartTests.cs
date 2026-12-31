using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>Beginning somewhere else: a cast made from the seed, and a household of the player's own on either lane.</summary>
[Collection("Walk field")]
public class StoryStartTests
{
    readonly ITestOutputHelper output;
    public StoryStartTests(ITestOutputHelper output) => this.output = output;

    static World RoundTrip(World world) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));

    static void Sound(World world, bool classic = false)
    {
        Assert.Single(world.Agents.Where((agent) => agent.Role == "player"));
        Assert.True(Grown.Is(world.Agents.Single((agent) => agent.Role == "player")));
        Assert.Equal(world.Agents.Count, world.Agents.Select((agent) => agent.Id).Distinct().Count());
        foreach (var agent in world.Agents)
        {
            var home = Assert.Single(world.Households.Where((one) => one.MemberIds.Contains(agent.Id)));
            Assert.Equal((home.Id, home.HomeChunkId), (agent.HouseholdId, agent.HomeChunkId));
            var purse = Assert.Single(world.Economy.Households.Where((one) => one.MemberIds.Contains(agent.Id)));
            Assert.Equal((home.Id, purse.Marks), (purse.Id, agent.Money));
            // (The classic's own houses are as they always were: one bed at Ash between two.)
            if (!classic || home.Id == world.Agents.Single((one) => one.Role == "player").HouseholdId) Assert.True(world.Objects.Count((obj) => obj.ChunkId == home.HomeChunkId && ObjectActions.FixtureOf(obj) == "bed") >= home.MemberIds.Count, $"{home.Name} is short of beds");
            if (!classic) Assert.Equal(home.HomeChunkId, Hearth.Core.Sim.Layout.InsideClosedHouse(agent.X, agent.Z)?.Id);
            Assert.False(Grid.BodyBlocked(agent.X, agent.Z, 0.05), $"{agent.Id} stands in something");
            if (Grown.Is(agent)) continue;
            Assert.Null(Careers.JobOf(world, agent.Id));
            Assert.NotEmpty(Family.GrownAt(world, home.Id));
        }
        foreach (var job in world.Economy.Households.SelectMany((home) => home.Employments).GroupBy((job) => job.CareerId)) Assert.InRange(job.Count(), 1, 2);
        Assert.Equal(0, Grown.Guard(world));
        // Nobody's row is about somebody who is not here.
        var here = world.Agents.Select((agent) => agent.Id).ToHashSet();
        Assert.All(world.Society.Feelings, (row) => Assert.True(here.Contains(row.From) && here.Contains(row.To)));
        Assert.All(world.Life!.Bonds, (bond) => Assert.True(here.Contains(bond.A) && here.Contains(bond.B)));
        Assert.All(world.BondCity.People, (person) => Assert.Contains(person.Id, here));
        // And what is saved is what was made.
        Assert.Null(Soak.Difference(SaveFormat.SaveWorld(world, "x"), SaveFormat.SaveWorld(RoundTrip(world), "x")));
    }

    static string Cast(World world) => string.Join("\n", world.Agents.OrderBy((agent) => agent.Id, StringComparer.Ordinal).Select((agent) => $"{agent.Name} {Math.Floor(agent.AgeYears)} {agent.HomeChunkId} {Careers.JobOf(world, agent.Id)?.CareerId}"));
    static string Shape(World world) => string.Join("|", NewGames.Homes(world).Select((home) => home.About).OrderBy((about) => about, StringComparer.Ordinal));

    [Fact]
    public void TwentySeedsGiveTwentyCasts()
    {
        var casts = new List<string>();
        var shapes = new HashSet<string>();
        var (young, old, little, idle, sore) = (0, 0, 0, 0, 0);
        for (var seed = 1; seed <= 20; seed++)
        {
            var world = Casts.CreateLane(seed);
            Sound(world);
            casts.Add(Cast(world));
            shapes.Add(Shape(world));
            var heads = Family.Heads(world);
            Assert.InRange(heads, Casts.FEWEST, Casts.MOST);
            Assert.InRange(world.Households.Count, 5, 6);
            Assert.True(world.Agents.Count((agent) => Grown.Is(agent)) >= 8);
            Assert.Contains(world.Households, (home) => home.HomeChunkId == "ash-house");
            Assert.DoesNotContain(world.Agents, (agent) => agent.Id is "mira" or "jonah" or "adele");
            if (world.Agents.Any((agent) => !Grown.Is(agent)) || world.Life!.Family!.Infants.Count > 0) young++;
            if (world.Life!.Family!.Infants.Count > 0) little++;
            if (world.Agents.Any((agent) => agent.AgeYears >= 60)) old++;
            if (world.Agents.Any((agent) => Grown.Is(agent) && agent.AgeYears < 65 && Careers.JobOf(world, agent.Id) == null)) idle++;
            if (world.Life.Bonds.Any((bond) => bond.Feud != "" || bond.Romance is "ex" or "attracted")) sore++;
            Assert.Equal(Cast(world), Cast(Casts.CreateLane(seed)));
            // Hair as old as they are.
            foreach (var agent in world.Agents)
            {
                var grey = agent.Look.Person.HairColor.Base is "#8c8c92" or "#d8d4cc";
                Assert.True(agent.AgeYears >= 48 || !grey, $"{agent.Name} is grey at {agent.AgeYears:0}");
                Assert.True(agent.AgeYears < 69 || grey, $"{agent.Name} is not grey at {agent.AgeYears:0}");
            }
        }
        output.WriteLine($"{shapes.Count} shapes of lane, children on {young}, babies on {little}, old on {old}, somebody out of work on {idle}, something unsaid or sore on {sore}");
        Assert.Equal(20, casts.Distinct().Count());
        Assert.True(shapes.Count >= 18, $"{shapes.Count} different sets of households");
        Assert.True(young == 20 && old == 20 && little >= 2 && idle >= 6 && sore >= 10);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(11, 3)]
    public void ANewLaneRunsSound(double seed, int days)
    {
        var soak = new Soak(seed, Casts.CreateLane);
        soak.Run(days, reloadEvery: 3);
        Assert.True(soak.Faults.Count == 0, string.Join("\n", soak.Faults));
    }

    // ---- a household of one's own

    static HouseholdPlan Eight()
    {
        var plan = HouseholdPlan.Fresh(5);
        foreach (var years in new double[] { 34, 71, 9, 3, 15, 22, 40 }) plan = plan.Add(5 + years, years);
        plan = plan.Edit(0, (person) => person with { First = "Bram-Anders", Family = "O'Dell", Years = 36, Frame = "masculine", Career = "bakery", Traits = new[] { "outgoing", "messy" } });
        plan = plan.Edit(1, (person) => person with { First = "Mira", Frame = "feminine", Career = "clinic" });
        plan = plan.Relate(0, 1, "partners").Relate(2, 0, "parent").Relate(0, 3, "parent").Relate(4, 1, "child").Relate(5, 6, "friends").Relate(7, 0, "siblings").Relate(1, 6, "old_friends");
        return plan;
    }

    /// <summary>What the menu says a house sleeps is what it has, once eight grown people have moved in: on the fitted lane and on a plain one.</summary>
    [Theory]
    [InlineData(NewGames.CLASSIC, "ash-house", 8)]
    [InlineData(NewGames.CLASSIC, "birch-house", 8)]
    [InlineData(NewGames.CLASSIC, "cedar-house", 6)]
    [InlineData(NewGames.CLASSIC, "maple-house", 8)]
    [InlineData(NewGames.CLASSIC, "moss-house", 8)]
    [InlineData(NewGames.CLASSIC, "orchard-house", 8)]
    [InlineData(NewGames.CLASSIC, "willow-house", 8)]
    [InlineData(NewGames.FRESH, "ash-house", 8)]
    [InlineData(NewGames.FRESH, "cedar-house", 7)]
    [InlineData(NewGames.FRESH, "birch-house", 7)]
    [InlineData(NewGames.FRESH, "maple-house", 8)]
    public void AHouseHasTheBedsTheMenuSays(string lane, string house, int beds)
    {
        var said = NewGames.Houses(NewGames.Lane(lane, 7)).Single((one) => one.Id == house).Sleeps;
        var plan = HouseholdPlan.Fresh(2501);
        for (var i = 1; i < 8; i++) plan = plan.Add(2501 + i, 24 + i * 5);
        plan = plan with { House = house };
        var world = NewGames.Begin(new NewGame(lane, 7) { Own = plan });
        var home = world.Households.Single((one) => one.HomeChunkId == house);
        Assert.Equal(8, home.MemberIds.Count);
        var has = world.Objects.Count((obj) => obj.ChunkId == house && obj.Unreachable != true && ObjectActions.FixtureOf(obj) == "bed");
        output.WriteLine($"{lane} {house}: said {said}, has {has}");
        Assert.Equal((beds, beds), (said, has));
    }

    /// <summary>A household of eight on a new lane (the soak's "own").</summary>
    public static World OwnLane(double seed) => NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = Eight() });

    [Theory]
    [InlineData(NewGames.CLASSIC)]
    [InlineData(NewGames.FRESH)]
    public void EightPeopleMoveInWithBedsPurseWorkAndWhatTheyAreToEachOther(string lane)
    {
        var plan = Eight() with { Purse = 120 };
        Assert.Null(plan.Problem());
        // A child of one of a pair is the other's too.
        Assert.Equal("parent", plan.TieOf(1, 3));
        var before = NewGames.Lane(lane, 7);
        var house = NewGames.HouseFor(before, plan);
        Assert.True(house.Sleeps >= 7);
        var world = NewGames.Begin(new NewGame(lane, 7) { Own = plan, Play = 1 });
        Sound(world, lane == NewGames.CLASSIC);
        var me = world.Agents.Single((agent) => agent.Role == "player");
        Assert.Equal("Mira", Life.First(me));
        // (Another Mira is another person: nothing the lane's first one was known by comes with the name.)
        Assert.Equal("mira-2", me.Id);
        var home = world.Households.Single((one) => one.Id == me.HouseholdId);
        Assert.Equal(house.Id, home.HomeChunkId);
        Assert.Equal(7, home.MemberIds.Count);
        Assert.Equal(120, world.Economy.Households.Single((one) => one.Id == home.Id).Marks);
        string Id(string first) => Family.PersonOf(world, world.Life!.Family!.People.Single((person) => person.Came == 1 && person.Name.StartsWith(first, StringComparison.Ordinal)).Id)!.Id;
        var names = plan.People.Select((person) => person.First).ToList();
        var him = Id(names[0]);
        Assert.Equal("living", Life.RomanceOf(world, me.Id, him));
        Assert.Equal("father", Family.Relation(world, him, Id(names[2])) is "mother" ? "father" : Family.Relation(world, him, Id(names[2])));
        Assert.Contains(Family.Relation(world, me.Id, Id(names[3])), new[] { "son", "daughter" });
        var baby = Assert.Single(Family.InfantsAt(world, home.Id));
        Assert.Contains(Family.Relation(world, him, baby.Id), new[] { "son", "daughter" });
        Assert.Contains(world.Objects, (obj) => obj.Kind == "cot" && obj.ChunkId == home.HomeChunkId);
        Assert.Contains(Family.Relation(world, him, Id(names[7])), new[] { "brother", "sister" });
        Assert.Equal("bakery", Careers.JobOf(world, him)!.CareerId);
        Assert.Equal(0.85, world.Agents.Single((agent) => agent.Id == him).Traits.Sociability);
        // The lane knows them as newcomers, and the first line of their story is written.
        Assert.Contains(world.Life!.Journal!.Today, (entry) => entry.Kind == "moved" && entry.Who.Contains(me.Id));
        SimLoop.Simulate(world, 60);
        Assert.Equal(8, home.MemberIds.Count + Family.InfantsAt(world, home.Id).Count());
    }

    [Fact]
    public void OnePersonIsAHouseholdAndAChildAloneIsNot()
    {
        var one = HouseholdPlan.Fresh(1);
        Assert.Null(one.Problem());
        var world = NewGames.Begin(new NewGame(NewGames.CLASSIC, 7) { Own = one });
        Sound(world, true);
        Assert.Single(world.Households.Single((home) => home.Id == world.Agents.Single((agent) => agent.Role == "player").HouseholdId).MemberIds);
        // Classic is full: whoever had the house has never lived there.
        Assert.Equal(7, world.Households.Count);
        Assert.InRange(world.Agents.Count, 9, 9);
        var child = one.Edit(0, (person) => person with { Years = 12 });
        Assert.Contains("grown up", child.Problem());
        Assert.Throws<ArgumentException>(() => NewGames.Begin(new NewGame(NewGames.CLASSIC, 7) { Own = child }));
        Assert.NotNull(new HouseholdPlan().Problem());
        var full = one;
        for (var i = 0; i < 12; i++) full = full.Add(i);
        Assert.Equal(HouseholdPlan.MOST, full.People.Count);
        Assert.Equal(HouseholdPlan.MOST, full.People.Select((person) => person.First).Distinct().Count());
    }

    [Fact]
    public void OnlyTiesThatCouldBeAreOfferedAndRomanceIsForTheGrownAndNeverWithinAFamily()
    {
        var plan = HouseholdPlan.Fresh(1).Add(2, 30).Add(3, 8).Add(4, 16).Add(5, 58).Add(6, 33);
        Assert.Contains("partners", plan.Options(0, 1));
        foreach (var other in new[] { 0, 1, 2, 4, 5 }) Assert.DoesNotContain(plan.Options(3, other), (kind) => kind is "partners" or "exes");
        Assert.DoesNotContain("partners", plan.Options(0, 4));
        Assert.DoesNotContain("parent", plan.Options(2, 0));
        plan = plan.Relate(0, 1, "partners").Relate(0, 2, "parent");
        // One partner each, and both of a pair are parents: which makes them no kin to each other.
        Assert.DoesNotContain("partners", plan.Options(5, 1));
        Assert.Equal(("parent", "child", "partners"), (plan.TieOf(1, 2), plan.TieOf(2, 1), plan.TieOf(0, 1)));
        Assert.Contains("partners", plan.Options(0, 1));
        // Brother of a partner's sister, a parent's parent: family through and through.
        plan = plan.Relate(4, 0, "parent").Relate(5, 0, "siblings");
        Assert.DoesNotContain("partners", plan.Options(5, 0));
        Assert.DoesNotContain("exes", plan.Options(4, 5));
        // What cannot be is left as it was, and an age that breaks a tie drops it.
        Assert.Same(plan, plan.Relate(3, 1, "partners"));
        var younger = plan.Edit(0, (person) => person with { Years = 17 });
        Assert.Null(younger.TieOf(0, 1));
        Assert.Null(younger.TieOf(0, 2));
        // Taking somebody out leaves the rest as they were.
        var fewer = plan.Remove(3);
        Assert.Equal(("parent", "siblings"), (fewer.TieOf(3, 0), fewer.TieOf(4, 0)));
        // Nobody under eighteen has a post.
        Assert.Null(plan.Edit(3, (person) => person with { Career = "bakery" }).People[3].Career);
        Assert.Equal("bakery", plan.Edit(5, (person) => person with { Career = "bakery" }).People[5].Career);
    }

    [Fact]
    public void ALaneCanBeBegunByAnyoneOnItAndTheClassicIsAsItWas()
    {
        var fresh = NewGames.Begin(new NewGame(NewGames.FRESH, 4));
        foreach (var home in NewGames.Homes(fresh))
        {
            Assert.NotEmpty(home.About);
            var last = home.People[0];
            var world = NewGames.Begin(new NewGame(NewGames.FRESH, 4) { HouseholdId = home.Id, AgentId = last.Id }, 0.4);
            Assert.Equal(last.Id, world.Agents.Single((agent) => agent.Role == "player").Id);
        }
        Assert.Equal(SaveFormat.SaveWorld(NewGames.Begin(7, null), "x"), SaveFormat.SaveWorld(NewGames.Begin(new NewGame(NewGames.CLASSIC, 7)), "x"));
    }

    // ---- the creator's cloned person

    [Fact]
    public void SomebodyAddedInTheCreatorIsNobodysCopy()
    {
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        var jonah = world.Agents.First((agent) => agent.Id == "jonah");
        var mira = world.Agents.First((agent) => agent.Id == "mira");
        foreach (var skill in new[] { "cooking", "logic" }) for (var i = 0; i < 20; i++) Skills.Practice(mira, skill, 4);
        (mira.Needs.Hunger, mira.Needs.Energy, mira.Life!.Standing, mira.Life.Met) = (4, 5, 9, 7);
        mira.Life.Goals = new GoalBook { Perks = { "homely" } };
        Life.Remember(world, mira, "goal_done", "Something only Mira did", null, 1, 90);
        var members = CreatorDraft.MembersOf(world, "ash");
        var made = CreatorDraft.CommitMembers(world, "ash", members.Append(members[0] with { AgentId = null, First = "Wren", Family = "Tallow" }).Append(members[0] with { AgentId = null, First = "Otto" }).ToList());
        Assert.Equal(2, made.Count);
        var (wren, otto) = (made[0], made[1]);
        foreach (var one in made)
        {
            Assert.Null(one.Skills);
            Assert.True(one.Needs.Hunger > 50 && one.Needs.Energy > 50);
            Assert.NotNull(one.Life);
            Assert.Null(one.Life!.Goals);
            Assert.Equal((0, 0, -1), (one.Life.Standing, one.Life.Met, one.Life.Step));
            Assert.DoesNotContain(one.Memory, (memory) => memory.Kind == "goal_done");
            Assert.True(Grown.Is(one));
            Assert.Equal("ash", world.Economy.Households.Single((home) => home.MemberIds.Contains(one.Id)).Id);
            Assert.Equal(jonah.Money, one.Money);
        }
        string Nature(Agent agent) => $"{agent.Traits.Sociability} {agent.Traits.Diligence} {agent.Traits.Playfulness} {agent.Traits.Neatness}";
        Assert.Equal(3, new[] { mira, wren, otto }.Select(Nature).Distinct().Count());
        Assert.False(ReferenceEquals(wren.Look, otto.Look) || ReferenceEquals(wren.Look, mira.Look));
        SimLoop.Simulate(world, 30);
        SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
    }
}
