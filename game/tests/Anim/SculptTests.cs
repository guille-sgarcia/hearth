using System;
using System.IO;
using System.Linq;
using Hearth.People;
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
        foreach (var name in new[] { "woman", "man", "child", "smile", "mira", "jonah", "adele", "ren", "nia", "soren", "maren", "tess", "hugo" })
        {
            Assert.True(Sculpt.Shapes.TryGetValue(name, out var s), $"no head for {name}");
            Assert.Equal(asset.Joints.Length * 3, s!.Joints.Length);
            Assert.All(s.Index, v => Assert.InRange((int)v, 0, asset.Welded - 1));
            Assert.True(s.Delta.Max(d => Math.Abs(d * s.Scale)) < 0.035f, $"{name} moves a point too far");
            foreach (var v in s.Index) Assert.True(Enumerable.Range(0, 4).Any(k => asset.SkinIndex[v * 4 + k] == Bone.Head && asset.SkinWeight[v * 4 + k] > 0) , $"{name} moves a point off the head");
        }
    }
}
