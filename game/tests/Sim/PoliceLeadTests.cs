using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class PoliceLeadTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StreetSuggestionDoesNotDependOnWhatIsHidden(bool hidden)
    {
        var w = CrimeSample.Lane();
        var file = CrimeSample.Stage(w);
        var officer = CrimeSample.P(w, "mira");
        Careers.TakeOn(w, officer, Careers.Police);
        for (int i = 0; i < 3; i++) Careers.StepUp(w, officer);
        Assert.Empty(PoliceLeads.Places(w, Crime.File(w, file.Id)!));
        if (hidden)
            Crime.Leave(w, new Clue { CaseId = file.Id, Kind = "thing", Source = "test", Place = "cinder-street", Spot = "cinder-street/ground",
                Text = "A lost button", X = 67, Z = 0, Strength = .9, Shows = "means", Points = "maren" });
        var current = Crime.File(w, file.Id)!;
        var reported = current with { Clues = new[] { new ClueView("statement", "bought", "A sale", "maren", "means", .5,
            "ellison-stall", 0, 0, 0, false, officer.Id, 0, null) } };
        Assert.Equal(new[] { "ellison-stall", "cinder-street" }, PoliceLeads.Places(w, reported).Select(l => l.Spot.Place));
        foreach (var s in Detecting.Spots(w, file.Id))
            Assert.Null(Detecting.Search(w, file.Id, s.Id, officer.Id, 60, .6).Refused);
        var lead = Assert.Single(PoliceLeads.Places(w, Crime.File(w, file.Id)!));
        Assert.Equal("cinder-street", lead.Spot.Place);
        Assert.DoesNotContain("button", lead.Reason);
        officer.X = lead.Spot.X;
        officer.Z = lead.Spot.Z;
        w.Clock.Minute = 530;
        Shift.BeginShift(officer, Station.Id, w);
        Assert.Null(Investigation.Start(w, officer, file.Id, "search", lead.Spot.Id));
        Investigation.Advance(w, officer, officer.Action!, 25);
        Assert.Equal(hidden, Crime.File(w, file.Id)!.Clues.Any(c => c.Text == "A lost button"));
    }
}
