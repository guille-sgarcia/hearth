using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Creator;
using Hearth.Core.Economy;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>A second look, at 3ebb2f0b: what docs/story.md promises of orders, of the little ones and of who leaves, where I found it not kept.</summary>
[Collection("Walk field")]
public class ReviewSecondTests : IDisposable
{
    readonly ITestOutputHelper _out;
    public ReviewSecondTests(ITestOutputHelper output) => _out = output;
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static Agent Me(World w) => w.Agents.Single((a) => a.Role == "player");
    static StoryState S(World w) => Director.StateOf(w);
    static void Run(World w, double minutes, double step = 0.1) { var end = Life.Now(w) + minutes; while (Life.Now(w) < end) SimLoop.Simulate(w, step); }

    static World Home(out Agent mira, out Agent jonah, double hour = 12)
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
        foreach (var a in w.Agents) (a.Action, a.Channels, a.Queue, a.Role) = (null, null, new(), a.Id == "mira" ? "player" : "resident");
        (mira, jonah) = (P(w, "mira"), P(w, "jonah"));
        (mira.Needs.Hunger, mira.Needs.Energy) = (85, 85);
        w.Clock.Minute = hour * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        return w;
    }

    static List<string> Order(World w, Agent who, int many)
    {
        var given = new List<string>();
        foreach (var obj in w.Objects.Where((o) => o.ChunkId == who.HomeChunkId && (o.Story ?? 0) == (who.Story ?? 0) && o.Kind is not ("bed" or "fridge" or "cupboard")).OrderByDescending((o) => Math.Abs(o.UseX - who.X) + Math.Abs(o.UseZ - who.Z)))
        {
            if (given.Count == many) break;
            if (ObjectActions.OffersFor(obj).FirstOrDefault((x) => x.Light == null && x.Clip != "cook") is { } offer && Actions.QueueUse(w, who, obj.Id, offer.Id).Ok) given.Add(obj.Id);
        }
        Assert.Equal(many, given.Count);
        return given;
    }

    static List<string> Hers(Agent a) => Channels.ActivitiesOf(a).Select((x) => x.ObjectId ?? x.Next?.ObjectId ?? "").Concat(a.Queue?.Select((q) => q.ObjectId) ?? new List<string>()).Concat(a.Life?.Aside?.Select((q) => q.ObjectId) ?? new List<string>()).Where((id) => id != "").ToList();

    [Fact]
    public void StopOnAHousematesCardStopsThem()
    {
        var w = Home(out var mira, out var jonah);
        var given = Order(w, mira, 2);
        Run(w, 2, 0.05);
        Consent.Control(w, jonah);
        // (What HudCommand.Stop(mira) does.)
        Consent.Stop(w, mira);
        var after = $"queue {mira.Queue?.Count}, kept {mira.Life!.Aside?.Count}";
        Run(w, 6, 0.05);
        Assert.False(Consent.Told(mira) && given.Any(Hers(mira).Contains), $"stopped ({after}), and six minutes later at it again: {string.Join(",", Hers(mira))}");
    }

    [Fact]
    public void AKindWordDoesNotDoubleTheList()
    {
        var w = Home(out var mira, out var jonah);
        var given = Order(w, mira, 2);
        Run(w, 1, 0.05);
        Consent.Control(w, jonah);
        SocialModel.Nudge(w, "jonah", "mira", ("friendship", 60), ("familiarity", 60));
        SocialModel.Nudge(w, "mira", "jonah", ("friendship", 60), ("familiarity", 60));
        (jonah.X, jonah.Z, jonah.Story) = (mira.X + 2.4, mira.Z, mira.Story);
        var said = Actions.OfferSocial(w, jonah, "mira", "kind");
        var most = 0;
        for (var i = 0; i < 200; i++) { SimLoop.Simulate(w, 0.05); most = Math.Max(most, Hers(mira).GroupBy((id) => id).Where((g) => given.Contains(g.Key)).Select((g) => g.Count()).DefaultIfEmpty(0).Max()); }
        Assert.True(most <= 1, $"\"{said}\": one order stands {most} times");
    }

    [Fact]
    public void WarningsThePlayerNeverSawAreNotThePlayers()
    {
        for (var seed = 1; seed < 80; seed++)
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed), 0.5);
            if (w.Life!.Family!.Infants.FirstOrDefault((i) => P(w, w.Households.Single((h) => h.Id == i.HouseholdId).MemberIds[0]).HouseholdId != Me(w).HouseholdId) is not { } small) continue;
            (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
            var helper = w.Agents.First((a) => Grown.Is(a) && a.HouseholdId != small.HouseholdId && a.Role != "player");
            // As Care.Left leaves it at a house nobody plays: no card, and a day set.
            (w.Life.Family.Neglect ??= new())[small.HouseholdId] = new Neglect { Stage = 2, At = Life.Now(w) - 600, Who = helper.Id, Due = Life.Now(w) + 120 };
            Consent.Control(w, w.Agents.First((a) => a.HouseholdId == small.HouseholdId && Grown.Is(a)));
            var end = Life.Now(w) + 240;
            while (Life.Now(w) < end) { (small.Fed, small.Comfort, small.Clean) = (90, 90, 90); SimLoop.Simulate(w, 0.2); }
            Assert.True(small.StaysWith == null || small.Day == true, $"seed {seed}: {small.Name} fetched by {small.StaysWith} two hours after the player came to this house, with nothing neglected and no card shown");
            return;
        }
        Assert.Fail("no little one");
    }

    [Fact]
    public void ALittleOneIsNotFetchedWhenItHasStoppedThoughNobodyAnswered()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(2).Add(2, 1).Relate(0, 1, "parent") }, 0.37);
        (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
        var me = Me(w);
        var small = Family.InfantsAt(w, me.HouseholdId).Single();
        var seen = new List<string>();
        Autonomy.Set(w, me, "off");
        Life.SetEmployment(w, me.Id, (had, _) => (null, had != null));
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var end = Life.Now(w) + 9 * 1440;
        while (Life.Now(w) < end && small.StaysWith == null)
        {
            (me.Needs.Hunger, me.Needs.Energy, me.Action, me.Channels) = (80, 80, null, null);
            if (!seen.Contains("last_word")) (me.X, me.Z, me.Story) = (25.2, 8.6, 0);
            else { var door = Commute.HomeDoor(me); (me.X, me.Z, me.Story) = (door.X, door.Z, 0); (small.Fed, small.Comfort, small.Clean) = (90, 90, 90); }
            SimLoop.Simulate(w, 0.3);
            S(w).Open.RemoveAll((ask) => ask.Kind is not ("left_alone" or "last_word"));
            if (Director.Waiting(w) is { } card && !seen.Contains(card.Kind)) { seen.Add(card.Kind); _out.WriteLine($"{card.Text} {card.By}"); }
        }
        Assert.Contains("last_word", seen);
        Assert.True(small.StaysWith == null, $"fetched by {small.StaysWith} on day {w.Clock.Day}, though somebody was always there since: the card said \"If it goes on\"");
    }

    static World Parents(double seed, out string home)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = Family_() }, 0.37);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        home = Me(w).HouseholdId;
        return w;
    }

    static HouseholdPlan Family_() => HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38).Edit(1, (p) => p with { Career = "harbor-clerk" }).Add(4, 9).Add(5, 1).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent").Relate(0, 3, "parent").Relate(1, 3, "parent");

    static double Alone(World w, string home, double until, System.Action? each = null)
    {
        var (alone, most, since) = (0.0, 0.0, 0.0);
        while (Life.Now(w) < until)
        {
            var was = Life.Now(w);
            SimLoop.Simulate(w, 0.2);
            each?.Invoke();
            if (w.Life!.Family!.Infants.Any((i) => i.HouseholdId == home && i.StaysWith == null) && w.Agents.Where((a) => a.HouseholdId == home && Grown.Is(a)).All((a) => !Commute.AtHome(a))) { alone += Life.Now(w) - was; since += Life.Now(w) - was; most = Math.Max(most, since); }
            else since = 0;
        }
        return most;
    }

    static void Marks(World w, string home, double marks)
    {
        w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h.Id == home ? h with { Marks = marks, Envelopes = Money.Allocate(marks, h.BudgetShares) } : h).ToList() };
        Link.MirrorPurse(w);
    }

    [Fact]
    public void SomebodyIsThereWhenTheChildmindersMarksAreSpentBeforeWork()
    {
        var w = Parents(3, out var home);
        for (var i = 0; i < 60 && Director.Waiting(w)?.Kind != "minding"; i++) SimLoop.Simulate(w, 0.3);
        Assert.True(Director.Answer(w, Director.Waiting(w)!.Id, "paid").Ok);
        Marks(w, home, 5);
        while (w.Clock.Day < 2) SimLoop.Simulate(w, 0.3);
        Marks(w, home, 5);
        while (w.Clock.Minute < 5 * 60) SimLoop.Simulate(w, 0.3);
        Marks(w, home, 1);
        var most = Alone(w, home, 2 * 1440 + 20 * 60);
        Assert.True(most < 75, $"{most:0} minutes alone on end on a day with both at work");
    }

    [Fact]
    public void ALittleOneWhoComesInWorkingHoursIsNotAlone()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38).Edit(1, (p) => p with { Career = "harbor-clerk" }).Relate(0, 1, "partners") }, 0.37);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var home = Me(w).HouseholdId;
        while (!(w.Clock.Day == 2 && w.Clock.Minute > 10.5 * 60)) SimLoop.Simulate(w, 0.3);
        var pair = w.Agents.Where((a) => a.HouseholdId == home).Select((a) => a.Id).ToList();
        Expect.Give(w, pair[0], pair[1], 1, "Dot");
        var most = Alone(w, home, 2 * 1440 + 22 * 60);
        Assert.True(most < 75, $"{most:0} minutes alone on end on the day they came");
    }

    [Fact]
    public void ChangingWhoMindsThemEveryDayIsNoIncome()
    {
        double Purse(bool change)
        {
            var w = Parents(3, out var home);
            Marks(w, home, 100);
            double last = 0;
            while (w.Clock.Day < 6)
            {
                SimLoop.Simulate(w, 0.3);
                if (S(w).Open.RemoveAll((a) => a.Kind != "minding") > 0) { }
                if (Director.Waiting(w) is { Kind: "minding" } card) { Director.Answer(w, card.Id, change && w.Clock.Minute < 720 && w.Clock.Day > 1 ? "paid" : change ? "me" : "paid"); last = Life.Now(w); }
                var ofDay = w.Clock.Minute;
                if (change && Life.Now(w) - last > 300 && (ofDay is > 240 and < 250 || ofDay is > 1200 and < 1210)) Care.Arrange(w, Me(w));
            }
            return w.Economy.Households.Single((h) => h.Id == home).Marks;
        }
        var (steady, turned) = (Purse(false), Purse(true));
        _out.WriteLine($"a childminder all week {steady}, changed twice a day {turned}");
        Assert.True(turned <= steady + 3, $"a childminder all week leaves {steady} marks, changing twice a day {turned}");
    }

    [Fact]
    public void OneWhoWasToldToStayIsNotAskedAboutEveryFewDays()
    {
        var plan = HouseholdPlan.Fresh(2).Edit(0, (p) => p with { Years = 52 }).Add(3, 50).Add(4, 24).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent");
        for (var seed = 1; seed < 20; seed++)
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.37);
            if (!Lodging.EmptyHouses(w).Any()) continue;
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
            var days = new List<double>();
            while (w.Clock.Day < 31)
            {
                SimLoop.Simulate(w, 0.5);
                if (Director.Waiting(w) is not { } card) continue;
                if (card.Kind == "own_place") { days.Add(w.Clock.Day); Director.Answer(w, card.Id, "stay"); }
                else Director.Answer(w, card.Id, card.Choices[^1].Id);
            }
            _out.WriteLine($"seed {seed}: asked on days {string.Join(", ", days)}");
            Assert.True(days.Zip(days.Skip(1)).All((p) => p.Second - p.First >= 20), $"seed {seed}: told to stay each time, asked again on days {string.Join(", ", days)}");
            return;
        }
    }

    [Fact]
    public void AFriendsDeathIsToldToTheHousehold()
    {
        var w = Home(out var mira, out _);
        var old = w.Agents.First((a) => a.HouseholdId != mira.HouseholdId && w.Agents.Count((b) => b.HouseholdId == a.HouseholdId) > 1);
        foreach (var (a, b) in new[] { ("mira", old.Id), (old.Id, "mira") }) SocialModel.Nudge(w, a, b, ("familiarity", 70), ("friendship", 30));
        foreach (var other in w.Agents.Where((a) => a != old && a.HouseholdId != mira.HouseholdId)) { SocialModel.Feelings(w, "mira", other.Id).Familiarity = 5; SocialModel.Feelings(w, "jonah", other.Id).Familiarity = 5; foreach (var (a, b) in new[] { (other.Id, old.Id), (old.Id, other.Id) }) SocialModel.Nudge(w, a, b, ("friendship", 90), ("closeness", 90), ("familiarity", 90)); }
        Actions.TakeNotices(w);
        Passing.Die(w, old);
        var said = Actions.TakeNotices(w);
        Assert.True(said.Any((line) => line.Contains(Life.First(old))), $"{old.Id} has died, whom Mira knows well, and the notices are: {string.Join(" | ", said)}");
    }
}
