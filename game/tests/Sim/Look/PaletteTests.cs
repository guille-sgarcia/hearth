using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

/// <summary>
/// The figure's colour fast path, without Godot: paint kept as inks on a palette (packed into a vertex's
/// colour and a custom channel), the look → material parameters mapping, and which edits a figure on
/// show can take in place.
/// </summary>
public class PaletteTests
{
    static void Near(Rgb want, Rgb got, float eps = 1e-5f)
    {
        Assert.InRange(got.R, want.R - eps, want.R + eps);
        Assert.InRange(got.G, want.G - eps, want.G + eps);
        Assert.InRange(got.B, want.B - eps, want.B + eps);
    }

    static readonly Rgb[] PALETTE = { new(0.8f, 0.5f, 0.3f), new(0.1f, 0.2f, 0.3f), new(0.6f, 0.1f, 0.1f), new(0.05f, 0.05f, 0.05f) };
    static readonly Rgb[] OTHER = { new(0.2f, 0.6f, 0.4f), new(0.9f, 0.9f, 0.1f), new(0.3f, 0.0f, 0.5f), new(0.5f, 0.5f, 0.5f) };

    [Fact]
    public void ASlotInkIsItsPaletteColourAndAConstIgnoresThePalette()
    {
        for (int i = 0; i < PaintInk.SLOTS; i++) Near(PALETTE[i], PaintInk.Slot(i).Eval(PALETTE));
        Near(new Rgb(0.25f, 0.5f, 0.75f), PaintInk.Const(0.25f, 0.5f, 0.75f).Eval(PALETTE));
        Near(new Rgb(0.25f, 0.5f, 0.75f), PaintInk.Const(0.25f, 0.5f, 0.75f).Eval(OTHER));
        // Missing palette entries count as black.
        Near(Rgb.Black, PaintInk.Slot(3).Eval(PALETTE.Take(2).ToArray()));
    }

    [Fact]
    public void InkArithmeticCommutesWithThePalette()
    {
        // What makes a recolour the same as a repaint: mixing inks then applying a palette is
        // applying the palette then mixing colours, for any palette.
        var a = PaintInk.Slot(LookPalette.SKIN) * 0.9f;
        var b = PaintInk.Slot(LookPalette.LIP).Lerp(PaintInk.Const(0.2f, 0.1f, 0.1f), 0.3f);
        foreach (var palette in new[] { PALETTE, OTHER })
        {
            foreach (var t in new[] { 0f, 0.25f, 0.55f, 1f })
                Near(a.Eval(palette).Lerp(b.Eval(palette), t), a.Lerp(b, t).Eval(palette));
            Near(a.Eval(palette) + b.Eval(palette), (a + b).Eval(palette));
            Near(a.Eval(palette) * 0.4f, (a * 0.4f).Eval(palette));
        }
    }

    [Fact]
    public void PackingKeepsTheFixedPartAsTheColourAndTheWeightsInTheCustomChannel()
    {
        var inks = new[]
        {
            PaintInk.Slot(0),
            PaintInk.Const(0.3f, 0.2f, 0.1f),
            PaintInk.Slot(1).Lerp(PaintInk.Const(0.5f, 0.5f, 0.5f), 0.4f),
            new PaintInk(new Rgb(0.01f, 0.02f, 0.03f), 0.1f, 0.2f, 0.3f, 0.4f),
        };
        var colors = new float[inks.Length * 4];
        var weights = new float[inks.Length * 4];
        for (int v = 0; v < inks.Length; v++) inks[v].Pack(colors, weights, v);
        for (int v = 0; v < inks.Length; v++)
        {
            Assert.Equal(inks[v], PaintInk.Unpack(colors, weights, v));
            Assert.Equal(1f, colors[v * 4 + 3]);
            // The shader's sum: COLOR.rgb + Σ CUSTOM1[i] × palette[i].
            var shaded = new Rgb(colors[v * 4], colors[v * 4 + 1], colors[v * 4 + 2]);
            for (int i = 0; i < 4; i++) shaded += PALETTE[i] * weights[v * 4 + i];
            Near(inks[v].Eval(PALETTE), shaded);
        }
        Assert.Equal(new[] { 1f, 0, 0, 0 }, weights[0..4]);
        Assert.Equal(new[] { 0.3f, 0.2f, 0.1f }, colors[4..7]);
    }

    [Fact]
    public void HexColoursAreSrgbAndLinearAsGodotReadsThem()
    {
        Near(new Rgb(1, 0, 1), LookPalette.Srgb("not a colour"));
        Near(new Rgb(1, 0.5019608f, 0), LookPalette.Srgb("#ff8000"));
        var lin = LookPalette.Linear("#ff8000");
        Near(new Rgb(1, 0.2158605f, 0), lin, 1e-4f);
        Near(new Rgb(0, 0, 0), LookPalette.Linear("#000000"));
    }

    [Fact]
    public void TheSkinParamsFollowTheLook()
    {
        var fair = LookPalette.Skin("#f1d2bd", "#c2525a", 0.4, true, 0.2);
        var deep = LookPalette.Skin("#4a2a1c", "#c2525a", 0.4, true, 0.2);
        Assert.True(fair.Skin.Luminance > deep.Skin.Luminance);
        Near(fair.Skin * LookPalette.SOCKET_SHADE, fair.Socket);
        // Deep skin is a little glossier.
        Assert.True(deep.Roughness < fair.Roughness && deep.Specular > fair.Specular);
        Assert.Equal(0.2f, fair.Freckles, 5);
        Assert.Equal(new[] { fair.Skin, fair.Socket, fair.Lip, Rgb.Black }, fair.Palette);
        // The lips go toward the lip colour with the tint; a man's untinted lip is the skin warmed.
        var plain = LookPalette.Skin("#e2ab85", "#2040ff", 0, false, 0);
        var tinted = LookPalette.Skin("#e2ab85", "#2040ff", 1, false, 0);
        Assert.True(tinted.Lip.B > plain.Lip.B);
        Near(plain.Skin.Lerp(new Rgb(0.42f, 0.11f, 0.1f), 0.18f) * 0.92f, plain.Lip);
    }

    [Fact]
    public void TheHighlightFadesOnDeepSkinAndIsUntouchedOnFair()
    {
        float Sheen(string hex) => LookPalette.Skin(hex, "#c2525a", 0.4, true, 0).Sheen;
        Assert.Equal(1, Sheen("#f6d7c3"));
        Assert.Equal(1, Sheen("#e2ab85"));
        Assert.InRange(Sheen("#3b2117"), 0.2f, 0.4f);
        Assert.True(Sheen("#3b2117") <= Sheen("#5a3524") && Sheen("#5a3524") < Sheen("#94603c") && Sheen("#94603c") <= 1);
    }

    [Fact]
    public void TheClothPaletteIsTopBottomAccent()
    {
        var p = LookPalette.Cloth("#ff0000", "#00ff00", "#0000ff");
        Assert.Equal(4, p.Length);
        Near(new Rgb(1, 0, 0), p[LookPalette.TOP]);
        Near(new Rgb(0, 1, 0), p[LookPalette.BOTTOM]);
        Near(new Rgb(0, 0, 1), p[LookPalette.ACCENT]);
        Near(LookPalette.Linear("#3a2619"), LookPalette.Hair("#3a2619"));
    }

    [Fact]
    public void ShoePartsTakeTheShoeColourAndLacesContrast()
    {
        var pale = LookPalette.Linear("#f0f0f0");
        var dark = LookPalette.Linear("#202020");
        var rubber = new Rgb(0.1f, 0.1f, 0.1f);
        Near(pale * 0.8f, LookPalette.ShoePart(pale, 0.8f, rubber));
        Near(rubber, LookPalette.ShoePart(pale, -1, rubber));
        Near(pale * 0.45f, LookPalette.ShoePart(pale, LookPalette.LACES, rubber));
        Near(LookPalette.SHOE_WHITE, LookPalette.ShoePart(dark, LookPalette.LACES, rubber));
    }

    static Dictionary<string, string> Base() => LookPalette.Flat(LookData.DEFAULT_RENDER);

    static Dictionary<string, string> With(params (string Key, string Value)[] edits)
    {
        var d = Base();
        foreach (var (k, v) in edits) d[k] = v;
        return d;
    }

    [Fact]
    public void ColourEditsAreRepaintsOfJustWhatTheyTouch()
    {
        var top = LookPalette.Change(Base(), With(("top", "#2f6f4f")))!;
        Assert.Equal(new PaintChange(false, false, false, false, true, false), top);
        var skin = LookPalette.Change(Base(), With(("skin", "#8d5a3b")))!;
        Assert.True(skin.Skin && skin.Face && !skin.Cloth);
        var hair = LookPalette.Change(Base(), With(("hairColor", "#c9a35b")))!;
        Assert.True(hair.Hair && hair.Face && !hair.Skin);
        var eye = LookPalette.Change(Base(), With(("eye", "#3a6a9a")))!;
        Assert.True(eye.Eyes && !eye.Face);
        var shoes = LookPalette.Change(Base(), With(("shoes", "#aa2222")))!;
        Assert.True(shoes.Shoes && !shoes.Cloth);
        var lips = LookPalette.Change(Base(), With(("lipColor", "#9a2a4a")))!;
        Assert.True(lips.Skin);
        Assert.False(LookPalette.Change(Base(), Base())!.Any);
    }

    [Fact]
    public void AnythingAMeshIsCutFromIsARebuild()
    {
        Assert.Null(LookPalette.Change(Base(), With(("jaw", "0.8"))));
        Assert.Null(LookPalette.Change(Base(), With(("hair", "bob"))));
        Assert.Null(LookPalette.Change(Base(), With(("top", "#2f6f4f"), ("frame", "masculine"))));
        // Every paint key is a key of the render, and no shape key is paint.
        Assert.Subset(new HashSet<string>(LookData.DEFAULT_RENDER.Keys), new HashSet<string>(LookPalette.PAINT_KEYS));
        Assert.Empty(LookPalette.PAINT_KEYS.Intersect(LookData.SHAPE_KEYS.Select((k) => k.Key)));
    }

    [Fact]
    public void AFigureOnShowTakesPaintHeightAndOneShapeKeyLive()
    {
        var colour = LookPalette.Live(Base(), With(("top", "#2f6f4f")))!;
        Assert.True(colour.Paint.Cloth && !colour.Height && colour.Shape == null);
        var height = LookPalette.Live(Base(), With(("height", "0.8")))!;
        Assert.True(height.Height && !height.Paint.Any && height.Shape == null);
        var jaw = LookPalette.Live(Base(), With(("jaw", "0.75"), ("skin", "#8d5a3b")))!;
        Assert.Equal("jaw", jaw.Shape);
        Assert.True(jaw.Paint.Skin);
        Assert.Null(LookPalette.Live(Base(), With(("jaw", "0.75"), ("weight", "0.7"))));
        Assert.Null(LookPalette.Live(Base(), With(("hair", "bob"))));
        Assert.Null(LookPalette.Live(Base(), With(("frame", "masculine"))));
        Assert.DoesNotContain("height", LookPalette.SHAPE_KEYS);
        Assert.False(LookPalette.Live(Base(), Base())!.Any);
    }

    [Fact]
    public void ThePlayViewRecoloursAndMorphsInsteadOfCuttingWhereItCan()
    {
        Assert.Equal(LookRouteKind.Same, LookRoute.Of(Base(), Base()));
        Assert.Equal(LookRouteKind.InPlace, LookRoute.Of(Base(), With(("top", "#2f6f4f"), ("hairColor", "#c9a35b"))));
        Assert.Equal(LookRouteKind.InPlace, LookRoute.Of(Base(), With(("height", "0.8"), ("skin", "#8d5a3b"))));
        Assert.Equal(LookRouteKind.MorphThenCut, LookRoute.Of(Base(), With(("weight", "0.7"))));
        Assert.Equal(LookRouteKind.MorphThenCut, LookRoute.Of(Base(), With(("jaw", "0.75"), ("lipColor", "#9a2a4a"))));
        Assert.Equal(LookRouteKind.Cut, LookRoute.Of(Base(), With(("weight", "0.7"), ("jaw", "0.75"))));
        Assert.Equal(LookRouteKind.Cut, LookRoute.Of(Base(), With(("hair", "bob"))));
        Assert.Equal(LookRouteKind.Cut, LookRoute.Of(Base(), With(("bottomStyle", "skirt"))));
    }

    [Fact]
    public void DeepSkinsFaceIsNoShinierNorLighterThanItsNeck()
    {
        var fair = LookPalette.Skin("#f1d2bd", "#c2525a", 0.4, true, 0.2);
        var deep = LookPalette.Skin("#4a2a1c", "#c2525a", 0.4, true, 0.2);
        Assert.Equal(1f, fair.Regions);
        Assert.InRange(deep.Regions, 0.25f, 0.5f);

        // A face painted with light planes that lift it on average: balanced on deep skin, kept on fair.
        const int size = 8;
        float[] Painted()
        {
            var mul = new float[size * size * 3];
            for (int i = 0; i < mul.Length; i++) mul[i] = (i / 3) % 2 == 0 ? 1.2f : 0.95f;
            return mul;
        }
        float All(int x, int y) => 1;
        var light = Painted();
        float before = FaceBalance.MeanLift(light, size, All);
        Assert.True(before > 1.05f);
        FaceBalance.Balance(light, size, All, 0);
        Assert.Equal(before, FaceBalance.MeanLift(light, size, All), 4);
        var dark = Painted();
        FaceBalance.Balance(dark, size, All, 1);
        Assert.Equal(1f, FaceBalance.MeanLift(dark, size, All), 3);
        // The planes keep their contrast: the lit pixel still lifts against the shaded one.
        Assert.True(dark[0] > dark[3] + 0.15f);
        // A face that shades on average is left alone.
        var shaded = new float[size * size * 3];
        Array.Fill(shaded, 0.9f);
        FaceBalance.Balance(shaded, size, All, 1);
        Assert.All(shaded, (v) => Assert.Equal(0.9f, v));
    }

    [Fact]
    public void FlatTextIsInvariant()
    {
        var flat = LookPalette.Flat(new Dictionary<string, object> { ["a"] = 0.5, ["b"] = 0.25f, ["c"] = "#fff", ["d"] = null! });
        Assert.Equal("0.5", flat["a"]);
        Assert.Equal("0.25", flat["b"]);
        Assert.Equal("#fff", flat["c"]);
        Assert.Equal("", flat["d"]);
    }
}
