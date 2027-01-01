using System;
using System.Linq;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>A lamp is switched by hand: whoever is asked walks to it first.</summary>
[Collection("Walk field")]
public class LampTests
{
    static World Lane(bool lived)
    {
        BuildLife.ResetPublished();
        var w = Worlds.CreateLane(11);
        Life.Ensure(w);
        w.Town!.Rhythm = lived;
        w.Clock.Minute = 20 * 60;
        foreach (var a in w.Agents) { Actions.CancelAction(w, a); a.ThinkAt = 1e9; (a.X, a.Z, a.Story) = (-60, 3 + w.Agents.IndexOf(a), 0); }
        return w;
    }

    [Theory, InlineData(true), InlineData(false)]
    public void WhoeverIsAskedWalksToTheLampAndThenItChanges(bool player)
    {
        var w = Lane(true);
        var who = w.Agents.First(a => (a.Role == "player") == player);
        var lamp = w.Objects.Single(o => o.Id == "ash-lamp");
        (who.X, who.Z) = (9, 11);
        var purpose = who.Needs.Purpose;
        foreach (var (offer, lit) in new[] { ("turn-off", false), ("turn-on", true) })
        {
            (who.X, who.Z) = (9, 11);
            var asked = Actions.QueueUse(w, who, lamp.Id, offer);
            Assert.True(asked.Ok, asked.Reason);
            Assert.NotEqual(lit, lamp.Lit != false);
            var changedAt = -1.0;
            for (var i = 0; i < 800; i++)
            {
                Actions.ProgressAction(w, who, 0.05, 0.075);
                if (changedAt < 0 && lamp.Lit != false == lit) changedAt = Math.Abs(who.X - lamp.X) + Math.Abs(who.Z - lamp.Z);
            }
            Assert.InRange(changedAt, 0, 1.6);
            Assert.NotEqual("use", who.Action?.Type);
            Assert.DoesNotContain(who.Queue ?? new(), q => q.ObjectId == lamp.Id);
        }
        Assert.True(who.Needs.Purpose <= purpose, "a switch is no work");
        Assert.DoesNotContain(who.Memory, m => m.Text.StartsWith("Turn"));
    }

    [Fact]
    public void AnOldWorldOrALampOutOfReachChangesAtOnce()
    {
        foreach (var lived in new[] { false, true })
        {
            var w = Lane(lived);
            var who = w.Agents.Single(a => a.Role == "player");
            var lamp = w.Objects.Single(o => o.Id == "ash-lamp");
            if (lived) lamp.Unreachable = true;
            Assert.True(Actions.QueueUse(w, who, lamp.Id, "turn-off").Ok);
            Assert.False(lamp.Lit);
        }
    }
}
