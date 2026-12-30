using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/simulate.test.ts, test/time.test.ts and test/sim-liveness.test.ts.</summary>
[Collection("Timing")]
public class SimulateTests
{
    internal static Agent Person(World world, string id) => world.Agents.First((agent) => agent.Id == id);
    internal static SimObject Piece(World world, string id) => world.Objects.First((obj) => obj.Id == id);
    internal static NeedValues N(double hunger, double energy, double social, double purpose) =>
        new() { Hunger = hunger, Energy = energy, Social = social, Purpose = purpose };

    [Fact]
    public void IsDeterministicForASharedSeedAndElapsedTime()
    {
        var a = Worlds.CreateWorld(42);
        var b = Worlds.CreateWorld(42);
        SimLoop.Simulate(a, 18);
        SimLoop.Simulate(b, 18);
        Assert.Equal(SaveFormat.SaveWorld(a, "t"), SaveFormat.SaveWorld(b, "t"));
    }

    [Fact]
    public void SpendsAServingWhenSomeoneEats()
    {
        var world = Worlds.CreateWorld(8);
        var jonah = Person(world, "jonah");
        jonah.Needs = N(4, 90, 90, 90);
        jonah.SocialCooldown = 40;
        foreach (var agent in world.Agents)
        {
            if (agent.Id == "jonah") continue;
            agent.Needs = N(95, 95, 95, 95);
            agent.SocialCooldown = 40;
        }
        var fridge = Piece(world, "ash-fridge");
        var before = fridge.Servings!.Value;
        Actions.CancelAction(world, jonah);
        Assert.True(Actions.QueueUse(world, jonah, fridge.Id, "snack").Ok);
        // Check before the next automatic restock at 10:00.
        for (int i = 0; i < 35 && fridge.Servings == before; i++)
            SimLoop.Simulate(world, 1 / Time.DEFAULT_TIMESCALE);
        Assert.True(fridge.Servings < before);
        SimLoop.Simulate(world, 8);
        Assert.True(jonah.Needs.Hunger > 4);
    }

    [Fact]
    public void AdvancesAMeasuredStretchOfTheDayWithoutDiverging()
    {
        var world = Worlds.CreateWorld(9);
        var watch = Stopwatch.StartNew();
        SimLoop.Simulate(world, 120);
        Assert.True(world.Clock.Minute > 9 * 60 + 24);
        Assert.True(watch.ElapsedMilliseconds < 8000);
        Assert.Equal(9, world.Agents.Count);
    }

    [Fact]
    public void HoldsTheClockTheWalkAndAPressedInteractionWhilePaused()
    {
        var world = Worlds.CreateWorld(3);
        var mira = Person(world, "mira");
        var minute = world.Clock.Minute;
        var hunger = mira.Needs.Hunger;
        var x = mira.X;
        world.Clock.TimeScale = 0;
        world.Control!.WishX = 1;
        world.Control.Interact = true;
        SimLoop.Simulate(world, 2);
        Assert.Equal(minute, world.Clock.Minute);
        Assert.Equal(hunger, mira.Needs.Hunger);
        Assert.Equal(x, mira.X);
        Assert.False(world.Control.Interact);
    }

    [Fact]
    public void AdvancesTheDayFurtherAtAFasterPace()
    {
        var calm = Worlds.CreateWorld(4);
        var rush = Worlds.CreateWorld(4);
        rush.Clock.TimeScale = 4.5;
        SimLoop.Simulate(calm, 2);
        SimLoop.Simulate(rush, 2);
        var start = 1 * 1440 + 9 * 60 + 24;
        var calmMinutes = calm.Clock.Day * 1440 + calm.Clock.Minute - start;
        var rushMinutes = rush.Clock.Day * 1440 + rush.Clock.Minute - start;
        Assert.True(rushMinutes > calmMinutes * 2);
    }

    [Fact]
    public void WalksAResidentFartherWhenThePaceIsHigher()
    {
        var calm = Worlds.CreateWorld(1);
        var rush = Worlds.CreateWorld(1);
        Agent Park(World world)
        {
            var jonah = Person(world, "jonah");
            jonah.Action = new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(jonah.X + 4, jonah.Z) }, Next = new Followup { Type = "idle" }, Stuck = 0 };
            return jonah;
        }
        var slow = Park(calm);
        var fast = Park(rush);
        var slowStart = slow.X;
        var fastStart = fast.X;
        rush.Clock.TimeScale = 4.5;
        SimLoop.Simulate(calm, 0.5);
        SimLoop.Simulate(rush, 0.5);
        Assert.True(fast.X - fastStart > (slow.X - slowStart) * 2);
    }

    // ---- time.test.ts

    [Fact]
    public void FormatsTheMinuteAndNamesThePartOfDay()
    {
        Assert.Equal("09:24", Time.FormatClock(9 * 60 + 24));
        Assert.Equal("morning", Time.PhaseOf(9 * 60));
        Assert.Equal("afternoon", Time.PhaseOf(15 * 60));
        Assert.Equal("dusk", Time.PhaseOf(18 * 60));
        Assert.Equal("night", Time.PhaseOf(23 * 60));
        Assert.Equal("dawn", Time.PhaseOf(6 * 60));
    }

    [Fact]
    public void PutsTheSunUpAtNoonAndDownAtMidnight()
    {
        Assert.True(Time.SunAltitude(12 * 60) > 0.9);
        Assert.True(Time.SunAltitude(0) < -0.9);
        Assert.True(Time.Darkness(12 * 60) < 0.2);
        Assert.True(Time.Darkness(0) > 0.8);
        Assert.True(Time.LampIntensity(0) > Time.LampIntensity(12 * 60));
    }

    // ---- sim-liveness.test.ts

    [Fact]
    public void NeverStandForGoodOnAWalkThatHasArrivedOverADayAndAHalf()
    {
        var world = Worlds.CreateWorld(7);
        world.Clock.TimeScale = 1.5;
        var stuckSince = new Dictionary<string, int>();
        var worst = 0;
        for (var m = 0; m < 1440 * 1.5; m += 1)
        {
            for (var k = 0; k < 14; k++) SimLoop.Simulate(world, 0.05);
            foreach (var agent in world.Agents)
            {
                if (agent.Role == "player") continue;
                var arrived = Channels.RunningActivities(agent).Any((action) => action.Type == "go" && action.Waypoints!.Count == 0);
                if (!arrived) stuckSince.Remove(agent.Id);
                else
                {
                    if (!stuckSince.ContainsKey(agent.Id)) stuckSince[agent.Id] = m;
                    worst = System.Math.Max(worst, m - stuckSince[agent.Id]);
                }
            }
        }
        Assert.True(worst < 5);
        foreach (var agent in world.Agents) if (agent.Role != "player") Assert.True(agent.Needs.Hunger > 0);
    }

    [Fact]
    public void EndsAWalkToANeighboursDoorInTheVisitOnce()
    {
        var world = Worlds.CreateWorld(4);
        var jonah = Person(world, "jonah");
        Households.LeaveGuest(world, "jonah");
        var door = Households.DoorStep("birch-house")!.Value;
        jonah.X = door.X + 3;
        jonah.Z = door.Z;
        jonah.Action = null;
        jonah.Channels = null;
        JsJson.DeleteKey(jonah, "channels");
        Actions.BeginIntent(world, jonah, new Intent { Type = "visit", HostHouseholdId = "birch" });
        var before = jonah.Memory.Count;
        for (var i = 0; i < 400; i++) Actions.ProgressAction(world, jonah, 0.05, 0.075);
        Assert.Null(jonah.Action);
        Assert.Equal(1, jonah.Memory.Count - before);
    }

    [Fact]
    public void LetsGoOfThePieceTheNewPlayerWasWalkingToWhenThePlayedHomeSwitches()
    {
        var world = Worlds.CreateWorld(7);
        var adele = Person(world, "adele");
        Actions.CancelAction(world, adele);
        Actions.BeginIntent(world, adele, Intent.Use("eat", "birch-cupboard"));
        var cupboard = Piece(world, "birch-cupboard");
        if (cupboard.OccupantId != "adele") return;
        Households.SwitchHousehold(world, "birch");
        for (var i = 0; i < 14 * 60; i++) SimLoop.Simulate(world, 0.05);
        if (adele.Role == "player" && adele.Action == null) Assert.Null(cupboard.OccupantId);
    }
}
