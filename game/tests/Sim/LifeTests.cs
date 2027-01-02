using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>The life layer: memories that matter, moods with causes, wants and fears, bond arcs, life stages.</summary>
public class LifeTests
{
    readonly ITestOutputHelper output;

    public LifeTests(ITestOutputHelper output) => this.output = output;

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

    static void Talk(World w, string tone, params string[] ids)
    {
        var group = SocialModel.FormGroup(w, ids.ToList(), "stand", tone, ids[0], ids[1], 10);
        Actions.FinishSocial(w, group.Id);
    }

    static void Hours(World w, double hours)
    {
        for (var i = 0; i < hours; i++) SimLoop.Simulate(w, 40);
    }

    // ---- memories and gossip

    [Fact]
    public void ATalkLeavesANotableMemoryThatFadesSlowerThanTheJournal()
    {
        var w = Calm();
        Talk(w, "confide", "adele", "ren");
        var memory = P(w, "ren").Memory.Last((item) => item.Kind == "confided");
        Assert.Equal("adele", memory.About);
        Assert.True(memory.Slant > 0);
        Assert.True(memory.Fade < 0.035);
        var before = memory.Weight!.Value;
        Memories.FadeMemories(P(w, "ren"), 600);
        Assert.InRange(memory.Weight!.Value, before - 600 * Life.NOTABLE_FADE - 1e-9, before - 600 * Life.NOTABLE_FADE + 1e-9);
    }

    [Fact]
    public void AnArgumentHurtsBothAndTheOneStartedOnMore()
    {
        var w = Calm();
        Talk(w, "fight", "jonah", "nia");
        var started = P(w, "jonah").Memory.Last((item) => item.Kind == "argument");
        var taken = P(w, "nia").Memory.Last((item) => item.Kind == "argument");
        Assert.True(started.Slant < 0 && taken.Slant < started.Slant);
        Assert.Equal("Jonah picked a fight with me", taken.Text);
    }

    [Fact]
    public void ChoresDoNotPushNotableMemoriesOutOfTheJournal()
    {
        var w = Calm();
        Talk(w, "meal", "adele", "ren");
        var ren = P(w, "ren");
        for (var i = 0; i < 40; i++) Memories.RecordMemory(w, ren, new MemoryInput { Text = $"Chore {i}", Weight = 90 });
        Assert.Contains(ren.Memory, (item) => item.Kind == "meal");
        Assert.True(ren.Memory.Count((item) => !item.Notable) <= 16);
    }

    [Fact]
    public void GossipPassesAStrongMemoryOnWeakerAndShiftsTheListenersView()
    {
        var w = Calm();
        var mira = P(w, "mira");
        (mira.X, mira.Z, P(w, "jonah").X, P(w, "jonah").Z) = (0, 0, 1, 0);
        Life.Remember(w, mira, "argument", "Nia picked a fight with me", "nia", -0.8, 80);
        SocialModel.Nudge(w, "jonah", "mira", ("trust", 40));
        var before = SocialModel.Feelings(w, "jonah", "nia").Friendship;
        // Gossip is not certain; over a few talks a strong memory gets told.
        for (var i = 0; i < 6 && !P(w, "jonah").Memory.Any((item) => item.Kind == "heard"); i++)
        {
            w.Clock.Minute += 30;
            Talk(w, "chat", "mira", "jonah");
        }
        var heard = P(w, "jonah").Memory.Single((item) => item.Kind == "heard");
        Assert.Equal("nia", heard.About);
        Assert.Equal("mira", heard.Heard);
        Assert.True(heard.Slant < 0 && heard.Slant > -0.8);
        Assert.True(heard.Weight < 80);
        Assert.True(SocialModel.Feelings(w, "jonah", "nia").Friendship < before);
        // Told once: the same memory is not heard twice.
        w.Clock.Minute += 30;
        Talk(w, "chat", "mira", "jonah");
        Assert.Single(P(w, "jonah").Memory, (item) => item.Kind == "heard");
    }

    [Fact]
    public void MemoriesBiasWhoAPersonSeeksOut()
    {
        var w = Calm();
        var ren = P(w, "ren");
        var neutral = Life.SeekBias(w, ren, "nia");
        Life.Remember(w, ren, "gift", "Nia brought me a gift", "nia", 0.8, 70);
        Assert.True(Life.SeekBias(w, ren, "nia") > neutral);
        Life.Remember(w, ren, "argument", "Adele picked a fight with me", "adele", -0.8, 80);
        Assert.True(Life.SeekBias(w, ren, "adele") < 0);
    }

    // ---- moods

    [Fact]
    public void MoodIsTheSumOfLabelledMoodletsAndTheEmotionFollowsTheStrongest()
    {
        var w = Calm();
        var ren = P(w, "ren");
        ren.Needs.Hunger = 90;
        ren.Needs.Energy = 90;
        ren.Needs.Social = 90;
        ren.Needs.Purpose = 90;
        ren.Motives = new Motives { Fun = 90, Hygiene = 90, Comfort = 90 };
        Life.Remember(w, ren, "argument", "Adele picked a fight with me", "adele", -0.9, 90);
        Moods.Refresh(w, ren);
        Assert.Equal("angry", ren.Emotion!.Name);
        Assert.Contains(ren.Life!.Shown, (m) => m.Source == "memory" && m.Value < 0);
        Assert.Equal(Math.Round(ren.Life.Shown.Sum((m) => m.Value), 1), ren.Life.Mood, 1);
        Life.AddMoodlet(w, ren, "party", "A great evening", 20, "happy", 60);
        Life.AddMoodlet(w, ren, "party2", "Good news", 20, "happy", 60);
        Moods.Refresh(w, ren);
        Assert.Equal("happy", ren.Emotion!.Name);
        Assert.Equal("happy", Needs.ReadEmotion(ren).Name);
    }

    [Fact]
    public void HungerAndRainShowAsCauses()
    {
        var w = Calm();
        var nia = P(w, "nia");
        nia.Needs.Hunger = 5;
        Moods.Refresh(w, nia);
        Assert.Equal("Starving", nia.Life!.Shown[0].Label);
        Assert.Equal("hungry", nia.Emotion!.Name);
        // Find a wet hour and stand Nia in the street.
        for (var day = 1; day < 60; day++)
        {
            if (!Weathers.WeatherAt(w.Seed, day, 12 * 60).Wet) continue;
            w.Clock.Day = day;
            w.Clock.Minute = 12 * 60;
            nia.X = 0;
            nia.Z = 0;
            Moods.Refresh(w, nia);
            Assert.Contains(nia.Life.Shown, (m) => m.Id == "rain");
            return;
        }
        throw new Exception("no rain");
    }

    [Fact]
    public void AnAngryPersonSnapsAtAChatAndASadOneTurnsAJokeIntoKindness()
    {
        var w = Calm();
        var nia = P(w, "nia");
        var ren = P(w, "ren");
        Life.AddMoodlet(w, nia, "row", "Furious", -20, "angry", 60);
        Moods.Refresh(w, nia);
        Assert.Equal("refuse", SocialOffers.AnswerOffer(w, ren, nia, "chat").Kind);
        nia.Life!.Moodlets.Clear();
        Life.AddMoodlet(w, nia, "low", "Low", -20, "sad", 60);
        Moods.Refresh(w, nia);
        var reply = SocialOffers.AnswerOffer(w, ren, nia, "joke");
        Assert.Equal("change", reply.Kind);
        Assert.Equal("kind", reply.OfferId);
    }

    // ---- wants and fears

    [Fact]
    public void EveryoneGetsFearsFromTraitsAndWantsThatRoll()
    {
        var w = Calm();
        foreach (var agent in w.Agents)
        {
            Assert.InRange(agent.Life!.Fears.Count, 1, 2);
            agent.Life.WantAt = 0;
            for (var i = 0; i < 3; i++)
            {
                agent.Life.WantAt = 0;
                Wants.Maintain(w, agent);
            }
            Assert.Equal(Wants.SLOTS, agent.Life.Wants.Count);
            Assert.Equal(agent.Life.Wants.Count, agent.Life.Wants.Select((want) => want.Id).Distinct().Count());
        }
        // The outgoing Jonah fears being alone; shy Adele fears being turned away or losing her job.
        Assert.Contains("alone", P(w, "jonah").Life!.Fears);
    }

    [Fact]
    public void MeetingAWantGivesAMoodletPurposeAndALine()
    {
        var w = Calm();
        var ren = P(w, "ren");
        ren.Life!.Wants.Clear();
        Wants.Offer(w, ren, "cook", null, "Cook something good");
        Wants.Pin(ren, "cook");
        ren.Needs.Purpose = 20;
        var counter = w.Objects.First((obj) => ObjectActions.OffersFor(obj).Any((offer) => offer.Clip == "cook"));
        Life.OnUseFinished(w, ren, "work", "cook", counter);
        Assert.Empty(ren.Life.Wants);
        Assert.Equal(1, ren.Life.Met);
        Assert.Equal(38, ren.Needs.Purpose);
        Assert.Contains(ren.Life.Moodlets, (m) => m.Value == 12 && m.Label.Contains("Cook something good"));
    }

    [Fact]
    public void AWantLeansTheResidentsChoice()
    {
        var w = Calm();
        var ren = P(w, "ren");
        ren.Life!.Wants.Clear();
        var seek = new Intent { Type = "seek", PartnerId = "nia" };
        var without = Life.IntentBias(w, ren, seek);
        Wants.Offer(w, ren, "talk", "nia", "Talk to Nia");
        Assert.True(Life.IntentBias(w, ren, seek) >= without + 14);
    }

    [Fact]
    public void BeingTurnedAwayStingsMoreForSomeoneWhoFearsIt()
    {
        var w = Calm();
        var adele = P(w, "adele");
        adele.Life!.Fears = new List<string> { "rejection" };
        var ren = P(w, "ren");
        ren.Life!.Fears = new List<string> { "dark" };
        Life.OnRefused(w, adele, P(w, "nia"), "chat", true);
        Life.OnRefused(w, ren, P(w, "nia"), "chat", true);
        Assert.True(adele.Life.Moodlets.Single().Value < ren.Life.Moodlets.Single().Value);
        Assert.Contains(adele.Memory, (item) => item.Kind == "turned_away" && item.About == "nia");
    }

    // ---- bonds: friendship stages, romance, moving in, breaking up

    static void Smitten(World w, string a, string b)
    {
        foreach (var (from, to) in new[] { (a, b), (b, a) })
        {
            SocialModel.Nudge(w, from, to, ("attraction", 70), ("friendship", 60), ("closeness", 60), ("trust", 60), ("resentment", -100), ("familiarity", 60));
        }
    }

    [Fact]
    public void FriendshipStagesRiseWithTheFeelingsAndAreRemembered()
    {
        var w = Calm();
        Hours(w, 1);
        Assert.Equal("stranger", Life.BondOf(w, "nia", "ren")!.Stage);
        SocialModel.Nudge(w, "nia", "ren", ("friendship", 60), ("familiarity", 60));
        SocialModel.Nudge(w, "ren", "nia", ("friendship", 60), ("familiarity", 60));
        Hours(w, 1);
        Assert.Equal("friend", Life.BondOf(w, "nia", "ren")!.Stage);
        Assert.Contains(P(w, "nia").Memory, (item) => item.Kind == "friends" && item.About == "ren");
        Assert.Contains(w.Life!.Log, (item) => item.Text == "Nia and Ren are friends now");
    }

    [Fact]
    public void ACourtshipGoesFromFlirtingToDatingToPartnersToAHomeAndBack()
    {
        var w = Calm();
        Smitten(w, "nia", "ren");
        var nia = P(w, "nia");
        var ren = P(w, "ren");
        (ren.X, ren.Z, ren.Story) = (nia.X + 0.6, nia.Z, nia.Story);
        Assert.True(LifeStages.RomanceFits(w, nia, ren));
        Assert.False(LifeStages.RomanceFits(w, P(w, "mira"), P(w, "jonah")));
        Assert.Contains("fond", SocialOffers.SocialMenuOf(w, ren, nia).Offers.Select((o) => o.Id));
        SocialOffers.PerformSocial(w, ren, nia, "fond");
        Assert.Equal("flirting", Life.RomanceOf(w, "nia", "ren"));
        Assert.Contains("kiss", SocialOffers.SocialMenuOf(w, ren, nia).Offers.Select((o) => o.Id));
        SocialOffers.PerformSocial(w, ren, nia, "kiss");
        Assert.Equal("dating", Life.RomanceOf(w, "nia", "ren"));
        Assert.Contains(nia.Memory, (item) => item.Kind == "first_kiss" && item.About == "ren");
        Assert.Equal("ren", Life.PartnerOf(w, "nia"));
        w.Clock.Day += 2;
        SocialOffers.PerformSocial(w, ren, nia, "partner");
        Assert.Equal("partners", Life.RomanceOf(w, "nia", "ren"));
        Assert.Contains("movein", SocialOffers.SocialMenuOf(w, ren, nia).Offers.Select((o) => o.Id));
        SocialOffers.PerformSocial(w, ren, nia, "movein");
        // Ren asked, but Nia lives alone and Birch still has Adele: Ren moves into Maple.
        Assert.Equal("living", Life.RomanceOf(w, "nia", "ren"));
        Assert.Equal("maple", ren.HouseholdId);
        Assert.Equal("maple-house", ren.HomeChunkId);
        Assert.Equal(new[] { "nia", "ren" }, Households.HouseholdById(w, "maple")!.MemberIds);
        Assert.Equal(new[] { "adele" }, Households.HouseholdById(w, "birch")!.MemberIds);
        var maple = w.Economy.Households.First((home) => home.Id == "maple");
        Assert.Contains("ren", maple.MemberIds);
        Assert.Contains(maple.Employments, (job) => job.CharacterId == "ren");
        Assert.DoesNotContain(w.Economy.Households.First((home) => home.Id == "birch").Employments, (job) => job.CharacterId == "ren");
        Assert.Contains(P(w, "adele").Memory, (item) => item.Kind == "left" && item.About == "ren");
        Hours(w, 2);
        foreach (var agent in w.Agents)
        {
            agent.Action = null;
            agent.Channels = null;
        }
        w.Society.Groups.Clear();
        // Soured: Ren breaks it off and goes back to Birch.
        SocialOffers.PerformSocial(w, ren, nia, "breakup");
        Assert.Equal("ex", Life.RomanceOf(w, "nia", "ren"));
        Assert.Equal("birch", ren.HouseholdId);
        Assert.Contains(nia.Memory, (item) => item.Kind == "breakup" && item.Text == "Ren broke up with me");
        Assert.Contains(w.Life!.Log, (item) => item.Text == "Ren and Nia broke up");
        Hours(w, 2);
    }

    [Fact]
    public void KinAndChildrenAreNeverCourted()
    {
        var w = Calm();
        Smitten(w, "mira", "jonah");
        Assert.DoesNotContain("fond", SocialOffers.SocialMenuOf(w, P(w, "mira"), P(w, "jonah")).Offers.Select((o) => o.Id));
        var nia = P(w, "nia");
        nia.AgeYears = 15;
        nia.Life!.Stage = LifeStages.Of(15);
        Smitten(w, "nia", "ren");
        Assert.False(LifeStages.RomanceFits(w, P(w, "ren"), nia));
        Assert.Equal("change", SocialOffers.AnswerOffer(w, P(w, "ren"), nia, "fond").Kind);
    }

    [Fact]
    public void ResentmentMakesRivalsAndEnemies()
    {
        var w = Calm();
        Hours(w, 1);
        foreach (var (a, b) in new[] { ("jonah", "adele"), ("adele", "jonah") }) SocialModel.Nudge(w, a, b, ("resentment", 100), ("friendship", -100));
        Hours(w, 1);
        Assert.Equal("enemies", Life.FeudOf(w, "jonah", "adele"));
        Assert.True(Life.SeekBias(w, P(w, "jonah"), "adele") < -20);
        foreach (var agent in w.Agents)
        {
            agent.Action = null;
            agent.Channels = null;
        }
        w.Society.Groups.Clear();
        Assert.Contains("argue", SocialOffers.SocialMenuOf(w, P(w, "jonah"), P(w, "adele")).Offers.Select((o) => o.Id));
        Assert.Equal("argue", Life.OfferFor(w, P(w, "jonah"), P(w, "adele")));
    }

    [Fact]
    public void ABrokenPromiseIsRememberedAndAKeptOneIsToo()
    {
        var w = Calm();
        Talk(w, "confide", "nia", "adele");
        Assert.Single(w.Life!.Promises);
        Assert.Contains(P(w, "nia").Life!.Wants, (want) => want.Kind == "talk" && want.Target == "adele");
        w.Clock.Day += 3;
        Hours(w, 1);
        Assert.Empty(w.Life.Promises);
        Assert.Contains(P(w, "adele").Memory, (item) => item.Kind == "broken_promise" && item.About == "nia");
        Talk(w, "confide", "nia", "adele");
        Talk(w, "chat", "nia", "adele");
        Assert.Contains(P(w, "adele").Memory, (item) => item.Kind == "kept_promise");
    }

    // ---- work

    [Fact]
    public void MissedShiftsCostTheJobAndTwoDaysLaterItComesBack()
    {
        var w = Calm();
        var ren = P(w, "ren");
        Assert.NotNull(Commute.LaneJob(w, ren));
        for (var i = 0; i < 3; i++) Life.OnShiftMissed(w, ren, "Dye works");
        Assert.Null(Commute.LaneJob(w, ren));
        Assert.Contains(ren.Memory, (item) => item.Kind == "lost_job");
        Assert.Contains(P(w, "adele").Memory, (item) => item.Kind == "news" && item.About == "ren");
        w.Clock.Day += 3;
        Hours(w, 1);
        Assert.NotNull(Commute.LaneJob(w, ren));
        Assert.Contains(ren.Memory, (item) => item.Kind == "hired");
    }

    // ---- life stages

    [Fact]
    public void FiveLifeStagesWithTheirOwnRatesAndLimits()
    {
        Assert.Equal(new[] { "child", "teen", "young", "adult", "elder" }, new[] { 8.0, 15, 25, 40, 70 }.Select(LifeStages.Of));
        var w = Calm();
        var ren = P(w, "ren");
        Assert.Equal(1, LifeStages.Rate(ren, "hunger"));
        ren.AgeYears = 10;
        ren.Life!.Stage = "child";
        Assert.True(LifeStages.Rate(ren, "hunger") > 1);
        Assert.Null(Commute.LaneJob(w, ren));
        ren.Life.Stage = "elder";
        Assert.True(LifeStages.Rate(ren, "energy") > 1);
        // The base sim, with no life, runs at the same rate for everyone.
        Assert.Equal(1, LifeStages.Rate(Worlds.CreateWorld(4).Agents[1], "hunger"));
    }

    [Fact]
    public void ABirthdayComesWithAMoodletAMemoryAndWishesFromFriends()
    {
        var w = Calm();
        var mira = P(w, "mira");
        SocialModel.Nudge(w, "nia", "mira", ("friendship", 80));
        mira.AgeYears = Math.Floor(mira.AgeYears) + 0.999;
        Assert.Equal(Life.YEARS_PER_DAY, w.AgeYearsPerDay);
        // Friends may go and wish her within the hour (and so meet the want), so watch the wants as it passes.
        var wished = new HashSet<string>();
        for (var i = 0; i < 8; i++)
        {
            SimLoop.Simulate(w, 5);
            foreach (var agent in w.Agents)
                if (agent.Life!.Wants.Any((want) => want.Target == "mira" && want.Label == "Wish Mira a happy birthday")) wished.Add(agent.Id);
        }
        Assert.Contains(mira.Life!.Moodlets, (m) => m.Id == "birthday");
        Assert.Contains(mira.Memory, (item) => item.Kind == "birthday");
        Assert.Contains("nia", wished);
        Assert.Contains("jonah", wished);
    }

    // ---- saves

    [Fact]
    public void AnOldSaveLoadsWithoutALifeAndGrowsOne()
    {
        var raw = File.ReadAllText(GoldenTests.Fixture("save-seed7-6h.json"));
        Assert.DoesNotContain("\"life\":{", raw);
        var world = SaveFormat.LoadWorld(raw);
        Assert.Null(world.Life);
        Assert.All(world.Agents, (agent) => Assert.Null(agent.Life));
        Hours(world, 1);
        Assert.NotNull(world.Life);
        Assert.All(world.Agents, (agent) => Assert.NotNull(agent.Life));
        Assert.Equal(Life.YEARS_PER_DAY, world.AgeYearsPerDay);
    }

    [Fact]
    public void ALifeRoundTripsThroughASave()
    {
        var w = Calm();
        Smitten(w, "nia", "ren");
        SocialOffers.PerformSocial(w, P(w, "ren"), P(w, "nia"), "fond");
        Talk(w, "confide", "adele", "jonah");
        Hours(w, 3);
        var text = SaveFormat.SaveWorld(w, "2026-01-01T00:00:00.000Z");
        var loaded = SaveFormat.LoadWorld(text);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(text), JsonNode.Parse(SaveFormat.SaveWorld(loaded, "2026-01-01T00:00:00.000Z"))));
        Assert.Equal("flirting", Life.RomanceOf(loaded, "nia", "ren"));
        Assert.Contains(P(loaded, "jonah").Memory, (item) => item.Kind == "confided" && item.About == "adele");
        // The loaded world lives on. (Not step for step: the base sim keeps some per-process state a save
        // does not carry, such as who used what lately, so a reload already drifts without lives.)
        Hours(loaded, 3);
        Assert.Equal("flirting", Life.RomanceOf(loaded, "nia", "ren"));
        Assert.All(loaded.Agents, (agent) => Assert.NotNull(agent.Life!.Feeling));
    }

    [Fact]
    public void ABrokenLifeInASaveIsRepairedNotTrusted()
    {
        var w = Calm();
        Hours(w, 1);
        var root = JsonNode.Parse(SaveFormat.SaveWorld(w))!;
        var agent = root["world"]!["agents"]![0]!;
        agent["life"]!["fears"] = new JsonArray("alone", "spiders", null);
        agent["life"]!["wants"] = new JsonArray(new JsonObject { ["id"] = "x" }, null);
        agent["life"]!["standing"] = "lots";
        agent["emotion"] = new JsonObject { ["name"] = "flirty", ["strength"] = 0.5 };
        root["world"]!["life"]!["bonds"]!.AsArray().Add(new JsonObject { ["a"] = "ghost", ["b"] = "mira", ["stage"] = "friend" });
        root["world"]!["life"]!["tidy"]!["nowhere"] = 50;
        var loaded = SaveFormat.LoadWorld(root.ToJsonString());
        var life = loaded.Agents[0].Life!;
        Assert.Equal(new[] { "alone" }, life.Fears);
        Assert.Empty(life.Wants);
        Assert.Equal(0, life.Standing);
        Assert.Equal("flirty", loaded.Agents[0].Emotion!.Name);
        Assert.DoesNotContain(loaded.Life!.Bonds, (bond) => bond.A == "ghost" || bond.B == "ghost");
        Assert.False(loaded.Life.Tidy.ContainsKey("nowhere"));
        Hours(loaded, 1);
    }

    [Fact]
    public void WithLifeOffTheSimSavesNoLife()
    {
        var w = Worlds.CreateWorld(7);
        w.LifeOff = true;
        Hours(w, 3);
        Assert.Null(w.Life);
        Assert.DoesNotContain("\"life\":{", SaveFormat.SaveWorld(w));
    }

    [Fact]
    public void TheSameSeedTellsTheSameStory()
    {
        var a = Worlds.CreateWorld(11);
        var b = Worlds.CreateWorld(11);
        Hours(a, 30);
        Hours(b, 30);
        Assert.Equal(SaveFormat.SaveWorld(a, "x"), SaveFormat.SaveWorld(b, "x"));
    }

    // ---- a week on the lane

    [Theory]
    [InlineData(7)]
    [InlineData(42)]
    public void AWeekOnTheLaneTellsAStory(double seed)
    {
        var w = Worlds.CreateWorld(seed);
        // Everyone lives by themselves for the week, the played person too.
        foreach (var agent in w.Agents) agent.Role = "resident";
        var starved = w.Agents.ToDictionary((agent) => agent.Id, (_) => 0);
        var last = w.Agents.ToDictionary((agent) => agent.Id, (agent) => (agent.X, agent.Z, agent.Action?.Type));
        var still = w.Agents.ToDictionary((agent) => agent.Id, (_) => 0);
        var stages = new Dictionary<string, string>();
        var changed = new HashSet<string>();
        for (var hour = 0; hour < 24 * 7; hour++)
        {
            SimLoop.Simulate(w, 40);
            foreach (var agent in w.Agents)
            {
                starved[agent.Id] = agent.Needs.Hunger <= 0 ? starved[agent.Id] + 1 : 0;
                Assert.True(starved[agent.Id] < 4, $"{agent.Id} starving on day {w.Clock.Day}");
                var now = (agent.X, agent.Z, agent.Action?.Type);
                still[agent.Id] = Math.Abs(now.X - last[agent.Id].X) + Math.Abs(now.Z - last[agent.Id].Z) < 0.01 && now.Type == last[agent.Id].Type ? still[agent.Id] + 1 : 0;
                Assert.True(still[agent.Id] < 14, $"{agent.Id} frozen at {agent.X:0.0},{agent.Z:0.0} on day {w.Clock.Day}");
                last[agent.Id] = now;
            }
            foreach (var bond in w.Life!.Bonds)
            {
                var key = $"{bond.A}-{bond.B}";
                var stage = $"{bond.Stage}/{bond.Romance}/{bond.Feud}";
                if (stages.TryGetValue(key, out var before) && before != stage) changed.Add($"{key}: {before} -> {stage}");
                stages[key] = stage;
            }
        }
        var notable = w.Agents.Sum((agent) => agent.Memory.Count((item) => item.Notable));
        var met = w.Agents.Sum((agent) => agent.Life!.Met);
        output.WriteLine($"seed {seed}: {notable} notable memories, {met} wants met, stage changes: {string.Join("; ", changed)}");
        foreach (var line in w.Life!.Log) output.WriteLine($"  day {line.Day} {Time.FormatClock(line.Minute)} {line.Text}");
        Assert.All(w.Agents, (agent) => Assert.Contains(agent.Memory, (item) => item.Notable));
        Assert.NotEmpty(changed);
        Assert.True(met >= w.Agents.Count, $"only {met} wants met");
        Assert.All(w.Agents, (agent) => Assert.True(agent.Life!.Met >= 1, $"{agent.Id} met no want"));
    }
}

/// <summary>
/// Golden traces of the sim with lives, made by this build (the TypeScript traces in GoldenTests are
/// of the base sim). Regenerate with HEARTH_REGEN_GOLDEN=1 after checking a change of behaviour is meant.
/// </summary>
public class LifeGoldenTests
{
    static double R(double value) => Math.Round(value * 1e6, MidpointRounding.AwayFromZero) / 1e6;

    static JsonObject Frame(World world)
    {
        var frame = new JsonObject
        {
            ["day"] = world.Clock.Day,
            ["minute"] = R(world.Clock.Minute),
            ["rng"] = world.Rng,
        };
        var agents = new JsonArray();
        foreach (var agent in world.Agents)
        {
            var motives = Needs.MotiveLevelsOf(agent);
            agents.Add(new JsonObject
            {
                ["id"] = agent.Id,
                ["x"] = R(agent.X),
                ["z"] = R(agent.Z),
                ["action"] = agent.Action?.Type,
                ["needs"] = new JsonArray(new[] { agent.Needs.Hunger, agent.Needs.Energy, agent.Needs.Social, agent.Needs.Purpose, motives.Fun, motives.Hygiene, motives.Comfort }.Select((n) => (JsonNode)R(n)).ToArray()),
                ["emotion"] = agent.Emotion?.Name,
                ["mood"] = agent.Life?.Mood,
                ["household"] = agent.HouseholdId,
                ["memories"] = new JsonArray(agent.Memory.Where((item) => item.Notable).Select((item) => (JsonNode)item.Text).ToArray()),
                ["wants"] = new JsonArray((agent.Life?.Wants ?? new()).Select((want) => (JsonNode)want.Id).ToArray()),
                ["met"] = agent.Life?.Met,
            });
        }
        frame["agents"] = agents;
        frame["bonds"] = new JsonArray((world.Life?.Bonds ?? new()).Select((bond) => (JsonNode)$"{bond.A}-{bond.B} {bond.Stage} {bond.Romance} {bond.Feud}".TrimEnd()).ToArray());
        return frame;
    }

    [Theory]
    [InlineData(7)]
    [InlineData(42)]
    public void TwoDaysWithLivesMatchTheGoldenTrace(int seed)
    {
        var name = $"golden-life-seed{seed}-2day.json";
        var path = GoldenTests.Fixture(name);
        var world = Worlds.CreateWorld(seed);
        var frames = new JsonArray { Frame(world) };
        for (var hour = 0; hour < 48; hour++)
        {
            SimLoop.Simulate(world, 40);
            frames.Add(Frame(world));
        }
        if (Environment.GetEnvironmentVariable("HEARTH_REGEN_GOLDEN") == "1")
        {
            var doc = new JsonObject { ["seed"] = seed, ["frames"] = frames };
            File.WriteAllText(path, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = false }) + "\n");
            return;
        }
        Assert.True(File.Exists(path), $"{name} is missing: run the tests with HEARTH_REGEN_GOLDEN=1");
        var want = JsonNode.Parse(File.ReadAllText(path))!["frames"]!.AsArray();
        Assert.Equal(want.Count, frames.Count);
        for (var i = 0; i < want.Count; i++)
        {
            var expected = want[i]!.ToJsonString();
            var actual = frames[i]!.ToJsonString();
            Assert.True(expected == actual, $"{name}: hour {i} differs\nwant {expected}\ngot  {actual}");
        }
    }
}
