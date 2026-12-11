using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>types.ts ShapePreset. Scope "body" | "face" | "feature"; body and face presets reset their scope to defaults first.</summary>
public sealed record ShapePreset(string Id, string Label, string Scope, string? Group, IReadOnlyList<string>? Frames, OrderedMap<double> Patch);

/// <summary>types.ts StyledLook: replaces hair, makeup and the listed occasions' outfits; never shape, skin, eyes, piercings or tattoos.</summary>
public sealed class StyledLook : JsObject
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public List<string>? Frames { get; set; }
    public List<string> Moods { get; set; } = new();
    public Pick? Hair { get; set; }
    public HairColor? HairColor { get; set; }
    /// <summary>Null with the key present means "no facial hair"; a missing key leaves it alone (<see cref="HasFacialHair"/>).</summary>
    [JsKeepNull]
    public FollowPick? FacialHair { get; set; }
    public OrderedMap<Layer>? Makeup { get; set; }
    public OrderedMap<OutfitPart> Outfits { get; set; } = new();

    /// <summary>`styled.facialHair !== undefined`.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasFacialHair => FacialHair != null || (JsonKeyOrder != null && JsonKeyOrder.Contains("facialHair"));

    /// <summary>Set facial hair, null included (null then means "none", not "leave alone").</summary>
    public void SetFacialHair(FollowPick? value)
    {
        FacialHair = value;
        JsJson.AddKey(this, "facialHair");
    }
}

/// <summary>presets/body.ts, face.ts, features.ts and styled.ts (the data is generated from the TypeScript).</summary>
public static class LookPresets
{
    public static IReadOnlyList<ShapePreset> BODY_PRESETS => LookData.BODY_PRESETS;
    public static IReadOnlyList<ShapePreset> FACE_PRESETS => LookData.FACE_PRESETS;
    public static IReadOnlyList<ShapePreset> FEATURE_PRESETS => LookData.FEATURE_PRESETS;
    public static IReadOnlyList<StyledLook> STYLED_LOOKS => LookData.STYLED_LOOKS;

    /// <summary>The body presets offered on a frame.</summary>
    public static IReadOnlyList<ShapePreset> BodyPresetsFor(string frame) =>
        BODY_PRESETS.Where((p) => p.Frames == null || p.Frames.Contains(frame)).ToList();

    /// <summary>The feature presets of one shape group.</summary>
    public static IReadOnlyList<ShapePreset> FeaturePresetsFor(string group) =>
        FEATURE_PRESETS.Where((p) => p.Group == group).ToList();
}
