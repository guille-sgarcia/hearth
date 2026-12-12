using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;
using SimAction = Hearth.Core.Sim.Action;
using SimLayout = Hearth.Core.Sim.Layout;

namespace Hearth.Core.Tests.Sim;

/// <summary>test/living-world.test.ts.</summary>
public class LivingWorldTests
{
    static readonly Weather Clear = new("clear", 1, 0, false, 0, "Clear");
    static readonly Weather Rain = new("rain", 0.46, 0.28, true, 6, "Rain");

    static Agent Ren(World world) => world.Agents.First((agent) => agent.Id == "ren");

    static void Calm(Agent agent)
    {
        agent.Action = null;
        agent.Channels = null;
        JsJson.DeleteKey(agent, "channels");
        agent.Goals = new List<Goal>();
        agent.LastAct = null;
        JsJson.DeleteKey(agent, "lastAct");
        agent.Dawn = null;
        JsJson.DeleteKey(agent, "dawn");
        agent.SocialCooldown = 40;
        agent.Traits = new Traits { Sociability = 0.4, Diligence = 0.4, NightOwl = false, Playfulness = 0.4, Neatness = 0.4 };
    }

    static double SkyDay(double seed, double minute, bool wet)
    {
        for (var day = 1; day < 80; day += 1)
        {
            var sky = Weathers.WeatherAt(seed, day, minute);
            if (wet ? sky.Wet : sky.Kind == "clear") return day;
        }
        throw new Exception(wet ? "rain" : "clear");
    }

    static string IntentSpot(Intent intent) => !string.IsNullOrEmpty(intent.ObjectId) ? intent.ObjectId : !string.IsNullOrEmpty(intent.PartnerId) ? intent.PartnerId : intent.Type;

    static bool SpotSheltered(World world, Intent intent)
    {
        if (!string.IsNullOrEmpty(intent.PartnerId))
        {
            var partner = world.Agents.FirstOrDefault((agent) => agent.Id == intent.PartnerId);
            return partner != null && Weathers.IsSheltered(partner.X, partner.Z);
        }
        if (string.IsNullOrEmpty(intent.ObjectId)) return false;
        var obj = world.Objects.FirstOrDefault((item) => item.Id == intent.ObjectId);
        return obj != null && Weathers.IsSheltered(obj.UseX, obj.UseZ);
    }

    static bool GoingToSleep(Agent agent)
    {
        var action = agent.Action;
        return (action?.Type == "use" && action.Verb == "sleep") || (action?.Type == "go" && action.Next?.Type == "use" && action.Next.Verb == "sleep");
    }

    [Fact]
    public void NamesMondayAndSaturdayAndDoesNotTreatSaturdayEveningAsAMondayNight()
    {
        Assert.Equal("Monday", Calendar.WeekdayName(1));
        Assert.Equal("Saturday", Calendar.WeekdayName(6));
        Assert.Equal("Sunday", Calendar.WeekdayName(7));
        var mondayNight = Calendar.DayPlanOf(1, 3 * 60);
        var saturdayEvening = Calendar.DayPlanOf(6, 19 * 60);
        Assert.True(mondayNight.NightRest > 20);
        Assert.True(saturdayEvening.NightRest < 0);
        Assert.True(saturdayEvening.Social > mondayNight.Social);
        Assert.False(Calendar.PlaceOpen("harbor", 1, 3 * 60));
        Assert.True(Calendar.PlaceOpen("harbor", 1, 10 * 60));
        Assert.False(Calendar.PlaceOpen("harbor", 6, 19 * 60));
        Assert.True(Calendar.PlaceOpen("cinder-green", 6, 19 * 60));
    }

    [Fact]
    public void SendsTheSamePersonToBedAt3AmAndNotToBedOnSaturdayEvening()
    {
        var asleep = Worlds.CreateWorld(4);
        var out_ = Worlds.CreateWorld(4);
        asleep.Clock.Day = 1;
        asleep.Clock.Minute = 3 * 60;
        out_.Clock.Day = 6;
        out_.Clock.Minute = 19 * 60;
        foreach (var world in new[] { asleep, out_ })
        {
            var ren = Ren(world);
            ren.X = 13.55;
            ren.Z = 6.35;
            ren.Needs = SimulateTests.N(78, 50, 80, 82);
            ren.Motives = new Motives { Fun = 28, Hygiene = 80 };
            ren.Traits = new Traits { Sociability = 0.4, Diligence = 0.4, NightOwl = false };
            ren.SocialCooldown = 40;
            ren.Action = null;
        }
        Assert.Equal("sleep", Decisions.ChooseIntent(asleep, Ren(asleep)).Type);
        var evening = Decisions.ChooseIntent(out_, Ren(out_));
        Assert.NotEqual("sleep", evening.Type);
        Assert.NotEqual("work", evening.Type);
    }

    [Fact]
    public void DimsTheSunAtNightAndAgainInTheRain()
    {
        Assert.True(Weathers.SkyLookOf(3 * 60, Clear).Sun < Weathers.SkyLookOf(12 * 60, Clear).Sun);
        Assert.True(Weathers.SkyLookOf(12 * 60, Rain).Sun < Weathers.SkyLookOf(12 * 60, Clear).Sun);
        Assert.NotEqual(Weathers.SkyLookOf(12 * 60, Clear).Zenith, Weathers.SkyLookOf(18 * 60 + 30, Rain).Zenith);
        Assert.Equal(Weathers.WeatherAt(3, 2, 8 * 60), Weathers.WeatherAt(3, 2, 8 * 60 + 20));
    }

    [Fact]
    public void SendsAMildHungerToBreakfastAndNotToTheSameMealInTheAfternoon()
    {
        var world = Worlds.CreateWorld(8);
        var ren = Ren(world);
        Calm(ren);
        ren.Needs = SimulateTests.N(58, 82, 84, 70);
        ren.Motives = new Motives { Fun = 80, Hygiene = 78, Comfort = 80 };
        ren.X = 10;
        ren.Z = 8;
        world.Clock.Day = 1;
        world.Clock.Minute = 8 * 60;
        var morning = Decisions.ChooseIntent(world, ren);
        world.Clock.Minute = 15 * 60;
        var afternoon = Decisions.ChooseIntent(world, ren);
        Assert.Equal("eat", morning.Type);
        Assert.NotEqual("eat", afternoon.Type);
    }

    [Fact]
    public void KeepsAWalkOutOfTheRainAndAllowsItWhenTheSkyIsClear()
    {
        const double minute = 15 * 60;
        var dryDay = SkyDay(5, minute, false);
        var wetDay = SkyDay(5, minute, true);
        var dry = Worlds.CreateWorld(5);
        var wet = Worlds.CreateWorld(5);
        foreach (var world in new[] { dry, wet })
        {
            var ren = Ren(world);
            Calm(ren);
            ren.Needs = SimulateTests.N(88, 86, 86, 86);
            ren.Motives = new Motives { Fun = 86, Hygiene = 86, Comfort = 28 };
            ren.X = 9;
            ren.Z = 1.2;
            world.Clock.Minute = minute;
        }
        dry.Clock.Day = dryDay;
        wet.Clock.Day = wetDay;
        var outside = Decisions.ChooseIntent(dry, Ren(dry));
        var inside = Decisions.ChooseIntent(wet, Ren(wet));
        Assert.True(outside.Type == "comfort" || outside.Type == "fun" || outside.Type == "social");
        Assert.False(SpotSheltered(dry, outside));
        Assert.True(SpotSheltered(wet, inside));
        Assert.NotEqual(IntentSpot(outside), IntentSpot(inside));
    }

    [Fact]
    public void DoesNotOpenTheNextMorningOnYesterdaysFirstStop()
    {
        var seen = new HashSet<string>();
        (string Kind, string ObjectId)? previous = null;
        for (var day = 1; day <= 8; day += 1)
        {
            var world = Worlds.CreateWorld(6);
            var ren = Ren(world);
            Calm(ren);
            ren.X = 10;
            ren.Z = 8;
            world.Clock.Day = day;
            world.Clock.Minute = 8 * 60;
            if (previous is var (kind, objectId)) ren.Dawn = new Dawn { Day = day - 1, Kind = kind, ObjectId = objectId };
            var intent = Decisions.ChooseIntent(world, ren);
            var spot = IntentSpot(intent);
            Assert.True(spot.Length > 0);
            if (previous is var (k, o)) Assert.NotEqual($"{k}:{o}", $"{intent.Type}:{spot}");
            seen.Add($"{intent.Type}:{spot}");
            previous = (intent.Type, spot);
        }
        Assert.True(seen.Count > 1);
    }

    [Fact]
    public void WalksAlongTheRouteAndDoesNotJumpWhenTheCameraArrives()
    {
        var world = Worlds.CreateWorld(1);
        var jonah = world.Agents.First((agent) => agent.Id == "jonah");
        jonah.Action = new SimAction { Type = "go", Waypoints = new List<Waypoint> { new(jonah.X + 20, jonah.Z) }, Next = Followup.Idle(), Stuck = 0 };
        world.Watch = new Watch { X = jonah.X + 80, Z = jonah.Z + 80 };
        var previous = jonah.X;
        for (var i = 0; i < 20; i++)
        {
            SimLoop.Simulate(world, 0.05);
            var step = jonah.X - previous;
            Assert.True(step >= -0.001);
            Assert.True(step <= 1.65 * 0.05 + 0.02);
            previous = jonah.X;
        }
        Assert.True(jonah.X > 24);
        var (x, z) = (jonah.X, jonah.Z);
        world.Watch = new Watch { X = jonah.X, Z = jonah.Z };
        SimLoop.Simulate(world, 0.05);
        Assert.True(Math.Sqrt((jonah.X - x) * (jonah.X - x) + (jonah.Z - z) * (jonah.Z - z)) <= 1.65 * 0.05 + 0.05);
        Assert.Contains("jonah", world.Agents.Select((agent) => agent.Id));
        Assert.All(world.ActiveChunks, (id) => Assert.Contains(SimLayout.CHUNKS, (chunk) => chunk.Id == id));
    }

    [Fact]
    public void KeepsAHeldBookWhenTheReaderComesIntoView()
    {
        var world = Worlds.CreateWorld(1);
        var ren = Ren(world);
        var book = world.Objects.First((obj) => obj.Id == "ash-bookcase");
        ren.X = book.UseX;
        ren.Z = book.UseZ;
        ren.Action = new SimAction { Type = "use", ObjectId = book.Id, Verb = "work", Clip = "read", Remaining = 12, Stage = "hold", Label = "Read" };
        book.OccupantId = ren.Id;
        world.Watch = new Watch { X = ren.X + 60, Z = ren.Z - 40 };
        SimLoop.Simulate(world, 2);
        void Reading(bool stage)
        {
            Assert.Equal("use", ren.Action?.Type);
            Assert.Equal("read", ren.Action?.Clip);
            Assert.Equal(book.Id, ren.Action?.ObjectId);
            if (stage) Assert.Equal("hold", ren.Action?.Stage);
            Assert.Equal(book.Id, ren.Hands?.ObjectId);
            Assert.Equal("read", ren.Hands?.Clip);
            Assert.Equal(ren.Id, book.OccupantId);
        }
        Reading(true);
        Assert.True(Math.Sqrt((ren.X - book.UseX) * (ren.X - book.UseX) + (ren.Z - book.UseZ) * (ren.Z - book.UseZ)) < 0.05);
        var (x, z) = (ren.X, ren.Z);
        world.Watch = new Watch { X = ren.X, Z = ren.Z };
        SimLoop.Simulate(world, 0.05);
        Assert.True(Math.Sqrt((ren.X - x) * (ren.X - x) + (ren.Z - z) * (ren.Z - z)) < 0.05);
        Reading(false);
    }

    [Fact]
    public void PutsAnUnseenPersonToBedAtNightInsteadOfLeavingThemInTheYard()
    {
        var world = Worlds.CreateWorld(2);
        var ren = Ren(world);
        ren.X = 9;
        ren.Z = 1.2;
        ren.Action = null;
        ren.Channels = null;
        JsJson.DeleteKey(ren, "channels");
        ren.Needs = SimulateTests.N(78, 46, 76, 74);
        ren.Motives = new Motives { Fun = 70, Hygiene = 70, Comfort = 70 };
        ren.SocialCooldown = 10;
        var (x, z) = (ren.X, ren.Z);
        world.Watch = new Watch { X = 220, Z = 180 };
        world.Clock.Minute = 22 * 60 + 30;
        world.Clock.TimeScale = 6;
        SimLoop.Simulate(world, 3);
        Assert.True(GoingToSleep(ren));
        Assert.True(Math.Sqrt((ren.X - x) * (ren.X - x) + (ren.Z - z) * (ren.Z - z)) > 0.3);
    }
}
