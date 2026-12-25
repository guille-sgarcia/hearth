using System;
using Godot;
using Hearth.Core.Menu;
using Hearth.Hud;

namespace Hearth.Menu;

/// <summary>
/// The player's settings and keys, live (<see cref="GameSettings"/>, <c>user://settings.json</c>). Whatever shows or obeys
/// one reads <see cref="Now"/> or listens to <see cref="Changed"/>; the settings screen calls <see cref="Save"/>.
/// </summary>
public static class Prefs
{
    const string FILE = "settings.json";
    static string folder = "user://";
    static GameSettings? now;
    static KeyBinds? keys;

    public static GameSettings Now => now ??= Read();
    public static KeyBinds Keys => keys ??= KeyBinds.From(Now.Keys, (name) => OS.FindKeycodeFromString(name) != Key.None);
    /// <summary>A setting or a key changed (and is on disk).</summary>
    public static event Action? Changed;

    /// <summary>Keep them in a folder of their own, from the defaults: a scripted player must not change the player's.</summary>
    public static void Apart(string directory)
    {
        folder = directory.TrimEnd('/') + "/";
        now = new GameSettings();
        keys = new KeyBinds();
    }

    static GameSettings Read() => GameSettings.FromJson(TextOf(folder + FILE), TextOf("user://hud.json"));

    static string? TextOf(string path)
    {
        if (!FileAccess.FileExists(path)) return null;
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        return file?.GetAsText();
    }

    public static void Save()
    {
        Now.Keys = Keys.Changed() is { Count: > 0 } changed ? changed : null;
        try { SafeFile.Write(ProjectSettings.GlobalizePath(folder + FILE), System.Text.Encoding.UTF8.GetBytes(Now.ToJson())); }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { GD.PushWarning($"The settings could not be kept: {error.Message}"); }
        Changed?.Invoke();
    }

    /// <summary>Godot's name for the key of an event.</summary>
    public static string NameOf(InputEventKey key) => OS.GetKeycodeString(key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode);

    /// <summary>What a key just pressed does, or null. (Not with Ctrl, Alt or Meta; not a repeat.)</summary>
    public static string? ActionOf(InputEvent e) =>
        e is InputEventKey { Pressed: true, Echo: false, CtrlPressed: false, AltPressed: false, MetaPressed: false } key ? Keys.ActionOf(NameOf(key)) : null;

    public static bool Is(InputEvent e, string action) => ActionOf(e) == action;

    /// <summary>The key of an action is held down now.</summary>
    public static bool Held(string action) => OS.FindKeycodeFromString(Keys.KeyOf(action)) is not Key.None and var key && Input.IsKeyPressed(key);

    // ---- The words' size

    static readonly System.Collections.Generic.Dictionary<double, Theme> sized = new();

    /// <summary>The HUD's theme with its words at the size asked for.</summary>
    public static Theme Theme(double? size = null)
    {
        var by = size ?? Now.TextSize;
        if (by == 1) return HudTheme.Get();
        if (sized.TryGetValue(by, out var made)) return made;
        var theme = (Theme)HudTheme.Get().Duplicate();
        theme.DefaultFontSize = (int)Math.Round(theme.DefaultFontSize * by);
        foreach (var type in theme.GetFontSizeTypeList())
            foreach (var name in theme.GetFontSizeList(type))
                theme.SetFontSize(name, type, (int)Math.Round(theme.GetFontSize(name, type) * by));
        return sized[by] = theme;
    }

    /// <summary>The interface's scale in a window of this size: the player's own or the window's height over 900, and never so large that 1180 of it do not fit across.</summary>
    public static float ScaleFor(Vector2 window)
    {
        var scale = Now.Interface > 0 ? (float)Now.Interface : Mathf.Max(1f, window.Y / GameHud.DesignHeight);
        return Mathf.Min(scale, Mathf.Max(0.75f, window.X / 1180f));
    }
}
