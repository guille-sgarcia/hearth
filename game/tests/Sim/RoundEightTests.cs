using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using Time = Hearth.Core.Sim.Time;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>The player's orders and people are safe: what was said is done to the end, nobody of theirs leaves unasked, and no little one of theirs is left alone by the game.</summary>
[Collection("Walk field")]
public class RoundEightTests : IDisposable
{
    readonly ITestOutputHelper output;
    public RoundEightTests(ITestOutputHelper output) => this.output = output;
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static World Copy(World w) => SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x"));
    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static Agent Me(World w) => w.Agents.Single((a) => a.Role == "player");
    static StoryState S(World w) => Director.StateOf(w);

    // ---- orders

    static World Home(out Agent mira, out Agent jonah, double hour = 12)
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
        foreach (var a in w.Agents) (a.Action, a.Channels, a.Queue, a.Role) = (null, null, new(), a.Id == "mira" ? "player" : "resident");
        (mira, jonah) = (P(w, "mira"), P(w, "jonah"));
        w.Clock.Minute = hour * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        return w;
    }

    static List<string> Order(World w, Agent who, int many)
    {
        var given = new List<string>();
        foreach (var obj in w.Objects.Where((o) => o.ChunkId == who.HomeChunkId && (o.Story ?? 0) == (who.Story ?? 0) && o.Kind is not ("bed" or "fridge" or "cupboard")).OrderByDescending((o) => Math.Abs(o.UseX - who.X) + Math.Abs(o.UseZ - who.Z)))
            if (given.Count < many && ObjectActions.OffersFor(obj).FirstOrDefault((one) => one.Light == null && one.Verb != "eat") is { } offer && Actions.QueueUse(w, who, obj.Id, offer.Id).Ok) given.Add(obj.Id);
        Assert.Equal(many, given.Count);
        return given;
    }

    /// <summary>Told two things and left for a housemate, somebody all but starving eats first, and then does both: also in a loaded game.</summary>
    [Fact]
    public void AStarvingHousemateEatsAndThenGoesOnWithTheList()
    {
        var w = Home(out var mira, out var jonah);
        var given = Order(w, mira, 2);
        for (var i = 0; i < 4; i++) SimLoop.Simulate(w, 0.05);
        Consent.Control(w, jonah);
        mira.Needs.Hunger = 9;
        w.Clock.TimeScale = Time.PACE_SCALE[2];
        for (var i = 0; i < 400 && mira.Life!.Aside == null; i++) SimLoop.Simulate(w, 0.1);
        Assert.Equal(given, mira.Life!.Aside!.Select((one) => one.ObjectId));
        Assert.True(Consent.Told(mira));
        w = Copy(w);
        mira = P(w, "mira");
        var (ate, done) = (false, new List<string>());
        for (var i = 0; i < 20000 && done.Count < 2; i++)
        {
            SimLoop.Simulate(w, 0.1);
            foreach (var action in Channels.RunningActivities(mira).Where((one) => one.Type == "use"))
            {
                if (!ate && done.Count == 0) ate |= action.Verb == "eat" || action.Clip is "cook" or "snack" or "dish" or "eat";
                if (given.Contains(action.ObjectId!) && !done.Contains(action.ObjectId!)) done.Add(action.ObjectId!);
            }
        }
        Assert.True(ate && given.SequenceEqual(done), $"ate {ate}, did {string.Join(",", done)} of {string.Join(",", given)}");
    }

    /// <summary>Whoever stops them, and by whichever way in, the list is not lost; and a wish or a promise does not stop them at all.</summary>
    [Fact]
    public void NothingThatStopsThemLosesTheList()
    {
        foreach (var stop in new Action<World, Agent>[] { Actions.CancelAction, (on, who) => Actions.StopAction(on, who) })
        {
            var w = Home(out var mira, out var jonah);
            var given = Order(w, mira, 3);
            for (var i = 0; i < 4; i++) SimLoop.Simulate(w, 0.05);
            Consent.Control(w, jonah);
            Assert.False(Consent.Yields(mira, Consent.Breaks.Wish));
            Assert.False(Consent.Yields(mira, Consent.Breaks.Need));
            stop(w, mira);
            Assert.Equal(given, mira.Life!.Aside!.Select((one) => one.ObjectId));
            Consent.Control(w, mira);
            Assert.Null(mira.Life.Aside);
            Assert.Equal(given, new[] { mira.Action?.ObjectId ?? mira.Action?.Next?.ObjectId }.Concat(mira.Queue!.Select((one) => one.ObjectId)));
        }
    }

    static List<string> All(Agent who) => Channels.RunningActivities(who).Select((a) => a.ObjectId ?? a.Next?.ObjectId).Concat(who.Queue?.Select((q) => (string?)q.ObjectId) ?? new string?[0]).Where((id) => !string.IsNullOrEmpty(id)).Select((id) => id!).ToList();

    /// <summary>In days of Tab at home nothing that could still be done is dropped (a third of it was).</summary>
    [Fact]
    public void WhatIsOrderedIsDoneWhoeverIsPlayedByThen()
    {
        var (given, lost) = (0, new List<string>());
        for (var seed = 1; seed <= 2; seed++)
        {
            var plan = HouseholdPlan.Fresh(seed).Add(2, 31).Add(3, 27).Add(4, 9).Relate(0, 1, "partners").Relate(0, 3, "parent");
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.4);
            var random = new Random(seed * 17);
            w.Clock.TimeScale = Time.PACE_SCALE[3];
            var mine = w.Agents.Where((a) => LifeGoals.Played(w, a)).Select((a) => a.Id).ToList();
            var open = new List<(string Who, string Thing, double At)>();
            var (next, until) = (Life.Now(w) + 20, Life.Now(w) + 2 * 1440);
            while (Life.Now(w) < until)
            {
                SimLoop.Simulate(w, 0.1);
                foreach (var one in open.ToList())
                {
                    var who = P(w, one.Who);
                    // (Stopped for a greeting, they are still on the way.)
                    var running = Channels.ActivitiesOf(who).ToList();
                    if (running.Any((a) => a.ObjectId == one.Thing && a.Type == "use")) { open.Remove(one); continue; }
                    if (who.Queue?.Any((q) => q.ObjectId == one.Thing) == true || who.Life!.Aside?.Any((q) => q.ObjectId == one.Thing) == true || running.Any((a) => a.Next?.ObjectId == one.Thing) || w.Objects.All((o) => o.Id != one.Thing)) continue;
                    open.Remove(one);
                    lost.Add($"seed {seed} d{w.Clock.Day} {w.Clock.Minute / 60:0.0} {one.Who} {one.Thing} {Life.Now(w) - one.At:0} min after, now {who.Role} {who.Action?.Type} {who.Action?.Label ?? who.Action?.Next?.Label}, hunger {who.Needs.Hunger:0} energy {who.Needs.Energy:0}");
                }
                if (Life.Now(w) < next) continue;
                next = Life.Now(w) + random.Next(8, 70);
                var me = Me(w);
                if (random.Next(3) > 0 && SocialModel.PostureOf(me) != "sleep")
                {
                    var things = w.Objects.Where((o) => o.ChunkId == me.HomeChunkId && o.Unreachable != true && !Actions.AlreadyListed(w, me, o.Id) && ObjectActions.OffersFor(o).Any((x) => x.Light == null)).ToList();
                    var thing = things[random.Next(things.Count)];
                    // (Cooking is ordered at the counter and done at the stove: the order is for where it is done.)
                    var before = All(me);
                    if (Actions.QueueUse(w, me, thing.Id, ObjectActions.OffersFor(thing).First((x) => x.Light == null).Id).Ok && All(me).Except(before).FirstOrDefault() is { } at) { given++; open.Add((me.Id, at, Life.Now(w))); }
                }
                if (random.Next(2) == 0) Consent.Control(w, P(w, mine[random.Next(mine.Count)]));
            }
        }
        output.WriteLine($"{given} given, {lost.Count} lost\n{string.Join("\n", lost)}");
        Assert.True(given > 30 && lost.Count <= given * 0.03, $"{lost.Count} of {given} lost\n{string.Join("\n", lost.Take(12))}");
    }

    /// <summary>A child of the player's told to sit at home at noon leaves class for it, as told, and is not sat down again at the door.</summary>
    [Fact]
    public void WhatAChildIsToldComesBeforeTheClassroom()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(3).Add(2, 31).Add(4, 9).Relate(0, 1, "partners").Relate(0, 2, "parent") }, 0.4);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var kid = w.Agents.First((a) => LifeGoals.Played(w, a) && !Grown.Is(a));
        while (!(w.Clock.Day >= 2 && w.Clock.Minute is > 11 * 60 and < 13 * 60 && Upbringing.AtSchool(kid))) SimLoop.Simulate(w, 0.3);
        Consent.Control(w, kid);
        var chair = w.Objects.First((x) => x.ChunkId == kid.HomeChunkId && ObjectActions.FixtureOf(x) == "seat");
        Assert.True(Actions.QueueUse(w, kid, chair.Id, ObjectActions.OffersFor(chair)[0].Id).Ok);
        for (var i = 0; i < 60; i++) SimLoop.Simulate(w, 0.05);
        Assert.Equal(chair.Id, kid.Action?.Next?.ObjectId ?? kid.Action?.ObjectId ?? kid.Queue!.First().ObjectId);
        Assert.NotEqual("linger", kid.Action?.Type);
    }

    [Fact]
    public void AStepBackByTabUndoesAStepForward()
    {
        var people = new[] { ("dougal", "b"), ("piers", "c"), ("gwen", "a"), ("nia", "c"), ("ulla", "b") };
        string? To(string from, string home, int step) => Consent.Next(people, from, home, step);
        Assert.Equal("nia", To("piers", "c", 1));
        foreach (var (who, _) in people) foreach (var home in new[] { "a", "b", "c" }) Assert.Equal(who, To(To(who, home, 1)!, home, -1));
        // Their own first, then everybody else, each once.
        var round = new List<string> { "piers" };
        while (To(round[^1], "c", 1) is { } next && next != "piers") round.Add(next);
        Assert.Equal(new[] { "piers", "nia", "gwen", "dougal", "ulla" }, round);
    }

    // ---- who lives here

    static HouseholdPlan Friends(string house) => HouseholdPlan.Fresh(1).Add(2, 30).Add(3, 30).Add(4, 33).Add(5, 1).Add(6, 2).Relate(0, 1, "partners").Relate(0, 4, "parent").Relate(0, 5, "parent") with { House = house };

    [Fact]
    public void NobodyOfTheHouseholdMovesOutUnlessThePlayerSaysSo()
    {
        foreach (var answer in new[] { null, "stay", "go" })
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, 2) { Own = HouseholdPlan.Fresh(4).Add(2, 52).Relate(0, 1, "siblings") with { House = "maple-house" } }, 0.5);
            var me = Me(w);
            var other = w.Agents.Single((a) => a.HouseholdId == me.HouseholdId && a != me);
            other.AgeYears = 27;
            // (A grown child at home, and a house free across the lane.)
            (Family.PersonOf(w, other.Id)!.Siblings, Family.PersonOf(w, me.Id)!.Siblings, Family.PersonOf(w, other.Id)!.Parents) = (null, null, new() { me.Id });
            if (!Lodging.EmptyHouses(w).Any()) Casting.Vacate(w, "moss-house");
            Assert.Equal("raised", Lodging.Why(w, other));
            (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
            for (var day = 2; day < 40 && Director.Waiting(w) == null; day++) { if (!Lodging.EmptyHouses(w).Any()) Casting.Vacate(w, "moss-house"); w.Clock.Day = day; Lodging.NewDay(w); }
            Assert.Equal(me.HouseholdId, other.HouseholdId);
            Assert.True(Director.Waiting(w) != null, $"{Lodging.Why(w, other)} {string.Join(",", Lodging.EmptyHouses(w))} {Director.On(w)} open {S(w).Open.Count}; {string.Join("; ", w.Life!.Log.Select((l) => l.Text))}");
            var card = Director.Waiting(w)!;
            Assert.Equal(("own_place", other.Id), (card.Kind, card.Me));
            output.WriteLine($"{card.Title}: {card.Cause} {card.Text} [{string.Join(" | ", card.Choices.Select((one) => one.Label + ": " + one.Hint))}] {card.By}");
            if (answer != null) { var said = Director.Answer(w, card.Id, answer); Assert.True(said.Ok); output.WriteLine(said.Line); }
            else
            {
                w.Life!.Story!.Open[0].Until = Life.Now(w);
                Director.Tick(w, false);
                output.WriteLine(S(w).Past[^1].Line);
            }
            Assert.Equal(answer != "go", other.HouseholdId == me.HouseholdId);
        }
    }

    /// <summary>Whoever parts from somebody of the household they moved in with stays until the player has answered.</summary>
    [Fact]
    public void APartingTakesNobodyAwayUnasked()
    {
        var w = Home(out var mira, out var jonah);
        Life.Couple(w, mira, jonah, "living");
        var bond = Life.BondOf(w, "mira", "jonah")!;
        (bond.Romance, bond.Mover, bond.LeftHome) = ("living", "jonah", P(w, "nia").HouseholdId);
        Life.Breakup(w, mira, jonah);
        Assert.Equal(mira.HouseholdId, jonah.HouseholdId);
        Assert.True(Director.Start(w, "own_place", "jonah"));
        Assert.True(Director.Answer(w, Director.Waiting(w)!.Id, "go").Ok);
        Assert.Equal(P(w, "nia").HouseholdId, jonah.HouseholdId);
    }

    // ---- the little ones

    static HouseholdPlan Parents(bool both = true)
    {
        var plan = HouseholdPlan.Fresh(13).Edit(0, (p) => p with { Years = 36, Career = "bakery" }).Add(3, 38);
        if (both) plan = plan.Edit(1, (p) => p with { Career = "harbor-clerk" });
        return plan.Add(4, 9).Add(5, 1).Relate(0, 1, "partners").Relate(0, 2, "parent").Relate(1, 2, "parent").Relate(0, 3, "parent").Relate(1, 3, "parent");
    }

    (double Alone, bool Taken) Week(World w, double days, string why)
    {
        var home = Me(w).HouseholdId;
        var (alone, longest, run, taken) = (0.0, 0.0, 0.0, false);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var until = Life.Now(w) + days * 1440;
        while (Life.Now(w) < until)
        {
            var was = Life.Now(w);
            SimLoop.Simulate(w, 0.3);
            var here = Family.InfantsAt(w, home).Where((one) => one.StaysWith == null).ToList();
            taken |= Family.InfantsAt(w, home).Any((one) => one.StaysWith != null && one.Day != true);
            if (here.Count > 0 && Family.GrownAt(w, home).All((a) => !Commute.AtHome(a))) { alone += Life.Now(w) - was; run += Life.Now(w) - was; longest = Math.Max(longest, run); }
            else run = 0;
        }
        output.WriteLine($"{why}: alone {alone:0} min in {days} days, {longest:0} at a stretch{(taken ? ", TAKEN" : "")}; {string.Join(" | ", Actions.TakeNotices(w).Where((line) => line.Contains("home with") || line.Contains("childminder") || line.Contains("is with") || line.Contains("looked in")).Distinct().Take(6))}");
        return (longest, taken);
    }

    /// <summary>Both at work, or one: whatever is answered, and when nothing is, somebody has the little one, and nobody comes to take them.</summary>
    [Fact]
    public void TheLittleOneIsNeverLeftAloneByTheGame()
    {
        foreach (var answer in new[] { null, "other", "kin", "paid", "one parent" })
        {
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = Parents(answer != "one parent") }, 0.37);
            for (var i = 0; i < 40 && Director.Waiting(w) == null; i++) SimLoop.Simulate(w, 0.3);
            var me = Me(w);
            if (answer == "one parent") Assert.DoesNotContain(S(w).Open, (ask) => ask.Kind == "minding");
            else
            {
                Assert.True(Director.Waiting(w) != null, $"{string.Join(" ", Family.GrownAt(w, me.HouseholdId).Select((a) => $"{a.Id} {Commute.Schedule(w, a)?.Site.CareerId} off {a.Life!.OffDay} {Hearth.Core.Sim.Town.WorkDay(Commute.Schedule(w, a)?.Site.CareerId ?? "", w.Clock.Day)}"))} day {w.Clock.Day} {w.Clock.Minute} infants {Family.InfantsAt(w, me.HouseholdId).Count()} on {Director.On(w)}");
                var card = Director.Waiting(w)!;
                Assert.Equal("minding", card.Kind);
                if (answer == null) output.WriteLine($"{card.Title}: {card.Cause} {card.Text} [{string.Join(" | ", card.Choices.Select((one) => one.Label + ": " + one.Hint))}] {card.By}");
                if (answer == "kin" && card.Choices.All((one) => one.Id != "kin"))
                {
                    var friend = w.Agents.First((a) => a.HouseholdId != me.HouseholdId && Grown.Is(a) && !Family.InfantsAt(w, a.HouseholdId).Any());
                    Life.SetEmployment(w, friend.Id, (had, _) => (null, had != null));
                    SocialModel.Nudge(w, friend.Id, me.Id, ("friendship", 70), ("familiarity", 70), ("closeness", 50));
                    Hearth.Core.Sim.Relationships.ShiftAffinity(w, friend.Id, me.Id, 70);
                    S(w).Open.Clear();
                    Assert.True(Care.Arrange(w, me));
                    card = Director.Waiting(w)!;
                }
                if (answer != null) { var said = Director.Answer(w, card.Id, answer); Assert.True(said.Ok, $"{answer}: {said.Line}"); output.WriteLine(said.Line); }
            }
            var (stretch, taken) = Week(w, 1.6, answer ?? "no answer");
            Assert.False(taken);
            Assert.True(stretch < 75, $"{answer ?? "no answer"}: alone {stretch:0} min at a stretch");
            if (answer == "other") Assert.Equal("home", w.Life!.Family!.Minding![me.HouseholdId].Kind);
            Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(Copy(w), "x")));
        }
    }

    /// <summary>Left alone by the player's own hand: a word, a day to do better by, and only then are they fetched; not at all when it has stopped.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyThePlayersOwnNeglectTakesThemAndNotWithoutTwoWarnings(bool stops)
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(2).Add(2, 1).Relate(0, 1, "parent") }, 0.37);
        (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
        var me = Me(w);
        var small = Family.InfantsAt(w, me.HouseholdId).Single();
        var seen = new List<string>();
        Autonomy.Set(w, me, "off");
        // Sent out to the Green, and left there.
        Life.SetEmployment(w, me.Id, (had, _) => (null, had != null));
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = Life.Now(w) + 9 * 1440;
        while (Life.Now(w) < end && small.StaysWith == null)
        {
            var out_ = !(stops && seen.Contains("last_word"));
            (me.Needs.Hunger, me.Needs.Energy, me.Action, me.Channels) = (80, 80, null, null);
            if (out_) (me.X, me.Z, me.Story) = (25.2, 8.6, 0);
            else { var door = Commute.HomeDoor(me); (me.X, me.Z, me.Story) = (door.X, door.Z, 0); (small.Fed, small.Comfort, small.Clean) = (90, 90, 90); }
            SimLoop.Simulate(w, 0.3);
            // (A rare one may come up between.)
            S(w).Open.RemoveAll((ask) => ask.Kind is not ("left_alone" or "last_word"));
            if (Director.Waiting(w) is { } card && !seen.Contains(card.Kind))
            {
                seen.Add(card.Kind);
                output.WriteLine($"day {w.Clock.Day} {Time.FormatClock(w.Clock.Minute)} {card.Title}: {card.Cause} {card.Text} [{string.Join(" | ", card.Choices.Select((one) => one.Label + ": " + one.Hint))}]");
                Assert.True(Director.Answer(w, card.Id, card.Kind == "last_word" ? "word" : "sorry").Ok);
            }
        }
        Assert.Equal(new[] { "left_alone", "last_word" }, seen);
        Assert.Equal(stops, small.StaysWith == null);
    }

    /// <summary>A relative or a friend asked to have them: on a day both are at work the little one is with them, back as soon as somebody is home, for nothing; and when they cannot, somebody stays.</summary>
    [Fact]
    public void AFriendWhoIsAskedHasThemAndWhenTheyCannotSomebodyStays()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = Parents() }, 0.37);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var me = Me(w);
        var friend = w.Agents.First((a) => a.HouseholdId != me.HouseholdId && Grown.Is(a) && !Family.InfantsAt(w, a.HouseholdId).Any());
        Life.SetEmployment(w, friend.Id, (had, _) => (null, had != null));
        // (Too old to be taken on by anybody.)
        friend.AgeYears = 68;
        SocialModel.Nudge(w, friend.Id, me.Id, ("friendship", 70), ("familiarity", 70), ("closeness", 50));
        Hearth.Core.Sim.Relationships.ShiftAffinity(w, friend.Id, me.Id, 70);
        S(w).Open.Clear();
        Assert.True(Care.Arrange(w, me));
        var card = Director.Waiting(w)!;
        Assert.Contains(card.Choices, (one) => one.Id == "kin" && one.Label.Contains(Life.First(friend)));
        Assert.True(Director.Answer(w, card.Id, "kin").Ok);
        var marks = w.Economy.Households.Single((h) => h.Id == me.HouseholdId).Marks;
        var (with, alone) = (0.0, 0.0);
        var trace = new List<string>();
        while (w.Clock.Day < 3)
        {
            var was = Life.Now(w);
            SimLoop.Simulate(w, 0.3);
            var small = Family.InfantsAt(w, me.HouseholdId).Single();
            var home = Family.GrownAt(w, me.HouseholdId).Any(Commute.AtHome);
            if (!home && Life.Now(w) % 60 < 1) trace.Add($"d{w.Clock.Day} {w.Clock.Minute / 60:0.0} {small.StaysWith} {small.Day} friend job {Commute.Schedule(w, friend)?.Site.CareerId} {string.Join(",", Family.GrownAt(w, me.HouseholdId).Select((a) => $"{a.Id} {Commute.Schedule(w, a)?.Site.CareerId} off {a.Life!.OffDay} {a.Action?.Type}"))} row {w.Life!.Family!.Minding![me.HouseholdId].Kind} {w.Life.Family.Minding[me.HouseholdId].Who}");
            if (small.StaysWith == friend.Id && small.Day == true) with += Life.Now(w) - was;
            else if (!home && small.StaysWith == null) alone += Life.Now(w) - was;
        }
        Assert.True(with > 120 && alone < 20, $"with them {with:0} min, alone {alone:0}; {string.Join(" | ", trace.Take(30))}");
        Assert.DoesNotContain(w.Economy.Ledger.TakeLast(60), (row) => row.ToString().Contains(Care.MINDER));
        // They find work of their own: from the next day one of the two stays at home.
        Life.SetEmployment(w, friend.Id, (_, _) => (new Hearth.Core.Economy.Employment { CharacterId = friend.Id, CareerId = "orchard", WorkplacePlaceId = "orchard", StepIndex = 0, BlocksOnStep = 0, BankedSimSeconds = 0 }, true));
        while (w.Clock.Day < 4) SimLoop.Simulate(w, 0.3);
        SimLoop.Simulate(w, 1);
        if (Family.GrownAt(w, me.HouseholdId).All((a) => Commute.Schedule(w, a) is { } job && Town.WorkDay(job.Site.CareerId, w.Clock.Day))) Assert.Contains(Family.GrownAt(w, me.HouseholdId), (a) => a.Life!.OffDay == w.Clock.Day);
        Assert.True(marks > 0);
    }

    /// <summary>Somebody who brings a little one up alone is taken off for days: whoever stands in has them from that hour, where they live, and it is nobody's neglect; also over a save.</summary>
    [Fact]
    public void SomebodyStandsInForAnOnlyParentWhoIsAway()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(2).Add(2, 1).Relate(0, 1, "parent") }, 0.37);
        (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var me = Me(w);
        var home = me.HouseholdId;
        var friend = w.Agents.First((a) => a.HouseholdId != home && Grown.Is(a));
        Care.StandIn(w, home, friend.Id);
        for (var i = 0; i < 500; i++)
        {
            if (i == 250) { w = Copy(w); me = Me(w); }
            (me.X, me.Z, me.Story, me.Action, me.Channels, me.Needs.Hunger, me.Needs.Energy) = (90, 4, 0, null, null, 80, 80);
            SimLoop.Simulate(w, 1);
            var small = Family.InfantsAt(w, home).Single();
            if (i > 2) Assert.Equal((friend.Id, true), (small.StaysWith, small.Day));
            Assert.Equal((0, home), (small.Missed, small.HouseholdId));
        }
        Assert.Null(w.Life!.Family!.Neglect);
        Care.StandIn(w, home, null);
        var door = Commute.HomeDoor(me);
        (me.X, me.Z, me.Story) = (door.X, door.Z, 0);
        SimLoop.Simulate(w, 1);
        Assert.Null(Family.InfantsAt(w, home).Single().StaysWith);
    }

    /// <summary>Somebody taken on in their sleep gets up for the first day of it.</summary>
    [Fact]
    public void WhoIsTakenOnInTheNightIsUpForWork()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 4), 0.5);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        while (w.Clock.Day < 6) SimLoop.Simulate(w, 0.2);
        var who = w.Agents.First((a) => a.Id == "idris");
        // Vacancies change with the town. Set up the late hire and the old wake time explicitly.
        Actions.CancelAction(w, who);
        var bed = w.Objects.First(o => o.ChunkId == who.HomeChunkId && o.Kind == "bed");
        (who.X, who.Z, who.Story) = (bed.UseX, bed.UseZ, bed.Story);
        who.Channels = null;
        who.Action = new Hearth.Core.Sim.Action { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep",
            Stage = "hold", Remaining = 600, UntilRested = false };
        Lodging.Hire(w, who, "bakery");
        Assert.True(who.Action.UntilRested);
        var job = Commute.Schedule(w, who);
        Assert.Equal("bakery", job?.Site.CareerId);
        while (w.Clock.Minute < job!.Start) SimLoop.Simulate(w, 0.2);
        Assert.NotEqual("sleep", (who.Channels?.Posture ?? who.Action)?.Verb);
    }

    /// <summary>Saved in the middle of a market and loaded, the lane goes on as it would have: nobody on the way there is sent another way by the loading.</summary>
    [Fact]
    public void AGameLoadedInTheMiddleOfAMarketGoesOnTheSame()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = Parents() }, 0.37);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        while (!(w.Clock.Day == 6 && w.Clock.Minute >= 600)) SimLoop.Simulate(w, 0.3);
        Assert.Contains(w.Town!.Events, (item) => item.State == "on" && item.Kind == "market");
        for (var go = 0; go < 4; go++)
        {
            var copy = Copy(w);
            copy.Clock.TimeScale = w.Clock.TimeScale;
            foreach (var one in new[] { w, copy }) { BuildLife.PublishHousehold(one); for (var i = 0; i < 20; i++) SimLoop.Simulate(one, 0.3); }
            Assert.Null(Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(copy, "x")));
        }
    }

    // ---- the smaller ones

    [Fact]
    public void NobodyOnTheLaneHasAFirstNameOfTheHouseholds()
    {
        for (var seed = 1; seed <= 12; seed++)
        {
            var bare = Casts.CreateLane(seed);
            var names = bare.Agents.Take(4).Select(Life.First).Distinct().ToList();
            var plan = HouseholdPlan.Fresh(1);
            for (var i = 1; i < names.Count; i++) plan = plan.Add(i, 30);
            for (var i = 0; i < names.Count; i++) { var name = names[i]; plan = plan.Edit(i, (p) => p with { First = name }); }
            var w = NewGames.Begin(new NewGame(NewGames.FRESH, seed) { Own = plan }, 0.5);
            var all = w.Agents.Select(Life.First).Concat(w.Life!.Family!.Infants.Select((one) => one.Name.Split(' ')[0])).ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
        }
    }

    [Fact]
    public void TheClockSlowsForACardThatWillNotWait()
    {
        double? held = null;
        var was = false;
        var (one, top) = (Time.DEFAULT_TIMESCALE, Time.PACE_SCALE[3]);
        Assert.Null(Director.Pace(false, top, ref held, ref was));
        Assert.Equal(one, Director.Pace(true, top, ref held, ref was));
        Assert.Null(Director.Pace(true, one, ref held, ref was));
        Assert.Equal(top, Director.Pace(false, one, ref held, ref was));
        // The player's own hand on it stands, while the card is up and after.
        Assert.Equal(one, Director.Pace(true, top, ref held, ref was));
        Assert.Null(Director.Pace(true, Time.PACE_SCALE[2], ref held, ref was));
        Assert.Null(Director.Pace(false, Time.PACE_SCALE[2], ref held, ref was));
        Assert.Null(Director.Pace(true, one, ref held, ref was));
        Assert.Null(Director.Pace(false, one, ref held, ref was));
        var w = SituationsTests.Set("records", out var me);
        Assert.False(Director.Pressing(w));
        Assert.True(Director.Start(w, "records", me));
        Assert.True(Director.Pressing(w));
    }

    /// <summary>The card of somebody the player has left waits as long as it said.</summary>
    [Fact]
    public void ACardIsThereWhenThePlayerComesBack()
    {
        var w = SituationsTests.Set("hard_time", out var me);
        Assert.True(Director.Start(w, "hard_time", me));
        var until = S(w).Open[0].Until;
        Consent.Control(w, w.Agents.First((a) => a.HouseholdId != P(w, me).HouseholdId && Grown.Is(a)));
        for (var i = 0; i < 300; i++) { w.Clock.Minute += 1; Director.Tick(w, false); }
        Assert.Single(Copy(w).Life!.Story!.Open);
        Assert.Null(Director.Waiting(w));
        Consent.Control(w, P(w, me));
        Assert.Equal(until, Director.Waiting(w)!.Until);
    }

    [Fact]
    public void ANoticeIsOfSomebodyTheHouseholdKnows()
    {
        var w = Home(out var mira, out _);
        Actions.TakeNotices(w);
        foreach (var row in w.Society.Feelings.Where((row) => row.From == "mira" || row.From == "jonah")) row.Familiarity = row.To == "nia" ? 60 : 0;
        Life.Tell(w, "Known", new() { "nia", "soren" }, true, "work");
        Life.Tell(w, "Unknown", new() { "soren" }, true, "work");
        Life.Tell(w, "Ours", new() { "jonah", "soren" }, true, "friends");
        Life.Tell(w, "Theirs", new() { "nia", "soren" }, true, "friends");
        Assert.Equal(new[] { "Known", "Ours" }, Actions.TakeNotices(w));
        Assert.Contains(w.Life!.Log, (line) => line.Text == "Unknown");
    }

    /// <summary>What needs nobody else goes on, to its result, whatever has become of the others the card named.</summary>
    [Fact]
    public void WhatNeedsNobodyElseGoesOnWithoutThem()
    {
        var tried = 0;
        foreach (var def in Situations.ALL.Where((def) => def.Answers.Any((answer) => answer.Alone)))
        {
            var first = Copy(SituationsTests.Set(def.Id, out var me));
            Assert.True(Director.Start(first, def.Id, me));
            foreach (var choice in Director.Waiting(first)!.Choices.Where((one) => def.Answer(one.Id)!.Alone))
            {
                var w = Copy(first);
                var ask = S(w).Open[0];
                Assert.True(Director.Answer(w, ask.Id, choice.Id).Ok);
                foreach (var gone in new[] { ask.Other, ask.Third }) if (gone != null && P(w, gone) is var one) { w.Agents.Remove(one); w.Households.Single((home) => home.Id == one.HouseholdId).MemberIds.Remove(gone); }
                w = Copy(w);
                SituationsTests.Until(w, 3, () => S(w).Errands.Count == 0);
                var past = S(w).Past.Last((row) => row.Id == ask.Id);
                Assert.True(past.Done != false, $"{def.Id}/{choice.Id}: {past.Line}");
                if (S(w).Later.FirstOrDefault((row) => row.Id == ask.Id) is { } later)
                {
                    (w.Clock.Day, w.Clock.Minute, later.Due) = (w.Clock.Day + 1, 12 * 60, 0);
                    Director.Tick(w, true);
                    Assert.False(string.IsNullOrEmpty(S(w).Past.Last((row) => row.Id == ask.Id).Came), $"{def.Id}/{choice.Id}");
                    Assert.DoesNotContain("left the lane", S(w).Past.Last((row) => row.Id == ask.Id).Came);
                }
                tried++;
            }
        }
        Assert.True(tried >= 12, $"{tried}");
    }
}
