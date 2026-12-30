using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// The live gaps closed on 20 Dec 2026: varied conversation lines that a pair does not hear again soon,
/// the commute under autonomy off, a chase that survives a save, leftovers from the larder, thirsty plants,
/// and the softer social rules that keep feuds rare.
/// </summary>
public class LiveGapsTests
{
    readonly ITestOutputHelper output;
    public LiveGapsTests(ITestOutputHelper output) => this.output = output;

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

    static World Roundtrip(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "gaps"));

    // ---- conversation lines

    [Fact]
    public void EveryTopicHasManyLines()
    {
        foreach (var topic in new[] { "small_talk", "weather", "work", "hobby", "joke", "complain", "deep", "flirt", "gossip", "memory", "event", "tease" })
            Assert.True(Lines.BankSize(topic) >= 12, $"{topic} has only {Lines.BankSize(topic)} lines");
    }

    [Fact]
    public void APairDoesNotHearTheSameLineAgainSoon()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        var topic = new TopicOption("small_talk", "Small talk", 1);
        var said = new List<string>();
        for (var i = 0; i < 16; i++)
        {
            var (line, key) = Lines.Say(w, jonah, ren, topic, i * 0.37);
            Assert.False(string.IsNullOrWhiteSpace(line));
            Assert.DoesNotContain("{", line);
            Lines.Heard(w, jonah.Id, ren.Id, key);
            said.Add(key);
        }
        foreach (var line in said) output.WriteLine(line);
        Assert.Equal(said.Count, said.Distinct().Count());
        // Who said it does not matter: the pair heard it together.
        Assert.Equal(Lines.HeardLately(w, jonah.Id, ren.Id), Lines.HeardLately(w, ren.Id, jonah.Id));
        // The memory of what was said survives a save.
        var back = Roundtrip(w);
        Assert.Equal(Lines.HeardLately(w, jonah.Id, ren.Id), Lines.HeardLately(back, jonah.Id, ren.Id));
    }

    [Fact]
    public void LinesAreTheSameForTheSameWorld()
    {
        var a = Calm(9);
        var b = Calm(9);
        var topic = new TopicOption("weather", "The weather", 1);
        for (var i = 0; i < 6; i++)
        {
            var one = Lines.Say(a, P(a, "nia"), P(a, "soren"), topic, i);
            var two = Lines.Say(b, P(b, "nia"), P(b, "soren"), topic, i);
            Assert.Equal(one, two);
            Lines.Heard(a, "nia", "soren", one.Key);
            Lines.Heard(b, "nia", "soren", two.Key);
        }
    }

    [Fact]
    public void LinesFillInWhatIsReallyGoingOn()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        // Asked about work, they name the place; small talk over a fortnight names the other person or the day.
        var work = Enumerable.Range(0, 10).Select((i) => Lines.Say(w, jonah, ren, new TopicOption("work", "Work", 1), i).Line).ToList();
        Assert.All(work, (line) => Assert.DoesNotContain("{", line));
        var season = Seasons.DateOf(w).Name;
        var weather = Enumerable.Range(0, 40).Select((i) => Lines.Say(w, jonah, ren, new TopicOption("weather", "The weather", 1), i).Line).ToList();
        foreach (var line in weather.Distinct()) output.WriteLine(line);
        Assert.True(weather.Distinct().Count() >= 6, "weather talk is samey");
        var small = Enumerable.Range(0, 40).Select((i) => Lines.Say(w, jonah, ren, new TopicOption("small_talk", "Small talk", 1), i).Line).ToList();
        Assert.Contains(small, (line) => line.Contains("Ren") || line.Contains(Calendar.WeekdayName(w.Clock.Day)) || line.Contains(season, StringComparison.OrdinalIgnoreCase));
        // Gossip about a memory names who it is about.
        Life.Remember(w, jonah, "argument", "Argued with Tess", "tess", -0.6, 60);
        var memory = jonah.Memory.Last();
        var gossip = Lines.Say(w, jonah, ren, new TopicOption("gossip", "Gossip", 1, "tess", memory.Id), 1).Line;
        output.WriteLine(gossip);
        Assert.Contains("Tess", gossip);
    }

    [Fact]
    public void ReactionsHaveWordsAndVary()
    {
        var w = Calm();
        var ren = P(w, "ren");
        foreach (var kind in new[] { "lands", "flat", "awkward", "offends" })
        {
            var said = Enumerable.Range(0, 20).Select((i) => Lines.React(w, ren, "joke", kind, i)).ToList();
            Assert.All(said, (line) => Assert.False(string.IsNullOrWhiteSpace(line)));
            Assert.True(said.Distinct().Count() >= 3, $"{kind} has too few answers");
        }
    }

    [Fact]
    public void AConversationOnTheLaneRarelyRepeatsALine()
    {
        var w = Worlds.CreateLane(7);
        for (var hour = 0; hour < 24 * 4; hour++) SimLoop.Simulate(w, 40);
        var heard = w.Life!.Said;
        Assert.NotNull(heard);
        // Every pair's recent lines are distinct (the bank is never exhausted in four days).
        foreach (var (pair, keys) in heard!) Assert.Equal(keys.Count, keys.Distinct().Count());
        output.WriteLine($"{heard.Count} pairs talked; most lines heard by one pair: {heard.Values.Max((keys) => keys.Count)}");
    }

    // ---- the commute and autonomy

    static (World W, Agent A, CommuteJob Job) Commuter()
    {
        var w = Worlds.CreateLane(3);
        foreach (var agent in w.Agents)
        {
            agent.Action = null;
            agent.Channels = null;
            agent.Queue = new List<QueuedUse>();
        }
        var (a, job) = w.Agents.Where((agent) => agent.Role != "player")
            .Select((agent) => (agent, Commute.LaneJob(w, agent)))
            .First((pair) => pair.Item2 != null && Town.WorkDay(pair.Item2.Site.CareerId, w.Clock.Day) && !Commute.AtWorkplace(pair.agent, pair.Item2.Site));
        w.Clock.Minute = job!.Start + 2;
        a.ThinkAt = 0;
        return (w, a, job);
    }

    static string? Posture(Agent agent) => (agent.Channels?.Posture ?? agent.Action)?.Type;

    [Fact]
    public void AResidentLeavesForWorkOnTheirOwn()
    {
        var (w, a, _) = Commuter();
        Actions.UpdateCommutes(w);
        Assert.Contains(Posture(a), new[] { "go", "ride" });
    }

    [Fact]
    public void AutonomyOffKeepsThemHomeButTheyCanStillBeSentToWork()
    {
        var (w, a, job) = Commuter();
        Assert.True(Autonomy.Set(w, a, "off"));
        Actions.UpdateCommutes(w);
        Assert.Null(Posture(a));
        // The player sends them: off they go, and once there the shift begins.
        Actions.BeginIntent(w, a, new Intent { Type = "job", WorkplaceId = job.Site.Id });
        Assert.Equal("go", Posture(a));
        a.Action = null;
        a.Channels = null;
        a.X = job.Site.UseX;
        a.Z = job.Site.UseZ;
        Actions.UpdateCommutes(w);
        Assert.Equal("shift", Posture(a));
    }

    // ---- the chase survives a save

    [Fact]
    public void TheChaseCountIsSaved()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        jonah.Life!.Chased = 4;
        var back = Roundtrip(w);
        Assert.Equal(4, P(back, "jonah").Life!.Chased);
        // A broken count is repaired on load.
        jonah.Life.Chased = 99;
        Assert.Equal(Live.CHASE_TRIES, P(Roundtrip(w), "jonah").Life!.Chased);
        jonah.Life.Chased = -1;
        Assert.Null(P(Roundtrip(w), "jonah").Life!.Chased);
    }

    // ---- leftovers

    [Fact]
    public void AHouseholdMealLeftColdIsEatenFromTheLarderLater()
    {
        var w = Calm();
        var adele = P(w, "adele");
        var ren = P(w, "ren");
        var kitchen = w.Objects.First((o) => o.ChunkId == adele.HomeChunkId && ObjectActions.FixtureOf(o) == "cupboard");
        LiveOffers.OnFinished(w, adele, "work", "cook", kitchen, LiveOffers.COOK_FAMILY);
        var meal = LiveOffers.MealFor(w, adele.HouseholdId)!;
        // Nobody else eats before it goes cold: it is put away, not thrown out.
        w.Clock.Minute = meal.Until - w.Clock.Day * 1440 + 1;
        LiveOffers.Tidy(w);
        var kept = LiveOffers.MealFor(w, adele.HouseholdId);
        Assert.NotNull(kept);
        Assert.True(kept!.Leftover);
        Assert.True(LiveOffers.IntentBias(w, ren, Intent.Use("eat", kitchen.Id)) > 0);
        // It survives a save.
        Assert.True(LiveOffers.MealFor(Roundtrip(w), adele.HouseholdId)!.Leftover);
        // Ren eats it later and it still counts as Adele's meal.
        LiveOffers.OnFinished(w, ren, "eat", "snack", kitchen, "Snack");
        Assert.Contains(ren.Life!.Moodlets, (m) => m.Id == "meal" && m.Label.Contains("Adele's leftover"));
        Assert.Contains(ren.Memory, (m) => m.Kind == "meal" && m.About == "adele" && m.Text.Contains("cold"));
        Assert.Contains("ren", kept.Ate);
        // A day later the rest is gone.
        w.Clock.Minute += LiveOffers.LEFTOVER_MINUTES + 1;
        LiveOffers.Tidy(w);
        Assert.Null(LiveOffers.MealFor(w, adele.HouseholdId));
    }

    // ---- plants

    static SimObject PlantAt(World w, Agent agent)
    {
        var bed = w.Objects.First((o) => o.ChunkId == agent.HomeChunkId && o.Kind == "bed");
        var plant = new SimObject { Id = "test-plant", Kind = "plant", Fixture = "plant", ChunkId = agent.HomeChunkId, Label = "Plant", X = bed.UseX, Z = bed.UseZ, UseX = bed.UseX, UseZ = bed.UseZ };
        w.Objects.Add(plant);
        return plant;
    }

    [Fact]
    public void APlantGetsThirstyWiltsAndIsWatered()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var plant = PlantAt(w, jonah);
        Plants.Tick(w);
        Assert.False(Plants.Thirsty(w, plant));
        var none = new List<Intent>();
        LiveOffers.Offer(w, jonah, Calendar.DayPlanOf(w.Clock.Day, w.Clock.Minute), (score, intent) => { if (intent.ObjectId == plant.Id) none.Add(intent); });
        Assert.Empty(none);

        w.Clock.Minute += Plants.THIRSTY_AFTER + 1;
        Plants.Tick(w);
        Assert.True(Plants.Thirsty(w, plant));
        Assert.Contains("thirsty", plant.Label);
        var wanted = new List<(double Score, Intent Intent)>();
        LiveOffers.Offer(w, jonah, Calendar.DayPlanOf(w.Clock.Day, w.Clock.Minute), (score, intent) => { if (intent.ObjectId == plant.Id) wanted.Add((score, intent)); });
        Assert.Single(wanted);
        Assert.Equal("water", wanted[0].Intent.OfferId);

        w.Clock.Minute = Math.Ceiling((w.Clock.Minute + Plants.THIRSTY_AFTER) / 60) * 60;
        Plants.Tick(w);
        Assert.Contains("wilting", plant.Label);
        // The thirst clock survives a save.
        Assert.True(Plants.Thirsty(Roundtrip(w), Roundtrip(w).Objects.First((o) => o.Id == plant.Id)));

        LiveOffers.OnFinished(w, jonah, "work", "water", plant, "Water");
        Assert.False(Plants.Thirsty(w, plant));
        Assert.Equal("Plant", plant.Label);
        Assert.Contains(jonah.Life!.Moodlets, (m) => m.Id == "watered");

        // Cleared from the house, it is forgotten.
        w.Objects.Remove(plant);
        Plants.Tick(w);
        Assert.Null(w.Life!.Watered);
    }

    [Fact]
    public void AThirstyPlantGetsWateredOnItsOwn()
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        var jonah = P(w, "jonah");
        var plant = PlantAt(w, jonah);
        Plants.Tick(w);
        w.Life!.Watered![plant.Id] = Life.Now(w) - Plants.WILTING_AFTER;
        for (var hour = 0; hour < 48 && Plants.Thirsty(w, plant); hour++) SimLoop.Simulate(w, 40);
        Assert.False(Plants.Thirsty(w, plant), "nobody watered the wilting plant in two days");
    }

    // ---- visits and snubs

    [Fact]
    public void AnEmptyHouseIsNoSnubAndAWelcomeIsRemembered()
    {
        var w = Calm();
        var hugo = P(w, "hugo");
        var birch = w.Households.First((h) => h.Id == P(w, "adele").HouseholdId);
        foreach (var id in birch.MemberIds)
        {
            P(w, id).X = 80;
            P(w, id).Z = 20;
        }
        Life.OnTurnedAway(w, hugo, birch);
        Assert.DoesNotContain(hugo.Memory, (m) => m.Kind == "turned_away");
        Assert.Contains(hugo.Memory, (m) => m.Kind == "no_answer" && m.About == null);

        var adele = P(w, "adele");
        var door = Households.DoorStep(birch.HomeChunkId)!.Value;
        var inside = w.Objects.First((o) => o.ChunkId == birch.HomeChunkId);
        adele.X = inside.UseX;
        adele.Z = inside.UseZ;
        Life.OnTurnedAway(w, hugo, birch);
        Assert.Contains(hugo.Memory, (m) => m.Kind == "turned_away" && m.About == "adele");
        Life.OnVisited(w, hugo, birch);
        Assert.Contains(hugo.Memory, (m) => m.Kind == "visited" && m.About == "adele");
        Assert.True(door.X != 0 || door.Z != 0);
    }

    [Fact]
    public void ANearStrangerSayingNotNowIsNoSnub()
    {
        var w = Calm();
        var jonah = P(w, "jonah");
        var ren = P(w, "ren");
        foreach (var agent in w.Agents) agent.Needs = SimulateTests.N(90, 90, 90, 90);
        var row = SocialModel.Feelings(w, "ren", "jonah");
        row.Friendship = 4;
        row.Familiarity = 10;
        row.Resentment = 0;
        var reply = SocialOffers.AnswerOffer(w, jonah, ren, "chat");
        Assert.Equal("refuse", reply.Kind);
        Actions.OfferSocial(w, jonah, ren.Id, "chat");
        Assert.Equal(0, SocialModel.Feelings(w, "ren", "jonah").Resentment);
    }

    [Fact]
    public void GrudgesEaseDayByDay()
    {
        var w = Calm();
        // Measure decay without fresh insults, lies or hearsay during the three days.
        foreach (var agent in w.Agents) Autonomy.Set(w, agent, "off");
        var row = SocialModel.Feelings(w, "nia", "hugo");
        row.Resentment = 40;
        var start = w.Clock.Day;
        while (w.Clock.Day < start + 3) SimLoop.Simulate(w, 40);
        Assert.True(SocialModel.Feelings(w, "nia", "hugo").Resentment < 40);
    }
}
