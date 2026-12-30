using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class PoliceRanksTests
{
    [Fact]
    public void EachPromotionAddsDutiesAndKeepsEarlierOnes()
    {
        var (world, me) = WorkBalanceTests.SetUp("two", 1);
        Assert.False(Careers.HasPoliceRank(world, me, PoliceDuty.Desk));
        var job = Careers.JobOf(world, me.Id)!;
        job.CareerId = Careers.Police;
        job.StepIndex = 0;
        var titles = new[] { "Cadet", "Constable", "Sergeant", "Detective", "Inspector", "Chief" };
        Assert.Equal(titles.Length, Careers.Rungs(Careers.Police));
        var duties = Enum.GetValues<PoliceDuty>();
        double last = 0;
        for (int i = 0; i < titles.Length; i++)
        {
            var step = Careers.StepAt(Careers.Police, i)!;
            Assert.Equal(titles[i], step.Title);
            Assert.True(step.Marks > last);
            last = step.Marks;
            Assert.Contains(duties, duty => Careers.FirstRank(duty) == i);
            foreach (var duty in duties)
                Assert.Equal(i >= Careers.FirstRank(duty), Careers.HasPoliceRank(world, me, duty));
            Assert.Equal(i == 5, !Careers.NextNeeds(world, me).Any());
            Assert.Equal(i < 5, Careers.StepUp(world, me));
        }
    }
}
