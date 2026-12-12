using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Hearth.Core.Js;

/// <summary>
/// A JavaScript object used as a record (`Record&lt;string, T&gt;`): keys keep insertion order, a deleted
/// key that comes back goes to the end, and a missing key reads as undefined (null here).
/// </summary>
public sealed class OrderedMap<TValue> : IDictionary<string, TValue>, IReadOnlyDictionary<string, TValue>
{
    private readonly List<string> _keys = new();
    private readonly Dictionary<string, TValue> _values = new(StringComparer.Ordinal);

    public OrderedMap() { }

    private OrderedMap(int capacity)
    {
        _keys = new List<string>(capacity);
        _values = new Dictionary<string, TValue>(capacity, StringComparer.Ordinal);
    }

    public OrderedMap(IEnumerable<KeyValuePair<string, TValue>> items)
    {
        foreach (var (key, value) in items) this[key] = value;
    }

    public TValue this[string key]
    {
        get => _values[key];
        set
        {
            ref var slot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_values, key, out var exists);
            if (!exists) _keys.Add(key);
            slot = value;
        }
    }

    /// <summary>`record[key]`: the value, or default when the key is missing.</summary>
    public TValue? Get(string key) => _values.TryGetValue(key, out var value) ? value : default;

    public ICollection<string> Keys => _keys.ToList();
    public ICollection<TValue> Values => _keys.Select((key) => _values[key]).ToList();
    IEnumerable<string> IReadOnlyDictionary<string, TValue>.Keys => Keys;
    IEnumerable<TValue> IReadOnlyDictionary<string, TValue>.Values => Values;
    public int Count => _keys.Count;
    public bool IsReadOnly => false;

    public void Add(string key, TValue value)
    {
        if (_values.ContainsKey(key)) throw new ArgumentException($"Duplicate key {key}");
        this[key] = value;
    }

    public void Add(KeyValuePair<string, TValue> item) => Add(item.Key, item.Value);
    public void Clear()
    {
        _keys.Clear();
        _values.Clear();
    }

    public bool Contains(KeyValuePair<string, TValue> item) =>
        _values.TryGetValue(item.Key, out var value) && EqualityComparer<TValue>.Default.Equals(value, item.Value);

    public bool ContainsKey(string key) => _values.ContainsKey(key);

    public void CopyTo(KeyValuePair<string, TValue>[] array, int arrayIndex)
    {
        foreach (var pair in this) array[arrayIndex++] = pair;
    }

    /// <summary>`delete record[key]`.</summary>
    public bool Remove(string key)
    {
        if (!_values.Remove(key)) return false;
        _keys.Remove(key);
        return true;
    }

    public bool Remove(KeyValuePair<string, TValue> item) => Contains(item) && Remove(item.Key);

    public bool TryGetValue(string key, [MaybeNullWhen(false)] out TValue value) => _values.TryGetValue(key, out value);

    public IEnumerator<KeyValuePair<string, TValue>> GetEnumerator()
    {
        foreach (var key in _keys.ToList()) yield return new KeyValuePair<string, TValue>(key, _values[key]);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public OrderedMap<TValue> Clone(Func<TValue, TValue> copy)
    {
        var next = new OrderedMap<TValue>(_keys.Count);
        next._keys.AddRange(_keys);
        foreach (var key in _keys) next._values[key] = copy(_values[key]);
        return next;
    }
}
