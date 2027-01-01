using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Going without, measured in minutes and not in meals: houses fuller than their larders, little ones with nobody
/// awake for them, and a player who does nothing at all.
/// </summary>
[Collection("Walk field")]
public class WantTests
{
    readonly ITestOutputHelper output;
    public WantTests(ITestOutputHelper output) => this.output = output;

    /// <summary>A house of these ages, nothing to each other unless said.</summary>
    public static HouseholdPlan House(double seed, double purse, string? house, params double[] ages)
    {
        var plan = new HouseholdPlan { Purse = purse, House = house };
        foreach (var age in ages) plan = plan.Add(seed, age);
        return plan;
    }

    /// <summary>A household of four to eight of any ages on a lane of its own, with next to nothing: what a critic made them with.</summary>
    public static World AnyHouse(double seed)
    {
        var random = new Random((int)seed);
        var ages = Enumerable.Range(0, random.Next(4, 9)).Select((i) => i == 0 ? random.Next(21, 55) : (double)random.Next(0, 75)).ToArray();
        return NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = House(seed, random.Next(0, 80), null, ages) });
    }

    public sealed class Tally
    {
        public readonly Dictionary<string, (double Zero, double Low, double Longest)> People = new(), Little = new();
        readonly Dictionary<string, double> _run = new();

        void Add(Dictionary<string, (double Zero, double Low, double Longest)> to, string id, double level, double minutes)
        {
            var had = to.TryGetValue(id, out var row) ? row : default;
            _run[id] = level < 5 ? (_run.TryGetValue(id, out var run) ? run : 0) + minutes : 0;
            to[id] = (had.Zero + (level <= 0.01 ? minutes : 0), had.Low + (level < 5 ? minutes : 0), Math.Max(had.Longest, _run[id]));
        }

        public void Look(World world, double minutes)
        {
            foreach (var agent in world.Agents) if (agent.Role != "player") Add(People, agent.Id, agent.Needs.Hunger, minutes);
            foreach (var infant in world.Life!.Family!.Infants) Add(Little, infant.Id, Math.Min(infant.Fed, infant.Clean), minutes);
        }

        public double Zero => People.Values.Sum((row) => row.Zero);
        public double Low => People.Values.Sum((row) => row.Low);
        public double LittleLow => Little.Values.Sum((row) => row.Low);
        public double Longest => People.Values.Concat(Little.Values).Select((row) => row.Longest).DefaultIfEmpty(0).Max();
        public override string ToString() => $"people at zero {Zero:0} min, under five {Low:0}; little ones under five {LittleLow:0}; longest {Longest:0}  " +
            string.Join(" ", People.Concat(Little).Where((row) => row.Value.Low > 0).Select((row) => $"{row.Key} {row.Value.Low:0}"));
    }

    /// <summary>So many days, a sim minute or so at a time, with the player's own person left alone.</summary>
    public static Tally Live(World world, double days, Action<World>? each = null)
    {
        var tally = new Tally();
        var end = Life.Now(world) + days * 1440;
        while (Life.Now(world) < end)
        {
            var before = Life.Now(world);
            SimLoop.Simulate(world, 1);
            each?.Invoke(world);
            tally.Look(world, Life.Now(world) - before);
        }
        return tally;
    }

    static World Own(string lane, double seed, HouseholdPlan plan, int play = 0) => NewGames.Begin(new NewGame(lane, seed) { Own = plan, Play = play });

    public static IEnumerable<object[]> Houses() => new[]
    {
        new object[] { "one young parent, a newborn, nothing in the purse", 2, 0, "ash-house", new double[] { 18, 0 }, 0 },
        new object[] { "eight who are nothing to each other", 26, 60, "maple-house", new double[] { 30, 21, 19, 18, 16, 13, 8, 5 }, 1 },
        new object[] { "one grown-up and seven little ones", 10, 60, "maple-house", new double[] { 34, 0, 0, 1, 1, 2, 3, 4 }, 0 },
        new object[] { "newborn twins", 25, 40, "birch-house", new double[] { 29, 31, 0, 0 }, 0 },
        new object[] { "one parent, five children", 30, 20, "cedar-house", new double[] { 38, 14, 11, 9, 7, 5 }, 0 },
        new object[] { "two couples", 4, 60, "willow-house", new double[] { 33, 35, 28, 27 }, 0 },
        new object[] { "eight grown people at Ash", 31, 10, "ash-house", new double[] { 61, 44, 33, 29, 27, 25, 22, 19 }, 3 },
    };

    [Theory]
    [MemberData(nameof(Houses))]
    public void NobodyGoesWithoutForLong(string what, double seed, double purse, string house, double[] ages, int play)
    {
        var world = Own(NewGames.CLASSIC, seed, House(seed, purse, house, ages), play);
        // (Two houses of neighbours to help out are as good as six here, and the lane is lived in twice as fast.)
        foreach (var other in world.Households.Where((home) => home.HomeChunkId != house).Skip(2).Select((home) => home.HomeChunkId).ToList()) Casting.Vacate(world, other);
        var tally = Live(world, 3);
        output.WriteLine($"{what} (seed {seed}): {tally}");
        Assert.True(tally.Zero == 0 && tally.Longest <= 45, $"{what}: {tally}");
    }

    [Fact]
    public void ALittleOneDroppingOffHungryOverAndOverIsStillSeenTo()
    {
        var world = Own(NewGames.CLASSIC, 2, House(2, 0, "ash-house", 18, 0));
        var infant = world.Life!.Family!.Infants.Single();
        (infant.Fed, infant.Rest, infant.Crying) = (20, 2, null);
        var (naps, was) = (0, false);
        var tally = Live(world, 0.5, (_) => { if (infant.Asleep && !was) naps++; was = infant.Asleep; });
        Assert.True(naps > 0);
        Assert.True(infant.Fed > 30, $"{infant.Fed}");
        Assert.Equal(0, tally.LittleLow);
    }

    [Fact]
    public void SomebodyStarvingGetsUpForItAndIsLetInFirst()
    {
        var world = Worlds.CreateLane(5);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        var ren = world.Agents.First((agent) => agent.Id == "ren");
        var adele = world.Agents.First((agent) => agent.Id == "adele");
        var bed = world.Objects.First((obj) => obj.ChunkId == ren.HomeChunkId && ObjectActions.FixtureOf(obj) == "bed");
        (ren.Channels, ren.Action, ren.X, ren.Z) = (null, new Hearth.Core.Sim.Action { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Remaining = 400, Stage = "hold", StageTime = 0, UntilRested = false, Label = "Sleep" }, bed.UseX, bed.UseZ);
        Channels.EnsureChannels(ren);
        ren.Needs.Hunger = 4;
        // And somebody less hungry has spoken for every bit of food in the house, from the other side of the lane.
        var food = world.Objects.Where((obj) => obj.ChunkId == ren.HomeChunkId && obj.Kind is "fridge" or "cupboard" && obj.Fixture != "bookcase").ToList();
        adele.Needs.Hunger = 60;
        adele.Queue = food.Select((obj) => new QueuedUse { ObjectId = obj.Id, Verb = "eat", Clip = "dish", Label = "Grab a dish", Hold = 4 }).ToList();
        for (var i = 0; i < 90 && ren.Needs.Hunger < 40; i++) SimLoop.Simulate(world, 1);
        Assert.True(ren.Needs.Hunger >= 40, $"{ren.Needs.Hunger} {ren.Action?.Type}");
    }

    [Fact]
    public void WithNothingInTheHouseSomebodyBringsAPlateOutOfTheirOwn()
    {
        var world = Worlds.CreateLane(5);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        var hugo = world.Agents.First((agent) => agent.Id == "hugo");
        bool Food(SimObject obj) => obj.Kind is "fridge" or "cupboard" && obj.Fixture != "bookcase";
        foreach (var obj in world.Objects.Where(Food)) if (obj.ChunkId == hugo.HomeChunkId) obj.Servings = 0;
        foreach (var obj in world.Objects.Where((obj) => obj.ChunkId == hugo.HomeChunkId && ObjectActions.FixtureOf(obj) == "table")) obj.Unreachable = true;
        hugo.Needs.Hunger = 3;
        var before = world.Objects.Where((obj) => Food(obj) && obj.ChunkId != hugo.HomeChunkId).Sum((obj) => obj.Servings ?? 0);
        Hunger.Tick(world);
        Assert.True(hugo.Needs.Hunger > 40, $"{hugo.Needs.Hunger}");
        Assert.Equal(before - 1, world.Objects.Where((obj) => Food(obj) && obj.ChunkId != hugo.HomeChunkId).Sum((obj) => obj.Servings ?? 0));
        var memory = Assert.Single(hugo.Memory.Where((memory) => memory.Kind == "helped"));
        Assert.Contains("plate", memory.Text);
        Assert.Contains(world.Agents.First((agent) => agent.Id == memory.About).Memory, (own) => own.Kind == "helped" && own.About == "hugo");
    }

    [Fact]
    public void ALarderThereIsNoWayToIsNotTriedEveryMinute()
    {
        var world = Worlds.CreateLane(5);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        var hugo = world.Agents.First((agent) => agent.Id == "hugo");
        bool Food(SimObject obj) => obj.Kind is "fridge" or "cupboard" && obj.Fixture != "bookcase" || ObjectActions.FixtureOf(obj) == "table";
        // (Walled in, as somebody building might leave it.)
        foreach (var obj in world.Objects.Where((obj) => obj.ChunkId == hugo.HomeChunkId && Food(obj))) (obj.UseX, obj.UseZ) = (900, 900);
        hugo.Needs.Hunger = 4;
        for (var i = 0; i < 40 && hugo.Needs.Hunger < 30; i++) SimLoop.Simulate(world, 1);
        Assert.True(hugo.Needs.Hunger >= 30, $"{hugo.Needs.Hunger}");
    }

    [Fact]
    public void AHungryChildSitsOutTheLesson()
    {
        var world = Worlds.CreateLane(5);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        var id = Expect.Give(world, "mira", null, 10, "Wilf");
        var child = world.Agents.First((agent) => agent.Id == id);
        do world.Clock.Day++; while (!Upbringing.SchoolDay(world.Clock.Day));
        world.Clock.Minute = 8 * 60;
        SimLoop.Simulate(world, 2);
        world.Clock.Minute = 10 * 60;
        (child.X, child.Z) = (130, 6.1);
        child.Needs.Hunger = 26;
        Assert.Null(Hunger.Seek(world, child));
        // Very hungry, it is no use walking home either: somebody by them has something to share.
        child.Needs.Hunger = 5;
        Assert.Null(Hunger.Seek(world, child));
        var by = world.Agents.First((agent) => agent.Id != id && agent.Role != "player" && Grown.Is(agent));
        (by.X, by.Z, by.Story, by.Action, by.Channels) = (131, 6.1, child.Story ?? 0, null, null);
        (child.Action, child.Channels) = (null, null);
        Hunger.Tick(world);
        Assert.True(child.Needs.Hunger > 25, $"{child.Needs.Hunger}");
        Assert.Contains(child.Memory, (memory) => memory.Kind == "helped");
    }

    [Fact]
    public void AMealSomewhereOnAListIsNotAMeal()
    {
        // (Soak 226: she slept on "eat, at the neighbours' fridge", and another walked home to an armchair with a meal listed after it.)
        var world = Worlds.CreateLane(5);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        (world.Clock.Day, world.Clock.Minute) = (13, 20 * 60);
        world.Life!.Minute = Math.Floor(Life.Now(world));
        var agent = world.Agents.First((one) => one.Role != "player" && Grown.Is(one));
        var near = world.Objects.First((piece) => piece.ChunkId == agent.HomeChunkId && piece.Kind is "fridge" or "cupboard" && piece.ChunkId == agent.HomeChunkId && piece.Fixture != "bookcase");
        var far = world.Objects.Where((piece) => piece.Kind is "fridge" or "cupboard" && piece.Fixture != "bookcase").OrderByDescending((piece) => Math.Abs(piece.UseX - near.UseX) + Math.Abs(piece.UseZ - near.UseZ)).First();
        var bed = world.Objects.First((piece) => piece.Kind == "bed" && piece.ChunkId == agent.HomeChunkId);
        foreach (var asleep in new[] { true, false })
        {
            (agent.X, agent.Z, agent.Story, agent.Channels, agent.Needs.Hunger, agent.Needs.Energy) = (near.UseX, near.UseZ, near.Story ?? 0, null, 9, 70);
            agent.Action = asleep ? new Hearth.Core.Sim.Action { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Remaining = 300, Stage = "hold", UntilRested = false } : null;
            agent.Queue = new() { new QueuedUse { ObjectId = far.Id, Verb = "eat", Clip = "eat", Label = "Eat", Hold = 4 } };
            for (var i = 0; i < 40 && agent.Needs.Hunger < 25; i++) SimLoop.Simulate(world, 0.5);
            Assert.True(agent.Needs.Hunger >= 25, $"asleep {asleep}: {agent.Needs.Hunger:0.0} {agent.Action?.Type} {agent.Action?.Next?.ObjectId}");
        }
    }
}
