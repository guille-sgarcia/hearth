using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class PoliceRoundTests
{
    [Fact]
    public void Seed705ABlockedCallGivesWayToTheWitnessRound()
    {
        var w = CrimePathTests.Bad("everyone", 705, "grudge-holder", "hot-headed");
        var plan = CrimePathTests.Begin(w);
        CrimePathTests.Play(w, 22, () => plan.CaseId is { } id ? Crime.File(w, id) != null : plan.State == "over");
        var file = Assert.IsType<CaseFile>(Crime.File(w, plan.CaseId!));
        var a = CrimeSample.P(w, "mira");
        Actions.CancelAction(w, a);
        Careers.TakeOn(w, a, Careers.Police);
        for (int i = 0; i < 3; i++) Careers.StepUp(w, a);
        a.X = Station.Site.UseX;
        a.Z = Station.Site.UseZ;
        a.Story = 0;
        w.Clock.Minute = 500;
        Shift.BeginShift(a, Station.Id, w);
        Assert.Null(Investigation.Start(w, a, file.Id, "answer"));
        var shift = a.Action!;
        Investigation.Blocked(w, shift);
        shift.Waypoints = null;
        shift.PoliceOrder = null;
        Assert.NotNull(Investigation.Start(w, a, file.Id, "answer"));
        Assert.True(PoliceRound.Next(w, a, file, true));
        Assert.Equal("take", shift.PoliceOrder!.Task);
        Investigation.Advance(w, a, shift, 5);
        Assert.True(PoliceRound.Next(w, a, Crime.File(w, file.Id)!, true));
        var call = shift.PoliceOrder!;
        Assert.Equal("statement", call.Task);
        Assert.Null(shift.Waypoints);
        Investigation.Advance(w, a, shift, 5);
        Assert.Contains(Crime.File(w, file.Id)!.Statements, s => s.Who == call.Target && s.Topic == call.Topic);
        Assert.NotNull(Investigation.Start(w, a, file.Id, "statement", call.Target, call.Topic));
    }

    [Fact]
    public void AContactListDoesNotGiveAwayWhoSawTheAttempt()
    {
        var w = CrimeSample.Lane();
        var file = CrimeSample.Stage(w);
        var officer = CrimeSample.P(w, "mira");
        var view = Crime.File(w, file.Id)!;
        var before = PoliceRound.Contacts(w, officer, view).ToArray();
        Assert.Equal(view.Victim, before.First().Who);
        Crime.StateOf(w).Clues.Clear();
        Assert.Equal(before, PoliceRound.Contacts(w, officer, Crime.File(w, file.Id)!).ToArray());
    }
}
