using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class FreeWillTests
{
    [Theory]
    [InlineData(7)]
    [InlineData(42)]
    [InlineData(1)]
    public void LeftAloneForAWeekKeepsNeedsUpAndGetsPaid(int seed)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        var a = w.Agents.Single(p => p.Role == "player");
        Assert.Equal("simple", Needs.NeedSetOf(a));
        var needs = new[] { "hunger", "energy", "fun", "hygiene", "social", "purpose", "comfort" };
        var below = new int[needs.Length];
        var worked = new System.Collections.Generic.HashSet<double>();
        w.Clock.TimeScale = seed == 7 ? Time.DEFAULT_TIMESCALE : 9;
        for (int i = 0; i < 7 * 1440; i++)
        {
            SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
            if (a.Life!.Worked is double day) worked.Add(day);
            for (int n = 0; n < needs.Length; n++)
            {
                below[n] = Needs.ShownNeedValue(a, needs[n]) < 10 ? below[n] + 1 : 0;
                if (below[n] > 60) Assert.Fail($"{needs[n]} low day {w.Clock.Day} {Time.FormatClock(w.Clock.Minute)} {a.Action?.Type} {a.Action?.Next?.ObjectId} {a.Life.WhyWhat}: {a.Life.Why}");
            }
        }
        Assert.True(worked.Count >= 5, $"Paid on days {string.Join(',', worked)}");
    }

    [Fact]
    public void NoAutomaticCommitmentsOrSpendingEvenWithAWant()
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        var a = w.Agents[0];
        var b = w.Agents.First(p => LifeStages.RomanceFits(w, a, p));
        Life.SeedBackstory(w, a.Id, new Backstory { Ties = new[] { new BackstoryTie(b.Id, "partners") } });
        a.Life!.SelfDirected = true;
        SocialModel.Nudge(w, a.Id, b.Id, ("resentment", 80));
        foreach (var kind in new[] { "child", "gift", "movein", "partner", "kiss" })
        {
            Wants.Offer(w, a, kind, b.Id, kind, true);
            Assert.DoesNotContain(Life.OfferFor(w, a, b), new[] { "breakup", "child", "adopt", "gift", "present", "movein", "partner", "kiss", "propose", "wedding" });
        }
    }

    [Fact]
    public void AnOrderAfterReloadReplacesTheAutomaticShiftAndKeepsLaterOrders()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var a = w.Agents[0];
        a.Life!.SelfDirected = true;
        Shift.BeginShift(a, "harbor", w);
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
        a = w.Agents[0];
        Assert.True(Autonomy.PlayingSelf(a));
        var bed = w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind == "bed");
        Assert.Equal(Outcome.Done, Actions.QueueUse(w, a, bed.Id, "nap"));
        SimLoop.Simulate(w, 1 / Time.DEFAULT_TIMESCALE);
        Assert.Equal("nap", a.Action?.Next?.Clip ?? a.Action?.Clip);
        Assert.False(Autonomy.PlayingSelf(a));
    }

    [Fact]
    public void OffWaitsLowAnswersHungerAndOrdersTakeOverImmediately()
    {
        var w = Worlds.CreateLane();
        var a = w.Agents.Single(p => p.Role == "player");
        Autonomy.Set(w, a, "off");
        a.SocialCooldown = 100; // No interruptions from an approaching neighbour during the grace period.
        a.Needs.Hunger = 15;
        SimLoop.Simulate(w, 40);
        Assert.Null(a.Action);
        Autonomy.Set(w, a, "low");
        SimLoop.Simulate(w, 1);
        Assert.Null(a.Action);
        SimLoop.Simulate(w, 2);
        Assert.True(Autonomy.PlayingSelf(a));
        Assert.StartsWith("Eat", a.Life!.WhyWhat);
        var previous = a.Action;
        Assert.Equal(Outcome.Done, Actions.QueueWalk(w, a, 12, 4));
        Assert.NotSame(previous, a.Action);
        Assert.Equal("Go here", a.Action!.Next!.Label);
        Assert.False(Autonomy.PlayingSelf(a));
        Assert.Equal(Outcome.Done, Actions.QueueWalk(w, a, 11, 5));
        Assert.Single(a.Queue!);
    }
}
