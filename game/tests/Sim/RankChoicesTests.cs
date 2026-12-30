using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

public class RankChoicesTests
{
    [Fact]
    public void EveryPromotionAddsAPairOfDecisionsAndOneCanBeUsedEachDay()
    {
        foreach (var site in Workplaces.WORK_SITES)
        {
            var (w, a) = WorkBalanceTests.SetUp("two", 3);
            a.Skills = new();
            Careers.TakeOn(w, a, site.CareerId);
            w.Clock.Minute = 630;
            a.X = site.UseX;
            a.Z = site.UseZ;
            Shift.BeginShift(a, site.Id, w);
            var count = Careers.Rungs(site.CareerId);
            for (int i = 0; i < count; i++)
            {
                w.Clock.Day++;
                var view = Duties.DutyViewOf(w, site.Id)!;
                var choices = view.Choices.Where(c => c.Id.StartsWith("rank-")).ToList();
                Assert.Equal(2 * i, choices.Count);
                if (i > 0)
                {
                    var energy = a.Needs.Energy;
                    Assert.True(RankChoices.Choose(w, site.Id, choices[^2].Id));
                    Assert.True(a.Needs.Energy < energy);
                    Assert.False(RankChoices.Choose(w, site.Id, choices[^1].Id));
                }
                Assert.Equal(i + 1 < count, Careers.StepUp(w, a));
            }
            var back = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "rank"));
            Assert.Equal(count - 1, Life.JobStep(back, a.Id));
            Assert.False(RankChoices.Choose(back, site.Id, "rank-made-up"));
        }
    }
}
