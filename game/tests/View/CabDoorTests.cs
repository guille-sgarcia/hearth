using System;
using Godot;
using Hearth.Core.Sim;
using Hearth.People;
using Xunit;

namespace Hearth.Core.Tests.View;

/// <summary>Into a car and out of it, as it is drawn: in the car's own space, where the kerb is at -X.</summary>
public class CabDoorTests
{
    /// <summary>As the model has it (art/fittings/street.py): the seat, the door's opening along the car, its outside and the top of it.</summary>
    static readonly Vector3 Seat = new(-.2462f, .3888f, .2268f);
    const float Rear = -.214f, Front = .437f, Outside = -.60f, Leaf = .651f, Pavement = .1f, Perch = .47f;

    [Theory]
    [InlineData(CabStage.In, -1.42f, 0f)]
    [InlineData(CabStage.In, -1.5f, .9f)]
    [InlineData(CabStage.In, -1.3f, -1.2f)]
    [InlineData(CabStage.Out, 0f, 0f)]
    public void NobodyJumpsAndNobodyGoesThroughTheDoor(CabStage stage, float x, float z)
    {
        var long_ = (float)(stage == CabStage.In ? Actions.GET_IN : Actions.GET_OUT);
        const float dt = 1 / 120f;
        var (at, yaw, sits, hips, floor) = CabDoor.Place(stage, 0, Seat, new Vector2(x, z), MathF.PI / 2, Perch, Pavement);
        var opened = CabDoor.Open(stage, 0);
        Assert.Equal(0, opened, 3);
        Assert.Equal(stage == CabStage.Out, sits);
        Assert.True(at.DistanceTo(stage == CabStage.In ? new Vector2(x, z) : new Vector2(Seat.X, Seat.Z)) < .001f);
        for (var t = dt; t <= long_; t += dt)
        {
            var was = (at, yaw, hips, floor, opened);
            (at, yaw, sits, hips, floor) = CabDoor.Place(stage, t, Seat, new Vector2(x, z), MathF.PI / 2, Perch, Pavement);
            opened = CabDoor.Open(stage, t);
            Assert.True(at.DistanceTo(was.at) < 4.2f * dt, $"{stage} {t:0.00}: {at.DistanceTo(was.at) / dt:0.0} m/s");
            Assert.True(MathF.Abs(CabDoor.Turn(was.yaw, yaw)) < 9 * dt, $"{stage} {t:0.00}: turns at {MathF.Abs(yaw - was.yaw) / dt:0.0} a second");
            Assert.True(MathF.Abs(hips - was.hips) < 1.5f * dt && MathF.Abs(floor - was.floor) < 1.5f * dt && MathF.Abs(opened - was.opened) < 5 * dt, $"{stage} {t:0.00}: a jump");
            // In the doorway the door stands open, and they go through between its posts, sat.
            if (at.X > Outside - .2f && at.X < Outside + .2f)
            {
                Assert.True(opened > .95f, $"{stage} {t:0.00}: the door is open {opened:0.00}");
                Assert.True(at.Y > Rear && at.Y < Front, $"{stage} {t:0.00}: goes in at {at.Y:0.00}");
                Assert.True(sits, $"{stage} {t:0.00}: stands in the doorway");
            }
            // Outside they are clear of the leaf, wherever it is on its way.
            if (at.X < Outside - .2f && opened > .3f)
            {
                var angle = CabDoor.Wide * opened;
                var hinge = new Vector2(Outside, Front);
                var along = new Vector2(-MathF.Sin(angle), -MathF.Cos(angle));
                var near = hinge + along * Math.Clamp((at - hinge).Dot(along), 0, Leaf);
                Assert.True(near.DistanceTo(at) > .17f, $"{stage} {t:0.00}: {near.DistanceTo(at):0.00} m from the door at {at}");
            }
        }
        Assert.True(CabDoor.Open(stage, long_) < .01f);
        Assert.True(at.DistanceTo(stage == CabStage.In ? new Vector2(Seat.X, Seat.Z) : CabDoor.Kerb) < .02f);
        if (stage == CabStage.In) Assert.True(MathF.Abs(yaw) < .01f && sits && MathF.Abs(hips - Seat.Y) < .001f);
    }

    [Fact]
    public void TheyStepToWhereTheSimHasThemStand()
    {
        Assert.Equal(Road.WaitZ(true) - Road.StandZ(true), -CabDoor.Kerb.X, 3);
        Assert.Equal(Road.StandZ(false) - Road.WaitZ(false), -CabDoor.Kerb.X, 3);
    }

    [Theory]
    [InlineData(.80f)]
    [InlineData(.92f)]
    [InlineData(1.02f)]
    public void ATallHeadIsUnderTheRoof(float hipsToCrown)
    {
        var hips = CabDoor.HipsFor(Seat.Y, hipsToCrown);
        Assert.InRange(hips, .29f, Seat.Y);
        // (The roof is 1.25 m up inside and 1.38 outside.)
        Assert.True(hips + hipsToCrown < 1.34f, $"the crown at {hips + hipsToCrown:0.00}");
    }
}
