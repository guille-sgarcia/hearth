using System;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>One at a time in the bathroom while somebody showers or bathes; the others wait outside its door.</summary>
[Collection("Walk field")]
public class WashroomTests
{
    static World Lane(bool lived = true)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(11);
        Life.Ensure(w);
        w.Town!.Rhythm = lived;
        w.Clock.Minute = 11 * 60;
        foreach (var a in w.Agents) { Actions.CancelAction(w, a); a.ThinkAt = 1e9; (a.X, a.Z, a.Story) = (-60, 3 + w.Agents.IndexOf(a), 0); }
        return w;
    }
    static SimObject Piece(World w, string id) => w.Objects.Single(o => o.Id == id);
    static bool Inside(Agent a) => a.X > AshBath.X + 0.1 && a.X < 15 && a.Z > AshBath.FROM_Z && a.Z < AshBath.TO_Z;
    static void Run(World w, double seconds, System.Action? each = null)
    {
        for (double t = 0; t < seconds; t += 0.05)
        {
            var minute = Math.Floor(w.Clock.Minute);
            w.Clock.Minute += 0.05 * 1.5;
            foreach (var a in w.Agents) Actions.ProgressAction(w, a, 0.05, 0.075);
            if (Math.Floor(w.Clock.Minute) != minute) Washroom.Tick(w);
            each?.Invoke();
        }
    }

    [Theory, InlineData("ash-shower", "ash-sink"), InlineData("ash-shower", "ash-tub"), InlineData("ash-tub", "ash-toilet"), InlineData("ash-sink", "ash-shower")]
    public void WhoComesSecondWaitsBesideTheDoorAndGoesInAfter(string first, string second)
    {
        var w = Lane();
        var (one, two) = (w.Agents.Single(a => a.Id == "jonah"), w.Agents.Single(a => a.Role == "player"));
        var (washed, wanted) = (Piece(w, first), Piece(w, second));
        (one.X, one.Z) = (washed.UseX, washed.UseZ); (two.X, two.Z) = (9, 11);
        Assert.True(Actions.QueueUse(w, one, washed.Id, ObjectActions.OffersFor(washed)[0].Id).Ok);
        Assert.True(Actions.QueueUse(w, two, wanted.Id, ObjectActions.OffersFor(wanted)[0].Id).Ok);
        Assert.Contains(two.Queue!, q => q.ObjectId == wanted.Id);
        bool waited = false, both = false, used = false; var spot = default(Spot);
        Run(w, 60, () =>
        {
            var at = one.Action?.Type == "use" && one.Action.ObjectId == washed.Id;
            if (at && Inside(two)) both = true;
            if (at && two.Action == null) { waited = true; spot = new Spot(two.X, two.Z); }
            if (two.Action?.Type == "use" && two.Action.ObjectId == wanted.Id) used = true;
        });
        // (A bath is longer than a wash: whoever wants the toilet has waited long enough before it ends.)
        Assert.Equal(second == "ash-toilet", both);
        Assert.True(waited && used, $"waited {waited}, had their turn {used}");
        // Near the door, and not in the way of whoever comes out of it.
        Assert.InRange(Math.Abs(spot.X - AshBath.X), 0.3, 1.3);
        var middle = (AshBath.DOOR_FROM + AshBath.DOOR_TO) / 2;
        Assert.InRange(Math.Abs(spot.Z - middle), 0.7, 1.5);
    }

    /// <summary>"See to this need" says no less than the piece itself does: a bathroom somebody washes in is waited for.</summary>
    [Fact]
    public void ANeedSeenToWaitsForTheBathroomToo()
    {
        var w = Lane();
        var (one, two) = (w.Agents.Single(a => a.Id == "jonah"), w.Agents.Single(a => a.Role == "player"));
        var shower = Piece(w, "ash-shower");
        (one.X, one.Z) = (shower.UseX, shower.UseZ); (two.X, two.Z) = (9, 11);
        var had = Needs.MotiveLevelsOf(two);
        two.Motives = new Motives { Fun = had.Fun, Hygiene = 20, Comfort = had.Comfort };
        Assert.DoesNotContain(NeedOrder.Ways(w, two, "hygiene"), way => way.Waits);
        Assert.True(Actions.QueueUse(w, one, shower.Id, "wash-up").Ok);
        Run(w, 6);
        var ways = NeedOrder.Ways(w, two, "hygiene");
        Assert.DoesNotContain(ways, way => way.TargetId == shower.Id);
        var tub = ways.Single(way => way.TargetId == "ash-tub");
        Assert.True(tub.Waits);
        // What is free at once comes before what is waited for.
        Assert.Equal(ways.OrderBy(way => way.Waits).Select(way => way.Waits), ways.Select(way => way.Waits));
        Assert.True(NeedOrder.Send(w, two, "hygiene").Ok);
    }

    [Fact]
    public void WhoeverStandsAboutInThereGoesOut()
    {
        var w = Lane();
        var (one, two) = (w.Agents.Single(a => a.Id == "jonah"), w.Agents.Single(a => a.Role == "player"));
        var shower = Piece(w, "ash-shower");
        (one.X, one.Z) = (9, 11); (two.X, two.Z) = (13.9, 10.9);
        Assert.True(Inside(two));
        Assert.True(Actions.QueueUse(w, one, shower.Id, "wash-up").Ok);
        Run(w, 12);
        Assert.Equal("use", one.Action?.Type);
        Assert.False(Inside(two));
    }

    [Fact]
    public void ToiletAndBasinAreForTwoAtOnceAndAnOldWorldKeepsItsWays()
    {
        var w = Lane();
        var (one, two) = (w.Agents.Single(a => a.Id == "jonah"), w.Agents.Single(a => a.Role == "player"));
        (one.X, one.Z) = (9, 11);
        var asked = Actions.QueueUse(w, one, "ash-sink", ObjectActions.OffersFor(Piece(w, "ash-sink"))[0].Id);
        Assert.True(asked.Ok, asked.Reason);
        Assert.False(ObjectActions.ReservedBy(w, "ash-toilet", two.Id));
        Assert.True(ObjectActions.ReservedBy(w, "ash-shower", two.Id));
        Assert.Same(one, ObjectActions.UsedBy(w, "ash-shower", two.Id));
        w.Town!.Rhythm = false;
        Assert.False(ObjectActions.ReservedBy(w, "ash-shower", two.Id));
    }

    /// <summary>One in the shower, the player with the basin on their list and outside already.</summary>
    static (World W, Agent One, Agent Two) Waiting()
    {
        var w = Lane();
        var (one, two) = (w.Agents.Single(a => a.Id == "jonah"), w.Agents.Single(a => a.Role == "player"));
        var shower = Piece(w, "ash-shower");
        (one.X, one.Z) = (shower.UseX, shower.UseZ); (two.X, two.Z) = (9, 11);
        Assert.True(Actions.QueueUse(w, one, shower.Id, "wash-up").Ok);
        Assert.True(Actions.QueueUse(w, two, "ash-sink", ObjectActions.OffersFor(Piece(w, "ash-sink"))[0].Id).Ok);
        Run(w, 4);
        Assert.Equal("use", one.Action?.Type);
        Assert.Contains(two.Queue!, q => q.ObjectId == "ash-sink");
        return (w, one, two);
    }

    [Theory, InlineData("dies"), InlineData("is stopped"), InlineData("is gone"), InlineData("shower sold"), InlineData("basin sold"), InlineData("door built over")]
    public void NobodyWaitsForEver(string what)
    {
        var (w, one, two) = Waiting();
        switch (what)
        {
            case "dies": Passing.Die(w, one); break;
            case "is stopped": Actions.CancelAction(w, one); (one.X, one.Z) = (-60, 3); break;
            case "is gone": w.Agents.Remove(one); break;
            case "shower sold": w.Objects.Remove(Piece(w, "ash-shower")); break;
            case "basin sold": w.Objects.Remove(Piece(w, "ash-sink")); break;
            case "door built over":
                var session = new BuildingSession("cinder-lane", w.Building);
                session.Replace(BuildLife.AdoptStructure(session.Model, "ash-house", BuildLife.AshBathOn(w)));
                BuildPlayTests.Commit(w, session);
                session.Replace(session.Model with { Openings = session.Model.Openings.Where(o => o.Id != AshBath.DOOR_ID).ToList() });
                BuildPlayTests.Commit(w, session);
                break;
        }
        var used = false;
        Run(w, 40, () => used |= two.Action is { Type: "use", ObjectId: "ash-sink" });
        Assert.True(two.Queue is not { Count: > 0 }, $"still waiting: {what}");
        if (what is not ("basin sold" or "door built over")) Assert.True(used, "never had their turn");
    }

    [Fact]
    public void WhoWaitedAWholeWashForTheToiletGoesInAndAChildInArmsNeverWaits()
    {
        var (w, one, two) = Waiting();
        Assert.True(ObjectActions.ReservedBy(w, "ash-toilet", two.Id));
        two.Life ??= new();
        two.Life.Carry = "baby";
        Assert.False(ObjectActions.ReservedBy(w, "ash-toilet", two.Id));
        two.Life.Carry = null;
        two.Queue = new() { ObjectActions.ToQueued(Piece(w, "ash-toilet"), ObjectActions.OffersFor(Piece(w, "ash-toilet"))[0]) };
        two.Action = null; two.Channels = null;
        two.Queue[0].Since = Life.Now(w) - 15;
        Assert.True(ObjectActions.ReservedBy(w, "ash-toilet", two.Id));
        two.Queue[0].Since = Life.Now(w) - 17;
        Assert.False(ObjectActions.ReservedBy(w, "ash-toilet", two.Id));
        Assert.True(ObjectActions.ReservedBy(w, "ash-sink", two.Id));
    }

    [Fact]
    public void WhoWaitedLongToWashComesBeforeAnyoneNew()
    {
        var w = Lane();
        var (one, two, three) = (w.Agents.Single(a => a.Id == "jonah"), w.Agents.Single(a => a.Role == "player"), w.Agents.First(a => a.Role != "player" && a.Id != "jonah"));
        (one.X, one.Z) = (13, 11);
        Assert.True(Actions.QueueUse(w, one, "ash-sink", ObjectActions.OffersFor(Piece(w, "ash-sink"))[0].Id).Ok);
        two.Queue = new() { ObjectActions.ToQueued(Piece(w, "ash-shower"), ObjectActions.OffersFor(Piece(w, "ash-shower"))[0]) };
        two.Queue[0].Since = Life.Now(w) - 5;
        Assert.False(ObjectActions.ReservedBy(w, "ash-toilet", three.Id));
        two.Queue[0].Since = Life.Now(w) - 20;
        Assert.True(ObjectActions.ReservedBy(w, "ash-toilet", three.Id));
        two.Queue[0].Since = Life.Now(w) - 90;
        Assert.False(ObjectActions.ReservedBy(w, "ash-toilet", three.Id));
    }

    [Fact]
    public void ThreeWaitClearOfTheDoorAndAllHaveTheirTurn()
    {
        var w = Lane();
        var one = w.Agents.Single(a => a.Id == "jonah");
        var others = w.Agents.Where(a => a != one).Take(3).ToArray();
        var wants = new[] { "ash-sink", "ash-toilet", "ash-tub" };
        var shower = Piece(w, "ash-shower");
        (one.X, one.Z) = (shower.UseX, shower.UseZ);
        Assert.True(Actions.QueueUse(w, one, shower.Id, "wash-up").Ok);
        for (var i = 0; i < 3; i++)
        {
            (others[i].X, others[i].Z) = (9 + i * 0.8, 11);
            others[i].Queue = new() { ObjectActions.ToQueued(Piece(w, wants[i]), ObjectActions.OffersFor(Piece(w, wants[i]))[0]) };
        }
        Run(w, 7);
        Assert.Equal("use", one.Action?.Type);
        var middle = (AshBath.DOOR_FROM + AshBath.DOOR_TO) / 2;
        foreach (var a in others)
        {
            Assert.False(Inside(a), $"{a.Id} is inside");
            Assert.True(Math.Abs(a.Z - middle) > 0.7, $"{a.Id} stands before the door at {a.X:0.00} {a.Z:0.00}");
        }
        for (var i = 0; i < 3; i++) for (var k = 0; k < i; k++) Assert.True(Math.Abs(others[i].X - others[k].X) + Math.Abs(others[i].Z - others[k].Z) > 0.4, "two on one spot");
        // Out again and across the room, while they wait.
        Assert.True(Actions.QueueWalk(w, one, 8, 9).Ok);
        var had = new bool[3]; var outside = false;
        Run(w, 120, () =>
        {
            outside |= !Inside(one);
            for (var i = 0; i < 3; i++) had[i] |= others[i].Action is { Type: "use" } use && use.ObjectId == wants[i];
        });
        Assert.True(outside, "could not get out");
        Assert.True(had.All(h => h), string.Join(" ", had));
    }
}
