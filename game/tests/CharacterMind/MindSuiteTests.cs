using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.CharacterMind;
using Xunit;
using static Hearth.Core.CharacterMind.Mind;
using static Hearth.Core.Tests.CharacterMind.MindFixture;

namespace Hearth.Core.Tests.CharacterMind;

/// <summary>character-mind/test/advance.test.ts: movement through the city.</summary>
public class MindAdvanceTests
{
    static readonly double Noon = 12 * HOUR_SIM_SECONDS;

    [Fact]
    public void DoesNotMutateTheCallerAndLeavesAZeroLengthAdvanceUnchanged()
    {
        var state = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 5)));
        var before = SerializeMind(state);
        var stayed = AdvanceMind(state, Noon, 0, new DecisionContext { City = AshRow(), Actions = DistrictActions(), WalkMetersPerSecond = 1 });
        Assert.Equal(before, SerializeMind(state));
        Assert.Empty(stayed.Events);
        Assert.NotSame(state, stayed.State);
        Assert.Equal(0, stayed.State.X);
    }

    [Fact]
    public void WalksOneMeterPerSecondAlongTheStreetFromTheHouse()
    {
        var state = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 0)));
        var stepped = AdvanceMind(state, Noon, 1, new DecisionContext { City = AshRow(), Actions = Only("buy-meal"), WalkMetersPerSecond = 1 });
        Assert.Equal(0, stepped.State.X);
        Assert.Equal(5, stepped.State.Z);
        Assert.Equal("travel", stepped.State.Phase);
        Assert.Equal("choose", stepped.Events[0].Type);
        Assert.Equal("market", stepped.Events[0].Decision?.PlaceId);
    }

    [Fact]
    public void ArrivesAtTheMarketAndThenEats()
    {
        var state = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 0)));
        var market = CompileCity(AshRow()).Places["market"];
        var done = AdvanceMind(state, Noon, 55, new DecisionContext { City = AshRow(), Actions = Only("buy-meal"), WalkMetersPerSecond = 1, DecayPerSecond = N(("appetite", 0)) });
        Assert.True(IsInsidePlace(market, done.State.P));
        Assert.Contains(done.Events, (e) => e.Type == "arrive" && e.PlaceId == "market");
        Assert.Contains(done.Events, (e) => e.Type == "complete" && e.ActionId == "buy-meal");
        Assert.True(done.State.Needs["appetite"] > 40);
    }

    [Fact]
    public void LeavesWorkForFoodOnceAppetiteIsCriticalAndStaysOnTheCommuteWhenFoodIsShut()
    {
        var hungry = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 20)));
        var open = Only("work-shift", "buy-meal").Select((a) => a.Id == "buy-meal" ? a with { Open = null } : a).ToList();
        var diverted = AdvanceMind(hungry, 10 * HOUR_SIM_SECONDS, 30, new DecisionContext
        {
            City = AshRow(), Actions = open, Schedule = new[] { WorkBlock() }, WalkMetersPerSecond = 1, DecayPerSecond = N(("appetite", 3)),
        });
        var interrupt = diverted.Events.FirstOrDefault((e) => e.Type == "interrupt");
        var meal = diverted.Events.FirstOrDefault((e) => e.Type == "choose" && e.PlaceId == "market");
        Assert.NotNull(interrupt);
        Assert.NotNull(meal);
        Assert.True(interrupt!.Second <= meal!.Second);

        var shutMeal = Only("work-shift", "buy-meal").Select((a) => a.Id == "buy-meal" ? a with { Open = new OpenWindow(20 * HOUR_SIM_SECONDS, 21 * HOUR_SIM_SECONDS) } : a).ToList();
        var shut = AdvanceMind(hungry, 10 * HOUR_SIM_SECONDS, 25, new DecisionContext
        {
            City = AshRow(), Actions = shutMeal, Schedule = new[] { WorkBlock() }, WalkMetersPerSecond = 1, DecayPerSecond = N(("appetite", 3)),
        });
        Assert.DoesNotContain(shut.Events, (e) => e.Type == "interrupt");
        Assert.Equal("travel", shut.State.Phase);
        Assert.Equal("workshop", shut.State.PendingPlaceId);
    }
}

/// <summary>character-mind/test/boundaries.test.ts, read as: the C# port imports only Hearth.Core and calls no model or network.</summary>
public class MindBoundaryTests
{
    [Fact]
    public void ImportsOnlyLocalModulesAndDoesNotCallALanguageModel()
    {
        var dir = System.IO.Path.Combine(Hearth.Core.Tests.Building.Gltf.RepoRoot(), "game", "core", "CharacterMind");
        var files = System.IO.Directory.GetFiles(dir, "*.cs");
        Assert.NotEmpty(files);
        var banned = new System.Text.RegularExpressions.Regex(@"openai|anthropic|langchain|HttpClient|System\.Net|Process\.Start", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var file in files)
        {
            var source = System.IO.File.ReadAllText(file);
            Assert.False(banned.IsMatch(source), file);
            foreach (var line in source.Split('\n').Where((l) => l.StartsWith("using ")))
                Assert.Matches(@"^using (static )?(System(\.Collections\.Generic|\.Linq|\.Text|\.Text\.Json)?|Hearth\.Core\.[A-Za-z.]+);", line.TrimEnd('\r'));
        }
    }
}

/// <summary>character-mind/test/city-life.test.ts: two households in one city.</summary>
public class MindCityLifeTests
{
    [Fact]
    public void SendsEachPersonAcrossStreetsToADifferentPublicPlace()
    {
        var city = AshRow();
        var compiled = CompileCity(city);
        var ada = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 90), ("stamina", 90), ("spark", 90), ("purpose", 70)));
        var bo = CreateMind("bo", "house-birch", 40, 6, N(("spark", 20), ("purpose", 90)));
        var actions = DistrictActions();
        var atTen = 10 * HOUR_SIM_SECONDS;
        var adaChoice = Decide(ada, new DecisionContext { SimSecond = atTen, City = city, Actions = actions, Schedule = new[] { WorkBlock() }, WalkMetersPerSecond = 1 });
        var boChoice = Decide(bo, new DecisionContext { SimSecond = atTen, City = city, Actions = actions, WalkMetersPerSecond = 1 });

        Assert.Equal("workshop", adaChoice.PlaceId);
        Assert.Equal("keep_schedule", adaChoice.Goal.Kind);
        Assert.Equal("travel", adaChoice.Phase);
        Assert.True(HasPoint(adaChoice.Route.Points, 0, -10));
        Assert.True(HasPoint(adaChoice.Route.Points, 20, -10));
        Assert.Contains(adaChoice.Route.Points, (p) => p.X >= 40);

        Assert.Equal("green", boChoice.PlaceId);
        Assert.Equal("satisfy_need", boChoice.Goal.Kind);
        Assert.Equal("spark", boChoice.Goal.NeedId);
        Assert.Contains(boChoice.Route.Points, (p) => p.X < 0);
        Assert.False(HasPoint(boChoice.Route.Points, 0, 6));

        var adaWalk = AdvanceMind(ada, atTen, 90, new DecisionContext { City = city, Actions = actions, Schedule = new[] { WorkBlock() }, WalkMetersPerSecond = 1, DecayPerSecond = N() });
        var workshop = compiled.Places["workshop"];
        Assert.True(IsInsidePlace(workshop, adaWalk.State.P));
        Assert.Equal(0, ada.X);
        Assert.Equal(40, bo.X);

        var boWalk = AdvanceMind(bo, atTen, 70, new DecisionContext { City = city, Actions = actions, WalkMetersPerSecond = 1, DecayPerSecond = N(("spark", 0)) });
        Assert.True(IsInsidePlace(compiled.Places["green"], boWalk.State.P));
        Assert.False(IsInsidePlace(workshop, boWalk.State.P));
    }

    [Fact]
    public void VisitsAnotherHomeWithoutTreatingEitherHouseAsItsOwnLot()
    {
        var ada = CreateMind("ada", "house-ash", 0, 6, N(("company", 5)));
        var decision = Decide(ada, new DecisionContext { SimSecond = 18 * HOUR_SIM_SECONDS, City = AshRow(), Actions = Only("visit-birch"), WalkMetersPerSecond = 1 });
        Assert.Equal("house-birch", decision.PlaceId);
        Assert.True(HasPoint(decision.Route.Points, 20, -10));
        var arrived = AdvanceMind(ada, 18 * HOUR_SIM_SECONDS, 80, new DecisionContext { City = AshRow(), Actions = Only("visit-birch"), WalkMetersPerSecond = 1, DecayPerSecond = N(("company", 0)) });
        Assert.True(IsInsidePlace(CompileCity(AshRow()).Places["house-birch"], arrived.State.P));
    }
}

/// <summary>character-mind/test/day.test.ts: a full day on the lane.</summary>
public class MindDayTests
{
    static readonly List<DayPerson> People = DayPeople();
    static readonly Dictionary<string, List<DayLeg>> Diaries = People.ToDictionary((p) => p.Id, RunDay);

    static double Clock(double second) => second / HOUR_SIM_SECONDS;
    static IEnumerable<string> Ids(IEnumerable<DayLeg> legs) => legs.Select((leg) => leg.ActionId);

    [Theory]
    [InlineData("mira")]
    [InlineData("jonah")]
    [InlineData("ada")]
    [InlineData("bo")]
    public void KeepsToRoomsAndStreets(string id)
    {
        var person = People.First((p) => p.Id == id);
        var legs = Diaries[id];
        Assert.False(legs.Any((leg) => leg.CrossesWall), FormatDay(person, legs));
        var rooms = new Dictionary<string, string>
        {
            ["sleep"] = "ash-bedroom", ["cook"] = "ash-kitchen", ["work-shift"] = "work-room", ["market-lunch"] = "market-room",
            ["market-supper"] = "market-room", ["visit-birch"] = "birch-parlor",
        };
        foreach (var leg in legs) Assert.Equal(rooms[leg.ActionId], leg.RoomId);
    }

    [Fact]
    public void GivesEachPersonADifferentRouteThroughTheDay()
    {
        var (mira, jonah, ada, bo) = (Diaries["mira"], Diaries["jonah"], Diaries["ada"], Diaries["bo"]);
        Assert.Equal(new[] { "sleep", "cook", "work-shift", "market-lunch", "work-shift", "sleep" }, Ids(mira));
        Assert.Equal(new[] { "sleep", "cook", "visit-birch", "market-lunch", "visit-birch", "sleep" }, Ids(jonah));
        Assert.Equal(new[] { "sleep", "cook", "work-shift", "market-supper", "sleep" }, Ids(ada));
        Assert.Equal(new[] { "sleep", "cook", "visit-birch", "market-lunch", "visit-birch", "sleep" }, Ids(bo));

        foreach (var legs in new[] { mira, jonah, ada, bo })
        {
            var meal = legs.First((leg) => leg.ActionId == "cook");
            Assert.True(meal.ThroughDoor);
            Assert.False(meal.ThroughStreet);
            Assert.InRange(Clock(meal.AtSecond), 7, 8.9999);
        }

        var miraLunch = mira.First((leg) => leg.ActionId == "market-lunch");
        var miraReturn = mira.Where((leg) => leg.ActionId == "work-shift").ElementAt(1);
        Assert.True(miraLunch.ThroughStreet);
        Assert.True(miraLunch.ThroughDoor);
        Assert.True(miraReturn.ThroughStreet);
        Assert.True(Clock(miraReturn.AtSecond) >= 13 && Clock(miraReturn.AtSecond) < 17);

        var jonahVisits = jonah.Where((leg) => leg.ActionId == "visit-birch").ToList();
        Assert.Equal(2, jonahVisits.Count);
        Assert.True(jonahVisits[0].ThroughStreet);
        Assert.True(jonahVisits[1].ThroughDoor);
        Assert.True(Clock(jonahVisits[0].AtSecond) >= 10 && Clock(jonahVisits[0].AtSecond) < 12);
        Assert.True(Clock(jonahVisits[1].AtSecond) >= 15 && Clock(jonahVisits[1].AtSecond) < 17);

        var adaSupper = ada.First((leg) => leg.ActionId == "market-supper");
        var adaSleep = ada.Where((leg) => leg.ActionId == "sleep").ElementAt(1);
        Assert.True(adaSupper.ThroughStreet);
        Assert.True(adaSleep.ThroughStreet);
        Assert.True(adaSleep.ThroughDoor);
        Assert.True(Clock(adaSleep.AtSecond) >= 22);

        var boVisits = bo.Where((leg) => leg.ActionId == "visit-birch").ToList();
        var boLunch = bo.First((leg) => leg.ActionId == "market-lunch");
        Assert.Equal(2, boVisits.Count);
        Assert.True(boVisits[0].AtSecond < boLunch.AtSecond);
        Assert.True(boLunch.AtSecond < boVisits[1].AtSecond);
        Assert.True(boVisits[0].ThroughStreet);
        Assert.True(boLunch.ThroughStreet);
        Assert.True(boVisits[1].ThroughDoor);
    }
}

/// <summary>character-mind/test/decide.test.ts: local utility decisions.</summary>
public class MindDecideTests
{
    static readonly double Noon = 12 * HOUR_SIM_SECONDS;

    static ActionScore ScoreOf(Decision decision, string? id) => decision.Scores.First((score) => score.ActionId == id);

    [Fact]
    public void IsAPureFunctionOfTheSameCityState()
    {
        var state = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 10)));
        var ctx = new DecisionContext { SimSecond = Noon, City = AshRow(), Actions = DistrictActions(), WalkMetersPerSecond = 1 };
        Assert.Equal(DecisionJson(Decide(state, ctx)), DecisionJson(Decide(state, ctx)));
        Assert.Equal(0, state.X);
    }

    [Fact]
    public void FeedsACriticalAppetiteEvenWhenTheWalkIsCostly()
    {
        var state = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 0)));
        var decision = Decide(state, new DecisionContext { SimSecond = Noon, City = AshRow(), Actions = Only("buy-meal"), Personality = new Personality { TravelWeight = 10 }, WalkMetersPerSecond = 1 });
        Assert.Equal("buy-meal", decision.ActionId);
        Assert.Equal("travel", decision.Phase);
        Assert.Equal("satisfy_need", decision.Goal.Kind);
        Assert.Equal("appetite", decision.Goal.NeedId);
        Assert.True(ScoreOf(decision, "buy-meal").Score < 0);
    }

    [Fact]
    public void WaitsWhenAMildErrandIsNotWorthALongWalk()
    {
        var state = CreateMind("ada", "house-ash", 0, 6, N(("spark", 70)));
        var decision = Decide(state, new DecisionContext { SimSecond = Noon, City = AshRow(), Actions = Only("stroll-green"), Personality = new Personality { TravelWeight = 50 }, WalkMetersPerSecond = 1 });
        Assert.Null(decision.ActionId);
        Assert.Equal("idle", decision.Phase);
        Assert.Equal("idle", decision.Goal.Kind);
    }

    [Fact]
    public void KeepsACommittedActionInsideTheStickinessMargin()
    {
        var inside = CreateMind("ada", "house-ash", 20, -16, N(("appetite", 40)));
        var actions = new List<Affordance>
        {
            new() { Id = "loaf", PlaceId = "market", Tags = new() { "meal" }, DurationSeconds = 5, Effects = N(("appetite", 40)) },
            new() { Id = "pastry", PlaceId = "market", Tags = new() { "meal" }, DurationSeconds = 5, Effects = N(("appetite", 36)) },
        };
        var ctx = new DecisionContext { SimSecond = Noon, City = AshRow(), Actions = actions };
        var open = Decide(inside, ctx);
        Assert.Equal("loaf", open.ActionId);
        var gap = ScoreOf(open, "loaf").Score - ScoreOf(open, "pastry").Score;
        var committed = inside.With((s) => s.Commitment = new Commitment { ActionId = "pastry" });
        Assert.Equal("pastry", Decide(committed, ctx with { Personality = new Personality { Stickiness = gap + 0.01 } }).ActionId);
        Assert.Equal("loaf", Decide(committed, ctx with { Personality = new Personality { Stickiness = 0 } }).ActionId);
    }

    [Fact]
    public void LetsARelationshipBiasBreakATie()
    {
        var inside = CreateMind("ada", "house-ash", 20, -16, N(("company", 30)));
        var actions = new List<Affordance>
        {
            new() { Id = "ada-chat", PlaceId = "market", Tags = new() { "talk" }, DurationSeconds = 5, Effects = N(("company", 20)) },
            new() { Id = "bo-chat", PlaceId = "market", Tags = new() { "talk" }, DurationSeconds = 5, Effects = N(("company", 20)) },
        };
        var ctx = new DecisionContext { SimSecond = 15 * HOUR_SIM_SECONDS, City = AshRow(), Actions = actions };
        Assert.Equal("ada-chat", Decide(inside, ctx).ActionId);
        Assert.Equal("bo-chat", Decide(inside, ctx with { SocialBias = new Dictionary<string, double> { ["bo-chat"] = 0.5 } }).ActionId);
    }

    [Fact]
    public void RefusesAClosedShopAnEmptyPurseAndSomeoneElsesBed()
    {
        var ada = CreateMind("ada", "house-ash", 0, 0, N(("appetite", 5), ("stamina", 5)));
        var night = Decide(ada, new DecisionContext { SimSecond = 3 * HOUR_SIM_SECONDS, City = AshRow(), Actions = DistrictActions(), Marks = 4 });
        Assert.Equal("closed", ScoreOf(night, "buy-meal").Reject);
        var day = Decide(ada, new DecisionContext { SimSecond = Noon, City = AshRow(), Actions = DistrictActions(), Marks = 4 });
        Assert.Equal("purse", ScoreOf(day, "buy-meal").Reject);
        Assert.Equal("household", ScoreOf(day, "sleep-birch").Reject);
        Assert.True(ScoreOf(day, "sleep-ash").Eligible);

        var bo = CreateMind("bo", "house-birch", 0, 0, N(("stamina", 5)));
        var homeward = Decide(bo, new DecisionContext { SimSecond = 23 * HOUR_SIM_SECONDS, City = AshRow(), Actions = DistrictActions(), WalkMetersPerSecond = 1 });
        Assert.Equal("house-birch", homeward.PlaceId);
        Assert.Equal("sleep-birch", homeward.ActionId);
    }

    [Fact]
    public void LowersSleepPressureForANightOwlAfterMidnight()
    {
        var tired = CreateMind("ada", "house-ash", 0, 6, N(("stamina", 30)));
        var sleep = Only("sleep-ash");
        var personality = new Personality { NightOwl = 1 };
        var night = Decide(tired, new DecisionContext { SimSecond = 2 * HOUR_SIM_SECONDS, City = AshRow(), Actions = sleep, Personality = personality });
        var morning = Decide(tired, new DecisionContext { SimSecond = 9 * HOUR_SIM_SECONDS, City = AshRow(), Actions = sleep, Personality = personality });
        Assert.True(ScoreOf(morning, "sleep-ash").Score > ScoreOf(night, "sleep-ash").Score);
    }
}

/// <summary>character-mind/test/needs.test.ts.</summary>
public class MindNeedsTests
{
    [Fact]
    public void DecaysAtTheConfiguredRateAndClampsAtEmpty()
    {
        var start = BlankNeeds(80);
        var faded = DecayNeeds(start, 10, N(("appetite", 0.5), ("stamina", 0), ("relief", 0), ("freshness", 0), ("company", 0), ("spark", 0), ("comfort", 0), ("purpose", 0)));
        Assert.Equal(75, faded["appetite"]);
        Assert.Equal(80, faded["stamina"]);
        Assert.Equal(80, start["appetite"]);
        Assert.Equal(0, DecayNeeds(BlankNeeds(3), 10, N(("relief", 1)))["relief"]);
    }

    [Fact]
    public void UsesTheHourlyDefaultsAsAPerSecondRate()
    {
        var afterHour = DecayNeeds(BlankNeeds(80), HOUR_SIM_SECONDS);
        Assert.True(Math.Abs(afterHour["appetite"] - 75) < 1e-9);
        Assert.True(Math.Abs(afterHour["comfort"] - 78) < 1e-9);
    }

    [Fact]
    public void TreatsAnEmptyNeedAsFullyUrgentAndAFullNeedAsQuiet()
    {
        Assert.Equal(1, NeedUrgency(0));
        Assert.Equal(0, NeedUrgency(100));
        Assert.Equal(0.25, NeedUrgency(50));
    }
}

/// <summary>character-mind/test/schedule.test.ts: schedules across midnight and weekdays.</summary>
public class MindScheduleTests
{
    const double Hour = HOUR_SIM_SECONDS;

    static ScheduleBlock Block() => new() { Id = "sleep", PlaceId = "house-ash", ActionTag = "sleep", StartSeconds = 23 * Hour, EndSeconds = 7 * Hour, Priority = 1 };

    [Fact]
    public void IsFullyPresentInsideAWindowAndAbsentOnceTheWindowCloses()
    {
        var shift = new ScheduleBlock { Id = "shift", PlaceId = "workshop", ActionTag = "work", StartSeconds = 9 * Hour, EndSeconds = 17 * Hour, Priority = 1 };
        Assert.Equal(1, ActiveWindow(10 * Hour, shift, null)?.Presence);
        Assert.Null(ActiveWindow(17 * Hour, shift, null));
    }

    [Fact]
    public void RampsDuringTheLeadAndWrapsANightBlockIntoTheNextMorning()
    {
        var sleep = Block() with { LeadSeconds = Hour };
        var lead = ActiveWindow(22 * Hour + Hour / 2, sleep, null);
        Assert.NotNull(lead);
        Assert.True(Math.Abs(lead!.Presence - 0.5) < 1e-9);
        var morning = 1 * DAY_SIM_SECONDS + Hour;
        var hit = ActiveWindow(morning, sleep, null)!;
        Assert.Equal(1, hit.Presence);
        Assert.Equal(23 * Hour, hit.Start);
        Assert.Equal(0, ActiveWindow(morning, sleep, 23 * Hour + 30 * 60)?.Presence);
    }

    [Fact]
    public void KeepsAWrappedBlockOnTheWeekdayItStarted()
    {
        var sleep = Block() with { Days = new() { 0, 1, 2, 3, 4 } };
        Assert.Equal(1, ActiveWindow(1 * DAY_SIM_SECONDS + Hour, sleep, null)?.Presence);
        Assert.Null(ActiveWindow(6 * DAY_SIM_SECONDS + 23 * Hour, sleep, null));
        Assert.Equal(1, ActiveWindow(1 * DAY_SIM_SECONDS + 23 * Hour, sleep, null)?.Presence);
    }

    [Fact]
    public void RejectsAnEmptyWindow()
    {
        Assert.Throws<MindInputError>(() => ActiveWindow(0, Block() with { StartSeconds = 0, EndSeconds = 0 }, null));
    }
}

/// <summary>character-mind/test/schema.test.ts: versioned mind saves.</summary>
public class MindSchemaTests
{
    [Fact]
    public void RoundTripsAPersonWhoIsAlreadyOnTheStreet()
    {
        var state = CreateMind("ada", "house-ash", 0, 6, N(("appetite", 0)));
        var walking = AdvanceMind(state, 12 * HOUR_SIM_SECONDS, 4, new DecisionContext { City = AshRow(), Actions = Only("buy-meal"), WalkMetersPerSecond = 1, DecayPerSecond = N(("appetite", 0)) }).State;
        var raw = SerializeMind(walking);
        var loaded = ParseMind(raw);
        Assert.Equal(SerializeMind(loaded), SerializeMind(ParseMind(SerializeMind(loaded))));
        Assert.Equal("travel", loaded.Phase);
        Assert.Equal(walking.X, loaded.X);
        Assert.Equal(walking.Z, loaded.Z);
        Assert.Equal(1, loaded.SchemaVersion);
        Assert.True(loaded.Route!.Meters > 0);
        Assert.Null(loaded.Route.SpotId);
        var older = System.Text.Json.Nodes.JsonNode.Parse(raw)!;
        older["route"]!.AsObject().Remove("spotId");
        var legacy = ParseMind(older.ToJsonString());
        Assert.Null(legacy.Route?.SpotId);
        Assert.Equal(walking.X, legacy.X);
    }

    [Fact]
    public void RejectsADifferentSchemaVersionAndUnknownFields()
    {
        var raw = SerializeMind(CreateMind("ada", "house-ash", 1, 2));
        var parsed = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
        parsed["schemaVersion"] = 2;
        Assert.Throws<MindInputError>(() => ParseMind(parsed.ToJsonString()));
        parsed["schemaVersion"] = 1;
        parsed["lotId"] = "house-ash";
        Assert.Throws<MindInputError>(() => ParseMind(parsed.ToJsonString()));
        Assert.Throws<MindInputError>(() => ParseMind("{"));
    }
}
