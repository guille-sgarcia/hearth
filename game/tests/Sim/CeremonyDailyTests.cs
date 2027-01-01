using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

[Collection("Walk field")]
public class CeremonyDailyTests
{
    static World Lane(int seed)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(seed);
        Life.Ensure(w);
        w.Clock.Minute = 1030;
        w.Clock.TimeScale = 9;
        w.Society.Groups.Clear();
        int i = 0;
        foreach (var p in w.Agents)
        {
            Actions.CancelAction(w, p);
            p.Life!.OffDay = w.Clock.Day;
            p.Needs = SimulateTests.N(90, 90, 80, 80);
            (p.X, p.Z) = (30 + i % 5, 14 + i / 5);
            ++i;
        }
        return w;
    }

    static (Agent A, Agent B, TownEvent Party) Book(World w, bool played = false)
    {
        var a = w.Agents.First(p => (p.Role == "player") == played && Life.PartnerOf(w, p.Id) == null);
        var b = w.Agents.First(p => p != a && p.Role != "player" && Life.PartnerOf(w, p.Id) == null && LifeStages.RomanceFits(w, a, p));
        foreach (var f in new[] { SocialModel.Feelings(w, a.Id, b.Id), SocialModel.Feelings(w, b.Id, a.Id) })
        {
            f.Friendship = f.Trust = f.Attraction = f.Closeness = 85;
            f.Resentment = 0;
        }
        Life.Couple(w, a, b, "partners");
        var pair = Life.BondOf(w, a.Id, b.Id)!;
        pair.Union = "engaged";
        var e = Happenings.HostGathering(w, a.Id, "wedding", a.Id + " wedding", w.Clock.Day, 1080, 1260,
            "cinder-green", w.Agents.Select(p => p.Id))!;
        pair.MeetingId = e.Id;
        return (a, b, e);
    }

    static void Together(World w, Agent a, Agent b, TownEvent e)
    {
        Assert.True(Life.BondOf(w, a.Id, b.Id)!.Union == "married",
            $"{a.Id}/{b.Id} {e.State} {e.Place}: {a.Action?.Type} {a.Action?.EventId} ({a.X:F1},{a.Z:F1}) / {b.Action?.Type} {b.Action?.EventId} ({b.X:F1},{b.Z:F1})");
        Assert.Equal(e.Id, a.Action?.EventId);
        Assert.Equal(e.Id, b.Action?.EventId);
        Assert.Equal("linger", a.Action?.Type);
        Assert.Equal("linger", b.Action?.Type);
        Assert.InRange(Sight.Gap(a, b), .55, 1.9);
    }

    [Theory]
    [InlineData(1012, true, false)]
    [InlineData(1012, true, true)]
    [InlineData(1045, false, false)]
    public void NobodyGoesOutToAnEveningHungryWithTimeToEat(double minute, bool time, bool taken)
    {
        var w = Lane(9101);
        var (a, _, e) = Book(w);
        w.Clock.Minute = minute;
        var food = w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind is "fridge" or "cupboard" && o.ChunkId == a.HomeChunkId && o.Fixture != "bookcase");
        (a.X, a.Z, a.Story) = (food.UseX, food.UseZ, food.Story ?? 0);
        a.Needs = SimulateTests.N(34, 90, 80, 80);
        // (Somebody is at the cupboard already: there is time to let them finish.)
        Agent? other = null;
        if (taken)
        {
            other = w.Agents.First(p => p.HomeChunkId == a.HomeChunkId && p != a);
            (other.X, other.Z, other.Story) = (food.UseX, food.UseZ, food.Story ?? 0);
            (a.X, other.Needs) = (a.X + 1.2, SimulateTests.N(50, 90, 80, 80));
            Assert.True(Actions.QueueUse(w, other, food.Id, ObjectActions.OffersFor(food)[0].Id).Ok);
        }
        Assert.Same(e, SocialStories.Appointment(w, a));
        var choice = Decisions.ChooseIntent(w, a);
        Assert.Equal(time ? "eat" : "event", choice.Type);
        if (!time) return;
        Assert.Equal(taken, choice.ObjectId == null);
        SimLoop.Simulate(w, 5 / 9.0);
        if (other != null)
        {
            Assert.NotEqual("go", a.Action?.Type);
            Actions.CancelAction(w, other);
            (other.X, other.Z) = (30, 20);
        }
        SimLoop.Simulate(w, (1080 + 20 - minute) / 9.0);
        Assert.True(a.Needs.Hunger > 45, $"still hungry at the wedding ({a.Needs.Hunger:0})");
        Assert.Equal(e.Id, a.Action?.EventId);
    }

    /// <summary>The meal before an evening makes nobody late for it, whenever they are called.</summary>
    [Theory]
    [InlineData(9101)]
    [InlineData(9102)]
    [InlineData(9103)]
    public void TheMealBeforeAnEveningMakesNobodyLate(int seed)
    {
        var late = new System.Collections.Generic.List<string>();
        int ate = 0;
        for (int minute = 1000; minute <= 1060; minute += 3)
        {
            var w = Lane(seed);
            var (a, _, e) = Book(w);
            w.Clock.Minute = minute;
            var home = w.Objects.First(o => o.ChunkId == a.HomeChunkId && o.Kind is "fridge" or "cupboard" && o.ChunkId == a.HomeChunkId && o.Fixture != "bookcase");
            (a.X, a.Z, a.Story) = (home.UseX, home.UseZ, home.Story ?? 0);
            a.Needs = SimulateTests.N(34, 90, 80, 80);
            if (Decisions.ChooseIntent(w, a).Type != "eat") continue;
            ate++;
            double there = 0;
            for (int i = 0; i < 600 && there == 0; i++)
            {
                SimLoop.Simulate(w, 1 / 9.0);
                if (a.Action?.Type == "linger" && a.Action.EventId == e.Id) there = w.Clock.Minute;
            }
            if (there is 0 or > 1080) late.Add($"called at {minute}: there at {there:0}");
        }
        Assert.True(ate > 2, $"ate {ate} times");
        Assert.True(late.Count == 0, string.Join(", ", late));
    }

    [Theory]
    [InlineData(9101)]
    [InlineData(9102)]
    [InlineData(9103)]
    public void SomeoneOnTheCentreSpotDoesNotBlockTheVows(int seed)
    {
        var w = Lane(seed);
        var (a, b, e) = Book(w);
        var blocker = w.Agents.Single(p => p.Role == "player");
        Autonomy.Set(w, blocker, "off");
        SocialStories.Meetings(w);
        (blocker.X, blocker.Z) = (e.X - .55, e.Z);
        SimLoop.Simulate(w, 80 / 9.0);
        Together(w, a, b, e);
        Assert.Equal((e.X - .55, e.Z), (blocker.X, blocker.Z));
    }

    [Fact]
    public void TwoExistingBookingsGiveEachPairPriorityOverGuestInvitations()
    {
        var w = Lane(9101);
        var first = Book(w);
        var second = Book(w);
        Assert.Same(second.Party, SocialStories.Appointment(w, second.A));
        SimLoop.Simulate(w, 80 / 9.0);
        Together(w, first.A, first.B, first.Party);
        Together(w, second.A, second.B, second.Party);
    }

    [Fact]
    public void GuestsFinishTheirPaidWorkFirst()
    {
        var w = Lane(8213);
        var (a, b, _) = Book(w);
        var guest = w.Agents.First(p => p.Role != "player" && p != a && p != b && Commute.Schedule(w, p)!.End > 1030);
        var site = Commute.Schedule(w, guest)!.Site;
        guest.Life!.OffDay = null;
        (guest.X, guest.Z) = (site.UseX, site.UseZ);
        Shift.BeginShift(guest, site.Id, w);
        SimLoop.Simulate(w, 1);
        Assert.Equal("shift", guest.Action?.Type);
    }

    [Fact]
    public void WalkingToYourWeddingIsEnoughEvenWithAutonomyOff()
    {
        var w = Lane(9114);
        var (a, b, e) = Book(w, true);
        Autonomy.Set(w, a, "off");
        SocialStories.Meetings(w);
        Assert.True(Actions.QueueWalk(w, a, e.X - 1, e.Z).Ok);
        SimLoop.Simulate(w, 80 / 9.0);
        Together(w, a, b, e);
        var guest = w.Agents.First(p => p != a && p != b && p.Action?.EventId == e.Id);
        Life.Relocate(w, guest, w.Households.First(h => h.Id != guest.HouseholdId).Id);
        SimLoop.Simulate(w, 1);
        Together(w, a, b, e);
    }

    [Fact]
    public void GoToItCanBeOverriddenBeforeArrival()
    {
        var w = Lane(9110);
        var (a, _, e) = Book(w, true);
        Autonomy.Set(w, a, "low");
        w.Clock.Minute = 1036;
        Assert.True(SocialStories.GoToIt(w, e.Id));
        Assert.True(Actions.QueueWalk(w, a, 26, 13).Ok);
        Assert.NotEqual(e.Id, a.Action?.EventId);
    }

    [Fact]
    public void AShowerDuringVowsMovesBothToCover()
    {
        var w = Lane(9101);
        var (a, b, e) = Book(w);
        SimLoop.Simulate(w, 52 / 9.0);
        Assert.False(e.Covered);
        SocialStories.Cover(w, e);
        while (w.Clock.Minute < 1140 && Life.BondOf(w, a.Id, b.Id)!.Union == "engaged")
            SimLoop.Simulate(w, Time.SUBSTEP);
        SimLoop.Simulate(w, 40 / 9.0);
        Together(w, a, b, e);
        Assert.InRange(double.Hypot(a.X - e.X, a.Z - e.Z), 0, e.Radius);
    }
}
