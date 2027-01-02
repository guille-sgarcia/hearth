using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim;
using Xunit;
using Time = Hearth.Core.Sim.Time;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>Goals that turn one of two ways, goals that are lost, and the lane remembering how either ended.</summary>
[Collection("Walk field")]
public class GoalForksTests
{
    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);
    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));

    static World Lane()
    {
        var w = Worlds.CreateLane(3);
        Life.Ensure(w);
        (Director.StateOf(w).NextAt, Director.StateOf(w).NextOwn) = (double.MaxValue, double.MaxValue);
        foreach (var agent in w.Agents) (agent.Action, agent.Channels, agent.Queue) = (null, null, new List<QueuedUse>());
        w.Society.Groups.Clear();
        return w;
    }

    static void Like(World w, Agent a, Agent b, params (string, double)[] by) { SocialModel.Nudge(w, a.Id, b.Id, by); SocialModel.Nudge(w, b.Id, a.Id, by); }
    static void Learn(Agent who, string skill, double points) => who.Skills = (who.Skills ?? new()).Where((s) => s.Id != skill).Append(new Skill { Id = skill, Part = Skills.PART, Tick = points }).ToList();
    static HeldGoal Held(Agent me, string key) => me.Life!.Goals!.Held.First((held) => held.Key == key);

    /// <summary>Everything true up to the turning, and the check run until it has nothing more to say.</summary>
    static void ToTheTurning(World w, Agent me, string key, params double[] done)
    {
        Assert.True(LifeGoals.Choose(w, me, key));
        Held(me, key).Done.AddRange(done);
        Assert.False(LifeGoals.Check(w, me));
    }

    public static IEnumerable<object[]> Seconds() => new[] { "cook", "work", "mend", "love", "save", "street", "write", "mind" }.Select((id) => new object[] { id });

    [Theory]
    [MemberData(nameof(Seconds))]
    public void TheSecondWayHasStepsOfItsOwnAndAnotherEnding(string id)
    {
        var w = Lane();
        var me = P(w, id == "love" ? "nia" : "mira");
        foreach (var agent in w.Agents) agent.Role = agent.Id == me.Id ? "player" : "resident";
        var other = P(w, id == "love" ? "ren" : "soren");
        if (id == "mend") Like(w, me, other, ("resentment", 60));
        if (id == "love")
        {
            Like(w, me, other, ("attraction", 60), ("friendship", 60), ("closeness", 70), ("familiarity", 60));
            Life.Couple(w, me, other, "dating");
        }
        var key = id is "mend" or "love" ? $"{id}:{other.Id}" : id;
        ToTheTurning(w, me, key, id == "mend" ? new double[] { 0 } : new double[] { 0, 1 });
        // It is the player's to say, on the same card as anything else that comes up, and it keeps.
        Assert.Contains("Then a choice", LifeGoals.StepsOf(w, me, key)[^1].Label);
        var card = Director.Waiting(Copy(w))!;
        Assert.Equal(("goal", me.Id, 2), (card.Kind, card.Me, card.Choices.Count));
        Assert.False(LifeGoals.Check(w, me));
        Assert.True(Director.Answer(w, card.Id, "b").Ok);
        Assert.Null(Director.Waiting(w));
        Assert.False(Director.Answer(w, card.Id, "a").Ok);
        Assert.Equal("b", Held(Copy(w).Agents.First((a) => a.Id == me.Id), key).Path);
        var steps = LifeGoals.StepsOf(w, me, key);
        Assert.InRange(steps.Count, 3, 4);
        Assert.Contains(steps, (step) => !step.Done && step.Have < step.Need);
        // The world brings the steps about.
        Learn(P(w, "jonah"), "cooking", 45);
        Learn(P(w, "jonah"), "logic", 25);
        Learn(me, "writing", 85);
        var book = me.Life!.Goals!;
        (book.CookDays, book.WriteDays, book.StudyDays, book.Hosted) = (8, 5, 5, 3);
        (me.Life.Work ??= new WorkBook()).Crew = 60;
        me.Life.Streak = 9;
        if (id == "street") Like(w, me, other, ("friendship", 90));
        if (id == "mend") Like(w, me, other, ("trust", 60), ("resentment", -60));
        if (id == "save") { Link.DepositWage(w, me, 400); Assert.True(HomeHousing.SetTenure(w, me.HouseholdId, "own").Ok); }
        w.Clock.Day += 11;
        while (LifeGoals.Check(w, me)) { }
        Assert.NotNull(Held(me, key).Finished);
        var ending = Assert.Single(Endings.Of(w, me.Id));
        Assert.True(ending.Good);
        Assert.DoesNotContain("{", ending.Text);
        Assert.Contains(w.Life!.Log, (entry) => entry.About.Contains(me.Id) && entry.Text.Contains(string.Format(id switch
        {
            "cook" => "taught somebody else to cook", "work" => "whole crew relies on", "mend" => "get along again", "love" => "keep their own home", "save" => "bought the house", "street" => "close friends round", "write" => "made-up story", _ => "taught somebody else what",
        })));
    }

    [Fact]
    public void AResidentGoesTheWayTheyLean()
    {
        string Way(double sociability)
        {
            var w = Lane();
            var nia = P(w, "nia");
            nia.Traits.Sociability = sociability;
            ToTheTurning(w, nia, "street", 0, 1);
            return Held(nia, "street").Path!;
        }
        Assert.Equal(("b", "a"), (Way(0.05), Way(0.98)));
    }

    [Fact]
    public void NobodyTakesAWayForThePlayer()
    {
        // (Which way it went could not be taken back, and after two days it was gone without a word.)
        var w = AtATurning(out var me);
        w.Clock.Day += 30;
        Assert.False(LifeGoals.Check(w, P(w, me)));
        Assert.Null(Held(P(w, me), "mind").Path);
        Assert.Equal(LifeGoals.UNHURRIED, Director.Waiting(w)!.By);
    }

    /// <summary>Mira has come to a turning in what she set her heart on.</summary>
    internal static World AtATurning(out string me)
    {
        var w = Lane();
        me = "mira";
        ToTheTurning(w, P(w, me), "mind", 0, 1);
        return w;
    }

    [Fact]
    public void ABookWithTheLaneInItIsReadByTheLane()
    {
        var w = Lane();
        var mira = P(w, "mira");
        ToTheTurning(w, mira, "write", 0, 1);
        LifeGoals.Turn(w, mira, "a");
        mira.Life!.Goals!.WriteDays = 7;
        Learn(mira, "writing", 85);
        while (LifeGoals.Check(w, mira)) { }
        Assert.NotNull(Held(mira, "write").Finished);
        var said = w.Agents.Where((a) => a.Id != "mira").Select((a) => a.Memory.Single((m) => m.Kind == "story" && m.About == "mira")).ToList();
        Assert.Contains(said, (m) => m.Slant > 0);
        Assert.Contains(said, (m) => m.Slant < 0);
    }

    public static IEnumerable<object[]> Losses() => new[] { "work", "love", "friend", "mend", "save" }.Select((id) => new object[] { id });

    [Theory]
    [MemberData(nameof(Losses))]
    public void SomeAreLostAndThatIsRememberedToo(string id)
    {
        var w = Lane();
        var me = P(w, id == "love" ? "nia" : "mira");
        foreach (var agent in w.Agents) agent.Role = agent.Id == me.Id ? "player" : "resident";
        var other = P(w, "ren");
        if (id == "mend") Like(w, me, other, ("resentment", 40));
        if (id == "love") { Like(w, me, other, ("attraction", 60), ("friendship", 50)); Life.Couple(w, me, other, "dating"); }
        var key = id is "love" or "friend" or "mend" ? $"{id}:ren" : id;
        Assert.True(LifeGoals.Choose(w, me, key));
        if (id is "love" or "save") Held(me, key).Done.Add(0);
        switch (id)
        {
            case "work": w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Employments = h.Employments.Where((job) => job.CharacterId != me.Id).ToList() }).ToList() }; break;
            case "love": Life.BondOf(w, me.Id, "ren")!.Romance = "ex"; break;
            case "friend": Bond(w, me.Id, "ren").Feud = "rivals"; break;
            case "mend": Like(w, me, other, ("resentment", 90)); Bond(w, me.Id, "ren").Feud = "enemies"; w.Clock.Day += 9; break;
            case "save": w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h.Id == me.HouseholdId ? h with { Arrears = 12 } : h).ToList() }; break;
        }
        Assert.False(LifeGoals.Check(w, me));
        Assert.Null(LifeGoals.Current(me));
        Assert.NotNull(Held(me, key).Failed);
        Assert.Null(Held(me, key).Finished);
        Assert.Contains(me.Memory, (m) => m.Kind == "goal_lost" && m.Slant < 0);
        Assert.False(Assert.Single(Endings.Of(w, me.Id)).Good);
        Assert.Contains(w.Life!.Journal!.Today, (entry) => entry.Kind == "goal_lost");
        // Not again for a good while; and then from the beginning.
        Assert.False(LifeGoals.Choose(w, me, key));
        Assert.DoesNotContain(LifeGoals.Suggest(w, me), (offer) => offer.Key == key);
        var read = Copy(w);
        Assert.NotNull(Held(P(read, me.Id), key).Failed);
        w.Clock.Day += 21;
        Assert.True(LifeGoals.Choose(w, me, key));
        Assert.Empty(Held(me, key).Done);
        Assert.Null(Held(me, key).Failed);
    }

    static PairBond Bond(World w, string a, string b)
    {
        if (Life.BondOf(w, a, b) is { } had) return had;
        var (lo, hi) = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
        w.Life!.Bonds.Add(new PairBond { A = lo, B = hi });
        return w.Life.Bonds[^1];
    }

    [Fact]
    public void AnEndingIsToldAgainNowAndThen()
    {
        var w = Lane();
        var nia = P(w, "nia");
        foreach (var other in w.Agents) if (other.Id != "nia") Like(w, nia, other, ("familiarity", 40));
        Assert.True(LifeGoals.Choose(w, nia, "listen"));
        Held(nia, "listen").Done.AddRange(new double[] { 0, 1, 2 });
        Learn(nia, "charisma", 65);
        Assert.True(LifeGoals.Check(w, nia));
        Assert.Contains(Endings.Of(w, "nia"), (ending) => ending.Text == "how Nia became the one everybody confides in");
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var from = w.Clock.Day;
        while (w.Clock.Day < from + 26 && w.Life!.Story!.Endings[0].Told == null) SimLoop.Simulate(w, 30);
        var told = w.Life!.Story!.Endings.First((ending) => ending.Who == "nia").Told;
        Assert.NotNull(told);
        Assert.True(told - from >= 6);
        Assert.Contains(w.Life.Log, (entry) => entry.Text.Contains("everybody confides in"));
    }

    [Fact]
    public void AGoalFromBeforeItForkedIsGoneOnWithAsItWas()
    {
        var w = Lane();
        var mira = P(w, "mira");
        LifeGoals.Choose(w, mira, "cook");
        Held(mira, "cook").Done.AddRange(new double[] { 0, 2 });
        var read = P(Copy(w), "mira");
        Assert.Equal("a", Held(read, "cook").Path);
    }
}
