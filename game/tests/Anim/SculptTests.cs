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
        foreach (var name in new[] { "woman", "man", "child", "smileF", "smileM", "grinF", "grinM" }.Concat(Heads.WOMEN).Concat(Heads.MEN).Concat(Heads.LATER_WOMEN).Concat(Heads.LATER_MEN))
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
        foreach (var name in Heads.WOMEN.Concat(Heads.MEN).Concat(["g1", "g2", "g3", "g4", "g5", "h1", "h2", "h3", "h4", "h5"]))
        {
            var human = Shaped($"{{\"frame\":\"{(Heads.MEN.Contains(name) || name[0] == 'h' && name.Length == 2 ? "masculine" : "feminine")}\",\"head\":\"{name}\"}}").Human; var P = human.Positions;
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

    /// <summary>
    /// In a smile the lips stretch and thin and the corners go up and back; parted, the upper teeth show under the lip and behind it, and
    /// end above the lower one, on every head and in every way of smiling.
    /// </summary>
    [Fact]
    public void ASmileDrawsTheLipsOffTheTeeth()
    {
        foreach (var name in Heads.WOMEN.Concat(Heads.MEN).Concat(["g1", "g2", "g3", "g4", "g5", "h1", "h2", "h3", "h4", "h5"]))
        {
            var person = Shaped($"{{\"frame\":\"{(Heads.MEN.Contains(name) || name[0] == 'h' && name.Length == 2 ? "masculine" : "feminine")}\",\"head\":\"{name}\"}}"); var P = person.Human.Positions; var asset = person.Human.Asset;
            var one = Sculpt.Smile(person, false); var two = Sculpt.Smile(person, true); Vector3 At(int v, float a, float b) => new(P[v * 3] + one[v * 3] * a + two[v * 3] * b, P[v * 3 + 1] + one[v * 3 + 1] * a + two[v * 3 + 1] * b, P[v * 3 + 2] + one[v * 3 + 2] * a + two[v * 3 + 2] * b);
            foreach (var c in asset.Landmarks["mouthCorners"]) { var d = At(c, 1, 0) - At(c, 0, 0); Assert.True(d.X * MathF.Sign(P[c * 3]) > 0.0015f && d.Y > 0.0015f && d.Z < -0.0015f, $"{name}: a corner goes {d * 1000}"); }
            var (teeth, _, _) = Sculpt.Teeth(person); int mid = teeth.Length / 3 / 2 * 3; var loop = asset.Landmarks["lipLoop"].Where(v => MathF.Abs(P[v * 3]) < 0.006f).Select(v => At(v, 1, 1)).ToArray();
            float high = loop.Max(p => p.Y), low = loop.Min(p => p.Y), front = loop.Max(p => p.Z);
            Assert.True(teeth[mid].Y > high && teeth[mid + 2].Y < high - 0.001f && teeth[mid + 2].Y > low - 0.001f, $"{name}: teeth from {teeth[mid].Y} to {teeth[mid + 2].Y} in a mouth from {low} to {high}");
            Assert.True(teeth[mid + 1].Z < front + 0.0005f, $"{name}: the teeth stand {(teeth[mid + 1].Z - front) * 1000:0.0} mm before the lips");
        }
        // Four ways of it, shared out over people, and each parts the lips later or less than the broad one.
        var ways = Enumerable.Range(0, 200).GroupBy(i => Sculpt.WayOf(Appearance.FromJson($"{{\"head\":\"{Heads.Of($"p{i}", "feminine")}\"}}")).Name).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(4, ways.Count); Assert.All(ways.Values, n => Assert.True(n > 20));
        foreach (var way in Sculpt.Ways) { Assert.Equal(0, way.Parted(0.2f)); Assert.True(way.Parted(1) > 0.05f); Assert.True(way.Parted(1) <= Sculpt.Ways[2].Parted(1)); }
    }

    /// <summary>What nature does: most hair is a colour people are born with, dark on deep skin; everyone has brows, in the hair's tone; freckles are for the fair.</summary>
    [Fact]
    public void MadeUpPeopleHaveHairPeopleAreBornWith()
    {
        int dyed = 0, freckled = 0; const int N = 400;
        for (int i = 0; i < N; i++)
        {
            var look = Natural.Settle(LookRandom.RandomLook(Hearth.Core.Sim.Look.LookData.CATALOGUE, new RngStream((uint)(i * 31 + 5)).Next), $"n{i}"); var p = look.Person;
            if (!Hearth.Core.Sim.Look.LookData.NATURAL_HAIR.Contains(p.HairColor.Base)) dyed++;
            if (p.Details.Get("freckles") is not null) freckled++;
            Assert.NotEqual("brow.bare", p.Brows.Id); Assert.True(p.Brows.Follow);
        }
        Assert.InRange(dyed, 1, N / 25); Assert.InRange(freckled, 4, N / 6);
        // (Under a dye the brows are brown, not violet.)
        var brow = Individual.Undyed(LookPalette.Hair("#6a3a7a")); Assert.True(brow.R > brow.G && brow.G > brow.B);
        Assert.True(Individual.Aged(52) > 2.5 * Individual.Aged(36) && Individual.Aged(29) < 0.06);
    }

    /// <summary>People made from now on are told apart by the nose and the jaw; a face made before is, to the point, what it was.</summary>
    [Fact]
    public void NewFacesDifferMoreAndOldOnesStay()
    {
        BodiesInMotionTests.Person("jeans");
        (float Bridge, float Tip, float Out, float Chin, float Jaw, float Eyes) Told(ShapedPerson p)
        {
            var P = p.Human.Positions; var asset = p.Human.Asset; var skin = asset.FaceSkin(); float eye = p.EyeL.Y, mouth = asset.Landmarks["lipLoop"].Average(v => P[v * 3 + 1]), tip = -9, tipY = 0;
            for (int v = 0; v < asset.Welded; v++) if (skin[v] > 0.9f && MathF.Abs(P[v * 3]) < 0.003f && P[v * 3 + 1] < eye - 0.012f && P[v * 3 + 1] > mouth + 0.01f && P[v * 3 + 2] > tip) { tip = P[v * 3 + 2]; tipY = P[v * 3 + 1]; }
            float Wide(float y, float deep) { float most = 0, front = -9; for (int v = 0; v < asset.Welded; v++) if (skin[v] > 0.5f && MathF.Abs(P[v * 3 + 1] - y) < 0.004f && MathF.Abs(P[v * 3]) < 0.03f) front = MathF.Max(front, P[v * 3 + 2]); for (int v = 0; v < asset.Welded; v++) if (skin[v] > 0.5f && MathF.Abs(P[v * 3 + 1] - y) < 0.004f && P[v * 3 + 2] > front - deep) most = MathF.Max(most, MathF.Abs(P[v * 3])); return most * 1000; }
            return (Wide((eye + tipY) / 2, 0.006f), Wide(tipY, 0.008f), (tip - p.EyeL.Z) * 1000, Wide(mouth - 0.03f, 0.012f), Wide(mouth - 0.015f, 0.06f), p.EyeL.X * 2000);
        }
        double Spread(Func<int, string> head) { var all = Enumerable.Range(0, 60).Select(i => Told(Shaped($"{{\"frame\":\"feminine\",\"head\":\"{head(i)}\"}}"))).ToList(); double S(Func<(float Bridge, float Tip, float Out, float Chin, float Jaw, float Eyes), float> f) { double m = all.Average(f); return Math.Sqrt(all.Average(a => (f(a) - m) * (f(a) - m))); } return S(a => a.Bridge) + S(a => a.Tip) + S(a => a.Out) + S(a => a.Chin) + S(a => a.Jaw) + S(a => a.Eyes); }
        double was = Spread(i => Heads.Of($"p{i}", "feminine")), now = Spread(i => Heads.New($"p{i}", "feminine"));
        Assert.True(now > was * 1.35, $"spread {now:0.0} mm against {was:0.0}");
        Assert.All(Enumerable.Range(0, 200), i => { var parts = Heads.Read(Heads.New($"q{i}", i % 2 == 0 ? "feminine" : "masculine"))!; Assert.NotEqual(parts[Heads.NOSE], parts[Heads.JAW]); });
        // (Nobody a save has made has a later part, and what names they do have are drawn from the same shapes as ever.)
        Assert.All(Enumerable.Range(0, 200), i => Assert.All(Heads.Read(Heads.Of($"q{i}", i % 2 == 0 ? "feminine" : "masculine"))!, one => Assert.False(one.Contains('+') || one[0] is 'g' || one is "h1" or "h2" or "h3" or "h4" or "h5")));
    }

    /// <summary>What a top hides of the skin is what it covers: an arm below a short sleeve is there, and at the armpit under it nothing of the body is drawn.</summary>
    [Theory]
    [InlineData("tee", true)]
    [InlineData("croptop", false)]
    [InlineData("cardigan", false)]
    public void BareArmsAreDrawnAndCoveredArmpitsAreNot(string top, bool bare)
    {
        BodiesInMotionTests.Person("jeans");
        var parts = FigureParts.Of(Appearance.FromJson($"{{\"frame\":\"masculine\",\"head\":\"jonah\",\"hair\":\"buzz\",\"topStyle\":\"{top}\",\"bottomStyle\":\"jeans\"}}")).Dress(); var j = parts.Person.Plan.Joints; var P = parts.Person.Human.Positions; int gone = 0, seen = 0;
        for (int v = 0; v < parts.Hidden!.Length; v++)
        {
            int b = parts.Person.Major[v]; if (b is not (Bone.ArmL or Bone.ForeL)) continue;
            var along = (j[Bone.ForeL] - j[Bone.ArmL]).Normalized(); float at = (new Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]) - j[Bone.ArmL]).Dot(along);
            if (at > 0.14f && parts.Hidden[v]) gone++;
            if (at is > 0.02f and < 0.07f && !parts.Hidden[v]) seen++;
        }
        if (bare) Assert.Equal(0, gone); else Assert.True(gone > 100);
        Assert.True(seen < 12, $"{seen} points of the arm by the armpit are drawn under the {top}");
    }
}
