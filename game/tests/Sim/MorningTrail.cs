using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;

namespace Hearth.Core.Tests.Sim;

/// <summary>What each did on the morning of a working day until they came to work, so a test that finds somebody late can say why.</summary>
internal sealed class MorningTrail
{
    readonly Dictionary<string, List<string>> _ways = new();
    /// <summary>Who came, by person and day, and how many minutes after opening.</summary>
    public readonly Dictionary<string, double> Came = new();
    public readonly HashSet<string> Rode = new();

    public void Look(World w)
    {
        foreach (var a in w.Agents)
        {
            if (Commute.Schedule(w, a) is not { } job || !Town.WorkDay(job.Site.CareerId, w.Clock.Day)) continue;
            if (w.Clock.Minute < job.Start - 150 || w.Clock.Minute >= job.End) continue;
            var key = $"{a.Id} day {w.Clock.Day}";
            if (Came.ContainsKey(key)) continue;
            var act = a.Channels?.Posture ?? a.Action;
            var rides = act?.Type == "ride";
            if (rides) Rode.Add(key);
            if (!_ways.TryGetValue(key, out var way)) _ways[key] = way = new();
            var now = $"{act?.Type}/{act?.Next?.Type} {act?.Verb ?? act?.Next?.Verb} {act?.Clip ?? act?.Next?.Clip} {act?.ObjectId ?? act?.Next?.ObjectId} {act?.Label} {act?.Stage}" +
                $"{(Channels.LiveTalk(a) != null ? " talks" : "")}{(rides && act!.Speed < .05 ? " stands" : "")}";
            if (way.Count == 0 || !way[^1].EndsWith(") " + now, StringComparison.Ordinal))
                way.Add($"{w.Clock.Minute - job.Start:0.0} ({a.X:0.0}, {a.Z:0.0}, {a.Story ?? 0}) {now}");
            if (Commute.AtWorkplace(a, job.Site)) Came[key] = w.Clock.Minute - job.Start;
        }
    }

    public string Of(string key) => $"{key} by {Came.GetValueOrDefault(key, double.NaN):0.0}:\n    {string.Join("\n    ", _ways.GetValueOrDefault(key, new()).TakeLast(40))}";
}
