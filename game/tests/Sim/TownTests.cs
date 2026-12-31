using System;
using System.Linq;
using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>The town layer: the calendar, seasons, happenings, notices, and how they save.</summary>
public class TownTests
{
    static void Run(World world, double minutes)
    {
        var step = 1 / Time.DEFAULT_TIMESCALE;
        var end = world.Clock.Day * 1440 + world.Clock.Minute + minutes;
        while (world.Clock.Day * 1440 + world.Clock.Minute < end) SimLoop.Simulate(world, step);
    }

    [Fact]
    public void TheCalendarCountsWeekdaysAndSeasons()
    {
        var first = Seasons.DateOf(1, 7);
        Assert.Equal("spring", first.Id);
        Assert.Equal(1, first.DayOfSeason);
        Assert.Equal(1, first.Year);
        Assert.Equal("summer", Seasons.DateOf(8, 7).Id);
        Assert.Equal("winter", Seasons.DateOf(22, 7).Id);
        Assert.Equal(2, Seasons.DateOf(29, 7).Year);
        Assert.Equal("autumn", Seasons.DateOf(7, 3).Id);
        Assert.Equal(Seasons.DateOf(1, 7).Weekday, Seasons.DateOf(8, 7).Weekday);
    }

    [Fact]
    public void SummerDaysAreLongerAndWarmerThanWinterDays()
    {
        var summer = Seasons.SunTimes(11, 7);
        var winter = Seasons.SunTimes(25, 7);
        Assert.True(summer.Rise < winter.Rise, $"summer sunrise {summer.Rise} before winter {winter.Rise}");
        Assert.True(summer.Set > winter.Set);
        double Mean(double from) => Enumerable.Range(0, 7).Average((d) => Seasons.TemperatureAt(42, from + d, 14 * 60, 7));
        Assert.True(Mean(8) > Mean(22) + 10, $"summer {Mean(8):0.0} vs winter {Mean(22):0.0}");
        // The sun is up at noon all year and down at midnight.
        Assert.True(Seasons.SunDirection(25, 12 * 60, 7).Y > 0);
        Assert.True(Seasons.SunDirection(11, 0, 7).Y < 0);
    }

    [Fact]
    public void SnowFallsOnlyInWinterAndTheSkyIsTheSameEachTime()
    {
        for (var seed = 1; seed <= 6; seed++)
        {
            for (var day = 1; day <= 56; day++)
            {
                for (var minute = 0; minute < 1440; minute += 120)
                {
                    var sky = Weathers.WeatherAt(seed, day, minute, 7);
                    Assert.Equal(sky.Kind, Weathers.WeatherAt(seed, day, minute, 7).Kind);
                    if (sky.Kind == "snow") Assert.Equal("winter", Seasons.DateOf(day, 7).Id);
                }
            }
        }
        var snowy = Enumerable.Range(1, 40).Count((seed) => Enumerable.Range(22, 7).Any((day) => Weathers.WeatherAt(seed, day, 12 * 60, 7).Kind == "snow"));
        Assert.True(snowy > 10, $"only {snowy} of 40 winters saw snow");
    }

    [Fact]
    public void TheDefaultSpringKeepsTheTypeScriptSky()
    {
        // The goldens replay spring days; spring must ask the same of the hash as before seasons.
        for (var day = 1; day <= 7; day++)
            for (var minute = 0; minute < 1440; minute += 60)
                Assert.Equal(Weathers.WeatherAt(7, day, minute).Kind, Weathers.WeatherAt(7, day, minute, Seasons.DEFAULT_SEASON_DAYS).Kind);
    }

    [Fact]
    public void ColdKeepsPeopleInAndAFineDayDrawsThemOut()
    {
        Assert.True(Seasons.OutdoorPull(-2, "snow") < Seasons.OutdoorPull(-2, "clear"));
        Assert.True(Seasons.OutdoorPull(-6, "clear") < 0);
        Assert.True(Seasons.OutdoorPull(22, "clear") > 0);
        Assert.Equal(0, Seasons.OutdoorPull(12, "cloudy"));
    }

    [Fact]
    public void TheWeekHasItsHappenings()
    {
        var week = Enumerable.Range(1, 7).SelectMany((day) => Happenings.PublicFor(day, 7)).ToList();
        Assert.Contains(week, (item) => item.Kind == "market");
        Assert.Contains(week, (item) => item.Kind == "bonfire");
        Assert.Contains(week, (item) => item.Indoors);
        Assert.All(week, (item) => Assert.True(item.End > item.Start));
        var winter = Enumerable.Range(22, 7).SelectMany((day) => Happenings.PublicFor(day, 7)).Select((item) => item.Title).ToList();
        Assert.NotEqual(week.Select((item) => item.Title), winter);
    }

    [Fact]
    public void AnyoneCanHostAGatheringAndFriendsAreAsked()
    {
        var world = Worlds.CreateLane(3);
        var host = world.Agents.First((agent) => agent.Id == "maren");
        var item = Happenings.HostGathering(world, host.Id, "birthday", "Maren's birthday", world.Clock.Day, 18 * 60, 20.5 * 60);
        Assert.NotNull(item);
        Assert.Equal("maren", item!.HostId);
        Assert.Equal("Maren's birthday", item.Title);
        Assert.Contains(item, world.Town!.Events);
        Assert.Equal(host.HomeChunkId, item.Venue);
        Assert.DoesNotContain("maren", item.Invited!);
        Assert.Contains(world.Town.Notes, (note) => note.Who != null && note.Who.Contains("maren"));
        // A gathering already planned that evening is not doubled.
        Assert.Null(Happenings.HostGathering(world, host.Id, day: world.Clock.Day, startMinute: 18 * 60, endMinute: 20 * 60));
        Assert.Null(Happenings.HostGathering(world, "nobody"));
    }

    [Fact]
    public void OnlyNewLanesHaveAFairFirstDayEvenAcrossASave()
    {
        var seed = Enumerable.Range(1, 500).First(s => Weathers.WeatherAt(s, 1, 660).Wet && Weathers.WeatherAt(s, 2, 660).Wet);
        var lane = Worlds.CreateLane(seed);
        lane.Clock.Minute = 660;
        var rng = lane.Rng;
        Assert.Equal("cloudy", Weathers.WeatherOf(lane).Kind);
        Assert.True(Commute.LaneIsWet(seed, 1, 660));
        Assert.False(Commute.LaneIsWet(seed, 1, 660, fairStart: true));
        lane.Clock.Day = 1.75;
        Assert.False(Commute.LaneIsWet(lane));
        Assert.Equal("cloudy", Weathers.WeatherOf(lane).Kind);
        lane.Clock.Day = 1;
        var resumed = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane));
        for (int m = 0; m < 1440; m += 60)
        {
            resumed.Clock.Minute = m;
            var original = Weathers.WeatherAt(seed, 1, m);
            Assert.Equal(original.Kind == "clear" ? "clear" : "cloudy", Weathers.WeatherOf(resumed).Kind);
        }
        Assert.Equal(rng, resumed.Rng);
        resumed.Clock.Day = 2;
        resumed.Clock.Minute = 660;
        Assert.Equal(Weathers.WeatherAt(seed, 2, 660), Weathers.WeatherOf(resumed));
        Assert.True(Commute.LaneIsWet(resumed));

        lane.Town!.FairStart = null;
        var old = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane));
        Assert.Equal(Weathers.WeatherAt(seed, 1, 660), Weathers.WeatherOf(old));
        Assert.True(Commute.LaneIsWet(old));
    }

    [Fact]
    public void RainMovesAGreenHappeningUnderThePavilion()
    {
        var world = Worlds.CreateLane(5);
        var day = world.Clock.Day = 2;
        // Find a wet hour on a planned green event's day, then hold one there.
        var item = new TownEvent
        {
            Id = "test-1", Kind = "market", Title = "Test market", Place = "Cinder Green", Venue = "cinder-green",
            X = Happenings.MARKET.X, Z = Happenings.MARKET.Z, Radius = 4, Day = day, Start = world.Clock.Minute + 1, End = world.Clock.Minute + 120,
        };
        world.Town!.Events.Add(item);
        var wet = Enumerable.Range(0, 200).Select((seed) => (double)seed).First((seed) => Weathers.WeatherAt(seed, day, item.Start + 1, Seasons.SeasonDaysOf(world)).Wet);
        world.Seed = wet;
        Run(world, 3);
        Assert.Equal("on", item.State);
        Assert.True(item.Covered);
        Assert.Equal(Happenings.PAVILION.X, item.X);
    }

    [Fact]
    public void NoticesNameThingsTheWayPeopleSayThem()
    {
        var world = Worlds.CreateLane(3);
        var party = new TownEvent { Title = "Jonah's house party", HostId = "jonah" };
        var supper = new TownEvent { Title = "Supper at Moss House", HostId = "tess" };
        var fire = new TownEvent { Title = "Midsummer bonfire" };
        Assert.Equal("Jonah's house party", Happenings.Named(world, party));
        Assert.Equal("supper at Moss House", Happenings.Named(world, supper));
        Assert.Equal("the midsummer bonfire", Happenings.Named(world, fire));
        fire.Came.AddRange(new[] { "maren", "soren", "hugo" });
        Assert.Equal("Maren, Soren and one other came to the midsummer bonfire", Happenings.Summary(world, fire));
    }

    [Fact]
    public void AnyoneCanPostToTheFeedAndItKeepsTheLatest()
    {
        var world = Worlds.CreateLane(3);
        for (var i = 0; i < 80; i++) Town.Post(world, "life", $"note {i}", new() { "ren" });
        Assert.Equal(60, world.Town!.Notes.Count);
        Assert.Equal("note 79", world.Town.Notes[^1].Text);
        Assert.Equal(world.Clock.Day, world.Town.Notes[^1].Day);
    }

    [Fact]
    public void TheTownSavesAndLoadsWithTheDate()
    {
        var world = Worlds.CreateLane(11);
        Town.SetSeasonDays(world, 4);
        Run(world, 600);
        Happenings.HostGathering(world, "hugo", day: world.Clock.Day + 1);
        Town.Post(world, "life", "Hugo planted tomatoes");
        var raw = SaveFormat.SaveWorld(world, "t");
        var back = SaveFormat.LoadWorld(raw);
        Assert.NotNull(back.Town);
        Assert.Equal(4, back.Town!.SeasonDays);
        Assert.True(back.Town.Rhythm);
        Assert.Equal(world.Town!.Events.Select((item) => item.Id), back.Town.Events.Select((item) => item.Id));
        Assert.Equal(world.Town.Notes.Select((note) => note.Text), back.Town.Notes.Select((note) => note.Text));
        Assert.Equal(Seasons.DateOf(world), Seasons.DateOf(back));
        static string TownOf(World w) => JsonNode.Parse(SaveFormat.SaveWorld(w, "t"))!["world"]!["town"]!.ToJsonString();
        Assert.Equal(TownOf(world), TownOf(back));
        // And the town carries on the same as in the world that never saved (paths in flight are
        // not saved, so people may step differently; the calendar must not).
        Run(world, 240);
        Run(back, 240);
        Assert.Equal(TownOf(world), TownOf(back));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    public void ALoadedLaneGoesOnAsTheSavedOneWould(double seed)
    {
        var world = Worlds.CreateLane(seed);
        Run(world, 600);
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(world, "t"));
        // (What each person used lately is saved: without it they chose differently within minutes of loading.)
        for (var i = 0; i < 24; i++)
        {
            Run(world, 10);
            Run(back, 10);
            Assert.Equal(world.Agents.Select((a) => (a.Id, a.X, a.Z)), back.Agents.Select((a) => (a.Id, a.X, a.Z)));
        }
        Assert.Equal(world.Town!.Notes.Select((n) => (n.Minute, n.Text)), back.Town!.Notes.Select((n) => (n.Minute, n.Text)));
    }

    [Fact]
    public void ASaveFromBeforeTheTownLoadsWithAFreshOne()
    {
        var world = Worlds.CreateLane(11);
        Run(world, 90);
        var node = JsonNode.Parse(SaveFormat.SaveWorld(world))!.AsObject();
        Assert.True(node["world"]!.AsObject().Remove("town"));
        var day = world.Clock.Day;
        var back = SaveFormat.LoadWorld(node.ToJsonString());
        Assert.NotNull(back.Town);
        Assert.Equal(Seasons.DEFAULT_SEASON_DAYS, back.Town!.SeasonDays);
        Assert.Equal(day, back.Clock.Day);
        Assert.Equal(Seasons.DateOf(day), Seasons.DateOf(back));
        // Friendships that already exist are not announced as new.
        Run(back, 120);
        Assert.DoesNotContain(back.Town.Notes, (note) => note.Kind == "friends");
        // A bad season length falls back to the default.
        var broken = JsonNode.Parse(SaveFormat.SaveWorld(world))!.AsObject();
        broken["world"]!["town"]!["seasonDays"] = "lots";
        Assert.Equal(Seasons.DEFAULT_SEASON_DAYS, Seasons.SeasonDaysOf(SaveFormat.LoadWorld(broken.ToJsonString())));
    }

    [Fact]
    public void PassersByComeAndGoByTheHourAndTheSky()
    {
        Assert.Equal(Townsfolk.At(7, 3, 8 * 60, 7), Townsfolk.At(7, 3, 8 * 60, 7));
        double Count(double from, double to, Func<double, bool>? when = null)
        {
            var total = 0.0;
            var samples = 0;
            for (var day = 1; day <= 28; day++)
                for (var m = from; m < to; m += 20)
                {
                    if (when != null && !when(day)) continue;
                    total += Townsfolk.At(3, day, m, 7).Count;
                    samples++;
                }
            return total / Math.Max(1, samples);
        }
        var morning = Count(8 * 60, 10 * 60);
        var night = Count(1 * 60, 4 * 60);
        Assert.True(morning > night * 3, $"morning {morning:0.0} vs night {night:0.0}");
        Assert.True(morning >= 2, $"only {morning:0.0} passers on a morning");
        for (var day = 1; day <= 28; day++)
            for (var m = 0; m < 1440; m += 30)
            {
                var passing = Townsfolk.At(5, day, m, 7);
                Assert.True(passing.Count <= Townsfolk.CAP);
                Assert.All(passing, (p) => Assert.InRange(p.X, Townsfolk.WEST, Townsfolk.EAST));
                Assert.Equal(passing.Count, passing.Select((p) => p.Id).Distinct().Count());
            }
        Assert.True(Townsfolk.WeatherShare("rain", 12) < Townsfolk.WeatherShare("clear", 12));
        Assert.True(Townsfolk.WeatherShare("snow", -3) < Townsfolk.WeatherShare("cloudy", 8));
        Assert.Equal(6, Townsfolk.Looks.Count);
    }

    [Fact]
    public void SnowLiesAfterItFallsAndMeltsInTheThaw()
    {
        for (var seed = 1; seed <= 30; seed++)
        {
            for (var day = 1; day <= 28; day++)
            {
                var cover = Seasons.SnowCover(seed, day, 12 * 60, 7);
                Assert.InRange(cover, 0, 1);
                if (Seasons.DateOf(day, 7).Id is "summer") Assert.Equal(0, cover);
            }
        }
        var white = Enumerable.Range(1, 30).Any((seed) => Enumerable.Range(22, 7).Any((day) => Seasons.SnowCover(seed, day, 12 * 60, 7) > 0.5));
        Assert.True(white, "no winter ever whitened the lane");
    }

    [Fact]
    public void TheSnapshotCarriesTheTown()
    {
        var world = Worlds.CreateLane(3);
        using var sim = new SimThread(world);
        sim.Advance(0.2);
        var snap = sim.Latest();
        Assert.Equal(Seasons.DateOf(world.Clock.Day).Id, snap.Town.Date.Id);
        Assert.NotEmpty(snap.Town.Events);
        Assert.Equal(Weathers.WeatherOf(world).Kind, snap.Sky);
        var first = snap.Town;
        sim.Advance(0.05);
        // Unchanged, the town view is shared rather than copied.
        Assert.Same(first, sim.Latest().Town);
    }
}
