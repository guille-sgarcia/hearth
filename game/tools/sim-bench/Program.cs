using System;
using System.Diagnostics;
using Hearth.Core.Sim;

// Headless timing of the C# sim, the counterpart of `npx tsx game/tools/golden.ts 7 1 --time`.
var days = args.Length > 0 ? int.Parse(args[0]) : 1;
var seed = args.Length > 1 ? double.Parse(args[1]) : 7;
var world = Worlds.CreateWorld(seed);
var watch = Stopwatch.StartNew();
for (var day = 0; day < days; day++)
{
    for (var hour = 0; hour < 24; hour++) SimLoop.Simulate(world, 40);
}
Console.WriteLine($"{watch.ElapsedMilliseconds / days} ms per sim day ({days} days, seed {seed})");
