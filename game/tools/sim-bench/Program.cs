using System;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hearth.Core.Sim;

// Headless checks of the C# sim. `dotnet run -c Release --project game/tools/sim-bench -- MODE ...`
//   speed [days] [seed]     the full lane at the play pace, one 50 ms substep at a time: ms per substep, sim days a second, garbage
//   snap [count]            what publishing one snapshot to the view costs
//   hash [days] [seeds]     a fingerprint of the whole saved world every six sim hours, for each seed: run it before and
//                           after a change that must not change results and diff the output
// (Its output is compared line by line, also between machines.)
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var mode = args.Length > 0 ? args[0] : "speed";
int Int(int at, int otherwise) => args.Length > at ? int.Parse(args[at]) : otherwise;
switch (mode)
{
    case "speed":
    {
        var days = Int(1, 3);
        var world = Worlds.CreateLane(Int(2, 7));
        for (var i = 0; i < 4000; i++) SimLoop.Simulate(world, Time.SUBSTEP);
        var end = world.Clock.Day + days;
        long steps = 0;
        double worst = 0;
        var took = new System.Collections.Generic.List<double>();
        int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
        var paused = GC.GetTotalPauseDuration();
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        // (The process's own processor time as well: on a shared machine the wall clock says more about the neighbours.)
        var cpu = Process.GetCurrentProcess().TotalProcessorTime;
        var watch = Stopwatch.StartNew();
        while (world.Clock.Day < end)
        {
            var at = watch.Elapsed.TotalMilliseconds;
            SimLoop.Simulate(world, Time.SUBSTEP);
            var one = watch.Elapsed.TotalMilliseconds - at;
            took.Add(one);
            worst = Math.Max(worst, one);
            steps++;
        }
        var ms = watch.Elapsed.TotalMilliseconds;
        var busy = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds;
        Console.WriteLine($"{ms / steps * 1000:0.0} us per substep, {busy / steps * 1000:0.0} us of processor time (worst {worst:0.0} ms), {days / (ms / 1000):0.00} sim days/s, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024.0 / steps:0.0} KB per substep, {steps} substeps");
        took.Sort();
        double Share(double from) { double sum = 0; foreach (var t in took) if (t >= from) sum += t; return sum / ms * 100; }
        Console.WriteLine($"  median {took[took.Count / 2] * 1000:0.0} us, p90 {took[(int)(took.Count * 0.9)] * 1000:0.0}, p99 {took[(int)(took.Count * 0.99)] * 1000:0.0}; share of the time in substeps over 0.2 ms {Share(0.2):0}%, over 1 ms {Share(1):0}%, over 10 ms {Share(10):0}%; collections {GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}, paused {(GC.GetTotalPauseDuration() - paused).TotalMilliseconds:0} of {ms:0} ms");
        break;
    }
    case "snap":
    {
        var count = Int(1, 5000);
        var sim = new SimThread(Worlds.CreateLane(7));
        for (var i = 0; i < 50; i++) sim.Advance(1);
        sim.Post((w) => w);
        for (var i = 0; i < 500; i++) { sim.Post((w) => w); sim.Advance(0); }
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < count; i++) { sim.Post((w) => w); sim.Advance(0); }
        Console.WriteLine($"{watch.Elapsed.TotalMilliseconds / count * 1000:0.0} us per snapshot, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024.0 / count:0.0} KB");
        break;
    }
    case "hash":
    {
        var days = Int(1, 6);
        var seeds = Int(2, 4);
        var lines = new string[seeds * 2];
        // One at a time: worlds share the published walls and other statics, so side by side they disturb each other.
        for (var k = 0; k < seeds * 2; k++)
        {
            var seed = k / 2 + 3;
            // Each seed as the lane (rhythm, lives) and as the golden traces' base world.
            var world = k % 2 == 0 ? Worlds.CreateLane(seed) : Worlds.CreateWorld(seed);
            if (k % 2 == 1) world.LifeOff = true;
            var text = new StringBuilder();
            for (var quarter = 0; quarter < days * 4; quarter++)
            {
                var until = world.Clock.Day * 1440 + world.Clock.Minute + 360;
                while (world.Clock.Day * 1440 + world.Clock.Minute < until) SimLoop.Simulate(world, Time.SUBSTEP);
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SaveFormat.SaveWorld(world, "bench"))))[..12];
                text.AppendLine($"{(k % 2 == 0 ? "lane" : "base")} seed {seed} day {world.Clock.Day} {world.Clock.Minute / 60:00.0} h  rng {world.Rng}  {hash}");
            }
            lines[k] = text.ToString();
        }
        Console.Write(string.Concat(lines));
        break;
    }
    default:
        Console.Error.WriteLine("speed [days] [seed] | snap [count] | hash [days] [seeds]");
        break;
}
