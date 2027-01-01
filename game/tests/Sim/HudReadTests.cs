using System;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class HudReadTests
{
    [Fact]
    public void ClosenessIsDirectionalAndIndependentOfFriendship()
    {
        var w = ReactionTests.Calm();
        var a = w.Agents[0];
        var b = w.Agents[1];
        var mine = SocialModel.Feelings(w, a.Id, b.Id);
        var theirs = SocialModel.Feelings(w, b.Id, a.Id);
        (mine.Closeness, mine.Friendship) = (33.7, 80);
        (theirs.Closeness, theirs.Friendship) = (42.1, 38);
        HudBond Read() => HudCapture.Capture(w, a.Id, null)!.Bonds.Single(row => row.AgentId == b.Id);
        Assert.Equal((34, 42), Read().Closeness);
        mine.Friendship = 15;
        Assert.Equal((34, 42), Read().Closeness);
        theirs.Closeness = 21;
        Assert.Equal((34, 21), Read().Closeness);
    }

    [Fact]
    public void AFeedInProgressReplacesTheCotButtonWithTheCarersName()
    {
        var w = Worlds.CreateLane(7);
        Furnish.Ensure(w);
        Life.Ensure(w);
        SimLoop.Simulate(w, 1);
        var mira = w.Agents.Single(a => a.Id == "mira");
        var jonah = w.Agents.Single(a => a.Id == "jonah");
        var child = Expect.Give(w, mira.Id, null, 0.4, "Otto", "masculine");
        var otto = w.Life!.Family!.Infants.Single(i => i.Id == child);
        (otto.Asleep, otto.Fed, otto.Comfort, otto.Clean) = (false, 22, 85, 90);
        HudLittle Read() => Assert.Single(FamilyCapture.Of(w, mira)!.Little);
        Assert.Equal("baby-feed", Read().Need);
        var cot = Care.CotOf(w, mira.HouseholdId)!;
        Actions.CancelAction(w, jonah);
        (jonah.X, jonah.Z, jonah.Story) = (cot.UseX, cot.UseZ, cot.Story ?? 0);
        Assert.True(Actions.QueueUse(w, jonah, cot.Id, "baby-feed").Ok);
        for (int i = 0; i < 60 && jonah.Action?.Stage != "hold"; i++)
            Actions.ProgressAction(w, jonah, 0.1, 0.1);
        var row = Read();
        Assert.Empty(row.Need);
        Assert.Contains("Jonah is feeding Otto", row.How);
    }

    [Fact]
    public void WhyKeepsAnActiveMemoryBelowTheFirstTwelveCauses()
    {
        var w = ReactionTests.Calm();
        var a = w.Agents[0];
        var gift = Life.Remember(w, a, "gift", "A gift", w.Agents[1].Id, 0.5, 40);
        var shown = a.Life!.Shown;
        shown.Clear();
        for (int i = 0; i < 12; i++)
            shown.Add(new Moodlet { Id = $"event{i}", Label = "A busy day", Source = "event", Value = 6 });
        Moods.AddRemembered(shown, a);
        var life = HudCapture.LifeOf(w, a)!;
        Assert.DoesNotContain(life.Causes, c => c.Id == gift.Id);
        Assert.Contains(life.AllCauses, c => c.Id == gift.Id && c.Value == 4);
    }

    [Fact]
    public void WhyOnlySuggestsAnAvailableSpecificRepair()
    {
        var w = ReactionTests.Calm();
        var a = w.Agents[0];
        var b = w.Agents[1];
        var hurt = Life.Remember(w, a, "broken_promise", "Did not come", b.Id, -0.6, 55);
        hurt.Participants = [a.Id, b.Id];
        HudMemory Read() => Assert.Single(HudCapture.LifeOf(w, a)!.Memories);
        Assert.NotNull(Read().MoodFades);
        Assert.Equal($"{Life.First(b)} can apologize to {Life.First(a)}", Read().Mend);
        hurt.Heard = b.Id;
        Assert.Null(Read().Mend);
        hurt.Fade = 0;
        Assert.Null(Read().MoodFades);
    }

    [Fact]
    public void MemoriesFollowTheHolderAndRetainEvidenceBetweenCaptures()
    {
        var w = ReactionTests.Calm();
        var a = w.Agents[0];
        var b = w.Agents[1];
        var gift = Life.Remember(w, a, "gift", "A gift", b.Id, 0.5, 40);
        var first = HudCapture.LifeOf(w, a)!.Memories;
        var entry = Assert.Single(first);
        Assert.Equal(b.Id, entry.About);
        Assert.Equal(a.Id, entry.Evidence?.HolderId);
        Assert.Equal(gift.Id, entry.Evidence?.Id);
        w.Clock.Minute++;
        Assert.Same(first, HudCapture.LifeOf(w, a)!.Memories);
        gift.Text = "A bigger gift";
        Assert.Equal("A bigger gift", Assert.Single(HudCapture.LifeOf(w, a)!.Memories).Text);
        Assert.Equal("A gift", entry.Text);
        a.Memory.Clear();
        Assert.Empty(HudCapture.LifeOf(w, a)!.Memories);
    }

    [Fact]
    public void SameMinuteChangesInvalidateTheSnapshot()
    {
        var w = ReactionTests.Calm();
        var a = w.Agents[0];
        var b = w.Agents[1];
        var m = Life.Remember(w, a, "gift", "A gift", b.Id, 0.5, 40);
        HudState Read() => HudCapture.Capture(w, a.Id, "person:" + b.Id)!;
        var view = Read();
        Assert.Same(view, Read());
        b.Name = "New Name";
        Assert.Equal("New Name", Read().PersonNames[b.Id]);
        view = Read();
        m.Text = "A bigger gift";
        Assert.NotSame(view, Read());
        Life.OnAccepted(w, a, b, "argue");
        w.Clock.Minute++;
        Life.OnAccepted(w, a, b, "argue");
        Assert.NotNull(Read().RecentReactions[0].Journal);
        w.Life!.RecentReactions!.RemoveAt(0);
        Assert.Single(Read().RecentReactions);
        var journal = Read().Journal;
        Journal.Repair(w.Life);
        Assert.NotSame(journal, Read().Journal);
    }

    [Fact]
    public void WholeCaptureWithAnOpenCard()
    {
        var w = ReactionTests.Calm();
        var a = w.Agents[0];
        var b = w.Agents[1];
        while (w.Agents.Count < 20)
        {
            var extra = (Agent)b.ShallowCopy();
            extra.Id = "extra" + w.Agents.Count;
            w.Agents.Add(extra);
        }
        SocialModel.EnsureSociety(w);
        b.X = a.X + 1;
        for (var i = 0; i < 64; i++) Life.OnAccepted(w, a, b, "argue");
        var target = "person:" + b.Id;
        HudState Read() => HudCapture.Capture(w, a.Id, target)!;
        // Warm CLR and static catalogs on another world, leaving the measured world uncached.
        var warm = ReactionTests.Calm(11);
        Life.OnAccepted(warm, warm.Agents[0], warm.Agents[1], "argue");
        HudCapture.Capture(warm, a.Id, target);
        var watchFirst = System.Diagnostics.Stopwatch.StartNew();
        var begin = GC.GetAllocatedBytesForCurrentThread();
        var first = Read();
        var cold = GC.GetAllocatedBytesForCurrentThread() - begin;
        Console.WriteLine($"First whole capture: {watchFirst.Elapsed.TotalMilliseconds:F4} ms, {cold} bytes");
        Assert.NotNull(first.Card);
        foreach (var fresh in new[] { true, false })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var start = GC.GetAllocatedBytesForCurrentThread();
            var count = fresh ? 20 : 1000;
            for (var i = 0; i < count; i++)
            {
                if (fresh) HudCapture.Invalidate(w);
                Read();
            }
            var bytes = (GC.GetAllocatedBytesForCurrentThread() - start) / count;
            Console.WriteLine($"Whole capture fresh={fresh}: {watch.Elapsed.TotalMilliseconds/count:F4} ms, {bytes} bytes");
            if (!fresh) Assert.True(bytes < 20000);
        }
    }

    [Fact]
    public void OnDutyOnlyWhereTheyWork()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        SimLoop.Simulate(w, 1);
        var me = w.Agents.First((a) => Careers.JobNow(w, a.Id) != null && !LifeStages.Young(LifeStages.StageOf(a)));
        Actions.CancelAction(w, me);
        var own = Careers.JobNow(w, me.Id)!.WorkplaceId;
        HudState At(double x, double z)
        {
            (me.X, me.Z, me.Story) = (x, z, 0);
            return HudCapture.Capture(w, me.Id, null)!;
        }
        foreach (var site in Workplaces.WORK_SITES)
        {
            if (Workplaces.InsideWorkplace(site.UseX, site.UseZ)?.Id is not { } here) continue;
            var seen = At(site.UseX, site.UseZ);
            Assert.Equal(here, seen.DutyHere);
            Assert.Equal(here == own ? own : "", seen.OnDuty);
        }
        Assert.Equal("", At(9, 8).OnDuty);
        // Only a shift is being on duty; the place itself is not.
        Assert.False(At(9, 8).OnShift);
        Shift.BeginShift(me, own);
        Assert.True(HudCapture.Capture(w, me.Id, null)!.OnShift);
    }
}
