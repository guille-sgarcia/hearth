using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool: HEARTH_FAMILIES=from-to. The first week of a family of the player's own on a new lane, nobody steering: who leaves, and how long the little one is without anybody grown.</summary>
[Collection("Walk field")]
public class ReviewFamilies
{
    static (string, HouseholdPlan)[] ALL() => new[]
    {
            ("two parents in work, a child and a baby", HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38).Edit(1, (p) => p with { Career = "harbor-clerk" }).Add(4, 9).Add(5, 1).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent").Relate(0, 3, "parent").Relate(1, 3, "parent")),
            ("grown children, and no bed free", HouseholdPlan.Fresh(2).Edit(0, (p) => p with { Years = 52 }).Add(3, 50).Add(4, 24).Add(5, 22).Add(6, 21).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent").Relate(0, 3, "parent").Relate(1, 3, "parent").Relate(0, 4, "parent").Relate(1, 4, "parent")),
            ("one parent in work, a baby", HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38).Add(5, 1).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent")),
            ("a couple, their two little ones, a brother and a friend", HouseholdPlan.Fresh(1).Add(2, 30).Add(3, 28).Add(4, 33).Add(5, 1).Add(6, 2).Relate(0, 1, "partners").Relate(0, 2, "siblings").Relate(0, 4, "parent").Relate(1, 4, "parent").Relate(0, 5, "parent").Relate(1, 5, "parent")),
    };

    readonly HashSet<string> seenCards = new();

    [Fact]
    public void Run()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_FAMILIES") is not { Length: > 0 } asked) return;
        var span = asked.Split('-').Select(int.Parse).ToArray();
        foreach (var (name, plan) in (Environment.GetEnvironmentVariable("HEARTH_FAMILY") is { Length: > 0 } only ? ALL().Skip(int.Parse(only)).Take(1) : ALL()))
        {
            if (plan.Problem() is { } wrong) { Console.WriteLine($"FAMILY {name}: {wrong}"); continue; }
            for (var seed = span[0]; seed <= span[1]; seed++)
            {
                var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.37);
                var me = w.Agents.Single((a) => a.Role == "player");
                var (house, home) = (me.HomeChunkId, me.HouseholdId);
                var people = w.Agents.Where((a) => a.HouseholdId == home).Select((a) => a.Id).ToList();
                w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
                var alone = new double[9];
                var off = new SortedDictionary<string, int>();
                var (taken, looked) = ("", 0);
                var seen = new HashSet<LifeEvent>();
                var cards = new List<string>();
                while (w.Clock.Day < (Environment.GetEnvironmentVariable("HEARTH_DAYS") is { Length: > 0 } d ? int.Parse(d) : 8))
                {
                    var was = Life.Now(w);
                    SimLoop.Simulate(w, 0.3);
                    var grown = w.Agents.Where((a) => a.HouseholdId == home && Grown.Is(a)).ToList();
                    if (w.Life!.Family!.Infants.Any((i) => i.HouseholdId == home && i.StaysWith == null) && grown.All((a) => !Commute.AtHome(a)))
                    {
                        alone[Math.Min(8, (int)w.Clock.Day)] += Life.Now(w) - was;
                        foreach (var a in grown) { var what = $"{(a.Life!.OffDay == w.Clock.Day ? "day off, " : "")}{a.Action?.Type} {a.Action?.Label ?? a.Action?.Next?.Label}"; off[what] = off.GetValueOrDefault(what) + 1; }
                    }
                    foreach (var ask in w.Life.Story!.Open) if (seenCards.Add($"{seed}{name}{ask.Id}")) cards.Add($"d{w.Clock.Day} {ask.Kind}");
                    foreach (var row in w.Life.Log) if (seen.Add(row) && row.Text.Contains("is staying with")) taken += $" day {w.Clock.Day}";
                    looked += Actions.TakeNotices(w).Count((n) => n.Contains(" looked in on "));
                }
                var gone = people.Where((id) => w.Agents.FirstOrDefault((a) => a.Id == id) is not { } a || a.HouseholdId != home).ToList();
                Console.WriteLine($"FAMILY {name}, seed {seed} {house}: alone {string.Join("/", alone.Skip(1).Take(7).Select((m) => $"{m:0}"))} min, neighbours looked in {looked}, taken away{(taken == "" ? " never" : taken)}; left by themselves: {(gone.Count == 0 ? "nobody" : string.Join(",", gone))}; cards: {string.Join(", ", cards)}; away at: {string.Join("; ", off.OrderByDescending((p) => p.Value).Take(5).Select((p) => $"{p.Value} {p.Key}"))}");
            }
        }
    }
}
