using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Review;

/// <summary>The re-check of b06dfc99: what was mended, asked again with other people and seeds, and what came with it.</summary>
[Collection("Walk field")]
public class ReviewSecondTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Lane(double seed)
    {
        var world = CrimeSample.Lane(seed);
        world.Town!.Costs = true;
        Crime.SetDark(world, "everyone");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        return world;
    }

    static Clue Hold(World world, Case item, string kind, string shows, double strength, string who, string? holder, bool found = true)
    {
        var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = kind, Shows = shows, Strength = strength, Points = who, Maker = who, Holder = holder, Source = "review", Text = "x", Place = item.Place, X = item.X, Z = item.Z, Spot = $"{item.Place}/ground", At = item.At });
        if (found) (clue.State, clue.FoundBy, clue.FoundAt) = ("found", Crime.TOWN, Life.Now(world));
        return clue;
    }

    static Case Attempt(World world, string victim, string doer)
    {
        var item = Crime.Happened(world, "attempt", Kit.P(world, victim).HomeChunkId, 10, -17, 0, victim, doer);
        Crime.Reported(world, item, victim);
        return item;
    }

    static void Against(World world, Case item, string who, double motive, double chance, double means)
    {
        Hold(world, item, "quarrel", "motive", motive, who, null);
        Hold(world, item, "print", "chance", chance, who, null);
        Hold(world, item, "thing", "means", means, who, null);
        Detecting.Name(world, item.Id, who, Crime.TOWN);
    }

    static void Heard(World world, Case item) { for (var n = 0; n < 400 && item.Hearing is { Guilty: null }; n++) SimLoop.Simulate(world, 1); }

    [Fact] // the lead, before an arrest and, for what comes up overnight, at the hearing
    public void WhatComesUpOvernightAgainstAnotherCountsAtTheHearing()
    {
        var world = Lane(71);
        var item = Attempt(world, "tess", "hugo");
        Against(world, item, "soren", 0.8, 0.7, 0.7);
        Assert.Null(Law.Arrest(world, item.Id, "soren", Crime.TOWN).Refused);
        Against(world, item, "hugo", 0.8, 0.6, 0.7);
        Heard(world, item);
        Assert.False(Law.Kept(world, "soren"));
        Assert.Equal("open", item.State);
        Assert.Equal("Hugo is as likely", Law.MayArrest(world, item.Id, "soren", Crime.TOWN));
        // One more thing against the right one, and it can end.
        Hold(world, item, "seen", "chance", 0.95, "hugo", "tess");
        Hold(world, item, "thing", "means", 0.7, "hugo", null);
        Assert.Null(Law.Arrest(world, item.Id, "hugo", Crime.TOWN).Refused);
        Heard(world, item);
        Assert.Equal("solved", item.State);
        Assert.Equal("hugo", item.Hearing!.Who);
    }

    [Fact] // the same for a played officer: the board says it, and will not do it
    public void ThePlayersBoardSaysWhomTheVictimSaw()
    {
        var world = Lane(72);
        var me = Kit.P(world, "jonah");
        Kit.Detective(world, me);
        var item = Attempt(world, "tess", "hugo");
        Assert.True(Crime.Lead(world, item.Id, me.Id));
        Against(world, item, "soren", 0.9, 0.9, 0.9);
        Hold(world, item, "seen", "chance", 0.8, "hugo", "tess");
        var line = PoliceDay.View(world)!.Choices.Single((choice) => choice.Id == $"arrest|{item.Id}|soren");
        Assert.StartsWith("Tess says that it was Hugo", line.Detail);
        Assert.DoesNotContain("Enough for a hearing", line.Detail);
        Assert.Equal("Tess says that it was Hugo", Law.Arrest(world, item.Id, "soren", me.Id).Refused);
    }

    /// <summary>Every sighting of the evening, by how long before or after the deed it was. Whoever is seen after it is always the one who did it; nobody else ever is.</summary>
    [Fact]
    public void TheHourOfASightingDoesNotSayWhoItWas()
    {
        var (doer, others) = (new List<double>(), new List<double>());
        for (var seed = 983001; seed < 983007; seed++)
        {
            BuildLife.ResetPublished();
            foreach (var real in NaturalCases.Natural(seed, 4))
            {
                var world = SaveFormat.LoadWorld(real.Save);
                var item = Crime.CaseOf(world, real.CaseId)!;
                foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id && clue.Points != null && clue.Mistaken != true && Regex.IsMatch(clue.Text, "^I saw .* at about [0-9:]+$"))) (clue.Points == item.Doer ? doer : others).Add(clue.At - item.At);
            }
        }
        var (after, none) = (doer.Count((at) => at >= 1), others.Count((at) => at >= 1));
        Assert.True(after < 5 || none > 0, $"seen after the deed: the one who did it {after} of {doer.Count} times, anybody else {none} of {others.Count}");
    }

    [Fact] // nobody the constable takes in is let go for want of proof
    public void TheConstableWaitsForEnough()
    {
        var bad = new List<string>();
        for (var seed = 983101; seed < 983109; seed++)
        {
            BuildLife.ResetPublished();
            if (NaturalCases.Natural(seed, 1).FirstOrDefault() is not { } real) continue;
            var world = SaveFormat.LoadWorld(real.Save);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var item = Crime.CaseOf(world, real.CaseId)!;
            var end = Life.Now(world) + 7 * 1440;
            while (Life.Now(world) < end && item.State != "solved") { SimLoop.Simulate(world, 1); if (item.Hearing is { Guilty: false } heard && !bad.Contains($"{seed} {heard.Proof}")) bad.Add($"{seed} {heard.Proof}"); }
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }

    [Fact] // somebody killed at home alone: what else than the list of people knows it
    public void NothingOnScreenChangesWhenNobodyKnows()
    {
        var world = Lane(73);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var victim = world.Agents.First((agent) => agent != me && Grown.Is(agent) && agent.HouseholdId != me.HouseholdId && !Plots.OnlyCarer(world, agent));
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == victim.HouseholdId && agent != victim).ToList()) Life.Relocate(world, other, me.HouseholdId);
        foreach (var (a, b) in new[] { (me, victim), (victim, me) }) SocialModel.Feelings(world, a.Id, b.Id).Familiarity = 60;
        HudState Read() { HudCapture.Invalidate(world); return HudCapture.Capture(world, me.Id)!; }
        var before = Read();
        var item = Crime.Happened(world, "killing", victim.HomeChunkId, victim.X, victim.Z, 0, victim.Id, world.Agents.First((agent) => agent != me && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        var after = Read();
        var gone = new List<string>();
        if (before.Bonds.Exists((bond) => bond.AgentId == victim.Id) && !after.Bonds.Exists((bond) => bond.AgentId == victim.Id)) gone.Add("people");
        var homes = typeof(HudState).GetProperties().Where((prop) => prop.PropertyType == typeof(List<HudHome>)).Select((prop) => (prop.Name, Was: (List<HudHome>)prop.GetValue(before)!, Is: (List<HudHome>)prop.GetValue(after)!));
        foreach (var (name, was, now) in homes) if (was.Count != now.Count) gone.Add($"{name} {was.Count} to {now.Count}");
        Assert.True(gone.Count == 0, string.Join("; ", gone));
    }

    [Fact] // the same in the player's own house
    public void AHousemateNobodyHasFoundIsStillOfTheHouse()
    {
        var world = Lane(74);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var victim = world.Agents.First((agent) => agent != me && Grown.Is(agent) && !Plots.OnlyCarer(world, agent));
        if (victim.HouseholdId != me.HouseholdId) Life.Relocate(world, victim, me.HouseholdId);
        var before = HudCapture.Capture(world, me.Id)!;
        var item = Crime.Happened(world, "killing", me.HomeChunkId, victim.X, victim.Z, 0, victim.Id, world.Agents.First((agent) => agent != me && agent != victim && Grown.Is(agent)).Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        HudCapture.Invalidate(world);
        var after = HudCapture.Capture(world, me.Id)!;
        var members = typeof(HudState).GetProperties().Single((prop) => prop.PropertyType == typeof(List<HudMember>));
        Assert.Equal(((List<HudMember>)members.GetValue(before)!).Count, ((List<HudMember>)members.GetValue(after)!).Count);
    }

    [Fact] // clues without a case, whichever way a plan ends
    public void NoPlanLeavesAnythingBehind()
    {
        foreach (var how in new[] { "cell", "leaves", "target leaves" })
        {
            BuildLife.ResetPublished();
            var world = CrimePathTests.Bad(seed: 23);
            var plan = CrimePathTests.Begin(world);
            (plan.Way, plan.Place) = ("cup", "home");
            Traces.Bought(world, plan, Kit.P(world, plan.Who), Life.Now(world));
            Assert.NotEmpty(Crime.StateOf(world).Clues);
            if (how == "leaves") Passing.MoveAway(world, Kit.P(world, plan.Who));
            else if (how == "target leaves") Passing.MoveAway(world, Kit.P(world, plan.Target));
            else
            {
                var item = Attempt(world, "tess", plan.Who);
                Against(world, item, plan.Who, 0.9, 0.9, 0.9);
                Assert.Null(Law.Arrest(world, item.Id, plan.Who, Crime.TOWN).Refused);
            }
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            for (var n = 0; n < 5; n++) SimLoop.Simulate(world, 1);
            Assert.True(!Crime.StateOf(world).Clues.Exists((clue) => clue.CaseId == ""), how);
        }
    }

    [Fact] // a child, through the whole of it: found, theories, verdict, prison, out again
    public void AChildHearsNothingOfItFromFirstToLast()
    {
        var (world, plan) = CrimeDeedTests.Going("killing", "stairs");
        var child = Kit.P(world, "jonah");
        (child.AgeYears, child.Life!.Stage) = (8, "child");
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        while (Crime.CaseOf(world, plan.CaseId)!.State == "hidden") SimLoop.Simulate(world, 1);
        var item = Crime.CaseOf(world, plan.CaseId)!;
        Against(world, item, plan.Who, 0.9, 0.95, 0.9);
        if (item.State == "open") Law.Arrest(world, item.Id, plan.Who, Crime.TOWN);
        var end = Life.Now(world) + 26 * 1440;
        var heard = new HashSet<string>();
        while (Life.Now(world) < end) { SimLoop.Simulate(world, 1); foreach (var memory in child.Memory) heard.Add(memory.Text); foreach (var mood in child.Life.Moodlets) heard.Add(mood.Label); }
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_convicted"));
        Assert.DoesNotContain(heard, (text) => Regex.IsMatch(text, @"\b(killed|kill|murder|attacked|arrested|jail|did it|had a hand)\b"));
    }

    /// <summary>
    /// The card of somebody of the player's house, which is where a walk is truly shown: what it says and whether it offers to stop them, on every
    /// walk with nothing to do at its end. One line of output for each sort, counted for the one with the plan and for the others.
    /// </summary>
    [Fact]
    public void AHousematesCardOnAWalk()
    {
        var seen = new SortedDictionary<string, (int Doer, int Other)>(StringComparer.Ordinal);
        for (var seed = 983201; seed < 983207; seed++)
        {
            BuildLife.ResetPublished();
            var world = CrimeSample.NewGame(seed);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            while (world.Clock.Day < 5) SimLoop.Simulate(world, 1);
            var me = world.Agents.First((agent) => agent.Role == "player");
            var doer = world.Agents.First((agent) => agent != me && Grown.Is(agent));
            foreach (var one in world.Agents.Where((agent) => agent != me && Grown.Is(agent)).Take(4).ToList()) if (one.HouseholdId != me.HouseholdId) Life.Relocate(world, one, me.HouseholdId);
            var target = world.Agents.First((agent) => agent != me && agent != doer && Grown.Is(agent) && agent.HouseholdId != me.HouseholdId && !Plots.OnlyCarer(world, agent));
            CrimeMotiveTests.Feud(world, doer.Id, target.Id, 20);
            doer.Life!.Traits = new() { "hot-headed", "grudge-holder" };
            var state = Crime.StateOf(world);
            state.Grudges.Add(new Grudge { Who = doer.Id, Target = target.Id, Kind = "feud", Text = "x", Heat = 95, Since = 0, Eased = Life.Now(world) });
            if (Plots.Begin(world, doer, target).Plan is not { } plan) continue;
            var end = Life.Now(world) + 10 * 1440;
            while (Life.Now(world) < end && world.Agents.Contains(me))
            {
                SimLoop.Simulate(world, 0.3);
                if (plan.State != "over") { plan.Doubt = 0; if (Brooding.GrudgeOf(world, doer.Id, target.Id) is { } hot) hot.Heat = 95; }
                foreach (var mate in world.Agents.Where((agent) => agent != me && agent.HouseholdId == me.HouseholdId && Grown.Is(agent) && agent.Action is { Type: "go", Next.Type: "idle" }))
                {
                    var card = HudCapture.CardFor(world, me, "person:" + mate.Id)!;
                    var what = card.Doing is { } doing ? Regex.Replace(doing.Label, @"\b(to|at) .*", "$1 ..") + " · " + (doing.Hint.StartsWith("Ask", StringComparison.Ordinal) ? "can be stopped" : doing.Hint) : "nothing said, cannot be stopped";
                    var had = seen.GetValueOrDefault(what);
                    seen[what] = mate == doer ? (had.Doer + 1, had.Other) : (had.Doer, had.Other + 1);
                }
            }
        }
        foreach (var (what, (mine, theirs)) in seen) Kit.Out($"WALK {mine} {theirs} {what}");
        var (d, o) = seen.GetValueOrDefault("nothing said, cannot be stopped");
        Assert.True(d < 10 || o * 3 > d, $"walks of which the card says nothing and which cannot be stopped: the one with the plan {d}, three others {o}");
    }

    /// <summary>What the lab says of a print is put the same way whoever left it. A shoe print is "the size and the tread of" the one who did it, and simply "X's" of anybody else.</summary>
    [Fact]
    public void TheLabPutsItTheSameWayForEverybody()
    {
        var (doer, others) = (new HashSet<string>(), new HashSet<string>());
        for (var seed = 983301; seed < 983312 && (doer.Count == 0 || others.Count == 0); seed++)
        {
            BuildLife.ResetPublished();
            foreach (var real in NaturalCases.Natural(seed, 2))
            {
                var world = SaveFormat.LoadWorld(real.Save);
                foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == real.CaseId && clue.Kind == "trace" && clue.Points != null))
                    (clue.Points == real.Doer ? doer : others).Add(clue.Reading!.Replace(Family.NameOf(world, clue.Points), "X", StringComparison.Ordinal));
            }
        }
        Assert.True(doer.SetEquals(others), $"the one who did it: “{string.Join("”, “", doer)}”; others: “{string.Join("”, “", others)}”");
    }

    /// <summary>Others who are frightened must not use up the two there may be of "has not been right since": what guilt does to the one who did it is a real trace.</summary>
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void OthersFrightDoesNotHideAGuiltyConscience(bool frightened)
    {
        var world = Lane(75);
        var item = Attempt(world, "tess", "hugo");
        world.Clock.Day += 1;
        if (frightened) foreach (var (who, holder) in new[] { ("nia", "ren"), ("soren", "adele") }) { var clue = Hold(world, item, "manner", "chance", 0.34, who, holder, false); clue.Source = "fear"; }
        var mate = Kit.P(world, "jonah");
        Life.Relocate(world, mate, Kit.P(world, "hugo").HouseholdId);
        for (var day = 0; day < 40; day++) { world.Clock.Day += 1; Traces.Manner(world, item, Kit.P(world, "hugo"), 90, Life.Now(world)); }
        Assert.Contains(Crime.StateOf(world).Clues, (clue) => clue.CaseId == item.Id && clue.Kind == "manner" && clue.Points == "hugo");
    }
}
