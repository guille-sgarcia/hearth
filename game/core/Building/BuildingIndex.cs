using System;
using System.Collections.Generic;
using System.Text.Json;
using Hearth.Core.Js;

namespace Hearth.Core.Building;

/// <summary>
/// index.ts: the building part of a save. The rest of index.ts re-exports the other files; in C#
/// those are the static classes of this namespace (Rooms, Validate, Revise, Stories, ...).
/// The Three.js view (view.ts, preview.ts, settle.ts, and the loader in assets.ts) is not ported
/// here: it belongs to the Godot game, which never lives in Hearth.Core.
/// </summary>
public static class BuildingIndex
{
    public static string SerializeBuilding(HouseholdModel model) => JsJson.Stringify(model);

    private static bool IsPoint(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty("x", out var x) && x.ValueKind == JsonValueKind.Number &&
        value.TryGetProperty("z", out var z) && z.ValueKind == JsonValueKind.Number;

    private static bool IsArray(JsonElement root, string key) =>
        root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array;

    private static bool Truthy(JsonElement root, string key) =>
        root.TryGetProperty(key, out var value) &&
        value.ValueKind is not (JsonValueKind.Null or JsonValueKind.False or JsonValueKind.Undefined) &&
        !(value.ValueKind == JsonValueKind.String && value.GetString() == "") &&
        !(value.ValueKind == JsonValueKind.Number && (value.GetDouble() == 0));

    public static HouseholdModel DeserializeBuilding(string raw)
    {
        using var document = JsonDocument.Parse(raw);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid building save");
        if (!root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number || schema.GetDouble() != Model.BUILDING_SCHEMA)
        {
            throw new FormatException("Unsupported building schema");
        }
        if (!root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("residencePlaceId", out var place) || place.ValueKind != JsonValueKind.String)
        {
            throw new FormatException("Invalid building save");
        }
        if (!root.TryGetProperty("cityAnchor", out var anchor) || anchor.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid building save");
        if (!IsPoint(anchor) || !anchor.TryGetProperty("yaw", out var yaw) || yaw.ValueKind != JsonValueKind.Number) throw new FormatException("Invalid building save");
        if (!IsArray(root, "walls") || !IsArray(root, "openings") || !IsArray(root, "furniture")) throw new FormatException("Invalid building save");
        if (!Truthy(root, "storage") || !Truthy(root, "beds")) throw new FormatException("Invalid building save");
        var house = root.Deserialize<HouseholdModel>(JsJson.Options) ?? throw new FormatException("Invalid building save");
        // A key the save lacks is added at the end, as the TypeScript assigns it.
        if (!IsArray(root, "stairs"))
        {
            JsJson.AddKey(house, "stairs");
            house.Stairs = new List<StairRun>();
        }
        if (!IsArray(root, "floors"))
        {
            JsJson.AddKey(house, "floors");
            house.Floors = new List<FloorSpan>();
        }
        if (!IsArray(root, "roofs"))
        {
            JsJson.AddKey(house, "roofs");
            house.Roofs = new List<RoofSpan>();
        }
        if (!root.TryGetProperty("floorFinishes", out var finishes) || finishes.ValueKind != JsonValueKind.Object)
        {
            JsJson.AddKey(house, "floorFinishes");
            house.FloorFinishes = new OrderedMap<string>();
        }
        Rooms.MigrateRoomIds(house);
        return house;
    }
}
