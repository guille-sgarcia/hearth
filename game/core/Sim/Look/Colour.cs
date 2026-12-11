using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

// colour.ts: the conversions and mixes the outfit drawer's scoring (in Defaults.cs) does not need.
public static partial class LookColour
{
    static string Hex2(double v) => ((int)JsMath.Round(Clamp(double.IsFinite(v) ? v : 0, 0, 1) * 255)).ToString("x2");

    public static string RgbToHex(double r, double g, double b) => $"#{Hex2(r)}{Hex2(g)}{Hex2(b)}";

    public static string HslToHex(double h, double s, double l)
    {
        var hue = (((double.IsFinite(h) ? h : 0) % 360) + 360) % 360;
        var sat = Clamp(double.IsFinite(s) ? s : 0, 0, 1);
        var lig = Clamp(double.IsFinite(l) ? l : 0, 0, 1);
        var c = (1 - Math.Abs(2 * lig - 1)) * sat;
        var x = c * (1 - Math.Abs(((hue / 60) % 2) - 1));
        var m = lig - c / 2;
        (double R, double G, double B) rgb =
            hue < 60 ? (c, x, 0) : hue < 120 ? (x, c, 0) : hue < 180 ? (0, c, x) : hue < 240 ? (0, x, c) : hue < 300 ? (x, 0, c) : (c, 0, x);
        return RgbToHex(rgb.R + m, rgb.G + m, rgb.B + m);
    }

    static double FromLinear(double v) => v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;

    public static string OklabToHex(double L, double a, double b)
    {
        var l = Math.Pow(L + 0.3963377774 * a + 0.2158037573 * b, 3);
        var m = Math.Pow(L - 0.1055613458 * a - 0.0638541728 * b, 3);
        var s = Math.Pow(L - 0.0894841775 * a - 1.291485548 * b, 3);
        var r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
        var g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
        var bb = -0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s;
        return RgbToHex(FromLinear(Clamp(r, 0, 1)), FromLinear(Clamp(g, 0, 1)), FromLinear(Clamp(bb, 0, 1)));
    }

    public static string Mix(string a, string b, double t)
    {
        var p = HexToOklab(a);
        var q = HexToOklab(b);
        var k = Clamp(t, 0, 1);
        return OklabToHex(p.L + (q.L - p.L) * k, p.A + (q.A - p.A) * k, p.B + (q.B - p.B) * k);
    }

    /// <summary>Darker (t &lt; 0.5) or lighter (t &gt; 0.5) in OKLab; 0.5 is the colour itself.</summary>
    public static string Shade(string h, double t)
    {
        var k = Clamp(double.IsFinite(t) ? t : 0.5, 0, 1);
        if (Math.Abs(k - 0.5) < 1e-6) return Appearances.IsColor(h) ? h.ToLowerInvariant() : RgbToHex(0.5, 0.5, 0.5);
        var (L, a, b) = HexToOklab(h);
        var dL = (k - 0.5) * 0.24;
        var chroma = 1 - Math.Abs(k - 0.5) * 0.2;
        return OklabToHex(Clamp(L + dL, 0, 1), a * chroma, b * chroma);
    }
}

// defaults.ts: a fresh person.
public static partial class LookDefaults
{
    /// <summary>Today's default person on a frame: default shape, skin, eyes and hair colour; no outfits drawn.</summary>
    public static PersonLook DefaultPerson(string frame)
    {
        var d = Appearances.DEFAULT_APPEARANCE;
        var shape = new OrderedMap<double>();
        foreach (var key in ShapeKeys.SHAPE_KEYS) shape[key] = ShapeKeys.ShapeDefault(key);
        shape["weight"] = d.Weight;
        shape["muscle"] = d.Muscle;
        var fem = frame == "feminine";
        var makeup = new OrderedMap<Layer>();
        if (fem)
        {
            makeup["blush"] = new Layer { Id = "makeup.blush", Amount = d.Blush };
            makeup["liner"] = new Layer { Id = "makeup.liner", Amount = d.Liner };
            makeup["lips"] = JsJson.WithKeys(new Layer { Id = "makeup.lips", Amount = d.LipTint, C = new OrderedMap<string> { ["primary"] = d.LipColor } }, "id", "amount", "c");
        }
        return new PersonLook
        {
            Frame = frame,
            WearPref = frame,
            Shape = shape,
            Skin = new SkinTone { Tone = d.Skin, Shade = 0.5 },
            Eyes = new Eyes { Iris = d.Eye },
            Hair = new Pick { Id = fem ? "hair.long" : "hair.crop" },
            HairColor = new HairColor { Base = d.HairColor },
            Brows = new FollowPick { Id = "brow.natural", Follow = true },
            FacialHair = null,
            Makeup = makeup,
        };
    }

    public static LookV2 NewLook(string frame, Catalogue cat, Func<double> next)
    {
        var person = DefaultPerson(frame);
        return new LookV2 { V = 2, Person = person, Outfits = DefaultOutfits(person, cat, next), Rotate = "random" };
    }

    /// <summary>Is this garment slot one the occasion template needs?</summary>
    public static bool Needs(string occasion, string slot) => OCCASION_TEMPLATE[occasion].Need.Contains(slot);
}
