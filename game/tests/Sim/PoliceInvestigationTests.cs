using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class PoliceInvestigationTests
{
    [Fact]
    public void SwitchingOffWhileWalkingClearsTheOrderAndItsLabel()
    {
        var w = CrimeSample.Lane();
        var a = CrimeSample.P(w, "mira");
        Careers.TakeOn(w, a, Careers.Police);
        for (int i = 0; i < 3; i++) Careers.StepUp(w, a);
        var id = CrimeSample.Stage(w).Id;
        a.X = Station.Site.UseX;
        a.Z = Station.Site.UseZ;
        Shift.BeginShift(a, Station.Id, w);
        Assert.Null(Investigation.Start(w, a, id, "answer"));
        Assert.NotNull(a.Action!.PoliceOrder);
        Assert.True(Crime.SetDark(w, "off"));
        Assert.Null(a.Action.PoliceOrder);
        Assert.Null(a.Action.Waypoints);
        Assert.Null(a.Action.Label);
        Assert.Null(Crime.File(w, id));
    }

    [Fact]
    public void DetectiveHasToFindReadAndCorroborateBeforeArrest()
    {
        var w = CrimeSample.Lane();
        var a = CrimeSample.P(w, "mira");
        Careers.TakeOn(w, a, Careers.Police);
        var id = CrimeSample.Stage(w).Id;
        var target = CrimeSample.DOER;
        var spot = Detecting.Spots(w, id).First();
        a.X = spot.X;
        a.Z = spot.Z;
        Shift.BeginShift(a, Station.Id, w);
        Assert.NotNull(Investigation.Start(w, a, id, "search", spot.Id));
        for (int i = 0; i < 3; i++) Assert.True(Careers.StepUp(w, a));
        Assert.NotNull(Investigation.Start(w, a, id, "arrest", target));
        Assert.Null(Investigation.Start(w, a, id, "search", spot.Id));
        // (One good look goes through a spot; how long it takes is the eye's.)
        Assert.InRange(a.Action!.PoliceOrder!.Left, 20, 60);
        Investigation.Advance(w, a, a.Action!, a.Action!.PoliceOrder!.Left);
        var clue = Assert.Single(Crime.File(w, id)!.Clues);
        Assert.Null(clue.Points);
        var lab = Station.Lab(w);
        a.X = lab.X;
        a.Z = lab.Z;
        Assert.Null(Investigation.Start(w, a, id, "lab", clue.Id));
        Investigation.Advance(w, a, a.Action!, 5);
        Assert.Null(Crime.File(w, id)!.Clues.Single().Points);
        Investigation.Advance(w, a, a.Action!, 25);
        Assert.Equal(target, Crime.File(w, id)!.Clues.Single().Points);
        a.X = 69.1;
        a.Z = -15.2;
        Assert.Null(Investigation.Start(w, a, id, "name", target));
        Investigation.Advance(w, a, a.Action!, 5);
        Assert.NotNull(Investigation.Start(w, a, id, "arrest", target));
        Skills.Practice(a, "charisma", 100);
        Skills.Practice(a, "logic", 100);
        foreach (var (who, topic) in new[] { (CrimeSample.NEIGHBOUR, "saw"), (CrimeSample.HEARER, "heard") })
        {
            var witness = CrimeSample.P(w, who);
            a.X = witness.X;
            a.Z = witness.Z;
            Assert.Null(Investigation.Start(w, a, id, "ask", who, topic));
            Investigation.Advance(w, a, a.Action!, 15);
        }
        a.X = CrimeSample.P(w, target).X;
        a.Z = CrimeSample.P(w, target).Z;
        Assert.Null(Investigation.Start(w, a, id, "arrest", target));
        Investigation.Advance(w, a, a.Action!, 5);
        Assert.True(Law.Kept(w, target));
    }
}
