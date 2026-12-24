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

/// <summary>
/// A property whose null is a value, not a missing key: written as null when the record's key order
/// holds its key (it was read as null, or set with <see cref="JsJson.AddKey"/>), and left out otherwise.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class JsKeepNullAttribute : Attribute
{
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
    public static readonly JsonSerializerOptions Options = Create(false);

    /// <summary>
    /// Reading a save as JavaScript would hold it: a value of the wrong JSON type (a string where a
    /// number belongs, `outfits: 7`) does not fail the read. It reads as NaN for a number and null
    /// otherwise, keeping its key's place, so the repairs that follow (which check `typeof` in the
    /// TypeScript, and finiteness or null here) replace it as the TypeScript does. A list item or a map
    /// entry of the wrong type reads as null on its own, as `typeof item !== "object"` skips it.
    /// </summary>
    public static readonly JsonSerializerOptions Lenient = Create(true);

    private static JsonSerializerOptions Create(bool lenient)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false,
            NumberHandling = JsonNumberHandling.Strict,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new JsDoubleConverter(lenient));
        if (lenient)
        {
            options.Converters.Add(new LenientStringConverter());
            options.Converters.Add(new LenientNullableConverterFactory());
            options.Converters.Add(new LenientListConverterFactory());
        }
        options.Converters.Add(new OrderedMapConverterFactory(lenient));
        options.Converters.Add(new JsonRecordConverterFactory(lenient));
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
        // (Asked every substep for keys that are rarely there: nothing is made unless one is.)
        if (record.JsonKeyOrder == null || Array.IndexOf(record.JsonKeyOrder, key) < 0) return;
        record.JsonKeyOrder = record.JsonKeyOrder.Where((item) => item != key).ToArray();
    }

    /// <summary>A value of the wrong JSON type read leniently: NaN for a number, null otherwise.</summary>
    internal static object? WrongType(Type type) =>
        type == typeof(double) || type == typeof(double?) ? double.NaN : null;

    /// <summary>Read one value leniently from a reader: a value that cannot be read becomes <see cref="WrongType"/>.</summary>
    internal static T? ReadLenient<T>(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        try
        {
            return document.RootElement.Deserialize<T>(options);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            return (T?)WrongType(typeof(T));
        }
    }

    /// <summary>`structuredClone` through the save format.</summary>
    public static T Clone<T>(T value) => Parse<T>(Stringify(value));

    /// <summary>`structuredClone` keeping the value's runtime type (a Layer held as a Pick stays a Layer).</summary>
    public static T CloneExact<T>(T value) where T : class =>
        (T)JsonSerializer.Deserialize(JsonSerializer.Serialize(value, value.GetType(), Options), value.GetType(), Options)!;
}

/// <summary>Numbers as JavaScript writes them: 1 not 1.0, 1e-7, no -0, NaN and Infinity as null.</summary>
public sealed class JsDoubleConverter : JsonConverter<double>
{
    private readonly bool _lenient;

    public JsDoubleConverter() : this(false) { }

    public JsDoubleConverter(bool lenient) => _lenient = lenient;

    public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return double.NaN;
        if (_lenient && reader.TokenType != JsonTokenType.Number)
        {
            reader.Skip();
            return double.NaN;
        }
        return reader.GetDouble();
    }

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
    private readonly bool _lenient;

    public OrderedMapConverterFactory() : this(false) { }

    public OrderedMapConverterFactory(bool lenient) => _lenient = lenient;

    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(OrderedMap<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(OrderedMapConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]), new object[] { _lenient })!;
}

public sealed class OrderedMapConverter<TValue> : JsonConverter<OrderedMap<TValue>>
{
    private readonly bool _lenient;

    public OrderedMapConverter() : this(false) { }

    public OrderedMapConverter(bool lenient) => _lenient = lenient;

    public override OrderedMap<TValue>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            if (!_lenient) throw new JsonException("Expected an object");
            reader.Skip();
            return null;
        }
        var map = new OrderedMap<TValue>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject) return map;
            var key = reader.GetString()!;
            reader.Read();
            map[key] = _lenient ? JsJson.ReadLenient<TValue>(ref reader, options)! : JsonSerializer.Deserialize<TValue>(ref reader, options)!;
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
    private readonly bool _lenient;

    public JsonRecordConverterFactory() : this(false) { }

    public JsonRecordConverterFactory(bool lenient) => _lenient = lenient;

    public override bool CanConvert(Type typeToConvert) =>
        typeof(IJsonKeyed).IsAssignableFrom(typeToConvert)
        && !typeToConvert.IsAbstract
        && typeToConvert.GetCustomAttribute<JsonConverterAttribute>(inherit: false) == null;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(JsonRecordConverter<>).MakeGenericType(typeToConvert), new object[] { _lenient })!;
}

/// <summary>The JSON keys of a record type, in declaration order (base type first).</summary>
internal sealed class RecordShape
{
    internal sealed record Slot(string Name, PropertyInfo Property, bool AlwaysWrite, bool KeepNull = false)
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
                slots.Add(new Slot(name, property, ignore != null && ignore.Condition == JsonIgnoreCondition.Never,
                    property.GetCustomAttribute<JsKeepNullAttribute>() != null));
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
    private readonly bool _lenient;

    public JsonRecordConverter() : this(false) { }

    public JsonRecordConverter(bool lenient) => _lenient = lenient;

    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            if (!_lenient) throw new JsonException($"Expected an object for {typeof(T).Name}");
            reader.Skip();
            return null;
        }
        using var document = JsonDocument.ParseValue(ref reader);
        var value = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
        var order = new List<string>();
        OrderedMap<JsonElement>? extra = null;
        foreach (var member in document.RootElement.EnumerateObject())
        {
            order.Add(member.Name);
            if (ByName.TryGetValue(member.Name, out var slot))
            {
                if (!slot.CanRead) continue;
                if (!_lenient)
                {
                    slot.Property.SetValue(value, member.Value.Deserialize(slot.Property.PropertyType, options));
                    continue;
                }
                object? read;
                try
                {
                    read = member.Value.Deserialize(slot.Property.PropertyType, options);
                }
                catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
                {
                    read = JsJson.WrongType(slot.Property.PropertyType);
                }
                if (read == null && slot.Property.PropertyType.IsValueType && Nullable.GetUnderlyingType(slot.Property.PropertyType) == null)
                {
                    // A boolean (or another plain value) of the wrong type: as if the key were missing.
                    order.RemoveAt(order.Count - 1);
                    continue;
                }
                slot.Property.SetValue(value, read);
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
                if (ByName.TryGetValue(key, out var slot)) WriteSlot(writer, value, slot, options, true);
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

    private static void WriteSlot(Utf8JsonWriter writer, T value, RecordShape.Slot slot, JsonSerializerOptions options, bool keyed = false)
    {
        var item = slot.Property.GetValue(value);
        if (item == null && !slot.AlwaysWrite && !(slot.KeepNull && keyed)) return;
        writer.WritePropertyName(slot.Name);
        JsonSerializer.Serialize(writer, item, slot.Property.PropertyType, options);
    }
}

/// <summary>Lenient reading: a string slot holding another JSON type reads as null.</summary>
public sealed class LenientStringConverter : JsonConverter<string>
{
    public override bool HandleNull => true;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return reader.GetString();
        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

/// <summary>Lenient reading: a nullable value (bool?, int?) of the wrong JSON type reads as null.</summary>
public sealed class LenientNullableConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        Nullable.GetUnderlyingType(typeToConvert) is Type inner && inner != typeof(double);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(LenientNullableConverter<>).MakeGenericType(Nullable.GetUnderlyingType(typeToConvert)!))!;
}

public sealed class LenientNullableConverter<TValue> : JsonConverter<TValue?> where TValue : struct
{
    public override bool HandleNull => true;

    public override TValue? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        using var document = JsonDocument.ParseValue(ref reader);
        try
        {
            return document.RootElement.Deserialize<TValue>(options);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, TValue? value, JsonSerializerOptions options)
    {
        if (value is TValue inner) JsonSerializer.Serialize(writer, inner, options);
        else writer.WriteNullValue();
    }
}

/// <summary>Lenient reading: a list that is not an array reads as null; an item that cannot be read as null.</summary>
public sealed class LenientListConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(List<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(LenientListConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;
}

public sealed class LenientListConverter<TItem> : JsonConverter<List<TItem>>
{
    public override List<TItem>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return null;
        }
        var list = new List<TItem>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray) return list;
            list.Add(JsJson.ReadLenient<TItem>(ref reader, options)!);
        }
        throw new JsonException("Unterminated array");
    }

    public override void Write(Utf8JsonWriter writer, List<TItem> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in value) JsonSerializer.Serialize(writer, item, options);
        writer.WriteEndArray();
    }
}
