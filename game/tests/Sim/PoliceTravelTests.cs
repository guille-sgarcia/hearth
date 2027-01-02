using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class PoliceTravelTests
{
    [Fact]
    public void AnArrestFollowsOneMoveAndReportsTheSecondWithoutRemoteCustody()
    {
        var w = CrimeSample.Lane();
        CrimePathTests.MakePlayer(w, "mira");
        var id = CrimeSample.Stage(w).Id;
        var officer = CrimeSample.P(w, "mira");
        var person = CrimeSample.P(w, CrimeSample.DOER);
        foreach (var spot in Detecting.Spots(w, id)) Detecting.Search(w, id, spot.Id, Crime.TOWN, 120, 1);
        foreach (var clue in Crime.File(w, id)!.Clues) Detecting.ReadInLab(w, clue.Id, Crime.TOWN);
        Detecting.Ask(w, id, CrimeSample.NEIGHBOUR, Crime.TOWN, "saw", "calm", 1);
        Detecting.Ask(w, id, CrimeSample.HEARER, Crime.TOWN, "heard", "calm", 1);
        Assert.Null(Detecting.Name(w, id, person.Id, Crime.TOWN));
        Careers.TakeOn(w, officer, Careers.Police);
        for (int i = 0; i < 3; i++) Careers.StepUp(w, officer);
        w.Clock.Minute = 500;
        Shift.BeginShift(officer, Station.Id, w);
        var shift = officer.Action!;
        officer.Story = person.Story = 0;
        officer.X = person.X = 20;
        officer.Z = person.Z = StreetMap.LANE_Z;
        Assert.Null(Investigation.Start(w, officer, id, "arrest", person.Id));
        var order = shift.PoliceOrder;
        person.X = 28;
        Investigation.Advance(w, officer, shift, 5);
        Assert.Same(order, shift.PoliceOrder);
        Assert.NotNull(shift.Waypoints);
        for (int i = 0; i < 500 && shift.Waypoints != null; i++) PoliceDay.Walk(w, officer, shift, .1);
        Assert.Null(shift.Waypoints);
        Assert.InRange(officer.X, 26, 30);
        person.X = Station.Site.UseX;
        person.Z = Station.Site.UseZ;
        Investigation.Advance(w, officer, shift, 5);
        Assert.Null(shift.PoliceOrder);
        Assert.Contains(Station.Site.Name, shift.Label);
        Assert.Null(Crime.File(w, id)!.Hearing);
        Assert.NotNull(Investigation.Start(w, officer, id, "arrest", person.Id));
        person.X = 35;
        person.Z = StreetMap.LANE_Z;
        Assert.Null(Investigation.Start(w, officer, id, "arrest", person.Id));
    }
}
