using System.Collections.Generic;
using Godot;

namespace Hearth.Hud;

/// <summary>
/// The interface's icons (<c>ui/icons</c>, Phosphor's filled set, MIT): white pictures tinted by whoever shows them.
/// </summary>
public static class HudIcons
{
    static readonly Dictionary<string, Texture2D?> held = new();

    /// <summary>Loaded ahead of its first use (<see cref="Cloth.Warm"/>).</summary>
    internal static void Hold(string name, Texture2D picture) => held.TryAdd(name, picture);
    internal static bool Holds(string name) => held.ContainsKey(name);

    public static Texture2D? Get(string name)
    {
        if (held.TryGetValue(name, out var had)) return had;
        var path = $"res://ui/icons/{name}.svg";
        return held[name] = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
    }

    /// <summary>An icon to stand beside words.</summary>
    public static TextureRect Icon(string name, float size, Color tone) => new()
    {
        Texture = Get(name),
        CustomMinimumSize = new Vector2(size, size),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        SelfModulate = tone,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
    };

    /// <summary>An icon on a small tinted tile.</summary>
    public static PanelContainer Tile(string name, float size, Color tone)
    {
        var tile = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        tile.AddThemeStyleboxOverride("panel", HudTheme.Box(new Color(tone, 0.15f), 8, 6, 6));
        tile.AddChild(Icon(name, size, tone));
        return tile;
    }

    /// <summary>Gives a button an icon beside its words.</summary>
    public static Button With(this Button button, string name)
    {
        button.Icon = Get(name);
        button.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
        return button;
    }

    /// <summary>Gives a button an icon over its word, as the shelf's tiles have.</summary>
    public static Button Over(this Button button, string name, int size = 20)
    {
        button.With(name);
        button.IconAlignment = HorizontalAlignment.Center;
        button.VerticalIconAlignment = VerticalAlignment.Top;
        button.AddThemeConstantOverride("icon_max_width", size);
        button.AddThemeConstantOverride("h_separation", 2);
        return button;
    }

    public static string Need(string id) => id switch
    {
        "hunger" => "fork-knife",
        "energy" => "lightning",
        "fun" => "music-notes",
        "hygiene" => "drop",
        "social" => "chats",
        "purpose" => "flag",
        "comfort" => "armchair",
        _ => "heart",
    };

    public static string Emotion(string emotion) => emotion switch
    {
        "happy" or "cheerful" or "content" => "smiley",
        "flirty" => "smiley-wink",
        "angry" => "smiley-angry",
        "hungry" => "fork-knife",
        "tired" => "moon",
        "lonely" => "users",
        "grubby" => "drop",
        "sad" or "tense" or "uneasy" => "smiley-sad",
        _ => "smiley",
    };

    /// <summary>The picture for something a person can do, from its id and its words (<see cref="Cloth.ActionIcons"/>).</summary>
    public static string Action(string id, string label) => Cloth.ActionIcons.For(id, label);
}
