using Godot;

namespace Hearth.View;

/// <summary>
/// Reads the city's Blender custom properties. They travel Blender → glTF
/// node <c>extras</c> → Godot, which keeps them as one node meta entry named
/// <c>extras</c> (a Dictionary). Numbers arrive as floats (<c>hearth_exterior</c>
/// is 1.0, not 1). The web build reads the same keys from <c>userData</c>.
/// </summary>
public static class HearthMeta
{
    static readonly StringName ExtrasKey = "extras";

    /// <summary>The node's extras, or null when it has none.</summary>
    public static Godot.Collections.Dictionary? Extras(Node node) =>
        node.HasMeta(ExtrasKey) ? node.GetMeta(ExtrasKey).AsGodotDictionary() : null;

    /// <summary>A string property, "" when absent.</summary>
    public static string Str(Node node, string key)
    {
        var extras = Extras(node);
        if (extras is null || !extras.TryGetValue(key, out var value)) return "";
        return value.VariantType == Variant.Type.String ? value.AsString() : value.ToString();
    }

    /// <summary>A number property (1 for "1" or 1.0), <paramref name="fallback"/> when absent.</summary>
    public static double Num(Node node, string key, double fallback = 0)
    {
        var extras = Extras(node);
        if (extras is null || !extras.TryGetValue(key, out var value)) return fallback;
        return value.VariantType switch
        {
            Variant.Type.Float => value.AsDouble(),
            Variant.Type.Int => value.AsInt64(),
            Variant.Type.Bool => value.AsBool() ? 1 : 0,
            Variant.Type.String => double.TryParse(value.AsString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : fallback,
            _ => fallback,
        };
    }

    /// <summary><c>hearth_kind</c>: wall, trim, roof, ceiling, floor, door, door_panel, light_socket, lamp, chunk, ...</summary>
    public static string Kind(Node node) => Str(node, "hearth_kind");

    /// <summary><c>hearth_structure</c>: the house, pavilion or workplace a piece belongs to.</summary>
    public static string Structure(Node node) => Str(node, "hearth_structure");
}
