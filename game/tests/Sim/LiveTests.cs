using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>Live mode: conversations with content, richer object offers and skills, shared meals, autonomy levels, interruptions and the why.</summary>
public class LiveTests
{
    readonly ITestOutputHelper output;

    public LiveTests(ITestOutputHelper output) => this.output = output;

    static Agent P(World w, string id) => w.Agents.First((item) => item.Id == id);

    static World Calm(double seed = 4)
    {
        var w = Worlds.CreateWorld(seed);
        foreach (var agent in w.Agents)
        {
            agent.Action = null;
            agent.Channels = null;
            agent.Queue = new List<QueuedUse>();
        }
        foreach (var obj in w.Objects) obj.OccupantId = null;
        w.Society.Groups.Clear();
        Life.Ensure(w);
        return w;
    }

    static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "tests", "fixtures", name));

    static (double Friendship, double Resentment, double Trust, double Attraction) Axes(World w, string from, string to)
    {
        var row = SocialModel.Feelings(w, from, to);
        return (row.Friendship, row.Resentment, row.Trust, row.Attraction);
    }

    /// <summary>Two people who could fall for each other (not kin, ages that fit, neither taken).</summary>
    static (Agent A, Agent B) Pair(World w)
    {
        foreach (var a in w.Agents)
            foreach (var b in w.Agents)
                if (a.Id != b.Id && a.Role != "player" && b.Role != "player" && LifeStages.RomanceFits(w, a, b) && !Life.Taken(w, a.Id, b.Id) && !Life.Taken(w, b.Id, a.Id))
                    return (a, b);
        throw new InvalidOperationException("no pair");
    }

    [Fact]
    public void JoiningBetweenBeatsAlsoEndsAnAdultsOnlyTopic()
    {
        var w = Calm();
        var (a, b) = Pair(w);
        var child = w.Agents.First(p => p != a && p != b);
        child.AgeYears = 13;
        SocialModel.Feelings(w, a.Id, b.Id).Attraction = 80;
        var group = SocialModel.FormGroup(w, new() { a.Id, b.Id }, "stand", "chat", a.Id, b.Id, 10);
        Assert.Contains(Topics.Offered(w, a, b, group.MemberIds), t => t.Id == "flirt");
        group.Chat = new ChatState { Topic = "flirt" };
        SocialOffers.PerformSocial(w, child, a, "join");
        Assert.Contains(child.Id, group.MemberIds);
        Assert.NotEqual("flirt", group.Chat?.Topic);
        Assert.DoesNotContain(Topics.Offered(w, a, b, group.MemberIds), t => t.Id == "flirt");
    }

    [Fact]
    public void JoiningBetweenBeatsRetiresGossipOnlyWhenItsSubjectArrives()
    {
        var w = Calm();
        var tess = P(w, "tess");
        var group = SocialModel.FormGroup(w, new() { "tess", "jonah" }, "stand", "chat", "tess", "jonah", 10);
        group.Chat = new ChatState { Topic = "gossip", About = "mira", Line = "Mira has been so kind lately.", Beats = 3 };
        SocialOffers.PerformSocial(w, P(w, "ren"), tess, "join");
        Assert.Equal("gossip", group.Chat.Topic);
        SocialOffers.PerformSocial(w, P(w, "mira"), tess, "join");
        Assert.Contains("mira", group.MemberIds);
        Assert.Empty(group.Chat.Topic);
        Assert.Empty(group.Chat.Line);
        Assert.Equal(3, group.Chat.Beats);
    }

    [Fact]
    public void AResidentTooHungryToChatHeadsForFoodEvenNearAFriend()
    {
        var w = Worlds.CreateLane(42);
        w.Clock.Minute = 18 * 60 + 24;
        var ren = P(w, "ren");
        var tess = P(w, "tess");
        (ren.X, ren.Z, tess.X, tess.Z) = (25, 6, 26, 6);
        ren.Needs.Social = 0;
        ren.Traits.Sociability = 1;
        ren.SocialCooldown = 0;
        Hearth.Core.Sim.Relationships.ShiftAffinity(w, ren.Id, tess.Id, 95);
        ren.Needs.Hunger = 80;
        Assert.Equal("seek", Decisions.ChooseIntent(w, ren).Type);
        ren.Needs.Hunger = 12;
        Assert.Equal("eat", Decisions.ChooseIntent(w, ren).Type);
    }

    [Fact]
    public void AnUmbrellaIsUpOnFootInTheRainAndNowhereElse()
    {
        var w = Calm();
        var a = P(w, "jonah");
        (a.X, a.Z) = (0, 0);
        while (Weathers.IsSheltered(a.X, a.Z)) a.Z += 1;
        var (wet, dry) = (false, false);
        for (int block = 0; block < 400 && !(wet && dry); block++)
        {
            w.Clock.Day = 1 + block / 8;
            w.Clock.Minute = block % 8 * 180 + 10;
            var rain = Weathers.WeatherOf(w).Kind is "rain" or "storm";
            if (rain ? wet : dry) continue;
            a.Action = null;
            Assert.Equal(rain ? "umbrella" : null, Live.Held(w, a));
            a.Action = new Hearth.Core.Sim.Action { Type = "go" };
            Assert.Equal(rain ? "umbrella" : null, Live.Held(w, a));
            a.Action = new Hearth.Core.Sim.Action { Type = "use" };
            Assert.Null(Live.Held(w, a));
            if (rain) wet = true; else dry = true;
        }
        Assert.True(wet && dry);
    }

    // ---- conversations

    [Fact]
    public void ALineThatLandsWarmsAndOneThatOffendsSours()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        var before = Axes(w, "ren", "jonah");
        Chatter.Apply(w, jonah, ren, new TopicOption("joke", "Joke", 1), "lands", true);
        var warmed = Axes(w, "ren", "jonah");
        Assert.True(warmed.Friendship > before.Friendship);
        Assert.Contains(ren.Memory, (m) => m.Kind == "good_talk" && m.About == "jonah");

        Chatter.Apply(w, jonah, ren, new TopicOption("tease", "Tease", 1), "offends", true);
        var soured = Axes(w, "ren", "jonah");
        Assert.True(soured.Friendship < warmed.Friendship);
        Assert.True(soured.Resentment > warmed.Resentment);
        Assert.True(soured.Trust < warmed.Trust);
        var hurt = ren.Memory.Last((m) => m.Kind == "offended");
        Assert.Equal("jonah", hurt.About);
        Assert.True(hurt.Slant < 0);

        // Falling flat only makes them a little more familiar; an overheard line counts for less.
        var flat = Axes(w, "ren", "jonah");
        Chatter.Apply(w, jonah, ren, new TopicOption("weather", "The weather", 1), "flat", true);
        Assert.Equal(flat.Friendship, Axes(w, "ren", "jonah").Friendship);
        var adele = P(w, "adele");
        var heard = Axes(w, "adele", "jonah");
        Chatter.Apply(w, jonah, adele, new TopicOption("joke", "Joke", 1), "lands", false);
        Assert.True(Axes(w, "adele", "jonah").Friendship >= heard.Friendship);
        Assert.DoesNotContain(adele.Memory, (m) => m.Kind == "good_talk" && m.About == "jonah");
    }

    [Fact]
    public void HowALineLandsDependsOnTheListener()
    {
        var w = Calm();
        var (a, b) = Pair(w);
        var flirt = new TopicOption("flirt", "Flirt", 1);
        var keen = SocialModel.Feelings(w, b.Id, a.Id);
        keen.Attraction = 95;
        keen.Friendship = 70;
        for (var salt = 0; salt < 12; salt++) Assert.Equal("lands", Chatter.Outcome(w, a, b, flirt, salt));
        keen.Attraction = 0;
        keen.Friendship = 20;
        keen.Resentment = 40;
        for (var salt = 0; salt < 12; salt++) Assert.NotEqual("lands", Chatter.Outcome(w, a, b, flirt, salt));
        Assert.Contains(Enumerable.Range(0, 12).Select((salt) => Chatter.Outcome(w, a, b, flirt, salt)), (o) => o == "offends");
        // A safe topic is at worst awkward.
        for (var salt = 0; salt < 12; salt++) Assert.NotEqual("offends", Chatter.Outcome(w, a, b, new TopicOption("weather", "The weather", 1), salt));
    }

    [Fact]
    public void GossipComesOnlyFromWhatTheSpeakerKnows()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        var present = new List<string> { "jonah", "ren" };
        jonah.Memory.RemoveAll((m) => m.Kind != null);
        Life.BondOf(w, "jonah", "ren");
        var bond = w.Life!.Bonds.FirstOrDefault((b) => b.A == "jonah" && b.B == "ren" || b.A == "ren" && b.B == "jonah");
        if (bond == null) w.Life.Bonds.Add(bond = new PairBond { A = "jonah", B = "ren" });
        bond.Stage = "friend";
        Assert.DoesNotContain(Topics.Offered(w, jonah, ren, present), (t) => t.Id == "gossip");
        var known = Life.Remember(w, jonah, "argument", "Adele picked a fight with me", "adele", -0.7, 60);
        var gossip = Topics.Offered(w, jonah, ren, present).Single((t) => t.Id == "gossip");
        Assert.Equal("adele", gossip.About);
        Assert.Equal(known.Id, gossip.MemoryId);
        // Nobody gossips about someone standing there.
        Assert.DoesNotContain(Topics.Offered(w, jonah, ren, new List<string> { "jonah", "ren", "adele" }), (t) => t.Id == "gossip");
        (jonah.X, jonah.Z, ren.X, ren.Z) = (0, 0, 1, 0);
        Chatter.Apply(w, jonah, ren, gossip, "lands", true);
        var heard = ren.Memory.Single((m) => m.From == known.Id);
        Assert.Equal("adele", heard.About);
        Assert.Equal("jonah", heard.Heard);
        Assert.True(heard.Slant < 0);
    }

    [Fact]
    public void ThePlayerCanPickATopic()
    {
        var w = Calm();
        var mira = P(w, "mira");
        var jonah = P(w, "jonah");
        jonah.X = mira.X + 0.8;
        jonah.Z = mira.Z;
        jonah.Story = mira.Story;
        var listed = Chatter.TopicsFor(w, mira, jonah);
        Assert.Contains(listed, (t) => t.Id == "work");
        var line = Actions.OfferSocial(w, mira, "jonah", "topic:work");
        Assert.False(string.IsNullOrEmpty(line));
        var group = SocialModel.SharedGroup(w, "mira", "jonah");
        Assert.NotNull(group);
        Assert.Equal("work", group!.Chat!.Asked);
        for (var i = 0; i < 80 && group.Chat.Beats == 0; i++) SimLoop.Simulate(w, 1);
        Assert.Equal("mira", group.Chat.SpeakerId);
        Assert.Equal("work", group.Chat.Topic);
        Assert.Contains("Harbor", group.Chat.Line);
        var seen = Chatter.ViewOf(w, mira);
        Assert.True(seen?.Speaker);
        Assert.Equal("Work", seen?.Label);
    }

    [Fact]
    public void APickedTopicWithSomeoneAcrossTheRoomWalksOverAndRaisesIt()
    {
        // Mira at her desk, Adele on the sofa nearly 7 m away: the topic starts a talk, and the walk
        // over must not be dropped (it was: the pair sat in a group with nobody talking).
        var w = Worlds.CreateLane(7);
        w.Clock.Minute = 11 * 60;
        var mira = P(w, "mira");
        var line = Actions.OfferSocial(w, mira, "adele", "topic:joke");
        Assert.False(string.IsNullOrEmpty(line));
        Assert.NotNull(mira.Action);
        string? raised = null;
        for (var i = 0; i < 120 && raised == null; i++)
        {
            SimLoop.Simulate(w, 0.5);
            if (SocialModel.SharedGroup(w, "mira", "adele")?.Chat is { Topic.Length: > 0 } chat) raised = chat.Topic;
        }
        Assert.Equal("joke", raised);
    }

    // ---- objects, skills and meals

    [Fact]
    public void PiecesOfferMoreAndSomeOnlyInAMood()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var fridge = w.Objects.First((o) => o.Id == "ash-fridge");
        var bed = w.Objects.First((o) => o.Id == "ash-bed");
        var desk = w.Objects.First((o) => o.Id == "ash-desk");
        var ids = LiveOffers.For(w, jonah, fridge).Select((o) => o.Id).ToList();
        Assert.Contains("cook-quick", ids);
        Assert.Contains("cook-meal", ids);
        Assert.Contains("cook-family", ids);
        Assert.DoesNotContain("cook-angry", ids);
        Assert.Contains(LiveOffers.For(w, jonah, desk), (o) => o.Id == "write");
        Assert.DoesNotContain(LiveOffers.For(w, jonah, bed), (o) => o.Id == "cry");
        jonah.Life!.Feeling = new Emotion { Name = "angry", Strength = 0.8 };
        Assert.Contains(LiveOffers.For(w, jonah, fridge), (o) => o.Id == "cook-angry");
        Assert.Contains(LiveOffers.For(w, jonah, bed), (o) => o.Id == "brood");
        jonah.Life.Feeling = new Emotion { Name = "sad", Strength = 0.8 };
        Assert.Contains(LiveOffers.For(w, jonah, bed), (o) => o.Id == "cry");
        // The parity sim sees none of them.
        w.LifeOff = true;
        Assert.Empty(LiveOffers.For(w, jonah, fridge));
        w.LifeOff = false;
        // And they queue like any other offer.
        Assert.True(Actions.QueueUse(w, jonah, "ash-desk", "write").Ok);
    }

    [Fact]
    public void CookingGrowsTheSkillAndTheSkillMakesBetterMeals()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        double Average()
        {
            double sum = 0;
            for (var i = 0; i < 40; i++)
            {
                w.Clock.Minute = 600 + i;
                sum += LiveOffers.Quality(w, jonah, "cook-meal");
            }
            return sum / 40;
        }
        var novice = Average();
        var counter = w.Objects.First((o) => o.Id == "ash-fridge");
        for (var i = 0; i < 30; i++)
        {
            LiveOffers.OnFinished(w, jonah, "work", "cook", counter, LiveOffers.COOK_MEAL);
            w.Clock.Day++;
        }
        Assert.True(Skills.Level(jonah, "cooking") >= 3, $"cooking {Skills.Points(jonah, "cooking")}");
        Assert.True(Average() > novice + 0.25);
    }

    [Theory]
    [InlineData("logic", LiveOffers.STUDY, "work", 14)]
    [InlineData("writing", LiveOffers.WRITE, "work", 16)]
    [InlineData("cooking", LiveOffers.COOK_FAMILY, "cook", 16)]
    [InlineData("cooking", LiveOffers.COOK_QUICK, "cook", 5)]
    [InlineData("cooking", LiveOffers.COOKBOOK, "read", 10)]
    public void GrindingHomeSkillsTakesAtLeastTenDays(string skill, string label, string clip, int minutes)
    {
        var w = Calm();
        var a = P(w, "mira");
        void Finish() => LiveOffers.OnFinished(w, a, "work", clip, null, label);
        Finish();
        var first = Skills.Points(a, skill);
        Finish();
        Assert.InRange(Skills.Points(a, skill) - first, 0.01, first * 0.16);
        for (var day = 1; day <= 24; day++)
        {
            for (var i = 0; i < 1440 / minutes; i++) Finish();
            if (day == 1)
            {
                w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z"));
                a = P(w, "mira");
                Finish();
                LiveOffers.OnFinished(w, a, "work", "read", null, LiveOffers.COOKBOOK);
                Assert.InRange(Skills.Points(a, skill), first, 9.00001);
            }
            if (day <= 10) Assert.True(Skills.Level(a, skill) < 5);
            w.Clock.Day++;
        }
        Assert.Equal(5, Skills.Level(a, skill));
    }

    [Fact]
    public void AMealCookedForTheHouseholdIsSharedAndRemembered()
    {
        var w = Calm();
        var adele = P(w, "adele");
        var ren = P(w, "ren");
        Assert.Equal(adele.HouseholdId, ren.HouseholdId);
        var kitchen = w.Objects.First((o) => o.ChunkId == adele.HomeChunkId && ObjectActions.FixtureOf(o) == "cupboard");
        Assert.Contains(LiveOffers.For(w, adele, kitchen), (o) => o.Id == "cook-family");
        LiveOffers.OnFinished(w, adele, "work", "cook", kitchen, LiveOffers.COOK_FAMILY);
        var meal = LiveOffers.MealFor(w, adele.HouseholdId);
        Assert.NotNull(meal);
        Assert.True(meal!.Servings >= 2);
        // Ren is drawn to it, eats, and feels it; Adele remembers how it went down.
        Assert.True(LiveOffers.IntentBias(w, ren, Intent.Use("eat", kitchen.Id)) > 0);
        LiveOffers.OnFinished(w, ren, "eat", "dish", kitchen, "Grab a dish");
        Assert.Contains(ren.Life!.Moodlets, (m) => m.Id == "meal" && m.Label.Contains("Adele's"));
        Assert.Contains(adele.Memory, (m) => m.Kind == "cooked" && m.About == "ren");
        Assert.Contains(ren.Memory, (m) => m.Kind == "meal" && m.About == "adele");
        Assert.Equal(0, LiveOffers.IntentBias(w, ren, Intent.Use("eat", kitchen.Id)));
    }

    // ---- autonomy

    [Fact]
    public void LowAutonomyTakesOnlyPressingNeeds()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        Assert.True(Autonomy.Set(w, jonah, "low"));
        var eat = Intent.Use("eat", "ash-fridge");
        jonah.Needs.Hunger = 80;
        Assert.False(Autonomy.Allows(w, jonah, eat));
        jonah.Needs.Hunger = 20;
        Assert.True(Autonomy.Allows(w, jonah, eat));
        Assert.False(Autonomy.Allows(w, jonah, Intent.Wander()));
        Assert.True(Autonomy.Allows(w, jonah, new Intent { Type = "job", WorkplaceId = "bakery" }));
        Autonomy.Set(w, jonah, "full");
        Assert.True(Autonomy.Allows(w, jonah, Intent.Wander()));
        Assert.Null(jonah.Life!.Autonomy);
    }

    [Fact]
    public void WithAutonomyOffNobodyStartsAnythingOnTheirOwn()
    {
        var w = Worlds.CreateLane(7);
        Life.Ensure(w);
        var ren = P(w, "ren");
        Assert.True(Autonomy.Set(w, ren, "off"));
        Actions.StopAction(w, ren);
        ren.Queue = new List<QueuedUse>();
        var step = 1 / Time.DEFAULT_TIMESCALE;
        var end = w.Clock.Day + 1;
        var talks = 0;
        while (w.Clock.Day < end)
        {
            SimLoop.Simulate(w, step);
            foreach (var action in Channels.RunningActivities(ren))
            {
                // The job's hours still run (the commute and the shift), and they answer when spoken to.
                if (action.Type is "shift" or "ride") continue;
                if (action.Type == "go" && action.Next?.Type is "board" or "arrive" or "shift") continue;
                if (action.Type == "talk" || (action.Type == "go" && action.Next?.Type == "talk"))
                {
                    var group = SocialModel.GroupOf(w, ren.Id);
                    Assert.True(group == null || group.StartedBy != ren.Id, "ren started a talk");
                    talks++;
                    continue;
                }
                Assert.Fail($"ren started a {action.Type} ({action.Next?.Type ?? action.Verb}) at day {w.Clock.Day} {Time.FormatClock(w.Clock.Minute)}");
            }
        }
        output.WriteLine($"substeps in talks: {talks}");
        Assert.Equal("", ren.Life!.Why);
    }

    [Fact]
    public void AResidentsChoiceSaysWhy()
    {
        var w = Worlds.CreateLane(7);
        for (var i = 0; i < 60; i++) SimLoop.Simulate(w, 2);
        var explained = w.Agents.Where((a) => a.Role != "player" && a.Life!.Why.Length > 0).ToList();
        Assert.NotEmpty(explained);
        foreach (var a in explained)
        {
            output.WriteLine($"{a.Id}: {a.Life!.WhyWhat} — {a.Life.Why}");
            Assert.True(a.Life.Why.Split(" · ").Length <= 3);
            Assert.False(string.IsNullOrEmpty(a.Life.WhyWhat));
        }
    }

    // ---- interruptions

    static Conversation Chat(World w, Agent a, Agent b)
    {
        b.X = a.X + 0.9;
        b.Z = a.Z;
        b.Story = a.Story;
        a.Needs.Social = 30;
        b.Needs.Social = 30;
        Actions.OfferSocial(w, a, b.Id, "chat");
        var group = SocialModel.SharedGroup(w, a.Id, b.Id);
        Assert.NotNull(group);
        var now = Life.Now(w);
        group!.Chat = new ChatState { Topic = "small_talk", SpeakerId = a.Id, ToId = b.Id, Line = "Busy day?", At = now, Next = now + Chatter.BEAT_MINUTES, Beats = 1 };
        return group;
    }

    [Fact]
    public void APolitePersonFinishesTheLineBeforeGoingToEat()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        var group = Chat(w, jonah, ren);
        ren.Traits.Sociability = 0.9;
        ren.Needs.Hunger = 5;
        Autonomy.Interrupts(w);
        Assert.Equal("Starving", ren.Life!.Leaving);
        Assert.Contains("ren", group.MemberIds);
        group.Chat!.Next = Life.Now(w);
        Chatter.Tick(w);
        Assert.Null(SocialModel.GroupOf(w, "ren"));
        Assert.Null(ren.Life.Leaving);
    }

    [Fact]
    public void TalkTiresAndThePopularGetARest()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        var group = Chat(w, jonah, ren);
        ren.Life!.Talked = Live.TALKED_OUT - 0.5;
        Live.Stamina(w);
        Assert.Equal("Talked out", ren.Life.Leaving);
        Assert.True(Live.TalkedOut(ren));
        group.Chat!.Next = Life.Now(w);
        Chatter.Tick(w);
        Assert.Null(SocialModel.GroupOf(w, "ren"));
        // Talk ebbs away after: an hour apart and they are ready for company again.
        for (var i = 0; i < 60; i++) Live.Stamina(w);
        Assert.False(Live.TalkedOut(ren));
        // The player's person is never told to stop talking.
        jonah.Role = "player";
        jonah.Life!.Talked = 1000;
        Assert.False(Live.TalkedOut(jonah));
    }

    [Fact]
    public void ARudePersonWalksOffMidSentence()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        Chat(w, jonah, ren);
        ren.Traits.Sociability = 0.1;
        ren.Traits.Diligence = 0.1;
        ren.Needs.Hunger = 5;
        Autonomy.Interrupts(w);
        Assert.Null(SocialModel.GroupOf(w, "ren"));
        Assert.Contains(jonah.Life!.Moodlets, (m) => m.Id == "cut-ren");
    }

    [Fact]
    public void AnUrgentNeedBreaksIntoAnActivity()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        Assert.True(Actions.QueueUse(w, jonah, "ash-desk", "write").Ok);
        for (var i = 0; i < 40 && jonah.Action?.Type != "use"; i++) SimLoop.Simulate(w, 0.5);
        Assert.Equal("use", jonah.Action?.Type);
        jonah.Needs.Hunger = 4;
        Autonomy.Interrupts(w);
        Assert.True(jonah.Action == null || jonah.Action.Stage == "exit", $"{jonah.Action?.Type} {jonah.Action?.Stage}");
        // The player's own person is never overruled.
        var mira = P(w, "mira");
        Assert.True(Actions.QueueUse(w, mira, "ash-sofa", "sit").Ok);
        mira.Needs.Hunger = 4;
        Autonomy.Interrupts(w);
        Assert.NotNull(mira.Action);
    }

    // ---- saves

    [Fact]
    public void LiveStateSurvivesASaveAndOldSavesLoad()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        Autonomy.Set(w, jonah, "low");
        Autonomy.Set(w, ren, "off");
        Skills.Practice(jonah, "cooking", 30);
        var kitchen = w.Objects.First((o) => o.ChunkId == P(w, "adele").HomeChunkId && ObjectActions.FixtureOf(o) == "cupboard");
        LiveOffers.OnFinished(w, P(w, "adele"), "work", "cook", kitchen, LiveOffers.COOK_FAMILY);
        Chat(w, jonah, ren);
        var raw = SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z");
        var back = SaveFormat.LoadWorld(raw);
        Assert.Equal("low", Autonomy.LevelOf(P(back, "jonah")));
        Assert.Equal("off", Autonomy.LevelOf(P(back, "ren")));
        Assert.Equal(Skills.Points(jonah, "cooking"), Skills.Points(P(back, "jonah"), "cooking"));
        Assert.NotNull(LiveOffers.MealFor(back, P(back, "adele").HouseholdId));
        Assert.Equal("small_talk", SocialModel.GroupOf(back, "jonah")?.Chat?.Topic);
        // Saving what was loaded gives the same file again.
        var again = SaveFormat.SaveWorld(back, "2026-01-01T00:00:00.000Z");
        Assert.Equal(again, SaveFormat.SaveWorld(SaveFormat.LoadWorld(again), "2026-01-01T00:00:00.000Z"));

        // Broken live data is repaired, not fatal.
        var node = JsonNode.Parse(raw)!;
        var agents = node["world"]?["agents"]?.AsArray() ?? node["agents"]!.AsArray();
        foreach (var agent in agents)
        {
            if (agent!["life"] is JsonObject life) life["autonomy"] = "banana";
            if (agent["skills"] is JsonArray skills) skills.Add(new JsonObject { ["id"] = "juggling", ["part"] = "life", ["tick"] = 5 });
        }
        var repaired = SaveFormat.LoadWorld(node.ToJsonString());
        Assert.All(repaired.Agents, (a) => Assert.Equal("full", Autonomy.LevelOf(a)));
        Assert.DoesNotContain(repaired.Agents.SelectMany((a) => a.Skills ?? new List<Skill>()), (s) => s.Id == "juggling");
        Assert.Equal(Skills.Points(jonah, "cooking"), Skills.Points(P(repaired, "jonah"), "cooking"));
    }

    [Fact]
    public void ATypeScriptSaveFromBeforeLiveModeLoadsAndLives()
    {
        var w = SaveFormat.LoadWorld(Fixture("save-seed7-6h.json"));
        Assert.All(w.Agents, (a) => Assert.Equal("full", Autonomy.LevelOf(a)));
        Assert.All(w.Society?.Groups ?? new List<Conversation>(), (g) => Assert.Null(g.Chat));
        for (var i = 0; i < 30; i++) SimLoop.Simulate(w, 4);
        Assert.All(w.Agents, (a) => Assert.NotNull(a.Life));
    }

    // ---- a week

    [Fact]
    public void AWeekOfConversationsHasContent()
    {
        var w = Worlds.CreateLane(42);
        var step = 1 / Time.DEFAULT_TIMESCALE;
        var end = w.Clock.Day + 7;
        var seen = new HashSet<string>();
        var topics = new Dictionary<string, int>();
        var outcomes = new Dictionary<string, int>();
        var gossip = 0;
        // (An awkward moment comes some five times in a week, and in one week of sixteen not at all: for that one a second and a third may pass.)
        while (w.Clock.Day < end || w.Clock.Day < end + 14 && !outcomes.ContainsKey("awkward"))
        {
            SimLoop.Simulate(w, step);
            foreach (var group in w.Society.Groups)
            {
                var chat = group.Chat;
                if (chat == null || chat.Topic.Length == 0 || !seen.Add(group.Id + "|" + chat.Beats)) continue;
                topics[chat.Topic] = topics.GetValueOrDefault(chat.Topic) + 1;
                foreach (var r in chat.Reactions) outcomes[r.Kind] = outcomes.GetValueOrDefault(r.Kind) + 1;
                // The speaker is in the talk, or has just stepped out of it (and into no other).
                Assert.True(group.MemberIds.Contains(chat.SpeakerId) || SocialModel.GroupOf(w, chat.SpeakerId) == null, $"{chat.SpeakerId} speaks in a talk they are not in");
                if (chat.Topic != "gossip") continue;
                gossip++;
                // Gossip draws on a memory the speaker holds, about the person named, who is not in the talk.
                var speaker = P(w, chat.SpeakerId);
                var memory = speaker.Memory.FirstOrDefault((m) => m.Id == chat.MemoryId);
                Assert.NotNull(memory);
                Assert.Equal(chat.About, memory!.About);
                Assert.DoesNotContain(chat.About, group.MemberIds);
            }
        }
        output.WriteLine(string.Join(" ", topics.OrderByDescending((kv) => kv.Value).Select((kv) => $"{kv.Key}={kv.Value}")));
        output.WriteLine(string.Join(" ", outcomes.Select((kv) => $"{kv.Key}={kv.Value}")));
        Assert.True(seen.Count >= 60, $"only {seen.Count} beats");
        Assert.True(topics.Count >= 7, $"only {topics.Count} topics");
        Assert.True(outcomes.GetValueOrDefault("lands") > 0 && outcomes.GetValueOrDefault("flat") > 0 && outcomes.GetValueOrDefault("awkward") > 0);
        foreach (var agent in w.Agents)
        {
            Assert.True(agent.Needs.Hunger > 0 || agent.Role == "player", $"{agent.Id} starved");
        }
        Assert.Contains(w.Agents, (a) => Skills.Points(a, "charisma") > 0);
        Assert.Contains(w.Agents, (a) => Skills.Points(a, "cooking") > 0);
    }
}
