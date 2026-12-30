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
    [InlineData("police")]
    [InlineData("clinic")]
    [InlineData("stall-keeper")]
    public void EffortAndInterruptionsAffectProgression(string career)
    {
        int Finish(string trait, double diligence, bool broken)
        {
            var (w, a) = WorkBalanceTests.SetUp("two", 1);
            a.Skills = new();
            a.Traits.Diligence = diligence;
            a.Life!.Traits = trait == "normal" ? new() : new() { trait };
            w.Clock.Day = w.Clock.Minute = 0;
            Careers.TakeOn(w, a, career);
            var days = new List<int> { 0 };
            int shifts = 0;
            var top = Careers.Rungs(career);
            for (int day = 1; day <= 112 && days.Count < top; day++)
            {
                w.Clock.Day = day;
                if (Town.WorkDay(career, day))
                {
                    shifts++;
                    w.Clock.Minute = Careers.CareerOf(career)!.ShiftStartSeconds / 60;
                    if (broken && shifts % 8 == 0)
                    {
                        // Approved sick day. No attendance or work credit.
                        a.Life.OffDay = day;
                    }
                    else
                    {
                        Life.OnShiftKept(w, a);
                        int hours = broken && shifts % 4 == 0 ? 3 : 8;
                        for (int h = 0; h < hours; h++)
                        {
                            a.Needs.Energy = 90 - 4 * h;
                            a.Needs.Hunger = 70;
                            Careers.Pace(w, a);
                            Careers.Worked(w, a, career, 60);
                            w.Clock.Minute += 60;
                        }
                    }
                    w.Clock.Minute = 1050;
                    Careers.Tick(w, a);
                    if (broken && career == Careers.Police && shifts % 7 == 0)
                        Careers.ReviewArrest(w, a.Id, false);
                }
                w.Clock.Minute = 1080;
                if (Careers.Due(w, a, 0) && Life.Promote(w, a)) days.Add(day);
            }
            output.WriteLine($"{career} {trait} {(broken ? "interrupted" : "steady")} days {string.Join(", ", days)}");
            return days.Count == top ? days[^1] : 113;
        }
        var keen = Finish("ambitious", .9, false);
        var normal = Finish("normal", .5, false);
        var lazy = Finish("lazy", .15, false);
        var keenBroken = Finish("ambitious", .9, true);
        var normalBroken = Finish("normal", .5, true);
        var lazyBroken = Finish("lazy", .15, true);
        Assert.True(keen < normal && normal <= 112);
        Assert.True(lazy >= normal + 10);
        Assert.True(normalBroken > normal && lazyBroken >= normalBroken && keenBroken < normalBroken);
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
