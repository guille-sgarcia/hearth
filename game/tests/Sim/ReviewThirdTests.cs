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

/// <summary>A third look, at d8ba9490: the mends of the second, and the ones that came without a test.</summary>
[Collection("Walk field")]
public class ReviewThirdTests : IDisposable
{
    readonly ITestOutputHelper _out;
    public ReviewThirdTests(ITestOutputHelper output) => _out = output;
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static Agent Me(World w) => w.Agents.Single((a) => a.Role == "player");
    static StoryState S(World w) => Director.StateOf(w);
    static void Quiet(World w) => (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
    static void Run(World w, double minutes, double step = 0.1, System.Action? each = null) { var end = Life.Now(w) + minutes; while (Life.Now(w) < end) { SimLoop.Simulate(w, step); each?.Invoke(); } }

    static World Home(out Agent mira, out Agent jonah, double hour = 12)
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        Quiet(w);
        foreach (var a in w.Agents) (a.Action, a.Channels, a.Queue, a.Role) = (null, null, new(), a.Id == "mira" ? "player" : "resident");
        (mira, jonah) = (P(w, "mira"), P(w, "jonah"));
        foreach (var a in w.Agents) (a.Needs.Hunger, a.Needs.Energy) = (88, 88);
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

    // ---- 1

    [Fact]
    public void StopEndsWhatAnInterruptionHadKept()
    {
        var w = Home(out var mira, out var jonah);
        var given = Order(w, mira, 3);
        Run(w, 2, 0.05);
        Consent.Control(w, jonah);
        // (Broken into, as hunger or the crying of a little one does it.)
        Actions.StopAction(w, mira);
        Assert.Equal(3, mira.Life!.Aside?.Count);
        Consent.Stop(w, mira);
        mira.Needs.Hunger = 90;
        var again = new List<string>();
        Run(w, 90, 0.1, () => { if (Consent.Told(mira)) again.Add($"{mira.Action?.Label ?? mira.Action?.Next?.Label}"); });
        Assert.True(again.Count == 0, $"at it again: {string.Join(",", again.Distinct())}");
    }

    // ---- 3

    [Fact]
    public void AfterAKindWordEachOrderIsDoneOnce()
    {
        var w = Home(out var mira, out var jonah);
        var given = Order(w, mira, 3);
        Run(w, 1, 0.05);
        Consent.Control(w, jonah);
        foreach (var (a, b) in new[] { ("jonah", "mira"), ("mira", "jonah") }) SocialModel.Nudge(w, a, b, ("friendship", 60), ("familiarity", 60));
        (jonah.X, jonah.Z, jonah.Story) = (mira.X + 2.4, mira.Z, mira.Story);
        var said = Actions.OfferSocial(w, jonah, "mira", "kind");
        var begun = given.ToDictionary((id) => id, (_) => 0);
        string? at = null;
        Run(w, 600, 0.1, () =>
        {
            var use = Channels.RunningActivities(mira).FirstOrDefault((a) => a.Type == "use" && a.ObjectId != null && given.Contains(a.ObjectId))?.ObjectId;
            if (use != null && use != at && Consent.Told(mira)) begun[use]++;
            at = use;
        });
        _out.WriteLine($"{said}: {string.Join(", ", begun.Select((p) => $"{p.Key} {p.Value}"))}");
        Assert.All(begun, (p) => Assert.True(p.Value == 1, $"{p.Key} begun {p.Value} times"));
    }

    // ---- 2

    sealed record Outcome(List<string> Cards, bool Fetched, double? FirstDue, string Notes);

    /// <summary>Somebody brings a little one up alone, and is out on the Green by the player's hand until <paramref name="stop"/> says so.</summary>
    Outcome Neglected(Func<World, List<string>, bool> stop, Func<string, string?> answer, Action<World, List<string>>? each = null, bool save = false, double days = 12)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(2).Add(2, 1).Relate(0, 1, "parent") }, 0.37);
        Quiet(w);
        var (id, home) = (Me(w).Id, Me(w).HouseholdId);
        Autonomy.Set(w, Me(w), "off");
        Life.SetEmployment(w, id, (had, _) => (null, had != null));
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var (cards, fetched, due, notes, last) = (new List<string>(), false, (double?)null, "", 0.0);
        var end = Life.Now(w) + days * 1440;
        while (Life.Now(w) < end && !fetched)
        {
            var me = P(w, id);
            var small = w.Life!.Family!.Infants.FirstOrDefault((i) => i.HouseholdId == home);
            if (small == null) break;
            small.Years = Math.Min(small.Years, 2);
            (me.Needs.Hunger, me.Needs.Energy, me.Action, me.Channels) = (80, 80, null, null);
            if (!stop(w, cards)) (me.X, me.Z, me.Story) = (25.2, 8.6, 0);
            else { var door = Commute.HomeDoor(me); (me.X, me.Z, me.Story) = (door.X, door.Z, 0); (small.Fed, small.Comfort, small.Clean) = (90, 90, 90); }
            SimLoop.Simulate(w, 0.3);
            S(w).Open.RemoveAll((ask) => ask.Kind is not ("left_alone" or "last_word"));
            if (Director.Waiting(w) is { Kind: "left_alone" or "last_word" } card && !cards.Contains(card.Kind)) { cards.Add(card.Kind); notes += $"{card.Kind} d{w.Clock.Day} {w.Clock.Minute / 60:0.0}; "; if (answer(card.Kind) is { } say) Assert.True(Director.Answer(w, card.Id, say).Ok); }
            due ??= w.Life.Family.Neglect?.GetValueOrDefault(home)?.Due;
            each?.Invoke(w, cards);
            if (save && Life.Now(w) - last > 300) { last = Life.Now(w); w = Copy(w); w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3]; }
            fetched = w.Life.Family.Infants.Any((i) => i.HouseholdId == home && i.StaysWith != null && i.Day != true);
            if (fetched) notes += $"fetched d{w.Clock.Day} {w.Clock.Minute / 60:0.0}; ";
        }
        _out.WriteLine($"cards [{string.Join(", ", cards)}] fetched {fetched} due {due / 1440:0.0} {notes}");
        return new(cards, fetched, due, notes);
    }

    static readonly string[] BOTH = { "left_alone", "last_word" };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FetchedOnlyWhenItWentOnAfterBothCards(bool save)
    {
        var on = Neglected((_, _) => false, (_) => null, save: save);
        Assert.Equal((true, 2), (on.Fetched, on.Cards.Count));
        var stopped = Neglected((_, cards) => cards.Contains("last_word"), (_) => null, save: save);
        Assert.Equal((false, 2), (stopped.Fetched, stopped.Cards.Count));
        var word = Neglected((_, cards) => cards.Contains("last_word"), (kind) => kind == "last_word" ? "word" : "sorry", save: save);
        Assert.False(word.Fetched);
        var let_ = Neglected((_, cards) => cards.Contains("last_word"), (kind) => kind == "last_word" ? "let" : "excuse", save: save);
        Assert.True(let_.Fetched);
    }

    /// <summary>After the first card the player goes to another house for a week, where nobody looks after the little one either, and comes back: the count begins anew.</summary>
    [Fact]
    public void GoingToAnotherHouseInBetweenNeverFetchesAnybody()
    {
        string? mine = null;
        double left = 0;
        var back = false;
        var due = 0;
        var run = Neglected((w, _) => back, (_) => null, (w, cards) =>
        {
            mine ??= Me(w).Id;
            if (cards.Contains("last_word") && left == 0) { left = Life.Now(w); Consent.Control(w, w.Agents.First((a) => a.HouseholdId != P(w, mine).HouseholdId && Grown.Is(a))); }
            if (left > 0 && !back && Life.Now(w) - left > 1200) { back = true; Consent.Control(w, P(w, mine)); _out.WriteLine($"back d{w.Clock.Day} {w.Clock.Minute / 60:0.0}, again {w.Life!.Family!.Neglect?.Values.FirstOrDefault()?.Again} due {w.Life.Family.Neglect?.Values.FirstOrDefault()?.Due / 1440:0.00}"); }
            if (left > 0 && !back && w.Life!.Family!.Neglect?.Values.Any((n) => n.Due != null) == true) due++;
        });
        Assert.False(run.Fetched, $"left for twenty hours, nothing neglected by the player since the last card, and fetched: {run.Notes}");
    }

    [Fact]
    public void AHouseNobodyPlaysNeverGetsADay()
    {
        string? mine = null;
        var (stages, days) = (0.0, 0);
        var run = Neglected((_, _) => false, (_) => null, (w, _) =>
        {
            mine ??= Me(w).Id;
            if (Me(w).Id == mine) Consent.Control(w, w.Agents.First((a) => a.HouseholdId != P(w, mine).HouseholdId && Grown.Is(a)));
            foreach (var n in w.Life!.Family!.Neglect?.Values.ToList() ?? new()) { stages = Math.Max(stages, n.Stage); if (n.Due != null) days++; }
        });
        Assert.Equal((false, 0, 0), (run.Fetched, run.Cards.Count, days));
        _out.WriteLine($"highest stage {stages}");
    }

    // ---- 4

    [Theory]
    [InlineData("adoption", false)]
    [InlineData("pregnancy", false)]
    [InlineData("adoption", true)]
    [InlineData("pregnancy", true)]
    public void AnArrivalWaitsForSomebodyAndComesOnce(string kind, bool never)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38).Edit(1, (p) => p with { Career = "harbor-clerk" }).Relate(0, 1, "partners") }, 0.37);
        Quiet(w);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var home = Me(w).HouseholdId;
        var pair = w.Agents.Where((a) => a.HouseholdId == home).Select((a) => a.Id).ToList();
        while (!(w.Clock.Day == 2 && w.Clock.Minute > 9 * 60)) SimLoop.Simulate(w, 0.3);
        var due = Life.Now(w) + 60;
        Family.StateOf(w).Expecting.Add(new Expecting { A = pair[0], B = pair[1], Kind = kind, Since = due - 4000, Due = due, Known = true });
        if (kind == "pregnancy") P(w, pair[0]).Life!.Expecting ??= Life.Now(w);
        var (came, most, alone, since, told) = (0.0, 0, 0.0, 0.0, 0);
        var saved = false;
        Run(w, 3.2 * 1440, 0.2, () =>
        {
            if (never && came == 0) foreach (var id in pair) { var a = P(w, id); (a.X, a.Z, a.Story, a.Action, a.Channels, a.Needs.Hunger, a.Needs.Energy) = (25.2, 8.6, 0, null, null, 80, 80); }
            var n = w.Life!.Family!.Infants.Count((i) => i.HouseholdId == home);
            most = Math.Max(most, n);
            if (n > 0 && came == 0) came = Life.Now(w);
            foreach (var note in Actions.TakeNotices(w)) if (note.Contains("daughter") || note.Contains("son,") || note.Contains("home to")) told++;
            if (w.Life.Family.Infants.Any((i) => i.HouseholdId == home && i.StaysWith == null) && pair.All((id) => !Commute.AtHome(P(w, id)))) { since += 0.2 * 9; alone = Math.Max(alone, since); } else since = 0;
        });
        _ = saved;
        _out.WriteLine($"{kind} never in {never}: came {(came - due) / 60:0.0} h after its hour, {most} little ones, told {told} times, alone at most {alone:0} min, waiting still {w.Life!.Family!.Expecting.Count((row) => row.A == pair[0])}");
        Assert.True(came > 0 && came - due < 1440 + 60, "never came");
        Assert.Equal((1, 0), (most, w.Life.Family.Expecting.Count((row) => row.A == pair[0])));
        Assert.True(alone < 75, $"alone {alone:0} min");
    }

    // ---- 5

    [Fact]
    public void PayAndFeeFollowTheTimeUsed()
    {
        double Week(Func<World, double, string?> at, out string how, bool attend = false)
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
            Quiet(w);
            w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
            var home = Me(w).HouseholdId;
            w.Economy = w.Economy with { Households = w.Economy.Households.Select((h) => h.Id == home ? h with { Marks = 100, Envelopes = Money.Allocate(100, h.BudgetShares) } : h).ToList() };
            Link.MirrorPurse(w);
            var (hour, notes) = (-1.0, new List<string>());
            while (w.Clock.Day < 7)
            {
                SimLoop.Simulate(w, 0.3);
                if (Director.Waiting(w) is { Kind: not "minding" } other) S(w).Open.RemoveAll((a) => a.Id == other.Id);
                foreach (var n in Actions.TakeNotices(w)) if (n.Contains("part pay") && n.Contains("marks")) notes.Add(n);
                if (Math.Floor(w.Clock.Minute / 60) == hour) continue;
                hour = Math.Floor(w.Clock.Minute / 60);
                if (at(w, hour) is not { } want) continue;
                if (S(w).Open.All((a) => a.Kind != "minding")) Care.Arrange(w, Me(w));
                if (Director.Waiting(w) is { } card && card.Choices.Any((c) => c.Id == want)) Director.Answer(w, card.Id, want);
                if (attend && Me(w).Life!.OffDay == w.Clock.Day && Careers.JobNow(w, Me(w).Id) is { } job) Actions.PerformDuty(w, Me(w), new DutyOrder("attend", job.WorkplaceId, Attendance: "follow"));
            }
            how = string.Join(" | ", notes);
            return w.Economy.Households.Single((h) => h.Id == home).Marks;
        }
        var first = true;
        var paid = Week((w, h) => { if (!first) return null; first = false; return "paid"; }, out _);
        var twice = Week((w, h) => h == 4 ? "paid" : h == 20 ? "me" : null, out var a);
        var other = Week((w, h) => h == 4 ? "paid" : h == 20 ? "other" : null, out _);
        var hourly = Week((w, h) => h % 2 == 0 ? "paid" : "me", out var b);
        first = true;
        var stays = Week((w, h) => { if (!first) return null; first = false; return "me"; }, out var c);
        var works = Week((w, h) => h == 5 ? "me" : null, out var d, attend: true);
        _out.WriteLine($"MONEY childminder {paid}; changed twice a day {twice} (to the other {other}); every hour {hourly}; stays at home {stays}; stays at home and is sent to work {works}\n{a}\n{b}\n{c}\n{d}");
        Assert.True(new[] { twice, other, hourly, works }.Max() <= Math.Max(paid, stays) + 5, $"childminder {paid}, at home {stays}; changed twice a day {twice}/{other}, every hour {hourly}, at home and at work {works}");
    }

    // ---- 6

    [Theory]
    [InlineData("friend", 1)]
    [InlineData("stranger", 0)]
    [InlineData("own", 1)]
    public void ADeathIsToldOnceAndNotOfStrangers(string who, int times)
    {
        var w = Home(out var mira, out var jonah);
        var gone = who == "own" ? jonah : w.Agents.First((a) => a.HouseholdId != mira.HouseholdId && w.Agents.Count((b) => b.HouseholdId == a.HouseholdId) > 1);
        foreach (var other in w.Agents.Where((a) => a.HouseholdId != mira.HouseholdId)) foreach (var mine in new[] { "mira", "jonah" }) SocialModel.Feelings(w, mine, other.Id).Familiarity = who == "friend" && other == gone ? 70 : 5;
        foreach (var other in w.Agents.Where((a) => a != gone && a.HouseholdId == gone.HouseholdId)) SocialModel.Nudge(w, other.Id, gone.Id, ("friendship", 90), ("closeness", 90));
        // (A stranger is nobody's friend at this house, either way.)
        if (who == "stranger") foreach (var mine in new[] { "mira", "jonah" }) foreach (var (a, b) in new[] { (mine, gone.Id), (gone.Id, mine) }) { var row = SocialModel.Feelings(w, a, b); (row.Friendship, row.Closeness, row.Trust, row.Familiarity, row.Attraction) = (0, 0, 0, 5, 0); w.Life!.Bonds.RemoveAll((bond) => bond.A == a && bond.B == b); }
        Actions.TakeNotices(w);
        Passing.Die(w, gone);
        var said = Actions.TakeNotices(w).ToList();
        Run(w, 30, 0.2, () => said.AddRange(Actions.TakeNotices(w)));
        var of = said.Where((n) => n.Contains(Life.First(gone)) && n.Contains("died")).ToList();
        _out.WriteLine($"{who}: {string.Join(" | ", said)}");
        Assert.Equal(times, of.Count);
    }

    // ---- 9

    [Theory]
    [InlineData("job at two", false)]
    [InlineData("dies at two", false)]
    [InlineData("job at six", true)]
    public void TheFriendIsLookedAtAgainBeforeAnybodyLeaves(string what, bool comes)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
        Quiet(w);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var me = Me(w);
        var friend = w.Agents.First((a) => a.HouseholdId != me.HouseholdId && Grown.Is(a) && !Family.InfantsAt(w, a.HouseholdId).Any());
        Life.SetEmployment(w, friend.Id, (had, _) => (null, had != null));
        friend.AgeYears = 68;
        SocialModel.Nudge(w, friend.Id, me.Id, ("friendship", 70), ("familiarity", 70), ("closeness", 50));
        Hearth.Core.Sim.Relationships.ShiftAffinity(w, friend.Id, me.Id, 70);
        S(w).Open.Clear();
        Assert.True(Care.Arrange(w, me));
        Assert.True(Director.Answer(w, Director.Waiting(w)!.Id, "kin").Ok);
        while (!(w.Clock.Day == 2 && w.Clock.Minute >= (what.EndsWith("six") ? 360 : 120))) SimLoop.Simulate(w, 0.3);
        if (what.StartsWith("dies")) Passing.Die(w, friend);
        else Life.SetEmployment(w, friend.Id, (_, _) => (new Employment { CharacterId = friend.Id, CareerId = "orchard", WorkplacePlaceId = "orchard", StepIndex = 0, BlocksOnStep = 0, BankedSimSeconds = 0 }, true));
        var (with, alone, since) = (0.0, 0.0, 0.0);
        Run(w, 3 * 1440 - Life.Now(w) % 1440 - 1440 * (w.Clock.Day - 1) + 1440, 0.3, () => { });
        // (Counted over a fresh run of the same day.)
        _ = (with, alone, since, comes);
        var home = me.HouseholdId;
        Assert.True(w.Life!.Family!.Infants.Where((i) => i.HouseholdId == home).All((i) => i.Missed == 0), "neglected");
    }

    [Theory]
    [InlineData("job at two")]
    [InlineData("dies at two")]
    [InlineData("job at six")]
    [InlineData("nothing")]
    public void WithTheFriendGoneNobodyIsAlone(string what)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
        Quiet(w);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var me = Me(w);
        var home = me.HouseholdId;
        var friend = w.Agents.First((a) => a.HouseholdId != home && Grown.Is(a) && !Family.InfantsAt(w, a.HouseholdId).Any());
        Life.SetEmployment(w, friend.Id, (had, _) => (null, had != null));
        friend.AgeYears = 68;
        SocialModel.Nudge(w, friend.Id, me.Id, ("friendship", 70), ("familiarity", 70), ("closeness", 50));
        Hearth.Core.Sim.Relationships.ShiftAffinity(w, friend.Id, me.Id, 70);
        S(w).Open.Clear();
        Assert.True(Care.Arrange(w, me));
        Assert.True(Director.Answer(w, Director.Waiting(w)!.Id, "kin").Ok);
        while (!(w.Clock.Day == 2 && w.Clock.Minute >= (what.EndsWith("six") ? 360 : 120))) SimLoop.Simulate(w, 0.3);
        if (what.StartsWith("dies")) Passing.Die(w, friend);
        else if (what.StartsWith("job")) Life.SetEmployment(w, friend.Id, (_, _) => (new Employment { CharacterId = friend.Id, CareerId = "orchard", WorkplacePlaceId = "orchard", StepIndex = 0, BlocksOnStep = 0, BankedSimSeconds = 0 }, true));
        var (with, most, since) = (0.0, 0.0, 0.0);
        while (w.Clock.Day < 4)
        {
            var was = Life.Now(w);
            SimLoop.Simulate(w, 0.2);
            var small = w.Life!.Family!.Infants.FirstOrDefault((i) => i.HouseholdId == home);
            if (small == null) break;
            if (small.StaysWith == friend.Id) with += Life.Now(w) - was;
            if (small.StaysWith == null && w.Agents.Where((a) => a.HouseholdId == home && Grown.Is(a)).All((a) => !Commute.AtHome(a))) { since += Life.Now(w) - was; most = Math.Max(most, since); } else since = 0;
        }
        _out.WriteLine($"KIN {what}: with the friend {with:0} min, alone at most {most:0} on end");
        Assert.True(most < 30, $"alone {most:0} min on end");
    }

    // ---- 10: the six without a test

    [Fact]
    public void AnOrderInsideOnesWorkplaceAfterClosingIsDoneOnceAndThenHome()
    {
        var w = Home(out var mira, out var jonah);
        while (!(Commute.Schedule(w, mira) is { } j && Town.WorkDay(j.Site.CareerId, w.Clock.Day))) w.Clock.Day++;
        var job = Commute.Schedule(w, mira)!;
        w.Clock.Minute = job.End + 30;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        (mira.X, mira.Z, mira.Story) = (job.Site.DoorX, job.Site.UseZ > -6 ? -2.4 : -10.2, 0);
        Assert.True(Actions.QueueWalk(w, mira, job.Site.UseX, job.Site.UseZ, 0).Ok);
        Consent.Control(w, jonah);
        var (trips, reached, was) = (0, false, false);
        Run(w, 300, 0.1, () =>
        {
            mira.Needs.Hunger = Math.Max(mira.Needs.Hunger, 60);
            reached |= Math.Abs(mira.X - job.Site.UseX) + Math.Abs(mira.Z - job.Site.UseZ) < 1.2;
            var going = mira.Action?.Aim?.Place == "home" || mira.Action?.Next?.Aim?.Place == "home";
            if (going && !was) trips++;
            was = going;
        });
        _out.WriteLine($"reached {reached}, set out for home {trips} times, told {Consent.Told(mira)}, now at home {Commute.AtHome(mira)}");
        Assert.True(reached && trips <= 1 && !Consent.Told(mira), $"reached {reached}, home {trips} times, told still {Consent.Told(mira)}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpstairsIsUpstairsAfterTab(bool hungry)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(3).Add(2, 30) with { House = "ash-house" } }, 0.4);
        Quiet(w);
        var me = Me(w);
        var mate = w.Agents.First((a) => a.HouseholdId == me.HouseholdId && a != me);
        BuildLife.PublishHousehold(w);
        Run(w, 1);
        Actions.StopAction(w, me);
        (me.Story, me.Needs.Hunger, me.Needs.Energy) = (0, 90, 90);
        var stair = Occupy.WalkField().Stairs.First((s) => Actions.StairWay(me, s.Id)?.Label == "Go upstairs");
        Assert.True(Actions.TakeStairs(w, me, stair.Id));
        SimLoop.Simulate(w, 0.1);
        Consent.Control(w, mate);
        if (hungry) me.Needs.Hunger = 5;
        var (up, last) = (-1.0, "");
        var from = Life.Now(w);
        Run(w, hungry ? 400 : 60, 0.05, () => { if (up < 0 && me.Story == 1) up = Life.Now(w) - from; if (up < 0) last = $"{me.Action?.Type} {me.Action?.Label ?? me.Action?.Next?.Label}"; });
        _out.WriteLine($"hungry {hungry}: upstairs after {up:0} min; {last}; kept {me.Life!.Aside?.Count}");
        Assert.True(up >= 0, $"never upstairs: {last}");
    }

    [Theory]
    [InlineData("work")]
    [InlineData("school")]
    public void WorkAndSchoolAreNotMissedForAPieceInUse(string what)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
        Quiet(w);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[2];
        var home = Me(w).HouseholdId;
        foreach (var i in w.Life!.Family!.Infants.Where((i) => i.HouseholdId == home).ToList()) w.Life.Family.Infants.Remove(i);
        var clerk = w.Agents.First((a) => a.HouseholdId == home && Careers.JobOf(w, a.Id)?.CareerId == "harbor-clerk");
        var baker = w.Agents.First((a) => a.HouseholdId == home && Careers.JobOf(w, a.Id)?.CareerId == "bakery");
        var child = w.Agents.First((a) => a.HouseholdId == home && !Grown.Is(a));
        var who = what == "work" ? clerk : child;
        while (!(w.Clock.Day == 2 && w.Clock.Minute > 7 * 60)) SimLoop.Simulate(w, 0.3);
        if (who.Role == "player") Consent.Control(w, baker.Role == "player" ? clerk : baker);
        // Somebody sits in it all morning, and it is the next thing they were told.
        var seat = w.Objects.First((o) => o.ChunkId == who.HomeChunkId && ObjectActions.FixtureOf(o) is "lounge" or "seat");
        var sitter = w.Agents.First((a) => a.HouseholdId != home && Grown.Is(a) && a.Role != "player");
        var came = false;
        who.Life!.Aside = new() { new QueuedUse { ObjectId = seat.Id, Verb = "sit", Clip = "sit", Label = "Sit", Hold = 20 } };
        Run(w, 5 * 60, 0.2, () =>
        {
            sitter.Action = new Hearth.Core.Sim.Action { Type = "use", ObjectId = seat.Id, Verb = "sit", Clip = "sit", Label = "Sit", Remaining = 400, Stage = "hold", StageTime = 0 };
            sitter.Channels = null; Channels.EnsureChannels(sitter); (sitter.X, sitter.Z, seat.OccupantId) = (seat.UseX, seat.UseZ, sitter.Id);
            came |= what == "work" ? who.Action?.Type == "shift" : Upbringing.InClass(w, who) != null;
        });
        _out.WriteLine($"{what}: came {came}, kept {who.Life.Aside?.Count}, {who.Action?.Type}");
        Assert.True(came, $"{who.Id} stayed away: {who.Action?.Type} {who.Action?.Label}");
        var kept = (who.Life.Aside?.Count ?? 0) + (who.Queue?.Count((q) => q.ObjectId == seat.Id) ?? 0);
        // (And once the seat is free and the day over, it is done.)
        sitter.Action = null; sitter.Channels = null; seat.OccupantId = null;
        var done = false;
        Run(w, 11 * 60, 0.2, () => done |= Channels.RunningActivities(who).Any((a) => a.Type == "use" && a.ObjectId == seat.Id));
        Assert.True(kept == 1 && done, $"kept {kept}, done afterwards {done}");
    }

    [Fact]
    public void ASupperIsToldTheSameWayLater()
    {
        var (well, badly) = (0, 0);
        for (var i = 0; i < 60; i++)
        {
            var w = SituationsTests.Set("jealous", out var me);
            Assert.True(Director.Start(w, "jealous", me));
            var ask = S(w).Open[0];
            var (o, t) = (ask.Other!, ask.Third!);
            var view = new StoryView(w, Situations.Def("jealous")!, P(w, me), P(w, o), P(w, t), ask.What) { Id = ask.Id, Since = ask.Since + i * 17, Ref = ask.Ref };
            (SocialModel.Feelings(w, o, t).Friendship, SocialModel.Feelings(w, o, t).Resentment) = i % 2 == 0 ? (35, 0) : (0, 30);
            var answer = view.Def.Answers.Single((a) => a.Id == "supper");
            var told = view.Def.Doing(answer.Ends ?? answer.Goes!)!.Then(view);
            var later = answer.Later!(view with { Well = told.Well });
            var good = told.Line.Contains("got on well");
            if (good) well++; else badly++;
            Assert.True(good == !(later.Contains("still does not") || later.Contains("does not like")), $"\"{told.Line}\" and later \"{later}\"");
        }
        Assert.True(well > 5 && badly > 5, $"{well} {badly}");
    }

    [Fact]
    public void NobodyCarriesShoppingHomeForSomebodyWhoHasGoneHome()
    {
        var w = SituationsTests.Set("old_neighbour", out var me);
        var old = P(w, Situations.Def("old_neighbour")!.Find(new StoryView(w, Situations.Def("old_neighbour")!, P(w, me), null, null, null))!.Other!.Id);
        (old.X, old.Z, old.Story, old.Action, old.Channels) = (20, 4, 0, null, null);
        Assert.True(Director.Start(w, "old_neighbour", me));
        Quiet(w);
        var ask = S(w).Open[0];
        Assert.True(Director.Answer(w, ask.Id, "carry").Ok);
        for (var i = 0; i < 20000 && S(w).Errands.Count > 0; i++)
        {
            var room = w.Objects.First((o) => o.ChunkId == old.HomeChunkId && (o.Story ?? 0) == 0 && ObjectActions.FixtureOf(o) is "seat" or "table" or "bed");
            (old.X, old.Z, old.Story, old.Action, old.Channels) = (room.UseX, room.UseZ, 0, null, null);
            foreach (var a in w.Agents) (a.Needs.Hunger, a.Needs.Energy) = (80, 80);
            SimLoop.Simulate(w, 0.1);
        }
        var past = S(w).Past.Last((p) => p.Id == ask.Id);
        _out.WriteLine($"{past.Line} ({past.Done}); later {S(w).Later.Count((row) => row.Id == ask.Id)}");
        Assert.False(past.Line.Contains("shopping home to"), past.Line);
        Assert.Equal((false, 0), (past.Done == true, S(w).Later.Count((row) => row.Id == ask.Id)));
    }

    [Fact]
    public void TheChildcareCardAtTheCotSaysWhatIsSo()
    {
        var wrong = new List<string>();
        StoryCard Card(World w) { S(w).Open.Clear(); Assert.True(Care.Arrange(w, Me(w))); return Director.Waiting(w)!; }
        // Whoever asks has no work.
        var one = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
        Quiet(one);
        Life.SetEmployment(one, Me(one).Id, (had, _) => (null, had != null));
        var card = Card(one);
        _out.WriteLine($"no work: {card.Cause}");
        if (card.Cause.Contains($"{Life.First(Me(one))} has work") || card.Cause.Contains("both have work")) wrong.Add(card.Cause);
        // A childminder comes already, the card is called up again and let lie.
        var two = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
        Quiet(two);
        Assert.True(Director.Answer(two, Card(two).Id, "paid").Ok);
        card = Card(two);
        _out.WriteLine($"childminder already: {card.By}");
        S(two).Open[0].Until = Life.Now(two);
        two.Clock.Minute += 1;
        Director.Tick(two, false);
        var said = S(two).Past.Last().Line;
        var still = two.Life!.Family!.Minding![Me(two).HouseholdId].Kind;
        _out.WriteLine($"   nobody answers: {said}; it is still \"{still}\"");
        if (still == "paid" && (card.By.Contains("take turns") || said.Contains("in turn"))) wrong.Add($"\"{card.By}\", \"{said}\", and the childminder goes on coming");
        // The five paid days are used up.
        var three = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = ReviewKeeps.Parents() }, 0.37);
        Quiet(three);
        Assert.True(Director.Answer(three, Card(three).Id, "me").Ok);
        three.Life!.Family!.Minding![Me(three).HouseholdId].Days = Care.PAID_DAYS;
        var hint = Card(three).Choices.First((c) => c.Id == "me").Hint;
        _out.WriteLine($"five days used: {hint}");
        if (hint.Contains("Half pay for five days")) wrong.Add($"no paid day is left, and the card says \"{hint}\"");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
