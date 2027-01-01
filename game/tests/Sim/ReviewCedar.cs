using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>Second look: a full house of a morning. Nobody who is on the way somewhere stands for long at one spot inside their own house.</summary>
[Collection("Walk field")]
public class ReviewCedar
{
    readonly ITestOutputHelper _out;
    public ReviewCedar(ITestOutputHelper output) => _out = output;

    [Theory]
    [InlineData("cedar-house", 4)]
    [InlineData("maple-house", 6)]
    [InlineData("moss-house", 6)]
    [InlineData("orchard-house", 6)]
    [InlineData("willow-house", 7)]
    public void NobodyJamsOfAMorning(string house, int people)
    {
        var (stalls, walks, longest, faults) = (0, 0.0, 0.0, new List<string>());
        for (var seed = 1; seed <= 6; seed++)
        {
            var plan = HouseholdPlan.Fresh(seed).Add(2, 31).Relate(0, 1, "partners").Add(3, 12).Relate(0, 2, "parent").Add(4, 9).Relate(0, 3, "parent");
            for (var i = 4; i < people; i++) plan = plan.Add(i + 1, 22 + i);
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan with { House = house } }, 0.4);
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[2];
            var home = w.Agents.Single((a) => a.Role == "player").HouseholdId;
            var at = new Dictionary<string, (double X, double Z, double Since)>();
            while (w.Clock.Day < 5)
            {
                var was = Life.Now(w);
                SimLoop.Simulate(w, w.Clock.Minute is > 300 and < 660 ? 0.1 : 0.5);
                if (Director.Waiting(w) is { } card) Director.Answer(w, card.Id, card.Kind == "own_place" ? "stay" : card.Choices[0].Id);
                foreach (var a in w.Agents.Where((a) => a.HouseholdId == home))
                {
                    if (a.Action?.Type != "go" || a.Action.Waypoints is not { Count: > 0 } || Hearth.Core.Sim.Layout.InsideClosedHouse(a.X, a.Z)?.Id != house) { at.Remove(a.Id); continue; }
                    walks += Life.Now(w) - was;
                    if (!at.TryGetValue(a.Id, out var here) || Math.Abs(here.X - a.X) + Math.Abs(here.Z - a.Z) > 0.4) { at[a.Id] = (a.X, a.Z, was); continue; }
                    var stood = Life.Now(w) - here.Since;
                    if (stood > longest) longest = stood;
                    if (stood > 10) { stalls++; if (faults.Count < 12) faults.Add($"seed {seed} d{w.Clock.Day} {w.Clock.Minute / 60:0.0} {a.Id} at {a.X:0.0},{a.Z:0.0} to {a.Action.Next?.Label ?? a.Action.Next?.ObjectId ?? a.Action.Next?.Type} {stood:0} min; near: {string.Join(",", w.Agents.Where((b) => b != a && Math.Abs(b.X - a.X) + Math.Abs(b.Z - a.Z) < 1.2).Select((b) => $"{b.Id} {b.Action?.Type} {b.Action?.Label ?? b.Action?.Next?.Label}"))}"); at.Remove(a.Id); }
                }
            }
        }
        _out.WriteLine($"JAM {house} for {people}: {walks:0} min walked indoors, {stalls} stood over ten minutes, longest {longest:0.0}\n{string.Join("\n", faults)}");
        Assert.True(stalls == 0, string.Join("\n", faults));
    }
}
