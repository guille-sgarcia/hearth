using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>Working lives, what is made and sold, and what wears out (core/Sim/Work).</summary>
public class CareersTests
{
    static (World World, Agent Me) Lane(double seed = 1)
    {
        var (world, me) = WorkBalanceTests.SetUp("two", seed);
        return (world, me);
    }

    static void At(World w, double day, double minute) => (w.Clock.Day, w.Clock.Minute) = (day, minute);
    static double Purse(World w, Agent a) => w.Economy.Households.First((h) => h.Id == a.HouseholdId).Marks;
    static void Good(Agent a, string id, double points)
    {
        a.Skills = (a.Skills ?? new()).Where((s) => s.Id != id).Append(new Skill { Id = id, Part = Skills.PART, Tick = points }).ToList();
    }

    /// <summary>A whole day at work, by the pay clock, then closing time.</summary>
    static void Day(World w, Agent a, double day, double energy, double hours = 8)
    {
        var career = Careers.JobOf(w, a.Id)!.CareerId;
        for (var h = 0; h < hours * 4; h++)
        {
            At(w, day, 540 + h * 15);
            a.Needs.Energy = energy;
            a.Needs.Hunger = 70;
            if (a.Life!.Work is { At: not null } book) book.Pace = Careers.EffortNow(w, a, career);
            Careers.Worked(w, a, career, 15);
        }
        At(w, day, 1190);
        a.Action = null;
        Careers.Tick(w, a);
    }

    static World RoundTrip(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));

    [Fact]
    public void GoodDaysRaiseStandingAndBadOnesLowerIt()
    {
        var (w, me) = Lane();
        me.Life!.Work = null;
        me.Life.Standing = 0;
        Good(me, "writing", 45);
        Day(w, me, 10, 95);
        Assert.True(me.Life.Standing > 0, $"{me.Life.Standing}");
        Assert.True(me.Life.Work!.Boss > 0);
        Assert.Single(me.Life.Work.Shifts);
        var was = me.Life.Standing;
        Good(me, "writing", 0);
        me.Life.Work.Way = "easy";
        Day(w, me, 11, 5, 3);
        Assert.True(me.Life.Standing < was);
        Assert.True(me.Life.Work.Shifts[^1].Score < 0.35);
    }

    [Fact]
    public void BadWeeksEndInWarningsAndThenTheDoorAndTheStallTakesThemOn()
    {
        var (w, me) = Lane();
        me.Life!.Standing = 0;
        Good(me, "writing", 0);
        Careers.SetWay(w, me, "easy");
        double most = 0;
        for (var day = 10; day < 30 && Careers.JobOf(w, me.Id) != null; day++)
        {
            Day(w, me, day, 5, 3);
            if (Careers.JobOf(w, me.Id) != null) most = System.Math.Max(most, me.Life.Work!.Warned);
        }
        Assert.Null(Careers.JobOf(w, me.Id));
        Assert.Equal(2, most);
        var stall = Careers.Openings(w, me).First((item) => item.CareerId == "stall-keeper");
        Assert.Equal(1, stall.Chance);
        Assert.True(Careers.Apply(w, me, "stall-keeper").Ok);
        Assert.Equal("stall-keeper", Careers.JobOf(w, me.Id)!.CareerId);
    }

    [Fact]
    public void ARiseIsEarnedPaysMoreAndShows()
    {
        var (w, me) = Lane();
        At(w, 20, 1190);
        Careers.TakeOn(w, me, "clinic");
        var low = Careers.HourPay(w, me);
        Assert.False(Careers.AskRaise(w, me).Ok);
        Good(me, "charisma", 65);
        me.Life!.Standing = 8;
        me.Life.Work!.Boss = 50;
        me.Life.PromotedAt = 0;
        me.Life.Work.Asked = null;
        Assert.All(Careers.NextNeeds(w, me), (need) => Assert.True(need.Done, need.Label));
        Assert.True(Careers.AskRaise(w, me).Ok);
        Assert.Equal(1, Life.JobStep(w, me.Id));
        Assert.True(Careers.HourPay(w, me) > low);
        Assert.Contains(me.Look!.Outfits["everyday"], (outfit) => outfit.Id == WorkWear.POST);
        var back = RoundTrip(w);
        Assert.Equal(1, Life.JobStep(back, me.Id));
        Assert.Contains(back.Agents.First((a) => a.Id == me.Id).Look!.Outfits["everyday"], (outfit) => outfit.Id == WorkWear.POST);
        Good(me, "charisma", 0);
        Careers.TakeOn(w, me, "stall-keeper");
        Assert.DoesNotContain(me.Look.Outfits["everyday"], (outfit) => outfit.Id == WorkWear.POST);
        Assert.Equal(0, Careers.Above(w, me.Id));
    }

    [Fact]
    public void EveryWorkplaceHasThreeRungsEachPayingMore()
    {
        foreach (var site in Workplaces.WORK_SITES)
        {
            Assert.Equal(3, Careers.Rungs(site.CareerId));
            Assert.True(Careers.StepAt(site.CareerId, 0)!.Marks < Careers.StepAt(site.CareerId, 1)!.Marks, site.CareerId);
            Assert.True(Careers.StepAt(site.CareerId, 1)!.Marks < Careers.StepAt(site.CareerId, 2)!.Marks, site.CareerId);
            Assert.All(new[] { Careers.CrewOf(site.CareerId)!.Main, Careers.CrewOf(site.CareerId)!.Second }, (skill) => Assert.True(Skills.Known(skill)));
        }
    }

    [Fact]
    public void ChildrenNeverWork()
    {
        var (w, _) = WorkBalanceTests.SetUp("big", 1);
        foreach (var id in new[] { "maren", "tess" })
        {
            var child = w.Agents.First((a) => a.Id == id);
            Assert.Empty(Careers.Openings(w, child));
            Assert.False(Careers.Apply(w, child, "stall-keeper").Ok);
            Careers.Worked(w, child, "stall-keeper", 60);
            Assert.Null(child.Life!.Work);
        }
    }

    [Fact]
    public void SomethingComesUpAtWorkAndBothAnswersDoSomething()
    {
        var asked = 0;
        for (var day = 10; day < 60; day++)
        {
            var (w, me) = Lane(day);
            Good(me, "writing", 30);
            for (var h = 0; h < 24 && WorkMoments.Of(w, me) == null; h++)
            {
                At(w, day, 540 + h * 15);
                Careers.Worked(w, me, Careers.JobOf(w, me.Id)!.CareerId, 15);
            }
            if (WorkMoments.Of(w, me) is not { } ask) continue;
            asked += 1;
            Assert.Equal(ask, WorkMoments.Of(RoundTrip(w), RoundTrip(w).Agents.First((a) => a.Id == me.Id)));
            var book = me.Life!.Work!;
            var before = (book.Boss, book.Crew, book.Effort, me.Needs.Energy);
            var (ok, line) = WorkMoments.Take(w, me, day % 2 == 0);
            Assert.True(ok);
            Assert.NotEmpty(line);
            Assert.True(before != (book.Boss, book.Crew, book.Effort, me.Needs.Energy) || line == "Nobody noticed", ask.Id);
            Assert.False(WorkMoments.Take(w, me, true).Ok);
        }
        Assert.InRange(asked, 10, 35);
    }

    static SimObject Piece(World w, Agent me, string fixture) => w.Objects.First((o) => o.ChunkId == me.HomeChunkId && ObjectActions.FixtureOf(o) == fixture);

    static void Break(World w, SimObject obj)
    {
        w.Life!.Works ??= new WorksState();
        w.Life.Works.Broken[obj.Id] = 3;
    }

    [Fact]
    public void WhatIsUsedWearsAndBreaksAndIsMendedByHandOrForMarks()
    {
        var (w, me) = Lane();
        var obj = Piece(w, me, "sink");
        for (var n = 0; n < 400 && !Upkeep.Broken(w, obj.Id); n++)
        {
            At(w, 3 + n / 10, 400 + n % 10 * 20);
            LiveOffers.OnFinished(w, me, "work", "rinse", obj, "Wash");
        }
        Assert.True(Upkeep.Broken(w, obj.Id));
        Assert.EndsWith(Upkeep.BROKEN, obj.Label);
        Assert.Contains(LiveOffers.For(w, me, obj), (offer) => offer.Label == Upkeep.MEND);
        Good(me, "handiness", 85);
        LiveOffers.OnFinished(w, me, "work", "craft", obj, Upkeep.MEND);
        Assert.False(Upkeep.Broken(w, obj.Id));
        Assert.DoesNotContain(Upkeep.BROKEN, obj.Label);
        Break(w, obj);
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Marks = 100, Envelopes = Hearth.Core.Economy.Money.Allocate(100, h.BudgetShares) }).ToList() };
        Assert.Contains(HomePurse.Extras(w, me), (buy) => buy.Kind == "mend" && buy.Target == obj.Id);
        Assert.True(HomePurse.Buy(w, me, "mend", obj.Id).Ok);
        Assert.Equal(100 - Upkeep.Price(w, obj), Purse(w, me));
    }

    [Fact]
    public void ANeighbourPaysForARepairAndThinksBetterOfThem()
    {
        var (w, me) = Lane();
        var other = w.Agents.First((a) => a.HouseholdId != me.HouseholdId && w.Objects.Any((o) => o.ChunkId == a.HomeChunkId && Upkeep.Breaks(o)));
        var obj = w.Objects.First((o) => o.ChunkId == other.HomeChunkId && Upkeep.Breaks(o));
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Marks = 100, Envelopes = Hearth.Core.Economy.Money.Allocate(100, h.BudgetShares) }).ToList() };
        Break(w, obj);
        w.Life!.Works!.Day = 2;
        At(w, 3, 400);
        Works.Tick(w);
        var job = Assert.Single(Selling.Asked(w, me));
        Assert.False(Selling.Take(w, me, job.Id).Ok);
        Good(me, "handiness", 85);
        Assert.True(Selling.Take(w, me, job.Id).Ok);
        Assert.Contains(LiveOffers.For(w, me, obj), (offer) => offer.Label == Upkeep.MEND);
        LiveOffers.OnFinished(w, me, "work", "craft", obj, Upkeep.MEND);
        Assert.Equal(100 + job.Marks, Purse(w, me));
        Assert.Empty(Selling.Asked(w, me));
    }

    [Fact]
    public void WhatIsMadeGoesBySkillAndSellsForLessEachTime()
    {
        double Mean(double points)
        {
            var (w, me) = Lane();
            Good(me, "painting", points);
            double sum = 0;
            for (var n = 0; n < 40; n++) { At(w, 3 + n, 600); sum += Crafts.Quality(w, me, "painting"); }
            return sum / 40;
        }
        Assert.True(Mean(80) > Mean(0) + 0.3);
        var (world, maker) = Lane();
        var desk = Piece(world, maker, "desk");
        Good(maker, "painting", 60);
        for (var n = 0; n < 6; n++) { At(world, 5, 600 + n * 40); LiveOffers.OnFinished(world, maker, "work", "work", desk, Crafts.PAINT); }
        var goods = Selling.Goods(world, maker.HouseholdId);
        Assert.Equal(2, goods.Count);
        var price = Selling.Price(world, maker, goods[1]);
        var had = Purse(world, maker);
        Assert.True(Selling.Sell(world, maker, goods[0].Id).Ok);
        Assert.True(Purse(world, maker) > had);
        Assert.True(Selling.Price(world, maker, goods[1]) < price);
        Assert.False(Selling.Sell(world, maker, goods[0].Id).Ok);
    }

    [Fact]
    public void DuesAndRatesTakeMoreOfMoreAndAPoorHomePaysNeither()
    {
        Assert.Equal(0, HomePurse.Dues(24));
        Assert.Equal(16, HomePurse.Dues(72), 6);
        Assert.Equal(40, HomePurse.Dues(120), 6);
        var (w, me) = Lane();
        double Asked(double marks)
        {
            w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h with { Marks = marks, Envelopes = Hearth.Core.Economy.Money.Allocate(marks, h.BudgetShares) }).ToList() };
            return HomePurse.CostsOf(w, me.HouseholdId).FirstOrDefault((cost) => cost.Id == "rates")?.Marks ?? 0;
        }
        Assert.Equal(0, Asked(0));
        Assert.Equal(0, Asked(200));
        Assert.Equal(12, Asked(500));
        Assert.Equal(68, Asked(900));
        Upkeep.SetTable(w, me.HouseholdId, "fine");
        Assert.Contains(HomePurse.CostsOf(w, me.HouseholdId), (cost) => cost.Id == "table" && cost.Marks > 0);
    }

    [Fact]
    public void WorkComesBackFromASaveAndADamagedOneIsMended()
    {
        var (w, me) = Lane();
        for (var n = 0; n < 144 * 3; n++) SimLoop.Simulate(w, 40.0 / 6);
        w.Life!.Works ??= new WorksState();
        w.Life.Works.Table[me.HouseholdId] = "well";
        w.Life.Works.Made.Add(new Made { Id = "made-9", Kind = "painting", Label = "A", By = me.Id, Quality = 0.5, Day = 2 });
        var text = SaveFormat.SaveWorld(w, "x");
        Assert.Null(Soak.Difference(text, SaveFormat.SaveWorld(SaveFormat.LoadWorld(text), "x")));
        w.Life.Works.Table["nowhere"] = "fine";
        w.Life.Works.Made.Add(new Made { Id = "x", Kind = "gold", By = me.Id });
        w.Life.Works.Repairs.Add(new Repair { Id = "r", HomeId = "nowhere", For = "nobody" });
        me.Life!.Work = new WorkBook { At = "nowhere", Above = 90, Boss = 4000, Way = "sideways", Ask = "what" };
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
        Assert.DoesNotContain(back.Life!.Works!.Table, (row) => row.Key == "nowhere");
        Assert.DoesNotContain(back.Life.Works.Made, (made) => made.Kind == "gold");
        Assert.DoesNotContain(back.Life.Works.Repairs, (job) => job.HomeId == "nowhere");
        var book = back.Agents.First((a) => a.Id == me.Id).Life!.Work!;
        Assert.Null(book.At);
        Assert.Null(book.Ask);
        Assert.Null(book.Way);
        Assert.Equal(100, book.Boss);
        Assert.InRange(book.Above, 0, 2);
    }

    [Fact]
    public void ALaneWithoutCostsHasNoneOfIt()
    {
        var w = Worlds.CreateWorld(1);
        Life.Ensure(w);
        var me = w.Agents[0];
        Assert.False(Careers.On(w));
        Assert.Empty(Careers.Openings(w, me));
        Assert.All(w.Objects, (obj) => Assert.DoesNotContain(LiveOffers.For(w, me, obj), (offer) => Crafts.EveryOffer.Any((craft) => craft.Offer.Id == offer.Id)));
    }
}
