using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Hearth.People;

/// <summary>Build timings by stage, summed across threads: <c>using (Prof.Lap("hair")) { ... }</c>. Cleared per build.</summary>
public static class Prof
{
    public static readonly ConcurrentDictionary<string, double> Spent = new();

    /// <summary>Set to hear of every lap as it ends (what went before a stall).</summary>
    public static ConcurrentQueue<string>? Trace;

    /// <summary>
    /// Set to add up each lap's processor time on its own thread, over every build: on a shared machine the wall clock says
    /// more about the neighbours. (A lap that hands work out counts only its own share; laps inside laps count twice.)
    /// </summary>
    public static ConcurrentDictionary<string, double>? Work;

    [DllImport("libc", EntryPoint = "clock_gettime")] static extern int ClockGetTime(int clock, long[] at);
    [ThreadStatic] static long[]? _at;
    static long ThreadTime() => OperatingSystem.IsLinux() && ClockGetTime(3, _at ??= new long[2]) == 0 ? _at[0] * 1_000_000_000 + _at[1] : 0;

    public static string WorkReport() => Work is null ? "" : string.Join(", ", Work.OrderByDescending(w => w.Value).Select(w => $"{w.Key} {w.Value:0}"));

    public readonly struct Timer : IDisposable
    {
        readonly string _name; readonly long _start, _cpu;
        public Timer(string name) { _name = name; _start = Stopwatch.GetTimestamp(); _cpu = Work is null ? 0 : ThreadTime(); }
        public void Dispose()
        {
            if (Work is { } work) { var spent = (ThreadTime() - _cpu) / 1e6; work.AddOrUpdate(_name, spent, (_, v) => v + spent); }
            double ms = Stopwatch.GetElapsedTime(_start).TotalMilliseconds; Spent.AddOrUpdate(_name, ms, (_, v) => v + ms); Trace?.Enqueue($"{_name} {ms:0}");
        }
    }

    public static Timer Lap(string name) => new(name);

    public static string Report()
    {
        var parts = new List<string>();
        foreach (var kv in Spent) parts.Add($"{kv.Key} {kv.Value:0}");
        parts.Sort();
        return string.Join(", ", parts);
    }
}
