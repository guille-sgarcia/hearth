using System;
using System.Linq;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.MotionTool;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>A shower from the clothes to the towel, at any length of it: covered all the way, never through the glass, and washed in order.</summary>
public class ShowerTests
{
    static readonly float Enter = (float)ObjectActions.ENTER_SECONDS["bathe"], Exit = (float)ObjectActions.EXIT_SECONDS["bathe"];

    static ShowerWay.Moment[] Whole(float hold, string move = "wash hair")
    {
        const float dt = 1 / 120f;
        int a = (int)(Enter / dt), b = (int)(hold / dt), c = (int)(Exit / dt);
        return Enumerable.Range(0, a).Select(i => ShowerWay.At("enter", i * dt, hold))
            .Concat(Enumerable.Range(0, b).Select(i => ShowerWay.At("hold", i * dt, hold - i * dt, move)))
            .Concat(Enumerable.Range(0, c).Select(i => ShowerWay.At("exit", i * dt, 0))).ToArray();
    }

    [Theory]
    [InlineData(1.8f)]
    [InlineData(5.3f)]
    [InlineData(6f)]
    [InlineData(10.7f)]
    [InlineData(14f)]
    public void NobodyIsUnderTheWaterInTheirClothesOrOutsideInSwimwear(float hold)
    {
        var all = Whole(hold);
        Assert.Contains(all, m => m.Water);
        foreach (var m in all)
        {
            if (m.Water) { Assert.Equal(Costume.Swim, m.Wears); Assert.Equal(0, m.Door); }
            if (m.Wears == Costume.Swim) Assert.True(MathF.Abs(m.X) < 0.2f && MathF.Abs(m.Z) < 0.2f, $"in swimwear at {m.X:0.00}, {m.Z:0.00}");
        }
        Assert.Equal(Costume.Towel, all[^1].Wears);
    }

    [Theory]
    [InlineData(5.3f)]
    [InlineData(6f)]
    [InlineData(10.7f)]
    [InlineData(14f)]
    public void TheWayInAndOutIsWalkedAndNotJumped(float hold)
    {
        var all = Whole(hold);
        for (int i = 1; i < all.Length; i++)
        {
            float step = MathF.Sqrt(MathF.Pow(all[i].X - all[i - 1].X, 2) + MathF.Pow(all[i].Z - all[i - 1].Z, 2)) * 120;
            Assert.True(step < 2.4f, $"{step:0.0} m/s at {i / 120f:0.00} s");
        }
        // Between the door's posts, whichever way they go through it.
        foreach (var m in all.Where(m => MathF.Abs(m.Z - ShowerWay.HingeZ) < 0.03f)) Assert.InRange(m.X, -0.22f, 0.22f);
    }

    [Fact]
    public void AShowerIsWashedInOrderAndWhatThereIsNoTimeForIsLeftOut()
    {
        foreach (var roll in new[] { 0.1, 0.9 })
        {
            var act = Acts.ForUse("bathe", "shower", null, roll);
            Assert.True(act.InOrder);
            foreach (var seconds in new[] { 1f, 3f, 5.3f, 12f })
            {
                var share = ActPlayer.Shares(act, seconds);
                Assert.Equal(seconds, share.Sum(), 2);
                if (share.Count(s => s > 0) > 1) Assert.All(share.Where(s => s > 0), s => Assert.True(s >= 0.85f, $"{s:0.00} s of {seconds}"));
            }
            Assert.All(ActPlayer.Shares(act, 12), s => Assert.True(s > 0));
        }
    }

    [Fact]
    public void EveryStepAndGestureOfItIsThere()
    {
        for (float hold = 2; hold < 12; hold += 5)
            foreach (var gesture in Whole(hold).Select(m => m.Gesture).Distinct().Where(g => g != ""))
                Assert.False(ActClips.For(gesture).Loop, gesture);
    }

    /// <summary>The elbow at the back of the neck came out through the door.</summary>
    [Theory]
    [InlineData("jeans")] [InlineData("shirt")] [InlineData("skirt-heavy")] [InlineData("dress-slim")]
    public void NothingOfThemGoesThroughTheGlass(string look)
    {
        var wrong = new System.Collections.Generic.List<string>();
        // (A body of this test's own: the ones the classes share are posed by others at the same time.)
        var body = Hearth.People.FigureParts.Of(BodiesInMotionTests.Person(look).Person.Look).Dress();
        foreach (var move in new[] { 0.1, 0.9 }.SelectMany(roll => Acts.ForUse("bathe", "shower", null, roll).Moves).Select(m => m.Clip).Distinct())
        {
            var m = new Hearth.MotionTool.Mannequin(body); var script = Hearth.People.MotionScript.Find("do " + move); var most = new float[4];
            var (yaw, x, z) = ShowerWay.Room(move); var turn = new Godot.Basis(Godot.Vector3.Up, yaw);
            for (int f = 0; f < 60 * 7; f++)
            {
                m.StepBody(script, f / 60f, 1 / 60f); if (f < 60) continue;
                var g = m.Puppet.Posing.Frames(); var world = m.Puppet.Skeleton;
                foreach (int b in new[] { Hearth.People.Bone.ForeL, Hearth.People.Bone.ForeR, Hearth.People.Bone.HandL, Hearth.People.Bone.HandR, Hearth.People.Bone.Head })
                {
                    var at = turn * (world * g[b].Origin) + new Godot.Vector3(x, 0, z);
                    most[0] = MathF.Max(most[0], at.X); most[1] = MathF.Max(most[1], -at.X); most[2] = MathF.Max(most[2], at.Z); most[3] = MathF.Max(most[3], -at.Z);
                }
            }
            if (most.Max() > 0.37f) wrong.Add($"{move}: right {most[0]:0.00} left {most[1]:0.00} door {most[2]:0.00} wall {most[3]:0.00}");
        }
        Assert.True(wrong.Count == 0, look + " " + string.Join("; ", wrong));
    }
}
