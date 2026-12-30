using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class PoliceMixedTests
{
    readonly ITestOutputHelper output;
    public PoliceMixedTests(ITestOutputHelper output) => this.output = output;

    // Opt-in, slow. Seed the initial feud and decision to plan. The jobs,
    // errands, witnesses, outcome and discovery then belong to the simulation.
    [Fact]
    public void MatchedInvestigations()
    {
        if (Environment.GetEnvironmentVariable("POLICE_MIXED") is not { } args) return;
        var config = args.Split(',').Select(int.Parse).ToArray();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int accepted = 0;
        for (int seed = config[0]; seed < config[0] + config[1] && accepted < config[2]; seed++)
        {
            var w = CrimePathTests.Bad("everyone", seed, "grudge-holder", (seed % 3) switch { 0 => "hot-headed", 1 => "jealous", _ => "loner" });
            var plan = CrimePathTests.Begin(w);
            CrimePathTests.Play(w, 22, () => plan.CaseId is { } id ? Crime.File(w, id) != null : plan.State == "over");
            if (plan.CaseId == null || Crime.File(w, plan.CaseId) == null)
            {
                output.WriteLine($"SKIP {seed} {plan.State} {plan.End} {plan.Way} {watch.Elapsed.TotalSeconds:F1}s");
                continue;
            }
            var file = Crime.File(w, plan.CaseId)!;
            if (file.Kind is not ("attempt" or "killing")) continue;
            accepted++;
            var saved = SaveFormat.SaveWorld(w);
            var careful = Work(SaveFormat.LoadWorld(saved), file.Id, true);
            var resident = Work(SaveFormat.LoadWorld(saved), file.Id, false);
            output.WriteLine($"FILE {seed} {file.Kind} {file.Place} {plan.Way} {file.At%1440:F0} {plan.Seen.Count} {careful} {resident} {watch.Elapsed.TotalSeconds:F1}s");
        }
        output.WriteLine($"SAMPLE {accepted}");
    }

    static string Work(World w, string id, bool careful)
    {
        var a = CrimeSample.P(w, "mira");
        CrimePathTests.MakePlayer(w, careful ? "mira" : "jonah");
        Careers.TakeOn(w, a, Careers.Police);
        while (Life.JobStep(w, a.Id) < 3 && Life.Promote(w, a, false)) { }
        foreach (var skill in new[] { "logic", "charisma" }) Skills.Practice(a, skill, 450);
        PoliceOrder? previous = null;
        int orders = 0, worked = 0, walked = 0, interrupted = 0, blocked = 0, moved = 0;
        var tasks = new System.Collections.Generic.Dictionary<string, int>();
        var next = Life.Now(w);
        double lastShift = -1;
        var stop = next + 7*1440;
        while (Life.Now(w) < stop)
        {
            var now = Life.Now(w);
            var file = Crime.File(w, id);
            if (file == null || file.State is not ("open" or "charged")) break;
            var minute = w.Clock.Minute;
            if (careful && lastShift != w.Clock.Day && minute is >= 460 and < 870 && Town.WorkDay(Careers.Police, w.Clock.Day))
            {
                lastShift = w.Clock.Day;
                Actions.AttendWork(w, a, Station.Id, "follow");
            }
            if (a.Action is { Type: "shift", WorkplaceId: Station.Id } shift)
            {
                worked++;
                if (shift.Waypoints != null) walked++;
                if (careful && now >= next && shift is { Waypoints: null, PoliceOrder: null })
                {
                    Choose(w, a, file);
                    next = now + 5;
                }
            }
            if (a.Action?.PoliceOrder is { } order && order != previous)
            {
                orders++;
                previous = order;
                var key = order.Task + "/" + order.Target + "/" + order.Topic;
                tasks.TryGetValue(key, out var count);
                tasks[key] = count + 1;
            }
            var before = a.Action;
            SimLoop.Simulate(w, 1);
            if (before is { Type: "shift", PoliceOrder: not null } && a.Action != before) interrupted++;
            if (a.Action?.Label == "The way is blocked") blocked++;
            if (a.Action?.Label == "They moved away") moved++;
        }
        var end = Crime.File(w, id);
        var result = end?.Hearing is { } h ? (h.Who == CrimePathTests.DOER ? "right" : "wrong") + (h.Guilty == true ? "-solved" : h.Guilty == false ? "-acquitted" : "-held") : "open";
        var repeated = tasks.OrderByDescending(p => p.Value).FirstOrDefault();
        var audit = PoliceLoss.Score(w, id, CrimePathTests.DOER);
        return $"{result}:{worked}:{walked}:{orders}:{end?.Clues.Count}|{audit}|{interrupted}|{blocked}|{moved}|{repeated.Key}={repeated.Value}".Replace(' ', '_');
    }

    static void Choose(World w, Agent a, CaseFile file)
    {
        bool Try(string task, string target = "", string topic = "saw") =>
            Investigation.Start(w, a, file.Id, task, target, topic) == null;
        if (file.Lead != a.Id && Try("answer")) return;
        foreach (var spot in Detecting.Spots(w, file.Id).OrderByDescending(s => s.Id.EndsWith("/way")))
            if (spot.Done < 1 && Try("search", spot.Id)) return;
        foreach (var lead in PoliceLeads.Places(w, file)) if (Try("search", lead.Spot.Id)) return;
        foreach (var c in file.Clues) if (c.NeedsLab && Try("lab", c.Id)) return;
        foreach (var who in file.Clues.Select(c => c.Points).OfType<string>().Concat(file.Statements.Where(s => s.Topic == "confess").Select(s => s.Who)))
            if (who != a.Id && who != file.Victim && !file.Suspects.Any(s => s.Who == who) && Try("name", who)) return;
        foreach (var s in file.Suspects.OrderByDescending(s => s.Weight.Total))
            if (s.Weight.Total >= Law.PROVED && Try("arrest", s.Who)) return;
        foreach (var b in w.Agents.Where(b => b != a && Grown.Is(b)).OrderByDescending(b => b.Id == file.Victim).ThenBy(b => double.Hypot(b.X-a.X,b.Z-a.Z)))
            foreach (var topic in new[] { "saw", "heard", "where" })
                if (!file.Statements.Any(s => s.Who == b.Id && s.Topic == topic) && Try("ask", b.Id, topic)) return;
        foreach (var s in file.Suspects.OrderByDescending(s => s.Weight.Total))
            if (s.Weight.MayArrest && Try("arrest", s.Who)) return;
    }
}
