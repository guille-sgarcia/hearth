using System;
using System.Collections.Generic;
using System.Linq;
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
            foreach (var (a, b) in new[] { (run.A, run.B), (run.B, run.A) }) foreach (var (piece, found) in run.Inside(a, b)) if (piece is "body" or "hair" or "trousers" or "jeans") Assert.True(found.Deep < 22, $"{one}/{two}: {run.Measure()}");
            // (A skirt sways all through it, against the other's leg and off it: at one moment it is 4 mm in and at the next 30, so it is taken over five.)
            float swayed = 0; foreach (float t in new[] { 2.2f, 2.3f, 2.4f, 2.5f, 2.6f }) { var then = At(kind, one, two, t); swayed += MathF.Max(then.Inside(then.A, then.B).GetValueOrDefault("skirt").Deep, then.Inside(then.B, then.A).GetValueOrDefault("skirt").Deep) / 5; }
            Assert.True(swayed < 22, $"{one}/{two}: a skirt is {swayed:0} mm in the other: {run.Measure()}");
        }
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
