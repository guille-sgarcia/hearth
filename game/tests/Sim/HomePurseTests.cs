using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>What homes cost, and what their marks buy (<see cref="HomePurse"/>).</summary>
public class HomePurseTests
{
    static World Lane()
    {
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        return world;
    }

    static Agent P(World w, string id) => w.Agents.First((a) => a.Id == id);
    static double Marks(World w, string home) => w.Economy.Households.First((h) => h.Id == home).Marks;
    static void Give(World w, string home, double marks) =>
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h.Id == home ? h with { Marks = marks, Envelopes = Core.Economy.Money.Allocate(marks, h.BudgetShares) } : h).ToList() };

    /// <summary>One morning goes by: the clock at six, and one life minute.</summary>
    static void Morning(World w, double day)
    {
        (w.Clock.Day, w.Clock.Minute) = (day, 361);
        HomePurse.Tick(w);
    }

    [Fact]
    public void AMorningTakesFoodUpkeepAndDuesOnceAndTheFirstIsFree()
    {
        var w = Lane();
        Give(w, "maple", 60);
        Morning(w, 1);
        Assert.Equal(60, Marks(w, "maple"));
        // Nia owns Maple House: food for one, and a third of its rent.
        var upkeep = Math.Round(HomeHousing.RentMarks("maple-house") / 3);
        Assert.Equal(new[] { ("food", HomePurse.FOOD), ("upkeep", upkeep) }, HomePurse.CostsOf(w, "maple").Select((c) => (c.Id, c.Marks)));
        Morning(w, 2);
        Assert.Equal(60 - HomePurse.FOOD - upkeep, Marks(w, "maple"));
        w.Clock.Minute = 900;
        HomePurse.Tick(w);
        Assert.Equal(60 - HomePurse.FOOD - upkeep, Marks(w, "maple"));
        // A good day's pay owes the lane a part of what is over.
        w.Clock.Minute = 1000;
        Link.CreditWage(w, P(w, "nia"), 64, "ferry", "deckhand", 100);
        Assert.Equal(Math.Floor((64 - HomePurse.DUES_OVER) / HomePurse.DUES_SHARE), HomePurse.CostsOf(w, "maple").Single((c) => c.Id == "dues").Marks);
        // A rented home has no upkeep: that is what the rent is for.
        Assert.DoesNotContain(HomePurse.CostsOf(w, "ash"), (c) => c.Id == "upkeep");
        Assert.Equal(2 * HomePurse.FOOD, HomePurse.CostsOf(w, "ash").Single((c) => c.Id == "food").Marks);
    }

    [Fact]
    public void AShortPurseGoesWithoutAndNeverOwes()
    {
        var w = Lane();
        Morning(w, 1);
        Give(w, "maple", 2);
        var tidy = Life.TidyOf(w, "maple");
        Morning(w, 2);
        Assert.Equal(0, Marks(w, "maple"));
        Assert.Equal(0, w.Economy.Households.First((h) => h.Id == "maple").Arrears);
        Assert.Contains(P(w, "nia").Life!.Moodlets, (m) => m.Id == "thin-meals" && m.Value < 0);
        Assert.True(Life.TidyOf(w, "maple") < tidy);
        // The next day starts even: nothing was carried over.
        Give(w, "maple", 50);
        var due = HomePurse.CostsOf(w, "maple").Sum((c) => c.Marks);
        Morning(w, 3);
        Assert.Equal(50 - due, Marks(w, "maple"));
    }

    [Fact]
    public void ABetterPieceIsPaidForKeptAndDearerTheSecondTime()
    {
        var w = Lane();
        var nia = P(w, "nia");
        Give(w, "maple", 60);
        Assert.False(HomePurse.Better(w, nia, "maple-bed").Ok);
        Assert.Equal(60, Marks(w, "maple"));
        Give(w, "maple", 500);
        var bed = w.Objects.First((o) => o.Id == "maple-bed");
        var good = HomePurse.BetterOf(w, nia, bed)!;
        Assert.True(HomePurse.Better(w, nia, "maple-bed").Ok);
        Assert.Equal(500 - good.Marks, Marks(w, "maple"));
        var fine = HomePurse.BetterOf(w, nia, bed)!;
        Assert.True(fine.Marks > good.Marks * 2);
        Assert.True(HomePurse.Better(w, nia, "maple-bed").Ok);
        Assert.Null(HomePurse.BetterOf(w, nia, bed));
        Assert.False(HomePurse.Better(w, nia, "maple-bed").Ok);
        // It wants looking after, and it is hers, not a neighbour's to buy for.
        Assert.Equal(2, HomePurse.CostsOf(w, "maple").Single((c) => c.Id == "better").Marks);
        Assert.Null(HomePurse.BetterOf(w, P(w, "soren"), bed));
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        Assert.Equal(2, HomePurse.Grade(loaded, "maple-bed"));
        Assert.Equal(w.Life!.Purse!.Day, loaded.Life!.Purse!.Day);
    }

    static double Used(World w, string who, string obj, string verb, string clip, int grade, Func<Agent, double> read)
    {
        var agent = P(w, who);
        (w.Life!.Purse ??= new HomeBook()).Better.Clear();
        if (grade > 0) w.Life.Purse.Better[obj] = grade;
        var before = read(agent);
        Needs.ApplyUseNeeds(agent, verb, clip, 5);
        HomePurse.Boost(w, agent, obj, verb, clip, 5);
        return read(agent) - before;
    }

    [Fact]
    public void EachBetterPieceDoesWhatItSays()
    {
        var w = Lane();
        var nia = P(w, "nia");
        _ = Needs.MotiveLevelsOf(nia);
        void Low() => (nia.Needs.Energy, nia.Motives!.Fun, nia.Motives.Hygiene) = (20, 20, 20);
        double Rise(string obj, string verb, string clip, int grade, Func<Agent, double> read) { Low(); return Used(w, "nia", obj, verb, clip, grade, read); }
        foreach (var (obj, verb, clip, read) in new (string, string, string, Func<Agent, double>)[]
        {
            ("maple-bed", "sleep", "sleep", (a) => a.Needs.Energy), ("maple-television", "sit", "watch", (a) => a.Motives!.Fun), ("maple-sink", "work", "rinse", (a) => a.Motives!.Hygiene),
        })
        {
            var (plain, good, fine) = (Rise(obj, verb, clip, 0, read), Rise(obj, verb, clip, 1, read), Rise(obj, verb, clip, 2, read));
            Assert.True(good > plain * 1.2 && fine > good * 1.15, $"{obj}: {plain} {good} {fine}");
        }
        // The kitchen: better meals at the same hour from the same hands, and less mess.
        var stove = w.Objects.First((o) => o.Id == "maple-cupboard");
        w.Life!.Purse!.Better.Clear();
        var meal = LiveOffers.Quality(w, nia, "cook-meal", stove);
        double Mess()
        {
            w.Life.Tidy["maple"] = 70;
            Life.OnUseFinished(w, nia, "work", "cook", stove);
            return 70 - w.Life.Tidy["maple"];
        }
        var mess = Mess();
        w.Life.Purse.Better[stove.Id] = 2;
        Assert.True(LiveOffers.Quality(w, nia, "cook-meal", stove) > meal);
        Assert.True(Mess() < mess * 0.5);
        // The desk: a page teaches more.
        var ren = P(w, "ren");
        var desk = w.Objects.First((o) => o.Id == "birch-desk");
        double Page()
        {
            ren.Skills = new List<Skill>();
            LiveOffers.OnFinished(w, ren, "work", "work", desk, LiveOffers.For(w, ren, desk).First((o) => o.Id == "write").Label);
            return Skills.Points(ren, "writing");
        }
        var page = Page();
        w.Life.Purse.Better[desk.Id] = 1;
        w.Clock.Day++; // Compare two fresh sessions with different desks.
        Assert.Equal(page * 1.25, Page(), 3);
    }

    [Fact]
    public void TreatsAreOnceADayAndDoWhatTheyCost()
    {
        var w = Lane();
        var nia = P(w, "nia");
        Give(w, "maple", 100);
        _ = Needs.MotiveLevelsOf(nia);
        nia.Motives!.Fun = 20;
        Assert.True(HomePurse.Buy(w, nia, "treat", "").Ok);
        Assert.Equal(50, nia.Motives.Fun);
        Assert.Equal(100 - HomePurse.TREAT, Marks(w, "maple"));
        Assert.False(HomePurse.Buy(w, nia, "treat", "").Ok);
        Assert.Equal(100 - HomePurse.TREAT, Marks(w, "maple"));
        (nia.X, nia.Z, nia.Needs.Hunger) = (10, -16, 20);
        nia.Action = null;
        var marks = HomePurse.SupperMarks(w, nia);
        Assert.True(HomePurse.Buy(w, nia, "supper", "").Ok);
        Assert.Equal(75, nia.Needs.Hunger);
        Assert.Equal(100 - HomePurse.TREAT - marks, Marks(w, "maple"));
        w.Clock.Day += 1;
        Assert.True(HomePurse.Buy(w, nia, "treat", "").Ok);
    }

    [Fact]
    public void APresentCostsAndWarms()
    {
        var w = Lane();
        var mira = P(w, "mira");
        var jonah = P(w, "jonah");
        Give(w, "ash", 40);
        SocialModel.Nudge(w, "mira", "jonah", ("friendship", 30));
        var offers = new List<SocialOffer>();
        Life.MoreOffers(w, mira, jonah, offers, "stand");
        Assert.Contains(offers, (o) => o.Id == "present");
        var before = SocialModel.Feelings(w, "jonah", "mira").Closeness;
        Life.OnAccepted(w, mira, jonah, "present");
        Assert.Equal(40 - HomePurse.PRESENT, Marks(w, "ash"));
        Assert.True(SocialModel.Feelings(w, "jonah", "mira").Closeness > before);
        // Out of reach of an empty purse, and not something residents ruin themselves on.
        Give(w, "ash", 5);
        offers.Clear();
        Life.MoreOffers(w, mira, jonah, offers, "stand");
        Assert.DoesNotContain(offers, (o) => o.Id == "present");
        Give(w, "ash", 400);
        offers.Clear();
        Life.MoreOffers(w, jonah, mira, offers, "stand");
        Assert.DoesNotContain(offers, (o) => o.Id == "present");
    }

    [Fact]
    public void AHouseIsWorthSavingForAndIsNotLostToOnePress()
    {
        var w = Lane();
        var price = HomeHousing.PriceOf(w, "ash-house");
        Assert.Equal(HomeHousing.RentMarks("ash-house") * HomePurse.PRICE_DAYS, price);
        Give(w, "ash", price - 1);
        Assert.False(HomeHousing.SetTenure(w, "ash", "own").Ok);
        Give(w, "ash", price);
        Assert.True(HomeHousing.SetTenure(w, "ash", "own").Ok);
        Assert.Equal(0, Marks(w, "ash"));
        Assert.True(HomeHousing.SetTenure(w, "ash", "rent").Ok);
        Assert.Equal(Math.Floor(price * 0.75), Marks(w, "ash"));
        Assert.True(HomeHousing.SetTenure(w, "ash", "rent").Ok);
        Assert.Equal(Math.Floor(price * 0.75), Marks(w, "ash"));
    }

    [Fact]
    public void AnOlderSaveKeepsItsPricesAndMayBuy()
    {
        var w = Lane();
        w.Town!.Costs = null;
        w.Life!.Purse = null;
        var old = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w));
        Assert.DoesNotContain("\"costs\"", SaveFormat.SaveWorld(old));
        Assert.Empty(HomePurse.CostsOf(old, "maple"));
        Assert.Equal(HomeHousing.PurchaseMarks("ash-house"), HomeHousing.PriceOf(old, "ash-house"));
        Give(old, "maple", 300);
        Morning(old, 2);
        Morning(old, 3);
        Assert.Equal(300, Marks(old, "maple"));
        Assert.True(HomePurse.Better(old, P(old, "nia"), "maple-bed").Ok);
        // The parity world has none of it.
        var parity = Worlds.CreateWorld(7);
        Assert.False(HomePurse.Costs(parity));
    }

    [Fact]
    public void ABrokenBookIsRepaired()
    {
        var w = Lane();
        w.Life!.Purse = new HomeBook { Day = 3 };
        w.Life.Purse.Better["maple-bed"] = 7;
        w.Life.Purse.Better["maple-sink"] = 1;
        w.Life.Purse.Had["nowhere:treat"] = 2;
        w.Life.Purse.Had["maple:treat"] = 2;
        var loaded = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w)).Life!.Purse!;
        Assert.Equal(new[] { "maple-sink" }, loaded.Better.Keys);
        Assert.Equal(new[] { "maple:treat" }, loaded.Had.Keys);
    }

    [Fact]
    public void ResidentsSpendTooAndNobodyGoesUnder()
    {
        var w = Worlds.CreateLane(3);
        Life.Ensure(w);
        foreach (var agent in w.Agents) agent.Role = "resident";
        SimLoop.Simulate(w, 40 * 24 * 10);
        foreach (var home in w.Economy.Households)
        {
            Assert.Equal(0, home.Arrears);
            if (w.Households.Any((h) => h.Id == home.Id && h.MemberIds.Count > 0)) Assert.True(home.Marks > 0, $"{home.Id} has {home.Marks}");
        }
        Assert.NotEmpty(w.Life!.Purse!.Better);
    }

    [Fact]
    public void TwoOfAKindAreToldApart()
    {
        var w = Lane();
        Furnish.Ensure(w);
        Give(w, "ash", 500);
        var me = P(w, "mira");
        // A second sink, called no more than "Sink" like the first, put in where the kitchen counter stands.
        var (sink, kitchen) = (w.Objects.First((o) => o.Id == "ash-sink"), w.Objects.First((o) => o.Id == "ash-counter"));
        w.Objects.Add(new SimObject { Id = "raised-sink", Kind = sink.Kind, Fixture = sink.Fixture, ChunkId = sink.ChunkId, Label = sink.Label, X = kitchen.X, Z = kitchen.Z, UseX = kitchen.UseX, UseZ = kitchen.UseZ });
        var labels = HomePurse.Offers(w, me).Select((buy) => buy.Label).ToList();
        Assert.True(labels.Contains("A good sink (bathroom)") && labels.Contains("A good sink (kitchen)"), string.Join(" | ", labels));
        Assert.True(labels.Distinct().Count() == labels.Count, string.Join(" | ", labels));
    }

    [Fact]
    public void TwoAlikeInOneRoomAreCounted()
    {
        var w = Lane();
        Furnish.Ensure(w);
        Give(w, "ash", 500);
        var sink = w.Objects.First((o) => o.Id == "ash-sink");
        w.Objects.Add(new SimObject { Id = "raised-sink", Kind = sink.Kind, Fixture = sink.Fixture, ChunkId = sink.ChunkId, Label = sink.Label, X = sink.X, Z = sink.Z, UseX = sink.UseX, UseZ = sink.UseZ });
        var labels = HomePurse.Offers(w, P(w, "mira")).Select((buy) => buy.Label).ToList();
        Assert.True(labels.Contains("A good sink (bathroom, 1)") && labels.Contains("A good sink (bathroom, 2)"), string.Join(" | ", labels));
    }
}
