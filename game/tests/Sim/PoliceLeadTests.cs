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
        Investigation.Advance(w, officer, officer.Action!, officer.Action!.PoliceOrder!.Left);
        Assert.Equal(hidden, Crime.File(w, file.Id)!.Clues.Any(c => c.Text == "A lost button"));
    }

    [Fact]
    public void OwnSightingCountsOnceAndANamedOfficerHandsTheFileOver()
    {
        var w = CrimeSample.Lane();
        var file = CrimeSample.Stage(w);
        var a = CrimeSample.P(w, "mira");
        Careers.TakeOn(w, a, Careers.Police);
        Careers.StepUp(w, a);
        var clue = Crime.Leave(w, new Clue { CaseId = file.Id, Kind = "seen", Holder = a.Id, Points = CrimeSample.DOER,
            Source = "test", Strength = .5, Shows = "chance", Text = "I saw Maren leave" });
        Assert.True(Crime.Lead(w, file.Id, a.Id));
        Assert.True(Crime.Lead(w, file.Id, Crime.TOWN));
        Assert.True(Crime.Lead(w, file.Id, a.Id));
        var statement = Assert.Single(Crime.File(w, file.Id)!.Statements);
        Assert.Equal(a.Id, statement.TakenBy);
        Assert.Equal(clue.Id, Assert.Single(statement.Clues));
        Assert.Equal(20, Law.Weigh(w, file.Id, CrimeSample.DOER).Total);
        Assert.Null(Detecting.Name(w, file.Id, a.Id, Crime.TOWN));
        Assert.Equal(Crime.TOWN, Crime.File(w, file.Id)!.Lead);
        Assert.False(Crime.Lead(w, file.Id, a.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HomeSearchRequiresANamedSuspectAndEnoughEvidence(bool hidden)
    {
        var w = CrimeSample.Lane();
        var file = CrimeSample.Stage(w);
        var home = CrimeSample.P(w, CrimeSample.DOER).HomeChunkId;
        if (hidden) Crime.Leave(w, new Clue { CaseId = file.Id, Kind = "thing", Place = home, Spot = home + "/ground",
            Source = "test", Strength = .8, Shows = "means", Text = "A missing cup" });
        bool Offered() => PoliceLeads.Places(w, Crime.File(w, file.Id)!).Any(l => l.Spot.Place == home);
        Assert.False(Offered());
        Assert.Null(Detecting.Name(w, file.Id, CrimeSample.DOER, Crime.TOWN));
        Assert.False(Offered());
        Assert.Null(Detecting.Ask(w, file.Id, CrimeSample.NEIGHBOUR, Crime.TOWN, "saw", "calm", 1).Refused);
        Assert.True(Offered());
    }
}
