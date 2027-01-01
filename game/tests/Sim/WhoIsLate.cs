using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// For one push: who comes late to work, with the furniture of the workplaces and without it. It changes nothing
/// and fails on purpose, as only then its words are kept. Goes again with the next push.
/// </summary>
[Collection("Walk field")]
public class WhoIsLate
{
    readonly ITestOutputHelper output;

    public WhoIsLate(ITestOutputHelper output) => this.output = output;

    static readonly HashSet<string> Mine = new() { "bakery", "clinic", "reading-room", "ellison-stall" };

    /// <summary>Runs with the yard and room pieces of the four sites put out of the world, then puts them back.</summary>
    static void Bare(Func<string, WorkTool, bool> goes, System.Action run)
    {
        var walls = (Wall[])Layout.WALLS;
        var kept = walls.ToArray();
        var build = typeof(Grid).GetMethod("BuildGrid", BindingFlags.NonPublic | BindingFlags.Static)!;
        var grid = (byte[])typeof(Grid).GetField("GRID", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var near = typeof(Layout).GetField("near", BindingFlags.NonPublic | BindingFlags.Static)!;
        void Again()
        {
            near.SetValue(null, null);
            ((byte[])build.Invoke(null, null)!).CopyTo(grid, 0);
            Hearth.Core.Building.Occupy.SetWalkField(null);
        }
        var pieces = Workplaces.WORK_SITES.Where(site => Mine.Contains(site.Id)).SelectMany(site => site.Tools.Where(tool => goes(site.Id, tool))).ToList();
        var gone = 0;
        try
        {
            for (var i = 0; i < walls.Length; i++)
                if (Mine.Contains(walls[i].StructureId) && pieces.Exists(t => Math.Abs(t.X - walls[i].X) < .01 && Math.Abs(t.Z - walls[i].Z) < .01))
                {
                    walls[i] = walls[i] with { X = -39, Z = 30, Sx = .01, Sz = .01 };
                    gone++;
                }
            Assert.Equal(pieces.Count, gone);
            Again();
            run();
        }
        finally
        {
            kept.CopyTo(walls, 0);
            Again();
        }
    }

    (double Late, string Doing) Morning(int seed, List<string>? said)
    {
        BuildLife.ResetPublished();
        Hearth.Core.Building.Occupy.SetWalkField(null);
        var w = Worlds.CreateLane(seed);
        var jonah = w.Agents.Single(a => a.Id == "jonah");
        var mira = w.Agents.Single(a => a.Id == "mira");
        HomeHousing.SwitchHousehold(w, jonah.HouseholdId);
        if (jonah.Role != "player")
        {
            w.Agents.Single(a => a.Role == "player").Role = "resident";
            jonah.Role = "player";
            Actions.CancelAction(w, jonah);
            jonah.Queue = null;
        }
        BuildLife.PublishHousehold(w);
        void Step() => SimLoop.Simulate(w, .05);
        for (var i = 0; i < 40; i++) Step();
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        while (w.Clock.Day < 2 || w.Clock.Minute < 410) Step();
        var job = Commute.Today(w, mira)!;
        foreach (var a in new[] { mira, jonah })
        {
            Actions.CancelAction(w, a);
            a.Needs.Hunger = a.Needs.Energy = a.Needs.Social = a.Needs.Purpose = 85;
            var motives = a.Motives ??= Needs.StartingMotives(a.Needs);
            motives.Fun = motives.Hygiene = 85;
            a.SocialCooldown = 0;
        }
        Autonomy.Set(w, jonah, "off");
        var seat = w.Objects.First(o => o.ChunkId == mira.HomeChunkId && o.OccupantId == null &&
            o.Unreachable != true && (o.Story ?? 0) == 0 && ObjectActions.OffersFor(o).Any(q => q.Clip is "sit" or "read" or "watch"));
        (mira.X, mira.Z, mira.Story) = (seat.UseX, seat.UseZ, 0);
        Actions.QueueUse(w, mira, seat.Id, ObjectActions.OffersFor(seat).First(q => q.Clip is "sit" or "read" or "watch").Id);
        for (var i = 0; i < 6; i++) Step();
        (mira.Channels?.Posture ?? mira.Action)!.Remaining = 90;
        var (dx, dz) = new[] { (1.2, 0.0), (-1.2, 0), (0, 1.2), (0, -1.2) }
            .First(offset => !Grid.BodyBlocked(mira.X + offset.Item1, mira.Z + offset.Item2));
        (jonah.X, jonah.Z, jonah.Story) = (mira.X + dx, mira.Z + dz, 0);
        Actions.OfferSocial(w, jonah, mira.Id, "chat");
        var (minute, doing) = (0.0, "there");
        while (w.Clock.Minute < job.Start + 60)
        {
            Step();
            if (said != null && Math.Floor(w.Clock.Minute) > minute)
            {
                minute = Math.Floor(w.Clock.Minute);
                said.Add($"{minute} {mira.Action?.Type}/{mira.Action?.Next?.Type}/{mira.Action?.Stage} talk {Channels.LiveTalk(mira)?.PartnerId} {mira.X:0.00},{mira.Z:0.00} leave by {Commute.Plan(w, mira, job).LeaveBy:0}" +
                    (Weathers.WeatherOf(w).Wet ? " wet" : ""));
            }
            if (w.Clock.Minute < job.Start) continue;
            if (Commute.AtWorkplace(mira, job.Site)) return (w.Clock.Minute - job.Start, doing);
            if (doing == "there") doing = $"{mira.Action?.Type}/{mira.Action?.Next?.Type} at {mira.X:0.0},{mira.Z:0.0}";
        }
        return (60, doing);
    }

    void Mornings(string name)
    {
        var late = new List<string>();
        var (n, clock) = (0, Stopwatch.StartNew());
        for (var seed = 800; seed < 920 && clock.Elapsed.TotalMinutes < 2; seed++)
        {
            try
            {
                n++;
                if (Morning(seed, null) is { Late: > .3 } found) late.Add($"{seed}: {found.Late:0.0} min, {found.Doing}");
            }
            catch (Exception error) when (error is InvalidOperationException or NullReferenceException) { n--; }
        }
        output.WriteLine($"MORNINGS {name}: {late.Count} late of {n}: {string.Join(" | ", late)}");
    }

    void Weeks(string name)
    {
        var (late, came, n, clock) = (new SortedDictionary<string, List<double>>(StringComparer.Ordinal), new SortedDictionary<string, int>(StringComparer.Ordinal), 0, Stopwatch.StartNew());
        for (var seed = 1; seed < 49 && clock.Elapsed.TotalMinutes < 4; seed++, n++)
        {
            BuildLife.ResetPublished();
            Hearth.Core.Building.Occupy.SetWalkField(null);
            var w = Worlds.CreateLane(seed);
            w.Clock.TimeScale = Time.PACE_SCALE[3];
            var jobs = w.Agents.Where(a => a.Role != "player" && Commute.Schedule(w, a) != null).ToDictionary(a => a, a => Commute.Schedule(w, a)!);
            var seen = new HashSet<(string, double)>();
            var way = new Dictionary<string, List<string>>();
            var minute = -1.0;
            while (w.Clock.Day < 6)
            {
                SimLoop.Simulate(w, Time.SUBSTEP);
                if (Math.Floor(w.Clock.Minute) != minute)
                {
                    minute = Math.Floor(w.Clock.Minute);
                    foreach (var (a, job) in jobs)
                    {
                        if (minute < job.Start - 125) way[a.Id] = new();
                        else if (minute < job.Start + 10 && way.TryGetValue(a.Id, out var steps))
                            steps.Add($"{minute} {a.Action?.Type}/{a.Action?.Next?.Type}/{a.Action?.Stage} {a.X:0.0},{a.Z:0.0}");
                    }
                }
                foreach (var (a, job) in jobs)
                    if (w.Clock.Day > 1 && Town.WorkDay(job.Site.CareerId, w.Clock.Day) && a.Life?.OffDay != w.Clock.Day && w.Clock.Minute > job.Start - 150 && w.Clock.Minute < job.End &&
                        Commute.AtWorkplace(a, job.Site) && seen.Add((a.Id, w.Clock.Day)))
                    {
                        var key = $"{a.Id} ({job.Site.Id})";
                        came[key] = came.GetValueOrDefault(key) + 1;
                        if (w.Clock.Minute - job.Start <= .3) continue;
                        if (!late.TryGetValue(key, out var list)) late[key] = list = new();
                        list.Add(w.Clock.Minute - job.Start);
                        if (list.Count < 4) output.WriteLine($"WAY {name} seed {seed} day {w.Clock.Day} {key}, {w.Clock.Minute - job.Start:0.0} late: {string.Join(" | ", way.GetValueOrDefault(a.Id)?.TakeLast(75) ?? Array.Empty<string>())}");
                    }
            }
        }
        output.WriteLine($"WEEKS {name}: {n} seeds; " + string.Join(" | ", came.Select(p => $"{p.Key} came {p.Value}, late {late.GetValueOrDefault(p.Key)?.Count ?? 0}" +
            (late.TryGetValue(p.Key, out var l) ? $" [{string.Join(" ", l.Select(v => v.ToString("0.0")))}]" : ""))));
    }

    [Fact]
    public void Say()
    {
        void Both(string name) { Mornings(name); Weeks(name); }
        Both("with");
        Bare((id, tool) => id == "ellison-stall" && tool.Z < 3, () => Weeks("without the stall's yard"));
        Bare((_, _) => true, () => Both("without"));
        Assert.Fail("looked; who came late is in the output");
    }
}
