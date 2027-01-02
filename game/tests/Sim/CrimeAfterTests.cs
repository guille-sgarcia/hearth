using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>What follows the deed (core/Sim/Crime: After, Flight, Hearings, Mourning): what the player may do, going for good, who comes to the hearing, and the lane that has to live with it.</summary>
public class CrimeAfterTests
{
    readonly ITestOutputHelper output;
    public CrimeAfterTests(ITestOutputHelper output) => this.output = output;

    const string DOER = CrimePathTests.DOER, TARGET = CrimePathTests.TARGET, TOWN = Crime.TOWN;
    static Agent P(World world, string id) => CrimeSample.P(world, id);
    static CrimeState S(World world) => world.Life!.Crime!;

    /// <summary>The player's person has done it, and the police know that it was done.</summary>
    static (World World, Case Case, Agent Me) Done(bool known = true, string kind = "killing", Func<World, bool>? also = null)
    {
        var (world, plan) = CrimeDeedTests.Going(kind, player: DOER, also: also);
        Plots.End(world, plan, kind);
        SocialModel.EnsureSociety(world);
        var item = S(world).Cases[0];
        if (known && item.State == "hidden") Crime.Reported(world, item, null);
        S(world).Calm = double.MaxValue;
        return (world, item, P(world, DOER));
    }

    static void Put(World world, string id, double x, double z, double yaw = 0)
    {
        var agent = P(world, id);
        Actions.CancelAction(world, agent);
        (agent.X, agent.Z, agent.Story, agent.Yaw, agent.Needs.Hunger, agent.Needs.Energy) = (x, z, 0, yaw, 90, 90);
    }

    static void Minutes(World world, int minutes)
    {
        for (var i = 0; i < minutes; i++) { world.Clock.Minute += 1; After.Minute(world, S(world), Life.Now(world)); }
    }

    // ---- what the player may do

    [Fact]
    public void TheCardIsTheirsAloneAndSaysNothingOfWhatIsLeft()
    {
        var (world, item, me) = Done();
        var card = After.Of(world, me)!;
        output.WriteLine($"{card.Title} | {card.Cause} | {card.Text}\n" + string.Join("\n", card.Choices.Select((choice) => $"{choice.Id} {choice.To}: {choice.Label} ({choice.Hint}) {choice.Not}")));
        Assert.Equal(new[] { "clean", "burn", "confess", "flee" }, card.Choices.Select((choice) => choice.Id).Where((id) => id is "clean" or "burn" or "confess" or "flee"));
        foreach (var clue in S(world).Clues) Assert.DoesNotContain(clue.Text, card.Text + string.Join(" ", card.Choices.Select((choice) => choice.Hint)));
        // Nobody else has one, and with nothing done there is none.
        Assert.Null(After.Of(world, P(world, "nia")));
        CrimePathTests.MakePlayer(world, "nia");
        Assert.Null(After.Of(world, P(world, "nia")));
        Assert.NotNull(After.Do(world, P(world, "nia"), "clean"));
    }

    [Fact]
    public void GoingBackPutsSomeOfItStraightAndWhoeverSeesThemRemembers()
    {
        var (world, item, me) = Done();
        foreach (var other in world.Agents.ToList()) if (other.Id != DOER) Put(world, other.Id, -30, 7 + 0.7 * world.Agents.IndexOf(other));
        for (var i = 0; i < 12; i++) Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "print", Shows = "chance", Strength = 0.5, Text = $"A print {i}", Points = DOER, Maker = DOER, Source = "deed", Place = item.Place, Spot = $"{item.Place}/ground" });
        Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "print", Shows = "chance", Strength = 0.5, Text = "Another's print", Points = "ren", Maker = "ren", Source = "stay", Place = item.Place, Spot = $"{item.Place}/ground" });
        int There() => S(world).Clues.Count((clue) => clue.CaseId == item.Id && clue.State == "there" && clue.Holder == null && clue.Maker == DOER && clue.Place == item.Place);
        var before = There();
        Put(world, DOER, item.X, item.Z);
        Put(world, "nia", item.X + 2, item.Z, -Math.PI / 2);
        Assert.Null(After.Do(world, me, "clean"));
        Assert.Equal("One thing at a time", After.Do(world, me, "burn"));
        Minutes(world, 14);
        Assert.Null(item.Errand);
        Assert.InRange(There(), 1, before - 3);
        Assert.All(S(world).Clues.Where((clue) => clue.State == "cleaned"), (clue) => Assert.Equal(DOER, clue.Maker));
        var saw = Assert.Single(S(world).Clues, (clue) => clue.Source == "back");
        Assert.Equal(("nia", DOER), (saw.Holder, saw.Points));
        Assert.DoesNotContain(Detecting.Clashes(world, item.Id), (clash) => clash.ClueId == saw.Id);
    }

    [Fact]
    public void AnOrderBeatsTheErrandAndItLapses()
    {
        var (world, item, me) = Done();
        Put(world, DOER, item.X + 14, item.Z - 9);
        Assert.Null(After.Do(world, me, "clean"));
        Actions.CancelAction(world, me);
        Assert.True(Actions.QueueWalk(world, me, 0, -6, 0).Ok);
        CrimePathTests.Play(world, 0.02);
        Assert.Contains(Channels.RunningActivities(me), (action) => action.Type == "go");
        Actions.StopAction(world, me);
        (me.X, me.Z) = (0, -6);
        Minutes(world, 1000);
        Assert.Null(item.Errand);
        Assert.False(item.Done?.ContainsKey("clean") == true);
    }

    [Fact]
    public void SomebodyElsesThingTakesAQuarrelOfTheirsAndADoorOneHasBeenThrough()
    {
        var (world, item, me) = Done();
        item.Rows = null;
        Assert.DoesNotContain(After.Of(world, me)!.Choices, (choice) => choice.Id == "plant");
        item.Rows = new() { "ren" };
        Assert.DoesNotContain(After.Of(world, me)!.Choices, (choice) => choice.Id == "plant");
        Life.Remember(world, me, "visited", "Ren made me welcome", "ren", 0.4, 40);
        Assert.Equal("ren", Assert.Single(After.Of(world, me)!.Choices, (choice) => choice.Id == "plant").To);
        Assert.NotNull(After.Do(world, me, "plant", "nia"));
        Put(world, DOER, item.X, item.Z);
        Assert.Null(After.Do(world, me, "plant", "ren"));
        Minutes(world, 14);
        var glove = Assert.Single(S(world).Clues, (clue) => clue.Planted == true);
        Assert.Equal(("ren", DOER), (glove.Points, glove.Maker));
        // To the police it is a glove like any other.
        foreach (var spot in Detecting.Spots(world, item.Id)) Detecting.Search(world, item.Id, spot.Id, TOWN, 240, 1);
        var found = Crime.File(world, item.Id)!.Clues.Single((clue) => clue.Id == glove.Id);
        Assert.Null(found.Points);
        Assert.Equal("ren", Detecting.ReadInLab(world, glove.Id, TOWN)!.Points);
        Assert.DoesNotContain("lanted", System.Text.Json.JsonSerializer.Serialize(Crime.File(world, item.Id)));
    }

    [Theory]
    [InlineData("pay")]
    [InlineData("refuse")]
    [InlineData(null)]
    public void WhoSawAsksAndIsAnswered(string? answer)
    {
        var told = 0;
        for (var n = 0; n < 12; n++)
        {
            var (world, item, me) = Done();
            foreach (var clue in S(world).Clues.Where((clue) => clue.Holder != null)) clue.State = "faded";
            var witness = new[] { "nia", "ren", "tess", "jonah", "adele", "soren" }[n % 6];
            Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "seen", Shows = "chance", Strength = 0.7, Text = "I saw Maren", Points = DOER, Maker = DOER, Holder = witness, Source = "sight" });
            Life.Spend(world, me, -100);
            var (mine, theirs) = (Life.PurseOf(world, me), Life.PurseOf(world, P(world, witness)));
            After.Press(world, item, P(world, witness), Life.Now(world));
            var card = After.Waiting(world)!;
            Assert.Equal(new[] { "pay", "refuse" }, card.Choices.Select((choice) => choice.Id));
            Assert.True(card.By.Length > 0 && card.Until > Life.Now(world));
            if (answer == null) { world.Clock.Day += 2; Minutes(world, 1); }
            else Assert.Null(After.Do(world, me, answer));
            Assert.Null(After.Waiting(world));
            var said = S(world).Clues.Exists((clue) => clue.Holder == witness && clue.State == "found");
            if (answer == "pay")
            {
                Assert.False(said);
                Assert.Equal((mine - Aftermath.HUSH_PRICE, witness), (Life.PurseOf(world, me), item.Hush));
                if (P(world, witness).HouseholdId != me.HouseholdId) Assert.Equal(theirs + Aftermath.HUSH_PRICE, Life.PurseOf(world, P(world, witness)));
            }
            else if (said) told++;
        }
        if (answer != "pay") Assert.InRange(told, 4, 12);
    }

    [Fact]
    public void AFriendCarriesItOrCannot()
    {
        var (kept, went) = (0, 0);
        foreach (var fond in new[] { 100, 55 })
            foreach (var friend in new[] { "nia", "tess", "ren", "soren", "adele", "jonah" })
            {
                var (world, item, me) = Done();
                item.Guilt = 80;
                var row = SocialModel.Feelings(world, friend, DOER);
                (row.Friendship, row.Closeness, row.Resentment) = (fond, fond, 0);
                P(world, friend).Memory.RemoveAll((memory) => memory.Kind == "grief");
                Put(world, DOER, 0, -6);
                Put(world, friend, 9, -6);
                Assert.Contains("first", After.Do(world, me, "tell", friend));
                Put(world, friend, 1.5, -6);
                Assert.Null(After.Do(world, me, "tell", friend));
                Assert.Equal(58, item.Guilt);
                var clue = Assert.Single(S(world).Clues, (row) => row.Source == "told");
                if (clue.State == "found") went++; else kept++;
                Assert.True(SocialStories.PrivateMemory(P(world, friend).Memory.Last((memory) => memory.Kind == "dark_told")));
                Assert.NotNull(After.Do(world, me, "tell", friend));
            }
        output.WriteLine($"kept {kept}, went to the police {went}");
        Assert.True(kept > went && went > 0);
    }

    // ---- gone

    [Fact]
    public void WhoLeavesIsAwayAndAliveAndPlayGoesOn()
    {
        var (world, item, me) = Done();
        var purse = world.Agents.Count;
        Assert.Null(After.Do(world, me, "flee"));
        Assert.Equal(purse - 1, world.Agents.Count);
        Assert.Single(world.Agents, (agent) => agent.Role == "player" && Grown.Is(agent));
        var person = Family.PersonOf(world, DOER)!;
        Assert.Equal((null, world.Clock.Day), (person.Died, person.Left!.Value));
        Assert.Equal(("closed", true), (item.State, item.Fled));
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "grief" && memory.About == DOER));
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_fled"));
        Assert.Contains(Crime.EventsSince(world, 0), (row) => row.Kind == "fled");
        var text = SaveFormat.SaveWorld(world, "x");
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), "x")));
        CrimePathTests.Play(world, 1);
    }

    [Fact]
    public void NobodyLeavesAChildWhoHasOnlyThem()
    {
        var (world, _, me) = Done();
        var child = P(world, "ren");
        Life.Relocate(world, child, me.HouseholdId);
        (child.AgeYears, child.Life!.Stage) = (8, "child");
        Assert.Contains("child", After.Do(world, me, "flee"));
        Assert.Contains(world.Agents, (agent) => agent.Id == DOER);
    }

    [Fact]
    public void GoingFreesWhoeverSatForIt()
    {
        var (world, item, me) = Done();
        foreach (var shows in new[] { "motive", "chance", "means" }) Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "print", Shows = shows, Strength = 0.95, Text = shows, Points = "ren", Maker = "ren", Source = "test", Place = "cinder-green", Spot = "cinder-green/ground" });
        Detecting.Search(world, item.Id, "cinder-green/ground", TOWN, 240, 1);
        Detecting.Name(world, item.Id, "ren", TOWN);
        Assert.NotNull(Law.Arrest(world, item.Id, "ren", TOWN).Custody);
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.True(Law.Kept(world, "ren"));
        Assert.Contains("sits for it", After.Of(world, me)!.Cause);
        Assert.Null(After.Do(world, me, "flee"));
        Assert.False(Law.Kept(world, "ren"));
        Assert.True(item.PutRight);
        Assert.Equal("closed", item.State);
    }

    // ---- the hearing

    [Fact]
    public void ThoseWhoCareComeToTheHearing()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        CrimePathTests.MakePlayer(world, "jonah");
        var item = CrimeSample.Stage(world);
        foreach (var clue in S(world).Clues) (clue.State, clue.Read) = ("found", true);
        Detecting.Name(world, item.Id, DOER, TOWN);
        // (Nia is off that day, and very fond of him; so is Ren, who has to work.)
        foreach (var id in new[] { "nia", "ren" }) SocialModel.Feelings(world, id, TARGET).Friendship = 100;
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
        P(world, "nia").Life!.OffDay = world.Clock.Day + 1;
        CrimePathTests.Play(world, 2, () => item.State != "charged");
        Assert.True(item.Hearing!.Guilty);
        output.WriteLine("came: " + string.Join(" ", item.Hearing.Came!));
        Assert.Contains("nia", item.Hearing.Came!);
        Assert.DoesNotContain("ren", item.Hearing.Came!);
        Assert.Null(item.Hearing.Goers);
        Assert.Contains(P(world, "nia").Memory, (memory) => memory.Kind == "dark_hearing");
    }

    /// <summary>Let go is let go: out of the cell, home, and back at work and in their day, for good.</summary>
    [Fact]
    public void WhoeverIsAcquittedGoesHomeAndBackToTheirLife()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        CrimePathTests.MakePlayer(world, "jonah");
        var item = CrimeSample.Stage(world);
        Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1);
        Detecting.Name(world, item.Id, DOER, TOWN);
        item.Lead = "jonah";
        var job = Life.JobStep(world, DOER);
        var home = P(world, DOER).HouseholdId;
        Assert.True(job >= 0);
        var custody = Law.Arrest(world, item.Id, DOER, TOWN).Custody!;
        CrimePathTests.Play(world, 0.3, () => custody.Inside == true);
        Assert.Equal(Station.Id, Trail.PlaceOf(P(world, DOER)));
        CrimePathTests.Play(world, 2, () => custody.State == "over");
        Assert.Equal("acquitted", custody.Ended);
        Assert.False(Law.Kept(world, DOER));
        // (Left alone from here: a constable who finds more may charge her on that, and that is another matter.)
        Assert.True(Crime.Close(world, item.Id, TOWN));
        Assert.Null(Law.CustodyOf(world, DOER));
        Assert.NotNull(Jail.Do(world, P(world, DOER), "quiet"));
        var (atHome, slept, ate, worked, back) = (false, false, false, 0, 0);
        double day = -1;
        CrimePathTests.Play(world, 6, null, (w) =>
        {
            var me = P(w, DOER);
            Assert.False(Law.Kept(w, DOER));
            if (Trail.PlaceOf(me) == me.HomeChunkId) atHome = true;
            if (Trail.PlaceOf(me) == Station.Id && me.Action?.Label is Jail.SITTING or Jail.ASLEEP) back++;
            slept |= me.Action?.Verb == "sleep" && Trail.PlaceOf(me) == me.HomeChunkId;
            ate |= me.Action?.Verb == "eat";
            if (me.Action is { Type: "shift" } && day != w.Clock.Day) { day = w.Clock.Day; worked++; }
        });
        output.WriteLine($"home {atHome} slept {slept} ate {ate} days at work {worked}");
        Assert.True(atHome && slept && ate && worked >= 3 && back == 0);
        // (Their old place, or a better one: the lane's stories may see to that in a week.)
        Assert.True(Life.JobStep(world, DOER) >= job);
        Assert.Equal(home, P(world, DOER).HouseholdId);
    }

    /// <summary>What there is to lose is said before the charge, and only said.</summary>
    [Fact]
    public void TheRiskOfAChargeIsShownBeforeIt()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1);
        Detecting.Name(world, item.Id, DOER, TOWN);
        IReadOnlyList<string> Risks() => Crime.File(world, item.Id)!.Suspects.Single().Risks;
        Assert.Contains("Only one witness, not checked", Risks());
        Assert.Contains("Nobody has asked where they were", Risks());
        Assert.Null(Law.MayArrest(world, item.Id, DOER, TOWN));
        Detecting.Ask(world, item.Id, CrimeSample.HEARER, TOWN, "heard", "calm", 1);
        Detecting.Ask(world, item.Id, DOER, TOWN, "where", "calm", 1);
        Assert.DoesNotContain("Only one witness, not checked", Risks());
        Assert.DoesNotContain(Risks(), (line) => line.Contains("Nobody", StringComparison.Ordinal));
        foreach (var spot in Detecting.Spots(world, item.Id)) Detecting.Search(world, item.Id, spot.Id, TOWN, 240, 1);
        foreach (var clue in Crime.File(world, item.Id)!.Clues) Detecting.ReadInLab(world, clue.Id, TOWN);
        Assert.Empty(Risks());
    }

    /// <summary>A resident nobody has come for may go for good, weeks after it; never sooner, and never from a child who has only them.</summary>
    [Fact]
    public void ItMayDriveSomebodyAwayInTheEnd()
    {
        var gone = 0;
        for (var n = 0; n < 8; n++)
        {
            var (world, item, _) = Done();
            CrimePathTests.MakePlayer(world, "jonah");
            (item.Lead, item.Guilt, item.Id) = ("jonah", 60, $"c{n + 50}");
            var night = 0;
            for (var day = 1; day <= 50 && item.Fled != true; day++)
            {
                world.Clock.Day += 1;
                world.Clock.Minute = 10 * 60;
                item.Guilt = 60;
                (item.State, item.Stirred) = ("open", Life.Now(world));
                item.Statements.RemoveAll((said) => said.Topic == "confess");
                Aftermath.HalfHour(world, S(world), Life.Now(world));
                night = day;
            }
            if (item.Fled != true) continue;
            gone++;
            Assert.True(night >= 16, $"after {night}");
            Assert.DoesNotContain(world.Agents, (agent) => agent.Id == DOER);
        }
        Assert.InRange(gone, 1, 8);
    }

    // ---- the lane that lives with it

    [Fact]
    public void ThePrisonerKeepsTheirOwnHome()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        var home = P(world, DOER).HouseholdId;
        var child = P(world, "ren");
        Life.Relocate(world, child, home);
        (child.AgeYears, child.Life!.Stage) = (9, "child");
        var item = CrimeSample.Stage(world);
        foreach (var clue in S(world).Clues) (clue.State, clue.Read) = ("found", true);
        Detecting.Name(world, item.Id, DOER, TOWN);
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
        Assert.NotEqual(home, child.HouseholdId);
        Assert.Equal(home, P(world, DOER).HouseholdId);
        Assert.Contains(world.Households, (one) => one.Id == home);
    }

    [Fact]
    public void GriefWaitsForSomebodyToAnswerAndThenLightens()
    {
        var (world, item, _) = Done(known: false);
        CrimePathTests.MakePlayer(world, "jonah");
        CrimePathTests.Play(world, 1, () => S(world).Bodies.Count == 0);
        var nia = P(world, "nia");
        var grief = Life.Remember(world, nia, "grief", "Hugo is gone", TARGET, -0.95, 90, 0.004);
        item.Lead = "mira";
        world.Clock.Day += 3;
        Mourning.Morning(world, S(world), item, Life.Now(world));
        Assert.Contains(nia.Life!.Moodlets, (moodlet) => moodlet.Id == "dark:justice");
        Mourning.Answered(world, item);
        Assert.DoesNotContain(nia.Life.Moodlets, (moodlet) => moodlet.Id == "dark:justice");
        Assert.Equal(76, grief.Weight);
    }

    [Fact]
    public void TheHouseIsShunnedForAWhileAndWhoeverMovesInHasBeenTold()
    {
        var (world, item, _) = Done(known: false);
        CrimePathTests.Play(world, 1, () => S(world).Bodies.Count == 0);
        Assert.Equal(item.Place, item.House);
        Assert.True(Mourning.Shunned(world, item.House!));
        Assert.False(Mourning.Shunned(world, "maple-house"));
        world.Clock.Day += 8;
        Assert.False(Mourning.Shunned(world, item.House!));
        var made = Lodging.Found(world, item.House!, 24);
        var nia = P(world, "nia");
        Life.Relocate(world, nia, made.Id);
        Family.PersonOf(world, "nia")!.Came = world.Clock.Day;
        Mourning.Morning(world, S(world), item, Life.Now(world));
        Assert.Contains("Hugo", nia.Memory.Single((memory) => memory.Kind == "dark_house").Text);
    }

    [Fact]
    public void OutAgainTheLaneComesRoundButNotAllOfIt()
    {
        var world = CrimeSample.Lane();
        Crime.SetDark(world, "everyone");
        var item = CrimeSample.Stage(world);
        foreach (var clue in S(world).Clues) (clue.State, clue.Read) = ("found", true);
        Detecting.Name(world, item.Id, DOER, TOWN);
        var custody = Law.Arrest(world, item.Id, DOER, TOWN).Custody!;
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.True(Mourning.Marked(world, P(world, DOER)));
        Assert.Contains(Repute.Of(world, DOER), (said) => said.Id == "jailed");
        world.Clock.Day += custody.Days;
        Crime.Tick(world);
        Assert.Equal("parole", custody.State);
        var never = P(world, "nia").Memory.Last((memory) => memory.Kind == "dark_convicted");
        never.Fade = 0;
        foreach (var id in new[] { "nia", "ren" }) (SocialModel.Feelings(world, id, DOER).Trust, SocialModel.Feelings(world, id, DOER).Resentment) = (5, 60);
        for (var i = 0; i < 8; i++) { world.Clock.Day += 1; Jail.Noon(world, S(world), Life.Now(world)); }
        Assert.True(SocialModel.Feelings(world, "ren", DOER).Trust > 5 && SocialModel.Feelings(world, "ren", DOER).Resentment < 60);
        Assert.InRange(SocialModel.Feelings(world, "nia", DOER).Resentment, 60, 62);
        // And work is seldom to be had.
        var given = 0;
        for (var i = 0; i < 60; i++) { world.Clock.Day += 1; if (!Mourning.TurnedDown(world, P(world, DOER))) given++; }
        Assert.InRange(given, 4, 24);
    }

    [Fact]
    public void WhatIsToldIsSaidAsItIs()
    {
        foreach (var kind in new[] { "dark_convicted", "dark_attack", "dark_saw", "dark_manner", "dark_acquitted", "dark_visit", "jail_letter" })
        {
            var line = Mourning.Phrase(kind, "Nia", "Maren")!;
            Assert.Contains("Nia", line);
            Assert.Contains("Maren", line);
        }
        foreach (var kind in new[] { "dark_hush", "dark_told", "dark_slip", "dark_did" }) Assert.True(SocialStories.PrivateMemory(new Memory { Kind = kind, Text = "x" }));
    }

    [Fact]
    public void OffTakesAllOfThisBackToo()
    {
        var (world, item, me) = Done();
        Put(world, DOER, item.X, item.Z);
        Assert.Null(After.Do(world, me, "clean"));
        Crime.SetDark(world, "off");
        Assert.Null(After.Of(world, me));
        CrimePathTests.Play(world, 0.3);
        var text = SaveFormat.SaveWorld(world, "x");
        foreach (var word in new[] { "dark_", "dark:", "\"kind\":\"dark\"" }) Assert.DoesNotContain(word, text);
    }

    // ---- a game that is loaded goes on like the one that kept running

    [Fact]
    public void WhatNamesSomebodyWhoHasGoneIsLetGoAtOnce()
    {
        var world = Worlds.CreateLane(5);
        Life.Ensure(world);
        var works = world.Life!.Works ??= new WorksState();
        var gone = world.Agents.First((agent) => agent.Role != "player" && Grown.Is(agent) && Family.GrownAt(world, agent.HouseholdId).Count > 1);
        var other = world.Agents.First((agent) => agent.Id != gone.Id && Grown.Is(agent));
        works.Made.Add(new Made { Id = "m-gone", Kind = "basket", Label = "A basket", By = gone.Id, Quality = 0.5, Day = 1 });
        works.Made.Add(new Made { Id = "m-here", Kind = "basket", Label = "A basket", By = other.Id, Quality = 0.5, Day = 1 });
        works.Sittings[gone.Id] = 1;
        Passing.Die(world, gone);
        Assert.Equal(new[] { "m-here" }, works.Made.Select((made) => made.Id));
        Assert.False(works.Sittings.ContainsKey(gone.Id));
        var text = SaveFormat.SaveWorld(world, "x");
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text)!, "x")));
    }
}
