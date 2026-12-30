using System;
using System.IO;
using System.Linq;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.People.LookData;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>The sculpted heads' file: every resident has one, on the base's own vertices, and none reaches into the body.</summary>
public class SculptTests
{
    [Fact]
    public void EveryHeadLiesOnTheBasesVertices()
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "public/models"))) root = Path.GetDirectoryName(root)!;
        Sculpt.Path = Path.Combine(root, "game/people/heads.bin");
        var asset = HumanAsset.Parse(File.ReadAllBytes(Path.Combine(root, "public/models/human.bin")));
        foreach (var name in new[] { "woman", "man", "child", "smile" }.Concat(Heads.WOMEN).Concat(Heads.MEN))
        {
            Assert.True(Sculpt.Shapes.TryGetValue(name, out var s), $"no head for {name}");
            Assert.Equal(asset.Joints.Length * 3, s!.Joints.Length);
            Assert.All(s.Index, v => Assert.InRange((int)v, 0, asset.Welded - 1));
            Assert.True(s.Delta.Max(d => Math.Abs(d * s.Scale)) < 0.035f, $"{name} moves a point too far");
            foreach (var v in s.Index) Assert.True(Enumerable.Range(0, 4).Any(k => asset.SkinIndex[v * 4 + k] == Bone.Head && asset.SkinWeight[v * 4 + k] > 0) , $"{name} moves a point off the head");
        }
    }

    static ShapedPerson Shaped(string json)
    {
        BodiesInMotionTests.Person("jeans"); // (the body and the heads are read)
        return PersonShape.Shape(Appearance.FromJson(json), 0);
    }

    /// <summary>A face put together from several heads is whole: no part of it is pulled away from the next.</summary>
    [Theory]
    [InlineData("feminine", "nia.f2.adele.f1.f4")]
    [InlineData("masculine", "hugo.m2.m3.jonah.m4")]
    [InlineData("masculine", "mira.hugo.f3.m1.nia")]
    public void AFaceOfManyPartsHangsTogether(string frame, string head)
    {
        var mixed = Shaped($"{{\"frame\":\"{frame}\",\"head\":\"{head}\"}}").Human; var plain = Shaped($"{{\"frame\":\"{frame}\"}}").Human;
        var (start, list) = mixed.Asset.Neighbours(); var skin = mixed.Asset.FaceSkin(); float worst = 0;
        Vector3 Move(int v) => new Vector3(mixed.Positions[v * 3], mixed.Positions[v * 3 + 1], mixed.Positions[v * 3 + 2]) - new Vector3(plain.Positions[v * 3], plain.Positions[v * 3 + 1], plain.Positions[v * 3 + 2]);
        for (int v = 0; v < mixed.Asset.Welded; v++) if (skin[v] > 0.9f) for (int i = start[v]; i < start[v + 1]; i++) worst = MathF.Max(worst, (Move(v) - Move(list[i])).Length());
        Assert.True(worst < 0.0042f, $"two neighbours are pulled {worst * 1000:0.0} mm apart");
        Assert.Contains(Enumerable.Range(0, mixed.Asset.Welded), v => Move(v).Length() > 0.002f);
    }

    /// <summary>Shut, the lids meet and lie on the ball, on every kind of eye and at every age.</summary>
    [Theory]
    [InlineData("{\"frame\":\"feminine\",\"head\":\"mira\"}")]
    [InlineData("{\"frame\":\"feminine\",\"head\":\"nia\"}")]
    [InlineData("{\"frame\":\"masculine\",\"head\":\"hugo\",\"aged\":0.8}")]
    [InlineData("{\"frame\":\"masculine\",\"head\":\"ren\"}")]
    [InlineData("{\"frame\":\"feminine\",\"head\":\"tess.f4.tess.f2.f2\",\"years\":4}")]
    [InlineData("{\"frame\":\"feminine\",\"head\":\"f4\",\"lidHeight\":1,\"eyeSize\":1}")]
    public void ABlinkShutsTheEye(string look)
    {
        var person = Shaped(look); var P = person.Human.Positions; var d = Sculpt.Blink(person); var asset = person.Human.Asset;
        foreach (var (name, eye) in new[] { ("eyeLoopL", person.EyeL), ("eyeLoopR", person.EyeR) })
        {
            var loop = asset.Landmarks[name]; float X(int v) => P[v * 3]; float mid = (loop.Min(v => X(v)) + loop.Max(v => X(v))) / 2;
            float Gap(bool shut)
            {
                var near = loop.Where(v => MathF.Abs(X(v) - mid) < person.EyeRadius * 0.35f).Select(v => (Was: P[v * 3 + 1], Now: P[v * 3 + 1] + (shut ? d[v * 3 + 1] : 0))).ToArray();
                float line = (near.Max(p => p.Was) + near.Min(p => p.Was)) / 2;
                return near.Where(p => p.Was > line).Average(p => p.Now) - near.Where(p => p.Was <= line).Average(p => p.Now);
            }
            Assert.True(Gap(false) > 0.004f, $"{name} is hardly open");
            Assert.True(Gap(true) < Gap(false) * 0.3f, $"{name} is still {Gap(true) * 1000:0.0} mm open of {Gap(false) * 1000:0.0}");
            foreach (var v in loop) { var at = new Vector3(P[v * 3] + d[v * 3], P[v * 3 + 1] + d[v * 3 + 1], P[v * 3 + 2] + d[v * 3 + 2]); var was = new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]); if (at.Z > eye.Z) Assert.True(at.DistanceTo(eye) > MathF.Min(person.EyeRadius * 0.95f, was.DistanceTo(eye) - 0.0004f), $"a lid went {(person.EyeRadius - at.DistanceTo(eye)) * 1000:0.0} mm into the eye, from {(person.EyeRadius - was.DistanceTo(eye)) * 1000:0.0}"); }
        }
    }

    /// <summary>At rest nobody's mouth turns down, whoever's it is.</summary>
    [Fact]
    public void NobodyLooksGlumAtRest()
    {
        foreach (var name in Heads.WOMEN.Concat(Heads.MEN))
        {
            var human = Shaped($"{{\"frame\":\"{(Heads.MEN.Contains(name) ? "masculine" : "feminine")}\",\"head\":\"{name}\"}}").Human; var P = human.Positions;
            var loop = human.Asset.Landmarks["lipLoop"].Where(v => MathF.Abs(P[v * 3]) < 0.008f).ToArray(); float front = loop.Max(v => P[v * 3 + 2]);
            float mid = loop.Where(v => P[v * 3 + 2] > front - 0.0035f).Average(v => P[v * 3 + 1]), corner = human.Asset.Landmarks["mouthCorners"].Average(v => P[v * 3 + 1]);
            Assert.True(corner > mid + 0.0005f, $"{name}'s mouth turns down {(mid - corner) * 1000:0.0} mm");
        }
    }

    /// <summary>How people are drawn is part of who is cut: another step is another body, the first again is the first's, and a cut under way keeps to its own.</summary>
    [Fact]
    public void AnotherStepOfTheStyleIsAnotherFigure()
    {
        BodiesInMotionTests.Person("jeans");
        var look = Appearance.FromJson("{\"frame\":\"feminine\",\"head\":\"tess\"}"); int was = Style.Step;
        string Key(int step) { using (Style.For(step)) return BodyFields.ShapeKey(look, 0); }
        float Head(int step) { using (Style.For(step)) { var p = PersonShape.ShapeKept(look, 0); return p.Plan.Marks.Crown - p.EyeL.Y; } }
        Assert.Equal(3, new[] { Key(0), Key(1), Key(2) }.Distinct().Count()); Assert.Equal(Key(2), Key(2));
        float one = Head(1); Assert.True(Head(0) < one && one < Head(2)); Assert.Equal(one, Head(1));
        using (Style.For(2)) Assert.Equal(2, System.Threading.Tasks.Task.Run(() => Style.Step).Result);
        Assert.Equal(was, Style.Step);
    }
}
