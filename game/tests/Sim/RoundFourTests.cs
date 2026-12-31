using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>What the critic's look at the third round found (e51480af): each of these failed before its fix.</summary>
public class RoundFourTests(ITestOutputHelper output)
{
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static StoryState S(World w) => w.Life!.Story!;

    static World Card(string kind, out string me)
    {
        var w = SituationsTests.Set(kind, out me);
        Assert.True(Director.Start(w, kind, me), kind);
        return w;
    }

    static void Answer(World w, string choice) => Assert.True(Director.Answer(w, S(w).Open[0].Id, choice).Ok, choice);

    static void Fed(World w)
    {
        foreach (var agent in w.Agents) (agent.Needs.Hunger, agent.Needs.Energy) = (Math.Max(agent.Needs.Hunger, 60), Math.Max(agent.Needs.Energy, 55));
    }

    /// <summary>On until this is so, a step at a time; false when it is not within so many minutes.</summary>
    static bool Till(World w, double minutes, Func<bool> so, System.Action? each = null)
    {
        w.Clock.TimeScale = Time.PACE_SCALE[1];
        for (var end = Life.Now(w) + minutes; Life.Now(w) < end;)
        {
            if (so()) return true;
            Fed(w);
            SimLoop.Simulate(w, 0.1);
            each?.Invoke();
        }
        return so();
    }

    /// <summary>Nobody has work to be at: whoever is wanted can be had.</summary>
    static void Holiday(World w)
    {
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((home) => home with { Employments = new() }).ToList() };
        foreach (var agent in w.Agents) if (agent.Action?.Type is "shift" or "go") (agent.Action, agent.Channels) = (null, null);
    }

    static double Off(Agent a, double x, double z) => Math.Abs(a.X - x) + Math.Abs(a.Z - z);

    // ---- 1: the player's order comes first

    [Fact]
    public void AnOrderGivenRightAfterAnAnswerIsCarriedOutBeforeTheErrand()
    {
        var w = Card("loan", out _);
        Holiday(w);
        var (mira, nia) = (P(w, "mira"), P(w, "nia"));
        (mira.X, mira.Z, mira.Story, nia.X, nia.Z, nia.Story) = (24, 8, 0, 32, 16, 0);
        Answer(w, "lend");
        Assert.True(Actions.QueueWalk(w, mira, 10, 10).Ok);
        Assert.True(Till(w, 60, () => Off(mira, 10, 10) < 1.5, () => Assert.DoesNotContain(Channels.RunningActivities(mira), (action) => action.Next?.Label?.StartsWith("Taking") == true)), $"{mira.X:0.0},{mira.Z:0.0} {mira.Action?.Next?.Label}");
        // It waited, and is done afterwards.
        Assert.Single(S(w).Errands);
        Assert.True(Till(w, 1900, () => S(w).Errands.Count == 0));
        output.WriteLine(S(w).Past[^1].Line);
        Assert.True(S(w).Past[^1].Done);
    }

    [Fact]
    public void WhatWasPlannedForTheEveningDoesNotTakeThemOffWhatTheyWereToldToDo()
    {
        var w = Card("late_lamp", out _);
        Answer(w, "knock");
        var errand = S(w).Errands.Single();
        errand.From = Life.Now(w) + 5;
        var mira = P(w, "mira");
        (mira.X, mira.Z, mira.Story) = (24, 8, 0);
        Till(w, 4, () => false);
        Assert.True(Actions.QueueWalk(w, mira, -6, 10).Ok);
        Assert.True(Actions.QueueWalk(w, mira, 10, 10).Ok);
        Assert.True(Till(w, 120, () => Off(mira, 10, 10) < 1.5, () => Assert.True(Channels.RunningActivities(mira).All((action) => action.Next?.Label != errand.Label))), $"{mira.X:0.0},{mira.Z:0.0} {mira.Action?.Next?.Label}");
    }

    [Fact]
    public void SomebodyComingWithAnErrandDoesNotBreakIntoAnOrder()
    {
        // (A neighbour comes to talk to the player's person, who has been told to sit.)
        var w = Card("loan", out _);
        Holiday(w);
        Answer(w, "lend");
        var (mira, nia) = (P(w, "mira"), P(w, "nia"));
        (mira.Role, nia.Role) = ("resident", "player");
        var bench = w.Objects.First((o) => o.Id == "green-bench");
        (nia.X, nia.Z, nia.Story, mira.X, mira.Z, mira.Story) = (bench.UseX, bench.UseZ, 0, bench.UseX + 5, bench.UseZ, 0);
        Assert.True(Actions.QueueUse(w, nia, bench.Id, "sit").Ok);
        Assert.True(Till(w, 5, () => nia.Action?.Type == "use"));
        var order = nia.Action;
        Till(w, 15, () => nia.Action?.Type != "use" || nia.Action.Stage == "exit", () => { if (nia.Action?.Type != "use") Assert.Null(S(w).Errands.SingleOrDefault()?.Met); });
        Assert.True(S(w).Errands.Count == 1 && S(w).Errands[0].Met == null || nia.Action?.ObjectId != bench.Id);
        Assert.Same(order, nia.Action);
    }

    // ---- 2: no answer is not a yes

    /// <summary>What nobody settles for the player: money, work, who lives where, and who is what to whom.</summary>
    static string Big(World w, string household)
    {
        var home = w.Economy.Households.Single((one) => one.Id == household);
        var ours = w.Agents.Where((a) => a.HouseholdId == household).Select((a) => a.Id).OrderBy((id) => id, StringComparer.Ordinal).ToList();
        return $"{home.Marks} owing {home.Arrears}; {string.Join(",", home.Employments.Select((job) => job.CharacterId + job.CareerId + job.StepIndex))}; lives {string.Join(",", ours)}; little {string.Join(",", w.Life!.Family!.Infants.Where((one) => one.HouseholdId == household).Select((one) => one.Id + one.StaysWith))}; "
            + string.Join(",", w.Life.Bonds.Where((bond) => ours.Contains(bond.A) || ours.Contains(bond.B)).Select((bond) => $"{bond.A}{bond.B}{bond.Romance}{bond.Union}{bond.Feud}"))
            + "; " + string.Join(",", w.Life.Family.Keepsakes.Where((thing) => ours.Contains(thing.Holder)).Select((thing) => thing.What + thing.Holder));
    }

    [Theory]
    [MemberData(nameof(SituationsTests.Kinds), MemberType = typeof(SituationsTests))]
    public void ACardNobodyAnswersDoesNothing(string kind)
    {
        var w = SituationsTests.Set(kind, out var id);
        var home = P(w, id).HouseholdId;
        var was = Big(w, home);
        Assert.True(Director.Start(w, kind, id));
        var card = Director.Waiting(w)!;
        Assert.Contains("nothing is done", card.By);
        var ask = S(w).Open[0];
        // (Its time is up, with what it came of still so.)
        ask.Until = Life.Now(w) - 1;
        (S(w).NextAt, S(w).NextOwn) = (1e12, 1e12);
        Director.Tick(w, false);
        var past = S(w).Past.Single((row) => row.Id == ask.Id);
        output.WriteLine($"{card.By}. {past.Line}.");
        Assert.Equal((Director.NONE, 0, 0, 0), (past.Answer, S(w).Open.Count, S(w).Errands.Count, S(w).Later.Count));
        Assert.Equal(was, Big(w, home));
        Assert.Equal(Director.NONE, S(Copy(w)).Past[^1].Answer);
    }

    [Theory]
    [MemberData(nameof(SituationsTests.Kinds), MemberType = typeof(SituationsTests))]
    public void ANeighboursCardTakesNothingFromThePlayersHouseholdUnasked(string kind)
    {
        var set = SituationsTests.Set(kind, out var id);
        var def = Situations.Def(kind)!;
        if (def.Find(new StoryView(set, def, P(set, id), null, null, null)) is not { } at) return;
        foreach (var whose in new[] { at.Other, at.Third }.Where((one) => one != null && one.HouseholdId != P(set, id).HouseholdId && Grown.Is(one)).Select((one) => one!.Id))
            foreach (var answer in def.Answers)
            {
                var w = Copy(set);
                foreach (var agent in w.Agents) agent.Role = agent.Id == whose ? "player" : "resident";
                var home = P(w, whose).HouseholdId;
                // (Enough to be asked for.)
                w.Economy = w.Economy with { Households = w.Economy.Households.Select((one) => one.Id == home ? one with { Marks = Math.Max(one.Marks, 60) } : one).ToList() };
                var view = new StoryView(w, def, P(w, id), at.Other == null ? null : P(w, at.Other.Id), at.Third == null ? null : P(w, at.Third.Id), at.What) { Ref = at.Ref, Id = "s1", Since = Life.Now(w) };
                if (answer.If?.Invoke(view) == false || answer.Asks) continue;
                string Theirs() { var all = Big(w, home); return all[all.IndexOf(';')..]; }
                double Marks() => w.Economy.Households.Single((one) => one.Id == home).Marks;
                def.Comes?.Invoke(view);
                var (was, marks) = (Theirs(), Marks());
                void Same(string what, string line)
                {
                    Assert.True(Marks() >= marks, $"{kind}/{answer.Id} {what}: took {marks - Marks()} marks. {line}");
                    // (A quarrel made up between them is no loss to them.)
                    Assert.True(Theirs() == was || kind is "peacemaker" or "old_row", $"{kind}/{answer.Id} {what}: {was} -> {Theirs()}. {line}");
                }
                Same("answered", answer.Do(view).Line);
                for (var key = answer.Goes; key != null;)
                {
                    Same(key, def.Doing(key)!.Then(view).Line);
                    key = S(w).Errands.LastOrDefault()?.Key;
                    S(w).Errands.Clear();
                }
                if (answer.Later == null) continue;
                Same("later", answer.Later(view));
                foreach (var errand in S(w).Errands.ToList()) Same(errand.Key, def.Doing(errand.Key)!.Then(view).Line);
            }
    }

    [Fact]
    public void ANeighbourLeftToThemselvesPicksNothingThatIsThePlayersToGive()
    {
        foreach (var (kind, answer) in Situations.ALL.SelectMany((def) => def.Answers.Where((one) => one.Asks).Select((one) => (def.Id, one.Id))))
        {
            var w = SituationsTests.Set(kind, out var id);
            var def = Situations.Def(kind)!;
            var at = def.Find(new StoryView(w, def, P(w, id), null, null, null))!;
            foreach (var agent in w.Agents) agent.Role = agent == at.Other ? "player" : "resident";
            for (var day = 0; day < 30; day++)
            {
                w.Clock.Day++;
                Assert.NotEqual(answer, Director.ByNature(new StoryView(w, def, P(w, id), at.Other, at.Third, at.What) { Ref = at.Ref }).Id);
            }
        }
    }
}
