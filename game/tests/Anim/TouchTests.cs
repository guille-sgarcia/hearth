using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>Touch: who may, that every touch has two bodies' worth of drawing, and that the hands and the lips really arrive, on any two builds.</summary>
public class TouchTests
{
    [Fact]
    public void EveryTouchIsDrawnAndNamesFacesThereAre()
    {
        foreach (var kind in Touches.ALL) Assert.NotNull(PairActs.For(kind));
        Assert.Equal(Touches.ALL.Length, PairActs.All.Count);
        foreach (var act in PairActs.All.Values)
            foreach (var part in new[] { act.Lead, act.Other })
                foreach (var face in new[] { part.Face, part.Before, part.After }) Assert.NotNull(ActFaces.For(face));
    }

    static World Lane() { var world = Worlds.CreateLane(7); Life.Ensure(world); return world; }
    static Agent Who(World w, string id) => w.Agents.First((a) => a.Id == id);
    /// <summary>Two grown people of an age who are not family.</summary>
    static (Agent, Agent) Two(World w) => (from a in w.Agents from b in w.Agents where string.CompareOrdinal(a.Id, b.Id) < 0 && Grown.Fits(Aging.YearsOf(a), Aging.YearsOf(b)) && !SocialModel.IsKin(w, a.Id, b.Id) select (a, b)).First();

    [Fact]
    public void RomanceIsForGrownPeopleAndNoGrownPersonShovesAChild()
    {
        var world = Lane();
        var (mira, jonah) = Two(world); var tess = world.Agents.First((a) => a != mira && a != jonah);
        foreach (var kind in new[] { Touches.KISS, Touches.HOLD_HANDS, Touches.CUDDLE }) { Assert.True(Touches.IsRomantic(kind)); Assert.True(Touches.Allows(world, mira, jonah, kind)); }
        jonah.Life!.Stage = "teen";
        foreach (var kind in new[] { Touches.KISS, Touches.HOLD_HANDS, Touches.CUDDLE }) { Assert.False(Touches.Allows(world, mira, jonah, kind)); Assert.False(Touches.Allows(world, jonah, mira, kind)); }
        Assert.False(Touches.Allows(world, mira, jonah, Touches.SHOVE));
        Assert.False(Touches.Allows(world, jonah, tess, Touches.SHOVE));
        Assert.True(Touches.Allows(world, mira, jonah, Touches.HUG));
        Assert.False(Touches.Allows(world, mira, tess, Touches.PICK_UP));
    }

    /// <summary>Even with a kiss staged and the tone set, a teenager is in none; the same two grown, both sides agree who leads and when.</summary>
    [Fact]
    public void AKissIsReadFromTheSceneAndOnlyBetweenGrownPeople()
    {
        var world = Lane();
        var (mira, jonah) = Two(world);
        world.Society.Groups.Clear();
        world.Society.Groups.Add(new Conversation { Id = "g", MemberIds = new() { mira.Id, jonah.Id }, StartedBy = jonah.Id, Tone = "fond" });
        Reactions.Stage(world, "kiss", jonah, mira);
        Touching a = Touches.Of(world, mira)!, b = Touches.Of(world, jonah)!;
        Assert.Equal(Touches.KISS, a.Kind); Assert.Equal(Touches.KISS, b.Kind);
        Assert.Equal(a.Stamp, b.Stamp); Assert.True(b.Leads); Assert.False(a.Leads);
        jonah.Life!.Stage = "teen";
        Assert.Null(Touches.Of(world, mira)); Assert.Null(Touches.Of(world, jonah));
    }

    [Fact]
    public void ReadingATouchChangesNothing()
    {
        var world = Lane();
        world.Society.Groups.Clear();
        SocialModel.EnsureSociety(world);
        int rows = world.Society.Feelings.Count;
        world.Society.Groups.Add(new Conversation { Id = "g", MemberIds = new() { "hugo", "mira" }, Tone = "kind" });
        Assert.Null(Touches.Of(world, Who(world, "hugo")));
        Assert.Equal(rows, world.Society.Feelings.Count);
    }

    /// <summary>Two bodies through a touch as the view plays it, without the engine.</summary>
    static (Puppet A, Puppet B, Touch T) Play(string kind, string one, string two, float until, Action<Puppet, Puppet, Touch>? each = null)
    {
        Puppet Make(string look)
        {
            var parts = BodiesInMotionTests.Person(look); var body = new Puppet();
            body.Wear(parts.Posing, parts.Person.Plan, new Animator(parts.Posing, parts.Person.Plan, 3));
            return body;
        }
        Puppet a = Make(one), b = Make(two);
        var act = PairActs.For(kind)!;
        var touch = new Touch(act, a, b);
        Vector2 ha = new(-0.55f, 0), hb = new(0.55f, 0);
        for (float t = 0; t < until; t += 1 / 60f)
        {
            touch.Step(1 / 60f);
            foreach (var (p, home, yaw, other) in new[] { (a, ha, MathF.PI / 2, hb), (b, hb, -MathF.PI / 2, ha) })
            {
                var (at, turn) = touch.Place(p, home, yaw, other);
                p.MoveTo(at.X, at.Y, turn);
                p.Step(1 / 60f);
            }
            each?.Invoke(a, b, touch);
        }
        return (a, b, touch);
    }

    static Vector3 Lips(Puppet p) => p.Skeleton * (p.Posing.Frames()[Bone.Head] * (p.Posing.Mouth - p.Plan.Joints[Bone.Head]));

    [Theory]
    [InlineData("jeans", "shirt")]
    [InlineData("shirt", "dress-slim")]
    [InlineData("skirt-heavy", "shirt")]
    public void LipsMeetInAKiss(string one, string two)
    {
        var (a, b, _) = Play("kiss", one, two, 2.6f);
        float apart = (Lips(a) - Lips(b)).Length();
        Assert.True(apart < 0.045f, $"{one} and {two}: the lips are {apart * 1000:0} mm apart ({Lips(a) - Lips(b)}; fronts {a.Plan.Marks.BellyFront * a.Plan.Marks.Scale:0.00}, {b.Plan.Marks.BellyFront * b.Plan.Marks.Scale:0.00}; roots {(a.Root.Origin - b.Root.Origin).Length():0.00})");
    }

    [Theory]
    [InlineData("jeans", "shirt")]
    [InlineData("skirt-heavy", "dress-slim")]
    public void HandsMeetInAHighFive(string one, string two)
    {
        var act = PairActs.For("high five")!; float best = 9;
        Play("high five", one, two, act.In + 0.32f, (a, b, _) =>
        {
            Vector3 Palm(Puppet p) => p.Skeleton * (p.Posing.Frames()[Bone.HandR] * ((p.Plan.Joints[Bone.HandR] - p.Plan.Joints[Bone.ForeR]).Normalized() * 0.075f));
            best = MathF.Min(best, (Palm(a) - Palm(b)).Length());
        });
        Assert.True(best < 0.085f, $"the palms came no nearer than {best * 1000:0} mm");
    }

    [Fact]
    public void BodiesInAHugStandCloseAndNeitherIsInTheOther()
    {
        var (a, b, _) = Play("hug", "jeans", "shirt", 1.8f);
        float apart = (a.Root.Origin - b.Root.Origin).Length();
        Assert.InRange(apart, 0.2f, 0.5f);
        // Their arms are round each other: each one's wrists are past the other's middle.
        foreach (var (p, q) in new[] { (a, b), (b, a) })
        {
            var way = (q.Root.Origin - p.Root.Origin).Normalized();
            foreach (int hand in new[] { Bone.HandL, Bone.HandR }) Assert.True((p.Skeleton * p.Posing.Frames()[hand].Origin - q.Root.Origin).Dot(way) > -0.03f, "a hand did not get round");
        }
    }
}
