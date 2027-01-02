using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Anim;
using Hearth.MotionTool;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>
/// The tallest there is with the shortest, either way round, and a child up on an arm: another pose where the usual one is out of reach,
/// never one stretched to it. Two dressed bodies (tools/motion, <c>pairs</c>).
/// </summary>
public class PairHeightTests
{
    static Pairs At(string kind, string one, string two, float until) { BodiesInMotionTests.Person("jeans"); var run = new Pairs(kind, one, two); while (run.Time < until) run.Step(); run.Skin(); return run; }

    /// <summary>Hands held are palm to palm: beside someone much shorter they hung past each other in the air.</summary>
    [Theory]
    [InlineData("tall", "short")] [InlineData("short", "tall")] [InlineData("tallw", "shortm")] [InlineData("soren", "mira")] [InlineData("heavy", "short")]
    public void HeldHandsMeet(string one, string two)
    {
        var run = At("hold hands", one, two, 2.4f);
        foreach (int side in new[] { 1, -1 })
        {
            float apart = (Pairs.Palm(run.A.Puppet, side) - Pairs.Palm(run.B.Puppet, -side)).Length() * 1000;
            Assert.True(apart < 55, $"{one}/{two}: the palms are {apart:0} mm apart");
        }
    }

    /// <summary>A kiss, on the lips or, where those are out of reach, on the forehead: both stand on the ground, and nobody is in the other's face.</summary>
    [Theory]
    [InlineData("tall", "short")] [InlineData("short", "tall")] [InlineData("tallw", "shortm")] [InlineData("shortm", "tallw")] [InlineData("soren", "mira")]
    public void AKissLiftsNobodyOffTheGround(string one, string two)
    {
        var run = At("kiss", one, two, 1.2f); float up = 0, still = 0;
        while (run.Time < 2.8f)
        {
            // (Taking a small step a foot is up, and for a moment the other with it.)
            run.Step(); float off = MathF.Max(Pairs.OffGround(run.A.Puppet), Pairs.OffGround(run.B.Puppet));
            up = MathF.Max(up, off); if (run.Time > 2.2f) still = MathF.Max(still, off);
        }
        run.Skin();
        float apart = (run.Touch.Kissed(0) - run.Touch.Kissed(1)).Length() * 1000;
        Assert.True(up < 0.028f && still < 0.004f, $"{one}/{two}: {up * 1000:0} mm off the ground on the way, {still * 1000:0} in it");
        Assert.True(apart < 45, $"{one}/{two}: {apart:0} mm between them");
        Assert.True(MathF.Max(Pairs.Knee(run.A.Puppet), Pairs.Knee(run.B.Puppet)) < 40, $"{one}/{two}: knees bent {Pairs.Knee(run.A.Puppet):0} and {Pairs.Knee(run.B.Puppet):0} degrees");
        Assert.Equal(one is "tall" or "short", run.Touch.Brow);
        foreach (var (a, b) in new[] { (run.A, run.B), (run.B, run.A) })
            Assert.True(run.Inside(a, b).GetValueOrDefault("body").Deep < 24, $"{one}/{two}: {run.Measure()}");
    }

    /// <summary>
    /// No hand and no foot is somewhere else in the next frame: not as a touch begins, not as it ends, and not when it is asked to end or is dropped, whenever
    /// that is. (At the end of a hug one hand went 240 mm in a frame, a hug broken off 600, a cuddle over a metre.) A palm that is
    /// clapped or shoves is on its way at six metres a second; nothing else is.
    /// </summary>
    [Theory]
    [InlineData("hug")] [InlineData("long hug")] [InlineData("kiss")] [InlineData("comfort")] [InlineData("hold hands")] [InlineData("dance")] [InlineData("cuddle")] [InlineData("high five")] [InlineData("pick up")] [InlineData("shove")]
    public void NoHandAndNoFootLeaps(string kind)
    {
        BodiesInMotionTests.Person("jeans"); var act = PairActs.For(kind)!; bool sharp = act.Lead.Hands.Concat(act.Other.Hands).Any(h => h.Sharp);
        float most = sharp ? 0.140f : 0.110f, jolt = sharp ? 0.120f : 0.100f, whole = act.In + MathF.Min(act.Seconds, 2.2f) + act.Out; var bad = new List<string>();
        (string, string)[] pairs = kind == "pick up" ? [("soren", "pia"), ("tall", "boy")] : [("soren", "mira"), ("short", "tall"), ("tallw", "shortm")];
        for (int i = 0; i < pairs.Length; i++)
        {
            var (one, two) = pairs[i];
            void Try(Pairs.Ending how, float at) { var q = Pairs.Quickest(kind, one, two, how, at); if (q.Far > most || q.Jolt > jolt) bad.Add($"{kind} {one}/{two} {how} {at:0.0} s: {q.Far * 1000:0} mm in a frame ({q.What}), {q.Jolt * 1000:0} mm off the way it went ({q.Where})"); }
            Try(Pairs.Ending.Own, 0);
            // (Each pair at moments of its own: together every fifteenth of a second.)
            for (float at = 0.07f * (i + 1); at < whole; at += 0.2f) { Try(Pairs.Ending.Asked, at); Try(Pairs.Ending.Dropped, at); }
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>
    /// A touch is the same on a slow computer: at sixty, thirty, twenty and fifteen frames a second, at uneven ones, and for those far off, who are posed only
    /// thirty times a second, each hand is where it is at two hundred and forty. (What eases a touch that breaks off took ordinary movement for a break there: at
    /// thirty a hand was 700 mm from where it belonged, and a high five missed.)
    /// </summary>
    [Theory]
    [InlineData("hug")] [InlineData("long hug")] [InlineData("kiss")] [InlineData("comfort")] [InlineData("hold hands")] [InlineData("dance")] [InlineData("cuddle")] [InlineData("high five")] [InlineData("pick up")] [InlineData("shove")]
    public void ATouchIsTheSameAtAnyFrameRate(string kind)
    {
        BodiesInMotionTests.Person("jeans"); var act = PairActs.For(kind)!; float whole = act.In + MathF.Min(act.Seconds, 3) + act.Out; var bad = new List<string>();
        foreach (var (one, two) in kind == "pick up" ? new[] { ("soren", "pia") } : new[] { ("soren", "mira"), ("short", "tall") })
            foreach (var (rate, name) in Pairs.Rates.Select(r => (r.Long, r.Name)))
                foreach (var (how, at) in new[] { (Pairs.Ending.Own, 0f), (Pairs.Ending.Asked, 0.5f * whole), (Pairs.Ending.Dropped, 0.5f * whole) })
                {
                    // (Called off somewhere in a fifth of a second that nobody saw, it is called off later than at the other rates.)
                    if (name == "a long one" && how != Pairs.Ending.Own) continue;
                    // (A hug's hand comes to lie where the arm just reaches, which is not to the centimetre the same twice.)
                    float longest = name == "far off" ? 0.03f : Enumerable.Range(0, 11).Max(rate), most = 0.06f + 1.3f * longest + (kind == "hug" ? 0.045f : 0);
                    if (kind == "high five" && how == Pairs.Ending.Own && longest < 0.1f) most = 0.03f + 0.6f * longest;
                    var apart = Pairs.Apart(kind, one, two, rate, how, at, name == "far off" ? 0.03f : 0);
                    if (apart.Hands > most) bad.Add($"{kind} {one}/{two} {how} at {name}: {apart.Hands * 1000:0} mm off, at most {most * 1000:0} ({apart.What})");
                }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>
    /// A foot in the air when the place it was going to changes (let go of in the middle of a step) comes down by a way a foot can go: it was 60 to 75 mm further
    /// on in a 240th of a second, where its own step is some twenty.
    /// </summary>
    [Theory]
    [InlineData("hug")] [InlineData("kiss")] [InlineData("dance")]
    public void AFootInTheAirDoesNotLeap(string kind)
    {
        BodiesInMotionTests.Person("jeans"); var bad = new List<string>();
        foreach (var (one, two) in new[] { ("soren", "mira"), ("short", "tall") }) foreach (var how in new[] { Pairs.Ending.Asked, Pairs.Ending.Dropped })
            for (float at = 0.22f; at < 1.9f; at += 0.04f) { var q = Pairs.Quickest(kind, one, two, how, at, 1 / 240f, feet: true); if (q.Far > 0.048f) bad.Add($"{kind} {one}/{two} {how} {at:0.00} s: {q.Far * 1000:0} mm ({q.What})"); }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>
    /// Let go of with an order to sit or to lie down in the same frame, nobody's legs swing out from under them: down on their heels for a child, a foot went 480 mm in a
    /// frame. (Lying down by itself takes a tall one's foot 99 mm.)
    /// </summary>
    [Theory]
    [InlineData("pick up")] [InlineData("hug")] [InlineData("kiss")] [InlineData("dance")]
    public void ToldToSitOrLieInTheMiddleOfATouchNoFootLeaps(string kind)
    {
        BodiesInMotionTests.Person("jeans"); var bad = new List<string>();
        foreach (var (one, two) in kind == "pick up" ? new[] { ("soren", "pia"), ("tall", "boy") } : new[] { ("soren", "mira"), ("short", "tall") })
            foreach (var how in new[] { Pairs.Ending.Sat, Pairs.Ending.Laid }) for (float at = 0.1f; at < 2.6f; at += 0.1f) { var q = Pairs.Quickest(kind, one, two, how, at); if (q.Far > 0.11f) bad.Add($"{kind} {one}/{two} {how} {at:0.0} s: {q.Far * 1000:0} mm in a frame ({q.What})"); }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>
    /// A child who is lifted is held till they stand: the hands went first, and the child came down the last 20 to 30 cm by itself. Called off before the lifting
    /// begins, nobody is lifted. (A foot that steps is up to 6 cm up.)
    /// </summary>
    [Theory]
    [InlineData("soren", "pia")] [InlineData("tall", "boy")]
    public void AChildIsHeldTillTheyStand(string one, string two)
    {
        BodiesInMotionTests.Person("jeans");
        foreach (float at in new[] { -1, 0.9f, 1.1f, 1.2f, 1.3f, 1.5f, 1.8f, 2.5f })
        {
            var path = Pairs.Lift(one, two, at); float highest = path.Max(p => p.Up), gone = path.Where(p => MathF.Min(p.Left, p.Right) > 0.16f).Select(p => p.Up).DefaultIfEmpty(0).Max();
            Assert.True(gone < 0.07f, $"{one}/{two} called off at {at}: no hand within 16 cm, and {gone * 1000:0} mm up");
            if (at is > 0 and < 1.14f) Assert.True(highest < 0.07f, $"{one}/{two} called off at {at}: lifted {highest * 1000:0} mm all the same");
            if (at is < 0 or > 1.5f) Assert.True(highest > 0.5f, $"{one}/{two} at {at}: {highest * 1000:0} mm");
        }
    }

    /// <summary>In a hug the two heads lean to opposite sides, and for the most of it nobody looks straight ahead: the eyes are shut, or look down.</summary>
    [Theory]
    [InlineData("hug", "soren", "mira")] [InlineData("hug", "mira", "soren")] [InlineData("long hug", "soren", "mira")] [InlineData("long hug", "mira", "heavy")]
    public void InAHugTheHeadsLeanAndTheEyesAreShut(string kind, string one, string two)
    {
        BodiesInMotionTests.Person("jeans"); var run = new Pairs(kind, one, two, true); var a = run.Lead; var b = run.Touch.Partner(a); int shut = 0, all = 0, ahead = 0;
        while (run.Time < run.Act.In + run.Act.Seconds * 0.7f)
        {
            run.Step(); if (run.Time < run.Act.In) continue;
            foreach (var p in new[] { a, b }) { all++; var (face, look) = run.Touch.Mien(p); if (ActFaces.For(face)!.Value.Lids > 1) shut++; else if (look is not { } at || at.Y > p.Head.Y - 0.3f) ahead++; }
        }
        // (To each one's own left, where the other's head is: they face each other, so those are opposite sides.)
        float Left(Puppet p) => (p.Skeleton * p.Posing.Frames()[Bone.Head]).Basis.Y.Normalized().Dot(p.Skeleton.Basis.X.Normalized());
        Assert.True(Left(a) is > 0.2f and < 0.5f && Left(b) is > 0.2f and < 0.5f, $"the heads lean {Left(a):0.00} and {Left(b):0.00}");
        Assert.True(shut > 0.6f * all && ahead < 0.05f * all, $"shut {100 * shut / all} %, straight ahead {100 * ahead / all} %");
    }

    /// <summary>Called off before it lands, a shove throws nobody back.</summary>
    [Fact]
    public void AShoveCalledOffThrowsNobodyBack()
    {
        foreach (float at in new[] { 0.2f, 0.4f, 0.5f }) { var q = Pairs.Quickest("shove", "soren", "mira", Pairs.Ending.Asked, at, 1 / 240f); Assert.True(q.Far < 0.045f, $"{at}: {q.Far * 1000:0} mm in a 240th of a second ({q.What})"); }
    }

    /// <summary>
    /// A save loaded, a journey or another lot in the middle of a touch: whoever sits there sits there at once, their arms by them, and does not sink into the
    /// seat with one arm still round somebody who is gone.
    /// </summary>
    [Theory]
    [InlineData("hug")] [InlineData("long hug")] [InlineData("kiss")] [InlineData("dance")]
    public void PutElsewhereInTheMiddleOfATouchTheyAreThereAtOnce(string kind)
    {
        foreach (var seat in new[] { PoseKind.Sit, PoseKind.Idle, PoseKind.Sleep }) foreach (float moment in new[] { 0.6f, 1.6f })
        {
            BodiesInMotionTests.Person("jeans"); var run = new Pairs(kind, "soren", "mira", true); while (run.Time < moment) run.Step();
            var p = run.Lead; run.Touch.Release(); p.SeatHeight = 0.44f; p.SetPose(seat, 0); p.Put();
            var first = new List<Godot.Vector3>(); float most = 0; int worst = 0;
            for (int f = 0; f < 90; f++)
            {
                p.MoveTo(3, 4, 1); p.Step(1 / 60f); var g = p.Posing.Frames();
                for (int b = 0; b < g.Length; b++) { var at = p.Skeleton * g[b].Origin; if (f == 0) first.Add(at); else if ((at - first[b]).Length() is var off && off > most) (most, worst) = (off, b); }
            }
            Assert.True(most < 0.03f, $"{kind} at {moment} s, then {seat}: {Bone.Names[worst]} goes {most * 1000:0} mm from where it first is");
        }
    }

    /// <summary>
    /// A hug is not a deep squat: the taller one bows to the other, and the knees only give (they were at 44 degrees, and once at 70). A little more where the
    /// difference is just short of what puts a cheek on the front: there a chin was in a shoulder else.
    /// </summary>
    [Theory]
    [InlineData("hug")] [InlineData("long hug")]
    public void AVeryTallOneStandsInAHug(string kind)
    {
        foreach (var (one, two) in new[] { ("tall", "short"), ("short", "tall"), ("short", "tallw"), ("tallw", "shortm") })
        {
            var run = At(kind, one, two, 2.4f);
            Assert.True(MathF.Max(Pairs.Knee(run.A.Puppet), Pairs.Knee(run.B.Puppet)) < (two == "tallw" ? 42 : 30), $"{one}/{two}: {run.Measure()}");
            Assert.True((run.A.Puppet.Root.Origin - run.B.Puppet.Root.Origin).Length() < 0.36f, $"{one}/{two}: {run.Measure()}");
            foreach (var (a, b) in new[] { (run.A, run.B), (run.B, run.A) }) foreach (var (piece, found) in run.Inside(a, b)) if (piece is "body" or "hair" or "skirt" or "trousers" or "jeans") Assert.True(found.Deep < 22, $"{one}/{two}: {run.Measure()}");
        }
    }

    /// <summary>
    /// A skirt goes round the legs of who its wearer stands against, all through a hug and as they part: nothing told it that anyone was there, and it was
    /// up to 56 mm in them. And it is not pushed into its own wearer for that.
    /// </summary>
    [Theory]
    [InlineData("hug", "short", "tallw")] [InlineData("hug", "tallw", "shortm")] [InlineData("hug", "short", "tall")] [InlineData("long hug", "mira", "soren")] [InlineData("long hug", "short", "tallw")] [InlineData("dance", "short", "tallw")]
    public void ASkirtGoesRoundTheOthersLegs(string kind, string one, string two)
    {
        BodiesInMotionTests.Person("jeans"); var run = new Pairs(kind, one, two); float most = 0, own = 0, at = 0, end = run.Act.In + MathF.Min(run.Act.Seconds, 2.2f); bool asked = false;
        for (int f = 0; run.Time < end + run.Act.Out + 0.6f; f++)
        {
            if (!asked && run.Time > end) { asked = true; run.Touch.End(); }
            if (run.Touch.Done) run.Touch.Release();
            run.Step(); if (f % 3 != 0) continue;
            run.Skin();
            foreach (var (a, b) in new[] { (run.A, run.B), (run.B, run.A) })
            {
                if (run.Inside(a, b).GetValueOrDefault("skirt").Deep is var d && d > most) (most, at) = (d, run.Time);
                foreach (var swing in a.Swings) if (swing is SkirtCloth skirt) own = MathF.Max(own, skirt.Solver.DeepestInside() * 1000);
            }
        }
        Assert.True(most < 22, $"{kind} {one}/{two}: the skirt is {most:0} mm in the other at {at:0.00} s"); Assert.True(own < 3, $"{kind} {one}/{two}: {own:0.0} mm in its own wearer");
    }

    /// <summary>A child is lifted, held and set down with no leg, skirt or head in who has them, nor theirs in the child: 103 mm of it was.</summary>
    [Theory]
    [InlineData("soren", "pia")] [InlineData("mira", "boy")] [InlineData("heavy", "tot")] [InlineData("tall", "pia")] [InlineData("short", "boy")]
    public void AChildIsCarriedNotWorn(string one, string two)
    {
        BodiesInMotionTests.Person("jeans"); var run = new Pairs("pick up", one, two); float most = 0; string worst = "";
        for (float next = 0.9f; run.Time < 4;)
        {
            run.Step(); if (run.Time < next) continue; next += 0.15f; run.Skin();
            bool held = run.Touch.Lifted > 0.99f;
            foreach (var (a, b) in new[] { (run.A, run.B), (run.B, run.A) })
                foreach (var (piece, found) in run.Inside(a, b))
                {
                    // (An arm lies against a back or round a neck, and on its way there brushes a little deeper.)
                    float over = found.Deep - (piece == "arms" ? held ? 24 : 62 : held ? 22 : 40);
                    if (over > most) (most, worst) = (over, $"{one}/{two} at {run.Time:0.00}: {piece} {found.Deep:0} mm in the {found.In}");
                }
        }
        Assert.True(most == 0, worst);
        Assert.True(run.Touch.Lifted > 0.99f);
    }
}
