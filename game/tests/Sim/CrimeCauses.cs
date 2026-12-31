using System;
using System.Collections.Generic;
using System.Linq;
using BuildLife = Hearth.Core.Sim.BuildLife;
using Occupy = Hearth.Core.Building.Occupy;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Why somebody becomes an enemy, or does not: <c>HEARTH_CAUSES="seed days"</c> plays a new game as it is, nothing staged and nobody
/// at the controls, and says which wrongs were done, how far each got with the one it was done to, and what ended it.
/// </summary>
[Collection("Walk field")]
public class CrimeCauses
{
    static void Out(string text) => Console.WriteLine("OUT " + text);

    sealed class Track
    {
        public string Kind = "", Id = "", Me = "", By = "", Text = "", Gone = "still";
        public double From, Force, Level, Heat, Until, Sore, Temper;
    }

    [Fact]
    public void ALane()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_CAUSES") is not { Length: > 0 } asked) return;
        var parts = asked.Split(' ').Select(double.Parse).ToArray();
        try
        {
            BuildLife.ResetPublished();
            var world = CrimeSample.NewGame(parts[0], null);
            Life.Ensure(world);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var from = Life.Now(world);
            var end = from + parts[1] * 1440;
            var next = from;
            var tracks = new Dictionary<string, Track>();
            var plans = new Dictionary<string, string>();
            var hurts = new SortedDictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var (sworn, feudDays, enemyDays, looks) = (new Dictionary<string, string>(), 0.0, 0.0, 0);
            double hottest = 0, mood = 0, needs = 0; var people = 0;
            while (Life.Now(world) < end)
            {
                SimLoop.Simulate(world, 1);
                if (Life.Now(world) < next) continue;
                next = Life.Now(world) + 180;
                looks++;
                foreach (var agent in world.Agents) { people++; mood += agent.Life?.Mood ?? 0; needs += (agent.Needs.Social + agent.Needs.Purpose + agent.Needs.Energy) / 3; }
                var state = world.Life!.Crime!;
                var now = Life.Now(world);
                feudDays += world.Life.Bonds.Count((bond) => bond.Feud == "rivals") / 8.0;
                enemyDays += world.Life.Bonds.Count((bond) => bond.Feud == "enemies") / 8.0;
                foreach (var bond in world.Life.Bonds) if (bond.Sworn != null && sworn.TryAdd($"{bond.A}/{bond.B}/{bond.Sworn:0}", $"day {now / 1440:0} over {bond.SwornOver}")) Out($"sworn {parts[0]} {bond.A}/{bond.B} day {now / 1440:0} over {bond.SwornOver}");
                foreach (var me in world.Agents.Where((agent) => agent.Life != null && Grown.Is(agent)))
                {
                    var eased = me.Memory.Where((memory) => memory.Heard == null && memory.About != null && now - (memory.Day * 1440 + memory.Minute) < 180).Sum((memory) => memory.Kind switch { "comforted" => 0.1, "confided" => 0.08, "good_talk" or "kind" when SocialModel.Feelings(world, me.Id, memory.About!).Friendship >= 55 => 0.012, _ => 0 });
                    if (parts.Length > 2 && eased > 0) Out($"ease {parts[0]} {now / 1440:0.00} {me.Id} {eased:0.000}");
                    foreach (var memory in me.Memory)
                        if (memory.Heard == null && memory.Id != null && (memory.Slant ?? 0) <= -0.3 && memory.About != null)
                        {
                            if (!hurts.TryGetValue(memory.Kind!, out var ids)) hurts[memory.Kind!] = ids = new();
                            if (ids.Add(memory.Id) && Crime.Find(world, memory.About) is { } by && Grown.Is(by))
                                if (parts.Length > 2) Out($"hurt {parts[0]} {now / 1440:0.00} {me.Id} {by.Id} {memory.Kind} {memory.Slant:0.00} fr {SocialModel.Feelings(world, me.Id, by.Id).Friendship:0} re {SocialModel.Feelings(world, me.Id, by.Id).Resentment:0} own {(SocialStories.OwnAct(memory) ? 1 : 0)} tf {Brooding.Temper(me, "feud"):0.00} tc {Brooding.Temper(me, "cheated"):0.00} ts {Brooding.Temper(me, "shamed"):0.00} tr {Brooding.Temper(me, "ruined"):0.00} kin {(me.HouseholdId == by.HouseholdId || SocialModel.IsKin(world, me.Id, by.Id) ? 1 : 0)} role {me.Role} | {string.Join(",", memory.Participants ?? new())} | {memory.Text}");
                        }
                    var wrongs = Wrongs.Of(world, me);
                    var seen = new HashSet<string>();
                    foreach (var wrong in wrongs)
                    {
                        var key = $"{me.Id}>{wrong.By}:{wrong.Kind}:{wrong.MemoryId}";
                        seen.Add(key);
                        if (!tracks.TryGetValue(key, out var track)) tracks[key] = track = new Track { Kind = wrong.Kind, Id = key, Me = me.Id, By = wrong.By, Text = wrong.Text, From = now, Temper = Brooding.Temper(me, wrong.Kind) };
                        (track.Until, track.Gone) = (now, "still");
                        track.Force = Math.Max(track.Force, wrong.Force);
                        track.Level = Math.Max(track.Level, Brooding.Level(world, me, wrong.By).Level);
                        track.Heat = Math.Max(track.Heat, Brooding.GrudgeOf(world, me.Id, wrong.By)?.Heat ?? 0);
                        track.Sore = Math.Max(track.Sore, SocialModel.Feelings(world, me.Id, wrong.By).Resentment);
                        hottest = Math.Max(hottest, track.Heat);
                    }
                    foreach (var track in tracks.Values)
                        if (track.Me == me.Id && track.Gone == "still" && !seen.Contains(track.Id))
                        {
                            var id = track.Id[(track.Id.LastIndexOf(':') + 1)..];
                            var memory = me.Memory.Find((row) => row.Id == id);
                            track.Gone = Crime.Find(world, track.By) == null ? "they are gone" : track.Kind == "feud" ? "no longer enemies" : memory == null ? "forgotten" : memory.Repaired == true ? "made good" : "faded";
                        }
                }
                foreach (var plan in state.Plans)
                {
                    var line = $"{plan.State} {plan.End}";
                    if (plans.TryGetValue(plan.Id, out var was) && was == line) continue;
                    plans[plan.Id] = line;
                    if (plan.State is "over" or "away" || was == null) Out($"plan {parts[0]} {plan.Id} day {now / 1440:0} {plan.Who}>{plan.Target} {plan.Kind} {line} | {plan.Because} doubt {plan.Doubt:0} mood {Crime.Find(world, plan.Who)?.Life?.Mood:0} heat {Brooding.GrudgeOf(world, plan.Who, plan.Target)?.Heat:0} notices {plan.Notices.Count} steps {plan.Steps.Count((step) => step.State == "done")} | {plan.Text}");
                }
            }
            foreach (var track in tracks.Values.Where((row) => row.Heat >= 20)) Out($"wrong {parts[0]} {track.Kind} level {track.Level:0} heat {track.Heat:0} force {track.Force:0.00} temper {track.Temper:0.00} sore {track.Sore:0} days {(track.Until - track.From) / 1440:0.0} {track.Gone.Replace(' ', '-')} | {track.Text}");
            Out($"lane {parts[0]} days {parts[1]} wrongs {tracks.Count} hottest {hottest:0} sworn {sworn.Count} plans {plans.Count} attempts {plans.Values.Count((line) => line.Contains("attempt"))} killings {plans.Values.Count((line) => line.Contains("killing"))} rival-days {feudDays:0} enemy-days {enemyDays:0} people {world.Agents.Count} died {Family.CountOf(world, "died")} mood {mood / people:0.0} needs {needs / people:0.0} jail {world.Life!.Crime!.Custody.Count} | hurts {string.Join(" ", hurts.Select((row) => $"{row.Key}:{row.Value.Count}"))} | cases {world.Life!.Crime!.Cases.Count((item) => Crime.IsDark(item.Kind))}");
        }
        finally { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }
    }
}
