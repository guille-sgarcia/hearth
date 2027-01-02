using System;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// One lane's whole save, in a few letters, after so many days. It names nothing of crime, so the same file runs on a core
/// without it: the letters have to be the same. <c>HEARTH_HASH="seed days"</c>; else three days of the setting off against never set.
/// </summary>
[Collection("Walk field")]
public class LaneHashTests
{
    readonly ITestOutputHelper output;
    public LaneHashTests(ITestOutputHelper output) => this.output = output;

    static string Run(double seed, double days, bool off)
    {
        BuildLife.ResetPublished();
        var world = Worlds.CreateLane(seed);
        Life.Ensure(world);
        var crime = typeof(World).Assembly.GetType("Hearth.Core.Sim.Crime");
        if (off) crime?.GetMethod("SetDark", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, new object[] { world, "off" });
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = Life.Now(world) + days * 1440;
        var dump = Environment.GetEnvironmentVariable("HEARTH_DUMP");
        var next = Life.Now(world);
        while (Life.Now(world) < end)
        {
            if (dump != null && Life.Now(world) >= next)
            {
                next += 120;
                var had = world.Life!.GetType().GetProperty("Crime")?.GetValue(world.Life);
                world.Life.GetType().GetProperty("Crime")?.SetValue(world.Life, null);
                System.IO.File.WriteAllText($"{dump}-{Math.Floor(Life.Now(world) / 60):0000}.json", SaveFormat.SaveWorld(world, "x"));
                world.Life.GetType().GetProperty("Crime")?.SetValue(world.Life, had);
            }
            SimLoop.Simulate(world, 2);
        }
        world.Life!.GetType().GetProperty("Crime")?.SetValue(world.Life, null);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SaveFormat.SaveWorld(world, "x"))))[..16];
    }

    [Fact]
    public void OffIsTheLaneAsItWas()
    {
        try
        {
            if (Environment.GetEnvironmentVariable("HEARTH_HASH") is { Length: > 0 } asked)
            {
                var parts = asked.Split(' ').Select(double.Parse).ToArray();
                Console.WriteLine($"OUT hash seed {parts[0]} days {parts[1]}: {Run(parts[0], parts[1], true)}");
                return;
            }
            Assert.Equal(Run(5, 3, false), Run(5, 3, true));
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
