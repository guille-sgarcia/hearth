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

    /// <summary>A hug is not a deep squat: it was 70 degrees at the knee.</summary>
    [Theory]
    [InlineData("hug")] [InlineData("long hug")]
    public void AVeryTallOneStandsInAHug(string kind)
    {
        foreach (var (one, two) in new[] { ("tall", "short"), ("short", "tall"), ("short", "tallw"), ("tallw", "shortm") })
        {
            var run = At(kind, one, two, 2.4f);
            Assert.True(MathF.Max(Pairs.Knee(run.A.Puppet), Pairs.Knee(run.B.Puppet)) < 46, $"{one}/{two}: {run.Measure()}");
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
