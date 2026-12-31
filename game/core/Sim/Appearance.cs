using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// appearance.ts: what a person looks like. Every shape value is a slider from 0 to 1 with 0.5 as the
/// plain middle. This is also the flat `RenderLook` (look/render.ts): the render extras live in
/// <see cref="Extras"/>, keyed by their TypeScript names.
/// </summary>
public sealed partial class Appearance : JsObject
{
    public string Frame { get; set; } = "feminine";
    public double Height { get; set; } = 0.5;
    public double Weight { get; set; } = 0.4;
    public double Muscle { get; set; } = 0.4;
    public double Shoulders { get; set; } = 0.5;
    public double Chest { get; set; } = 0.5;
    public double Waist { get; set; } = 0.5;
    public double Hips { get; set; } = 0.5;
    public double Legs { get; set; } = 0.5;
    public double HeadSize { get; set; } = 0.5;
    public double Jaw { get; set; } = 0.5;
    public double Chin { get; set; } = 0.5;
    public double Cheeks { get; set; } = 0.5;
    public double EyeSize { get; set; } = 0.5;
    public double EyeSpacing { get; set; } = 0.5;
    public double EyeTilt { get; set; } = 0.5;
    public double BrowWeight { get; set; } = 0.5;
    public double BrowArch { get; set; } = 0.5;
    public double NoseSize { get; set; } = 0.5;
    public double NoseWidth { get; set; } = 0.5;
    public double Lips { get; set; } = 0.5;
    public double MouthWidth { get; set; } = 0.5;
    public double Smile { get; set; } = 0.5;
    public double Ears { get; set; } = 0.5;
    public double Blush { get; set; } = 0.45;
    public double LipTint { get; set; } = 0.4;
    public double Liner { get; set; } = 0.4;
    public double Freckles { get; set; } = 0;
    public string Skin { get; set; } = "#e2ab85";
    public string Eye { get; set; } = "#6b4a26";
    public string LipColor { get; set; } = "#c2525a";
    public string Hair { get; set; } = "long";
    public string HairColor { get; set; } = "#3a2619";
    public string TopStyle { get; set; } = "tee";
    public string Top { get; set; } = "#f4f1ec";
    public string TopAccent { get; set; } = "#f4f1ec";
    public string Print { get; set; } = "none";
    public string Belt { get; set; } = "none";
    public string Necklace { get; set; } = "none";
    public string Earrings { get; set; } = "none";
    public string BottomStyle { get; set; } = "jeans";
    public string Bottom { get; set; } = "#4a5a7a";
    public string ShoeStyle { get; set; } = "sneakers";
    public string Shoes { get; set; } = "#f4f1ec";

    public Appearance Copy()
    {
        var copy = (Appearance)MemberwiseClone();
        copy.CopyExtras(this);
        return copy;
    }

    partial void CopyExtrasImpl(Appearance from);
    private void CopyExtras(Appearance from) => CopyExtrasImpl(from);

    private static readonly Dictionary<string, (Func<Appearance, object> Get, Action<Appearance, object> Set)> Fields = BuildFields();

    private static Dictionary<string, (Func<Appearance, object>, Action<Appearance, object>)> BuildFields()
    {
        var map = new Dictionary<string, (Func<Appearance, object>, Action<Appearance, object>)>();
        foreach (var property in typeof(Appearance).GetProperties())
        {
            if (property.GetIndexParameters().Length > 0 || !property.CanWrite) continue;
            if (property.PropertyType != typeof(double) && property.PropertyType != typeof(string)) continue;
            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            // Typed delegates rather than PropertyInfo.GetValue/SetValue: projection sets every field of every look.
            if (property.PropertyType == typeof(double))
            {
                var get = property.GetGetMethod()!.CreateDelegate<Func<Appearance, double>>();
                var set = property.GetSetMethod()!.CreateDelegate<Action<Appearance, double>>();
                map[name] = ((a) => get(a), (a, v) => set(a, v switch
                {
                    double d => d,
                    int i => i,
                    long l => l,
                    float f => f,
                    _ => throw new ArgumentException($"{name} takes a number"),
                }));
            }
            else
            {
                var get = property.GetGetMethod()!.CreateDelegate<Func<Appearance, string>>();
                var set = property.GetSetMethod()!.CreateDelegate<Action<Appearance, string>>();
                map[name] = ((a) => get(a), (a, v) => set(a, v as string ?? (v == null ? null! : throw new ArgumentException($"{name} takes a string"))));
            }
        }
        return map;
    }

    /// <summary>A v1 field by its TypeScript name (a slider as a double, the rest as strings).</summary>
    public object? GetField(string key) => Fields.TryGetValue(key, out var f) ? f.Get(this) : null;

    public void SetField(string key, object value)
    {
        if (Fields.TryGetValue(key, out var f)) f.Set(this, value);
    }

    public double Slider(string key) => (double)Fields[key].Get(this);

    public void SetSlider(string key, double value) => Fields[key].Set(this, value);

    public static bool IsField(string key) => Fields.ContainsKey(key);
}

/// <summary>appearance.ts functions and tables.</summary>
public static class Appearances
{
    public static readonly string[] HAIR_STYLES = { "long", "waves", "bob", "pony", "tie", "curls", "crop", "sidepart", "buzz", "bald", "coils", "locs" };
    public static readonly string[] TOP_STYLES = { "tee", "tank", "sweater", "croptop", "cardigan", "collar", "hoodie", "dress" };
    public static readonly string[] BOTTOM_STYLES = { "jeans", "trousers", "leggings", "shorts", "mini", "skirt" };
    public static readonly string[] SHOE_STYLES = { "sneakers", "flats", "heels", "boots", "barefoot" };
    public static readonly string[] PRINTS = { "none", "stripes", "dots", "heart", "star" };
    public static readonly string[] BELTS = { "none", "brown", "black", "white", "pink" };
    public static readonly string[] NECKLACES = { "none", "chain", "pendant", "pearls" };
    public static readonly string[] EARRINGS = { "none", "studs", "hoops" };
    public static readonly string[] BODY_SLIDERS = { "height", "weight", "muscle", "shoulders", "chest", "waist", "hips", "legs" };
    public static readonly string[] FACE_SLIDERS = { "headSize", "jaw", "chin", "cheeks", "eyeSize", "eyeSpacing", "eyeTilt", "browWeight", "browArch", "noseSize", "noseWidth", "lips", "mouthWidth", "smile", "ears" };
    public static readonly string[] MAKEUP_SLIDERS = { "blush", "lipTint", "liner", "freckles" };
    public static readonly string[] SLIDERS = BODY_SLIDERS.Concat(FACE_SLIDERS).Concat(MAKEUP_SLIDERS).ToArray();

    public static readonly string[] SKIN_TONES = { "#f6d7c3", "#efc4a4", "#e2ab85", "#cf9468", "#b57a4f", "#94603c", "#6f432b", "#4a2c1e" };
    public static readonly string[] HAIR_COLORS = { "#17120f", "#3a2619", "#5a3a22", "#8a5a2e", "#b5522a", "#d9a860", "#efe0b4", "#8c8c92", "#c9416b", "#3f6fb0" };
    public static readonly string[] EYE_COLORS = { "#4a2c17", "#6b4a26", "#5d7a3c", "#3f7f6a", "#4f7fae", "#7f8e9c", "#2a2420" };
    public static readonly string[] LIP_COLORS = { "#b8615c", "#c9425a", "#a8323a", "#d98a7e", "#8a3d52", "#e06a8c" };
    public static readonly string[] CLOTH_COLORS = { "#f4f1ec", "#1f1d22", "#c8202c", "#f2a7c0", "#e86a9a", "#f0c94a", "#3f8a5c", "#2f6f8f", "#2c3e6b", "#4a5a7a", "#7a5a9a", "#b0623a", "#8a7a66", "#d9cdb8" };

    public static Appearance DEFAULT_APPEARANCE => new();

    /// <summary>`{ ...DEFAULT_APPEARANCE, ...patch }`: patch keys are TypeScript names.</summary>
    public static Appearance MakeAppearance(IEnumerable<(string Key, object Value)>? patch = null)
    {
        var look = new Appearance();
        if (patch != null) foreach (var (key, value) in patch) look.SetField(key, value is int i ? (double)i : value);
        return look;
    }

    private static double Clamp01(double value) => Math.Min(1, Math.Max(0, value));

    private static readonly Regex Color = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

    public static bool IsColor(object? value) => value is string s && Color.IsMatch(s);

    private static string Pick(object? value, string[] options, string fallback) =>
        value is string s && options.Contains(s) ? s : fallback;

    private static readonly Dictionary<string, double> THIRDS = new()
    {
        ["short"] = 0.2, ["lean"] = 0.2, ["soft"] = 0.2, ["narrow"] = 0.2, ["flat"] = 0.2, ["small"] = 0.25, ["button"] = 0.25, ["slight"] = 0.3,
        ["average"] = 0.5, ["fit"] = 0.5, ["round"] = 0.5, ["straight"] = 0.5, ["steady"] = 0.5,
        ["tall"] = 0.8, ["heavy"] = 0.8, ["muscular"] = 0.85, ["wide"] = 0.8, ["full"] = 0.8, ["strong"] = 0.8, ["broad"] = 0.7,
    };

    private static double Level(object? value, double fallback)
    {
        if (value is double d && double.IsFinite(d)) return Clamp01(d);
        if (value is string s && THIRDS.TryGetValue(s, out var third)) return third;
        return fallback;
    }

    private static object? Read(JsonElement src, string key)
    {
        if (src.ValueKind != JsonValueKind.Object || !src.TryGetProperty(key, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Null => null,
            _ => v,
        };
    }

    /// <summary>Read a look from a save, carrying the words older saves used across.</summary>
    public static Appearance NormalizeAppearance(JsonElement src)
    {
        var b = DEFAULT_APPEARANCE;
        var output = new Appearance();
        foreach (var key in SLIDERS) output.SetSlider(key, Level(Read(src, key), b.Slider(key)));
        bool Has(string k) => src.ValueKind == JsonValueKind.Object && src.TryGetProperty(k, out _);
        if (!Has("weight") && Has("fat")) output.Weight = Level(Read(src, "fat"), b.Weight);
        if (!Has("eyeSize") && Has("eyes")) output.EyeSize = Level(Read(src, "eyes"), b.EyeSize);
        if (!Has("noseSize") && Has("nose")) output.NoseSize = Level(Read(src, "nose"), b.NoseSize);
        if (!Has("lips") && Has("mouth")) output.Lips = Level(Read(src, "mouth"), b.Lips);
        if (!Has("jaw") && Read(src, "face") is string face) output.Jaw = face == "angular" ? 0.3 : face == "round" ? 0.75 : 0.5;
        var sex = Read(src, "sex") as string;
        output.Frame = Pick(Read(src, "frame") ?? (sex == "male" ? "masculine" : sex == "female" ? "feminine" : null), new[] { "feminine", "masculine" }, b.Frame);
        output.Hair = Pick(Read(src, "hair"), HAIR_STYLES, b.Hair);
        output.TopStyle = Pick(Read(src, "topStyle") ?? OldTop(Read(src, "clothes")), TOP_STYLES, b.TopStyle);
        output.BottomStyle = Pick(Read(src, "bottomStyle"), BOTTOM_STYLES, b.BottomStyle);
        output.ShoeStyle = Pick(Read(src, "shoeStyle"), SHOE_STYLES, b.ShoeStyle);
        output.Print = Pick(Read(src, "print"), PRINTS, b.Print);
        output.Belt = Pick(Read(src, "belt"), BELTS, b.Belt);
        output.Necklace = Pick(Read(src, "necklace"), NECKLACES, b.Necklace);
        output.Earrings = Pick(Read(src, "earrings"), EARRINGS, b.Earrings);
        if (!Has("freckles")) output.Freckles = 0;
        foreach (var key in new[] { "skin", "eye", "lipColor", "hairColor", "top", "topAccent", "bottom", "shoes" })
        {
            var v = Read(src, key);
            if (IsColor(v)) output.SetField(key, v!);
        }
        return output;
    }

    private static string? OldTop(object? clothes) => clothes switch
    {
        "collar" => "collar",
        "wrap" => "cardigan",
        "tunic" => "sweater",
        "tee" => "tee",
        _ => null,
    };

    /// <summary>A deterministic stranger. `next` returns numbers in [0, 1).</summary>
    public static Appearance RandomAppearance(Func<double> next)
    {
        T One<T>(IReadOnlyList<T> list) => list[(int)(Math.Floor(next() * list.Count) % list.Count)];
        double Mid() => Clamp01(0.5 + (next() + next() - 1) * 0.42);
        var frame = next() < 0.5 ? "feminine" : "masculine";
        var output = new Appearance { Frame = frame };
        foreach (var key in SLIDERS) output.SetSlider(key, Mid());
        output.Blush = frame == "feminine" ? next() * 0.6 : next() * 0.15;
        output.LipTint = frame == "feminine" ? 0.2 + next() * 0.7 : next() * 0.15;
        output.Liner = frame == "feminine" ? 0.2 + next() * 0.6 : next() * 0.2;
        output.Freckles = next() < 0.3 ? 0.4 + next() * 0.6 : 0;
        output.Print = next() < 0.45 ? One(PRINTS) : "none";
        output.Belt = next() < 0.5 ? One(BELTS) : "none";
        output.Necklace = frame == "feminine" && next() < 0.6 ? One(NECKLACES) : next() < 0.15 ? "chain" : "none";
        output.Earrings = frame == "feminine" && next() < 0.6 ? One(EARRINGS) : "none";
        output.Skin = One(SKIN_TONES);
        output.Eye = One(EYE_COLORS);
        output.LipColor = One(LIP_COLORS);
        output.HairColor = One(HAIR_COLORS.Take(8).ToArray());
        output.Hair = frame == "feminine" ? One(new[] { "long", "waves", "bob", "pony", "tie", "curls" }) : One(new[] { "crop", "sidepart", "buzz", "curls", "crop" });
        output.TopStyle = frame == "feminine" ? One(TOP_STYLES) : One(new[] { "tee", "sweater", "collar", "hoodie", "tank" });
        output.BottomStyle = frame == "feminine" ? One(BOTTOM_STYLES) : One(new[] { "jeans", "trousers", "shorts" });
        if (output.TopStyle == "dress") output.BottomStyle = "leggings";
        output.ShoeStyle = frame == "feminine" ? One(new[] { "sneakers", "flats", "heels", "boots" }) : One(new[] { "sneakers", "boots", "sneakers" });
        output.Top = One(CLOTH_COLORS);
        output.TopAccent = One(CLOTH_COLORS);
        output.Bottom = One(CLOTH_COLORS.Take(2).Concat(CLOTH_COLORS.Skip(7)).ToArray());
        output.Shoes = One(new[] { "#f4f1ec", "#1f1d22", "#8a5a3a", "#c8202c", "#f2a7c0" });
        return output;
    }

    /// <summary>Stable text for an appearance, used to tell whether a mesh needs rebuilding.</summary>
    public static string AppearanceKey(Appearance look, IReadOnlyList<string> keys) =>
        string.Join("|", keys.Select((key) =>
        {
            var value = look.GetField(key);
            return value is double d ? d.ToString("F3", CultureInfo.InvariantCulture) : value?.ToString() ?? "";
        }));
}
