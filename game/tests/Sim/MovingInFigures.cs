using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class MovingInFigures
{
    /// <summary>
    /// Asked for with HEARTH_COUPLES=from-to: how couples get on over three weeks, a lane at a time. HEARTH_ARM=alone: no cousin comes;
    /// quiet: no story cards at all. (It runs on a lane from before there were stories too, where neither means anything.)
    /// </summary>
    [Fact]
    public void CouplesInThreeWeeks()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_COUPLES") is not { Length: > 0 } asked) return;
        var arm = Environment.GetEnvironmentVariable("HEARTH_ARM") ?? "";
        var span = asked.Split('-').Select(int.Parse).ToArray();
        for (var seed = span[0]; seed <= span[1]; seed++)
        {
            var world = Worlds.CreateFurnishedLane(seed);
            foreach (var agent in world.Agents) agent.Role = "resident";
            Life.Ensure(world);
            if (arm != "") typeof(MovingInFigures).Assembly.GetType("Hearth.Core.Tests.Sim.NobodyMovesIn")?.GetMethod(arm == "quiet" ? "Quiet" : "On")!.Invoke(null, new object[] { world });
            var (start, people, seen) = (world.Clock.Day, world.Agents.Count, new Dictionary<string, string>());
            var days = new Dictionary<string, List<string>>();
            while (world.Clock.Day < start + 21)
            {
                SimLoop.Simulate(world, 1 / Time.DEFAULT_TIMESCALE);
                foreach (var bond in world.Life!.Bonds)
                {
                    var key = bond.A + "|" + bond.B;
                    var was = seen.GetValueOrDefault(key, "");
                    if (bond.Romance == was) continue;
                    seen[key] = bond.Romance;
                    if (!days.TryGetValue(bond.Romance, out var list)) days[bond.Romance] = list = new();
                    list.Add($"{world.Clock.Day - start:0}:{key}");
                }
            }
            int Of(string stage) => days.TryGetValue(stage, out var list) ? list.Count : 0;
            // (Whoever has no bed of their own at the end, over all the houses, a couple who live together sharing one.)
            var short_ = world.Households.Sum((home) => Math.Max(0, home.MemberIds.Count - world.Life!.Bonds.Count((bond) => bond.Romance == "living" && home.MemberIds.Contains(bond.A) && home.MemberIds.Contains(bond.B))
                - world.Objects.Count((obj) => obj.ChunkId == home.HomeChunkId && obj.Unreachable != true && ObjectActions.FixtureOf(obj) == "bed")));
            var wants = world.Agents.Count((agent) => agent.Life?.Wants.Any((want) => want.Kind == "movein") == true);
            Console.WriteLine($"COUPLES {seed}: dating {Of("dating")} partners {Of("partners")} living {Of("living")} came {world.Agents.Count - people} short {short_} wants {wants} | {string.Join("; ", new[] { "dating", "partners", "living", "ex" }.Where(days.ContainsKey).Select((stage) => stage + " " + string.Join(" ", days[stage])))}");
        }
    }
}
