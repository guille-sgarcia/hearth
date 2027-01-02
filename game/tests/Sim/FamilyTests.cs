using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Families (core/Sim/Family): the calendar, having a child, looking after it, school, growing up, dying of old age, and
/// the one gate that keeps romance to grown people. <c>HEARTH_MEASURE=1</c> also runs the long measurement.
/// </summary>
public class FamilyTests
{
    readonly ITestOutputHelper output;
    public FamilyTests(ITestOutputHelper output) => this.output = output;

    static World Lane(double seed = 7)
    {
        var world = Worlds.CreateLane(seed);
        Furnish.Ensure(world);
        Life.Ensure(world);
        SimLoop.Simulate(world, 1);
        return world;
    }

    static Agent P(World world, string id) => world.Agents.First((agent) => agent.Id == id);
    static FamilyState Of(World world) => world.Life!.Family!;

    /// <summary>Two of the lane, living together, near enough in age.</summary>
    static (Agent A, Agent B) Couple(World world, string a = "adele", string b = "ren")
    {
        var (one, two) = (P(world, a), P(world, b));
        if (one.HouseholdId != two.HouseholdId) Life.Relocate(world, two, one.HouseholdId);
        (one.AgeYears, two.AgeYears) = (32, 34);
        Life.Couple(world, one, two, "living");
        Family.Pair(world, a, b);
        return (one, two);
    }

    static void Days(World world, double days, Action<World>? each = null)
    {
        var end = Life.Now(world) + days * 1440;
        while (Life.Now(world) < end)
        {
            SimLoop.Simulate(world, 4);
            each?.Invoke(world);
        }
    }

    // ---- adults only

    [Fact]
    public void RomanceNeedsTwoGrownPeopleNearInAge()
    {
        Assert.False(Grown.Is(17.99));
        Assert.True(Grown.Is(18));
        Assert.False(Grown.Fits(17, 18));
        Assert.False(Grown.Fits(18, 30));
        Assert.False(Grown.Fits(40, 60));
        Assert.True(Grown.Fits(19, 21));
        Assert.True(Grown.Fits(40, 52));
    }

    [Fact]
    public void NoRomanticOfferTopicOrFeelingReachesAnyoneYoung()
    {
        var world = Lane();
        Couple(world);
        var teen = P(world, Expect.Give(world, "adele", "ren", 17)!);
        var other = P(world, Expect.Give(world, "adele", "ren", 16)!);
        foreach (var agent in world.Agents.Where((agent) => agent != teen))
        {
            // Even when a feeling is forced on them it does not hold.
            SocialModel.Nudge(world, agent.Id, teen.Id, ("attraction", 90), ("friendship", 90), ("closeness", 90));
            SocialModel.Nudge(world, teen.Id, agent.Id, ("attraction", 90), ("friendship", 90), ("closeness", 90));
            Assert.Equal(0, SocialModel.Feelings(world, agent.Id, teen.Id).Attraction);
            Assert.Equal(0, SocialModel.Feelings(world, teen.Id, agent.Id).Attraction);
            foreach (var (from, to) in new[] { (agent, teen), (teen, agent) })
            {
                Assert.DoesNotContain(SocialOffers.SocialMenuOf(world, from, to).Offers, (offer) => Grown.IsRomantic(offer.Id));
                Assert.DoesNotContain(Topics.Offered(world, from, to, new[] { from.Id, to.Id }), (topic) => topic.Id == "flirt");
                Assert.False(LifeStages.RomanceFits(world, from, to));
                foreach (var offer in new[] { "kiss", "fond", "partner", "movein", "child", "adopt" }) Assert.False(Grown.Allows(from, to, offer));
            }
        }
        Assert.False(LifeStages.RomanceFits(world, teen, other));
    }

    [Fact]
    public void ATamperedSaveIsClearedOfRomanceWithAnyoneYoung()
    {
        var world = Lane();
        Couple(world);
        var teen = Expect.Give(world, "adele", "ren", 16)!;
        SocialModel.Nudge(world, "nia", teen, ("familiarity", 20));
        var bond = Life.BondOf(world, "nia", teen);
        if (bond == null) world.Life!.Bonds.Add(bond = new PairBond { A = string.CompareOrdinal("nia", teen) < 0 ? "nia" : teen, B = string.CompareOrdinal("nia", teen) < 0 ? teen : "nia" });
        bond.Romance = "dating";
        SocialModel.Feelings(world, "nia", teen).Attraction = 80;
        P(world, "nia").Life!.Wants.Add(new Want { Id = $"kiss:{teen}", Kind = "kiss", Target = teen, Label = "Kiss" });
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Assert.Equal("", Life.RomanceOf(loaded, "nia", teen));
        Assert.Equal(0, SocialModel.Feelings(loaded, "nia", teen).Attraction);
        Assert.DoesNotContain(P(loaded, "nia").Life!.Wants, (want) => want.Target == teen);
    }

    /// <summary>A lane full of young people, on the short calendar so that they grow up as it runs, looked at every few minutes.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(11)]
    public void OverALongRunNoRomanceEverInvolvesAnyoneYoung(double seed)
    {
        var world = Lane(seed);
        foreach (var agent in world.Agents) agent.Role = "resident";
        Couple(world);
        Couple(world, "jonah", "mira");
        Lifespan.Set(world, "short");
        foreach (var (a, b, years) in new[] { ("adele", "ren", 17.0), ("adele", "ren", 11.5), ("jonah", "mira", 16.5), ("jonah", "mira", 15.0) }) Expect.Give(world, a, b, years);
        var young = new HashSet<string>();
        Days(world, 10, (w) =>
        {
            var minors = w.Agents.Where((agent) => agent.AgeYears < 18).Select((agent) => agent.Id).ToHashSet();
            young.UnionWith(minors);
            Assert.DoesNotContain(w.Life!.Bonds, (bond) => bond.Romance.Length > 0 && (minors.Contains(bond.A) || minors.Contains(bond.B)));
            Assert.DoesNotContain(w.Society!.Feelings, (row) => row.Attraction > 0 && (minors.Contains(row.From) || minors.Contains(row.To)));
            Assert.DoesNotContain(w.Society.Groups, (group) => group.Chat?.Topic == "flirt" && group.MemberIds.Any(minors.Contains));
            Assert.DoesNotContain(w.Agents, (agent) => agent.Life!.Wants.Any((want) => want.Kind is "date" or "kiss" or "partner" or "movein" or "child" && (minors.Contains(agent.Id) || minors.Contains(want.Target ?? ""))));
            Assert.DoesNotContain(w.Economy.Households, (home) => home.Employments.Any((job) => minors.Contains(job.CharacterId)));
        });
        // Some of them came of age on the way, and are let go.
        Assert.Contains(young, (id) => world.Agents.Any((agent) => agent.Id == id && agent.AgeYears >= 18));
        // Whoever was already grown when they were a child here stays out of it for good.
        var grew = young.First((id) => P(world, id).AgeYears >= 18);
        P(world, "nia").AgeYears = P(world, grew).AgeYears + 1;
        Assert.False(LifeStages.RomanceFits(world, P(world, "nia"), P(world, grew)));
    }

    // ---- the calendar

    [Fact]
    public void TheCalendarRunsAtThePaceOfTheStageAndTheSettingScalesIt()
    {
        var world = Lane();
        Assert.True(Lifespan.On(world));
        Assert.Equal(8, Lifespan.DaysUntil(world, 0, 5), 6);
        Assert.Equal(28, Lifespan.DaysUntil(world, 5, 18), 6);
        Assert.Equal(112, Lifespan.DaysUntil(world, 18, 65), 6);
        Assert.True(Lifespan.Set(world, "short"));
        Assert.Equal(14, Lifespan.DaysUntil(world, 5, 18), 6);
        Assert.True(Lifespan.Set(world, "long"));
        Assert.Equal(56, Lifespan.DaysUntil(world, 5, 18), 6);
        Assert.True(Lifespan.Set(world, "off"));
        Assert.Null(Lifespan.NextBirthday(world, 30));
        Assert.Equal(8, Lifespan.DaysUntil(world, 0, 5), 6);
        Assert.False(Lifespan.Set(world, "forever"));
        Assert.Equal("off", Lifespan.Of(SaveFormat.LoadWorld(SaveFormat.SaveWorld(world))));
    }

    [Fact]
    public void WithAgeingOffNobodyAgesOrDies()
    {
        var world = Lane();
        Lifespan.Set(world, "off");
        P(world, "hugo").AgeYears = 99;
        var ages = world.Agents.ToDictionary((agent) => agent.Id, (agent) => agent.AgeYears);
        Days(world, 1.2);
        Assert.All(world.Agents, (agent) => Assert.Equal(ages[agent.Id], agent.AgeYears));
        Assert.Equal(9, world.Agents.Count);
    }

    [Fact]
    public void OnlyNewStagesAndRoundNumbersAreKeptAsBirthdays()
    {
        var world = Lane();
        Assert.True(Lifespan.Marked(world, 29.9, 30));
        Assert.True(Lifespan.Marked(world, 12.9, 13.1));
        Assert.False(Lifespan.Marked(world, 33.9, 34.1));
    }

    // ---- having a child

    [Fact]
    public void ACoupleMayAgreeOrNotAndANoWaitsBeforeItIsAskedAgain()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        Assert.Null(Expect.Hindrance(world, a, b));
        Assert.Contains(SocialOffers.SocialMenuOf(world, a, b).Offers, (offer) => offer.Id == "child");
        Assert.Contains(SocialOffers.SocialMenuOf(world, a, b).Offers, (offer) => offer.Id == "adopt");
        b.Life!.Feeling = new Emotion { Name = "content", Strength = 0.5 };
        // How much they lean decides, and it is theirs: close, or sore with each other.
        SocialModel.Feelings(world, "ren", "adele").Closeness = 100;
        var warm = Expect.Leaning(world, b, a);
        SocialModel.Feelings(world, "ren", "adele").Closeness = 0;
        SocialModel.Feelings(world, "ren", "adele").Resentment = 60;
        Assert.True(Expect.Leaning(world, b, a) < warm - 0.25);
        Expect.Refused(world, a, b);
        Assert.Equal("They need a little time", Expect.Hindrance(world, a, b));
        Assert.Contains(a.Memory, (memory) => memory.Kind == "not_ready");
        Days(world, 6.1);
        Assert.NotEqual("They need a little time", Expect.Hindrance(world, a, b));
    }

    [Fact]
    public void OnlyCouplesMayAskAndAnyCoupleMay()
    {
        foreach (var (a, b) in new[] { ("adele", "ren"), ("adele", "nia"), ("jonah", "ren") })
        {
            var world = Lane();
            Assert.NotNull(Expect.Hindrance(world, P(world, a), P(world, b)));
            var (one, two) = Couple(world, a, b);
            Assert.Null(Expect.Hindrance(world, one, two));
            Assert.Null(Expect.Hindrance(world, two, one));
        }
    }

    [Theory]
    [InlineData("pregnancy", 3.4)]
    [InlineData("adoption", 2.4)]
    public void AChildComesAfterAFewDaysAndIsInTheTree(string kind, double days)
    {
        var world = Lane();
        var (a, b) = Couple(world);
        Expect.Begin(world, a, b, kind);
        Assert.Equal("Already expecting", Expect.Hindrance(world, a, b));
        Assert.Equal(kind == "pregnancy", new[] { a, b }.Any((agent) => agent.Life!.Expecting != null));
        // Family and friends hear it first, everyone in the end.
        var row = Of(world).Expecting.Single();
        Assert.Equal(2, row.Told.Count);
        Days(world, days);
        Assert.Empty(Of(world).Expecting);
        Assert.True(row.Known);
        var infant = Assert.Single(Of(world).Infants);
        Assert.Equal(a.HouseholdId, infant.HouseholdId);
        Assert.Contains(world.Objects, (obj) => obj.Kind == "cot" && obj.ChunkId == a.HomeChunkId);
        Assert.Contains(Family.Relation(world, a.Id, infant.Id), new[] { "daughter", "son" });
        Assert.Contains(Family.Relation(world, infant.Id, b.Id), new[] { "mother", "father" });
        Assert.Contains(world.Life!.Journal!.Today.Concat(world.Life.Journal.Days.SelectMany((day) => day.Lines)), (line) => line.Kind == "born");
        // Nobody holds a romance or a job at that age, and they are not on the lane as a resident yet.
        Assert.DoesNotContain(world.Agents, (agent) => agent.Id == infant.Id);
    }

    [Fact]
    public void ThePlayerAnswersForThePlayedHousehold()
    {
        var world = Lane();
        var player = world.Agents.First((agent) => agent.Role == "player");
        var (a, b) = Couple(world, player.Id, "jonah");
        var reply = Expect.Answer(world, b, a, "child", "content");
        Assert.Equal("accept", reply.Kind);
        Expect.Accepted(world, b, a, "child");
        Assert.NotNull(Of(world).Ask);
        Assert.Empty(Of(world).Expecting);
        Assert.Equal("Already asked", Expect.Hindrance(world, a, b));
        Assert.True(Expect.Reply(world, "adoption"));
        Assert.Null(Of(world).Ask);
        Assert.Equal("adoption", Assert.Single(Of(world).Expecting).Kind);
        Assert.False(Expect.Reply(world, "no"));
    }

    [Fact]
    public void TheNeighboursStopWhenTheLaneIsFull()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        for (var i = Family.Heads(world); i < Expect.ROOM; i++) Of(world).Infants.Add(new Infant { Id = $"x{i}", Name = "X", HouseholdId = "maple" });
        Assert.Equal("The lane is full", Expect.Hindrance(world, a, b));
    }

    // ---- care

    [Fact]
    public void ABabyIsFedChangedHeldAndPutToBedByBothAndSlowsTheirNights()
    {
        var world = Lane();
        foreach (var agent in world.Agents) agent.Role = "resident";
        var (a, b) = Couple(world);
        Expect.Give(world, a.Id, b.Id, 0);
        var infant = Of(world).Infants.Single();
        double longest = 0;
        var held = false;
        var carers = new HashSet<string>();
        Days(world, 2.5, (w) =>
        {
            if (infant.Crying is { } since) longest = Math.Max(longest, Life.Now(w) - since);
            held |= infant.Held != null;
            if (infant.Carer != null) carers.Add(infant.Carer);
            if (infant.Held is { } arms) Assert.Equal("baby", P(w, arms).Life!.Carry);
        });
        Assert.True(held);
        Assert.Contains(a.Id, carers);
        Assert.Contains(b.Id, carers);
        Assert.True(longest < 150, $"cried for {longest} minutes");
        Assert.Contains(new[] { a, b }, (agent) => agent.Memory.Any((memory) => memory.Kind == "child"));
    }

    [Fact]
    public void WhenNobodyAtHomeComesANeighbourDoesAndInTheEndTakesThemForADay()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        Expect.Give(world, a.Id, b.Id, 0);
        var infant = Of(world).Infants.Single();
        // Both parents gone from the house for good (as if travelling).
        foreach (var parent in new[] { a, b }) (parent.Role, parent.X, parent.Z) = (parent == a ? "player" : "resident", 60, 2.3);
        foreach (var other in world.Agents.Where((agent) => agent != a && agent.Role == "player")) other.Role = "resident";
        var least = 100.0;
        var stayed = false;
        // (A word first, then a day to do better by, and only then.)
        var end = Life.Now(world) + 8 * 1440;
        while (Life.Now(world) < end && !stayed)
        {
            SimLoop.Simulate(world, 2);
            foreach (var parent in new[] { a, b }) { Actions.CancelAction(world, parent); (parent.X, parent.Z) = (60, 2.3); }
            stayed |= infant.StaysWith != null;
            if (infant.Crying is { } since) least = Math.Min(least, 200 - (Life.Now(world) - since));
        }
        Assert.True(least > 0, "left crying too long");
        Assert.True(stayed);
        Assert.Contains(a.Memory, (memory) => memory.Kind == "helped");
        Assert.True(infant.Fed > 20);
        // They come home again.
        Assert.True(infant.StaysUntil == null || infant.StaysUntil < Life.Now(world) + 1441);
    }

    // ---- growing up

    [Fact]
    public void AtFiveTheyJoinTheLaneWithABedLooksOfTheirParentsAndSchool()
    {
        var world = Lane();
        foreach (var agent in world.Agents) agent.Role = "resident";
        var (a, b) = Couple(world);
        Expect.Give(world, a.Id, b.Id, 4.9);
        var infant = Of(world).Infants.Single();
        Days(world, 0.3);
        Assert.Empty(Of(world).Infants);
        var child = P(world, infant.Id);
        Assert.Equal(infant.Name, child.Name);
        Assert.Equal("child", LifeStages.StageOf(child));
        Assert.True(SocialModel.IsKin(world, child.Id, a.Id));
        Assert.True(SocialModel.Feelings(world, a.Id, child.Id).Closeness >= 40);
        Assert.DoesNotContain(world.Objects, (obj) => obj.Kind == "cot");
        Assert.True(world.Objects.Count((obj) => obj.ChunkId == child.HomeChunkId && ObjectActions.FixtureOf(obj) == "bed") >= 2);
        Assert.Contains(world.Households.First((home) => home.Id == child.HouseholdId).MemberIds, (id) => id == child.Id);
    }

    [Fact]
    public void AChildGoesToSchoolDoesHomeworkAndIsInBedEarly()
    {
        var world = Lane();
        foreach (var agent in world.Agents) agent.Role = "resident";
        var (a, b) = Couple(world);
        var child = P(world, Expect.Give(world, a.Id, b.Id, 8)!);
        // From a Monday morning before six.
        while (Calendar.WeekdayIndex(world.Clock.Day) != 0) world.Clock.Day++;
        world.Clock.Minute = 5 * 60;
        double late = 0, up = 0;
        Days(world, 4, (w) =>
        {
            var minute = w.Clock.Minute;
            if (minute is < 22 * 60 and > 5 * 60) return;
            up++;
            if (SocialModel.PostureOf(child) != "sleep") late++;
        });
        var youth = child.Life!.Youth!;
        Assert.True(youth.SchoolDays >= 3, $"{youth.SchoolDays} days at school");
        Assert.True(youth.HomeworkDays >= 2, $"{youth.HomeworkDays} homeworks");
        Assert.True(late / up < 0.2, $"up {late / up:P0} of the night");
        Assert.DoesNotContain(world.Economy.Households, (home) => home.Employments.Any((job) => job.CharacterId == child.Id));
    }

    [Fact]
    public void WhatHomeWasLikeStaysWithThemWhenTheyGrowUp()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        foreach (var (warm, hard, good) in new[] { (30, 2, true), (3, 25, false) })
        {
            var teen = P(world, Expect.Give(world, a.Id, b.Id, 17)!);
            (teen.Life!.Youth ??= new Youth()).Warm = warm;
            teen.Life.Youth.Hard = hard;
            Upbringing.ComeOfAge(world, teen);
            Assert.Null(teen.Life.Youth);
            Assert.Equal(good, teen.Memory.Single((memory) => memory.Kind == "childhood").Slant > 0);
        }
    }

    [Fact]
    public void AGrownChildMovesIntoAnEmptyHouseAndTheyHaveABedThere()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        var grown = P(world, Expect.Give(world, a.Id, b.Id, 22)!);
        Life.Relocate(world, P(world, "nia"), "cedar");
        world.Households.RemoveAll((home) => home.HomeChunkId == "maple-house");
        world.Economy = world.Economy with { Households = world.Economy.Households.Where((home) => home.Id != "maple").ToList() };
        Assert.Contains("maple-house", Lodging.EmptyHouses(world));
        var made = Lodging.Settle(world, grown, "maple-house", true)!;
        Assert.Equal(new[] { grown.Id }, made.MemberIds);
        Assert.Equal("maple-house", grown.HomeChunkId);
        Assert.Contains(world.Objects, (obj) => obj.ChunkId == "maple-house" && ObjectActions.FixtureOf(obj) == "bed");
        Assert.DoesNotContain("maple-house", Lodging.EmptyHouses(world));
    }

    // ---- the end of a life

    [Fact]
    public void AnElderDiesInTheirSleepIsGrievedGatheredForAndLeavesWhatTheyHad()
    {
        var world = Lane();
        foreach (var agent in world.Agents) agent.Role = "resident";
        var (a, b) = Couple(world);
        var child = Expect.Give(world, a.Id, b.Id, 24)!;
        Life.Relocate(world, P(world, child), "maple");
        Life.Relocate(world, b, "maple");
        a.AgeYears = 95;
        var total = world.Economy.Households.Where((home) => home.Id is "birch" or "maple").Sum((home) => home.Marks);
        Passing.Die(world, a);
        Assert.DoesNotContain(world.Agents, (agent) => agent.Id == a.Id);
        Assert.Equal(95, Family.PersonOf(world, a.Id)!.Aged);
        Assert.Contains(P(world, child).Memory, (memory) => memory.Kind == "grief" && memory.About == a.Id);
        Assert.Contains(world.Town!.Events, (item) => item.Kind == "farewell");
        Assert.Contains(Of(world).Keepsakes, (item) => item.From == a.Id && item.Holder is { } holder && (holder == b.Id || holder == child));
        // The marks go to the family, and the empty house is let go.
        Assert.Equal(total, world.Economy.Households.Where((home) => home.Id is "birch" or "maple").Sum((home) => home.Marks), 3);
        Assert.DoesNotContain(world.Households, (home) => home.Id == "birch");
        // Nothing on the lane still points at them, and the days go on.
        Assert.DoesNotContain(world.Society!.Feelings, (row) => row.From == a.Id || row.To == a.Id);
        Assert.DoesNotContain(world.Life!.Bonds, (bond) => bond.A == a.Id || bond.B == a.Id);
        Assert.DoesNotContain(world.Objects, (obj) => obj.OccupantId == a.Id);
        Days(world, 2);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Assert.NotNull(Family.PersonOf(loaded, a.Id)!.Died);
        Assert.Contains(Family.Relation(loaded, child, a.Id), new[] { "mother", "father" });
    }

    [Fact]
    public void GriefEasesIntoAFondMemory()
    {
        var world = Lane();
        foreach (var agent in world.Agents) agent.Role = "resident";
        var (a, b) = Couple(world);
        Passing.Die(world, a);
        Moods.Refresh(world, b);
        Assert.Contains(b.Life!.Moodlets, (item) => item.Id == "grief");
        var grief = b.Memory.Single((memory) => memory.Kind == "grief");
        var weight = grief.Weight;
        Days(world, 3);
        Assert.True(b.Memory.Single((memory) => memory.Kind == "grief").Weight < weight);
        b.Memory.Single((memory) => memory.Kind == "grief").Weight = 20;
        Days(world, 1.1);
        Assert.DoesNotContain(b.Memory, (memory) => memory.Kind == "grief");
        Assert.Contains(b.Memory, (memory) => memory.Kind == "fond" && memory.About == a.Id);
    }

    [Fact]
    public void ALittleOneAndAChildLeftAloneAreTakenIn()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        var child = Expect.Give(world, a.Id, b.Id, 8)!;
        Expect.Give(world, a.Id, b.Id, 1);
        var infant = Of(world).Infants.Single();
        Passing.Die(world, a);
        Assert.Equal("birch", P(world, child).HouseholdId);
        Passing.Die(world, b);
        var home = P(world, child).HouseholdId;
        Assert.NotEqual("birch", home);
        Assert.NotEmpty(Family.GrownAt(world, home));
        Assert.NotEmpty(Family.GrownAt(world, infant.HouseholdId));
        Assert.Contains(world.Objects, (obj) => obj.Kind == "cot" && obj.ChunkId == Households.HouseholdById(world, infant.HouseholdId)!.HomeChunkId);
        Days(world, 0.5);
    }

    [Fact]
    public void WhenThePlayedPersonDiesPlayPassesToSomeoneGrownInTheFamily()
    {
        var world = Lane();
        var player = world.Agents.First((agent) => agent.Role == "player");
        var (a, b) = Couple(world, player.Id, "jonah");
        Expect.Give(world, a.Id, b.Id, 12);
        Passing.Die(world, a);
        Assert.Equal("jonah", world.Agents.Single((agent) => agent.Role == "player").Id);
    }

    // ---- the house, the tree, the save

    [Fact]
    public void EveryCotStandsClearAndIsReached()
    {
        var bad = new List<string>();
        foreach (var cot in Furnish.COTS)
        {
            var world = Lane();
            var home = world.Households.First((one) => one.HomeChunkId == cot.ChunkId);
            // With every bed the house has a place for.
            while (Furnish.SPARES.Any((piece) => piece.ChunkId == cot.ChunkId && world.Objects.All((obj) => obj.Id != piece.Id)))
            {
                var had = world.Objects.Count;
                home.MemberIds.Add($"guest{home.MemberIds.Count}");
                Furnish.Settle(world, home.Id);
                if (world.Objects.Count == had) break;
            }
            Furnish.Cot(world, home.Id);
            var made = world.Objects.Single((obj) => obj.Id == cot.Id);
            if (made.Unreachable == true) bad.Add($"{cot.Id} cannot be reached");
            // The flight up to a loft is no piece of furniture, but it is as solid.
            foreach (var stair in Hearth.Core.Building.Occupy.WalkField().Stairs.Where((stair) => stair.FromStory == 0))
            {
                var (sx, sz) = Math.Abs(Math.Sin(stair.Rotation)) > 0.5 ? (stair.Width, stair.Run) : (stair.Run, stair.Width);
                if (Math.Abs(stair.Position.X - made.X) < (sx + made.Block!.Sx) / 2 && Math.Abs(stair.Position.Z - made.Z) < (sz + made.Block.Sz) / 2) bad.Add($"{cot.Id} in {stair.Id}");
                if (Math.Abs(stair.Foot.X - made.X) < made.Block.Sx / 2 + 0.3 && Math.Abs(stair.Foot.Z - made.Z) < made.Block.Sz / 2 + 0.3) bad.Add($"{cot.Id} at the foot of {stair.Id}");
            }
            // Nor what the house is dressed with, which the sim has no object for.
            foreach (var def in Builtins.Of(cot.ChunkId).Where((def) => def.ObjectId == null && def.Story == 0 && def.Kind is not ("rug" or "light" or "curtain" or "curtains")))
                if (Math.Abs(def.X - made.X) < (def.Width + made.Block!.Sx) / 2 - 0.05 && Math.Abs(def.Z - made.Z) < (def.Depth + made.Block.Sz) / 2 - 0.05) bad.Add($"{cot.Id} in {def.Id} ({def.Kind} {def.X:0.00},{def.Z:0.00} {def.Width:0.00}x{def.Depth:0.00})");
            foreach (var obj in world.Objects.Where((obj) => obj.ChunkId == cot.ChunkId && obj != made && (obj.Story ?? 0) == 0 && obj.Block != null && obj.Fixture != "rug"))
            {
                if (Math.Abs(obj.X - made.X) < (obj.Block!.Sx + made.Block!.Sx) / 2 && Math.Abs(obj.Z - made.Z) < (obj.Block.Sz + made.Block.Sz) / 2) bad.Add($"{cot.Id} in {obj.Id}");
                if (Math.Abs(obj.UseX - made.X) < made.Block.Sx / 2 + 0.2 && Math.Abs(obj.UseZ - made.Z) < made.Block.Sz / 2 + 0.2) bad.Add($"{cot.Id} stands where {obj.Id} is used from");
            }
            Furnish.PackCot(world, home.Id);
            Assert.DoesNotContain(world.Objects, (obj) => obj.Id == cot.Id);
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }

    [Fact]
    public void TheTreeShowsGenerationsAndTheCardSaysWhoseChildTheyAre()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        var son = P(world, Expect.Give(world, a.Id, b.Id, 24)!);
        var sister = Expect.Give(world, a.Id, b.Id, 9)!;
        Life.Couple(world, son, P(world, "nia"), "partners");
        Family.Pair(world, son.Id, "nia");
        Expect.Give(world, son.Id, "nia", 1);
        var little = Of(world).Infants.Single().Id;
        var rows = FamilyTree.Around(world, son.Id);
        Assert.Equal(3, rows.Count);
        Assert.Equal(new[] { a.Id, b.Id }, rows[0].Select((cell) => cell.Id).OrderBy((id) => id));
        Assert.Contains(rows[1], (cell) => cell.Id == sister && cell.Word is "sister" or "brother");
        Assert.Contains(rows[1], (cell) => cell.Id == "nia" && cell.Word == "partner");
        Assert.Contains(rows[2], (cell) => cell.Id == little && cell.Little);
        Assert.Equal(3, FamilyTree.Around(world, a.Id).Count);
        Assert.Contains(Family.Relation(world, little, a.Id), new[] { "grandmother", "grandfather" });
        Assert.StartsWith("Adele's ", Family.Line(world, sister, a.Id));
        Assert.Contains(Family.Relation(world, sister, little), new[] { "niece", "nephew" });
    }

    [Fact]
    public void AFamilySavesLoadsAndGoesOnTheSame()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        Expect.Give(world, a.Id, b.Id, 9);
        Expect.Give(world, a.Id, b.Id, 0.5);
        Expect.Begin(world, a, b, "pregnancy");
        Days(world, 1.3);
        var text = SaveFormat.SaveWorld(world);
        var loaded = SaveFormat.LoadWorld(text);
        Assert.Equal(Of(world).People.Count, Of(loaded).People.Count);
        Assert.Equal(Of(world).Infants.Select((infant) => (infant.Id, infant.Years, infant.Fed)), Of(loaded).Infants.Select((infant) => (infant.Id, infant.Years, infant.Fed)));
        Assert.Equal(Of(world).Expecting.Single().Due, Of(loaded).Expecting.Single().Due);
        Days(loaded, 0.5);
        Assert.Equal(P(world, a.Id).Life!.Youth?.Grade, P(loaded, a.Id).Life!.Youth?.Grade);
    }

    [Fact]
    public void ASaveFromBeforeFamiliesLoadsAndGetsThem()
    {
        var world = Lane();
        world.Life!.Family = null;
        foreach (var agent in world.Agents) agent.Life!.Youth = null;
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Days(loaded, 0.1);
        Assert.Equal(loaded.Agents.Count, Of(loaded).People.Count);
        Assert.Equal("normal", Lifespan.Of(loaded));
    }

    /// <summary>A lane saved on its ninth day by the last build that knew nothing of families, aged a year a week.</summary>
    [Fact]
    public void ARealSaveFromTheBuildBeforeFamiliesLoadsAndLivesOn()
    {
        var text = System.IO.File.ReadAllText(System.IO.Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", "save-before-families.json"));
        Assert.DoesNotContain("\"family\":", text);
        var world = SaveFormat.LoadWorld(text);
        var ages = world.Agents.ToDictionary((agent) => agent.Id, (agent) => agent.AgeYears);
        Assert.Equal(9, world.Agents.Count);
        Days(world, 1.5);
        Assert.Equal(9, Of(world).People.Count(person => person.Died == null));
        // Nobody jumps an age as the calendar changes under them.
        foreach (var agent in world.Agents) Assert.InRange(agent.AgeYears - ages[agent.Id], 0.2, 1.5);
        Assert.NotNull(Expect.Give(world, "mira", null, 3));
        var again = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        Assert.Single(Of(again).Infants);
    }

    /// <summary>In a corner of Birch House, closer to both walls than a body is wide, where someone once stood for a day.</summary>
    [Fact]
    public void SomeonePressedIntoACornerGetsOutOnTheirOwnSideOfTheWall()
    {
        var world = Lane();
        var adele = P(world, "adele");
        Actions.StopAction(world, adele);
        (adele.X, adele.Z, adele.Story) = (-17.62, 3.38, 0);
        Assert.True(Grid.BodyBlocked(adele.X, adele.Z));
        var far = 0.0;
        Days(world, 0.5, _ => far = Math.Max(far, Math.Abs(adele.X + 17.62) + Math.Abs(adele.Z - 3.38)));
        Assert.True(far > 2, $"went {far:0.0} m");
        (adele.X, adele.Z, adele.Story) = (-17.62, 3.38, 0);
        Assert.True(Actions.StepClear(world, adele));
        Assert.False(Grid.BodyBlocked(adele.X, adele.Z));
        Assert.True(adele.X > -17.9 && adele.Z > 3.1, $"{adele.X:0.00},{adele.Z:0.00} is outside the house");
    }

    [Fact]
    public void ABrokenFamilyInASaveIsPutRight()
    {
        var world = Lane();
        var (a, b) = Couple(world);
        Expect.Give(world, a.Id, b.Id, 2);
        var state = Of(world);
        // Someone their own grandparent, the living marked dead, a baby twice, an ask to nobody, a wrong setting.
        Family.PersonOf(world, a.Id)!.Parents.Add(state.Infants[0].Id);
        Family.PersonOf(world, b.Id)!.Died = 3;
        state.Infants.Add(new Infant { Id = state.Infants[0].Id, Name = "Twice" });
        state.Infants.Add(new Infant { Id = "ghost", Name = "", HouseholdId = "nowhere", Years = 400, Fed = -9 });
        state.Ask = new ChildAsk { From = "nobody", To = a.Id };
        state.Expecting.Add(new Expecting { A = "nobody", B = a.Id });
        state.Span = "eternal";
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world));
        var read = Of(loaded);
        Assert.Null(read.Ask);
        Assert.Empty(read.Expecting);
        Assert.Null(read.Span);
        Assert.Null(Family.PersonOf(loaded, b.Id)!.Died);
        Assert.Equal(2, read.Infants.Count);
        Assert.All(read.Infants, (infant) => Assert.InRange(infant.Years, 0, 5));
        FamilyTree.Around(loaded, a.Id);
        Days(loaded, 0.5);
        Assert.All(Of(loaded).Infants, (infant) => Assert.NotNull(Households.HouseholdById(loaded, infant.HouseholdId)));
    }

    [Fact]
    public void TheParityWorldKnowsNothingOfFamilies()
    {
        var world = Worlds.CreateWorld(7);
        SimLoop.Simulate(world, 30);
        Assert.False(Family.On(world));
        Assert.Null(world.Life?.Family);
    }

    /// <summary>The long measurement (HEARTH_MEASURE=1): population, births, deaths and households over a hundred days.</summary>
    [Fact]
    public void Measure()
    {
        if (Environment.GetEnvironmentVariable("HEARTH_MEASURE") != "1") return;
        foreach (var seed in new[] { 7.0, 42 })
        {
            var world = Lane(seed);
            foreach (var agent in world.Agents) agent.Role = "resident";
            int most = 0, least = 99;
            Days(world, 100, (w) =>
            {
                most = Math.Max(most, Family.Heads(w));
                least = Math.Min(least, w.Agents.Count((agent) => Grown.Is(agent)));
            });
            output.WriteLine($"seed {seed}: {string.Join(", ", Of(world).Counts.Select((row) => $"{row.Key} {row.Value}"))}, most {most}, fewest grown {least}, homes {world.Households.Count}");
            Assert.InRange(most, 9, Expect.ROOM_PLAYED);
            Assert.True(least >= 6);
        }
    }
}
