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

/// <summary>Second look: saves in the middle of the childcare arrangement, of two open cards and of what is kept for after an order; and a week of a family under each answer.</summary>
[Collection("Walk field")]
public class ReviewKeeps
{
    readonly ITestOutputHelper _out;
    public ReviewKeeps(ITestOutputHelper output) => _out = output;
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    internal static HouseholdPlan Parents() => HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38).Edit(1, (p) => p with { Career = "harbor-clerk" }).Add(4, 9).Add(5, 1).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent").Relate(0, 3, "parent").Relate(1, 3, "parent");

    [Theory]
    [InlineData("me")]
    [InlineData("other")]
    [InlineData("kin")]
    [InlineData("paid")]
    [InlineData("none")]
    public void TheChildcareArrangementGoesOnOverASaveAndNobodyIsAlone(string answer)
    {
        var lines = new List<string>();
        foreach (var seed in new[] { 1, 2, 3 })
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = Parents() }, 0.37);
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
            var home = w.Agents.Single((a) => a.Role == "player").HouseholdId;
            if (answer == "kin")
            {
                // (Somebody who likes them, has no work, and is too old to be given any.)
                var friend = w.Agents.First((a) => a.HouseholdId != home && Grown.Is(a) && !Family.InfantsAt(w, a.HouseholdId).Any());
                Life.SetEmployment(w, friend.Id, (had, _) => (null, had != null));
                friend.AgeYears = 68;
                var me = w.Agents.Single((a) => a.Role == "player");
                SocialModel.Nudge(w, friend.Id, me.Id, ("friendship", 70), ("familiarity", 70), ("closeness", 50));
                Hearth.Core.Sim.Relationships.ShiftAffinity(w, friend.Id, me.Id, 70);
            }
            var people = w.Agents.Where((a) => a.HouseholdId == home).Select((a) => a.Id).ToList();
            var (asked, said, alone, saves, taken, parts) = (0, "", new double[8], 0, 0, 0);
            double Marks() => w.Economy.Households.Single((h) => h.Id == home).Marks;
            while (w.Clock.Day < 8)
            {
                var was = Life.Now(w);
                SimLoop.Simulate(w, 0.3);
                if (w.Life!.Family!.Infants.Any((i) => i.HouseholdId == home && i.StaysWith == null) && w.Agents.Where((a) => a.HouseholdId == home && Grown.Is(a)).All((a) => !Commute.AtHome(a))) alone[(int)w.Clock.Day] += Life.Now(w) - was;
                if (w.Life.Family.Infants.Any((i) => i.HouseholdId == home && i.StaysWith != null && i.Day != true)) taken++;
                foreach (var note in Actions.TakeNotices(w)) if (note.Contains("part pay") || note.Contains("childminder") || note.Contains("cannot come") || note.Contains("looked in on") || System.Text.RegularExpressions.Regex.IsMatch(note, " (is|are) with [A-Z]")) lines.Add($"seed {seed} d{w.Clock.Day} {w.Clock.Minute / 60:0.0}: {note} (purse {Marks():0})");
                if (Director.Waiting(w) is { Kind: "minding" } card)
                {
                    asked++;
                    if (asked == 1) lines.Add($"seed {seed} d{w.Clock.Day} {w.Clock.Minute / 60:0.0} CARD {card.Title}: {card.Cause} {card.Text} [{string.Join(" | ", card.Choices.Select((c) => $"{c.Id}: {c.Label} ({c.Hint})"))}] {card.By}");
                    if (answer != "none" && card.Choices.FirstOrDefault((c) => c.Id == answer) is { } choice) { said = Director.Answer(w, card.Id, choice.Id).Line; lines.Add($"   > {said}"); }
                }
                // Saved and loaded in the working day, twice a day: the copy goes the same way.
                if ((int)(Life.Now(w) / 720) != (int)(was / 720) || (int)((Life.Now(w) - 600) / 1440) != (int)((was - 600) / 1440))
                {
                    var copy = Copy(w);
                    copy.Clock.TimeScale = w.Clock.TimeScale;
                    Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(copy, "x")));
                    // (One after the other, each with its own houses set out: as the long soak does it.)
                    BuildLife.PublishHousehold(w);
                    for (var i = 0; i < 60; i++) SimLoop.Simulate(w, 0.3);
                    BuildLife.PublishHousehold(copy);
                    for (var i = 0; i < 60; i++) SimLoop.Simulate(copy, 0.3);
                    if (Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(copy, "x")) is { } parted) { parts++; if (parts < 6) lines.Add($"PART {answer} seed {seed} d{w.Clock.Day} {w.Clock.Minute / 60:0.0}: {parted}"); }
                    BuildLife.PublishHousehold(w);
                    saves++;
                }
            }
            lines.Add($"SUM {answer} seed {seed}: asked {asked}, \"{said}\", alone by day {string.Join("/", alone.Skip(1).Select((m) => $"{m:0}"))} min, fetched {taken > 0}, purse {Marks():0}, gone {string.Join(",", people.Where((id) => w.Agents.All((a) => a.Id != id || a.HouseholdId != home)))}, {saves} saves, {parts} parted");
            Assert.Equal(0, taken);
        }
        _out.WriteLine(string.Join("\n", lines));
    }

    /// <summary>The lane as it goes on and a copy of it loaded just then, with what is kept for after an order in it.</summary>
    [Fact]
    public void WhatIsKeptForAfterAnOrderOutlivesASave()
    {
        var found = 0;
        for (var seed = 1; seed <= 6; seed++)
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = Parents() }, 0.4);
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[2];
            var random = new Random(seed);
            var mine = w.Agents.Where((a) => LifeGoals.Played(w, a) && Grown.Is(a)).ToList();
            for (var i = 0; i < 4000; i++)
            {
                SimLoop.Simulate(w, 0.3);
                if (i % 40 == 0)
                {
                    var me = w.Agents.Single((a) => a.Role == "player");
                    var things = w.Objects.Where((o) => o.ChunkId == me.HomeChunkId && ObjectActions.OffersFor(o).Any((x) => x.Light == null)).ToList();
                    var thing = things[random.Next(things.Count)];
                    Actions.QueueUse(w, me, thing.Id, ObjectActions.OffersFor(thing).First((x) => x.Light == null).Id);
                    if (i % 80 == 0) { me.Needs.Hunger = Math.Min(me.Needs.Hunger, random.Next(5, 60)); Consent.Control(w, mine.First((a) => a != me)); }
                }
                if (w.Agents.Any((a) => a.Life?.Aside is { Count: > 0 }) && i % 25 == 3)
                {
                    found++;
                    var copy = Copy(w);
                    copy.Clock.TimeScale = w.Clock.TimeScale;
                    Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(copy, "x")));
                    for (var k = 0; k < 30; k++) { SimLoop.Simulate(w, 0.3); SimLoop.Simulate(copy, 0.3); }
                    Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(copy, "x")));
                }
            }
        }
        _out.WriteLine($"KEPT {found} saves with something kept for after");
        Assert.True(found > 5, $"{found}");
    }
}
