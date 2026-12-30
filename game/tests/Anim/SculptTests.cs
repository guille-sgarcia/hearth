using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Tests.Building;
using Hearth.People;
using Hearth.People.LookData;
using Xunit;

namespace Hearth.Tests.Anim;

[CollectionDefinition("Face style", DisableParallelization = true)]
public sealed class FaceStyleCollection { }

[Collection("Face style")]
public sealed class SculptTests : IDisposable
{
    readonly Xunit.Abstractions.ITestOutputHelper log;
    readonly HumanAsset asset = HumanAsset.Load(Path.Combine(Gltf.RepoRoot(), "public/models/human.bin"));
    readonly bool was = Style.Sculpt;
    public SculptTests(Xunit.Abstractions.ITestOutputHelper log)
    {
        this.log = log;
        Style.Sculpt = true;
    }
    public void Dispose() => Style.Sculpt = was;

    [Fact]
    public void TheChildHasAShorterMidfaceRelativeToTheEyes()
    {
        float Ratio(int age)
        {
            var look = new Appearance();
            look.SetExtra("years", age);
            var p = PersonShape.Shape(Growth.AsYoung(look), 0);
            var spots = new FaceSpots(p);
            return (spots.EyeY - spots.MouthY) / (p.EyeL.X - p.EyeR.X);
        }
        Assert.True(Ratio(6) < Ratio(30) * 0.94f);
    }

    [Fact]
    public void OldResidentsStillShapeWithoutRewritingTheirLook()
    {
        var text = File.ReadAllText(Path.Combine(Gltf.RepoRoot(), "game/tests/fixtures/save-seed7-6h.json"));
        var world = Hearth.Core.Sim.SaveFormat.LoadWorld(text);
        Assert.Equal(5, world.Agents.Count);
        foreach (var a in world.Agents)
        {
            var render = a.Appearance.ToRender();
            var look = Individual.Known(Appearance.FromJson(JsonSerializer.Serialize(render.Keys.ToDictionary(k => k, k => render[k]))), a.Id);
            var before = look.ToJson();
            var person = PersonShape.Shape(look, 0);
            Assert.Equal(asset.Positions.Length, person.Human.Positions.Length);
            Assert.True(person.Human.Positions.All(float.IsFinite));
            Assert.Equal(before, look.ToJson());
        }
    }

    [Fact]
    public void DraggingTheNoseStillChangesTheLiveMesh()
    {
        var look = new Appearance { NoseWidth = 0.1 };
        var narrow = PersonShape.ShapedPositions(look, 0);
        look.NoseWidth = 0.9;
        var wide = PersonShape.ShapedPositions(look, 0);
        Assert.Contains(Enumerable.Range(0, asset.Welded), v => Math.Abs(wide[3 * v]) - Math.Abs(narrow[3 * v]) > 0.002f);
        Assert.Equal(wide, PersonShape.Shape(look, 0).Human.Positions);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(30)]
    public void SmileLiftsBothCornersAndRestingLidsCoverTheIris(int age)
    {
        var look = new Appearance();
        look.SetExtra("years", age);
        var p = PersonShape.Shape(Growth.AsYoung(look), 0);
        var smile = HumanMorph.MoveDeltas(HumanMove.Smile, asset, p.Human.Weights);
        foreach (int v in asset.Landmarks["mouthCorners"])
            Assert.True(smile[v * 3 + 1] * p.Gain[v] > 0.003f);
        foreach (var (name, eye) in new[] { ("eyeLoopL", p.EyeL), ("eyeLoopR", p.EyeR) })
        {
            var face = new FaceSpots(p);
            var dist = asset.Landmarks[name].Select(v => (face.At(v) - eye).Length() / p.EyeRadius);
            float top = asset.Landmarks[name].Max(v => p.Human.Positions[v * 3 + 1]) - eye.Y;
            log.WriteLine($"{age} {name} rim/radius {dist.Min():F2} to {dist.Max():F2}, top {top * 1000:F1} vs iris {p.EyeRadius * MathF.Sin(p.IrisReach) * 1000:F1}");
            Assert.All(dist, radius => Assert.InRange(radius, 0.92f, 1.08f));
            Assert.InRange(top, 0.002f, p.EyeRadius * MathF.Sin(p.IrisReach));
        }
    }
}
