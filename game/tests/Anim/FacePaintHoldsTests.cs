using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.MotionTool;
using Hearth.People;
using Hearth.People.LookData;
using Hearth.People.Surfaces;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>What was mended in the paint and the shape of faces, each so that it cannot be taken out unseen.</summary>
public class FacePaintHoldsTests
{
    static readonly Dictionary<string, FigureParts> Made = new();
    static FigureParts Of(string who) { lock (Made) { if (!Made.TryGetValue(who, out var p)) { BodiesInMotionTests.Person("jeans"); Made[who] = p = FigureParts.Of(Hearth.People.LookData.Appearance.FromJson(Pairs.Bodies[who])); } return p; } }

    /// <summary>The corner of an open mouth is lip: the lining just behind it is their red, and not as dark as the throat (a black pit at either corner); further in it is the throat.</summary>
    [Theory]
    [InlineData("tall")] [InlineData("soren")] [InlineData("mira")] [InlineData("short")]
    public void TheLiningAtTheCornersOfTheMouthIsLip(string who)
    {
        var person = Of(who).Person; var P = person.Human.Positions; var asset = person.Human.Asset; var ink = SkinPaint.Paint(person); int mouth = asset.RegionId("mouth");
        Vector3 At(int v) => new(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
        var corners = asset.Landmarks["mouthCorners"].Select(v => (int)v).ToList(); var loop = asset.Landmarks["lipLoop"].Select(v => (int)v).ToList(); var middle = loop.Aggregate(Vector3.Zero, (sum, v) => sum + At(v)) / loop.Count;
        var lining = Enumerable.Range(0, asset.Remap.Length).Where(r => asset.Region[r] == mouth).Select(r => (int)asset.Remap[r]).Distinct().ToList();
        // (How much of it is a colour of their own, lips and skin; the rest is the dark of the throat.)
        float Own(int v) => ink[v].W0 + ink[v].W1 + ink[v].W2 + ink[v].W3;
        foreach (int c in corners)
        {
            var near = lining.Where(v => (At(v) - At(c)).Length() < 0.006f).ToList(); Assert.True(near.Count > 8, $"{near.Count} points");
            Assert.True(near.Min(Own) > 0.6f, $"{who}: the lining at a corner is {near.Min(Own):0.00} lip");
        }
        var deep = lining.Where(v => At(v).Z < middle.Z - 0.05f && MathF.Abs(At(v).X - middle.X) < 0.015f).ToList();
        Assert.True(deep.Count > 20 && deep.Average(Own) < 0.1f, $"{who}: the throat is {deep.Average(Own):0.00} lip");
    }

    /// <summary>The lips stay together at the corners as the jaw drops, and part in the middle: parted to the very end, one saw into the throat through a slit there.</summary>
    [Theory]
    [InlineData("tall")] [InlineData("soren")] [InlineData("mira")] [InlineData("short")]
    public void LipsStayTogetherAtTheCorners(string who)
    {
        var person = Of(who).Person; var P = person.Human.Positions; var asset = person.Human.Asset; var jaw = BodyMesh.Prepare(person).Moves[HumanMove.Jaw];
        Vector3 At(int v) => new(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]); Vector3 Goes(int v) => new(jaw[v * 3], jaw[v * 3 + 1], jaw[v * 3 + 2]);
        var loop = asset.Landmarks["lipLoop"].Select(v => (int)v).ToList(); float mid = loop.Average(v => At(v).X);
        float Parts(Func<int, bool> where) { var those = loop.Where(where).Select(v => Goes(v).Y).ToList(); return those.Count < 2 ? 0 : those.Max() - those.Min(); }
        float centre = Parts(v => MathF.Abs(At(v).X - mid) < 0.008f); Assert.True(centre > 0.008f, $"{who}: {centre * 1000:0.0} mm in the middle");
        foreach (int c in asset.Landmarks["mouthCorners"])
        {
            float corner = Parts(v => (At(v) - At(c)).Length() < 0.006f); Assert.True(corner < 0.2f * centre, $"{who}: the lips part by {corner * 1000:0.0} mm within 6 mm of a corner, {centre * 1000:0.0} in the middle");
        }
    }

    /// <summary>
    /// The upper lip follows its corners down in one bow: it lay flat nearly to the end and then fell, and looked strained. So half way out it has come down a good part
    /// of what it has just short of the corner, and it never turns up again on the way.
    /// </summary>
    [Theory]
    [InlineData("tall")] [InlineData("soren")] [InlineData("mira")] [InlineData("short")]
    public void TheUpperLipIsABow(string who)
    {
        var person = Of(who).Person; var P = person.Human.Positions; var asset = person.Human.Asset; var jaw = BodyMesh.Prepare(person).Moves[HumanMove.Jaw];
        float mid = asset.Landmarks["lipLoop"].Average(v => P[v * 3]), half = asset.Landmarks["mouthCorners"].Max(v => MathF.Abs(P[v * 3] - mid)), line = asset.Landmarks["mouthCorners"].Average(v => P[v * 3 + 1]), front = asset.Landmarks["mouthCorners"].Min(v => P[v * 3 + 2]);
        // (The skin of the upper lip: a strip over the line between the lips, and nothing of the mouth's lining behind it.)
        var lining = Enumerable.Range(0, asset.Remap.Length).Where(r => asset.Region[r] == asset.RegionId("mouth")).Select(r => (int)asset.Remap[r]).ToHashSet();
        float Falls(float from, float to)
        {
            var those = Enumerable.Range(0, P.Length / 3).Where(v => P[v * 3 + 1] - line is > 0.006f and < 0.015f && !lining.Contains(v) && P[v * 3 + 2] > front && MathF.Abs(P[v * 3] - mid) / half is var at && at >= from && at < to).Select(v => -jaw[v * 3 + 1]).ToList();
            Assert.True(those.Count > 3, $"{who}: {those.Count} points from {from} to {to}"); return those.Average();
        }
        float half_ = Falls(0.5f, 0.65f), late = Falls(0.72f, 0.88f);
        Assert.True(half_ > 0.35f * late && half_ < 0.8f * late, $"{who}: {half_ * 1000:0.0} mm down half way out, {late * 1000:0.0} near the corner");
    }

    /// <summary>
    /// What only a graphics card works out is held by its words: fair hair greys towards a pale of its own and not strand by strand to one steel grey, and only
    /// the sun's and the moon's light is evened between neighbouring pixels (two of them may be at different lamps).
    /// </summary>
    [Fact]
    public void GreyingHairAndEvenedLightKeepTheirRules()
    {
        foreach (bool locks in new[] { false, true })
        {
            string code = HairShader.Code(locks);
            Assert.Contains("hair = mix(hair, greyed,", code); Assert.Contains("smoothstep(0.12, 0.34, fair)", code); Assert.DoesNotContain("mix(hair, vec3(0.36", code);
        }
        string calm = FaceForm.Calmed("void light() { DIFFUSE_LIGHT += ATTENUATION; }"); int only = calm.IndexOf("if (LIGHT_IS_DIRECTIONAL)", StringComparison.Ordinal);
        Assert.True(only > 0 && calm.IndexOf("dFdx", StringComparison.Ordinal) > only && calm.IndexOf("dFdy", StringComparison.Ordinal) < calm.IndexOf('}', only), calm);
    }
}
