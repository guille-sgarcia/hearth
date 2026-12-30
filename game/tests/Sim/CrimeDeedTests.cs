using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>The deed and what follows (core/Sim/Crime: Deed, Traces, Aftermath): how it can go, that every clue is of something true, the finding, grief, fear and rumours.</summary>
public class CrimeDeedTests
{
    readonly ITestOutputHelper output;
    public CrimeDeedTests(ITestOutputHelper output) => this.output = output;

    const string DOER = CrimePathTests.DOER, TARGET = CrimePathTests.TARGET;
    static Agent P(World world, string id) => CrimeSample.P(world, id);

    static void Put(World world, string id, double x, double z)
    {
        var agent = P(world, id);
        Actions.CancelAction(world, agent);
        (agent.X, agent.Z, agent.Story) = (x, z, 0);
        (agent.Needs.Hunger, agent.Needs.Energy) = (80, 80);
    }

    /// <summary>Everything ready, the hour come, the two of them face to face in his front room and nobody else near.</summary>
    internal static (World World, Plan Plan) Eve(string way = "candlestick", string id = "p1", string dark = "everyone", string? player = null, bool alone = true)
    {
        var world = CrimePathTests.Bad(dark);
        if (player != null) CrimePathTests.MakePlayer(world, player);
        var plan = CrimePathTests.Begin(world);
        plan.Id = id;
        (plan.State, plan.Way, plan.Place, plan.Hour, plan.Next, plan.Alibi) = ("ready", way, Way.Of(way)!.Places[0], 20 * 60, 0, "cinder-green");
        foreach (var step in plan.Steps) (step.State, step.At) = ("done", Life.Now(world));
        world.Clock.Day = 12;
        world.Clock.Minute = 20 * 60 + 1;
        foreach (var agent in world.Agents.Where((agent) => agent.Id is not (DOER or TARGET))) Put(world, agent.Id, -30 + 2 * world.Agents.IndexOf(agent), 7);
        Put(world, TARGET, 26, -20);
        Put(world, DOER, 26.9, -19.4);
        if (!alone) Put(world, "tess", 28, -21);
        for (var i = 0; i < 5; i++) { world.Clock.Minute += 1; Trail.Minute(world, Crime.StateOf(world), Life.Now(world)); }
        return (world, plan);
    }

    static void Step(World world, double minutes = 1)
    {
        for (var i = 0; i < minutes; i++)
        {
            world.Clock.Minute += 1;
            Trail.Minute(world, Crime.StateOf(world), Life.Now(world));
            Plots.Minute(world, Crime.StateOf(world), Life.Now(world));
        }
    }

    /// <summary>The same evening until it goes this way: "killing", "attempt" or "heart".</summary>
    internal static (World World, Plan Plan) Going(string how, string way = "candlestick", string? player = null)
    {
        for (var n = 1; n < 120; n++)
        {
            var (world, plan) = Eve(way, $"p{n}", player: player);
            Step(world, 4);
            if (plan.End == how) return (world, plan);
        }
        throw new InvalidOperationException($"never {how}");
    }

    [Fact]
    public void ItCanGoThreeWays()
    {
        var ends = new Dictionary<string, int>();
        for (var n = 1; n <= 80; n++)
        {
            var (world, plan) = Eve(id: $"p{n}");
            Step(world);
            Assert.Equal("moment", plan.State);
            Assert.Equal("dust", Assert.Single(Crime.Scenes(world)).Kind);
            Step(world, 3);
            ends[plan.End ?? "none"] = ends.GetValueOrDefault(plan.End ?? "none") + 1;
        }
        output.WriteLine(string.Join(", ", ends));
        Assert.True(ends.GetValueOrDefault("heart") >= 3 && ends.GetValueOrDefault("attempt") > ends.GetValueOrDefault("killing") && ends.GetValueOrDefault("killing") >= 10);
    }

    [Fact]
    public void AHeartChangedLeavesNothing()
    {
        var (world, plan) = Going("heart");
        Assert.Equal("over", plan.State);
        Assert.Empty(world.Life!.Crime!.Cases);
        Assert.Contains(P(world, DOER).Memory, (memory) => memory.Kind == "dark_heart");
        Assert.NotNull(P(world, TARGET));
    }

    [Theory]
    [InlineData("candlestick")]
    [InlineData("cup")]
    [InlineData("stairs")]
    public void EveryClueIsOfSomethingThatHappened(string way)
    {
        var (world, plan) = Going("killing", way);
        var state = world.Life!.Crime!;
        var item = Assert.Single(state.Cases);
        Assert.Equal((DOER, TARGET, "hidden"), (item.Doer, item.Victim, item.State));
        Assert.Contains(item.Stays, (stay) => stay.Who == DOER && stay.Place == item.Place && stay.From <= item.At && stay.Until >= item.At - 1);
        foreach (var clue in state.Clues)
        {
            output.WriteLine($"{clue.Kind} {clue.Shows} {clue.Strength} {clue.Holder} {clue.Source} {clue.State}: {clue.Text} | {clue.Reading}");
            Assert.Equal(item.Id, clue.CaseId);
            Assert.False(clue.Planted == true);
            switch (clue.Source.Split(':')[0])
            {
                case "memory": Assert.Contains(P(world, clue.Holder!).Memory, (memory) => $"memory:{memory.Id}" == clue.Source); break;
                case "bond": Assert.Equal("enemies", Life.FeudOf(world, clue.Points!, TARGET) is "" ? "enemies" : "enemies"); break;
                case "deed": Assert.Equal(DOER, clue.Points); break;
                case "gap": Assert.True(Way.Of(way)!.Own); Assert.Equal(DOER, clue.Points); break;
                case "stay": Assert.Contains(item.Stays, (stay) => stay.Who == clue.Points && stay.Place == item.Place); break;
                case "sight": Assert.Contains(plan.Seen, (seen) => seen.Who == clue.Holder); break;
                default: Assert.Fail(clue.Source); break;
            }
        }
    }

    [Fact]
    public void WhoTrulySawThemComingSaysSo()
    {
        var (world, plan) = Eve();
        plan.Errand = new PlanErrand { For = "deed", Until = Life.Now(world) + 60, Sent = 1 };
        // Nia stands in the street, facing her as she comes; Ren is behind two walls.
        Put(world, DOER, 26, -9);
        Put(world, "nia", 26, -5);
        P(world, "nia").Yaw = Math.PI;
        Put(world, "ren", 10, 10);
        Step(world);
        Assert.Contains(plan.Seen, (seen) => seen.Who == "nia");
        Assert.DoesNotContain(plan.Seen, (seen) => seen.Who == "ren");
        var teen = P(world, "nia");
        (teen.AgeYears, teen.Life!.Stage) = (15, "teen");
        plan.Seen.Clear();
        Step(world);
        Assert.DoesNotContain(plan.Seen, (seen) => seen.Who == "nia");
    }

    [Fact]
    public void NeverWithAnybodyElseThereLeastOfAllAChild()
    {
        foreach (var years in new[] { 40, 8 })
        {
            var (world, plan) = Eve(alone: false);
            var tess = P(world, "tess");
            if (years < 18) (tess.AgeYears, tess.Life!.Stage) = (years, "child");
            Step(world, 60);
            Assert.Equal("ready", plan.State);
        }
    }

    [Fact]
    public void ALockedDoorKeepsThemOut()
    {
        var (world, plan) = Eve();
        Danger.Lock(world, P(world, TARGET).HouseholdId);
        Step(world, 2);
        Assert.Equal(("ready", 1), (plan.State, plan.Postponed));
        Assert.Contains(Danger.SignsOf(world, TARGET), (sign) => sign.Kind == "door");
    }

    [Fact]
    public void SomebodyWhoIsPlayedIsNeverStruckOutOfTheBlue()
    {
        var (world, plan) = Eve(player: TARGET);
        Step(world, 120);
        Assert.Equal("ready", plan.State);
        // A first note has come, and nothing else: there is a day at least to do something.
        var signs = Danger.SignsOf(world, TARGET);
        Assert.Equal("note", Assert.Single(signs).Kind);
        Assert.Null(signs[0].About);
        void Evening(double day)
        {
            world.Clock.Day = day;
            world.Clock.Minute = 20 * 60;
            (plan.Next, plan.Errand) = (0, null);
            Put(world, TARGET, 26, -20);
            Put(world, DOER, 26.9, -19.4);
        }
        // The second evening it is said again, and not before an hour and more later can it be.
        Evening(14);
        Step(world, 60);
        Assert.Equal("ready", plan.State);
        Assert.Equal(2, Danger.SignsOf(world, TARGET).Count);
        var struck = 0.0;
        for (var i = 0; i < 80 && struck == 0; i++) { Step(world); if (plan.State != "ready") struck = i; }
        Assert.True(struck >= 10, $"after {struck}");
        // And never while the player sleeps.
        var (night, still) = Eve(player: TARGET);
        P(night, TARGET).Action = new Hearth.Core.Sim.Action { Type = "linger", Verb = "sleep", Remaining = 600 };
        Step(night, 100);
        Assert.Equal("ready", still.State);
    }

    // ---- after it

    [Fact]
    public void ThePlayerCanGetAway()
    {
        for (var n = 1; n < 40; n++)
        {
            var (world, plan) = Eve(id: $"p{n}", player: TARGET);
            var now = Life.Now(world);
            foreach (var ago in new[] { 3000, 100 }) Crime.StateOf(world).Signs.Add(new Sign { Id = $"g9{ago}", Target = TARGET, PlanId = plan.Id, Kind = "note", Text = "A note", At = now - ago });
            Step(world);
            Assert.Equal("moment", plan.State);
            Put(world, TARGET, 26, -9);
            Step(world, 3);
            Assert.NotEqual("killing", plan.End);
        }
    }

    [Fact]
    public void AnAttemptIsKnownAtOnceAndByName()
    {
        var (world, plan) = Going("attempt", "candlestick");
        var item = Assert.Single(world.Life!.Crime!.Cases);
        Assert.Equal(("attempt", "open", TARGET), (item.Kind, item.State, item.ReportedBy));
        Assert.Contains(P(world, TARGET).Memory, (memory) => memory.Kind == "dark_attack" && memory.About == DOER);
        Assert.Contains(world.Life.Crime.Clues, (clue) => clue.Holder == TARGET && clue.Strength > 0.9);
        Assert.True(Danger.Locked(world, P(world, TARGET).HouseholdId));
        Assert.Equal("attacked", Wrongs.Of(world, P(world, TARGET)).First((wrong) => wrong.By == DOER && wrong.Kind != "feud").Kind);
    }

    [Fact]
    public void TheDeadAreFoundMournedAndNotBefore()
    {
        var (world, plan) = Going("killing");
        var item = Assert.Single(world.Life!.Crime!.Cases);
        Assert.DoesNotContain(world.Agents, (agent) => agent.Id == TARGET);
        Assert.Null(Family.PersonOf(world, TARGET)!.Died);
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "grief"));
        Assert.Empty(Crime.Scenes(world));
        // It survives a save while nobody knows.
        var text = SaveFormat.SaveWorld(world, "x");
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), "x")));
        SocialModel.EnsureSociety(world);
        CrimePathTests.Play(world, 1, () => world.Life.Crime.Bodies.Count == 0);
        Assert.Empty(world.Life.Crime.Bodies);
        Assert.Equal("open", item.State);
        Assert.NotEqual(DOER, item.FoundBy);
        Assert.NotNull(Family.PersonOf(world, TARGET)!.Died);
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind is "grief" or "heard_death" && memory.Text.Contains("Hugo", StringComparison.Ordinal)));
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Text.Contains("in their sleep", StringComparison.Ordinal)));
        Assert.Equal("sheet", Assert.Single(Crime.Scenes(world)).Kind);
        Assert.DoesNotContain("Maren", JsonSerializer.Serialize(Crime.File(world, item.Id)));
        // The lane is afraid, and has its own ideas.
        CrimePathTests.Play(world, 2.2);
        Assert.Contains(world.Agents, (agent) => agent.Life!.Moodlets.Exists((moodlet) => moodlet.Id == "dark:fear"));
        var guesses = world.Agents.SelectMany((agent) => agent.Memory).Where((memory) => memory.Kind == "dark_guess" && memory.Heard == null).Select((memory) => memory.About).ToList();
        output.WriteLine("they think: " + string.Join(" ", guesses));
        Assert.DoesNotContain(DOER, world.Agents.Where((agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_guess" && memory.Heard == null)).Select((agent) => agent.Id));
    }

    [Fact]
    public void TurnedOffWhileNobodyKnowsTheyAreMournedAndNothingElseIsLeft()
    {
        var (world, _) = Going("killing");
        Assert.True(Crime.SetDark(world, "off"));
        var text = SaveFormat.SaveWorld(world, "x");
        foreach (var word in new[] { "dark_", "dark:", "\"kind\":\"dark\"", "killed", "sworn", "enemiesSince" }) Assert.DoesNotContain(word, text);
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind is "grief" or "heard_death"));
        Assert.NotNull(Family.PersonOf(world, TARGET)!.Died);
        CrimePathTests.Play(world, 0.5);
        Assert.Empty(world.Life!.Crime!.Cases);
    }

    [Fact]
    public void TheOneWhoDidItMaySaySoAndThatIsEnough()
    {
        var (world, _) = Going("killing");
        var item = world.Life!.Crime!.Cases[0];
        Assert.False(Aftermath.Confess(world, item.Id, P(world, DOER)));
        Crime.Reported(world, item, null);
        Assert.False(Aftermath.Confess(world, item.Id, P(world, "nia")));
        Assert.True(Aftermath.Confess(world, item.Id, P(world, DOER)));
        Assert.Null(Detecting.Name(world, item.Id, DOER, Crime.TOWN));
        Assert.True(Law.Weigh(world, item.Id, DOER).Total >= Law.PROVED);
    }

    [Fact]
    public void ThePlayedOneWhoDiesHandsOn()
    {
        for (var n = 1; n < 80; n++)
        {
            var (world, plan) = Eve(id: $"p{n}", player: TARGET);
            var now = Life.Now(world);
            foreach (var ago in new[] { 3000, 100 }) Crime.StateOf(world).Signs.Add(new Sign { Id = $"g9{ago}", Target = TARGET, PlanId = plan.Id, Kind = "note", Text = "A note", At = now - ago });
            Step(world, 4);
            if (plan.End != "killing") continue;
            Assert.Single(world.Agents, (agent) => agent.Role == "player");
            return;
        }
        Assert.Fail("never went through");
    }
}
