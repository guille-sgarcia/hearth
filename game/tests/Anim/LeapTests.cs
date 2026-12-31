using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.MotionTool;
using Hearth.People;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>
/// A body put into another pose, place or direction between two frames takes its clothes and hair along. A skirt was carried over as it
/// hung and laid itself in a roll round the hips of someone put from a table onto a sofa: 86 cm² of thigh bared, a dress 205, for good.
/// </summary>
public class LeapTests
{
    public static IEnumerable<object[]> Cloth() =>
        from look in new[] { "skirt", "mini", "dress", "dress-slim" } from c in Leaps.All select new object[] { look, c.Name };
    public static IEnumerable<object[]> Loose() =>
        from look in new[] { "cardigan", "dress", "hoodie" } from c in Leaps.All select new object[] { look, c.Name };

    static Mannequin New(string look) => new(FigureParts.Of(BodiesInMotionTests.Person(look).Person.Look).Dress());

    [Theory]
    [MemberData(nameof(Cloth))]
    public void SkirtsAndDressesComeAlong(string look, string leap)
    {
        var r = Leaps.Run(() => New(look), Leaps.All.First(c => c.Name == leap), Leaps.Skirt, true);
        string all = $"{look} {leap}: {r.First * 1000:0}, {r.Fifth * 1000:0}, {r.Last * 1000:0} mm off, stray {r.Stray:0.00}, {r.Bare:0} cm² bared ({r.BareFresh:0})";
        // (Sitting down at its own pace it need not lie to the centimetre as a skirt put on afresh does.)
        // (Running on, each swings in its own time until they fall in with one another.)
        Assert.True((r.Fifth < 0.05f || leap.EndsWith("on-and-on")) && r.Last < 0.05f, all);
        Assert.True(r.Stray < 0.62f, all);
        Assert.True(r.Bare < r.BareFresh + 5, all);
    }

    /// <summary>Long hair (the cardigan's, and waves on the dress) and a hoodie's cords.</summary>
    [Theory]
    [MemberData(nameof(Loose))]
    public void HairAndCordsComeAlong(string look, string leap)
    {
        var r = Leaps.Run(() => New(look), Leaps.All.First(c => c.Name == leap), look == "hoodie" ? Leaps.Cords : Leaps.Hair);
        // (Cords are short and light: thrown about, they go as far as they reach.)
        Assert.True((r.Fifth < 0.025f || leap.EndsWith("on-and-on")) && r.Last < 0.025f && (r.Stray < 0.42f || look == "hoodie"), $"{look} {leap}: {r.First * 1000:0}, {r.Fifth * 1000:0}, {r.Last * 1000:0} mm off, stray {r.Stray:0.00}");
    }

    /// <summary>Nothing a body does by itself is taken for a jump, and nothing it does loses the cloth: it would twitch.</summary>
    [Theory]
    [InlineData("skirt")]
    [InlineData("mini")]
    [InlineData("dress")]
    [InlineData("cardigan")]
    public void NothingAPersonDoesIsTakenForAJump(string look)
    {
        foreach (var script in MotionScript.All())
        {
            var m = New(look); var c = look == "cardigan" ? Leaps.Hair(m) : Leaps.Skirt(m);
            m.Step(script, 0, 1 / 60f);
            int laid = c.Laid;
            for (int f = 1; f < script.Seconds * 60; f++) m.Step(script, f / 60f, 1 / 60f);
            Assert.True(c.Laid == laid, $"{look} {script.Name}: laid on afresh {c.Laid - laid} times");
        }
    }

    /// <summary>Blown up round the hips by a wind no street has, it is back within its limits a few frames after; and it is laid on once, not again and again.</summary>
    [Theory]
    [InlineData("skirt")]
    [InlineData("mini")]
    [InlineData("dress")]
    public void WhatWasLostComesBack(string look)
    {
        var m = New(look); var c = Leaps.Skirt(m);
        m.Puppet.Ground = (_, _) => 0; m.Puppet.SeatHeight = 0.46f;
        int was = 0; float most = 0;
        for (int f = 0; f < 180; f++)
        {
            m.Puppet.SetPose(PoseKind.Sit, 0); m.Puppet.MoveTo(0, 0, 0); m.Puppet.Step(1 / 60f);
            if (f == 40) was = c.Laid;
            m.Sway(1 / 60f, f is >= 40 and < 52 ? new Vector3(0, 90, -90) : new Vector3(0.6f, 0, 0.3f));
            if (f is >= 40 and < 52) most = MathF.Max(most, c.Stray);
            if (f >= 52 + 3 * ClothSolver.LostFrames) Assert.True(c.Stray <= 0.63f, $"{look}: still strays {c.Stray:0.00} at frame {f}");
            // (Not only near: as it lies on anyone who sits. It stayed hitched up in tiers, just within its limit.)
            if (f >= 52 + 3 * ClothSolver.FoldedFrames) Assert.True(c.Folded < 0.1f && c.Stray < 0.56f, $"{look}: folded {c.Folded:0.00}, strays {c.Stray:0.00} at frame {f}");
        }
        Assert.True(most > 0.62f, $"the wind moved it only {most:0.00}");
        Assert.InRange(c.Laid - was, 1, 4);
    }
}
