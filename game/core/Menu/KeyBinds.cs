using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Menu;

/// <summary>Something a key does. Keys go by Godot's names for them ("Space", "F5", "J").</summary>
/// <param name="Also">A second key that does it too, unless the player has given that key something else to do.</param>
public sealed record KeyAction(string Id, string Group, string Label, string Default, string Also = "");

/// <summary>
/// Which key does what. A key does one thing: giving it to something else trades the two over, so nothing is ever
/// left on two keys at once or silently without one.
/// </summary>
public sealed class KeyBinds
{
    /// <summary>Never given away: it backs out of whatever is open.</summary>
    public const string ESCAPE = "Escape";

    public static readonly IReadOnlyList<KeyAction> ACTIONS = new KeyAction[]
    {
        new("pause", "The day", "Hold or go on", "Space"),
        new("pace1", "The day", "Day pace", "1"),
        new("pace2", "The day", "Hurry", "2"),
        new("pace3", "The day", "Rush", "3"),
        new("use", "People", "Use what is at hand", "E"),
        new("ring", "People", "All choices: at hand, or who is near", "T"),
        new("next", "People", "Play the next person", "Tab"),
        new("journal", "Pages", "Journal", "J"),
        new("people", "Pages", "People", "P"),
        new("family", "Pages", "Family", "F"),
        new("work", "Pages", "Work and skills", "K"),
        new("news", "Pages", "The lane's week and news", "N"),
        new("build", "Pages", "Build mode", "B"),
        new("forward", "Camera", "Move forward", "W"),
        new("back", "Camera", "Move back", "S"),
        new("left", "Camera", "Move left", "A"),
        new("right", "Camera", "Move right", "D"),
        new("turnLeft", "Camera", "Turn left", "Q"),
        new("turnRight", "Camera", "Turn right", "R"),
        new("follow", "Camera", "Follow the person again", "G"),
        new("orbit", "Camera", "Slow drift", "C"),
        new("save", "Game", "Quick save", "F5"),
        new("load", "Game", "Load the quick save", "F9"),
    };

    readonly Dictionary<string, string> keys = ACTIONS.ToDictionary((action) => action.Id, (action) => action.Default);

    public string KeyOf(string action) => keys.TryGetValue(action, out var key) ? key : "";

    /// <summary>What this key does, or null.</summary>
    public string? ActionOf(string key)
    {
        if (key.Length == 0) return null;
        foreach (var action in ACTIONS) if (Same(keys[action.Id], key)) return action.Id;
        foreach (var action in ACTIONS) if (Same(action.Also, key)) return action.Id;
        return null;
    }

    /// <summary>Give an action this key. What had it takes the action's old key, and is returned; false when the key cannot be given.</summary>
    public bool Bind(string action, string key, out string? traded)
    {
        traded = null;
        if (!keys.TryGetValue(action, out var old) || key.Length == 0 || Same(key, ESCAPE)) return false;
        if (Same(old, key)) return true;
        foreach (var other in ACTIONS)
        {
            if (other.Id == action || !Same(keys[other.Id], key)) continue;
            keys[other.Id] = old;
            traded = other.Id;
        }
        keys[action] = key;
        return true;
    }

    public void Reset() { foreach (var action in ACTIONS) keys[action.Id] = action.Default; }

    /// <summary>Only what the player changed, to keep.</summary>
    public Dictionary<string, string> Changed() => ACTIONS.Where((action) => !Same(keys[action.Id], action.Default)).ToDictionary((action) => action.Id, (action) => keys[action.Id]);

    /// <summary>From what was kept: unknown actions are dropped, and a set that would leave a key on two things is put back to the defaults.</summary>
    public static KeyBinds From(IReadOnlyDictionary<string, string>? kept, Func<string, bool>? known = null)
    {
        var binds = new KeyBinds();
        foreach (var (action, key) in kept ?? new Dictionary<string, string>())
            if (binds.keys.ContainsKey(action) && !string.IsNullOrWhiteSpace(key) && !Same(key, ESCAPE) && (known?.Invoke(key) ?? true)) binds.keys[action] = key;
        // (An action that came later gives way to a key the player gave away before there was one, and takes one that is free.)
        if (kept?.ContainsKey("ring") != true && ACTIONS.Any((a) => a.Id != "ring" && Same(binds.keys[a.Id], binds.keys["ring"])) &&
            ACTIONS.Select((a) => a.Default).FirstOrDefault((key) => !binds.keys.Values.Any((has) => Same(has, key))) is { } spare) binds.keys["ring"] = spare;
        if (binds.keys.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ACTIONS.Count) binds.Reset();
        return binds;
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
