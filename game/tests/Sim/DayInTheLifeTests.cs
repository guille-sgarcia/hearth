using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class DayInTheLifeTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(7)]
    [InlineData(42)]
    public void AWeekWithoutOrders(int seed)
    {
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        var me = w.Agents[0];
        w.Clock.TimeScale = 9;
        var nights = new int[7];
        var days = Environment.GetEnvironmentVariable("HEARTH_DIARY") == "1" ? 28 : 7;
        var stories = 0;
        var lines = new List<string>();
        var last = "";
        var through = -1.0;
        for (var i = 0; i < days * 1440; i++)
        {
            SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
            var minute = w.Clock.Minute;
            var day = (int)w.Clock.Day;
            var night = day - (minute < 360 ? 2 : 1);
            if (night is >= 0 and < 7 && (minute >= 1380 || minute < 360) && me.Action?.Verb == "sleep") nights[night]++;
            var act = me.Action;
            var now = act?.Type switch
            {
                "use" => act.Label ?? act.Verb, "shift" => act.WorkplaceId, "talk" => Life.NameOf(w, act.PartnerId),
                "linger" => act.Label, _ => null
            };
            if (day <= 7 && now != null && now != last)
            {
                lines.Add($"{Time.FormatClock(minute)} {now}");
                last = now;
            }
            if (day <= 8 && minute < 1 && lines.Count > 0)
            {
                output.WriteLine($"Diary {seed}/{day - 1}: {string.Join(", ", lines)}");
                lines.Clear();
            }
            foreach (var r in w.Life!.RecentReactions ?? Enumerable.Empty<ReactionRecord>())
            {
                if (r.At <= through || !SocialStories.Known(r.Kind)) continue;
                output.WriteLine($"Story {seed}/{day} {Time.FormatClock(minute)} {r.Kind}: {r.Line}");
                stories++;
            }
            through = Life.Now(w);
            Assert.Null(Life.PartnerOf(w, me.Id));
        }
        output.WriteLine($"Night minutes {seed}: {string.Join(", ", nights)}. Stories: {stories}");
        Assert.True(nights.Average() >= 350);
        Assert.All(nights, n => Assert.InRange(n, 270, 421));
        if (days == 28) Assert.InRange(stories, 6, 40);
    }

    [Theory]
    [InlineData("full", false)]
    [InlineData("low", false)]
    [InlineData("off", false)]
    [InlineData("full", true)]
    public void WorkEndsAtClosing(string level, bool switchControl)
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        w.Clock.Minute = 600;
        var me = switchControl ? w.Agents.Single(a => a.Id == "adele") : w.Agents[0];
        Actions.CancelAction(w, me);
        var job = Careers.JobNow(w, me.Id)!;
        var site = Workplaces.WorkSiteById(job.WorkplaceId)!;
        (me.X, me.Z) = (site.UseX, site.UseZ);
        Actions.AttendWork(w, me, site.Id, "follow");
        Assert.Equal("shift", me.Action?.Type);
        w.Agents[0].Role = "resident";
        me.Role = "player";
        Autonomy.Set(w, me, level);
        w.Clock.TimeScale = 9;
        SimLoop.Simulate(w, 100);
        Assert.NotEqual("shift", me.Action?.Type);
        if (level == "off") Assert.Null(me.Action);
        else Assert.True(me.Needs.Energy > 30);
    }

    [Fact]
    public void MilestonesOutliveTheirMoodAndTheEverydayMemoryLimit()
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        var a = w.Agents[0];
        Assert.Equal(2, w.Objects.Count(o => o.Kind == "bed" && o.ChunkId == a.HomeChunkId));
        var facts = new[] { "propose", "wedding", "married", "child", "death", "betrayed_secret", "breakup" };
        foreach (var kind in facts) Life.Remember(w, a, kind, kind, "jonah", 1, 90);
        Memories.FadeMemories(a, 1440 * 100);
        for (var i = 0; i < 30; i++) Life.Remember(w, a, "ordinary" + i, "News", null, 0.5, 60);
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed")).Agents[0];
        foreach (var kind in facts) Assert.Equal(1, back.Memory.Single(m => m.Kind == kind).Weight);
        Assert.Equal(Memories.NOTABLE_CAP, back.Memory.Count(m => m.Notable && !Memories.Milestone(m)));
    }

    [Fact]
    public void AnEmptyKitchenDoesNotTrapAStarvingWorkerAtTheirDesk()
    {
        var w = Worlds.CreateLane(4);
        Life.Ensure(w);
        var a = w.Agents.Single(p => p.Id == "hugo");
        w.Objects.RemoveAll(o => o.ChunkId == a.HomeChunkId &&
            ObjectActions.FixtureOf(o) is "larder" or "cupboard" or "table");
        Actions.CancelAction(w, a);
        a.Needs.Hunger = a.Needs.Purpose = 0;
        a.Life!.OffDay = w.Clock.Day;
        w.Clock.TimeScale = 9;
        Assert.Equal("lane-supper", Decisions.ChooseIntent(w, a).OfferId);
        SimLoop.Simulate(w, 15);
        Assert.True(a.Needs.Hunger > 20, a.Life.Why);
    }

    [Theory]
    [InlineData("use", "sleep")]
    [InlineData("use", "sit")]
    [InlineData("shift", null)]
    public void RefusedOrdersKeepActivityAndStairsReplaceIt(string type, string? verb)
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        var me = w.Agents[0];
        var auto = me.Action = new Hearth.Core.Sim.Action { Type = type, Verb = verb, ObjectId = "ash-bed", WorkplaceId = "harbor" };
        me.Life!.SelfDirected = true;
        Assert.NotEqual(Outcome.Done, Actions.QueueUse(w, me, "ash-sofa", "sit"));
        Assert.Same(auto, me.Action);
        Actions.OfferSocial(w, me, "nobody", "chat");
        Assert.Same(auto, me.Action);
        try
        {
            BuildLife.PublishHousehold(w);
            var stair = Occupy.WalkField().Stairs[0];
            (me.X, me.Z) = (stair.Foot.X, stair.Foot.Z);
            Assert.True(Actions.TakeStairs(w, me, stair.Id));
            Assert.Equal("go", me.Action?.Type);
            Assert.False(Autonomy.PlayingSelf(me));
        }
        finally { Occupy.SetWalkField(null); }
    }
}
