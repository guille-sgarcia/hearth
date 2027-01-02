using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Creator;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;
using Action = Hearth.Core.Sim.Action;
using World = Hearth.Core.Sim.World;

namespace Hearth.Core.Tests.Sim;

/// <summary>What the third look, at d8ba9490, left to mend: one test or more to each of its points.</summary>
[Collection("Walk field")]
public class AfterTheThirdLookTests : IDisposable
{
    readonly ITestOutputHelper _out;
    public AfterTheThirdLookTests(ITestOutputHelper output) => _out = output;
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static Agent P(World w, string id) => w.Agents.Single((a) => a.Id == id);
    static Agent Me(World w) => w.Agents.Single((a) => a.Role == "player");
    static StoryState S(World w) => Director.StateOf(w);
    static void Quiet(World w) => (S(w).NextAt, S(w).NextOwn) = (1e9, 1e9);
    static void Run(World w, double minutes, double step = 0.1, System.Action? each = null) { var end = Life.Now(w) + minutes; while (Life.Now(w) < end) { SimLoop.Simulate(w, step); each?.Invoke(); } }

    static World Home(out Agent mira, out Agent jonah)
    {
        var w = Worlds.CreateLane(5);
        Life.Ensure(w);
        Quiet(w);
        foreach (var a in w.Agents) (a.Action, a.Channels, a.Queue, a.Role) = (null, null, new(), a.Id == "mira" ? "player" : "resident");
        (mira, jonah) = (P(w, "mira"), P(w, "jonah"));
        foreach (var a in w.Agents) (a.Needs.Hunger, a.Needs.Energy) = (88, 88);
        w.Clock.Minute = 12 * 60;
        w.Life!.Minute = Math.Floor(Life.Now(w));
        return w;
    }

    // ---- from the pictures of the join

    [Fact]
    public void AChildAddedToAHouseholdIsSomebodysChildUntilThePlayerSaysOtherwise()
    {
        // (As the page does it: somebody of 28, made younger a step at a time.)
        var plan = HouseholdPlan.Fresh(5).Add(6);
        Assert.Null(plan.TieOf(0, 1));
        foreach (var by in new[] { 10, 10, 1, 1, 1, 1 }) plan = plan.Edit(1, (p) => p with { Years = p.Years - by });
        Assert.Equal((4, "parent", "child"), (plan.People[1].Years, plan.TieOf(0, 1), plan.TieOf(1, 0)));
        Assert.Equal("parent", HouseholdPlan.Fresh(5).Add(6, 4).TieOf(0, 1));
        // Of both of a pair, and another grown one shares the house.
        var two = HouseholdPlan.Fresh(5).Add(6, 31).Relate(0, 1, "partners").Add(7, 40).Add(8, 2);
        Assert.Equal(("parent", "parent", null, null), (two.TieOf(0, 3), two.TieOf(1, 3), two.TieOf(2, 3), two.TieOf(0, 2)));
        // The first who is old enough, not the first.
        Assert.Equal((null, "parent"), HouseholdPlan.Fresh(5).Edit(0, (p) => p with { Years = 20 }).Add(6, 45).Add(7, 9) is var late ? (late.TieOf(0, 2), late.TieOf(1, 2)) : default);
        // What the player has said holds, whatever is changed after.
        var loose = plan.Relate(0, 1, null).Edit(1, (p) => p with { Years = 6 }).Add(9, 50);
        Assert.Equal((null, null), (loose.TieOf(0, 1), loose.TieOf(2, 1)));
        Assert.Equal("siblings", plan.Edit(0, (p) => p with { Years = 24 }).Relate(0, 1, "siblings").Edit(1, (p) => p with { Years = 5 }).TieOf(0, 1));
    }

    [Fact]
    public void AQuestionAtWorkNamesWhoeverIsAsked()
    {
        var w = Parents();
        foreach (var who in w.Agents.Where((a) => a.HouseholdId == Me(w).HouseholdId && Careers.JobOf(w, a.Id) != null))
            foreach (var id in new[] { "late", "slip", "order", "credit", "tired" })
            {
                who.Life!.Work ??= new WorkBook();
                (who.Life.Work.At, who.Life.Work.Ask) = (Careers.JobOf(w, who.Id)!.CareerId, id);
                var ask = WorkMoments.Of(w, who)!;
                Assert.Contains(Life.First(who), ask.Text);
                Assert.DoesNotContain("{", ask.Text);
            }
    }

    // ---- 1: what happens in a house while the player plays another is not the player's doing

    /// <summary>
    /// Both cards seen, then twenty hours at another house with the only parent left out on the Green and told to do nothing by themselves: they go home and look after the
    /// little one, and nobody is fetched when the player comes back.
    /// </summary>
    [Fact]
    public void APlayerAwayAtAnotherHouseDoesNotHaveTheirLittleOneFetched()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(2).Add(2, 1).Relate(0, 1, "parent") }, 0.37);
        Quiet(w);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var (me, home) = (Me(w), Me(w).HouseholdId);
        Autonomy.Set(w, me, "off");
        Life.SetEmployment(w, me.Id, (had, _) => (null, had != null));
        var small = w.Life!.Family!.Infants.Single((i) => i.HouseholdId == home);
        void Step(double step = 0.3) { SimLoop.Simulate(w, step); S(w).Open.RemoveAll((ask) => ask.Kind is not ("left_alone" or "last_word")); small.Years = Math.Min(small.Years, 2); }
        var end = Life.Now(w) + 8 * 1440;
        while (!(Director.Waiting(w) is { Kind: "last_word" }) && Life.Now(w) < end)
        {
            (me.X, me.Z, me.Story, me.Action, me.Channels, me.Needs.Hunger, me.Needs.Energy) = (25.2, 8.6, 0, null, null, 80, 80);
            Step();
        }
        Step();
        var row = w.Life.Family.Neglect![home];
        Assert.Equal((2, 2, true), (row.Stage, row.Shown, row.Due != null));
        (me.X, me.Z, me.Story, me.Action, me.Channels) = (25.2, 8.6, 0, null, null);
        Consent.Control(w, w.Agents.First((a) => a.HouseholdId != home && Grown.Is(a)));
        var (left, alone, cared) = (Life.Now(w), 0.0, small.CaredAt);
        var seen = 0;
        while (Life.Now(w) < left + 1200)
        {
            var was = Life.Now(w);
            Step(0.2);
            if (!Commute.AtHome(me)) alone += Life.Now(w) - was;
            if (small.CaredAt != cared) { cared = small.CaredAt; if (small.Carer == me.Id) seen++; }
        }
        _out.WriteLine($"away from home {alone:0} of 1200 min, seen to by their own parent {seen} times; level still {Autonomy.LevelOf(me)}, hunger {me.Needs.Hunger:0}");
        Assert.True(alone < 90, $"the little one was alone for {alone:0} min");
        Assert.True(seen > 2, $"seen to {seen} times");
        Assert.Equal("off", Autonomy.LevelOf(me));
        Assert.NotEqual(true, row.Again);
        Consent.Control(w, me);
        for (var until = Life.Now(w) + 3 * 1440; Life.Now(w) < until;)
        {
            var door = Commute.HomeDoor(me);
            (me.X, me.Z, me.Story, me.Action, me.Channels, me.Needs.Hunger, me.Needs.Energy, small.Fed, small.Comfort, small.Clean) = (door.X, door.Z, 0, null, null, 80, 80, 90, 90, 90);
            Step();
            Assert.Null(small.StaysWith);
        }
    }

    // ---- 2: up at three from a good bed, they lay down again for four hours, and the shift began at four

    /// <summary>Whenever somebody with work ahead lies down, in whatever bed, they are up for it; and a night is still a night.</summary>
    [Fact]
    public void NobodyLiesDownForLongerThanUntilTheyMustBeUpForWork()
    {
        var w = Parents();
        var baker = w.Agents.First((a) => Careers.JobOf(w, a.Id)?.CareerId == "bakery" && a.HouseholdId == Me(w).HouseholdId);
        baker.Role = "resident";
        var bed = w.Objects.First((o) => o.Kind == "bed" && o.ChunkId == baker.HomeChunkId);
        var job = Commute.Schedule(w, baker)!;
        var day = w.Clock.Day + 1;
        while (!Town.WorkDay(job.Site.CareerId, day)) day++;
        var wake = Rhythm.WakeMinute(w, baker, day);
        foreach (var grade in new[] { 0, 1, 2 })
        {
            (w.Life!.Purse ??= new()).Better[bed.Id] = grade;
            for (var at = -180; at < job.Start; at += 15)
            {
                (w.Clock.Day, w.Clock.Minute) = at < 0 ? (day - 1, 1440 + at) : (day, at);
                baker.Life!.OffDay = null;
                (baker.Channels, baker.Needs.Energy) = (null, 40);
                baker.Action = new Action { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Label = "Sleep", Remaining = 600, UntilRested = true, Stage = "hold", StageTime = 0 };
                Channels.EnsureChannels(baker);
                Rhythm.Tick(w, 0.1);
                var up = at + (baker.Channels!.Posture ?? baker.Action)!.Remaining!.Value;
                Assert.True(up <= Math.Max(wake, at + 5) + 0.01, $"bed {grade}, lies down at {at / 60.0:0.00}, up at {up / 60:0.00}; has to be up at {wake / 60:0.00} for {job.Start / 60:0.00}");
                if (at <= 0) Assert.True(up - at >= 120, $"bed {grade}, a night of {up - at:0} min from {at / 60.0:0.00}");
            }
        }
        // (With no work ahead a late night is slept out as before.)
        Life.SetEmployment(w, baker.Id, (had, _) => (null, had != null));
        (w.Clock.Day, w.Clock.Minute) = (day, 180);
        baker.Channels = null;
        baker.Action = new Action { Type = "use", ObjectId = bed.Id, Verb = "sleep", Clip = "sleep", Label = "Sleep", Remaining = 600, UntilRested = true, Stage = "hold", StageTime = 0 };
        Channels.EnsureChannels(baker);
        Rhythm.Tick(w, 0.1);
        Assert.True((baker.Channels!.Posture ?? baker.Action)!.Remaining >= 180);
    }

    // ---- 3: somebody stood in the way of what a housemate had been told, and it was dropped without a word

    /// <summary>The played one is told at once that somebody is in the way. Of a housemate nobody hears: they try again.</summary>
    [Fact]
    public void AHousemateWhoCannotGetToWhatTheyWereToldTriesAgain()
    {
        var w = Home(out var mira, out var jonah);
        var seat = w.Objects.Where((o) => o.ChunkId == mira.HomeChunkId && (o.Story ?? 0) == (mira.Story ?? 0) && ObjectActions.OffersFor(o).Any((x) => x.Id == "sit")).OrderByDescending((o) => Math.Abs(o.UseX - mira.X) + Math.Abs(o.UseZ - mira.Z)).First();
        Assert.True(Actions.QueueUse(w, mira, seat.Id, "sit").Ok);
        var to = mira.Action!.Waypoints![^1];
        Consent.Control(w, jonah);
        // (He stands where it is used from, at something of his own, and does not step aside.)
        void InTheWay() { (jonah.X, jonah.Z, jonah.Story) = (to.X, to.Z, to.Story ?? 0); jonah.Action = new Action { Type = "use", ObjectId = "nothing", Verb = "stand", Clip = "stand", Label = "Stand", Remaining = 400, Stage = "hold", StageTime = 0 }; jonah.Channels = null; Channels.EnsureChannels(jonah); }
        bool Kept() => mira.Life!.Aside?.Any((one) => one.ObjectId == seat.Id) == true || mira.Queue?.Any((one) => one.ObjectId == seat.Id) == true || Channels.RunningActivities(mira).Any((a) => (a.ObjectId ?? a.Next?.ObjectId) == seat.Id);
        var balked = false;
        Run(w, 12, 0.05, () => { InTheWay(); balked |= mira.Life!.Aside?.Any((one) => one.Tries > 0) == true; mira.Needs.Hunger = mira.Needs.Energy = 88; });
        Assert.True(balked, $"nobody was in the way: {mira.Action?.Type} {mira.Action?.Label ?? mira.Action?.Next?.Label}");
        Assert.True(Kept(), "what she was told is gone");
        (jonah.Action, jonah.Channels, jonah.X, jonah.Z) = (null, null, 25.2, 8.6);
        var sat = false;
        Run(w, 180, 0.1, () => { sat |= Channels.RunningActivities(mira).Any((a) => a.Type == "use" && a.ObjectId == seat.Id); mira.Needs.Hunger = mira.Needs.Energy = 88; });
        Assert.True(sat, $"never done: {mira.Action?.Type} {mira.Action?.Label ?? mira.Action?.Next?.Label}, kept {Kept()}");
    }

    // ---- 4: a child took an order up in class as soon as the piece was free, and it was gone from what is kept for after

    [Fact]
    public void WhatAChildWasToldIsKeptUntilAfterSchool()
    {
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = HouseholdPlan.Fresh(5).Add(6, 31).Add(7, 9).Relate(0, 1, "partners").Relate(0, 2, "parent") }, 0.37);
        Quiet(w);
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[2];
        var child = w.Agents.First((a) => a.HouseholdId == Me(w).HouseholdId && !Grown.Is(a));
        while (!(w.Clock.Day == 2 && Upbringing.InClass(w, child) != null)) SimLoop.Simulate(w, 0.3);
        var seat = w.Objects.First((o) => o.ChunkId == child.HomeChunkId && ObjectActions.FixtureOf(o) is "lounge" or "seat");
        // (Nobody is at it: it could be taken up this minute.)
        child.Life!.Aside = new() { new QueuedUse { ObjectId = seat.Id, Verb = "sit", Clip = "sit", Label = "Sit", Hold = 20 } };
        while (w.Clock.Minute < 14 * 60)
        {
            SimLoop.Simulate(w, 0.2);
            Assert.True(child.Life.Aside?.Any((one) => one.ObjectId == seat.Id) == true, $"gone at {w.Clock.Minute / 60:0.0}: {child.Action?.Type} {child.Action?.Label ?? child.Action?.Next?.Label}");
            Assert.True(Upbringing.Out(w, child), $"out of school at {w.Clock.Minute / 60:0.0}");
        }
        var done = false;
        Run(w, 9 * 60, 0.2, () => done |= Channels.RunningActivities(child).Any((a) => a.Type == "use" && a.ObjectId == seat.Id));
        Assert.True(done, "never done after school");
    }

    // ---- 5: the card at the cot told of an arrangement nobody had any more, and of pay that was used up

    static World Parents(bool alone = false)
    {
        var plan = HouseholdPlan.Fresh(5).Edit(0, (p) => p with { Career = "harbor-clerk" });
        plan = alone ? plan.Add(6, 1).Relate(0, 1, "parent") : plan.Add(6, 31).Edit(1, (p) => p with { Career = "bakery" }).Add(7, 1).Relate(0, 1, "partners").Relate(0, 2, "parent");
        var w = NewGames.Begin(new NewGame(NewGames.FRESH, 3) { Own = plan }, 0.37);
        Quiet(w);
        S(w).Open.Clear();
        return w;
    }

    static StoryCard AtTheCot(World w) { S(w).Open.Clear(); Assert.True(Care.Arrange(w, Me(w))); return Director.Waiting(w)!; }

    [Fact]
    public void TheCardAtTheCotTellsWhatIsSoNow()
    {
        string Silence(World w)
        {
            S(w).Open[0].Until = Life.Now(w);
            w.Clock.Minute += 1;
            Director.Tick(w, false);
            return S(w).Past.Last().Line;
        }
        var w = Parents();
        Assert.Contains("take turns", AtTheCot(w).By);
        Assert.Contains("in turn", Silence(w));
        Assert.True(Director.Answer(w, AtTheCot(w).Id, "paid").Ok);
        Assert.Contains("the childminder goes on coming", AtTheCot(w).By);
        Assert.Contains("childminder goes on having", Silence(w));
        Assert.Equal("paid", w.Life!.Family!.Minding![Me(w).HouseholdId].Kind);
        Assert.True(Director.Answer(w, AtTheCot(w).Id, "me").Ok);
        var row = w.Life.Family.Minding[Me(w).HouseholdId];
        foreach (var (had, says) in new[] { (0.0, "Half pay for five days"), (2, "Half pay for three more days"), (4, "one more day"), (5, "used up") })
        {
            row.Days = had;
            var card = AtTheCot(w);
            Assert.Contains($"{Life.First(Me(w))} goes on staying at home", card.By);
            Assert.All(card.Choices.Where((c) => c.Id is "me" or "other"), (c) => Assert.Contains(says, c.Hint));
        }
        // (Nobody takes turns with themselves.)
        var one = Parents(alone: true);
        Assert.Contains($"{Life.First(Me(one))} stays at home", AtTheCot(one).By);
    }

    // ---- 6: hours at work by hand were paid as work, and as a day at home too

    [Fact]
    public void HoursAtWorkAreNotHoursAtHomeAsWell()
    {
        var w = Parents();
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[2];
        var me = Me(w);
        Assert.True(Director.Answer(w, AtTheCot(w).Id, "me").Ok);
        while (w.Clock.Day < 2) SimLoop.Simulate(w, 0.3);
        var job = Commute.Schedule(w, me)!;
        var row = w.Life!.Family!.Minding![me.HouseholdId];
        while (w.Clock.Minute < job.Start + 60) SimLoop.Simulate(w, 0.2);
        Assert.Equal(me.Id, row.Stays);
        Assert.InRange(row.Stayed, 50, 62);
        // Sent in all the same.
        (me.X, me.Z, me.Story) = (job.Site.UseX, job.Site.UseZ, 0);
        Actions.PerformDuty(w, me, new DutyOrder("attend", job.Site.Id, Attendance: "follow"));
        var (worked, home) = (0.0, row.Stayed);
        while (w.Clock.Minute < job.End - 1)
        {
            var was = Life.Now(w);
            SimLoop.Simulate(w, 0.2);
            (me.Needs.Hunger, me.Needs.Energy) = (88, 88);
            if (me.Action?.Type == "shift") worked += Life.Now(w) - was;
        }
        _out.WriteLine($"at home {home:0} and {row.Stayed - home:0} more, at work {worked:0} of {job.End - job.Start:0}");
        Assert.True(worked > 120, $"at work for {worked:0} minutes only");
        Assert.InRange(row.Stayed + worked, 0, job.End - job.Start + 5);
    }

    /// <summary>A first morning that is half over is paid for as far as it goes.</summary>
    [Fact]
    public void AMorningAtHomeIsPaidForToTheNearestMark()
    {
        var w = Parents(alone: true);
        Life.SetEmployment(w, Me(w).Id, (had, _) => (had! with { CareerId = "bakery", WorkplacePlaceId = "bakery" }, true));
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        Assert.True(Director.Answer(w, AtTheCot(w).Id, "me").Ok);
        var said = new List<string>();
        while (w.Clock.Day < 2 || w.Clock.Minute < 30) { SimLoop.Simulate(w, 0.2); said.AddRange(Actions.TakeNotices(w)); }
        Assert.Contains(said, (n) => n.Contains("of part pay for"));
    }

    /// <summary>The same arrangement day after day: each day at home is paid for, five of them, and the childminder is paid for each day they come.</summary>
    [Theory]
    [InlineData("me")]
    [InlineData("paid")]
    public void EachDayOfAnArrangementIsSettledWhenItIsOver(string what)
    {
        var w = Parents();
        w.Clock.TimeScale = Hearth.Core.Sim.Time.PACE_SCALE[3];
        var home = Me(w).HouseholdId;
        Assert.True(Director.Answer(w, AtTheCot(w).Id, what).Ok);
        var row = w.Life!.Family!.Minding![home];
        var (said, fees, purse) = (new List<string>(), 0, 0.0);
        double Marks() => w.Economy!.Households.Single((h) => h.Id == home).Marks;
        while (w.Clock.Day < 8 || w.Clock.Minute < 30)
        {
            (purse, var day, var had) = (Marks(), w.Clock.Day, row.Minded);
            SimLoop.Simulate(w, 0.3);
            said.AddRange(Actions.TakeNotices(w).Where((n) => n.Contains("of part pay for")));
            if (w.Clock.Day != day && had > 0) { fees++; Assert.Equal(day, row.Paid); }
            S(w).Open.Clear();
        }
        _out.WriteLine($"{what}: {string.Join(" | ", said)}; the childminder came on {fees} days; days of half pay {row.Days}");
        if (what == "me") Assert.Equal((5, 5.0), (said.Count, row.Days));
        else Assert.True(fees >= 4, $"{fees} days");
    }

    // ---- 7: what the card's own button does, by way of the command it posts

    /// <summary>The plain stop keeps what the player told a housemate for after: behind the button it would be at it again a few minutes later.</summary>
    [Fact]
    public void TheStopButtonOfACardLeavesNothingToBeTakenUpAgain()
    {
        foreach (var plain in new[] { true, false })
        {
            var w = Home(out var mira, out var jonah);
            var seat = w.Objects.Where((o) => o.ChunkId == mira.HomeChunkId && (o.Story ?? 0) == (mira.Story ?? 0) && ObjectActions.OffersFor(o).Any((x) => x.Id == "sit")).OrderByDescending((o) => Math.Abs(o.UseX - mira.X) + Math.Abs(o.UseZ - mira.Z)).First();
            Assert.True(Actions.QueueUse(w, mira, seat.Id, "sit").Ok);
            Consent.Control(w, jonah);
            Assert.True(Consent.Told(mira));
            if (plain) Actions.StopAction(w, mira);
            else Hearth.Hud.HudSimCommands.Apply(w, new Hearth.Hud.HudCommand.Stop("mira"));
            Assert.Equal(plain, Consent.Told(mira));
            Assert.Equal(plain, mira.Life!.Aside?.Any((one) => one.ObjectId == seat.Id) == true);
        }
    }

    /// <summary>Not for ever: after that it is let go, and said.</summary>
    [Fact]
    public void WhatCannotBeGotToAtAllIsLetGoAndSaid()
    {
        var w = Home(out var mira, out var jonah);
        var seat = w.Objects.First((o) => o.ChunkId == mira.HomeChunkId && ObjectActions.OffersFor(o).Any((x) => x.Id == "sit"));
        Consent.Control(w, jonah);
        mira.Life!.Told = true;
        var one = new QueuedUse { ObjectId = seat.Id, Verb = "sit", Clip = "sit", Label = "Sit", Hold = 20 };
        Actions.TakeNotices(w);
        for (var i = 0; i < 4; i++) { Consent.Later(w, mira, one); Assert.Single(mira.Life.Aside!); Assert.True(one.From > Life.Now(w)); mira.Life.Aside = null; mira.Life.Told = true; }
        Consent.Later(w, mira, one);
        Assert.Null(mira.Life.Aside);
        Assert.Contains(Actions.TakeNotices(w), (n) => n.Contains("Mira could not get to the"));
    }
}
