using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The long measurement: <c>HEARTH_CRIME="seed days off|mine|everyone petty|plain"</c> plays one lane that far with nobody at
/// the controls and says what came of it. Without it, this does nothing.
/// </summary>
[Collection("Walk field")]
public class CrimeMeasure
{
    static void Out(string text) => Console.WriteLine("OUT " + text);

    [Fact]
    public void ALane()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_CRIME") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ');
        var (seed, days, dark) = (double.Parse(parts[0]), double.Parse(parts[1]), parts[2]);
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(seed);
            Life.Ensure(world);
            Crime.SetDark(world, dark);
            if (parts.Length > 3 && parts[3] == "petty") Crime.SetPetty(world, true);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var from = Life.Now(world);
            var end = from + days * 1440;
            var tag = $"{seed}/{dark}";
            var said = new HashSet<string>();
            double hunger = 0, energy = 0, social = 0, fun = 0, hygiene = 0, low = 0, looks = 0, hottest = 0, sworn = 0, busy = 0;
            var saves = 0.0;
            var watch = Stopwatch.StartNew();
            var worst = 0.0;
            var next = Life.Now(world);
            var known = new Dictionary<string, string>();
            var wrongs = new SortedDictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var levels2 = new Dictionary<string, (double Level, string What)>();
            var kinds = new SortedDictionary<string, HashSet<string>>(StringComparer.Ordinal);
            while (Life.Now(world) < end)
            {
                var before = watch.Elapsed.TotalMilliseconds;
                SimLoop.Simulate(world, 0.05);
                var took = watch.Elapsed.TotalMilliseconds - before;
                worst = Math.Max(worst, took);
                if (Life.Now(world) < next) continue;
                next = Life.Now(world) + 30;
                var state = world.Life!.Crime!;
                foreach (var agent in world.Agents)
                {
                    var levels = Needs.MotiveLevelsOf(agent);
                    (hunger, energy, social, fun, hygiene) = (hunger + levels.Hunger, energy + levels.Energy, social + agent.Needs.Social, fun + levels.Fun, hygiene + levels.Hygiene);
                    if (levels.Hunger < 10 || levels.Energy < 6) low++;
                    looks++;
                }
                if (Math.Floor(world.Clock.Minute / 30) % 12 == 0)
                    foreach (var me in world.Agents.Where(Grown.Is))
                    {
                        foreach (var memory in me.Memory)
                            if (memory.Heard == null && memory.Id != null && memory.Kind is "jealous" or "insult" or "betrayed_secret" or "caught_lie" or "missed_meeting" or "argument" or "breakup" or "lost_job" or "offended" or "saw_couple" or "rift")
                            {
                                if (!kinds.TryGetValue(memory.Kind!, out var ids)) kinds[memory.Kind!] = ids = new();
                                ids.Add(memory.Id!);
                            }
                        foreach (var wrong in Wrongs.Of(world, me))
                        {
                            if (!wrongs.TryGetValue(wrong.Kind, out var who)) wrongs[wrong.Kind] = who = new();
                            who.Add(me.Id + ">" + wrong.By + wrong.MemoryId);
                            var level = Brooding.Level(world, me, wrong.By).Level;
                            if (level > levels2.GetValueOrDefault(me.Id).Level) levels2[me.Id] = (level, $"{wrong.Kind} temper {Brooding.Temper(me, wrong.Kind):0.00} {string.Join("+", me.Life!.Traits!)}");
                        }
                    }
                foreach (var row in state.Grudges) hottest = Math.Max(hottest, row.Heat);
                sworn += world.Life.Bonds.Count((bond) => bond.Sworn != null);
                if (state.Plans.Exists((plan) => plan.State != "over")) busy++;
                foreach (var plan in state.Plans)
                {
                    var line = $"{plan.State} {plan.End} {string.Join("", plan.Steps.Select((step) => step.State == "done" ? "x" : "."))}";
                    if (known.TryGetValue(plan.Id, out var was) && was == line) continue;
                    known[plan.Id] = line;
                    Out($"{tag} day {world.Clock.Day:0} plan {plan.Id} {plan.Who}>{plan.Target} ({plan.Kind}) {line} way {plan.Way} doubt {plan.Doubt:0} seen {plan.Notices.Count} later {plan.Postponed} tries {plan.Tries} errand {plan.Errand?.For}");
                }
                foreach (var item in state.Cases)
                {
                    var line = $"{item.State} {item.Hearing?.Who} {item.Hearing?.Guilty} right {item.Hearing?.Who == item.Doer} found {item.Found != null} clues {state.Clues.Count((clue) => clue.CaseId == item.Id)}";
                    if (known.TryGetValue(item.Id, out var was) && was == line) continue;
                    known[item.Id] = line;
                    if (Crime.IsDark(item.Kind)) Out($"{tag} day {world.Clock.Day:0} case {item.Id} {item.Kind} {line}");
                }
            }
            Out($"{tag} WRONGS {string.Join(" ", wrongs.Select((row) => $"{row.Key}:{row.Value.Count}"))} | MEMORIES {string.Join(" ", kinds.Select((row) => $"{row.Key}:{row.Value.Count}"))}");
            foreach (var (who, top) in levels2.OrderByDescending((row) => row.Value.Level).Take(5)) Out($"{tag} LEVEL {who} {top.Level:0} {top.What}");
            var text = SaveFormat.SaveWorld(world, "x");
            saves = text.Length;
            var end2 = world.Life!.Crime!;
            Out($"{tag} END lane {world.Agents.Count} grown {world.Agents.Count(Grown.Is)} died {Family.CountOf(world, "died")} born {Family.CountOf(world, "born")} came {Family.CountOf(world, "came")}"
                + $" | needs h{hunger / looks:0.0} e{energy / looks:0.0} s{social / looks:0.0} f{fun / looks:0.0} y{hygiene / looks:0.0} urgent {100 * low / looks:0.00}%"
                + $" | friends {world.Life.Bonds.Count((bond) => bond.Stage is "friend" or "good_friend" or "close_friend")} feuds {world.Life.Bonds.Count((bond) => bond.Feud != "")} jobs {world.Agents.Count((agent) => Life.JobStep(world, agent.Id) >= 0)}"
                + $" | hottest {hottest:0} sworn {sworn / 48:0.0} days with a plan {busy / 48:0.0} | save {saves / 1000:0}k | {watch.Elapsed.TotalSeconds:0}s worst step {worst:0.0}ms");
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
