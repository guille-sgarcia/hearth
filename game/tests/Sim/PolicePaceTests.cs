using System.Linq;
using WageEntry = Hearth.Core.Economy.WageEntry;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class PolicePaceTests
{
    [Fact]
    public void AFollowedPatrolReturnsAndPaysTheSameAtEveryPace()
    {
        double? normalPay = null;
        foreach (var pace in Time.PACE_SCALE.Skip(1))
        {
            var (w, a) = WorkBalanceTests.SetUp("two", 7);
            Careers.TakeOn(w, a, Careers.Police);
            w.Clock.Day = 2;
            w.Clock.Minute = 480;
            w.Clock.TimeScale = pace;
            a.X = Station.Site.UseX;
            a.Z = Station.Site.UseZ;
            a.Needs.Energy = 95;
            var start = w.Economy.Ledger.Count;
            Actions.AttendWork(w, a, Station.Id, "follow");
            Assert.True(PoliceDay.Choose(w, a, PoliceDuty.Patrol));
            bool outside = false, returned = false;
            while (w.Clock.Minute < 970 && a.Action?.Type == "shift")
            {
                SimLoop.Simulate(w, Time.SUBSTEP);
                outside |= a.X < 60;
                if (outside && w.Clock.Minute < 700 && a.Action is { Type: "shift", Waypoints: null })
                    returned |= Commute.AtWorkplace(a, Station.Site);
            }
            Assert.True(returned, $"Patrol missed its return at pace {pace}");
            Assert.InRange(w.Clock.Minute, 960, 960 + pace * Time.SUBSTEP + 1e-6);
            var paid = w.Economy.Ledger.Skip(start).OfType<WageEntry>()
                .Where(e => e.CharacterId == a.Id && e.PlaceId == Station.Id).Sum(e => e.Marks);
            Assert.True(paid > 0);
            normalPay ??= paid;
            Assert.Equal(normalPay.Value, paid);
        }
    }
}
