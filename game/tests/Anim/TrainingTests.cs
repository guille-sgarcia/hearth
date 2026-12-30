using System;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.MotionTool;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>Training: the feet on the pedals and with the belt, the body off the ground at the bar, the hands on the iron.</summary>
public class TrainingTests
{
    static readonly string[] Moves = ["treadmill walk", "treadmill run", "bike", "bench press", "dumbbells", "pull ups", "punch bag", "yoga", "stretch down"];

    static readonly System.Collections.Generic.Dictionary<string, FigureParts> Bodies = new();
    /// <summary>A body only these tests move: the ones the classes share are posed by others at the same time.</summary>
    static FigureParts Own(string look) => Bodies.TryGetValue(look, out var body) ? body : Bodies[look] = FigureParts.Of(BodiesInMotionTests.Person(look).Person.Look).Dress();

    [Fact]
    public void EveryWayOfTrainingHasItsClipAStationAndABeginnerWhereItMatters()
    {
        foreach (var move in Moves)
        {
            Assert.Equal(move, Acts.ForUse(move, "anything").Id);
            Assert.NotNull(Station.Of(move));
            Assert.True(ActClips.For(move).Loop);
        }
        Assert.Equal("pull ups, new", ActClips.For("pull ups", 0).Name);
        Assert.Equal("pull ups", ActClips.For("pull ups", 0.8f).Name);
        Assert.Equal("stretch down", ActClips.For("stretch down", 0).Name);
    }

    static Mannequin Playing(string look, string script, float seconds)
    {
        var m = new Mannequin(Own(look)); var made = MotionScript.Find("do " + script);
        for (int f = 0; f < seconds * 60; f++) m.StepBody(made, f / 60f, 1 / 60f);
        return m;
    }

    /// <summary>A foot that is down goes back with the belt: neither skating over it nor held against it.</summary>
    [Theory]
    [InlineData("jeans", "treadmill walk")]
    [InlineData("shirt", "treadmill walk")]
    [InlineData("jeans", "treadmill run")]
    public void AFootOnTheBeltGoesWithIt(string look, string move)
    {
        var m = new Mannequin(Own(look)); var p = m.Puppet; var script = MotionScript.At(Acts.ById(move), move, 9);
        float worst = 0; int down = 0; var was = new Vector3[2];
        for (int f = 0; f < 9 * 60; f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            var g = p.Posing.Frames(); var world = p.Skeleton;
            for (int s = 0; s < 2; s++)
            {
                var at = world * g[s == 0 ? Bone.FootL : Bone.FootR].Origin;
                // (The middle of a stance: ankle low now and a frame ago, once the belt has its speed.)
                if (f > 5 * 60 && at.Y < 0.115f && was[s].Y < 0.115f) { worst = MathF.Max(worst, MathF.Abs((at.Z - was[s].Z) * 60 + p.Anim.Acts.Belt)); down++; }
                was[s] = at;
            }
        }
        Assert.True(p.Anim.Acts.Belt > 1, $"the belt stands at {p.Anim.Acts.Belt:0.0} m/s");
        Assert.True(down > 20, $"a foot was down in only {down} frames");
        // (Coming down it is brought to the belt's speed in a few frames.)
        Assert.True(worst < 0.15f + 0.2f * p.Anim.Acts.Belt, $"{look} {move}: a foot slips over the belt at {worst:0.00} m/s");
        Assert.True(MathF.Abs(p.Root.Origin.Z) < 0.01f, "they ran off the belt");
    }

    [Theory]
    [InlineData("jeans")]
    [InlineData("shirt")]
    [InlineData("skirt-heavy")]
    public void NobodyHangingFromTheBarTouchesTheFloor(string look)
    {
        var p = Playing(look, "pull ups", 3).Puppet; var g = p.Posing.Frames();
        foreach (var foot in new[] { Bone.FootL, Bone.FootR }) Assert.True((p.Skeleton * g[foot].Origin).Y > 0.2f);
    }

    [Fact]
    public void ABodyOnABenchLiesOnItWithItsFeetOnTheFloor()
    {
        var p = Playing("jeans", "bench press", 3).Puppet; var g = p.Posing.Frames(); var world = p.Skeleton;
        float hips = (world * g[Bone.Hips].Origin).Y, chest = (world * g[Bone.Chest].Origin).Y;
        Assert.InRange(hips, 0.48f, 0.66f); Assert.InRange(chest, 0.46f, 0.68f);
        foreach (var foot in new[] { Bone.FootL, Bone.FootR }) Assert.InRange((world * g[foot].Origin).Y, 0.04f, 0.13f);
    }

    /// <summary>At the moment a blow lands the wrist is where the leather is, on anyone; the guard between is only about there.</summary>
    [Theory]
    [InlineData("jeans")]
    [InlineData("shirt")]
    [InlineData("skirt-heavy")]
    [InlineData("dress-slim")]
    public void EveryBlowLandsOnTheBagAndEveryBarIsHeld(string look)
    {
        var parts = Own(look);
        var blows = Contact.Stops(parts, MotionScript.Find("do punch bag"), "punch bag").Where(s => ActClips.BLOWS.Any(b => MathF.Abs(b.At - s.T) < 0.001f)).ToArray();
        Assert.Equal(4, blows.Length);
        Assert.All(blows, b => Assert.True(b.Off < 0.02f, $"{look}: a blow at {b.T:0.00} is {b.Off * 1000:0} mm off"));
        Assert.All(Contact.Stops(parts, MotionScript.Find("do bench press"), "bench press"), b => Assert.True(b.Off < 0.02f, $"{look}: the bar at {b.T:0.00} is {b.Off * 1000:0} mm off"));
    }
}
