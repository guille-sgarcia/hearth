using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>The render extras (look/render.ts RenderExtras) of a flat look: every key that is not a v1 field.</summary>
public sealed partial class Appearance
{
    /// <summary>Render keys beyond v1, by their TypeScript names (string or double values). Not saved.</summary>
    [JsonIgnore]
    public OrderedMap<object> Extras { get; set; } = new();

    partial void CopyExtrasImpl(Appearance from) => Extras = from.Extras.Clone(v => v);

    /// <summary>Any render key: a v1 field or an extra.</summary>
    public object? Get(string key) => IsField(key) ? GetField(key) : Extras.Get(key);

    public void Set(string key, object value)
    {
        if (IsField(key)) SetField(key, value);
        else Extras[key] = value;
    }

    /// <summary>The flat look as one ordered map (v1 keys then extras), as the TypeScript object reads.</summary>
    public OrderedMap<object> ToRender()
    {
        var map = new OrderedMap<object>();
        foreach (var key in LookData.DEFAULT_RENDER.Keys) map[key] = Get(key) ?? LookData.DEFAULT_RENDER[key];
        foreach (var key in Extras.Keys) if (!map.ContainsKey(key)) map[key] = Extras[key];
        return map;
    }

    public static Appearance FromRender(OrderedMap<object> render)
    {
        var look = new Appearance();
        foreach (var key in render.Keys) look.Set(key, render[key]);
        return look;
    }

    /// <summary>The v1 fields as a JSON object (for normalizeAppearance).</summary>
    public JsonElement ToV1Json()
    {
        var map = new Dictionary<string, object?>();
        foreach (var key in LookData.DEFAULT_RENDER.Keys) if (IsField(key)) map[key] = GetField(key);
        return JsonSerializer.SerializeToElement(map);
    }
}

/// <summary>render.ts tables.</summary>
public static class Render
{
    /// <summary>`{ ...DEFAULT_RENDER }`.</summary>
    public static OrderedMap<object> DefaultRender() => LookData.DEFAULT_RENDER.Clone(v => v);
}
