using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Xunit;
using Layout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Review;

/// <summary>The graver points of the two reviews before, asked again in other ways, with other people, and by letting the lane run wherever that is possible.</summary>
[Collection("Walk field")]
public class ReviewEarlierTests : IDisposable
{
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Lane(double seed = 31, string dark = "everyone")
    {
        var world = CrimeSample.Lane(seed);
        world.Town!.Costs = true;
        Crime.SetDark(world, dark);
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        return world;
    }

    static void Go(World world, double minutes) { var end = Life.Now(world) + minutes; while (Life.Now(world) < end) SimLoop.Simulate(world, 1); }
    static void To(World world, double days, double hour) { var end = (Math.Floor(world.Clock.Day) + days) * 1440 + hour * 60; while (Life.Now(world) < end) SimLoop.Simulate(world, 1); }
    static List<Agent> Grownups(World world) => world.Agents.Where((agent) => Grown.Is(agent)).OrderBy((agent) => agent.Id, StringComparer.Ordinal).ToList();
    static double Marks(World world) => world.Economy.Households.Sum((home) => home.Marks);

    /// <summary>A case that truly happened, with as much against somebody as is wanted.</summary>
    static Case Did(World world, string kind, Agent doer, Agent victim, Agent? blamed = null, double strength = 0.8)
    {
        var item = Crime.Happened(world, kind, victim.HomeChunkId, victim.X, victim.Z, 0, victim.Id, doer.Id);
        item.Guilt = 70;
        if (kind == "killing") { Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world)); Go(world, 1); Aftermath.Alarm(world, item, Grownups(world).First((agent) => agent != doer && agent != blamed), Life.Now(world)); }
        else Crime.Reported(world, item, victim.Id);
        if (blamed != null) Blame(world, item, blamed, strength);
        return item;
    }

    static void Blame(World world, Case item, Agent who, double strength = 0.8)
    {
        foreach (var shows in new[] { "motive", "chance", "means" })
        {
            var clue = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "thing", Shows = shows, Strength = strength, Points = who.Id, Maker = item.Doer, Source = "review", Text = "A thing", Place = item.Place, X = item.X, Z = item.Z, Spot = $"{item.Place}/ground" });
            (clue.State, clue.FoundBy, clue.FoundAt) = ("found", Crime.TOWN, Life.Now(world));
        }
    }

    static Custody Arrest(World world, Case item, Agent who)
    {
        Assert.Null(Detecting.Name(world, item.Id, who.Id, Crime.TOWN));
        var (custody, refused) = Law.Arrest(world, item.Id, who.Id, Crime.TOWN);
        Assert.Null(refused);
        return custody!;
    }

    static (Agent A, Agent B, Agent C, Agent D) Four(World world)
    {
        var list = Grownups(world).Where((agent) => agent.Role != "player" && !Plots.OnlyCarer(world, agent)).GroupBy((agent) => agent.HouseholdId).Select((group) => group.First()).ToList();
        Assert.True(list.Count >= 4);
        return (list[0], list[1], list[2], list[3]);
    }

    static Agent Child(World world, string home)
    {
        var child = world.Agents.First((agent) => agent.Role != "player" && agent.HouseholdId != home && world.Agents.Count((other) => other.HouseholdId == agent.HouseholdId) > 1);
        Life.Relocate(world, child, home);
        (child.AgeYears, child.Life!.Stage) = (9, "child");
        return child;
    }

    // ---- justice

    [Fact] // 1: an innocent convicted although the culprit had confessed
    public void AConfessionTheEveningBeforeSparesTheOther()
    {
        var world = Lane();
        var (doer, victim, other, _) = Four(world);
        var item = Did(world, "attempt", doer, victim, other);
        var custody = Arrest(world, item, other);
        To(world, 0, 20);
        Assert.True(Aftermath.Confess(world, item.Id, doer));
        Go(world, 2);
        Assert.False(Law.Kept(world, other.Id));
        To(world, 1, 11);
        Assert.NotEqual("jail", custody.State);
        Assert.NotEqual(true, item.Hearing?.Who == other.Id ? item.Hearing.Guilty : null);
    }

    [Theory] // 2: put right on parole, and long after
    [InlineData(11)] [InlineData(25)]
    public void PutRightHoweverLateWithMarksAndMemories(double daysLater)
    {
        var world = Lane(33);
        var (doer, victim, other, _) = Four(world);
        var item = Did(world, "attempt", doer, victim, other);
        var custody = Arrest(world, item, other);
        To(world, 1, 11);
        Assert.Equal("jail", custody.State);
        Assert.Contains(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_convicted" && memory.About == other.Id));
        // (Nobody owns up by themselves meanwhile.)
        item.Guilt = null;
        To(world, daysLater, 12);
        Assert.Equal(daysLater < 15 ? "parole" : "over", custody.State);
        var had = Life.PurseOf(world, other);
        Assert.True(Aftermath.Confess(world, item.Id, doer));
        Assert.Equal(had + Jail.AMENDS, Life.PurseOf(world, other), 3);
        Assert.DoesNotContain(world.Agents, (agent) => agent.Memory.Exists((memory) => memory.Kind == "dark_convicted" && memory.About == other.Id));
        Assert.False(Crime.Convicted(world, other.Id));
        Assert.Equal("open", item.State);
    }

    [Fact] // 3: charged twice, second time in jail
    public void HeldASecondTimeForTheSameTheyComeOut()
    {
        var world = Lane(34);
        var (doer, victim, other, _) = Four(world);
        var item = Did(world, "attempt", doer, victim, other, 0.5);
        Arrest(world, item, other);
        To(world, 1, 11);
        Assert.False(Law.Kept(world, other.Id));
        Blame(world, item, other, 0.9);
        Arrest(world, item, other);
        To(world, 1, 11);
        Assert.True(Law.Kept(world, other.Id));
        Aftermath.Confess(world, item.Id, doer);
        Go(world, 2);
        Assert.False(Law.Kept(world, other.Id));
    }

    [Fact] // 4: gone cold for good
    public void AColdCaseIsTakenUpFromTheBoardAndCanEnd()
    {
        var world = Lane(35);
        var (doer, victim, me, _) = Four(world);
        Kit.Detective(world, me);
        var item = Did(world, "attempt", doer, victim);
        Assert.True(Crime.Lead(world, item.Id, me.Id));
        (item.State, item.Stirred) = ("cold", Life.Now(world) - 1);
        while (Calendar.WeekdayIndex(world.Clock.Day) > 3) To(world, 1, 6);
        To(world, world.Clock.Minute > 400 ? 1 : 0, 7.9);
        Actions.AttendWork(world, me, Station.Id, "follow");
        Go(world, 90);
        var line = PoliceDay.View(world)!.Choices.FirstOrDefault((choice) => choice.Id.StartsWith("reopen|", StringComparison.Ordinal));
        Assert.True(line != null, $"action {me.Action?.Type} state {item.State}: {string.Join(" / ", PoliceDay.View(world)!.Choices.Select((choice) => choice.Id))}");
        Duties.ChooseDuty(world, Station.Id, line!.Id);
        Go(world, 30);
        Assert.Equal("open", item.State);
        Assert.Equal(me.Id, item.Lead);
    }

    [Fact] // 5: a second deed while in jail for the first
    public void TheSecondDeedIsAnsweredForAfterTheFirst()
    {
        var world = Lane(36);
        var (doer, first, second, _) = Four(world);
        var one = Did(world, "attempt", doer, first, doer);
        var two = Did(world, "attempt", doer, second, doer);
        Arrest(world, one, doer);
        Detecting.Name(world, two.Id, doer.Id, Crime.TOWN);
        To(world, 1, 11);
        Assert.True(Law.Kept(world, doer.Id));
        for (var day = 0; day < 40 && two.State != "solved"; day++) To(world, 1, 11);
        Assert.Equal("solved", two.State);
        Assert.Equal(doer.Id, two.Hearing!.Who);
    }

    [Fact] // 6: cleared on a friend's word, then the lab
    public void ClearedAndThenProvedTheyAreNamedAgain()
    {
        var world = Lane(37);
        var (doer, victim, friend, _) = Four(world);
        var item = Did(world, "attempt", doer, victim);
        Detecting.Name(world, item.Id, doer.Id, Crime.TOWN);
        item.Statements.Add(new Statement { Id = "s901", Who = doer.Id, TakenBy = Crime.TOWN, Topic = "where", Way = "calm", Text = "I was at home", Claims = doer.HomeChunkId, At = Life.Now(world) });
        item.Statements.Add(new Statement { Id = "s902", Who = friend.Id, TakenBy = Crime.TOWN, Topic = "about", About = doer.Id, Way = "calm", Text = "With me", Backs = doer.Id, At = Life.Now(world) });
        Assert.Null(Detecting.Clear(world, item.Id, doer.Id, Crime.TOWN));
        Blame(world, item, doer, 0.9);
        Assert.False(Crime.File(world, item.Id)!.Knows(doer.Id));
        for (var day = 0; day < 6 && item.State != "solved"; day++) To(world, 1, 18);
        Assert.Equal("solved", item.State);
    }

    // ---- the played person, and the children

    [Fact] // 7: play passes to the killer
    public void PlayGoesOnWithAnybodyButTheOneWhoDidIt()
    {
        var world = Lane(38);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var mate = Grownups(world).First((agent) => agent != me);
        if (mate.HouseholdId != me.HouseholdId) Life.Relocate(world, mate, me.HouseholdId);
        var third = Grownups(world).First((agent) => agent != me && agent != mate && agent.HouseholdId != me.HouseholdId);
        Life.Relocate(world, third, me.HouseholdId);
        Life.Couple(world, me, mate, "living");
        var item = Crime.Happened(world, "killing", me.HomeChunkId, me.X, me.Z, 0, me.Id, mate.Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, me, Life.Now(world));
        var now = Assert.Single(world.Agents.Where((agent) => agent.Role == "player"));
        Assert.NotEqual(mate.Id, now.Id);
        Assert.Equal(me.HouseholdId, now.HouseholdId);
        Assert.Null(After.Of(world, now));
        Go(world, 1440);
        Assert.Single(world.Agents.Where((agent) => agent.Role == "player"));
    }

    [Fact] // 8: children who are sent away and never come home
    public void AfterAnAttemptTheChildrenComeHomeByThemselves()
    {
        var world = Lane(39);
        var (doer, victim, mate, _) = Four(world);
        Life.Relocate(world, mate, doer.HouseholdId);
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == doer.HouseholdId && agent != doer && agent != mate).ToList()) Life.Relocate(world, other, victim.HouseholdId);
        var child = Child(world, doer.HouseholdId);
        var item = Did(world, "attempt", doer, victim, doer);
        var home = doer.HouseholdId;
        var custody = Arrest(world, item, doer);
        Go(world, 60);
        Assert.Equal(home, child.HouseholdId);
        // The other grown-up at home goes while the first is in jail.
        Passing.Die(world, mate);
        Go(world, 60);
        Assert.NotEqual(home, child.HouseholdId);
        Assert.True(Family.GrownAt(world, child.HouseholdId).Count > 0);
        for (var day = 0; day < 20 && custody.State is "held" or "jail"; day++) To(world, 1, 12);
        Go(world, 60);
        Assert.False(Law.Kept(world, doer.Id));
        Assert.Equal(doer.HouseholdId, child.HouseholdId);
    }

    [Fact] // 9: turned off, and nothing of it is kept
    public void OffTakesBackACellAChildAndEveryWord()
    {
        var world = Lane(40);
        var (doer, victim, _, _) = Four(world);
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == doer.HouseholdId && agent != doer).ToList()) Life.Relocate(world, other, victim.HouseholdId);
        var child = Child(world, doer.HouseholdId);
        var item = Did(world, "killing", doer, Grownups(world).First((agent) => agent.Role != "player" && agent != doer && agent.HouseholdId != doer.HouseholdId && !Plots.OnlyCarer(world, agent) && world.Agents.Count((one) => one.HouseholdId == agent.HouseholdId) == 1), doer);
        Arrest(world, item, doer);
        To(world, 3, 12);
        Assert.True(Law.Kept(world, doer.Id));
        Assert.NotEqual(doer.HouseholdId, child.HouseholdId);
        Assert.True(Crime.SetDark(world, "off"));
        Assert.False(Law.Kept(world, doer.Id));
        Assert.Equal(doer.HouseholdId, child.HouseholdId);
        var words = new List<string>();
        foreach (var agent in world.Agents) words.AddRange(agent.Memory.Select((memory) => $"{memory.Kind}: {memory.Text}").Concat(agent.Life!.Moodlets.Select((mood) => $"{mood.Id}: {mood.Label}")));
        words.AddRange(Kit.Words(world.Life!.Journal).Select((row) => "journal: " + row.Text));
        words.AddRange(world.Town!.Notes.Select((note) => "notice: " + note.Text));
        foreach (var bond in world.Life.Bonds) words.Add($"bond: {bond.SwornOver}");
        Assert.DoesNotContain(words, (text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"\b(killed|kill|arrest|arrested|jail|police|hearing|parole|murder)\b|dark[_:]"));
    }

    [Fact] // 10: the only carer, at the last moment
    public void ABabyInTheLastMinuteStopsIt()
    {
        var (world, plan) = CrimeDeedTests.Eve();
        CrimePathTests.Play(world, 1, () => plan.State is "moment" or "over", step: 0.25);
        Assert.Equal("moment", plan.State);
        var target = CrimeSample.P(world, plan.Target);
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == target.HouseholdId && agent != target).ToList()) Life.Relocate(world, other, "ash");
        var child = world.Agents.First((agent) => agent.Id is not ("maren" or "hugo") && agent.Role != "player");
        Life.Relocate(world, child, target.HouseholdId);
        (child.AgeYears, child.Life!.Stage) = (8, "child");
        Go(world, 30);
        Assert.Contains(target, world.Agents);
        Assert.Empty(Crime.StateOf(world).Cases);
        Assert.Equal("over", plan.State);
    }

    // ---- the setting

    [Fact] // 11: Everyone to "only if I start it", in the middle of everything
    public void OnlyIfIStartItEndsWhatResidentsHaveInMind()
    {
        var world = Lane(41);
        var list = Grownups(world).Where((agent) => agent.Role != "player").ToList();
        for (var n = 0; n + 1 < list.Count && n < 6; n += 2)
        {
            list[n].Life!.Traits = new() { "grudge-holder", "hot-headed" };
            CrimeMotiveTests.Feud(world, list[n].Id, list[n + 1].Id, 20);
            Crime.StateOf(world).Grudges.Add(new Grudge { Who = list[n].Id, Target = list[n + 1].Id, Kind = "feud", Text = "x", Heat = 90, Hot = Life.Now(world) - 3 * 1440, Since = 0, Eased = Life.Now(world) });
        }
        Assert.NotNull(Plots.Begin(world, list[0], list[1]).Plan);
        Go(world, 700);
        Crime.SetDark(world, "mine");
        var sworn = world.Life!.Bonds.Count((bond) => bond.Sworn != null);
        for (var day = 0; day < 25; day++) To(world, 1, 12);
        Assert.Empty(Crime.StateOf(world).Cases.Where((item) => Crime.IsDark(item.Kind)));
        Assert.DoesNotContain(Crime.StateOf(world).Plans, (plan) => plan.State != "over");
        Assert.True(world.Life.Bonds.Count((bond) => bond.Sworn != null) <= sworn);
    }

    [Fact] // 12: a no to the small cases outlives a save
    public void ANoToSmallCasesIsKept()
    {
        var world = Hearth.Core.Menu.NewGames.Begin(42, null);
        Crime.SetPetty(world, true);
        Crime.SetPetty(world, false);
        world = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "x"));
        Assert.False(Crime.PettyAsked(world));
        PoliceDay.Register(world);
        Assert.False(Crime.Petty(world));
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        To(world, 6, 12);
        Assert.Empty(world.Life!.Crime!.Cases);
    }

    // ---- locked in

    [Fact] // 13: a prisoner lives on outside
    public void APrisonerIsNowhereElse()
    {
        var world = Lane(43);
        var (doer, victim, host, dead) = Four(world);
        var item = Did(world, "attempt", doer, victim, doer);
        foreach (var other in new[] { host, dead }) { var row = SocialModel.Feelings(world, other.Id, doer.Id); (row.Friendship, row.Trust, row.Closeness, row.Familiarity) = (90, 90, 80, 90); }
        var custody = Arrest(world, item, doer);
        To(world, 1, 11);
        Assert.Equal("jail", custody.State);
        var purse = Life.PurseOf(world, doer);
        Assert.Null(Happenings.HostGathering(world, doer.Id, "party", "x", world.Clock.Day + 1, 18 * 60, 20 * 60));
        var party = Happenings.HostGathering(world, host.Id, "party", "x", world.Clock.Day + 1, 18 * 60, 20 * 60);
        Assert.DoesNotContain(doer.Id, party?.Invited ?? new());
        Passing.Die(world, dead);
        Assert.DoesNotContain(world.Town!.Events, (event2) => event2.State is "planned" or "on" && (event2.HostId == doer.Id || event2.Invited?.Contains(doer.Id) == true));
        Shift.BeginShift(doer, "bakery", world);
        Assert.NotEqual("shift", doer.Action?.Type);
        for (var day = 0; day < 3; day++)
        {
            To(world, 1, 15);
            Assert.Equal(Station.Id, Trail.PlaceOf(doer));
            Assert.Null(Life.EconomyHomeOf(world, doer.Id)?.Employments.FirstOrDefault((job) => job.CharacterId == doer.Id && day >= 2));
        }
        Assert.Equal(custody.Id, Law.CustodyOf(world, doer.Id)!.Id);
    }

    [Fact] // 14: nobody agrees to a child through the bars
    public void TheQuestionAboutAChildFallsWithTheArrest()
    {
        var world = Lane(44);
        var me = world.Agents.First((agent) => agent.Role == "player");
        var (doer, victim, _, _) = Four(world);
        Life.Couple(world, me, doer, "living");
        (me.AgeYears, doer.AgeYears) = (30, 31);
        Family.StateOf(world).Ask = new ChildAsk { From = doer.Id, To = me.Id, Since = Life.Now(world) };
        var item = Did(world, "attempt", doer, victim, doer);
        Arrest(world, item, doer);
        Assert.Null(world.Life!.Family!.Ask);
        Assert.NotNull(Expect.Hindrance(world, me, doer));
    }

    // ---- places

    [Fact] // 15, 16: spots behind the back wall, the way there in a hedge, stairs
    public void EverySpotOfEveryPlaceCanBeWalkedToFromTheStation()
    {
        var world = Lane(45);
        var me = Grownups(world)[0];
        var bad = new List<string>();
        var counted = 0;
        var places = world.Households.Select((home) => home.HomeChunkId).Concat(Workplaces.AllSites.Select((site) => site.ChunkId ?? site.Id)).Concat(new[] { "cinder-green", "cinder-street" }).Distinct().Where((id) => Layout.ChunkById(id) != null).ToList();
        foreach (var place in places)
            foreach (var story in new[] { 0.0, 1.0 })
            {
                var chunk = Layout.ChunkById(place)!;
                if (story == 1 && !world.Objects.Exists((obj) => obj.ChunkId == place && obj.Story == 1)) continue;
                var at = story == 1 ? world.Objects.First((obj) => obj.ChunkId == place && obj.Story == 1) is { } obj1 ? new Spot(obj1.UseX, obj1.UseZ) : default : new Spot((chunk.Bounds.MinX + chunk.Bounds.MaxX) / 2, (chunk.Bounds.MinZ + chunk.Bounds.MaxZ) / 2);
                var item = Crime.Happened(world, "attempt", place, at.X, at.Z, story, "hugo", "maren");
                foreach (var row in Detecting.Around(world, item, place))
                {
                    counted++;
                    (me.X, me.Z, me.Story) = (76, -16.5, 0);
                    if (PoliceTravel.Route(world, me, new Waypoint(row.X, row.Z, row.Story)) is not { } way) { if (!row.Id.EndsWith("/ground", StringComparison.Ordinal)) bad.Add($"{row.Id} {row.X:0.0},{row.Z:0.0},{row.Story} no way"); }
                    else if (way.Count > 0 && double.Hypot(way[^1].X - row.X, way[^1].Z - row.Z) > 2) bad.Add($"{row.Id} ends {double.Hypot(way[^1].X - row.X, way[^1].Z - row.Z):0.0} off");
                }
            }
        Assert.True(counted > 80, $"{counted}");
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }

    [Fact] // 17: the bench of the hearing
    public void FiveCanSitAtAHearing()
    {
        var world = Lane(46);
        for (var n = 0; n < 5; n++)
        {
            var seat = Hearings.Seat(world, n);
            Assert.Equal(Station.Id, Workplaces.InsideWorkplace(seat.X, seat.Z)?.Id);
            Assert.False(Grid.BodyBlocked(seat.X, seat.Z), $"{n}");
            Assert.NotEmpty(Grid.FindPath(76, -10, seat.X, seat.Z, lived: true)!);
        }
    }

    [Fact] // 18: a sheet that stays when all is over
    public void NothingLiesThereOnceItIsSolved()
    {
        var world = Lane(47);
        var (doer, victim, _, _) = Four(world);
        var item = Did(world, "killing", doer, victim, doer);
        Assert.Single(Crime.Scenes(world));
        Arrest(world, item, doer);
        To(world, 1, 11);
        Assert.Equal("solved", item.State);
        Assert.Empty(Crime.Scenes(world));
    }

    // ---- officers

    [Fact] // 19: whose case it cannot be; and a constable who takes a killing
    public void NoOfficerLeadsTheirOwnAndNoConstableAKilling()
    {
        var world = Lane(48);
        var (doer, victim, me, _) = Four(world);
        Kit.Detective(world, doer, false);
        Kit.Detective(world, me, false);
        var item = Did(world, "attempt", doer, victim);
        Assert.False(Crime.Lead(world, item.Id, doer.Id));
        Assert.NotNull(Law.MayArrest(world, item.Id, victim.Id, doer.Id));
        Assert.True(Crime.Lead(world, item.Id, me.Id));
        // A relation comes up afterwards.
        var kin = Grownups(world).First((agent) => agent != doer && agent != victim && agent != me && agent.HouseholdId != me.HouseholdId);
        Life.Couple(world, me, kin, "living");
        // (Ours: since the second review a name alone takes the file from nobody; what is enough for an arrest does.)
        var seen = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "seen", Shows = "chance", Strength = 0.9, Points = kin.Id, Maker = kin.Id, Source = "review", Text = "x", Place = item.Place });
        (seen.State, seen.FoundBy, seen.FoundAt) = ("found", Crime.TOWN, Life.Now(world));
        Detecting.Name(world, item.Id, kin.Id, Crime.TOWN);
        Assert.NotEqual(me.Id, item.Lead);
        Assert.False(Crime.Lead(world, item.Id, me.Id));
    }

    [Fact] // 20: marks out of nothing
    public void NoMarksAreMadeOrLostBySmallCases()
    {
        var bad = new List<string>();
        for (var seed = 501; seed < 509; seed++)
        {
            BuildLife.ResetPublished();
            var world = CrimeSample.NewGame(seed);
            var me = world.Agents.First((agent) => agent.Role == "player");
            Kit.Detective(world, me);
            world.Clock.TimeScale = Time.PACE_SCALE[3];
            var state = Crime.StateOf(world);
            To(world, 5, 12);
            var others = Grownups(world).Where((agent) => agent != me && agent.HouseholdId != me.HouseholdId).ToList();
            foreach (var kind in new[] { "lost", "theft", "vandalism" })
            {
                var (victim, doer) = (others[0], others.First((agent) => agent.HouseholdId != others[0].HouseholdId));
                var item = Crime.Happened(world, kind, victim.HomeChunkId, victim.X, victim.Z, 0, victim.Id, kind == "lost" ? null : doer.Id, "Nia's purse");
                Life.Spend(world, victim, 9);
                item.Marks = 9;
                if (kind == "theft") Life.Spend(world, doer, -9);
                Crime.Reported(world, item, victim.Id);
                if (kind != "lost") Blame(world, item, doer);
                else { var thing = Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "thing", Strength = 0.9, Text = "a purse", Place = item.Place, Source = "review", Spot = $"{item.Place}/ground" }); Detecting.Take(world, item, thing, me.Id); }
                var before = Marks(world);
                if (kind == "lost") { Assert.Null(Settling.Return(world, item.Id, me.Id)); if (Marks(world) != before + 9) bad.Add($"{seed} {kind} {Marks(world) - before}"); Crime.Reopen(world, item.Id, me.Id); Settling.Return(world, item.Id, me.Id); if (Marks(world) != before + 9) bad.Add($"{seed} twice {Marks(world) - before}"); }
                else { Detecting.Name(world, item.Id, doer.Id, me.Id); Assert.Null(Settling.Do(world, item.Id, doer.Id, "amends", me.Id)); if (Math.Abs(Marks(world) - before) > 1e-6) bad.Add($"{seed} {kind} {Marks(world) - before}"); }
            }
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }

    // ---- the heir, the house

    [Fact] // 21, 22: told of an inheritance before anybody knows; moving in with the body
    public void NothingTellsOfADeathNobodyHasFound()
    {
        var world = Lane(49);
        var heir = world.Agents.First((agent) => agent.Role == "player");
        var victim = Grownups(world).First((agent) => agent != heir && agent.HouseholdId != heir.HouseholdId && !Plots.OnlyCarer(world, agent));
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == victim.HouseholdId && agent != victim).ToList()) Life.Relocate(world, other, heir.HouseholdId);
        Family.Ensure(world);
        Family.PersonOf(world, victim.Id)!.Parents = new() { heir.Id };
        Life.Spend(world, victim, -200);
        Actions.TakeNotices(world);
        var all = Marks(world);
        var purse = Life.PurseOf(world, heir);
        var doer = Grownups(world).First((agent) => agent != heir && agent != victim && agent.HouseholdId != heir.HouseholdId);
        var (house, name) = (victim.HomeChunkId, Life.First(victim));
        var item = Crime.Happened(world, "killing", house, victim.X, victim.Z, 0, victim.Id, doer.Id);
        Aftermath.Killed(world, Crime.StateOf(world), item, victim, Life.Now(world));
        Assert.Equal(purse, Life.PurseOf(world, heir), 6);
        Assert.DoesNotContain(house, Lodging.EmptyHouses(world));
        Assert.DoesNotContain(Actions.TakeNotices(world), (line) => line.Contains(name, StringComparison.Ordinal));
        var hud = Hearth.Hud.HudCapture.Capture(world, heir.Id);
        Assert.DoesNotContain(Kit.Words(hud).Select((row) => row.Text), (text) => text.Contains(name, StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(text, "gone|killed|dead|died|left us|moved away", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        Aftermath.Alarm(world, item, heir, Life.Now(world));
        Assert.Equal(all, Marks(world), 6);
        Assert.True(Life.PurseOf(world, heir) > purse);
    }

    [Fact] // 23: having been where it happened is no alibi, asked in every way
    public void NobodySwearsToHavingBeenWithThemAtTheScene()
    {
        var world = Lane(50);
        var (doer, victim, near, _) = Four(world);
        var item = Did(world, "attempt", doer, victim, doer, 0.7);
        item.Alibi = item.Place;
        foreach (var who in new[] { doer, victim, near }) item.Stays.Add(new Stay { Who = who.Id, Place = item.Place, From = item.At - 60, Until = item.At + 60 });
        Detecting.Name(world, item.Id, doer.Id, Crime.TOWN);
        var before = Law.Weigh(world, item, doer.Id).Total;
        Detecting.Ask(world, item.Id, doer.Id, Crime.TOWN, "where", "calm", 0.7);
        foreach (var who in new[] { victim, near }) foreach (var way in Detecting.WAYS) Detecting.Ask(world, item.Id, who.Id, Crime.TOWN, "about", way, 0.7, doer.Id);
        Assert.False(Law.Weigh(world, item, doer.Id).Vouched);
        Assert.True(Law.Weigh(world, item, doer.Id).Total >= before);
    }

    [Fact] // 24: what a threatened player can do about it, twice
    public void AThreatCanBeToldOfAgain()
    {
        var world = Lane(51);
        var me = world.Agents.First((agent) => agent.Role == "player");
        foreach (var other in world.Agents.Where((agent) => agent.HouseholdId == me.HouseholdId && !Grown.Is(agent)).ToList()) (other.AgeYears, other.Life!.Stage) = (30, "adult");
        var doer = Grownups(world).First((agent) => agent != me && agent.HouseholdId != me.HouseholdId);
        doer.Life!.Traits = new() { "grudge-holder", "hot-headed" };
        CrimeMotiveTests.Feud(world, doer.Id, me.Id, 20);
        Crime.StateOf(world).Grudges.Add(new Grudge { Who = doer.Id, Target = me.Id, Kind = "feud", Text = "x", Heat = 95, Since = 0, Eased = Life.Now(world) });
        var (plan, why) = Plots.Begin(world, doer, me);
        Assert.True(plan != null, why);
        Danger.Give(world, plan!, "watched", $"{Life.First(doer)} stood across the way", null);
        var item = Danger.TellPolice(world, me);
        Assert.NotNull(item);
        for (var hour = 0; hour < 60 && item!.Worded == null; hour++) { plan!.Doubt = 0; Go(world, 60); }
        Assert.NotNull(item!.Worded);
        if (plan!.State == "over") return;
        Assert.Contains(Danger.Cards(world).Single((card) => card.Target == me.Id).Out, (way) => way.Id == "police" && way.Label == "The police know");
        Go(world, 1500);
        plan.Doubt = 0;
        Danger.Give(world, plan, "note", "Another note", null);
        Assert.Contains(Danger.Cards(world).Single((card) => card.Target == me.Id).Out, (way) => way.Id == "police" && way.Label == "Tell the police that it goes on");
        Danger.TellPolice(world, me);
        Assert.Null(item.Worded);
        Assert.Equal("open", item.State);
    }
}
