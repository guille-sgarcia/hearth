using System;
using System.Collections.Generic;
using System.Linq;
using BuildLife = Hearth.Core.Sim.BuildLife;
using Occupy = Hearth.Core.Building.Occupy;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using static Hearth.Core.Tests.Sim.CrimeSample;

namespace Hearth.Core.Tests.Sim;

/// <summary>What was found by reading 513700c0: each of these failed before it was mended.</summary>
[Collection("Walk field")]
public class PrecheckTests : IDisposable
{
    const string INNOCENT = "nia";

    public PrecheckTests() => BuildLife.ResetPublished();
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Dark(string how = "everyone")
    {
        var world = Lane();
        Crime.SetDark(world, how);
        return world;
    }

    static void Blame(World world, Case item, string who, double strength = 0.85)
    {
        foreach (var shows in new[] { "motive", "chance", "means" })
        {
            var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "thing", Shows = shows, Strength = strength, Points = who, Maker = item.Doer, Source = "test", Text = $"A thing of {who}'s", Place = item.Place, X = item.X, Z = item.Z, Spot = $"{item.Place}/ground" });
            (clue.State, clue.FoundBy, clue.FoundAt) = ("found", Crime.TOWN, Life.Now(world));
        }
    }

    static void Hour(World world, double days, double hour)
    {
        (world.Clock.Day, world.Clock.Minute) = (Math.Floor(world.Clock.Day) + days, hour * 60);
        Crime.Tick(world);
    }

    static Custody Charge(World world, Case item, string who)
    {
        Blame(world, item, who);
        Assert.Null(Detecting.Name(world, item.Id, who, Crime.TOWN));
        var (custody, refused) = Law.Arrest(world, item.Id, who, Crime.TOWN);
        Assert.Null(refused);
        return custody!;
    }

    static Custody Convict(World world, Case item, string who)
    {
        var custody = Charge(world, item, who);
        Hour(world, 1, 10.5);
        Assert.Equal("jail", custody.State);
        return custody;
    }

    static Case Killing(World world)
    {
        var item = Stage(world, "killing");
        item.Found = Life.Now(world);
        return item;
    }

    static void Child(World world, string id, string home)
    {
        var child = P(world, id);
        Life.Relocate(world, child, home);
        (child.AgeYears, child.Life!.Stage) = (9, "child");
    }

    // ---- 1. what nobody may hear, see or read

    static readonly string[] SECRET = { "what i did", "close my eyes", "keep quiet", "dark thoughts", "went for", "pays me", "told me what", "not in them", "let go of me", "nobody saw" };
    static bool Lets(string? text) => text != null && SECRET.Any((one) => text.Contains(one, StringComparison.OrdinalIgnoreCase));

    static Agent Guilty(World world, int which)
    {
        var maren = P(world, DOER);
        maren.Memory.Clear();
        maren.Life!.Moodlets.Clear();
        maren.Needs.Hunger = maren.Needs.Energy = maren.Needs.Social = maren.Needs.Purpose = 80;
        switch (which)
        {
            case 0: Life.Remember(world, maren, "dark_did", "What I did to Hugo", null, -0.8, 80); break;
            case 1: Life.AddMoodlet(world, maren, "dark:guilt", "What I did will not leave me", -9, "sad", 1500); break;
            case 2: Life.AddMoodlet(world, maren, "dark:hush", "Paying Nia to keep quiet", -9, "tense", 1440); break;
            case 3: Life.AddMoodlet(world, maren, "dark:thoughts", "Dark thoughts about Hugo", -9, "tense", 1440); break;
            case 4: Life.Remember(world, maren, "dark_told", "Hugo told me what happened to Nia", "hugo", -0.8, 80); break;
            default: Life.Remember(world, maren, "petty_did", "I took something from Birch House. Nobody saw", null, -0.8, 80); break;
        }
        Moods.Refresh(world, maren);
        return maren;
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void NobodySaysAloudWhatIsOnTheirConscience(int which)
    {
        var world = Dark();
        var maren = Guilty(world, which);
        Assert.Contains(maren.Life!.Shown, (mood) => Lets(mood.Label));
        foreach (var topic in Topics.ALL)
            for (var salt = 0; salt < 60; salt++)
                Assert.False(Lets(Lines.Say(world, maren, P(world, "nia"), new TopicOption(topic, Topics.Label(topic), 1), salt).Line));
        // (Nor is it what one looks up about them.)
        Assert.DoesNotContain(ReactionHistory.Record(world, maren, P(world, "nia"), "refuse", -1, fromMood: true)!.MoodLabels ?? new(), Lets);
    }

    [Fact]
    public void WhyTheySaidNoNeverNamesIt()
    {
        var world = Dark();
        var (maren, nia) = (Guilty(world, 0), P(world, "nia"));
        var reply = SocialReply.Refuse("Not now") with { FromMood = true };
        Assert.DoesNotContain(RefusalEvidence.Causes(world, nia, maren, "play", reply), (memory) => Lets(memory.Text));
        // Whatever way it got into the record, it is not read out of it to somebody else.
        var record = ReactionHistory.Record(world, maren, nia, "refuse", -1, trigger: maren.Memory.Last(), fromMood: true)!;
        var shown = ReactionHistory.Explain(world, record);
        Assert.DoesNotContain(shown.Causes, (link) => Lets(link.Text));
        Assert.False(Lets(shown.Note));
    }

    [Fact]
    public void AHousematesPopUpDoesNotNameIt()
    {
        var world = Dark();
        var me = world.Agents.First((agent) => agent.Role == "player");
        Life.Relocate(world, P(world, DOER), me.HouseholdId);
        var maren = P(world, DOER);
        maren.Life!.Moodlets.Clear();
        maren.Life.Feeling = new Emotion { Name = "content", Strength = 0.5 };
        maren.Life.Mood = 30;
        Feedback.Take(world, 0);
        Guilty(world, 0);
        maren.Life.Feeling = new Emotion { Name = "sad", Strength = 0.6 };
        maren.Life.Mood = -12;
        var pops = new List<Pop>();
        for (var n = 1; n < 40; n++) pops.AddRange(Feedback.Take(world, n * 60));
        Assert.Contains(pops, (pop) => pop.AgentId == DOER && pop.Kind == "mood");
        Assert.DoesNotContain(pops, (pop) => Lets(pop.Note) || Lets(pop.Text));
    }

    [Fact]
    public void TheHeirHearsOfItWhenTheyAreFound()
    {
        var world = Dark();
        var hugo = P(world, VICTIM);
        Family.Ensure(world);
        Family.PersonOf(world, "tess")!.Parents.Add(VICTIM);
        var item = Stage(world, "killing", false);
        double Purse() => Life.PurseOf(world, P(world, "tess"));
        var (had, left) = (Purse(), Life.PurseOf(world, hugo));
        Assert.True(left > 0);
        Aftermath.Killed(world, Crime.StateOf(world), item, hugo, Life.Now(world));
        Assert.Equal(had, Purse(), 3);
        Assert.DoesNotContain(P(world, "tess").Memory, (memory) => memory.Kind == "left_marks");
        Aftermath.Alarm(world, item, P(world, "nia"), Life.Now(world));
        Assert.Equal(had + left, Purse(), 3);
        Assert.Contains(P(world, "tess").Memory, (memory) => memory.Kind == "left_marks");
    }

    // ---- 2. the truth coming out late

    [Fact]
    public void AConfessionFreesWhoeverIsHeldForIt()
    {
        var world = Dark();
        var item = Killing(world);
        var custody = Charge(world, item, INNOCENT);
        Assert.True(Aftermath.Confess(world, item.Id, P(world, DOER)));
        Assert.False(Law.Kept(world, INNOCENT));
        Hour(world, 1, 10.5);
        Assert.NotEqual("jail", custody.State);
        Assert.Equal("open", item.State);
        // And the one who said it can be charged with it.
        Assert.Null(Detecting.Name(world, item.Id, DOER, Crime.TOWN));
        Assert.Null(Law.MayArrest(world, item.Id, DOER, Crime.TOWN));
    }

    [Fact]
    public void NobodyIsConvictedOfWhatAnotherHasOwnedUpTo()
    {
        var world = Dark();
        var item = Killing(world);
        Assert.True(Aftermath.Confess(world, item.Id, P(world, DOER)));
        var custody = Charge(world, item, INNOCENT);
        Hour(world, 1, 10.5);
        Assert.NotEqual("jail", custody.State);
        Assert.False(Law.Kept(world, INNOCENT));
    }

    [Fact]
    public void ChargedTwiceTheyAreStillLetOut()
    {
        var world = Dark();
        var item = Killing(world);
        Blame(world, item, INNOCENT, 0.45);
        Detecting.Name(world, item.Id, INNOCENT, Crime.TOWN);
        Assert.Null(Law.Arrest(world, item.Id, INNOCENT, Crime.TOWN).Refused);
        Hour(world, 1, 10.5);
        Assert.Equal("open", item.State);
        Convict(world, item, INNOCENT);
        Assert.True(Aftermath.Confess(world, item.Id, P(world, DOER)));
        Assert.False(Law.Kept(world, INNOCENT));
        Assert.Null(Law.CustodyOf(world, INNOCENT));
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)] [InlineData(true, false)] [InlineData(true, true)]
    public void OnParoleOrLongOutTheyArePutRightAllTheSame(bool served, bool flees)
    {
        var world = Dark();
        var item = Killing(world);
        var home = P(world, INNOCENT).HouseholdId;
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == home && agent.Id != INNOCENT).ToList()) Life.Relocate(world, other, P(world, "tess").HouseholdId);
        Child(world, "ren", home);
        var custody = Convict(world, item, INNOCENT);
        Assert.NotEqual(home, P(world, "ren").HouseholdId);
        Hour(world, custody.Days + 1, 11);
        Assert.Equal("parole", custody.State);
        if (served) Hour(world, Law.PAROLE_DAYS + 1, 11);
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_convicted" && memory.About == INNOCENT));
        if (flees) Flight.Go(world, P(world, DOER), item);
        else Assert.True(Aftermath.Confess(world, item.Id, P(world, DOER)));
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_convicted" && memory.About == INNOCENT));
        Assert.Contains(P(world, INNOCENT).Memory, (memory) => memory.Kind == "dark_wronged");
        Assert.False(Mourning.Marked(world, P(world, INNOCENT)));
        Assert.Null(Law.CustodyOf(world, INNOCENT));
        Assert.Equal(home, P(world, "ren").HouseholdId);
        Assert.Equal(flees ? "closed" : "open", item.State);
        // Once, not each time it is said.
        Law.SetRight(world, item, DOER, Crime.TOWN);
        Assert.Single(P(world, INNOCENT).Memory, (memory) => memory.Kind == "dark_wronged");
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void TheRealOneCountsAsConvictedWhoeverWasFirst(bool convicted)
    {
        var world = Dark();
        var item = Killing(world);
        var first = convicted ? Convict(world, item, INNOCENT) : Charge(world, item, INNOCENT);
        Assert.True(Law.Release(world, first.Id, Crime.TOWN, true));
        Assert.False(Mourning.Marked(world, P(world, INNOCENT)));
        Convict(world, item, DOER);
        Assert.True(Mourning.Marked(world, P(world, DOER)));
        Assert.True(Crime.Convicted(world, DOER));
        Assert.False(Mourning.Marked(world, P(world, INNOCENT)));
    }

    // ---- 3. cold, and cleared

    static Agent Detective(World world, string id)
    {
        CrimePathTests.MakePlayer(world, id);
        world.Town!.Costs = true;
        var officer = P(world, id);
        Careers.TakeOn(world, officer, Careers.Police);
        while (Life.JobStep(world, id) < 3 && Life.Promote(world, officer, false)) { }
        Actions.CancelAction(world, officer);
        (officer.X, officer.Z, officer.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);
        officer.Action = new Hearth.Core.Sim.Action { Type = "shift", WorkplaceId = Station.Id, Remaining = 400 };
        return officer;
    }

    [Fact]
    public void AColdCaseCanBeTakenUpAgainFromTheBoard()
    {
        var world = Dark();
        var item = Killing(world);
        var officer = Detective(world, "jonah");
        item.State = "cold";
        var line = Assert.Single(PoliceBoard.For(world, officer, Crime.File(world, item.Id)!), (row) => row.Task == "reopen");
        PoliceDay.Order(world, line.Choice.Id);
        for (var n = 0; n < 40 && item.State == "cold"; n++) SimLoop.Simulate(world, 1);
        Assert.Equal("open", item.State);
    }

    [Fact]
    public void AColdCaseIsLookedAtOnceMoreByItself()
    {
        var world = Dark();
        var item = Killing(world);
        item.Lead = Crime.TOWN;
        (item.State, item.Stirred) = ("cold", Life.Now(world));
        var again = 0;
        for (var day = 0; day < 60; day++)
        {
            var was = item.State;
            Hour(world, 1, 10);
            Constable.HalfHour(world, world.Life!.Crime!, Life.Now(world));
            if (was == "cold" && item.State == "open") again++;
            item.Suspects.Clear();
        }
        Assert.Equal(1, again);
    }

    [Fact]
    public void ASecondKillingWaitsForWhoIsInJailForTheFirst()
    {
        var world = Dark();
        var first = Killing(world);
        var custody = Convict(world, first, DOER);
        var second = Crime.Happened(world, "killing", "cinder-green", 24, 10, 0, "adele", DOER);
        second.Found = Life.Now(world);
        Crime.Report(world, second.Id, "tess");
        Blame(world, second, DOER);
        Assert.Null(Detecting.Name(world, second.Id, DOER, Crime.TOWN));
        for (var day = 0; day < custody.Days + 1 && custody.State == "jail"; day++) Hour(world, 1, 11);
        Assert.NotEqual("jail", custody.State);
        Assert.Equal("open", second.State);
        Assert.Null(Law.MayArrest(world, second.Id, DOER, Crime.TOWN));
    }

    [Fact]
    public void WhoWasClearedIsNamedAgainWhenThereIsMore()
    {
        var world = Dark();
        var item = Killing(world);
        item.Suspects.Add(new Suspect { Who = DOER, State = "named", By = Crime.TOWN, At = Life.Now(world) });
        item.Statements.Add(new Statement { Id = "s1", Who = DOER, TakenBy = Crime.TOWN, At = Life.Now(world), Topic = "where", Way = "calm", Text = "I was at home", Claims = "willow-house" });
        item.Statements.Add(new Statement { Id = "s2", Who = "soren", TakenBy = Crime.TOWN, At = Life.Now(world), Topic = "about", About = DOER, Way = "calm", Text = "With me", Backs = DOER, False = true });
        Assert.Null(Detecting.Clear(world, item.Id, DOER, Crime.TOWN));
        // Nothing new: nobody is put on the board and taken off it for ever.
        for (var n = 0; n < 8 && Casework.Next(world, item.Id, Sleuth.Town, Crime.TOWN) is { } next; n++) { Assert.NotEqual("name", next.Task); break; }
        Blame(world, item, DOER);
        var lead = Casework.Next(world, item.Id, Sleuth.Town, Crime.TOWN);
        Assert.Equal(("name", DOER), (lead!.Task, lead.Target));
        var officer = Detective(world, "jonah");
        item.Lead = officer.Id;
        Assert.Contains(PoliceBoard.For(world, officer, Crime.File(world, item.Id)!), (row) => row.Task == "name" && row.Target == DOER);
    }

    [Fact]
    public void HavingBeenAtTheSceneIsNoAlibi()
    {
        var world = Dark();
        var item = Stage(world, "attempt");
        Assert.True(Aftermath.Confess(world, item.Id, P(world, DOER)));
        Detecting.Name(world, item.Id, DOER, Crime.TOWN);
        var before = Law.Weigh(world, item.Id, DOER).Total;
        Assert.Null(Detecting.Ask(world, item.Id, VICTIM, Crime.TOWN, "about", "calm", 0.9, DOER).Refused);
        Assert.DoesNotContain(item.Statements, (said) => said.Backs == DOER);
        Assert.True(Law.Weigh(world, item.Id, DOER).Total >= before);
    }

    // ---- 4. the children

    [Fact]
    public void TheyComeHomeThoughSomebodyElseSentThemAway()
    {
        var world = Dark();
        var item = Stage(world, "attempt");
        var home = P(world, DOER).HouseholdId;
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == home && agent.Id != DOER).ToList()) Life.Relocate(world, other, P(world, "tess").HouseholdId);
        Child(world, "ren", home);
        Life.Relocate(world, P(world, "adele"), home);
        var custody = Convict(world, item, DOER);
        Assert.Equal(home, P(world, "ren").HouseholdId);
        Passing.Die(world, P(world, "adele"));
        Assert.NotEqual(home, P(world, "ren").HouseholdId);
        Hour(world, custody.Days + 1, 11);
        Assert.Equal("parole", custody.State);
        Assert.Equal(home, P(world, "ren").HouseholdId);
    }

    [Fact]
    public void WithBothInJailTheFirstOneOutHasThemBack()
    {
        var world = Dark();
        var item = Stage(world, "attempt");
        var home = P(world, DOER).HouseholdId;
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == home && agent.Id != DOER).ToList()) Life.Relocate(world, other, P(world, "tess").HouseholdId);
        Child(world, "ren", home);
        Life.Relocate(world, P(world, "adele"), home);
        var first = Convict(world, item, DOER);
        var second = Crime.Happened(world, "killing", "cinder-green", 24, 10, 0, VICTIM, "adele");
        second.Found = Life.Now(world);
        Crime.Report(world, second.Id, "tess");
        var later = Convict(world, second, "adele");
        Assert.NotEqual(home, P(world, "ren").HouseholdId);
        Hour(world, first.Days, 11);
        Assert.Equal(("parole", "jail"), (first.State, later.State));
        Assert.Equal(home, P(world, "ren").HouseholdId);
    }

    [Fact]
    public void TurnedOffTheChildrenOfAKillerComeHomeToo()
    {
        var world = Dark();
        var item = Killing(world);
        var home = P(world, DOER).HouseholdId;
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == home && agent.Id != DOER).ToList()) Life.Relocate(world, other, P(world, "tess").HouseholdId);
        Child(world, "ren", home);
        Convict(world, item, DOER);
        Assert.NotEqual(home, P(world, "ren").HouseholdId);
        Crime.SetDark(world, "off");
        Assert.Equal(home, P(world, "ren").HouseholdId);
    }

    // ---- 5. the rest

    [Fact]
    public void PlayDoesNotPassToTheOneWhoDidIt()
    {
        var world = Dark();
        CrimePathTests.MakePlayer(world, VICTIM);
        var hugo = P(world, VICTIM);
        Life.Relocate(world, P(world, DOER), hugo.HouseholdId);
        SocialModel.Nudge(world, DOER, VICTIM, ("friendship", 60), ("closeness", 60));
        var item = Stage(world, "killing", false);
        Aftermath.Killed(world, Crime.StateOf(world), item, hugo, Life.Now(world));
        var next = Assert.Single(world.Agents, (agent) => agent.Role == "player");
        Assert.NotEqual(DOER, next.Id);
        Assert.True(Grown.Is(next));
    }

    [Fact]
    public void AnotherGrownUpAtHomeComesFirst()
    {
        var world = Dark();
        CrimePathTests.MakePlayer(world, VICTIM);
        var hugo = P(world, VICTIM);
        foreach (var id in new[] { DOER, "tess" }) Life.Relocate(world, P(world, id), hugo.HouseholdId);
        var item = Stage(world, "killing", false);
        Aftermath.Killed(world, Crime.StateOf(world), item, hugo, Life.Now(world));
        Assert.Equal("tess", Assert.Single(world.Agents, (agent) => agent.Role == "player").Id);
    }

    [Fact]
    public void NobodyMovesInWithABodyOrAScene()
    {
        var world = Dark();
        var hugo = P(world, VICTIM);
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == hugo.HouseholdId && agent.Id != VICTIM).ToList()) Life.Relocate(world, other, P(world, "tess").HouseholdId);
        var house = hugo.HomeChunkId;
        var item = Stage(world, "killing", false);
        Aftermath.Killed(world, Crime.StateOf(world), item, hugo, Life.Now(world));
        Assert.DoesNotContain(house, Lodging.EmptyHouses(world));
        Assert.Null(Lodging.Settle(world, P(world, "ren"), house, true));
        Aftermath.Alarm(world, item, P(world, "nia"), Life.Now(world));
        Assert.DoesNotContain(house, Lodging.EmptyHouses(world));
        world.Clock.Day += 9;
        Assert.Contains(house, Lodging.EmptyHouses(world));
    }

    [Fact]
    public void OffLeavesNoWordOfIt()
    {
        var world = Dark();
        Child(world, "ren", P(world, "tess").HouseholdId);
        var hugo = P(world, VICTIM);
        var item = Stage(world, "killing", false);
        Aftermath.Killed(world, Crime.StateOf(world), item, hugo, Life.Now(world));
        Aftermath.Alarm(world, item, P(world, "nia"), Life.Now(world));
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Text.Contains("was killed", StringComparison.Ordinal)));
        Assert.DoesNotContain(P(world, "ren").Memory, (memory) => memory.Text.Contains("killed", StringComparison.Ordinal));
        Crime.SetDark(world, "off");
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Text.Contains("killed", StringComparison.Ordinal)));
    }

    [Fact]
    public void NobodyAgreesToABabyWithSomebodyInACell()
    {
        var world = Dark();
        var item = Killing(world);
        Family.Ensure(world);
        CrimePathTests.MakePlayer(world, "tess");
        var (me, them) = (P(world, "tess"), P(world, INNOCENT));
        var bond = Life.BondOf(world, me.Id, them.Id);
        if (bond == null) world.Life!.Bonds.Add(bond = new PairBond { A = INNOCENT, B = "tess" });
        bond.Romance = "partners";
        Assert.Null(Expect.Hindrance(world, me, them));
        Family.StateOf(world).Ask = new() { From = INNOCENT, To = "tess", Since = Life.Now(world) };
        Charge(world, item, INNOCENT);
        Assert.Null(Family.StateOf(world).Ask);
        Assert.NotNull(Expect.Hindrance(world, me, them));
        Family.StateOf(world).Ask = new() { From = INNOCENT, To = "tess", Since = Life.Now(world) };
        Assert.False(Expect.Reply(world, "adoption"));
        Assert.Empty(Family.StateOf(world).Expecting);
    }

    [Fact]
    public void WhoSawTheFirstOneCanBeAnsweredAfterASecond()
    {
        var world = Dark();
        CrimePathTests.MakePlayer(world, DOER);
        var me = P(world, DOER);
        var first = Stage(world, "attempt");
        first.Press = new HushAsk { From = "nia", Until = Life.Now(world) + 1440 };
        var second = Crime.Happened(world, "attempt", "cinder-green", 24, 10, 0, "adele", DOER);
        Crime.Report(world, second.Id, "adele");
        Assert.NotNull(After.Waiting(world));
        Assert.Null(After.Do(world, me, "refuse"));
        Assert.Null(first.Press);
        // And the first is still there to be seen to, beside the second.
        Assert.Equal(new[] { second.Id, first.Id }, After.All(world, me).Select((card) => card.Id.Split('/')[0]));
        Assert.Null(After.Do(world, me, "confess", null, first.Id));
        Assert.Contains(first.Statements, (said) => said.Topic == "confess");
        Assert.DoesNotContain(second.Statements, (said) => said.Topic == "confess");
    }

    // ---- the settings

    [Fact]
    public void ANewGameHasItOnlyIfThePlayerStartsIt()
    {
        Assert.Equal("mine", Crime.NEW_GAMES);
        var world = NewGames.Begin(5, null);
        Assert.Equal("mine", Crime.DarkOf(world));
        Assert.False(Crime.Petty(world));
        Assert.Null(world.Life!.Crime?.Petty);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = world.Clock.Day + 3;
        while (world.Clock.Day < end) SimLoop.Simulate(world, 1);
        Assert.Empty(world.Life!.Crime?.Cases ?? new());
    }

    [Fact]
    public void TurnedOffIsNotTheSameAsNeverAsked()
    {
        var world = Lane();
        Crime.SetPetty(world, true);
        Crime.SetPetty(world, false);
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        Assert.Equal(false, world.Life!.Crime!.Petty);
        PoliceDay.Register(world);
        Assert.False(Crime.Petty(world));
        // Never asked: the station brings its work with it.
        var other = Lane();
        PoliceDay.Register(other);
        Assert.True(Crime.Petty(other));
        // And who says no at once, before there was ever a yes, has said no.
        var third = Lane();
        Crime.SetPetty(third, false);
        Assert.Equal(false, third.Life!.Crime!.Petty);
    }

    [Fact]
    public void OnlyIfIStartItLetsOldGrudgesFade()
    {
        var world = CrimePathTests.Bad();
        for (var n = 0; n < 8; n++) { world.Clock.Day += 0.25 * 0; world.Clock.Minute = (world.Clock.Minute + 360) % 1440; if (world.Clock.Minute < 360) world.Clock.Day += 1; Brooding.Step(world, world.Life!.Crime!); }
        foreach (var bond in world.Life!.Bonds) (bond.Sworn, bond.SwornOver) = (null, null);
        // (Two others who are sworn already are no reason for more of it.)
        world.Life!.Bonds.Add(new PairBond { A = "ren", B = "tess", Sworn = Life.Now(world), Feud = "enemies" });
        var grudge = Brooding.GrudgeOf(world, DOER, VICTIM)!;
        // (A wound that takes weeks to heal, which is what kept it going.)
        grudge.Wounds.Add(new Wound { Kind = "cheated", Text = "Hugo and Tess, in front of me", Force = 1, Worst = 1 });
        Assert.True(grudge.Heat >= Brooding.DARK);
        Crime.SetDark(world, "mine");
        var heat = grudge.Heat;
        for (var day = 0; day < 20; day++)
            for (var n = 0; n < 4; n++)
            {
                world.Clock.Minute += 360;
                if (world.Clock.Minute >= 1440) { world.Clock.Minute -= 1440; world.Clock.Day += 1; }
                Brooding.Step(world, world.Life!.Crime!);
            }
        Assert.Null(Life.BondOf(world, DOER, VICTIM)!.Sworn);
        Assert.True((Brooding.GrudgeOf(world, DOER, VICTIM)?.Heat ?? 0) < heat / 3);
    }

    // ---- the board and the chair

    [Fact]
    public void TheBoardKeepsItsOrderWhilePeopleWalk()
    {
        var world = Dark();
        var item = Killing(world);
        var officer = Detective(world, "jonah");
        item.Lead = officer.Id;
        world.Life!.Police!.More = item.Id;
        string[] Ids() => PoliceBoard.For(world, officer, Crime.File(world, item.Id)!).Where((row) => row.Task == "statement").Select((row) => row.Choice.Id + row.Choice.Label).ToArray();
        var before = Ids();
        Assert.True(before.Length > 3);
        var n = 0;
        foreach (var other in world.Agents) if (other != officer) (other.X, other.Z) = (120 - 11 * n++, 0);
        Assert.Equal(before, Ids());
    }

    // ---- a lead over the next one

    /// <summary>At the hearing the innocent stood at 63 and the one who did it at 56: neither is proved.</summary>
    [Fact]
    public void WhereTwoAreAsLikelyNobodyInnocentIsConvicted()
    {
        foreach (var arm in CriticCrimeTests.Arms(950189)) Assert.DoesNotContain("wrong-solved", arm);
    }

    [Fact]
    public void ItTakesALeadToArrestAndToConvict()
    {
        var world = Dark();
        var item = Killing(world);
        Blame(world, item, INNOCENT, 0.75);
        Detecting.Name(world, item.Id, INNOCENT, Crime.TOWN);
        Assert.Null(Law.MayArrest(world, item.Id, INNOCENT, Crime.TOWN));
        Assert.True(Law.Weigh(world, item.Id, INNOCENT).Holds);
        Assert.Null(Law.Arrest(world, item.Id, INNOCENT, Crime.TOWN).Refused);
        // Something turns up against another, before the hearing.
        Blame(world, item, DOER, 0.7);
        Assert.InRange(Law.Weigh(world, item.Id, INNOCENT).Total - Law.Weigh(world, item.Id, DOER).Total, 0.5, Law.LEAD - 0.5);
        Hour(world, 1, 10.5);
        Assert.False(Law.Kept(world, INNOCENT));
        Assert.Equal("open", item.State);
        // Nobody on the board but the one: the other is not named.
        Assert.Equal("Somebody else is as likely", Law.MayArrest(world, item.Id, INNOCENT, Crime.TOWN));
        Assert.Contains("Somebody else is as likely", Law.Weigh(world, item.Id, INNOCENT).Lacks);
        // Both on it: then it can be said.
        Detecting.Name(world, item.Id, DOER, Crime.TOWN);
        Assert.Equal("Maren is as likely", Law.MayArrest(world, item.Id, INNOCENT, Crime.TOWN));
        Assert.Equal("Nia is as likely", Law.MayArrest(world, item.Id, DOER, Crime.TOWN));
        // The same for the player as for anybody, and on the board before it is pressed.
        var officer = Detective(world, "jonah");
        item.Lead = officer.Id;
        var line = Assert.Single(PoliceBoard.For(world, officer, Crime.File(world, item.Id)!), (row) => row.Task == "arrest" && row.Target == INNOCENT);
        Assert.StartsWith("Maren is as likely. A hearing needs 60, and 10 more than there is against anybody else", line.Choice.Detail);
        Assert.Equal("Maren is as likely", Investigation.Start(world, officer, item.Id, "arrest", INNOCENT));
        // Whoever owns up needs no lead.
        Assert.True(Aftermath.Confess(world, item.Id, P(world, DOER)));
        Assert.Null(Law.MayArrest(world, item.Id, DOER, Crime.TOWN));
        // And once the other is off the board, what the hearing had will do.
        item.Statements.RemoveAll((said) => said.Topic == "confess");
        item.Suspects.Find((row) => row.Who == DOER)!.State = "cleared";
        item.Suspects.Find((row) => row.Who == INNOCENT)!.State = "named";
        Assert.Null(Law.MayArrest(world, item.Id, INNOCENT, Crime.TOWN));
    }

    // ---- the board at the station

    [Fact]
    public void ACaseStandsAboveTheOrdinaryDutiesAndIsSaidToWait()
    {
        var world = Dark();
        var officer = Detective(world, "jonah");
        Assert.Empty(PoliceDay.View(world)!.Waiting);
        var item = Killing(world);
        var view = PoliceDay.View(world)!;
        Assert.EndsWith("/" + item.Id, Assert.Single(view.Waiting));
        var ordinary = view.Choices.FindIndex((choice) => choice.Group == null);
        Assert.True(ordinary > 0 && view.Choices.FindLastIndex((choice) => choice.Group != null) < ordinary);
        // What has gone cold can be taken up, and does not wait.
        item.State = "cold";
        Assert.Empty(PoliceDay.View(world)!.Waiting);
        Assert.Contains(PoliceDay.View(world)!.Choices, (choice) => choice.Id.StartsWith("reopen|", StringComparison.Ordinal));
    }

    [Fact]
    public void TheBoardOpensForACaseAndStaysFoldedUntilTheNext()
    {
        var fold = new Hearth.Hud.PanelFold();
        string[] none = [], one = ["g/c1"], two = ["g/c1", "g/c2"];
        Assert.False(fold.Open(false, none));
        Assert.True(fold.Open(false, one));
        fold.Say(false);
        Assert.False(fold.Open(false, one));
        // Nothing to do on it for a while, and then again: that is not a new case.
        Assert.False(fold.Open(false, none));
        Assert.False(fold.Open(false, one));
        Assert.True(fold.Open(false, two));
        // Opened by hand it stays open; and the morning's routine opens it as it did.
        fold.Say(true);
        Assert.True(fold.Open(false, none));
        fold.Say(false);
        Assert.True(fold.Open(true, none));
    }

    [Fact]
    public void WhoIsBusyIsToldWithWhat()
    {
        var world = Dark();
        var item = Killing(world);
        var officer = Detective(world, "jonah");
        item.Lead = officer.Id;
        Assert.Null(Investigation.Start(world, officer, item.Id, "statement", "nia", "both"));
        Assert.Equal("One thing at a time. First the call to Nia", Investigation.Start(world, officer, item.Id, "statement", "tess", "both"));
        officer.Action!.PoliceOrder = null;
        officer.Action.Waypoints = new() { new Waypoint(70, -10, 0) };
        Assert.Equal("The round comes first", Investigation.Start(world, officer, item.Id, "statement", "tess", "both"));
        officer.Action = null;
        Assert.Equal("Start your shift first", Investigation.Start(world, officer, item.Id, "statement", "tess", "both"));
    }

    [Theory]
    [InlineData(76, -16.5)] [InlineData(80.45, -16.35)] [InlineData(82.55, -14.1)]
    public void NobodySitsDownInPassing(double x, double z)
    {
        var world = Dark();
        var officer = Detective(world, "jonah");
        (officer.X, officer.Z) = (x, z);
        bool Sits()
        {
            var snap = new SimSnapshot();
            snap.Fill(world, 1, 0, 1, 1);
            return Station.SeatOf(snap.Agents.First((agent) => agent.Id == officer.Id)) != null;
        }
        Assert.True(Sits());
        officer.Action!.Waypoints = new() { new Waypoint(x + 3, z, 0) };
        Assert.False(Sits());
        officer.Action = null;
        Assert.Equal(x != 76, Sits());
        world.Control.WishX = 1;
        Assert.False(Sits());
    }

    /// <summary>Seen in the running game: from the fourth tread on, whoever climbed was drawn standing on the floor, inside the staircase.</summary>
    [Fact]
    public void WhoeverClimbsStandsOnTheTread()
    {
        var world = Dark();
        var stair = Occupy.WalkField().Stairs.First((row) => row.FromStory == 0);
        var me = P(world, "mira");
        double last = 0;
        for (var n = 0; n <= 40; n++)
        {
            var t = n / 40.0;
            (me.X, me.Z, me.Story) = (stair.Foot.X + (stair.Land.X - stair.Foot.X) * t, stair.Foot.Z + (stair.Land.Z - stair.Foot.Z) * t, 0);
            me.Action = new Hearth.Core.Sim.Action { Type = "shift", Waypoints = new() { new Waypoint(stair.Land.X, stair.Land.Z, 1) } };
            var snap = new SimSnapshot();
            snap.Fill(world, 1, 0, 1, 1);
            Assert.True(snap.Agents.First((agent) => agent.Id == me.Id).Climbing);
            if (Occupy.StairVisual(me.X, me.Z, 0) is not { } tread) continue;
            Assert.Equal(tread, Occupy.TreadUnder(me.X, me.Z, 0, 0, true));
            // Steered by hand there is no route: from tread to tread it is carried on.
            Assert.Equal(tread, Occupy.TreadUnder(me.X, me.Z, 0, last, false));
            // And whoever only passes underneath stays on the floor.
            if (tread > 0.6) Assert.Null(Occupy.TreadUnder(me.X, me.Z, 0, 0, false));
            last = tread;
        }
        Assert.True(last > 2);
    }
}
