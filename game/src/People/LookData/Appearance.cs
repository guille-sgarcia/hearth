// A minimal C# copy of the look data the figure reads (src/sim/appearance.ts,
// src/sim/look/shape-keys.ts and the shape keys of src/sim/look/render.ts).
//
// NOTE: this is a stand-in. It will be replaced by the Hearth.Core types when the
// sim port lands in game/core; field names and their camelCase JSON names are kept
// identical to the TypeScript so the swap is mechanical.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hearth.People.LookData;

/// <summary>What a person looks like (src/sim/appearance.ts). Sliders run 0..1 with 0.5 the plain middle.</summary>
public sealed class Appearance
{
    [JsonPropertyName("frame")] public string Frame { get; set; } = "feminine";
    [JsonPropertyName("height")] public double Height { get; set; } = 0.5;
    [JsonPropertyName("weight")] public double Weight { get; set; } = 0.4;
    [JsonPropertyName("muscle")] public double Muscle { get; set; } = 0.4;
    [JsonPropertyName("shoulders")] public double Shoulders { get; set; } = 0.5;
    [JsonPropertyName("chest")] public double Chest { get; set; } = 0.5;
    [JsonPropertyName("waist")] public double Waist { get; set; } = 0.5;
    [JsonPropertyName("hips")] public double Hips { get; set; } = 0.5;
    [JsonPropertyName("legs")] public double Legs { get; set; } = 0.5;
    [JsonPropertyName("headSize")] public double HeadSize { get; set; } = 0.5;
    [JsonPropertyName("jaw")] public double Jaw { get; set; } = 0.5;
    [JsonPropertyName("chin")] public double Chin { get; set; } = 0.5;
    [JsonPropertyName("cheeks")] public double Cheeks { get; set; } = 0.5;
    [JsonPropertyName("eyeSize")] public double EyeSize { get; set; } = 0.5;
    [JsonPropertyName("eyeSpacing")] public double EyeSpacing { get; set; } = 0.5;
    [JsonPropertyName("eyeTilt")] public double EyeTilt { get; set; } = 0.5;
    [JsonPropertyName("browWeight")] public double BrowWeight { get; set; } = 0.5;
    [JsonPropertyName("browArch")] public double BrowArch { get; set; } = 0.5;
    [JsonPropertyName("noseSize")] public double NoseSize { get; set; } = 0.5;
    [JsonPropertyName("noseWidth")] public double NoseWidth { get; set; } = 0.5;
    [JsonPropertyName("lips")] public double Lips { get; set; } = 0.5;
    [JsonPropertyName("mouthWidth")] public double MouthWidth { get; set; } = 0.5;
    [JsonPropertyName("smile")] public double Smile { get; set; } = 0.5;
    [JsonPropertyName("ears")] public double Ears { get; set; } = 0.5;
    [JsonPropertyName("blush")] public double Blush { get; set; } = 0.45;
    [JsonPropertyName("lipTint")] public double LipTint { get; set; } = 0.4;
    [JsonPropertyName("liner")] public double Liner { get; set; } = 0.4;
    [JsonPropertyName("freckles")] public double Freckles { get; set; } = 0;
    [JsonPropertyName("skin")] public string Skin { get; set; } = "#e2ab85";
    [JsonPropertyName("eye")] public string Eye { get; set; } = "#6b4a26";
    [JsonPropertyName("lipColor")] public string LipColor { get; set; } = "#c2525a";
    [JsonPropertyName("hair")] public string Hair { get; set; } = "long";
    [JsonPropertyName("hairColor")] public string HairColor { get; set; } = "#3a2619";
    [JsonPropertyName("topStyle")] public string TopStyle { get; set; } = "tee";
    [JsonPropertyName("top")] public string Top { get; set; } = "#f4f1ec";
    [JsonPropertyName("topAccent")] public string TopAccent { get; set; } = "#f4f1ec";
    [JsonPropertyName("print")] public string Print { get; set; } = "none";
    [JsonPropertyName("belt")] public string Belt { get; set; } = "none";
    [JsonPropertyName("necklace")] public string Necklace { get; set; } = "none";
    [JsonPropertyName("earrings")] public string Earrings { get; set; } = "none";
    [JsonPropertyName("bottomStyle")] public string BottomStyle { get; set; } = "jeans";
    [JsonPropertyName("bottom")] public string Bottom { get; set; } = "#4a5a7a";
    [JsonPropertyName("shoeStyle")] public string ShoeStyle { get; set; } = "sneakers";
    [JsonPropertyName("shoes")] public string Shoes { get; set; } = "#f4f1ec";

    /// <summary>
    /// The extra render keys of RenderExtras (the new shape keys such as "neckWidth", "tipLift"...),
    /// flat on the same JSON object as in TypeScript. A key that is missing is untouched.
    /// </summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    [JsonIgnore] public bool Feminine => Frame != "masculine";

    /// <summary>A slider by its TypeScript name: a v1 slider, or an extra shape key; null if the look does not carry it.</summary>
    public double? Slider(string key)
    {
        if (V1.TryGetValue(key, out var get)) return get(this);
        if (Extra is not null && Extra.TryGetValue(key, out var e) && e.ValueKind == JsonValueKind.Number) return e.GetDouble();
        return null;
    }

    /// <summary>A text extra by its TypeScript name (a style or a colour), or the default when the look does not carry it.</summary>
    public string Text(string key, string fallback = "")
    {
        if (Extra is not null && Extra.TryGetValue(key, out var e) && e.ValueKind == JsonValueKind.String) return e.GetString() ?? fallback;
        return fallback;
    }

    public void SetExtra(string key, string value)
    {
        Extra ??= new Dictionary<string, JsonElement>();
        Extra[key] = JsonSerializer.SerializeToElement(value);
    }

    public void SetExtra(string key, double value)
    {
        Extra ??= new Dictionary<string, JsonElement>();
        Extra[key] = JsonSerializer.SerializeToElement(value);
    }

    static readonly Dictionary<string, Func<Appearance, double>> V1 = new()
    {
        ["height"] = a => a.Height, ["weight"] = a => a.Weight, ["muscle"] = a => a.Muscle, ["shoulders"] = a => a.Shoulders,
        ["chest"] = a => a.Chest, ["waist"] = a => a.Waist, ["hips"] = a => a.Hips, ["legs"] = a => a.Legs,
        ["headSize"] = a => a.HeadSize, ["jaw"] = a => a.Jaw, ["chin"] = a => a.Chin, ["cheeks"] = a => a.Cheeks,
        ["eyeSize"] = a => a.EyeSize, ["eyeSpacing"] = a => a.EyeSpacing, ["eyeTilt"] = a => a.EyeTilt,
        ["browWeight"] = a => a.BrowWeight, ["browArch"] = a => a.BrowArch, ["noseSize"] = a => a.NoseSize,
        ["noseWidth"] = a => a.NoseWidth, ["lips"] = a => a.Lips, ["mouthWidth"] = a => a.MouthWidth,
        ["smile"] = a => a.Smile, ["ears"] = a => a.Ears,
    };

    public Appearance Clone()
    {
        var c = (Appearance)MemberwiseClone();
        if (Extra is not null) c.Extra = new Dictionary<string, JsonElement>(Extra);
        return c;
    }

    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public static Appearance FromJson(string json) => JsonSerializer.Deserialize<Appearance>(json, Json) ?? new Appearance();

    /// <summary>Text that changes whenever anything the figure is built from changes.</summary>
    public string Key() => ToJson();
}

/// <summary>The shape keys (src/sim/look/shape-keys.ts) the figure reads.</summary>
public static class ShapeKeys
{
    public static readonly HashSet<string> Unipolar = new()
    {
        "outlineOval", "outlineRound", "outlineSquare", "outlineDiamond", "outlineHeart",
        "outlineLong", "outlineTriangle", "dimples", "chinCleft", "earPoint",
    };
}

/// <summary>Colours as the TypeScript writes them ("#rrggbb", sRGB).</summary>
public static class Hex
{
    public static Godot.Color Srgb(string hex)
    {
        if (hex.Length == 7 && hex[0] == '#' && int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            return new Godot.Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
        return new Godot.Color(1, 0, 1);
    }
    public static Godot.Color Linear(string hex) => Srgb(hex).SrgbToLinear();
}
