using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;

namespace Hearth.People;

/// <summary>Build timings by stage, summed across threads: <c>using (Prof.Lap("hair")) { ... }</c>. Cleared per build.</summary>
public static class Prof
{
    public static readonly ConcurrentDictionary<string, double> Spent = new();

    /// <summary>Set to hear of every lap as it ends (what went before a stall).</summary>
    public static ConcurrentQueue<string>? Trace;

    public readonly struct Timer : IDisposable
    {
        readonly string _name; readonly long _start;
        public Timer(string name) { _name = name; _start = Stopwatch.GetTimestamp(); }
        public void Dispose() { double ms = Stopwatch.GetElapsedTime(_start).TotalMilliseconds; Spent.AddOrUpdate(_name, ms, (_, v) => v + ms); Trace?.Enqueue($"{_name} {ms:0}"); }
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
