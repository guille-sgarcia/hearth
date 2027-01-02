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

    /// <summary>
    /// <c>HEARTH_CRIME_STRESS="seed days"</c>: somebody on the lane is always at boiling point, so that all of it happens again and
    /// again among real lives. The hard lines are looked at every half hour, and the lane is saved and read back each day.
    /// </summary>
    [Fact]
    public void ALaneAtBoilingPoint()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_CRIME_STRESS") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ').Select(double.Parse).ToArray();
        var (seed, days) = (parts[0], parts[1]);
        var ends = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var faults = new HashSet<string>();
        var found = new List<double>();
        var clues = new List<string>();
        var counted = new HashSet<string>();
        try
        {
            BuildLife.ResetPublished();
            var world = Worlds.CreateLane(seed);
            Life.Ensure(world);
            // (A third number, 0: the same without any of it, to tell what was there before.)
            var control = parts.Length > 2 && parts[2] == 0;
            var (watch, ticks, people) = (new Stopwatch(), new List<double>(), 0.0);
            Crime.SetDark(world, control ? "off" : "everyone");
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var end = Life.Now(world) + days * 1440;
            var (next, day) = (0.0, world.Clock.Day);
            while (Life.Now(world) < end)
            {
                watch.Restart();
                SimLoop.Simulate(world, Time.SUBSTEP);
                ticks.Add(watch.Elapsed.TotalMilliseconds);
                people += world.Agents.Count;
                if (Life.Now(world) < next) continue;
                next = Life.Now(world) + 30;
                var state = world.Life!.Crime!;
                var now = Life.Now(world);
                state.Calm = 0;
                if (!control && !Plots.Active(state) && state.Bodies.Count == 0 && world.Clock.Minute is >= 600 and < 640)
                {
                    var grown = world.Agents.Where((agent) => Grown.Is(agent) && agent.Role != "player" && !Law.Kept(world, agent.Id)).OrderBy((agent) => Life.Hash(world, agent.Id, "boil", world.Clock.Day)).ToList();
                    var target = grown.Skip(1).Concat(world.Agents.Where((agent) => agent.Role == "player" && Grown.Is(agent))).FirstOrDefault((agent) => !Plots.OnlyCarer(world, agent));
                    if (grown.Count > 2 && target != null)
                    {
                        grown[0].Life!.Traits = new() { "hot-headed", "grudge-holder" };
                        if (Life.Hash(world, "played", "boil", world.Clock.Day) < 0.2 && world.Agents.Find((agent) => agent.Role == "player") is { } me && Grown.Is(me) && !Plots.OnlyCarer(world, me)) target = me;
                        CrimeMotiveTests.Feud(world, grown[0].Id, target.Id, 20);
                        state.Grudges.RemoveAll((row) => row.Who == grown[0].Id && row.Target == target.Id);
                        state.Grudges.Add(new Grudge { Who = grown[0].Id, Target = target.Id, Kind = "feud", Text = "boiling", Heat = 95, Since = now, Eased = now });
                        Plots.Begin(world, grown[0], target);
                    }
                }
                foreach (var plan in state.Plans.Where((plan) => plan.State != "over"))
                {
                    plan.Doubt = Math.Min(plan.Doubt, 30);
                    if (Brooding.GrudgeOf(world, plan.Who, plan.Target) is { } hot) hot.Heat = 95;
                }
                foreach (var plan in state.Plans.Where((plan) => plan.State == "over" && counted.Add(plan.Id)))
                {
                    ends[plan.End ?? "?"] = ends.GetValueOrDefault(plan.End ?? "?") + 1;
                    if (plan.CaseId is { } id) clues.Add(string.Join("", state.Clues.Where((clue) => clue.CaseId == id && clue.Points == plan.Who).GroupBy((clue) => clue.Shows).OrderBy((group) => group.Key).Select((group) => group.Key[..2] + group.Count())));
                }
                bool Young(string? id) => Crime.Find(world, id) is { } agent && !Grown.Is(agent);
                foreach (var item in state.Cases)
                {
                    if (Young(item.Doer) || Young(item.Victim) || Young(item.FoundBy)) faults.Add($"a child in case {item.Id}");
                    if (item.Kind == "killing" && item.Found is double at && counted.Add("found" + item.Id)) found.Add(at - item.At);
                    if (item.FoundBy != null && item.FoundBy == item.Doer) faults.Add("found by the doer");
                }
                foreach (var clue in state.Clues) if (Young(clue.Holder) || Young(clue.Points)) faults.Add($"a child in clue {clue.Text}");
                foreach (var plan in state.Plans.Where((plan) => plan.State != "over")) if (Young(plan.Who) || Young(plan.Target)) faults.Add("a child in a plan");
                foreach (var body in state.Bodies) if (now - body.At > 15 * 60) faults.Add("nobody found them");
                foreach (var home in world.Households)
                    if (home.MemberIds.Count > 0 && Family.GrownAt(world, home.Id).Count == 0 && (world.Agents.Exists((agent) => agent.HouseholdId == home.Id && !Grown.Is(agent)) || Family.InfantsAt(world, home.Id).Any())) faults.Add($"children alone at {home.Id}");
                if (!world.Agents.Exists((agent) => agent.Role == "player")) faults.Add("nobody is played");
                if (world.Clock.Day == day) continue;
                day = world.Clock.Day;
                var text = SaveFormat.SaveWorld(world, "x");
                var back = SaveFormat.LoadWorld(text);
                if (Soak.Difference(text, SaveFormat.SaveWorld(back, "x")) is { } parted) faults.Add($"day {day}: {parted}");
                if (control && Environment.GetEnvironmentVariable("HEARTH_PARTED") == "1" && System.Text.RegularExpressions.Regex.Match(Soak.Difference(text, SaveFormat.SaveWorld(back, "x")) ?? "", @"feelings\[(\d+)\]") is { Success: true } lost)
                {
                    var n = int.Parse(lost.Groups[1].Value);
                    string List(World one) => string.Join("; ", (one.Society.Feelings[n].Contributions ?? new()).Select((change) => $"{change.Chain[0].Id} {change.Chain[0].Kind} size {change.Size:0.########}"));
                    Out($"parted day {day} feelings {n} {world.Society.Feelings[n].From}>{world.Society.Feelings[n].To} BEFORE {List(world)} AFTER {List(back)}");
                }
                // (Go on from the copy now and then, as somebody who comes back does.)
                if (day % 5 == 0) { back.Clock.TimeScale = world.Clock.TimeScale; world = back; }
            }
            ticks = ticks.Skip(ticks.Count / 20).ToList();
            Out($"busy {seed} {(control ? "off" : "full")} us per tick {ticks.Average() * 1000:0.0} people {people / Math.Max(1, ticks.Count) / 20 * 19:0.0} worst {ticks.Max():0.0} ms over30 {ticks.Count((t) => t > 30)} of {ticks.Count}");
            Out($"stress {seed}: {string.Join(" ", ends.Select((row) => $"{row.Key}:{row.Value}"))} | found after {string.Join(" ", found.Select((minutes) => $"{minutes:0}"))} min | against them {string.Join(" ", clues)} | lane {world.Agents.Count} | faults {faults.Count} {string.Join("; ", faults.Take(6))}");
            Assert.Empty(faults);
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
