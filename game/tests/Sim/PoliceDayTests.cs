using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class PoliceDayTests
{
    [Fact]
    public void OpeningDoesNotPoachWorkersOrPutLodgersInThePlayedHome()
    {
        var w = Hearth.Core.Menu.NewGames.Begin(7, null);
        Life.Ensure(w);
        var jobs = w.Agents.ToDictionary(a => a.Id, a => Careers.JobOf(w, a.Id)?.CareerId);
        var home = w.Agents.First(a => a.Role == "player").HouseholdId;
        PoliceDay.Recruit(w);
        PoliceDay.Recruit(w);
        Assert.Equal(2, PoliceDay.Board(w).Officers);
        foreach (var (id, career) in jobs) Assert.Equal(career, Careers.JobOf(w, id)?.CareerId);
        Assert.DoesNotContain(w.Agents, a => a.HouseholdId == home && !jobs.ContainsKey(a.Id));
        var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "officers"));
        Assert.Equal(2, PoliceDay.Board(back).Officers);
    }

    [Fact]
    public void SimClockSettlesAFollowedShiftAndReturnsToNightDesk()
    {
        var (w, a) = WorkBalanceTests.SetUp("two", 7);
        Careers.TakeOn(w, a, Careers.Police);
        w.Clock.Day = 2;
        w.Clock.Minute = 480;
        a.X = Station.Site.UseX;
        a.Z = Station.Site.UseZ;
        a.Needs.Energy = 95;
        Actions.AttendWork(w, a, Station.Id, "follow");
        Actions.PerformDuty(w, a, new DutyOrder("choose", Station.Id, ChoiceId: "Patrol"));
        Assert.NotNull(a.Action?.Waypoints);
        var outside = false;
        for (int m = 0; m < 511; m++)
        {
            SimLoop.Simulate(w, 1 / w.Clock.TimeScale);
            if (a.X < 60 && a.Z < -9) outside = true;
        }
        Assert.True(outside);
        Assert.True(PoliceDay.Board(w).Night);
        Assert.True(PoliceDay.Board(w).Standing > 0);
        Assert.Equal(Careers.Police, Assert.Single(a.Life!.Work!.Shifts).Career);
        Assert.NotEqual("shift", a.Action?.Type);
    }

    [Fact]
    public void AllUsePointsReachableAndInterviewsStayInFront()
    {
        foreach (var item in Station.Pieces)
        {
            if (item.Use is not { } p) continue;
            Assert.False(Grid.BodyBlocked(p.X, p.Z), item.Name);
            var route = Grid.FindPath(76, -10, p.X, p.Z);
            Assert.True(route != null, item.Name);
            if (item.Name == "Visitor seat") Assert.All(route!, point => Assert.True(point.Z > -17.5));
        }
        for (double z = -16.5; z <= -13; z += .1)
            Assert.DoesNotContain(Station.Pieces, p => p.Height > 1.4 && System.Math.Abs(p.Bounds.X - 76) < p.Bounds.Sx / 2 && System.Math.Abs(p.Bounds.Z - z) < p.Bounds.Sz / 2);
    }

    [Fact]
    public void DayAtTheStationIncludesPatrolPaySaveAndNightRelief()
    {
        var (w, a) = WorkBalanceTests.SetUp("two", 4);
        Careers.TakeOn(w, a, Careers.Police);
        w.Clock.Day = 2;
        w.Clock.Minute = 480;
        a.X = Station.Site.UseX;
        a.Z = Station.Site.UseZ;
        Shift.BeginShift(a, Station.Id, w);
        Assert.Equal(a.Name, PoliceDay.Board(w).Name);
        Assert.True(PoliceDay.Choose(w, a, PoliceDuty.LostProperty));
        Assert.False(PoliceDay.Choose(w, a, PoliceDuty.LostProperty));
        Assert.False(PoliceDay.Choose(w, a, PoliceDuty.SetPriorities));
        Assert.True(PoliceDay.Choose(w, a, PoliceDuty.Patrol));
        double paid = 0;
        bool reachedStreet = false;
        for (int minute = 481; minute <= 960; minute++)
        {
            w.Clock.Minute = minute;
            for (int i = 0; i < 5; i++) PoliceDay.Walk(w, a, a.Action!, .1);
            reachedStreet |= a.X < 60;
            paid += Shift.AccrueShift(w, a, 1);
            if (minute == 510)
            {
                w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "patrol"));
                a = w.Agents.First(p => p.Role == "player");
            }
        }
        Assert.True(reachedStreet);
        Assert.Null(a.Action!.Waypoints);
        Assert.True(Commute.AtWorkplace(a, Station.Site));
        Assert.True(paid > 0);
        a.Action = null;
        Careers.Tick(w, a);
        Assert.True(PoliceDay.Board(w).Night);
        Assert.NotEqual(a.Name, PoliceDay.Board(w).Name);
        Assert.True(PoliceDay.Board(w).Standing >= 3);
        Assert.Single(a.Life!.Work!.Shifts);
    }
}
