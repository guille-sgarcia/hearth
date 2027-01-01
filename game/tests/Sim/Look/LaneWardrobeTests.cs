using System;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

public class LaneWardrobeTests
{
    [Fact]
    public void FirstMorningAndOldSavesKeepDifferentWardrobes()
    {
        var lane = NewGames.Begin(7, "ash");
        Assert.Equal(9, lane.Agents.Select(a => a.Appearance.Top).Distinct().Count());
        Assert.Equal(9, lane.Agents.Select(a => a.Appearance.Hair).Distinct().Count());
        foreach (var agent in lane.Agents)
        {
            Assert.Empty(LookValidate.ValidateLook(agent.Look, LookData.CATALOGUE).Issues);
            Assert.Equal("everyday-1", agent.Wearing.Outfit);
            Assert.Contains(agent.Look.Outfits["everyday"], o => o.Id == PlayWardrobe.Cold);
            Assert.Equal("shoe.bare", agent.Look.Outfits["sleep"][0].Wear["shoes"].Id);
            Assert.NotEmpty(agent.Look.Outfits["party"]);
        }
        var old = Worlds.CreateWorld(7);
        var restored = SaveFormat.LoadWorld(SaveFormat.SaveWorld(old));
        Assert.Equal("long", restored.Agents[0].Appearance.Hair);
        Assert.Equal("croptop", restored.Agents[0].Appearance.TopStyle);
        Assert.Equal("waves", lane.Agents[0].Appearance.Hair);
        Assert.Equal("cardigan", lane.Agents[0].Appearance.TopStyle);
        var saved = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane));
        Assert.Equal(lane.Agents.Select(a => a.Appearance.Top), saved.Agents.Select(a => a.Appearance.Top));
    }

    [Fact]
    public void WeatherDoesNotSpendTheSimStreamOrBreakPlayerLocks()
    {
        var lane = Worlds.CreateLane(7);
        var mira = lane.Agents[0];
        var rng = lane.Rng;
        lane.Clock.Day = Enumerable.Range(2, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) < 8);
        Dress.Redress(lane, mira);
        Assert.Equal(PlayWardrobe.Cold, mira.Wearing.Outfit);
        Assert.Equal("boots", mira.Appearance.ShoeStyle);
        double coldDay = lane.Clock.Day;
        lane.Clock.Day = Enumerable.Range(2, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) >= 8);
        Assert.True(Dress.Redress(lane, mira));
        Assert.Equal("everyday-1", mira.Wearing.Outfit);
        lane.Clock.Day = coldDay;
        Dress.ChangeInto(lane, mira, "everyday", "player", "everyday-1");
        Assert.False(Dress.Redress(lane, mira));
        Assert.Equal("everyday-1", mira.Wearing.Outfit);
        Assert.Equal(rng, lane.Rng);
    }

    [Fact]
    public void AChildActuallyJoiningTheLaneGetsAnEverydayPaletteAndColdClothes()
    {
        var lane = Worlds.CreateLane(7);
        Life.Ensure(lane);
        var id = Expect.Give(lane, "mira", null, 5);
        var child = lane.Agents.Single(a => a.Id == id);
        Assert.Contains(child.Look.Outfits["everyday"], o => o.Id == PlayWardrobe.Cold);
        Assert.DoesNotContain(lane.Agents.Where(a => a != child), a => a.Appearance.Top == child.Appearance.Top);
    }

    [Theory]
    [InlineData("everyday", false)]
    [InlineData("formal", false)]
    [InlineData("everyday", true)]
    [InlineData("formal", true)]
    public void WakingInTheColdKeepsAnOutfitChosenWhileAsleep(string occasion, bool cancel)
    {
        var lane = Worlds.CreateLane(7);
        var mira = lane.Agents[0];
        lane.Clock.Day = Enumerable.Range(2, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) < 8);
        mira.Action = new() { Type = "use", ObjectId = "ash-bed", Verb = "sleep", Remaining = 1 };
        Assert.True(Dress.Redress(lane, mira));
        Assert.Equal("sleep", mira.Wearing.Occasion);
        var outfit = mira.Look.Outfits[occasion][0].Id;
        Assert.True(Dress.ChangeInto(lane, mira, occasion, "player", outfit));
        var lockedUntil = mira.DressLock;

        if (cancel) Actions.CancelAction(lane, mira);
        else
        {
            Actions.ProgressAction(lane, mira, 0.1, 5);
            for (int i = 0; i < 100 && mira.Action != null; i++) Actions.ProgressAction(lane, mira, 0.1, 0);
        }

        Assert.Null(mira.Action);
        Assert.True(Dress.DressLocked(lane, mira));
        Assert.Equal(lockedUntil, mira.DressLock);
        Assert.Equal(occasion, mira.Wearing.Occasion);
        Assert.Equal(outfit, mira.Wearing.Outfit);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.99)]
    public void WarmingUpAndTheEverydayButtonBothResumeCasualRotation(double roll)
    {
        var lane = Worlds.CreateLane(7);
        var mira = lane.Agents[0];
        mira.Look.Rotate = "random";
        var days = mira.Look.Outfits["everyday"];
        var extra = JsJson.Clone(days[0]);
        extra.Id = "second";
        days.Insert(1, extra);
        // Record an actual casual selection before the coat goes on.
        Dress.ChangeInto(lane, mira, "sleep", "sleep");
        Assert.True(Dress.ChangeInto(lane, mira, "everyday", "wake", days[0].Id));
        lane.Clock.Day = Enumerable.Range(2, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) < 8);
        var cold = lane.Clock.Day;
        Assert.True(Dress.Redress(lane, mira));
        Assert.Equal(PlayWardrobe.Cold, mira.Wearing.Outfit);
        Assert.Equal("skinny", mira.Appearance.Get("bottomCut"));
        lane.Clock.Day = Enumerable.Range(2, 100).First(d => Seasons.TemperatureAt(7, d, lane.Clock.Minute) >= 8);
        Assert.True(Dress.Redress(lane, mira, () => roll));
        Assert.Equal("second", mira.Wearing.Outfit);
        // With cold last in the list, this roll would select it on a warm morning without the filter.
        Dress.ChangeInto(lane, mira, "sleep", "sleep");
        Assert.True(Dress.ChangeInto(lane, mira, "everyday", "wake", next: () => roll));
        Assert.Equal(days[0].Id, mira.Wearing.Outfit);
        lane.Clock.Day = cold;
        Assert.True(Dress.Redress(lane, mira));
        Assert.True(Dress.ChangeInto(lane, mira, "everyday", "player", next: () => roll));
        Assert.Equal("second", mira.Wearing.Outfit);
        Assert.True(Dress.DressLocked(lane, mira));
        Assert.False(Dress.Redress(lane, mira));
    }

    [Fact]
    public void NativeDefaultsAndRandomPeopleDrawFromTheWardrobeBeforeAdmission()
    {
        var cat = LookData.CATALOGUE;
        var next = new RngStream(21).Next;
        var palette = PlayWardrobe.Collection.Select(set => set.Main).ToHashSet();
        for (int i = 0; i < 32; i++)
        {
            var look = i % 2 == 0 ? LookDefaults.NewLook("feminine", cat, next) : LookRandom.RandomLook(cat, next);
            var wear = look.Outfits["everyday"][0].Wear;
            var top = wear.TryGetValue("top", out var item) ? item : wear["full"];
            Assert.Contains(top.C!["primary"], palette);
            if (wear.TryGetValue("bottom", out var bottom) && bottom.Id is "bottom.mini" or "bottom.shorts" or "bottom.leggings")
                Assert.DoesNotContain(bottom.C!["primary"], new[] { "#865436", "#c1a37c" });
        }
    }

    [Theory]
    [InlineData(21)]
    [InlineData(42)]
    public void RandomAndInheritedLooksResolveClashesAtAdmission(int seed)
    {
        var lane = Worlds.CreateLane(seed);
        var next = new RngStream(seed).Next;
        var cat = LookData.CATALOGUE;
        for (int i = 0; i < lane.Agents.Count; i++)
        {
            var a = lane.Agents[i];
            var look = a == lane.Agents[^1]
                ? Genetics.ChildOf(lane.Agents[0].Look.Person, lane.Agents[1].Look.Person, cat, next)
                : LookRandom.RandomLook(cat, next);
            PlayWardrobe.Arriving(lane.Agents.Take(i), look, a == lane.Agents[^1] ? 7 : 30, next);
            Assert.Empty(LookValidate.ValidateLook(look, cat).Issues);
            LookApply.SetLook(a, look);
        }
        Assert.Equal(9, lane.Agents.Select(a => a.Appearance.Top).Distinct().Count());
        Assert.All(lane.Agents, a => Assert.Contains(a.Look.Outfits["everyday"], o => o.Id == PlayWardrobe.Cold));
    }

    [Fact]
    public void RepeatedHairAndMatchingGarmentsAreNotJustRecoloured()
    {
        var lane = Worlds.CreateLane(7);
        var next = new RngStream(42).Next;
        var first = lane.Agents[0];
        var twin = JsJson.Clone(first.Look);
        twin.Outfits["everyday"].RemoveAll(o => o.Id == PlayWardrobe.Cold);
        twin.Outfits["everyday"][0].Wear["top"].C!["primary"] = "#234567";
        PlayWardrobe.Arriving([first], twin, 29, next);
        var other = LookProject.WornLook(twin, first.Wearing, LookData.CATALOGUE);
        Assert.NotEqual(first.Appearance.Hair, other.Hair);
        Assert.NotEqual((first.Appearance.TopStyle, first.Appearance.BottomStyle), (other.TopStyle, other.BottomStyle));
        Assert.Empty(LookValidate.ValidateLook(twin, LookData.CATALOGUE).Issues);
    }

    [Fact]
    public void ReplacingClashingJeansWithTrousersKeepsTheChosenCut()
    {
        var mira = Worlds.CreateLane(7).Agents[0];
        var twin = JsJson.Clone(mira.Look);
        var days = twin.Outfits["everyday"];
        days.RemoveAll(o => o.Id == PlayWardrobe.Cold);
        Assert.Equal("bottom.jeans", days[0].Wear["bottom"].Id);
        PlayWardrobe.Arriving([mira], twin, 29, () => 0);
        Assert.Equal("bottom.trousers", days[0].Wear["bottom"].Id);
        Assert.Equal("skinny", days[0].Wear["bottom"].V?.Get("cut"));
        Assert.Equal("skinny", days.Single(o => o.Id == PlayWardrobe.Cold).Wear["bottom"].V?.Get("cut"));
    }

    [Fact]
    public void MissingGarmentsStillGetACompleteOutfitWhenEveryPaletteIsTaken()
    {
        var lane = Worlds.CreateLane(7);
        var next = new RngStream(21).Next;
        var residents = PlayWardrobe.Presets(LookData.CATALOGUE).Select(p =>
        {
            var look = LookRandom.RandomLook(LookData.CATALOGUE, next);
            look.Outfits["everyday"][0] = p.Outfits["everyday"].ToOutfit("day");
            return new Agent { Look = look, AgeYears = 30 };
        }).ToArray();
        var arrival = LookRandom.RandomLook(LookData.CATALOGUE, next);
        arrival.Outfits["everyday"][0].Wear = new();
        PlayWardrobe.Arriving(residents, arrival, 26, next);
        var clothes = arrival.Outfits["everyday"][0].Wear;
        Assert.True(clothes.Get("full") != null || clothes.Get("top") != null && clothes.Get("bottom") != null);
        Assert.Empty(LookValidate.ValidateLook(arrival, LookData.CATALOGUE).Issues);
    }

    [Fact]
    public void RepeatedDrawsStillGiveAFullLaneDistinctColours()
    {
        var lane = Worlds.CreateLane(7);
        while (lane.Agents.Count < Expect.ROOM_PLAYED)
        {
            var next = new RngStream(17).Next;
            var look = LookRandom.RandomLook(LookData.CATALOGUE, next);
            PlayWardrobe.Arriving(lane.Agents, look, 30, next);
            var agent = new Agent { AgeYears = 30 };
            LookApply.SetLook(agent, look);
            Assert.DoesNotContain(lane.Agents, other => other.Appearance.Top == agent.Appearance.Top);
            lane.Agents.Add(agent);
        }
    }

    [Fact]
    public void NativeChoicesSurviveProjectionAndSave()
    {
        var lane = Worlds.CreateLane(7);
        lane.Agents[0].Look.Person.Hair.Id = "hair.coils";
        lane.Agents[1].Look.Person.Hair.Id = "hair.locs";
        foreach (var a in lane.Agents) LookApply.SetLook(a, a.Look);
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane));
        Assert.Equal("coils", loaded.Agents[0].Appearance.Hair);
        Assert.Equal("locs", loaded.Agents[1].Appearance.Hair);
        foreach (var (id, cut) in new[] { ("mira", "skinny"), ("jonah", "straight"), ("hugo", "wide") })
            Assert.Equal(cut, loaded.Agents.Single(a => a.Id == id).Appearance.Get("bottomCut"));
    }

    static double FromSkin(string cloth, string skin)
    {
        static (double, double, double) Lab((double R, double G, double B) c)
        {
            double l = Math.Cbrt(0.4122214708 * c.R + 0.5363325363 * c.G + 0.0514459929 * c.B), m = Math.Cbrt(0.2119034982 * c.R + 0.6806995451 * c.G + 0.1073969566 * c.B), s = Math.Cbrt(0.0883024619 * c.R + 0.2817188376 * c.G + 0.6299787005 * c.B);
            return (0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s, 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s);
        }
        var drawn = LookPalette.SkinTone(skin);
        var (a, b) = (LookColour.HexToOklab(cloth), Lab((drawn.R, drawn.G, drawn.B)));
        return Math.Sqrt(Math.Pow(a.L - b.Item1, 2) + Math.Pow(a.A - b.Item2, 2) + Math.Pow(a.B - b.Item3, 2));
    }

    [Fact]
    public void NobodysNightClothesAreTheColourOfSkin()
    {
        string[] skins = [.. LookData.CATALOGUE.Sets["skin"].Select(s => s.Hex), "#e8c4a4", "#c48862", "#d7a57a"];
        // (What they were before: Mira's, on her own skin.)
        Assert.True(FromSkin("#e8b489", "#e2ab85") < 0.06);
        foreach (var set in PlayWardrobe.Collection)
            foreach (var skin in skins) Assert.True(FromSkin(set.Night, skin) > 0.15, $"{set.Name} on {skin}: {FromSkin(set.Night, skin):0.000}");

        var lane = NewGames.Begin(7, "ash");
        Life.Ensure(lane);
        Expect.Give(lane, "mira", null, 5);
        var nights = PlayWardrobe.Collection.Select(s => s.Night).ToHashSet();
        foreach (var agent in lane.Agents)
            foreach (var outfit in agent.Look.Outfits["sleep"])
            {
                var top = outfit.Wear.Get("top") ?? outfit.Wear["full"];
                Assert.Contains(top.C!["primary"], nights);
                if (top.C!.Get("under") is { } under) Assert.Contains(under, nights);
                if (outfit.Wear.Get("bottom") is { } legs) Assert.Contains(legs.C!["primary"], nights);
            }
    }

    [Fact]
    public void AnOldSaveGetsTheNewNightClothesAndKeepsWhatThePlayerPicked()
    {
        static string Top(World w, int who) => (w.Agents[who].Look.Outfits["sleep"][0].Wear.Get("top") ?? w.Agents[who].Look.Outfits["sleep"][0].Wear["full"]).C!["primary"];
        static void Wear(World w, int who, string colour) => (w.Agents[who].Look.Outfits["sleep"][0].Wear.Get("top") ?? w.Agents[who].Look.Outfits["sleep"][0].Wear["full"]).C!["primary"] = colour;
        var lane = NewGames.Begin(7, "ash");
        Wear(lane, 0, LookColour.Mix("#cd762d", "#fff5df", 0.49));
        Wear(lane, 1, "#e8c9cf");
        var once = SaveFormat.LoadWorld(SaveFormat.SaveWorld(lane));
        Assert.Equal("#5b7fa8", Top(once, 0));
        Assert.Equal("#e8c9cf", Top(once, 1));
        Assert.Equal("#5b7fa8", Top(SaveFormat.LoadWorld(SaveFormat.SaveWorld(once)), 0));
    }
}
