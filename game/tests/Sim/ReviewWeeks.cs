using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Js;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>Review tool: HEARTH_WEEKS=days:seed into HEARTH_OUT. The first weeks of three households, written down as the player reads them, once answering and once letting every card lapse.</summary>
[Collection("Walk field")]
public class ReviewWeeks
{
    static HouseholdPlan Plan(string which) => which switch
    {
        "one" => HouseholdPlan.Fresh(11).Edit(0, (p) => p with { Years = 34, Career = "bakery" }),
        "couple" => HouseholdPlan.Fresh(12).Edit(0, (p) => p with { Years = 29, Career = "ferry" }).Add(3, 31).Edit(1, (p) => p with { Career = "clinic" }).Relate(0, 1, "partners"),
        _ => HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38).Edit(1, (p) => p with { Career = "harbor-clerk" }).Add(4, 9).Add(5, 1).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent").Relate(0, 3, "parent").Relate(1, 3, "parent"),
    };

    [Fact]
    public void Write()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_WEEKS") is not { Length: > 0 } asked) return;
        var parts = asked.Split(':');
        var (days, seed, folder) = (int.Parse(parts[0]), double.Parse(parts[1]), Environment.GetEnvironmentVariable("HEARTH_OUT")!);
        foreach (var which in new[] { "one", "couple", "family" })
            foreach (var answers in new[] { true, false })
            {
                var plan = Plan(which);
                if (plan.Problem() is { } wrong) throw new Exception($"{which}: {wrong}");
                var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.37);
                using var file = new StreamWriter(Path.Combine(folder, $"{which}-{(answers ? "answers" : "ignores")}-{seed}.txt"));
                var random = new Random((int)seed);
                w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
                string At() => $"d{w.Clock.Day:00} {Hearth.Core.Sim.Time.FormatClock(w.Clock.Minute)}";
                file.WriteLine($"# {which}: {string.Join(", ", w.Agents.Where((a) => LifeGoals.Played(w, a)).Select((a) => $"{a.Name} {Aging.YearsOf(a):0} {Careers.JobOf(w, a.Id)}"))}; infants {string.Join(",", w.Life!.Family!.Infants.Select((i) => $"{i.Name}@{i.HouseholdId}"))}");
                file.WriteLine($"# lane: {string.Join("; ", w.Households.Select((h) => $"{h.HomeChunkId}: {string.Join(", ", h.MemberIds.Select((id) => { var a = w.Agents.First((x) => x.Id == id); return $"{a.Name} {Aging.YearsOf(a):0}"; }))}"))}");
                var (asks, works, logged) = (new HashSet<string>(), new HashSet<string>(), new HashSet<LifeEvent>());
                var past = new Dictionary<string, string>();
                var saved = 0;
                var until = Life.Now(w) + days * 1440;
                Actions.TakeNotices(w);
                while (Life.Now(w) < until)
                {
                    SimLoop.Simulate(w, 0.5);
                    var ours = w.Agents.Where((a) => LifeGoals.Played(w, a)).Select((a) => a.Id).ToHashSet();
                    foreach (var note in Actions.TakeNotices(w)) file.WriteLine($"{At()} NOTICE {note}");
                    foreach (var row in w.Life!.Log.ToList()) if (logged.Add(row)) file.WriteLine($"{At()} {(row.About.Any(ours.Contains) ? "ours" : "lane")}  {row.Text}");
                    if (w.Life.Family!.Ask is { } child && asks.Add("child" + child.GetHashCode())) file.WriteLine($"{At()} FAMILY ASK {JsJson.Stringify(child)}");
                    if (WorkMoments.Waiting(w) is { } work && works.Add(work.Who + work.Id + w.Clock.Day))
                    {
                        file.WriteLine($"{At()} WORK [{work.Place}] {work.Name}: {work.Text}\n      1 {work.First.Label} ({work.First.Hint})\n      2 {work.Second.Label} ({work.Second.Hint})\n      {work.By}");
                        if (answers) { var first = random.Next(2) == 0; file.WriteLine($"      > {(first ? 1 : 2)}: {WorkMoments.Take(w, w.Agents.First((a) => a.Id == work.Who), first).Line}"); }
                    }
                    if (Director.Waiting(w) is { } card && asks.Add(card.Id + card.Title))
                    {
                        file.WriteLine($"{At()} CARD [{card.Kind}] {card.Title} — for {card.Me}, about {card.Other}\n      because: {card.Cause}\n      {card.Text}");
                        foreach (var choice in card.Choices) file.WriteLine($"      - {choice.Label} ({choice.Hint})");
                        file.WriteLine($"      {card.By}");
                        if (saved++ < 4 && answers) File.WriteAllText(Path.Combine(folder, $"save-{which}-{seed}-{saved}-{card.Kind}.json"), SaveFormat.SaveWorld(w, "2026-12-31T10:00:00.000Z"));
                        if (answers) { var choice = card.Choices[random.Next(card.Choices.Count)]; file.WriteLine($"      > {choice.Label}: {Director.Answer(w, card.Id, choice.Id).Line}"); }
                    }
                    foreach (var row in w.Life.Story!.Past)
                    {
                        var says = $"{row.Line} | {row.Came} | {row.Done}";
                        if (past.GetValueOrDefault(row.Id) == says) continue;
                        past[row.Id] = says;
                        file.WriteLine($"{At()} STORY {(ours.Contains(row.Me) ? "ours" : "lane")} {row.Kind}/{row.Answer} {row.Me}>{row.Other}: {says}");
                    }
                }
                file.WriteLine($"# end: marks {w.Economy.Households.First((h) => w.Agents.Any((a) => a.HouseholdId == h.Id && a.Role == "player")).Marks}, {string.Join(", ", w.Agents.Where((a) => LifeGoals.Played(w, a)).Select((a) => $"{a.Name} mood {a.Life?.Mood}"))}");
            }
    }
}
