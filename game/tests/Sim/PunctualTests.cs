using System.Linq;
using Hearth.Core.Sim;
using Hearth.Core.Js;
using Hearth.Hud;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class PunctualTests
{
    static (World w, Agent a, CommuteJob job) Morning()
    {
        var w = Worlds.CreateLane();
        Life.Ensure(w);
        var a = w.Agents.Single(person => person.Role == "player");
        Actions.CancelAction(w, a);
        var job = Commute.Today(w, a)!;
        w.Clock.Minute = job.Start - 15;
        a.SocialCooldown = 120;
        a.Needs = SimulateTests.N(90, 90, 90, 90);
        a.Motives = Needs.StartingMotives(a.Needs);
        return (w, a, job);
    }

    [Fact]
    public void AnEarlyArrivalWaitsWithoutPayUntilOpening()
    {
        var (w, a, job) = Morning();
        (a.X, a.Z) = (job.Site.UseX, job.Site.UseZ);
        var intent = Decisions.ChooseIntent(w, a);
        Assert.Equal("job", intent.Type);
        a.Life!.SelfDirected = true;
        Actions.BeginIntent(w, a, intent);
        Assert.Equal("linger", a.Action?.Type);
        Assert.Equal(0, Shift.AccrueShift(w, a, 10));
        Assert.Null(a.Commute);
        w.Clock.Minute = job.Start;
        Actions.ProgressAction(w, a, .05, .45);
        Assert.Equal("shift", a.Action?.Type);
        Assert.Equal(0, a.Action!.Banked);
        w.Clock.Minute++;
        Actions.ProgressAction(w, a, .05, 1);
        Assert.True(a.Action?.Banked > 0);
        Assert.Null(a.Commute);
    }

    [Fact]
    public void AWaitSavedBeforeOpeningResumesAtTheSameJob()
    {
        var (w, a, job) = Morning();
        (a.X, a.Z) = (job.Site.UseX, job.Site.UseZ);
        a.Life!.SelfDirected = true;
        Actions.BeginIntent(w, a, Decisions.ChooseIntent(w, a));

        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "morning"));
        var worker = back.Agents.Single(other => other.Id == a.Id);
        Assert.Equal("linger", worker.Action?.Type);
        Assert.Equal(job.Site.Id, worker.Action?.WorkplaceId);
        back.Clock.Minute = job.Start;
        Actions.ProgressAction(back, worker, .05, .45);
        Assert.Equal("shift", worker.Action?.Type);
        Assert.Equal(job.Site.Id, worker.Action?.WorkplaceId);
        Assert.Null(worker.Commute);
    }

    [Fact]
    public void ALongTripStartsBeforeOpeningAndAnOrderReplacesIt()
    {
        var (w, a, job) = Morning();
        var plan = Commute.Plan(w, a, job);
        Assert.Equal("ride", plan.Mode);
        Assert.True(plan.LeaveBy < job.Start - Commute.COMMUTE_LEAD_MINUTES);
        w.Clock.Minute = plan.LeaveBy;
        var intent = Decisions.ChooseIntent(w, a);
        Assert.Equal("job", intent.Type);
        a.Life!.SelfDirected = true;
        Actions.BeginIntent(w, a, intent);
        Assert.True(Commute.WorkTrip(a.Action));
        Assert.Null(a.Commute);
        var bed = w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind == "bed");
        Assert.Equal(Outcome.Done, Actions.QueueUse(w, a, bed.Id, "nap"));
        w.Clock.Minute = job.Start + Commute.LATE_AFTER_MINUTES - .01;
        SimLoop.Simulate(w, .1);
        Assert.Equal("nap", a.Action?.Next?.Clip ?? a.Action?.Clip);
        Assert.False(Autonomy.PlayingSelf(a));
        Assert.Contains(a.Memory, item => item.Text.Contains("following your order"));
    }

    [Fact]
    public void AResidentTravelsBeforeTheOldLeadAndKeepsTheRideOnTheRecord()
    {
        var (w, _, _) = Morning();
        var a = w.Agents.Single(person => person.Id == "adele");
        foreach (var other in w.Agents)
        {
            Actions.CancelAction(w, other);
            if (other != a) (other.X, other.Z) = (50, 16);
        }
        (a.X, a.Z) = (8, StreetMap.LANE_Z);
        a.ThinkAt = 0;
        var job = Commute.LaneJob(w, a)!;
        w.Clock.Minute = job.Start - 40;
        Assert.True(Commute.Plan(w, a, job).LeaveBy < w.Clock.Minute);
        Actions.UpdateCommutes(w);
        Assert.True(Commute.WorkTrip(a.Action));
        Assert.Equal("ride", a.Commute?.By);
        Assert.Equal("going", a.Commute?.Status);
        for (var n = 0; n < 240 && a.Action?.Type != "linger"; n++)
            Actions.ProgressAction(w, a, .3, .45);
        Assert.Equal("linger", a.Action?.Type);
        Assert.Equal("arrived", a.Commute?.Status);
        w.Clock.Minute = job.Start;
        Actions.UpdateCommutes(w);
        Actions.ProgressAction(w, a, .3, .45);
        Assert.Equal("shift", a.Action?.Type);
        Assert.Equal("ride", a.Commute?.By);
        Assert.True(Commute.WageAllowed(w, a, job.Site.Id));
    }

    [Fact]
    public void WaitForAHousematesMealInsteadOfSleepingHungry()
    {
        var (w, a, _) = Morning();
        w.Clock.Minute = 22 * 60;
        a.Needs.Hunger = 12;
        a.Needs.Energy = 44;
        var fridge = w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind == "fridge");
        w.Objects.RemoveAll(o => o != fridge && (o.Kind is "fridge" or "cupboard" || ObjectActions.FixtureOf(o) == "table"));
        fridge.OccupantId = "jonah";
        var wait = Decisions.ChooseIntent(w, a);
        Assert.Equal(Actions.WAIT_FOR_KITCHEN, wait.OfferId);
        Actions.BeginIntent(w, a, wait);
        Assert.Equal("jonah", fridge.OccupantId);
        fridge.OccupantId = null;
        Assert.Equal(fridge.Id, Decisions.ChooseIntent(w, a).ObjectId);
    }

    [Fact]
    public void HaveSupperHereBeforeCrossingTownButKeepAPromise()
    {
        var (w, a, _) = Morning();
        w.Clock.Minute = 18 * 60;
        var fridge = w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind == "fridge");
        (a.X, a.Z) = (fridge.UseX, fridge.UseZ);
        var other = w.Agents.Single(o => o.Id == "jonah");
        (other.X, other.Z) = (a.X + 45, a.Z);
        var meal = Intent.Use("eat", fridge.Id);
        var company = new Intent { Type = "seek", PartnerId = other.Id };
        var options = new System.Collections.Generic.List<ScoredIntent> { new(50, meal), new(75, company) };
        var levels = Needs.MotiveLevelsOf(a) with { Hunger = 49 };
        Assert.Same(meal, Decisions.ErrandsFirst(w, a, levels, options, company));
        var promise = new Intent { Type = "event", EventId = "date" };
        Assert.Same(promise, Decisions.ErrandsFirst(w, a, levels, options, promise));
        other.X = a.X + 5;
        Assert.Same(company, Decisions.ErrandsFirst(w, a, levels, options, company));
        other.X = a.X + 45;
        a.Needs.Social = 20;
        Assert.Same(company, Decisions.ErrandsFirst(w, a, levels, options, company));
    }

    [Fact]
    public void OffShowsTheWalkingDeadlineWithoutSendingAnyone()
    {
        var (w, a, job) = Morning();
        Autonomy.Set(w, a, "off");
        var walk = Commute.Plan(w, a, job, onFoot: true);
        w.Clock.Minute = walk.LeaveBy - 10;
        Assert.Equal($"Work at {Time.FormatClock(job.Start)}, leave by {Time.FormatClock(walk.LeaveBy)}",
            HudCapture.Capture(w)!.WorkReminder);
        w.Clock.Minute = job.Start - 10;
        SimLoop.Simulate(w, 4);
        Assert.Null(a.Action);
        a.Life!.OffDay = w.Clock.Day;
        Assert.Null(HudCapture.Capture(w)!.WorkReminder);
        a.Life.OffDay = null;
        Autonomy.Set(w, a, "full");
        Assert.Null(HudCapture.Capture(w)!.WorkReminder);
    }
}
