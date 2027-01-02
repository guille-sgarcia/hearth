using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class PoliceRoundTests
{
    [Fact]
    public void FailedHearingCostsTwoShiftsOfRankProgressAndTheBossTrust()
    {
        var w = CrimeSample.Lane();
        var a = CrimeSample.P(w, "mira");
        Careers.TakeOn(w, a, Careers.Police);
        for (int i = 0; i < 3; i++) Careers.StepUp(w, a);
        var book = a.Life!.Work!;
        book.Experience = 5;
        book.Boss = 15;
        Careers.ReviewArrest(w, a.Id, false);
        Assert.Equal(3d, book.Experience);
        Assert.Equal(9d, book.Boss);
    }

    [Fact]
    public void ACorroboratedAlibiClearsAnInnocentNeighbourWithAMotive()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w);
        const string who = CrimeSample.BYSTANDER;
        var row = Crime.StateOf(w).Clues.Single(c => c.CaseId == item.Id && c.Kind == "quarrel");
        row.Points = who;
        row.Text = "Tess and Hugo quarrelled last week";
        Assert.Null(Detecting.Ask(w, item.Id, CrimeSample.HEARER, Crime.TOWN, "heard", "calm", 1).Refused);
        Assert.True(Law.Weigh(w, item.Id, who).Motive > 0);
        Assert.Null(Detecting.Name(w, item.Id, who, Crime.TOWN));
        foreach (var person in new[] { who, CrimeSample.HEARER })
            Assert.Null(Detecting.Ask(w, item.Id, person, Crime.TOWN, "where", "calm", 1).Refused);
        Assert.NotNull(Detecting.MayClear(w, item.Id, who, Crime.TOWN));
        Assert.Null(Detecting.Ask(w, item.Id, CrimeSample.HEARER, Crime.TOWN, "about", "calm", 1, who).Refused);
        Assert.True(Law.Weigh(w, item.Id, who).Vouched);
        Assert.Null(Detecting.Clear(w, item.Id, who, Crime.TOWN));
        Assert.Equal("cleared", Crime.File(w, item.Id)!.Suspects.Single(s => s.Who == who).State);
        Assert.NotNull(Law.MayArrest(w, item.Id, who, Crime.TOWN));
    }

    [Fact]
    public void Seed705ABlockedCallGivesWayToTheWitnessRound()
    {
        var w = CrimePathTests.Bad("everyone", 705, "grudge-holder", "hot-headed");
        // Daily schedule changes can avert the original deed. Recreate the
        // reported Orchard House killing on the same lane and block its route.
        var file = Crime.File(w, CrimeSample.Stage(w, "killing").Id)!;
        Assert.Equal("orchard-house", file.Place);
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

    [Fact]
    public void AnExactTimeCheckDistinguishesBeingTogetherFromNamingTheSamePlace()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w);
        item.Alibi = "cinder-green";
        var who = CrimeSample.DOER;
        Assert.Null(Detecting.Name(w, item.Id, who, Crime.TOWN));
        foreach (var person in new[] { who, CrimeSample.BYSTANDER })
            Assert.Null(Detecting.Ask(w, item.Id, person, Crime.TOWN, "where", "calm", 1).Refused);
        Assert.False(Law.Weigh(w, item.Id, who).Vouched);
        var f = Crime.File(w, item.Id)!;
        var contacts = PoliceRound.Contacts(w, CrimeSample.P(w, "mira"), f);
        var follow = Assert.Single(PoliceRound.Compare(f, contacts).Where(q => q.VerifyTime));
        Assert.Contains(Time.FormatClock(item.At % 1440), follow.Reason);
        Assert.Null(Detecting.Ask(w, f.Id, follow.Who, Crime.TOWN, follow.Topic, follow.Way, 1, follow.About).Refused);
        Assert.False(Law.Weigh(w, item.Id, who).Vouched);
        Assert.NotEmpty(Detecting.Clashes(w, item.Id));
        Assert.DoesNotContain(PoliceRound.Compare(Crime.File(w, f.Id)!, contacts), q => q.VerifyTime);
        Assert.Null(Detecting.Ask(w, item.Id, CrimeSample.HEARER, Crime.TOWN, "where", "calm", 1).Refused);
        Assert.Null(Detecting.Ask(w, item.Id, CrimeSample.HEARER, Crime.TOWN, "about", "calm", 1, CrimeSample.BYSTANDER).Refused);
        Assert.True(Law.Weigh(w, item.Id, CrimeSample.BYSTANDER).Vouched);
    }

    /// <summary>What the board puts up to be asked can be asked: never in a way somebody has heard today and will not answer again.</summary>
    [Theory]
    [InlineData("calm", "clever")]
    [InlineData("clever", "firm")]
    public void OnceMoreIsNeverAWayTheyHaveHeardToday(string first, string then)
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w);
        item.Alibi = "cinder-green";
        var me = CrimeSample.P(w, "mira");
        Review.Kit.Detective(w, me);
        Assert.True(Crime.Lead(w, item.Id, me.Id));
        const string who = CrimeSample.DOER;
        Assert.Null(Detecting.Name(w, item.Id, who, Crime.TOWN));
        foreach (var person in new[] { who, CrimeSample.BYSTANDER })
            Assert.Null(Detecting.Ask(w, item.Id, person, Crime.TOWN, "where", first, 1).Refused);
        Assert.Null(Detecting.Ask(w, item.Id, CrimeSample.BYSTANDER, Crime.TOWN, "about", "clever", 1, who).Refused);
        PoliceBoard.Line[] Lines() => PoliceBoard.For(w, me, Crime.File(w, item.Id)!).Where(line => line.Choice.Id.StartsWith("compare|")).ToArray();
        var again = Assert.Single(Lines());
        Assert.Equal($"compare|{item.Id}|{who}|where|{then}|", again.Choice.Id);
        Assert.EndsWith("once more where they were", again.Choice.Label);
        Assert.Contains("That does not hold", again.Choice.Detail);
        Assert.DoesNotContain(PoliceBoard.For(w, me, Crime.File(w, item.Id)!), line => line.Choice.Id.StartsWith($"tone|{item.Id}|{who}|where"));
        Assert.Null(Detecting.Ask(w, item.Id, who, Crime.TOWN, "where", then, 1).Refused);
        // (And it is asked once more only, not every time it does not hold.)
        Assert.Empty(Lines());
    }
}
