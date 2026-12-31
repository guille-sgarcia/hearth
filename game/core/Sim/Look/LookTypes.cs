using System.Collections.Generic;
using System.Text.Json.Serialization;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

// look/types.ts: the saved look. Field names and their camelCase JSON names match the TypeScript.

/// <summary>An item choice: `{ id, c?, v? }`.</summary>
public class Pick : JsObject
{
    public string Id { get; set; } = "";
    /// <summary>Colour per channel. A missing channel uses the item's channel default.</summary>
    public OrderedMap<string>? C { get; set; }
    /// <summary>Variant choice per axis id.</summary>
    public OrderedMap<string>? V { get; set; }
}

/// <summary>`Pick & { amount }`.</summary>
public class Layer : Pick
{
    public double Amount { get; set; }
}

/// <summary>`Layer & { scale, turn, mirror? }`.</summary>
public sealed class Tattoo : Layer
{
    public double Scale { get; set; }
    public double Turn { get; set; }
    public bool? Mirror { get; set; }
}

/// <summary>`Pick & { follow }`: brows and facial hair, whose colour can follow the hair.</summary>
public sealed class FollowPick : Pick
{
    public bool Follow { get; set; }
}

public sealed class SkinTone : JsObject
{
    public string Tone { get; set; } = "";
    public double Shade { get; set; }
}

public sealed class Eyes : JsObject
{
    public string Iris { get; set; } = "";
    public string? IrisR { get; set; }
}

public sealed class HairColor : JsObject
{
    public string Base { get; set; } = "";
    public string? Tips { get; set; }
}

public sealed class PersonLook : JsObject
{
    public string Frame { get; set; } = "feminine";
    /// <summary>"feminine" | "masculine" | "any".</summary>
    public string WearPref { get; set; } = "any";
    public OrderedMap<double> Shape { get; set; } = new();
    public SkinTone Skin { get; set; } = new();
    public Eyes Eyes { get; set; } = new();
    public Pick Hair { get; set; } = new();
    public HairColor HairColor { get; set; } = new();
    public FollowPick Brows { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public FollowPick? FacialHair { get; set; }
    public OrderedMap<Layer> Makeup { get; set; } = new();
    public OrderedMap<Layer> Details { get; set; } = new();
    public OrderedMap<Tattoo> Tattoos { get; set; } = new();
    public OrderedMap<Pick> Piercings { get; set; } = new();
    /// <summary>Whose face they have, part by part (<see cref="Heads"/>); null for the first residents, whose own it is.</summary>
    public string? Head { get; set; }
}

public sealed class Outfit : JsObject
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public OrderedMap<Pick> Wear { get; set; } = new();
    public OrderedMap<Pick> Acc { get; set; } = new();
    public Pick? Hair { get; set; }
    /// <summary>Overrides; a null entry means "no such layer in this outfit".</summary>
    public OrderedMap<Layer?>? Makeup { get; set; }
}

/// <summary>`Omit&lt;Outfit, "id"&gt;`: an outfit kept in a style or the library, without its id.</summary>
public sealed class OutfitPart : JsObject
{
    public string? Name { get; set; }
    public OrderedMap<Pick> Wear { get; set; } = new();
    public OrderedMap<Pick> Acc { get; set; } = new();
    public Pick? Hair { get; set; }
    public OrderedMap<Layer?>? Makeup { get; set; }

    /// <summary>`{ ...structuredClone(part), id }`.</summary>
    public Outfit ToOutfit(string id)
    {
        var outfit = JsJson.Parse<Outfit>(JsJson.Stringify(this));
        outfit.Id = id;
        JsJson.NoteKey(outfit, "id");
        return outfit;
    }

    /// <summary>`const { id, ...rest } = outfit` (deep-copied).</summary>
    public static OutfitPart Of(Outfit outfit)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(JsJson.Stringify(outfit))!.AsObject();
        json.Remove("id");
        return JsJson.Parse<OutfitPart>(json.ToJsonString());
    }
}

public sealed class LookV2 : JsObject
{
    public double V { get; set; } = 2;
    public PersonLook Person { get; set; } = new();
    public OrderedMap<List<Outfit>> Outfits { get; set; } = new();
    /// <summary>"random" | "first".</summary>
    public string Rotate { get; set; } = "random";
}

/// <summary>What the person has on now: sim state, saved on the agent.</summary>
public sealed class Wearing : JsObject
{
    public string Occasion { get; set; } = "everyday";
    public string Outfit { get; set; } = "";
}
