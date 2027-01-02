using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Act = Hearth.Core.Sim.Action;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class DailyTests
{
    // (Leave time both for the chat and for the trip, even when a walk no longer fits.)
    [Theory, InlineData(811), InlineData(806), InlineData(821), InlineData(802), InlineData(805)]
    public void MiraFinishesJonahsChatBeforeLeavingForWork(int seed)
    {
        BuildLife.ResetPublished();
        Hearth.Core.Building.Occupy.SetWalkField(null);
        var w = Worlds.CreateLane(seed);
        var jonah = w.Agents.Single(a => a.Id == "jonah");
        var mira = w.Agents.Single(a => a.Id == "mira");
        HomeHousing.SwitchHousehold(w, jonah.HouseholdId);
        if (jonah.Role != "player")
        {
            w.Agents.Single(a => a.Role == "player").Role = "resident";
            jonah.Role = "player";
            Actions.CancelAction(w, jonah);
            jonah.Queue = null;
        }
        BuildLife.PublishHousehold(w);
        void Step() => SimLoop.Simulate(w, .05);
        for (var i = 0; i < 40; i++) Step();
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        while (w.Clock.Day < 2 || w.Clock.Minute < 410) Step();
        var job = Commute.Today(w, mira)!;
        foreach (var a in new[] { mira, jonah })
        {
            Actions.CancelAction(w, a);
            a.Needs.Hunger = a.Needs.Energy = a.Needs.Social = a.Needs.Purpose = 85;
            var motives = a.Motives ??= Needs.StartingMotives(a.Needs);
            motives.Fun = motives.Hygiene = 85;
            a.SocialCooldown = 0;
        }
        Autonomy.Set(w, jonah, "off");
        var seat = w.Objects.First(o => o.ChunkId == mira.HomeChunkId && o.OccupantId == null &&
            o.Unreachable != true && (o.Story ?? 0) == 0 && ObjectActions.OffersFor(o).Any(q => q.Clip is "sit" or "read" or "watch"));
        (mira.X, mira.Z, mira.Story) = (seat.UseX, seat.UseZ, 0);
        Actions.QueueUse(w, mira, seat.Id, ObjectActions.OffersFor(seat).First(q => q.Clip is "sit" or "read" or "watch").Id);
        for (var i = 0; i < 6; i++) Step();
        (mira.Channels?.Posture ?? mira.Action)!.Remaining = 90;
        var (dx, dz) = new[] { (1.2, 0.0), (-1.2, 0), (0, 1.2), (0, -1.2) }
            .First(offset => !Grid.BodyBlocked(mira.X + offset.Item1, mira.Z + offset.Item2));
        (jonah.X, jonah.Z, jonah.Story) = (mira.X + dx, mira.Z + dz, 0);
        // A willing listener, even if yesterday left them less friendly.
        mira.Needs.Social = 40;
        var reply = Actions.OfferSocial(w, jonah, mira.Id, "chat");
        var minutes = 0.0;
        var trail = new MorningTrail();
        while (w.Clock.Minute < job.Start)
        {
            Step();
            trail.Look(w);
            if (Channels.LiveTalk(jonah)?.PartnerId == mira.Id) minutes += .05 * w.Clock.TimeScale;
        }
        Assert.True(minutes >= 14, $"Chat lasted {minutes} minutes: {reply}");
        Assert.True(Commute.AtWorkplace(mira, job.Site), $"At opening Mira was doing {mira.Action?.Type}; {trail.Of($"mira day {w.Clock.Day}")}");
    }

    [Fact]
    public void EmptyStoresDoNotWakeAHungrySleeper()
    {
        var (w, _, _) = Morning(811, "jonah");
        var a = w.Agents.Single(person => person.Id == "mira");
        w.Clock.Minute = 30;
        foreach (var store in w.Objects.Where(o => o.Kind is "fridge" or "cupboard" ||
            ObjectActions.FixtureOf(o) is "larder" or "cupboard")) store.Servings = 0;
        a.Needs.Hunger = 0;
        a.Needs.Energy = 84;
        a.Action = new Act { Type = "use", Verb = "sleep", UntilRested = false, Remaining = 120 };
        for (var i = 0; i < 60; i++)
        {
            Autonomy.Interrupts(w);
            Assert.Equal(120, a.Action.Remaining);
            w.Clock.Minute++;
        }
        w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind == "fridge").Servings = 1;
        Autonomy.Interrupts(w);
        Assert.Equal(0, a.Action.Remaining);
    }

    static (World W, Agent P, CommuteJob Job) Morning(int seed, string id, double pace = 9)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        var p = w.Agents.Single(a => a.Id == id);
        w.Agents.Single(a => a.Role == "player").Role = "resident";
        p.Role = "player";
        foreach (var a in w.Agents)
        {
            Actions.CancelAction(w, a);
            a.Needs = SimulateTests.N(90, 95, 80, 80);
            a.Motives = Needs.StartingMotives(a.Needs);
        }
        w.Clock.Day = 2;
        w.Clock.TimeScale = pace;
        var job = Commute.Today(w, p)!;
        w.Clock.Minute = job.Start - 150;
        return (w, p, job);
    }

    [Fact]
    public void APlainNewsLineStillHasItsIdentityAfterReload()
    {
        var (w, p, _) = Morning(19, "mira");
        p.Memory.Add(new Memory { Day = w.Clock.Day, Minute = w.Clock.Minute,
            Text = "Nia and Jonah had it out at Maple House.", Id = "news-20/mira", Weight = 30 });
        var copy = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "news"));
        var line = copy.Agents.Single(a => a.Id == p.Id).Memory.Last();
        Assert.False(line.Notable);
        Assert.Equal("news-20/mira", line.Id);
    }

    [Fact]
    public void AHungryVisitorCanLeaveTheFrontOfAshHouse()
    {
        var (w, _, _) = Morning(9303, "mira");
        w.Clock.Minute = 18 * 60;
        var p = w.Agents.Single(a => a.Id == "soren");
        p.Life!.OffDay = w.Clock.Day;
        (p.X, p.Z) = (6.3, 2.1);
        p.Needs.Hunger = 15;
        for (int i = 0; i < 180 && p.Needs.Hunger < 25; i++)
        {
            var (x, z) = (p.X, p.Z);
            SimLoop.Simulate(w, 1.0 / 9);
            Assert.InRange(double.Hypot(x - p.X, z - p.Z), 0, 1.6);
        }
        Assert.True(p.Needs.Hunger >= 25, $"At {p.X:F1},{p.Z:F1} {p.Life.Why} {p.Action?.Type}");
    }

    [Fact]
    public void ALongDayIncludesTimeToFreshenUpAndHaveCompany()
    {
        var (w, _, _) = Morning(501, "mira");
        var worker = w.Agents.Single(a => a.Id == "adele");
        var job = Commute.Schedule(w, worker)!;
        w.Clock.Minute = job.Start;
        (worker.X, worker.Z) = (job.Site.UseX, job.Site.UseZ);
        worker.Motives!.Hygiene = worker.Motives.Fun = worker.Needs.Social = 16;
        Shift.BeginShift(worker, job.Site.Id, w);
        while (w.Clock.Minute < job.End - 1)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            Assert.Equal("shift", worker.Action?.Type);
            Assert.True(worker.Motives.Hygiene > 0 && worker.Motives.Fun > 0);
        }
        Assert.True(worker.Needs.Social > 22);
    }

    [Fact]
    public void NeighboursCanStopForAMorningWordWithoutGivingUpTheirCommutes()
    {
        var (w, player, _) = Morning(507, "mira");
        var friends = w.Agents.Where(a => a != player).Take(2).ToArray();
        w.Clock.Minute = 430;
        for (var i = 0; i < 2; i++)
        {
            var a = friends[i];
            a.Needs.Social = 16;
            a.SocialCooldown = 0;
            SocialModel.Feelings(w, a.Id, friends[1-i].Id).Friendship = 85;
            (a.X, a.Z) = (10, -1 - i);
            var site = Commute.Schedule(w, a)!.Site;
            Channels.Place(Channels.EnsureChannels(a), new Act { Type = "go", Waypoints = new() { new(39, a.Z) },
                Next = new Followup { Type = "arrive", By = "walk", Aim = CommuteAim.Work(site.Id) } });
            Channels.Mirror(a);
        }
        var walks = friends.Select(a => a.Action).ToList();
        SimLoop.Simulate(w, 2 / 9.0);
        Assert.NotNull(SocialModel.SharedGroup(w, friends[0].Id, friends[1].Id));
        SimLoop.Simulate(w, 12 / 9.0);
        for (var i = 0; i < 2; i++) Assert.Same(walks[i], friends[i].Action);
    }

    /// <summary>Whenever something else ends: whoever then sets out for work on foot is there as it opens, and who has too little time for that rides.</summary>
    [Fact]
    public void WhoeverWalksToWorkHasTheTimeForIt()
    {
        var walked = 0;
        for (var at = 415; at <= 440; at += 1)
        {
            var (w, jonah, _) = Morning(811, "jonah");
            Autonomy.Set(w, jonah, "off");
            var mira = w.Agents.Single(a => a.Id == "mira");
            var job = Commute.Today(w, mira)!;
            Actions.CancelAction(w, mira);
            mira.Needs.Hunger = mira.Needs.Energy = mira.Needs.Social = mira.Needs.Purpose = 85;
            (mira.X, mira.Z, mira.Story) = (13.2, 7.2, 0);
            (mira.SocialCooldown, mira.ThinkAt) = (180, 0);
            w.Clock.Minute = at;
            string? by = null;
            while (w.Clock.Minute < job.Start)
            {
                SimLoop.Simulate(w, .05);
                if (Commute.WorkTrip(mira.Action)) by ??= mira.Action?.Next is { Type: "arrive", By: "walk" } ? "walk" : "ride";
            }
            if (by != "walk") continue;
            walked++;
            Assert.True(Commute.AtWorkplace(mira, job.Site), $"Left at {at} on foot and was at {mira.X:0.0},{mira.Z:0.0} at opening");
        }
        Assert.True(walked > 3, $"only {walked} walked");
    }

    [Theory]
    [InlineData("mira", 1)]
    [InlineData("mira", 2)]
    [InlineData("mira", 3)]
    [InlineData("jonah", 1)]
    [InlineData("jonah", 2)]
    [InlineData("jonah", 3)]
    public void FollowingTheReminderGetsYouToWorkAtOpening(string id, int pace)
    {
        var (w, p, job) = Morning(712, id, Time.PACE_SCALE[pace]);
        Autonomy.Set(w, p, "off");
        while (Commute.WorkReminder(w, p) == null && w.Clock.Minute < job.Start)
            SimLoop.Simulate(w, Time.SUBSTEP);
        var reminder = Commute.WorkReminder(w, p)!;
        Assert.NotNull(reminder);
        var leave = int.Parse(reminder[^5..^3]) * 60 + int.Parse(reminder[^2..]);
        while (w.Clock.Minute < leave) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Null(p.Action);
        Actions.PerformDuty(w, p, new DutyOrder("attend", job.Site.Id, Attendance: "follow"));
        double? arrived = null;
        while (w.Clock.Minute < job.Start + 16 && p.Action?.Type != "shift")
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            if (Commute.AtWorkplace(p, job.Site)) arrived ??= w.Clock.Minute;
        }
        Assert.Equal("shift", p.Action?.Type);
        Assert.InRange(arrived!.Value - job.Start, -15, 15);
        Assert.InRange(w.Clock.Minute, job.Start, job.Start + 15);
        Assert.Null(p.Commute);
    }

    [Fact]
    public void ALateOrderedTripNamesTheDelay()
    {
        var (w, p, job) = Morning(714, "mira");
        Autonomy.Set(w, p, "off");
        w.Clock.Minute = job.Start + 10;
        Actions.AttendWork(w, p, job.Site.Id, "follow");
        while (p.Action?.Type != "shift" && w.Clock.Minute < job.End) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Contains(p.Memory, m => m.Text.Contains("Late for") && m.Text.Contains("set off"));
    }

    static (World, Agent, CommuteJob) Journey(string stage)
    {
        var (w, p, job) = Morning(707, "mira");
        w.Clock.Minute = Commute.Plan(w, p, job).LeaveBy;
        if (stage != "home")
        {
            p.Life!.SelfDirected = true;
            Actions.BeginIntent(w, p, new Intent { Type = "job", WorkplaceId = job.Site.Id });
            if (stage == "ride")
                for (int n = 0; n < 200 && p.Action?.Type != "ride"; n++) SimLoop.Simulate(w, Time.SUBSTEP);
            Assert.Equal(stage, p.Action?.Next?.Type ?? p.Action?.Type);
        }
        return (w, p, job);
    }

    [Theory]
    [InlineData("home")]
    [InlineData("board")]
    [InlineData("ride")]
    public void FollowingAShiftDoesNotRestartOrSlowTheTrip(string stage)
    {
        var (w, p, job) = Journey(stage);
        var route = p.Action;
        Actions.AttendWork(w, p, job.Site.Id, "follow");
        if (stage != "home") Assert.Same(route, p.Action);
        Assert.False(Autonomy.PlayingSelf(p));
        while (w.Clock.Minute < job.Start + 15 && p.Action?.Type != "shift") SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Equal("shift", p.Action?.Type);
    }

    [Theory]
    [InlineData("board", "watch")]
    [InlineData("ride", "alone")]
    public void ChangingAttendanceCancelsOnlyThatJourney(string stage, string order)
    {
        var (w, p, job) = Journey(stage);
        Actions.AttendWork(w, p, job.Site.Id, order);
        Assert.Null(p.Action);
        Assert.False(Autonomy.PlayingSelf(p));
    }

    [Fact]
    public void ANewJobReleasesTheOldTrip()
    {
        var (w, p, old) = Journey("ride");
        Careers.TakeOn(w, p, "bakery");
        Assert.NotEqual(old.Site.Id, p.Action?.Aim?.WorkplaceId);
        SimLoop.Simulate(w, 1);
        Assert.NotEqual(old.Site.Id, p.Action?.Next?.Aim?.WorkplaceId);
    }

    [Fact]
    public void AGuestAtSupperActuallyEatsWhileStayingWithTheHost()
    {
        var (w, host, _) = Morning(42, "mira");
        var guest = w.Agents.Single(a => a.Id == "nia");
        var supper = Happenings.HostGathering(w, host.Id, "supper", "Supper", 2, 1080, 1200,
            "cinder-green", new[] { guest.Id })!;
        w.Clock.Minute = 1081;
        Happenings.Advance(w);
        guest.Life!.OffDay = 2;
        guest.Needs.Hunger = 45;
        var place = Happenings.SpotFor(w, supper, guest);
        (guest.X, guest.Z) = (place.X, place.Z);
        Actions.BeginEvent(w, guest, new Intent { Type = "event", EventId = supper.Id });
        SimLoop.Simulate(w, 1.5 / 9);
        Assert.Equal("eat", guest.Channels?.Hands?.Verb);
        Assert.Equal("plate", Live.Held(w, guest));
        SimLoop.Simulate(w, 4 / 9.0);
        Assert.Equal(supper.Id, guest.Action?.EventId);
        Assert.True(guest.Needs.Hunger > 60);
        Assert.Null(guest.Channels?.Hands);
    }

    [Fact]
    public void APackedMealTakesTimeAndKeepsTheBankedShiftThroughReload()
    {
        var (w, a, job) = Morning(3437, "adele");
        w.Clock.Minute = job.Start + 65;
        (a.X, a.Z) = (job.Site.UseX, job.Site.UseZ);
        Shift.BeginShift(a, job.Site.Id, w);
        a.Needs.Hunger = 23;
        SimLoop.Simulate(w, 2 / 9.0);
        Assert.Equal("eat", a.Channels?.Hands?.Verb);
        var banked = a.Action!.Banked;
        var partial = a.Needs.Hunger;
        Assert.InRange(partial, 23, 50);
        w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "lunch"));
        a = w.Agents.Single(p => p.Id == a.Id);
        SimLoop.Simulate(w, 8 / 9.0);
        Assert.Null(a.Channels?.Hands);
        Assert.Equal("shift", a.Action?.Type);
        Assert.True(a.Action!.Banked > banked);
        Assert.InRange(a.Needs.Hunger, 50, 75);
    }

    [Fact]
    public void AnOrdinaryWashDoesNotCostTheFirstPayBlock()
    {
        var (w, p, job) = Morning(3318, "adele");
        w.Clock.Minute = job.Start;
        (p.X, p.Z) = (job.Site.UseX, job.Site.UseZ);
        Shift.BeginShift(p, job.Site.Id, w);
        p.Life!.SelfDirected = true;
        p.Motives!.Hygiene = 17;
        SimLoop.Simulate(w, 65 / 9.0);
        Assert.Equal("shift", p.Action?.Type);
        Assert.Contains(w.Economy.Ledger, e => e is Hearth.Core.Economy.WageEntry pay && pay.CharacterId == p.Id);
    }

    [Theory]
    [InlineData(712, "tess")]
    [InlineData(712, "nia")]
    [InlineData(4608, "nia")]
    [InlineData(4802, "nia")]
    [InlineData(4803, "nia")]
    public void BabyAndSoleCarerDoNotRunOnEmpty(int seed, string id)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(seed);
        var p = w.Agents.Single(a => a.Id == id);
        HomeHousing.SwitchHousehold(w, p.HouseholdId!);
        BuildLife.PublishHousehold(w);
        for (int n = 0; n < 40; ++n) SimLoop.Simulate(w, Time.SUBSTEP);
        w.Clock.TimeScale = 9;
        Family.Ensure(w);
        var baby = new Infant { Id = "bab", Name = "Bab", HouseholdId = "maple" };
        (w.Life!.Family ??= new FamilyState()).Infants.Add(baby);
        Furnish.Cot(w, "maple");
        var parent = w.Agents.Single(a => a.HouseholdId == "maple" && Grown.Is(a));
        double food = 0, energy = 0;
        while (w.Clock.Day < 9)
        {
            SimLoop.Simulate(w, Time.SUBSTEP);
            if (w.Clock.Day < 2) continue;
            if (baby.Fed <= .01) food += .45;
            if (parent.Needs.Energy <= .01) energy += .45;
        }
        Assert.True(food == 0 && energy == 0, $"Minutes empty: food {food:F1}, energy {energy:F1}");
    }
}
