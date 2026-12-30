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
        if (Environment.GetEnvironmentVariable("POLICE_VARIED") is { } lanes)
        {
            foreach (var seed in lanes.Split(',').Select(int.Parse))
            {
                var real = NaturalCases.Natural(seed, 1).FirstOrDefault();
                if (real == null) { output.WriteLine($"EMPTY {seed}"); continue; }
                var w = SaveFormat.LoadWorld(real.Save);
                var f = Crime.File(w, real.CaseId)!;
                var officer = w.Agents.Where(b => Grown.Is(b) && b.Id != real.Doer && b.Id != f.Victim &&
                    Crime.MayLead(w, f.Id, b.Id) == null && !Disposition.Has(b, "loner"))
                    .OrderBy(b => Life.Hash(w, b.Id, "officer")).FirstOrDefault();
                if (officer == null) { output.WriteLine($"UNSTAFFED {seed} {f.Kind}"); continue; }
                string Play(bool careful, bool hasty = false) =>
                    Work(SaveFormat.LoadWorld(real.Save), f.Id, careful, hasty, investigator: officer.Id, doer: real.Doer);
                output.WriteLine($"LANE {seed} {real.Best} {real.Innocent} {officer.Id} {real.Care:F2}");
                output.WriteLine($"FILE {seed} {f.Kind} {f.Place} {real.Way} {f.At%1440:F0} - {Play(true)} {Play(false)} {Play(false, true)} -");
            }
            return;
        }
        if (Environment.GetEnvironmentVariable("POLICE_PROOF") is { } seeds)
        {
            foreach (var seed in seeds.Split(',').Select(int.Parse))
            {
                var w = Lane(seed);
                var plan = CrimePathTests.Begin(w);
                CrimePathTests.Play(w, 22, () => plan.CaseId is { } id ? Crime.File(w, id) != null : plan.State == "over");
                var file = Assert.IsType<CaseFile>(Crime.File(w, plan.CaseId!));
                var proof = new PoliceProof();
                var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
                proof.Measure(copy, file.Id);
                var result = Work(copy, file.Id, true, proof: proof);
                output.WriteLine($"ACCOUNT {seed} {proof.Accounts}");
                output.WriteLine($"PROOF {seed} {file.Kind} {file.Place} {plan.Way} {file.At%1440:F0} {plan.Seen.Count} {proof} {result}");
            }
            return;
        }
        if (Environment.GetEnvironmentVariable("POLICE_MIXED") is not { } args) return;
        var config = args.Split(',').Select(int.Parse).ToArray();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int accepted = 0;
        for (int seed = config[0]; seed < config[0] + config[1] && accepted < config[2]; seed++)
        {
            var w = Lane(seed);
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
            var hasty = Work(SaveFormat.LoadWorld(saved), file.Id, false, true);
            output.WriteLine($"FILE {seed} {file.Kind} {file.Place} {plan.Way} {file.At%1440:F0} {plan.Seen.Count} {careful} {resident} {hasty} {watch.Elapsed.TotalSeconds:F1}s");
        }
        output.WriteLine($"SAMPLE {accepted}");
    }

    static World Lane(int seed) => CrimePathTests.Bad("everyone", seed, "grudge-holder", (seed % 3) switch { 0 => "hot-headed", 1 => "jealous", _ => "loner" });

    static string Work(World w, string id, bool careful, bool hasty = false, PoliceProof? proof = null,
        string? investigator = null, string doer = CrimePathTests.DOER)
    {
        var a = CrimeSample.P(w, investigator ?? "mira");
        if (investigator != null)
        {
            w.Town!.Costs = true;
            PoliceDay.Register(w);
            foreach (var person in w.Agents)
                person.Role = person == a && (careful || hasty) ? "player" : "resident";
        }
        else CrimePathTests.MakePlayer(w, careful || hasty ? "mira" : "jonah");
        Careers.TakeOn(w, a, Careers.Police);
        while (Life.JobStep(w, a.Id) < 3 && Life.Promote(w, a, false)) { }
        foreach (var skill in new[] { "logic", "charisma" }) Skills.Practice(a, skill, 450);
        PoliceOrder? previous = null;
        int orders = 0, worked = 0, walked = 0, interrupted = 0, blocked = 0, moved = 0;
        var tasks = new System.Collections.Generic.Dictionary<string, int>();
        var next = Life.Now(w);
        double lastShift = -1;
        var charged = new System.Collections.Generic.HashSet<string>();
        var stop = next + 7*1440;
        while (Life.Now(w) < stop)
        {
            var now = Life.Now(w);
            var file = Crime.File(w, id);
            if (file?.Hearing is { } hearing) charged.Add(hearing.Who);
            if (file == null || file.State is not ("open" or "charged")) break;
            var minute = w.Clock.Minute;
            if ((careful || hasty) && lastShift != w.Clock.Day && minute is >= 460 and < 870 && Town.WorkDay(Careers.Police, w.Clock.Day))
            {
                lastShift = w.Clock.Day;
                Actions.AttendWork(w, a, Station.Id, "follow");
            }
            if (a.Action is { Type: "shift", WorkplaceId: Station.Id } shift)
            {
                worked++;
                if (shift.Waypoints != null) walked++;
                if ((careful || hasty) && now >= next && shift is { Waypoints: null, PoliceOrder: null })
                {
                    if (hasty) Hurry(w, a, file);
                    else PoliceRound.Next(w, a, file, true);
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
            proof?.Measure(w, id);
            if (before is { Type: "shift", PoliceOrder: not null } && a.Action != before) interrupted++;
            if (previous != null && a.Action?.PoliceOrder == null && a.Action?.Label == "The way is blocked") { blocked++; previous = null; }
            if (previous is { Misses: > 0, Phone: false } && a.Action?.PoliceOrder == null) { moved++; previous = null; }
        }
        var end = Crime.File(w, id);
        var result = end?.Hearing is { } h ? (h.Who == doer ? "right" : "wrong") + (h.Guilty == true ? "-solved" : h.Guilty == false ? "-acquitted" : "-held") : "open";
        var repeated = tasks.OrderByDescending(p => p.Value).FirstOrDefault();
        var audit = PoliceLoss.Score(w, id, doer);
        return $"{result}:{worked}:{walked}:{orders}:{end?.Clues.Count}|{audit}|{interrupted}|{blocked}|{moved}|{repeated.Key}={repeated.Value}|{charged.Count(c => c != doer)}".Replace(' ', '_');
    }

    [Fact]
    public void AConfessionAloneGivesTheHastyOfficerAName()
    {
        var w = CrimeSample.Lane();
        CrimePathTests.MakePlayer(w, "mira");
        var officer = CrimeSample.P(w, "mira");
        Careers.TakeOn(w, officer, Careers.Police);
        for (int i = 0; i < 3; i++) Careers.StepUp(w, officer);
        w.Clock.Minute = 500;
        Shift.BeginShift(officer, Station.Id, w);
        var id = CrimeSample.Stage(w).Id;
        Assert.True(Crime.Lead(w, id, officer.Id));
        Assert.True(Aftermath.Confess(w, id, CrimeSample.P(w, CrimeSample.DOER)));
        var file = Crime.File(w, id)!;
        Assert.DoesNotContain(file.Clues, c => c.Points == CrimeSample.DOER);
        Hurry(w, officer, file);
        Assert.Equal("name", officer.Action!.PoliceOrder?.Task);
        Investigation.Advance(w, officer, officer.Action, 5);
        Hurry(w, officer, Crime.File(w, id)!);
        Assert.Equal("arrest", officer.Action.PoliceOrder?.Task);
        Assert.Equal(CrimeSample.DOER, officer.Action.PoliceOrder?.Target);
    }

    // Same skill and shift. Follow the first plausible account, press for quick
    // answers, and take the first lawful charge without checking the alibi.
    static void Hurry(World w, Agent a, CaseFile f)
    {
        bool Try(string task, string target = "", string topic = "saw") =>
            Investigation.Start(w, a, f.Id, task, target, topic, task == "ask" ? "firm" : "calm") == null;
        if (f.State != "open") return;
        if (f.Lead != a.Id && Try("take")) return;
        foreach (var who in f.Clues.Select(c => c.Points).OfType<string>()
                     .Concat(f.Statements.Where(s => s.Topic == "confess").Select(s => s.Who)).Distinct())
            if (who != a.Id && who != f.Victim && !f.Suspects.Any(s => s.Who == who) && Try("name", who)) return;
        foreach (var row in f.Suspects)
            if (row.State == "named" && row.Weight.MayArrest && !row.Weight.Vouched &&
                !(f.Hearing is { Guilty: false } h && h.Who == row.Who && h.Proof >= row.Weight.Total) &&
                Try("arrest", row.Who)) return;
        foreach (var person in PoliceRound.Contacts(w, a, f).Take(5))
            foreach (var topic in new[] { "saw", "heard" })
                if (!f.Statements.Any(s => s.Who == person.Who && s.Topic == topic) && Try("ask", person.Who, topic)) return;
        foreach (var spot in Detecting.Spots(w, f.Id).Take(4))
            if (spot.Done < 1 && Try("search", spot.Id)) return;
        foreach (var sample in f.Clues)
            if (sample.NeedsLab && Try("lab", sample.Id)) return;
    }
}
