using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>The long counts of the third look, for a runner of their own: each ends by failing with its figures, as that is what a run's log shows. <see cref="NOW"/> says which; empty: none.</summary>
[Collection("Timing")]
public class ReviewCounts
{
    const string NOW = "trace";

    static string Of(Action run)
    {
        var (was, text) = (Console.Out, new StringWriter());
        Console.SetOut(text);
        try { run(); }
        catch (Exception wrong) { text.WriteLine($"THROWN {wrong.GetType().Name} {wrong.Message}"); }
        finally { Console.SetOut(was); }
        return text.ToString();
    }

    [Fact]
    public void Lanes()
    {
        if (!NOW.StartsWith("lanes:", StringComparison.Ordinal)) return;
        var folder = Directory.CreateTempSubdirectory("lives").FullName;
        Environment.SetEnvironmentVariable("HEARTH_LIVES", $"60:{NOW[6..]}:fresh");
        Environment.SetEnvironmentVariable("HEARTH_OUT", folder);
        var said = Of(() => new LongLives().Run());
        Environment.SetEnvironmentVariable("HEARTH_LIVES", null);
        var (shifts, late, absent, causes, lines) = (0, 0, 0, new SortedDictionary<string, List<int>>(), new List<string>());
        foreach (var file in Directory.GetFiles(folder).OrderBy((f) => f.Length).ThenBy((f) => f))
        {
            var text = File.ReadAllText(file);
            if (Regex.Matches(text, @"WORK shifts come to (\d+), later than a minute (\d+) \(mean \d+, most \d+\), absent (\d+)").LastOrDefault() is { } work) { shifts += int.Parse(work.Groups[1].Value); late += int.Parse(work.Groups[2].Value); absent += int.Parse(work.Groups[3].Value); }
            foreach (Match m in Regex.Matches(text, @"LATE (\S+) (\S+) .*?by (\d+) min at the (\S+); at opening: (.*?) at ")) { if (!causes.TryGetValue(m.Groups[5].Value, out var l)) causes[m.Groups[5].Value] = l = new(); l.Add(int.Parse(m.Groups[3].Value)); if (m.Groups[5].Value.Contains("Sleep")) lines.Add(m.Value); }
            lines.AddRange(Regex.Matches(text, "(FAULT|ABSENT).*").Select((m) => Path.GetFileName(file) + " " + m.Value));
            lines.Add(Path.GetFileName(file) + " " + Regex.Match(text, "DAY 60.*").Value + " " + (Regex.Matches(text, "CARE.*").LastOrDefault()?.Value ?? ""));
        }
        Assert.Fail($"REPORT lanes {NOW}: shifts {shifts}, late {late}, absent {absent}; {string.Join("; ", causes.OrderByDescending((p) => p.Value.Count).Select((p) => $"{p.Key} {p.Value.Count} (mean {p.Value.Average():0}, most {p.Value.Max()})"))}\n{string.Join("\n", lines)}\n{said}");
    }

    [Fact]
    public void Trace()
    {
        if (NOW != "trace") return;
        var said = new List<string>();
        foreach (var (lane, who, day) in new[] { (2, "aisha", 32), (2, "aisha", 56), (4, "idris", 58) })
        {
            var folder = Directory.CreateTempSubdirectory("trace").FullName;
            Environment.SetEnvironmentVariable("HEARTH_LIVES", $"{day + 1}:{lane}-{lane}:fresh");
            Environment.SetEnvironmentVariable("HEARTH_TRACE", $"{who}:{day}");
            Environment.SetEnvironmentVariable("HEARTH_OUT", folder);
            Of(() => new LongLives().Run());
            said.AddRange(Directory.GetFiles(folder).SelectMany(File.ReadAllLines).Where((l) => l.StartsWith("TRACE")).Select((l) => $"T{day} {l}"));
        }
        foreach (var name in new[] { "HEARTH_LIVES", "HEARTH_TRACE", "HEARTH_OUT" }) Environment.SetEnvironmentVariable(name, null);
        Assert.Fail("REPORT trace\n" + string.Join("\n", said));
    }

    [Fact]
    public void Saves()
    {
        if (NOW != "saves") return;
        var all = new List<string>();
        var held = new Lines(all);
        foreach (var answer in new[] { "me", "other", "kin", "paid", "none" })
        {
            try { new ReviewKeeps(held).TheChildcareArrangementGoesOnOverASaveAndNobodyIsAlone(answer); }
            catch (Exception wrong) { all.Add($"THROWN {answer} {wrong.Message}"); }
        }
        try { new ReviewKeeps(held).WhatIsKeptForAfterAnOrderOutlivesASave(); } catch (Exception wrong) { all.Add($"THROWN kept {wrong.Message}"); }
        Assert.Fail("REPORT saves\n" + string.Join("\n", all.SelectMany((l) => l.Split('\n')).Where((l) => Regex.IsMatch(l, "^ *(SUM|PART|KEPT|THROWN)"))));
    }

    [Fact]
    public void FamiliesAndOrders()
    {
        if (NOW != "families") return;
        Environment.SetEnvironmentVariable("HEARTH_FAMILIES", "1-10");
        Environment.SetEnvironmentVariable("HEARTH_DAYS", "12");
        var families = Of(() => new ReviewFamilies().Run());
        Environment.SetEnvironmentVariable("HEARTH_FAMILIES", null);
        Environment.SetEnvironmentVariable("HEARTH_ORDERS", "3:1-12");
        Environment.SetEnvironmentVariable("HEARTH_TAB", "home,lane");
        var orders = Of(() => new OrdersToTheEnd().Run());
        Environment.SetEnvironmentVariable("HEARTH_ORDERS", null);
        Assert.Fail("REPORT families and orders\n" + string.Join("\n", (families + orders).Split('\n').Where((l) => l.StartsWith("FAMILY") || l.StartsWith("ORDERS") || l.StartsWith("LOST") && l.Contains("never begun") || l.StartsWith("THROWN")).Select((l) => Regex.Replace(l, "away at:.*", ""))));
    }

    sealed class Lines(List<string> all) : Xunit.Abstractions.ITestOutputHelper
    {
        public void WriteLine(string message) => all.Add(message);
        public void WriteLine(string format, params object[] args) => all.Add(string.Format(format, args));
    }
}
