using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hearth.Core.Js;

/// <summary>
/// A plain object from a save. It remembers the order its keys were read in (JavaScript writes keys
/// in insertion order, and a save carries whatever order the TypeScript build produced) and any key
/// the port does not know, so reading a save and writing it back gives the same text.
/// A record copied with `with` keeps both, as a spread keeps keys in JavaScript.
/// </summary>
public abstract record JsonRecord : IJsonKeyed
{
    string[]? IJsonKeyed.JsonKeyOrder { get => JsonKeyOrder; set => JsonKeyOrder = value; }
    OrderedMap<JsonElement>? IJsonKeyed.JsonExtra { get => JsonExtra; set => JsonExtra = value; }

    [JsonIgnore]
    internal string[]? JsonKeyOrder { get; set; }

    [JsonIgnore]
    internal OrderedMap<JsonElement>? JsonExtra { get; set; }

    /// <summary>Write these keys first, in this order, as the object literal that made it did.</summary>
    protected void KeyOrder(params string[] keys) => JsonKeyOrder = keys;
}

/// <summary>Anything read and written key by key, keeping the order its keys were read in.</summary>
public interface IJsonKeyed
{
    string[]? JsonKeyOrder { get; set; }
    OrderedMap<JsonElement>? JsonExtra { get; set; }
}

/// <summary>A mutable plain object: a class, compared by reference as JavaScript compares objects.</summary>
public abstract class JsObject : IJsonKeyed
{
    [JsonIgnore]
    internal string[]? JsonKeyOrder { get; set; }

    [JsonIgnore]
    internal OrderedMap<JsonElement>? JsonExtra { get; set; }

    string[]? IJsonKeyed.JsonKeyOrder { get => JsonKeyOrder; set => JsonKeyOrder = value; }
    OrderedMap<JsonElement>? IJsonKeyed.JsonExtra { get => JsonExtra; set => JsonExtra = value; }

    /// <summary>`{ ...value }`: the same keys in the same order, members shared.</summary>
    public JsObject ShallowCopy() => (JsObject)MemberwiseClone();
}

/// <summary>`JSON.stringify` / `JSON.parse` for the port: camelCase, undefined (null) omitted.</summary>
public static class JsJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false,
            NumberHandling = JsonNumberHandling.Strict,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new JsDoubleConverter());
        options.Converters.Add(new OrderedMapConverterFactory());
        options.Converters.Add(new JsonRecordConverterFactory());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    public static string Stringify<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("null");

    /// <summary>
    /// Call before setting a property that may be missing: JavaScript puts a key that is new to an
    /// object after the keys it already has, wherever the type declares it.
    /// </summary>
    public static void AddKey(IJsonKeyed record, string key)
    {
        var keys = RecordShape.Of(record.GetType()).PresentKeys(record);
        if (!keys.Contains(key)) keys.Add(key);
        record.JsonKeyOrder = keys.ToArray();
    }

    /// <summary>
    /// A property that may be missing was set: when the record keeps a key order (it was read from
    /// JSON, or made with one), a key new to it goes after the keys it already has, as in JavaScript.
    /// </summary>
    public static void NoteKey(JsObject record, string key)
    {
        var order = record.JsonKeyOrder;
        if (order == null || Array.IndexOf(order, key) >= 0) return;
        var next = new string[order.Length + 1];
        order.CopyTo(next, 0);
        next[^1] = key;
        record.JsonKeyOrder = next;
    }

    /// <summary>Give a record made in code the key order of the JavaScript literal it stands for.</summary>
    public static T WithKeys<T>(T record, params string[] keys) where T : JsObject
    {
        record.JsonKeyOrder = keys;
        return record;
    }

    /// <summary>`delete record.key`: the key loses its place, and comes back at the end if set again.</summary>
    public static void DeleteKey(IJsonKeyed record, string key)
    {
        if (record.JsonKeyOrder == null) return;
        record.JsonKeyOrder = record.JsonKeyOrder.Where((item) => item != key).ToArray();
    }

    /// <summary>`structuredClone` through the save format.</summary>
    public static T Clone<T>(T value) => Parse<T>(Stringify(value));
}

/// <summary>Numbers as JavaScript writes them: 1 not 1.0, 1e-7, no -0, NaN and Infinity as null.</summary>
public sealed class JsDoubleConverter : JsonConverter<double>
{
    public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? double.NaN : reader.GetDouble();

    public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
    {
        if (!double.IsFinite(value))
        {
            writer.WriteNullValue();
            return;
        }
        writer.WriteRawValue(JsNumber.Format(value), skipInputValidation: true);
    }
}

public sealed class OrderedMapConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(OrderedMap<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(OrderedMapConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;
}

public sealed class OrderedMapConverter<TValue> : JsonConverter<OrderedMap<TValue>>
{
    public override OrderedMap<TValue>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Expected an object");
        var map = new OrderedMap<TValue>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject) return map;
            var key = reader.GetString()!;
            reader.Read();
            map[key] = JsonSerializer.Deserialize<TValue>(ref reader, options)!;
        }
        throw new JsonException("Unterminated object");
    }

    public override void Write(Utf8JsonWriter writer, OrderedMap<TValue> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var (key, item) in value)
        {
            writer.WritePropertyName(key);
            JsonSerializer.Serialize(writer, item, options);
        }
        writer.WriteEndObject();
    }
}

public sealed class JsonRecordConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeof(IJsonKeyed).IsAssignableFrom(typeToConvert)
        && !typeToConvert.IsAbstract
        && typeToConvert.GetCustomAttribute<JsonConverterAttribute>(inherit: false) == null;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(JsonRecordConverter<>).MakeGenericType(typeToConvert))!;
}

/// <summary>The JSON keys of a record type, in declaration order (base type first).</summary>
internal sealed class RecordShape
{
    internal sealed record Slot(string Name, PropertyInfo Property, bool AlwaysWrite)
    {
        public bool CanRead => Property.SetMethod is { IsPublic: true };
    }

    private static readonly ConcurrentDictionary<Type, RecordShape> Cache = new();

    public Slot[] Slots { get; }
    public Dictionary<string, Slot> ByName { get; }

    private RecordShape(Type type)
    {
        Slots = BuildSlots(type);
        ByName = Slots.ToDictionary((slot) => slot.Name, StringComparer.Ordinal);
    }

    public static RecordShape Of(Type type) => Cache.GetOrAdd(type, (key) => new RecordShape(key));

    private static Slot[] BuildSlots(Type target)
    {
        var chain = new List<Type>();
        for (var type = target; type != null && type != typeof(object); type = type.BaseType) chain.Insert(0, type);
        var slots = new List<Slot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in chain)
        {
            var declared = type
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .OrderBy((property) => property.MetadataToken);
            foreach (var declaredProperty in declared)
            {
                if (declaredProperty.GetIndexParameters().Length > 0) continue;
                if (declaredProperty.Name == "EqualityContract") continue;
                // The most derived declaration (an override) carries the attributes and the accessors.
                var property = target.GetProperty(declaredProperty.Name, BindingFlags.Public | BindingFlags.Instance) ?? declaredProperty;
                var ignore = property.GetCustomAttribute<JsonIgnoreAttribute>();
                if (ignore != null && ignore.Condition == JsonIgnoreCondition.Always) continue;
                var named = property.GetCustomAttribute<JsonPropertyNameAttribute>();
                var name = named?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                if (!seen.Add(name)) continue;
                slots.Add(new Slot(name, property, ignore != null && ignore.Condition == JsonIgnoreCondition.Never));
            }
        }
        return slots.ToArray();
    }

    /// <summary>The keys the record would write now, in the order it would write them.</summary>
    public List<string> PresentKeys(IJsonKeyed value)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool Present(string key) =>
            ByName.TryGetValue(key, out var slot)
                ? slot.AlwaysWrite || slot.Property.GetValue(value) != null
                : value.JsonExtra != null && value.JsonExtra.ContainsKey(key);
        if (value.JsonKeyOrder != null)
        {
            // A key set to undefined still holds its place in a JavaScript object.
            foreach (var key in value.JsonKeyOrder)
            {
                if (seen.Add(key)) keys.Add(key);
            }
        }
        foreach (var slot in Slots)
        {
            if (seen.Add(slot.Name) && Present(slot.Name)) keys.Add(slot.Name);
        }
        if (value.JsonExtra != null)
        {
            foreach (var (key, _) in value.JsonExtra)
            {
                if (seen.Add(key)) keys.Add(key);
            }
        }
        return keys;
    }
}

/// <summary>Reads and writes a <see cref="JsonRecord"/> key by key, keeping the order it was read in.</summary>
public sealed class JsonRecordConverter<T> : JsonConverter<T> where T : class, IJsonKeyed
{
    private static readonly RecordShape Shape = RecordShape.Of(typeof(T));
    private static RecordShape.Slot[] Slots => Shape.Slots;
    private static Dictionary<string, RecordShape.Slot> ByName => Shape.ByName;

    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException($"Expected an object for {typeof(T).Name}");
        using var document = JsonDocument.ParseValue(ref reader);
        var value = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
        var order = new List<string>();
        OrderedMap<JsonElement>? extra = null;
        foreach (var member in document.RootElement.EnumerateObject())
        {
            order.Add(member.Name);
            if (ByName.TryGetValue(member.Name, out var slot))
            {
                if (slot.CanRead) slot.Property.SetValue(value, member.Value.Deserialize(slot.Property.PropertyType, options));
                continue;
            }
            extra ??= new OrderedMap<JsonElement>();
            extra[member.Name] = member.Value.Clone();
        }
        value.JsonKeyOrder = order.ToArray();
        value.JsonExtra = extra;
        return value;
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        var written = new HashSet<string>(StringComparer.Ordinal);
        if (value.JsonKeyOrder != null)
        {
            foreach (var key in value.JsonKeyOrder)
            {
                if (!written.Add(key)) continue;
                if (ByName.TryGetValue(key, out var slot)) WriteSlot(writer, value, slot, options);
                else if (value.JsonExtra != null && value.JsonExtra.TryGetValue(key, out var element))
                {
                    writer.WritePropertyName(key);
                    element.WriteTo(writer);
                }
            }
        }
        foreach (var slot in Slots)
        {
            if (written.Add(slot.Name)) WriteSlot(writer, value, slot, options);
        }
        if (value.JsonExtra != null)
        {
            foreach (var (key, element) in value.JsonExtra)
            {
                if (!written.Add(key)) continue;
                writer.WritePropertyName(key);
                element.WriteTo(writer);
            }
        }
        writer.WriteEndObject();
    }

    private static void WriteSlot(Utf8JsonWriter writer, T value, RecordShape.Slot slot, JsonSerializerOptions options)
    {
        var item = slot.Property.GetValue(value);
        if (item == null && !slot.AlwaysWrite) return;
        writer.WritePropertyName(slot.Name);
        JsonSerializer.Serialize(writer, item, slot.Property.PropertyType, options);
    }
}
