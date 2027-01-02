using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class ShowerDailyTests(ITestOutputHelper log)
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void CleaningIsProportionalAndBetterShowersFinishEarlier(int grade)
    {
        var w = Worlds.CreateLane(51);
        var a = w.Agents.Single(p => p.Role == "player");
        var shower = w.Objects.Single(o => o.Id == "ash-shower");
        var offer = ObjectActions.OffersFor(shower).Single(o => o.Id == "wash-up");
        (Life.Ensure(w).Purse ??= new()).Better[shower.Id] = grade;
        var duration = 16 / (1 + .35 * grade);
        foreach (var cancel in new[] { true, false })
        {
            Actions.CancelAction(w, a);
            (a.X, a.Z) = (shower.UseX, shower.UseZ);
            a.Motives = new Motives { Hygiene = 10, Fun = 90, Comfort = 80 };
            Assert.True(Actions.QueueUse(w, a, shower.Id, offer.Id).Ok);
            for (int i = 0; i < 100 && a.Action?.Stage != "hold"; i++)
                Actions.ProgressAction(w, a, .05, .075);
            Assert.Equal("bathe", a.Action?.Clip);
            Assert.Equal(duration, a.Action!.Remaining!.Value, 6);
            Actions.ProgressAction(w, a, .05, duration / 4);
            Assert.Equal(24, a.Motives.Hygiene, 6);
            if (cancel) Actions.StopAction(w, a);
            for (int i = 0; i < 100 && a.Action != null; i++) Actions.ProgressAction(w, a, .1, .45);
            Assert.Null(a.Action);
            Assert.Equal(cancel ? 24 : 66, a.Motives.Hygiene, 6);
        }
        Assert.Equal(16, offer.Hold);
        Assert.Equal(4.5, Needs.UseGain("work", "rinse").Hygiene);
        Assert.Equal(5.5, Needs.UseGain("work", "soak").Hygiene);
    }

    /// <summary>Twenty minutes in a lived world; the eight of the first sim where that is replayed.</summary>
    [Theory]
    [InlineData(true, 20), InlineData(false, 8)]
    public void ABathIsLongOnlyWhereDaysHaveARhythm(bool lived, double minutes)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(11);
        Life.Ensure(w);
        w.Town!.Rhythm = lived;
        var tub = w.Objects.First(o => ObjectActions.FixtureOf(o) == "tub");
        var a = w.Agents[0];
        foreach (var other in w.Agents) Actions.CancelAction(w, other);
        (a.X, a.Z, a.Story) = (tub.UseX, tub.UseZ, tub.Story ?? 0);
        Assert.True(Actions.QueueUse(w, a, tub.Id, "wash-up").Ok);
        for (int i = 0; i < 100 && a.Action?.Stage != "hold"; i++) Actions.ProgressAction(w, a, .05, .075);
        Assert.Equal("soak", a.Action?.Clip);
        Assert.Equal(minutes, a.Action!.Remaining!.Value, 6);
    }

    [Theory]
    [InlineData(601, 2)]
    [InlineData(602, 3)]
    public void OneShowerBeforeThreeDifferentShifts(int seed, int count)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        var house = new[] { "mira", "adele", "soren" }.Take(count)
            .Select(id => w.Agents.Single(a => a.Id == id)).ToArray();
        w.Clock.Day = 2;
        w.Clock.TimeScale = 9;
        foreach (var p in w.Agents) Actions.CancelAction(w, p);
        w.Society.Groups.Clear();
        Life.Relocate(w, w.Agents.Single(p => p.Id == "jonah"), "birch");
        foreach (var p in house.Skip(1)) Life.Relocate(w, p, "ash");
        foreach (var obj in w.Objects.Where(o => o.ChunkId == "ash-house" && ObjectActions.FixtureOf(o) is "sink" or "tub"))
            obj.Unreachable = true;
        w.Clock.Minute = house.Min(a => Rhythm.WakeMinute(w, a, w.Clock.Day));
        for (int i = 0; i < count; i++)
        {
            var p = house[i];
            (p.X, p.Z) = (11 + i, 9);
            p.Needs = SimulateTests.N(85, 94, 80, 80);
            p.Motives = new Motives { Hygiene = 18, Fun = 85, Comfort = 85 };
            p.ThinkAt = 0;
        }
        var washed = new double[count];
        var worked = new double[count];
        while (w.Clock.Minute < 10 * 60)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            for (int i = 0; i < count; i++)
            {
                if (house[i].Action is { Clip: "bathe", Stage: "hold" }) washed[i] += .45;
                if (house[i].Action?.Type == "shift" && worked[i] == 0) worked[i] = w.Clock.Minute;
            }
        }
        for (int i = 0; i < count; i++)
            log.WriteLine($"SHARED {seed} {house[i].Id} wash={washed[i]:F1} opening={Commute.Schedule(w, house[i])!.Start} arrival={worked[i]:F1}");
        for (int i = 0; i < count; i++)
        {
            var open = Commute.Schedule(w, house[i])!.Start;
            Assert.InRange(worked[i], open, open + 15);
            Assert.True(washed[i] > 0);
        }
    }
}
