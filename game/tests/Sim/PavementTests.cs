using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using static Hearth.Core.Tests.Sim.RideStopTests;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

/// <summary>People on foot keep to the pavements, and go over the road by a short way.</summary>
[Collection("Walk field")]
public class PavementTests : IDisposable
{
    readonly ITestOutputHelper _log;
    public PavementTests(ITestOutputHelper log) { _log = log; BuildLife.ResetPublished(); }

    public void Dispose()
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
    }

    sealed class Walk { public double Along, All, FromX, FromZ; public string What = ""; }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void NobodyWalksAlongTheRoadOrStandsInItToTalk(int seed)
    {
        // On 2188ef71 some eleven walks a day went more than 8 m along it (Hugo's to work on day 3: 51 m, on each of these seeds).
        var w = Worlds.CreateLane(seed);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var open = new Dictionary<Agent, Walk>();
        var done = new List<Walk>();
        var last = new Dictionary<Agent, (double X, double Z)>();
        var talks = new Dictionary<Agent, double>();
        var (longest, where) = (0.0, "");
        var before = w.Clock.Day * 1440 + w.Clock.Minute;
        while (w.Clock.Day < 5)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            var now = w.Clock.Day * 1440 + w.Clock.Minute;
            foreach (var a in w.Agents)
            {
                var act = a.Channels?.Posture ?? a.Action;
                var moved = last.TryGetValue(a, out var was) ? Math.Sqrt(Math.Pow(a.X - was.X, 2) + Math.Pow(a.Z - was.Z, 2)) : 0;
                if (act?.Type == "go" && (a.Story ?? 0) == 0)
                {
                    if (!open.TryGetValue(a, out var walk)) open[a] = walk = new() { FromX = a.X, FromZ = a.Z };
                    else if (moved < 3)
                    {
                        walk.All += moved;
                        if (Road.On(a.X, a.Z) && Road.On(was.X, was.Z)) walk.Along += Math.Abs(a.X - was.X);
                    }
                    walk.What = $"day {w.Clock.Day} {Time.FormatClock(w.Clock.Minute)} {a.Id} {act.Next?.Type} {act.Next?.Verb} {act.Next?.Aim?.Place} from {walk.FromX:0.0}, {walk.FromZ:0.0} to {a.X:0.0}, {a.Z:0.0}";
                }
                else if (open.Remove(a, out var walk)) done.Add(walk);
                last[a] = (a.X, a.Z);
                var stands = Road.On(a.X, a.Z) && (a.Story ?? 0) == 0 && act?.Type != "ride" && Channels.LiveTalk(a) != null && moved < .01;
                talks[a] = stands ? talks.GetValueOrDefault(a) + now - before : 0;
                if (talks[a] > longest) (longest, where) = (talks[a], $"day {w.Clock.Day} {Time.FormatClock(w.Clock.Minute)} {a.Id} at {a.X:0.0}, {a.Z:0.0} {act?.Type}/{act?.Next?.Type}/{act?.Stage}");
            }
            before = now;
        }
        var bad = done.Where(d => d.Along > 8).OrderByDescending(d => d.Along).ToList();
        _log.WriteLine($"seed {seed}: {done.Count} walks, {done.Sum(d => d.All):0} m, {done.Sum(d => d.Along):0} m of it along the road, {done.Count(d => d.Along > 3)} with more than 3 m, {bad.Count} with more than 8 m; longest talk in the road {longest:0.0} min, {where}");
        Assert.True(done.Count > 100, $"only {done.Count} walks");
        Assert.True(bad.Count == 0, $"{bad.Count} walks of {done.Count}:\n" + string.Join("\n", bad.Take(12).Select(d => $"{d.Along:0.0} of {d.All:0.0} m: {d.What}")));
        Assert.True(longest < 2, $"{longest:0.0} min talking in the road, {where}");
    }

    static (double Along, double All, double EndX, double EndZ) Planned(Agent a)
    {
        double along = 0, all = 0;
        var (x, z) = (a.X, a.Z);
        foreach (var p in a.Action!.Waypoints!)
        {
            along += Road.OnFoot(x, z, p.X, p.Z).Along;
            all += Math.Sqrt(Math.Pow(p.X - x, 2) + Math.Pow(p.Z - z, 2));
            (x, z) = (p.X, p.Z);
        }
        return (along, all, x, z);
    }

    [Theory]
    [InlineData(-20, -2, 60, -2, 1)]
    [InlineData(60, -2.6, -20, -2.6, 1)]
    [InlineData(-20, -10.05, 60, -10.05, 2)]
    [InlineData(-10, -10.05, 50, -1.6, 2)]
    [InlineData(70, -1.6, 10, -10.05, 2)]
    public void ALongWayGoesAlongThePavementAndStraightOver(double x, double z, double toX, double toZ, double most)
    {
        var w = Lane();
        var a = w.Agents[0];
        (a.X, a.Z, a.Story) = (x, z, 0);
        Actions.QueueWalk(w, a, toX, toZ);
        Assert.Equal("go", a.Action?.Type);
        var (along, all, endX, endZ) = Planned(a);
        _log.WriteLine($"{all:0.0} m, {along:0.0} along the road");
        Assert.True(Math.Abs(endX - toX) + Math.Abs(endZ - toZ) < .6, $"ends at {endX:0.0}, {endZ:0.0}");
        Assert.True(along <= most, $"{along:0.0} m along the road");
        // No longer than along the street and over it at a right angle.
        Assert.True(all < Math.Abs(toX - x) + Math.Abs(toZ - z) + 3, $"{all:0.0} m");
    }

    [Theory]
    [InlineData(30, -4.1)]
    [InlineData(-5, -6.3)]
    public void WhoeverIsBoundForTheRoadStillGetsThere(double toX, double toZ)
    {
        var w = Lane();
        var a = w.Agents[0];
        (a.X, a.Z, a.Story) = (0, -2, 0);
        Actions.QueueWalk(w, a, toX, toZ);
        for (var t = 0.0; t < 60 && Math.Abs(a.X - toX) + Math.Abs(a.Z - toZ) > .5; t += .05) Actions.ProgressAction(w, a, .05, .075);
        Assert.True(Math.Abs(a.X - toX) + Math.Abs(a.Z - toZ) <= .5, $"only got to {a.X:0.0}, {a.Z:0.0}");
    }

    [Fact]
    public void AShutPavementStillLeavesAWay()
    {
        // People shoulder to shoulder from the kerb to the houses.
        var shut = Enumerable.Range(0, 7).Select(i => new Avoid(30, -3 + i * .8, .8)).ToList();
        var path = Grid.FindPath(20.25, -1.75, 40.25, -1.75, 0, shut, lived: true);
        Assert.NotNull(path);
        Assert.Contains(path!, p => Math.Abs(p.X - 30) < 1);
        var along = path!.Zip(path.Skip(1)).Sum(s => Road.OnFoot(s.First.X, s.First.Z, s.Second.X, s.Second.Z).Along);
        _log.WriteLine($"{along:0.0} m along the road");
        Assert.True(along < 8, $"{along:0.0} m along the road round 2 m of people");
    }

    [Fact]
    public void TwoWhoTalkInTheLaneGoOverToThePavement()
    {
        var w = Lane();
        var (a, b) = (w.Agents[1], w.Agents[2]);
        (a.X, a.Z, a.Story, b.X, b.Z, b.Story) = (30, -6, 0, 30.9, -6, 0);
        foreach (var (who, with) in new[] { (a, b), (b, a) })
        {
            Channels.Place(Channels.EnsureChannels(who), new Act { Type = "talk", PartnerId = with.Id, Remaining = 60 }, true);
            Channels.Mirror(who);
        }
        for (var t = 0.0; t < 8; t += .05)
        {
            Actions.TalkOffTheRoad(w);
            foreach (var who in new[] { a, b }) Actions.ProgressAction(w, who, .05, .02);
        }
        Assert.All(new[] { a, b }, who => Assert.False(Road.On(who.X, who.Z), $"{who.Id} still at {who.Z:0.0}"));
        Assert.True(Channels.LiveTalk(a) != null && Channels.LiveTalk(b) != null, "the talk broke off");
    }

    [Fact]
    public void WhatTheDayCostsIsCounted()
    {
        // (Others may look for a way at the same time: at least as many.)
        var before = Grid.Searched;
        Assert.NotNull(Grid.FindPath(20.25, -1.75, 40.25, -1.75, lived: true));
        var after = Grid.Searched;
        Assert.True(after.Count > before.Count && after.Ms > before.Ms);
        var world = Worlds.CreateLane(3);
        using var sim = new SimThread(world);
        sim.Advance(1);
        var (minutes, steps, ms) = sim.Worked;
        Assert.Equal(20, steps);
        Assert.Equal(20 * Time.SUBSTEP * world.Clock.TimeScale, minutes, 6);
        Assert.True(ms > 0);
    }
}
