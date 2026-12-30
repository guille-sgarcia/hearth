using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

public class PoliceCareerTrialTests
{
    readonly ITestOutputHelper output;
    public PoliceCareerTrialTests(ITestOutputHelper output) => this.output = output;

    [Theory]
    [InlineData("ambitious", 0.9)]
    [InlineData("normal", 0.5)]
    [InlineData("lazy", 0.15)]
    public void StartingAtEighteenCanReachChiefInOneWorkingLife(string trait, double diligence)
    {
        var (w, a) = WorkBalanceTests.SetUp("two", 1);
        var job = Careers.JobOf(w, a.Id)!;
        job.CareerId = Careers.Police;
        job.StepIndex = 0;
        a.Traits.Diligence = diligence;
        a.Life!.Traits = trait == "normal" ? new() : new() { trait };
        a.Life.Step = a.Life.PromotedAt = 0;
        a.Skills = new();
        var days = new List<int> { 0 };
        // Controlled shift trial. Same meals, sleep and attendance across profiles.
        for (int day = 1; day <= 112 && days.Count < 6; day++)
        {
            w.Clock.Day = day;
            if (Town.WorkDay(Careers.Police, day))
            {
                w.Clock.Minute = 480;
                Life.OnShiftKept(w, a);
                for (int h = 0; h < 8; h++)
                {
                    w.Clock.Minute = 480 + h * 60;
                    a.Needs.Energy = 90 - 4 * h;
                    a.Needs.Hunger = 70;
                    Careers.Pace(w, a);
                    Careers.Worked(w, a, Careers.Police, 60);
                }
                w.Clock.Minute = 990;
                Careers.Tick(w, a);
            }
            w.Clock.Minute = 1080;
            if (Careers.Due(w, a, 0) && Life.Promote(w, a)) days.Add(day);
        }
        output.WriteLine($"{trait} days {string.Join(", ", days)}");
        Assert.Equal(6, days.Count);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void SeniorPostsCannotBeBypassedByAsking(int rank)
    {
        var (w, a) = WorkBalanceTests.SetUp("two", 1);
        var job = Careers.JobOf(w, a.Id)!;
        var other = w.Economy.Households.SelectMany(h => h.Employments).First(j => j.CharacterId != a.Id);
        job.CareerId = other.CareerId = Careers.Police;
        job.StepIndex = rank - 1;
        other.StepIndex = rank;
        Assert.Contains(Careers.NextNeeds(w, a), n => !n.Done && n.Label.Contains("Waiting"));
        Assert.False(Careers.AskRaise(w, a).Ok);
        Assert.False(Life.Promote(w, a));
        other.CareerId = "bakery";
        Assert.True(Life.Promote(w, a));
    }
}
