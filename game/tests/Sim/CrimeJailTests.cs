using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>Custody in the world (core/Sim/Crime/Jail): truly in the cell, looked after, visited; what they leave behind; the way out and life after.</summary>
public class CrimeJailTests
{
    readonly ITestOutputHelper output;
    public CrimeJailTests(ITestOutputHelper output) => this.output = output;

    const string TOWN = Crime.TOWN, DOER = CrimeSample.DOER, VICTIM = CrimeSample.VICTIM;
    static Agent P(World world, string id) => CrimeSample.P(world, id);

    /// <summary>Maren arrested for it, with everything found that there is.</summary>
    static (World World, Case Case, Custody Custody) Arrested(string kind = "attempt", string who = DOER, Action<World>? first = null, string? player = null)
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        if (player != null) CrimePathTests.MakePlayer(world, player);
        first?.Invoke(world);
        var item = CrimeSample.Stage(world, kind);
        foreach (var spot in Detecting.Spots(world, item.Id)) Detecting.Search(world, item.Id, spot.Id, TOWN, 120, 1);
        foreach (var clue in Crime.File(world, item.Id)!.Clues) Detecting.ReadInLab(world, clue.Id, TOWN);
        Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1);
        Detecting.Ask(world, item.Id, CrimeSample.HEARER, TOWN, "heard", "calm", 1);
        foreach (var clue in world.Life!.Crime!.Clues) clue.Points = who;
        Assert.Null(Detecting.Name(world, item.Id, who, TOWN));
        var arrest = Law.Arrest(world, item.Id, who, TOWN);
        Assert.True(arrest.Custody != null, arrest.Refused);
        return (world, item, arrest.Custody!);
    }

    static void Play(World world, double days, Func<bool>? until = null, Action<World>? each = null) => CrimePathTests.Play(world, days, until, each);

    [Fact]
    public void TheyAreInTheCellAndNowhereElseAndWantForNothing()
    {
        var (world, item, custody) = Arrested();
        Play(world, 0.1, () => custody.Inside == true);
        Assert.True(custody.Inside);
        var cell = Station.Cells(world)[0];
        double far = 0, low = 100;
        var asleep = false;
        Play(world, 4, null, (w) =>
        {
            var me = P(w, DOER);
            far = Math.Max(far, Math.Abs(me.X - cell.X) + Math.Abs(me.Z - cell.Z));
            low = Math.Min(low, Math.Min(me.Needs.Hunger, me.Needs.Energy));
            asleep |= SocialModel.PostureOf(me) == "sleep";
            Assert.NotEqual("shift", me.Action?.Type);
            Assert.DoesNotContain(w.Agents, (other) => other.Action?.Next is { Type: "talk", PartnerId: DOER });
        });
        output.WriteLine($"at most {far:0.0} m from the bench, lowest need {low:0}");
        Assert.True(far < 3 && low > 18 && asleep);
        Assert.Equal("jail", custody.State);
        Assert.NotNull(Jail.Card(world, DOER));
        // Saved in the middle of it, it goes on.
        var text = SaveFormat.SaveWorld(world, "x");
        var back = SaveFormat.LoadWorld(text);
        Play(back, 0.2);
        Assert.True(Law.Kept(back, DOER));
        Assert.Equal(custody.Cell, Law.CustodyOf(back, DOER)!.Cell);
    }

    [Fact]
    public void TwoInJailHaveACellEach()
    {
        var (world, item, custody) = Arrested();
        var other = Crime.Happened(world, "theft", "ellison-stall", 101, 5, 0, null, "ren");
        Crime.Report(world, other.Id, "nia");
        foreach (var shows in new[] { "motive", "chance", "means" }) Crime.Leave(world, new Clue { CaseId = other.Id, Kind = "print", Shows = shows, Strength = 0.9, Text = shows, Points = "ren", Maker = "ren", Source = "test", Place = "ellison-stall", Spot = "ellison-stall/ground" });
        Detecting.Search(world, other.Id, "ellison-stall/ground", TOWN, 240, 1);
        Detecting.Name(world, other.Id, "ren", TOWN);
        Assert.NotNull(Law.Arrest(world, other.Id, "ren", TOWN).Custody);
        Play(world, 0.3);
        Assert.True(Sight.Gap(P(world, DOER), P(world, "ren")) > 2.5);
    }

    [Fact]
    public void GoodConductLetsThemOutEarlyOnParoleAndTheyGoHome()
    {
        var (world, item, custody) = Arrested(first: (w) => P(w, DOER).Traits.Diligence = 0.9);
        CrimeMotiveTests.Nature(world, DOER, "bookish");
        Play(world, 9, () => custody.State == "parole");
        output.WriteLine($"{custody.State} on day {world.Clock.Day}, conduct {custody.Conduct}, early {custody.Early}");
        Assert.Equal("parole", custody.State);
        Assert.True(custody.Early);
        var served = (Life.Now(world) - custody.Jailed!.Value) / 1440;
        Assert.InRange(served, custody.Days * Jail.PART, custody.Days - 1);
        Assert.False(Law.Kept(world, DOER));
        Play(world, 1);
        Assert.NotEqual(Station.Id, Trail.PlaceOf(P(world, DOER)));
        Assert.True(P(world, DOER).Action?.Label is not (Jail.SITTING or Jail.ASLEEP));
    }

    [Fact]
    public void TroubleKeepsThemInToTheEnd()
    {
        var (world, _, custody) = Arrested(player: DOER);
        Play(world, 1.5, () => custody.State == "jail");
        Assert.Null(Jail.Do(world, P(world, DOER), "trouble"));
        for (var i = 0; i < 9; i++) Jail.Noon(world, world.Life!.Crime!, custody.Jailed!.Value + (i + 1) * 1440);
        Assert.True(custody.Conduct < 0 && custody.Early != true && custody.State == "jail");
    }

    [Theory]
    [InlineData("attempt", true)]
    [InlineData("killing", false)]
    public void ChildrenAreLookedAfterAndComeHomeButNotToAKiller(string kind, bool home)
    {
        var (world, item, custody) = Arrested(kind, first: (w) =>
        {
            var child = P(w, "ren");
            Life.Relocate(w, child, P(w, DOER).HouseholdId);
            (child.AgeYears, child.Life!.Stage) = (9, "child");
        });
        var kept = P(world, DOER).HouseholdId;
        var child = P(world, "ren");
        Assert.NotEqual(kept, child.HouseholdId);
        Assert.NotEmpty(Family.GrownAt(world, child.HouseholdId));
        Assert.Equal(new[] { "ren" }, custody.Children);
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.Equal("jail", custody.State);
        world.Clock.Day += custody.Days;
        Crime.Tick(world);
        Assert.Equal("parole", custody.State);
        Assert.Equal(home, child.HouseholdId == kept);
    }

    [Fact]
    public void AnInfantIsMindedAtHomeUntilTheHearing()
    {
        var (world, _, custody) = Arrested(first: w => Expect.Give(w, DOER, null, 1, "Kit"));
        var home = P(world, DOER).HouseholdId;
        var minder = world.Life!.Family!.Minding![home].Stand;
        Assert.NotNull(minder);
        Assert.False(Law.Kept(world, minder));
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Care.Tick(world, world.Clock.Minute, 1);
        var infant = Assert.Single(Family.InfantsAt(world, home));
        Assert.Equal(minder, infant.StaysWith);
        Assert.Equal(0, infant.Missed);
        Assert.True(Law.Release(world, custody.Id, TOWN, false));
        Assert.Null(world.Life!.Family!.Minding![home].Stand);
        Assert.Null(infant.StaysWith);
        Assert.Equal(home, infant.HouseholdId);
    }

    [Fact]
    public void AnotherParentAtHomeKeepsThem()
    {
        var (world, _, custody) = Arrested(first: (w) =>
        {
            foreach (var id in new[] { "ren", "adele" }) Life.Relocate(w, P(w, id), P(w, DOER).HouseholdId);
            (P(w, "ren").AgeYears, P(w, "ren").Life!.Stage) = (9, "child");
        });
        Assert.Equal(P(world, DOER).HouseholdId, P(world, "ren").HouseholdId);
        Assert.Empty(custody.Children);
        // And should she go too, they are taken in at the next look.
        Life.Relocate(world, P(world, "adele"), P(world, "nia").HouseholdId);
        Jail.Noon(world, world.Life!.Crime!, Life.Now(world));
        Assert.NotEmpty(Family.GrownAt(world, P(world, "ren").HouseholdId));
    }

    [Fact]
    public void TheJobGivesNoticeAndDoesNotComeBackByItself()
    {
        var (world, _, custody) = Arrested(first: (w) => w.Town!.Costs = true);
        Assert.True(Life.JobStep(world, DOER) >= 0);
        Play(world, 5.5);
        Assert.True(Law.Kept(world, DOER));
        Assert.True(Life.JobStep(world, DOER) < 0);
        Assert.Null(P(world, DOER).Life!.LostCareer);
    }

    [Fact]
    public void ANightInACellCostsNobodyTheirJob()
    {
        var (world, item, custody) = Arrested();
        foreach (var clue in world.Life!.Crime!.Clues) clue.Strength = 0.2;
        Play(world, 1.3);
        Assert.Equal(("over", "acquitted"), (custody.State, custody.Ended));
        Assert.False(item.Hearing!.Guilty);
        Assert.True(Life.JobStep(world, DOER) >= 0);
    }

    /// <summary>Let go at the hearing: they remember it, those who love them hold it against whoever did it, and the station has lost by it.</summary>
    [Fact]
    public void AnArrestThatFailsCostsSomething()
    {
        var (world, item, custody) = Arrested();
        world.Life!.Police = new PoliceBook { Standing = 20 };
        custody.By = "soren";
        foreach (var clue in world.Life.Crime!.Clues) clue.Strength = 0.2;
        foreach (var id in new[] { DOER, "nia" }) (SocialModel.Feelings(world, id, "soren").Resentment, SocialModel.Feelings(world, id, "soren").Trust) = (10, 50);
        SocialModel.Feelings(world, "nia", DOER).Friendship = 100;
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.Equal(("over", "acquitted", "open"), (custody.State, custody.Ended, item.State));
        Assert.False(Law.Kept(world, DOER));
        Assert.Contains(P(world, DOER).Memory, (memory) => memory.Kind == "dark_acquitted" && memory.About == "soren");
        Assert.True(SocialModel.Feelings(world, DOER, "soren").Resentment > 30);
        Assert.True(SocialModel.Feelings(world, "nia", "soren").Trust < 50);
        Assert.Equal(15, world.Life.Police.Standing);
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_convicted"));
    }

    [Fact]
    public void WhoStillCaresComesToSeeThemAndLettersGoOut()
    {
        var (world, _, custody) = Arrested();
        // (Only now: somebody this fond of her would have covered for her.)
        var row = SocialModel.Feelings(world, "nia", DOER);
        (row.Friendship, row.Closeness, row.Resentment) = (100, 95, 0);
        foreach (var other in new[] { "nia" }) CrimeMotiveTests.Nature(world, other, "forgiving", "generous");
        Play(world, 6, () => custody.Seen.Count > 0);
        Assert.Equal(new[] { "nia" }, custody.Seen.Keys);
        Assert.Contains(P(world, DOER).Memory, (memory) => memory.Kind == "dark_visit" && memory.About == "nia");
        CrimePathTests.MakePlayer(world, DOER);
        custody.Wrote = null;
        Assert.Null(Jail.Do(world, P(world, DOER), "letter", "nia"));
        Assert.Contains(P(world, "nia").Memory, (memory) => memory.Kind == "dark_letter");
        Assert.NotNull(Jail.Do(world, P(world, DOER), "letter", "nia"));
        Assert.Contains(Jail.Card(world, DOER)!.Visitors, (id) => id == "nia");
    }

    [Fact]
    public void ThePlayerGoesToSeeSomebody()
    {
        var (world, _, custody) = Arrested(player: "nia");
        Play(world, 1.2, () => custody.Inside == true && world.Clock.Minute is > 1000 and < 1010);
        var me = P(world, "nia");
        Actions.CancelAction(world, me);
        (me.X, me.Z, me.Story, me.Needs.Hunger, me.Needs.Energy) = (76, -9, 0, 90, 90);
        Assert.Null(Jail.Visit(world, me, DOER));
        Play(world, 0.15, () => custody.Seen.Count > 0);
        Assert.Contains("nia", custody.Seen.Keys);
        Assert.Equal("Once a day", Jail.Visit(world, me, DOER));
    }

    [Fact]
    public void ThePlayedOneCannotWalkOutButThePlayerMayGoOn()
    {
        var (world, _, custody) = Arrested(player: DOER, first: (w) => Life.Relocate(w, P(w, "tess"), P(w, DOER).HouseholdId));
        Play(world, 0.15, () => custody.Inside == true);
        var me = P(world, DOER);
        for (var i = 0; i < 5; i++) { Actions.QueueWalk(world, me, 76, -8, 0); Play(world, 0.03); }
        Assert.Equal(Station.Id, Trail.PlaceOf(me));
        Assert.True(Jail.Card(world, DOER)!.MayGoOn);
        Assert.True(Jail.GoOn(world));
        Assert.Equal("player", P(world, "tess").Role);
        Assert.Equal("resident", me.Role);
        Assert.True(Law.Kept(world, DOER));
        Assert.False(Jail.GoOn(world));
    }

    [Fact]
    public void AFineIsTrulyPaidOrSatOut()
    {
        foreach (var rich in new[] { true, false })
        {
            var world = CrimeSample.Lane();
            var home = P(world, "ren").HouseholdId;
            var had = Life.PurseOf(world, P(world, "ren"));
            Life.Spend(world, P(world, "ren"), rich ? 0 : had);
            if (rich && had < 40) Life.Spend(world, P(world, "ren"), -60);
            had = Life.PurseOf(world, P(world, "ren"));
            var item = Crime.Happened(world, "vandalism", "cinder-green", 25, 10, 0, null, "ren", "the bench");
            Crime.Report(world, item.Id, "nia");
            foreach (var shows in new[] { "motive", "chance", "means" }) Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "print", Shows = shows, Strength = 0.9, Text = shows, Points = "ren", Maker = "ren", Source = "test", Place = "cinder-green", Spot = "cinder-green/ground" });
            Detecting.Search(world, item.Id, "cinder-green/ground", TOWN, 240, 1);
            Detecting.Name(world, item.Id, "ren", TOWN);
            var custody = Law.Arrest(world, item.Id, "ren", TOWN).Custody!;
            world.Clock.Day += 1;
            world.Clock.Minute = 11 * 60;
            Crime.Tick(world);
            Assert.Equal(rich ? "fined" : null, custody.Ended);
            Assert.Equal(rich ? had - Law.FineFor("vandalism") : had, Life.PurseOf(world, P(world, "ren")));
            Assert.Equal(rich ? "over" : "jail", custody.State);
            Assert.Equal(!rich, Law.Kept(world, "ren"));
        }
    }

    [Fact]
    public void SomeNeverForgiveAndAWrongIsPutRightButNotQuite()
    {
        var (world, item, custody) = Arrested(who: "tess", first: (w) => SocialModel.Feelings(w, "nia", VICTIM).Friendship = 100);
        CrimeMotiveTests.Nature(world, "nia", "grudge-holder");
        var before = world.Agents.Where((agent) => agent.Id != "tess").ToDictionary((agent) => agent.Id, (agent) => SocialModel.Feelings(world, agent.Id, "tess").Trust);
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.Equal("jail", custody.State);
        Assert.All(world.Agents.Where((agent) => agent.Id != "tess"), (agent) => Assert.Contains(agent.Memory, (memory) => memory.Kind == "dark_convicted" && memory.About == "tess"));
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Text.Contains("never forgive", StringComparison.Ordinal)));
        var fallen = world.Agents.Where((agent) => agent.Id != "tess").Average((agent) => SocialModel.Feelings(world, agent.Id, "tess").Trust);
        var purse = Life.PurseOf(world, P(world, "tess"));
        Assert.True(Law.Release(world, custody.Id, TOWN, true));
        Assert.False(Law.Kept(world, "tess"));
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_convicted"));
        Assert.Equal(purse + Jail.AMENDS, Life.PurseOf(world, P(world, "tess")));
        var after = world.Agents.Where((agent) => agent.Id != "tess").Average((agent) => SocialModel.Feelings(world, agent.Id, "tess").Trust);
        Assert.True(after > fallen && after < before.Values.Average(), $"{before.Values.Average():0} {fallen:0} {after:0}");
        Assert.Contains(P(world, "tess").Memory, (memory) => memory.Kind == "dark_wronged");
    }

    [Fact]
    public void TurnedOffTheyAreOutAtOnceAndNothingIsLeft()
    {
        var (world, _, custody) = Arrested();
        Play(world, 2);
        Assert.Equal("jail", custody.State);
        Crime.SetDark(world, "off");
        Assert.False(Law.Kept(world, DOER));
        Play(world, 0.3);
        Assert.NotEqual(Station.Id, Trail.PlaceOf(P(world, DOER)));
        var text = SaveFormat.SaveWorld(world, "x");
        foreach (var word in new[] { "dark_", "dark:", "\"kind\":\"dark\"", "In the cell" }) Assert.DoesNotContain(word, text);
    }
}
