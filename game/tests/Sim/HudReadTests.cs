using System;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class HudReadTests
{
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
}
