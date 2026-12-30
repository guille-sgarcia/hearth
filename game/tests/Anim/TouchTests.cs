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

    /// <summary>Hands held go on for as long as the sim has them at that, and not a moment into something else: another kind, the same again on a new stamp, someone else.</summary>
    [Theory]
    [InlineData("kiss", 7, "b")]
    [InlineData("hold hands", 8, "b")]
    [InlineData("hold hands", 7, "c")]
    public void AHeldTouchLetsGoWhenSomethingElseIsAsked(string kind, double stamp, string with)
    {
        Touch Held(out Puppet a, out Puppet b)
        {
            var made = Play("hold hands", "jeans", "shirt", 0.5f); (a, b) = (made.A, made.B);
            made.T.Release();
            return new Touch(PairActs.For("hold hands")!, a, b) { Asked = ("hold hands", 7) };
        }
        void Run(Touch t, Puppet a, Puppet b, float seconds, Touching now)
        {
            for (float u = 0; u < seconds && !t.Done; u += 1 / 60f)
            {
                t.Step(1 / 60f, t.Wanted(now, "b"));
                foreach (var (p, home, yaw, other) in new[] { (a, new Vector2(-0.55f, 0), MathF.PI / 2, new Vector2(0.55f, 0)), (b, new Vector2(0.55f, 0), -MathF.PI / 2, new Vector2(-0.55f, 0)) })
                { var (at, turn) = t.Place(p, home, yaw, other); p.MoveTo(at.X, at.Y, turn); p.Step(1 / 60f); }
            }
        }
        var touch = Held(out var a, out var b);
        var same = new Touching("hold hands", "b", true, 7);
        Run(touch, a, b, 20, same);
        Assert.False(touch.Done); Assert.False(touch.Leaving);
        Assert.False(touch.Wanted(new Touching(kind, with, true, stamp), "b"));
        Run(touch, a, b, 0.4f, new Touching(kind, with, true, stamp));
        Assert.True(touch.Leaving, "still held");
        Run(touch, a, b, 1.5f, new Touching(kind, with, true, stamp));
        Assert.True(touch.Done);
    }

    /// <summary>From hands held straight into a kiss: neither body jumps, and nobody goes back to where they came from on the way.</summary>
    [Fact]
    public void OneTouchPassesIntoAnother()
    {
        var (a, b, first) = Play("hold hands", "jeans", "shirt", 3);
        var touch = first; Vector3 wasA = a.Root.Origin, wasB = b.Root.Origin, handA = Hand(a);
        Vector3 Hand(Puppet p) => p.Skeleton * p.Posing.Frames()[Bone.HandL].Origin;
        float most = 0, jump = 0, apart = (wasA - wasB).Length(); first.End();
        for (int i = 0; i < 150; i++)
        {
            touch.Step(1 / 60f);
            if (touch == first && first.Leaving) { touch = new Touch(PairActs.For("kiss")!, a, b, first); Assert.Same(touch, a.Touch); }
            foreach (var (p, home, yaw, other) in new[] { (a, new Vector2(-0.55f, 0), MathF.PI / 2, new Vector2(0.55f, 0)), (b, new Vector2(0.55f, 0), -MathF.PI / 2, new Vector2(-0.55f, 0)) })
            { var (at, turn) = touch.Place(p, home, yaw, other); p.MoveTo(at.X, at.Y, turn); p.Step(1 / 60f); }
            most = MathF.Max(most, (a.Root.Origin - b.Root.Origin).Length()); jump = MathF.Max(jump, MathF.Max((a.Root.Origin - wasA).Length(), (Hand(a) - handA).Length()));
            (wasA, wasB, handA) = (a.Root.Origin, b.Root.Origin, Hand(a));
        }
        Assert.NotSame(first, touch);
        Assert.True(most < apart + 0.08f, $"they went {most - apart:0.00} m apart between the two");
        Assert.True(jump < 0.075f, $"something moved {jump * 1000:0} mm in a frame");
        Assert.True((Lips(a) - Lips(b)).Length() < 0.05f, "no kiss came of it");
    }

    /// <summary>Through every standing touch a shoe that is on the ground stays on its spot, and no two shoes are in each other once they are together.</summary>
    [Theory]
    [InlineData("hug", "jeans", "shirt")]
    [InlineData("hug", "skirt-heavy", "shirt")]
    [InlineData("long hug", "jeans", "shirt")]
    [InlineData("kiss", "jeans", "shirt")]
    [InlineData("kiss", "shirt", "dress-slim")]
    [InlineData("comfort", "jeans", "shirt")]
    [InlineData("hold hands", "jeans", "shirt")]
    [InlineData("dance", "jeans", "shirt")]
    [InlineData("dance", "skirt-heavy", "dress-slim")]
    [InlineData("high five", "jeans", "shirt")]
    [InlineData("shove", "jeans", "shirt")]
    public void FeetStandWhereTheyAreAndShoesAreNotInEachOther(string kind, string one, string two)
    {
        var act = PairActs.For(kind)!; Vector3?[] was = new Vector3?[4]; float slid = 0, crossed = 0; string when = "";
        Play(kind, one, two, act.In + act.Seconds + act.Out + 0.5f, (a, b, t) =>
        {
            if (t.Time < 0.1f) return;
            var feet = new[] { (a, 1), (a, -1), (b, 1), (b, -1) };
            for (int i = 0; i < 4; i++)
            {
                var (p, side) = feet[i]; var f = p.Skeleton * p.Posing.Frames()[side > 0 ? Bone.FootL : Bone.FootR];
                float low = p.Posing.Lowest(side > 0 ? p.Posing.Sets!.SoleL : p.Posing.Sets!.SoleR).Y * p.Plan.Marks.Scale + p.Lift;
                // (The ball of the foot: what stays put when a heel comes up.)
                var ball = f.Origin + f.Basis.Z.Normalized() * (0.1f * p.Plan.Marks.Scale); ball.Y = 0;
                if (was[i] is { } from && low < 0.004f && (ball - from).Length() > slid) { slid = (ball - from).Length(); when = $"{t.Time:0.00}"; }
                was[i] = low < 0.004f ? ball : null;
            }
            if (t.Time < act.In + 0.5f || t.Time > act.In + act.Seconds) return;
            foreach (int x in new[] { 1, -1 }) foreach (int y in new[] { 1, -1 }) crossed = MathF.Max(crossed, Into(a, x, b, y));
        });
        Assert.True(slid < 0.007f, $"{kind}: a standing foot went {slid * 1000:0.0} mm in a frame, at {when} s");
        Assert.True(crossed < 0.02f, $"{kind}: a shoe is {crossed * 1000:0} mm into another");
    }

    /// <summary>How far one sole is into another (metres), as two rounded bars from heel to toe.</summary>
    static float Into(Puppet a, int x, Puppet b, int y)
    {
        (Vector2 Heel, Vector2 Toe, float Half) Bar(Puppet p, int side)
        {
            var set = side > 0 ? p.Posing.Sets!.SoleL : p.Posing.Sets!.SoleR; var f = p.Skeleton * p.Posing.Frames()[side > 0 ? Bone.FootL : Bone.FootR]; var j = p.Plan.Joints[side > 0 ? Bone.FootL : Bone.FootR];
            float back = 9, front = -9, l = 9, r = -9;
            foreach (var v in set.Points) { var d = v - j; back = MathF.Min(back, d.Z); front = MathF.Max(front, d.Z); l = MathF.Min(l, d.X); r = MathF.Max(r, d.X); }
            float half = (r - l) / 2, mid = (l + r) / 2;
            Vector2 At(float z) { var q = f * new Vector3(mid, 0, z); return new Vector2(q.X, q.Z); }
            return (At(back + half), At(front - half), half * p.Plan.Marks.Scale);
        }
        var (p1, p2, h1) = Bar(a, x); var (q1, q2, h2) = Bar(b, y);
        float near = 9;
        for (int i = 0; i <= 12; i++) near = MathF.Min(near, p1.Lerp(p2, i / 12f).DistanceTo(Geometry2DClosest(p1.Lerp(p2, i / 12f), q1, q2)));
        return h1 + h2 - near;
    }
    static Vector2 Geometry2DClosest(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; return a + d * Math.Clamp((p - a).Dot(d) / d.LengthSquared(), 0, 1); }

    /// <summary>In a kiss nobody sits down into it: the taller bends the back and the neck, and the legs stay all but straight.</summary>
    [Theory]
    [InlineData("jeans", "shirt")]
    [InlineData("shirt", "jeans")]
    [InlineData("shirt", "dress-slim")]
    [InlineData("dress-slim", "skirt-heavy")]
    public void NobodySquatsInAKiss(string one, string two)
    {
        var (a, b, _) = Play("kiss", one, two, 2.6f);
        foreach (var p in new[] { a, b })
        {
            var g = p.Posing.Frames(); Vector3 hip = g[Bone.LegL].Origin, knee = g[Bone.ShinL].Origin, foot = g[Bone.FootL].Origin;
            float bend = (knee - hip).AngleTo(foot - knee) * 180 / MathF.PI;
            Assert.True(bend < 32, $"a knee is bent {bend:0} degrees");
        }
    }

    /// <summary>Two in a touch are two: they do not come in together to the frame, nor wear one face all through.</summary>
    [Theory]
    [InlineData("hug")] [InlineData("long hug")] [InlineData("kiss")] [InlineData("comfort")] [InlineData("hold hands")] [InlineData("dance")]
    public void EachHasTheirOwnFaceAndTheirOwnTime(string kind)
    {
        var act = PairActs.For(kind)!; int same = 0, all = 0; bool open = false;
        Play(kind, "jeans", "shirt", act.In + act.Seconds, (a, b, t) =>
        {
            if (t.Time < act.In) return;
            all++; var (fa, la) = t.Mien(a); var (fb, lb) = t.Mien(b);
            if (fa == fb) same++;
            if (ActFaces.For(fa)!.Value.Lids < 0.5f || ActFaces.For(fb)!.Value.Lids < 0.5f) open = true;
        });
        Assert.True(same < all * 0.5f, $"the same face for {100 * same / all} per cent of it");
        Assert.True(open);
        Assert.True(act.Lead.Late != act.Other.Late || kind == "hold hands");
        foreach (var part in new[] { act.Lead, act.Other }) foreach (var beat in part.Beats) Assert.NotNull(ActFaces.For(beat.Face));
    }

    /// <summary>At their own wedding the two are hand in hand, kiss when they are married, and dance after; nobody else is in it, and a boy or girl never.</summary>
    [Fact]
    public void TheTwoAtTheirWeddingAreAtItWithEveryoneThere()
    {
        var world = Lane(); var (a, b) = Two(world); world.Society.Groups.Clear();
        Life.Couple(world, a, b, "partners");
        var party = Happenings.HostGathering(world, a.Id, "wedding", "Wedding", world.Clock.Day, world.Clock.Minute, world.Clock.Minute + 120, "cinder-green", world.Agents.Select((x) => x.Id))!;
        var bond = Life.BondOf(world, a.Id, b.Id)!; (bond.Union, bond.MeetingId) = ("engaged", party.Id);
        foreach (var one in world.Agents) { one.Action = new Hearth.Core.Sim.Action { Type = "linger", EventId = party.Id }; (one.X, one.Z) = (party.X + (one == a ? -0.5 : one == b ? 0.5 : 2), party.Z); }
        Assert.Equal(Touches.HOLD_HANDS, Touches.Of(world, a)!.Kind); Assert.Equal(b.Id, Touches.Of(world, a)!.With);
        bond.Union = "married"; Assert.Equal(Touches.DANCE, Touches.Of(world, b)!.Kind);
        Reactions.Stage(world, "married", a, b); Assert.Equal(Touches.KISS, Touches.Of(world, a)!.Kind);
        Assert.True(Touches.Of(world, a)!.Leads ^ Touches.Of(world, b)!.Leads); Assert.Equal(Touches.Of(world, a)!.Stamp, Touches.Of(world, b)!.Stamp);
        foreach (var guest in world.Agents) if (guest != a && guest != b) Assert.Null(Touches.Of(world, guest));
        b.Life!.Stage = "teen"; Assert.Null(Touches.Of(world, a));
    }

    /// <summary>A palm held up or laid flat has its fingers straight on from it, not bent over at the first joint.</summary>
    [Fact]
    public void AFlatHandIsFlat()
    {
        var person = BodiesInMotionTests.Person("jeans").Person; var P = person.Human.Positions; var j = person.Plan.Joints;
        foreach (int side in new[] { 1, -1 })
        {
            int bone = side > 0 ? Bone.HandL : Bone.HandR;
            var along = (j[bone] - j[bone - 1]).Normalized(); var palm = new Vector3(-side, -0.17f, 0.06f); palm = (palm - along * palm.Dot(along)).Normalized();
            float Tips(bool straight)
            {
                var d = HumanMorph.HandDeltas(person.Human.Asset, "flat", side > 0 ? "L" : "R"); if (straight) HumanMorph.Straighten(person, d, side);
                var over = new List<float>();
                for (int v = 0; v < person.Human.Asset.Welded; v++)
                {
                    if (person.Major[v] != bone) continue;
                    var p = new Vector3(P[v * 3] + d[v * 3], P[v * 3 + 1] + d[v * 3 + 1], P[v * 3 + 2] + d[v * 3 + 2]) - j[bone];
                    if (p.Dot(along) > 0.145f) over.Add(p.Dot(palm));
                }
                return over.Average();
            }
            Assert.True(Tips(false) > 0.045f); Assert.InRange(Tips(true), 0.005f, 0.028f);
        }
    }
}
