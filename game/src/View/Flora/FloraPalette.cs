using System;
using System.Linq;
using Godot;
using Hearth.Core.View.Flora;

namespace Hearth.View.Flora;

/// <summary>
/// The plants' materials and their colours by kind, and the year on them. One material for all that is leafy, one for wood,
/// one for flowers, one for fallen leaves.
/// </summary>
public sealed class FloraPalette
{
    public ShaderMaterial Leaf { get; }
    public ShaderMaterial Bark { get; }
    public ShaderMaterial Flower { get; }
    public ShaderMaterial Fallen { get; }

    static Vector3 C(string html) { var c = new Color(html).SrgbToLinear(); return new Vector3(c.R, c.G, c.B); }
    static Vector3[] All(params string[] html) => html.Select(C).ToArray();

    // Linden, maple, birch, oak, cherry, fir; box, hydrangea, loose bush; hedge, ivy, rose.
    static readonly Vector3[] Green = All("#5f7a33", "#567232", "#7a8f45", "#5a6d30", "#5b7434", "#48693f", "#4c6a32", "#54753a", "#6d8243", "#48652f", "#3f5c2c", "#4d6b31");
    static readonly Vector3[] Turned = All("#c9a02c", "#ad4a22", "#d6b23a", "#94602a", "#9c4028", "#48693f", "#5a6634", "#8a7a3a", "#b06a2a", "#5f6433", "#6d3a26", "#7a6a34");
    static readonly Vector3[] Petal = All("#ffffff", "#ffffff", "#ffffff", "#ffffff", "#f1c9d2", "#ffffff", "#ffffff", "#8fa3d8", "#f2ecdc", "#ffffff", "#ffffff", "#d2606c");
    static readonly Vector3[] Wood = All("#8b7a66", "#8e8272", "#e2dccf", "#7d6b57", "#8a5a4c", "#7a5f4b", "#5a4a3a", "#5a4a3a", "#5a4a3a", "#5a4a3a", "#5a4a3a", "#5a4a3a");
    static readonly int[] Cells = { LeafSheet.Linden, LeafSheet.Maple, LeafSheet.Birch, LeafSheet.Oak, LeafSheet.Cherry, LeafSheet.Fir, LeafSheet.Box, LeafSheet.Loose, LeafSheet.Loose, LeafSheet.Box, LeafSheet.Ivy, LeafSheet.Cherry };
    static readonly int[] Blossoms = { 0, 0, 0, 0, LeafSheet.Blossom, 0, 0, LeafSheet.Hydrangea, LeafSheet.Blossom, 0, 0, LeafSheet.Roses };

    // Daffodil, tulip, daisy, lavender, poppy, aster, fern, rose, long grass.
    static readonly Vector3[] PetalA = All("#f4d53c", "#d23b3b", "#f6f4ec", "#7f6bb8", "#d8351f", "#b0568f", "#ffffff", "#d9485a", "#b7a266");
    static readonly Vector3[] PetalB = All("#f7ecb0", "#f0b83a", "#f3dfe6", "#9a83cc", "#e2532b", "#c98a2e", "#ffffff", "#f0c3bd", "#a58f58");
    static readonly Vector3[] Heart = All("#e79a1e", "#d23b3b", "#e8b526", "#7f6bb8", "#241a18", "#e0a52a", "#ffffff", "#b8344a", "#b7a266");
    static readonly Vector3[] Stem = All("#5d7f3f", "#61804c", "#577a35", "#7d8f6a", "#667f45", "#54703a", "#3f6530", "#4a6a34", "#7b9145");
    static readonly Vector2[] Size = { new(0.34f, 0.34f), new(0.3f, 0.36f), new(0.36f, 0.27f), new(0.42f, 0.42f), new(0.38f, 0.44f), new(0.4f, 0.34f), new(0.6f, 0.42f), new(0.52f, 0.56f), new(0.44f, 0.4f) };

    public FloraPalette(Texture2D leaves, Texture2D ground)
    {
        static ShaderMaterial Made(string name, string code) => new() { ResourceName = name, Shader = People.Surfaces.CutOut.Made(code) };
        Leaf = Made("FloraLeaf", FloraShaders.Leaf);
        Leaf.SetShaderParameter("sheet", leaves);
        Leaf.SetShaderParameter("green", Green);
        Leaf.SetShaderParameter("turned_to", Turned);
        Leaf.SetShaderParameter("petal", Petal);
        Leaf.SetShaderParameter("bark", Wood);
        Leaf.SetShaderParameter("cells", Cells);
        Leaf.SetShaderParameter("blossom_cells", Blossoms);
        Bark = FinishShader.Keep(Made("FloraBark", FloraShaders.Bark));
        Bark.SetShaderParameter("bark", Wood);
        Flower = Made("FloraFlower", FloraShaders.Flower);
        Flower.SetShaderParameter("sheet", ground);
        Flower.SetShaderParameter("petal_a", PetalA);
        Flower.SetShaderParameter("petal_b", PetalB);
        Flower.SetShaderParameter("heart", Heart);
        Flower.SetShaderParameter("stem", Stem);
        Flower.SetShaderParameter("size", Size);
        Flower.SetShaderParameter("cells", Enum.GetValues<FlowerKind>().Select(LeafSheet.CellOf).ToArray());
        Fallen = Made("FloraFallen", FloraShaders.Fallen);
        Fallen.SetShaderParameter("sheet", leaves);
    }

    /// <summary>The time of year on everything.</summary>
    public void Season(float year, float snow)
    {
        var trees = new Vector4[12];
        for (var i = 0; i < 6; i++)
        {
            var t = FloraSeason.Tree((TreeKind)i, year);
            trees[i] = new Vector4((float)t.Leaves, (float)t.Turned, (float)t.Fresh, (float)t.Blossom);
        }
        var (oak, linden, rose) = (trees[3], trees[0], (float)FloraSeason.Flower(FlowerKind.Rose, year));
        var evergreen = new Vector4(1, 0.3f * linden.Y, trees[5].Z, 0);
        trees[TreeMaker.BoxKind] = evergreen;
        trees[TreeMaker.HedgeKind] = evergreen;
        trees[TreeMaker.HydrangeaKind] = new Vector4(linden.X, linden.Y * 0.8f, linden.Z, rose * 0.42f);
        trees[TreeMaker.LooseKind] = new Vector4(linden.X, linden.Y, linden.Z, trees[4].W * 0.55f);
        // (Ivy keeps its leaves but bronzes; a rose drops most of its own.)
        trees[TreeMaker.IvyKind] = new Vector4(1, linden.Y * 0.55f, linden.Z * 0.7f, 0);
        trees[TreeMaker.RoseKind] = new Vector4(Mathf.Max(oak.X, 0.12f), linden.Y * 0.6f, linden.Z, rose * 0.6f);
        Leaf.SetShaderParameter("year", trees);
        Flower.SetShaderParameter("up_now", Enum.GetValues<FlowerKind>().Select((k) => (float)FloraSeason.Flower(k, year)).ToArray());
        var lawn = SeasonLook.TintsAt(year).Lawns;
        Flower.SetShaderParameter("lawn_tint", new Vector3(lawn.R, lawn.G, lawn.B));
        var (falling, lying) = FloraSeason.Fall(year);
        Fallen.SetShaderParameter("falling", (float)falling);
        Fallen.SetShaderParameter("lying", (float)lying);
        foreach (var m in new[] { Leaf, Bark, Flower, Fallen }) m.SetShaderParameter("snow", snow);
    }

    public void Wet(float wet) { foreach (var m in new[] { Leaf, Bark, Flower }) m.SetShaderParameter("wet", wet); }

    /// <summary>Every frame: the wind, the eye, and whoever must not be hidden behind leaves.</summary>
    public void Stir(Vector3 wind, float clock, Vector3 eye, Vector3? subject)
    {
        var w = new Vector2(wind.X, wind.Z);
        foreach (var m in new[] { Leaf, Bark, Flower, Fallen })
        {
            m.SetShaderParameter("wind", w);
            m.SetShaderParameter("clock", clock);
        }
        foreach (var m in new[] { Leaf, Bark })
        {
            m.SetShaderParameter("eye", eye);
            m.SetShaderParameter("subject", subject ?? eye);
            m.SetShaderParameter("tube", subject is { } s && s.DistanceTo(eye) < 18 ? 1.1f : 0f);
        }
        Flower.SetShaderParameter("eye", eye);
    }
}
