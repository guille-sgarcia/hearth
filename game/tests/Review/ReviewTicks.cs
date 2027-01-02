using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>What a tick costs, here and on the branch before (it asks for <c>Kit</c> by name, which is only here). <c>REVIEW_TICKS="seed days plain|boil"</c>.</summary>
[Collection("Walk field")]
public class ReviewTicks : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    [Fact]
    public void Ticks()
    {
        if (Environment.GetEnvironmentVariable("REVIEW_TICKS") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        var (seed, days) = (double.Parse(parts[0]), double.Parse(parts[1]));
        BuildLife.ResetPublished();
        var world = Hearth.Core.Menu.NewGames.Begin(seed, null);
        var crime = typeof(World).Assembly.GetType("Hearth.Core.Sim.Crime");
        void Call(string name, object with) => crime?.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new[] { world, with });
        if (parts[2] != "plain") { Call("SetDark", "everyone"); Call("SetPetty", true); }
        var boil = parts[2] == "boil" ? typeof(ReviewTicks).Assembly.GetType("Hearth.Core.Tests.Review.Kit")?.GetMethod("Boil")?.CreateDelegate<System.Action<World, double>>() : null;
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var warm = Life.Now(world) + 3 * 1440;
        while (Life.Now(world) < warm) SimLoop.Simulate(world, 1);
        GC.Collect();
        var end = Life.Now(world) + days * 1440;
        var ticks = new List<double>(900000);
        var watch = new Stopwatch();
        double people = 0;
        var (collections, slow, slowClean) = (0, 0, 0);
        var worstClean = 0.0;
        while (Life.Now(world) < end)
        {
            boil?.Invoke(world, 6);
            var before = GC.CollectionCount(0);
            watch.Restart();
            SimLoop.Simulate(world, Time.SUBSTEP);
            var took = watch.Elapsed.TotalMilliseconds;
            var clean = GC.CollectionCount(0) == before;
            if (!clean) collections++;
            if (took > 16) { slow++; if (clean) slowClean++; }
            if (clean) worstClean = Math.Max(worstClean, took);
            ticks.Add(took);
            people += world.Agents.Count;
        }
        var total = ticks.Sum();
        people /= ticks.Count;
        ticks.Sort();
        double At(double part) => ticks[(int)(ticks.Count * part)];
        Console.WriteLine(FormattableString.Invariant($"OUT TICKS {asked} n {ticks.Count} people {people:0.0} mean {total / ticks.Count * 1000:0.0} us per person {total / ticks.Count * 1000 / people:0.00} median {At(.5) * 1000:0.0} us p99 {At(.99) * 1000:0.0} us p999 {At(.999):0.000} ms longest {ticks[^1]:0.0} ms longest without a collection {worstClean:0.0} ms over16 {slow} ({slowClean} without) collections {collections}"));
    }
}
