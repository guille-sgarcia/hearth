using System.Collections.Generic;
using Godot;

namespace Hearth.Hud;

/// <summary>
/// The interface's icons (<c>ui/icons</c>, Phosphor's filled set, MIT): white pictures tinted by whoever shows them.
/// </summary>
public static class HudIcons
{
    static readonly Dictionary<string, Texture2D?> held = new();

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

    /// <summary>What to look for in an action's id and words, first match first.</summary>
    static readonly (string Word, string Icon)[] actions =
    {
        ("step off", "sign-out"), ("ride", "sign-out"), ("commute", "sign-out"), ("shift", "briefcase"), ("sofa", "armchair"), ("couch", "couch"),
        ("argue", "smiley-angry"), ("have it out", "smiley-angry"), ("apolog", "hand-heart"), ("comfort", "hand-heart"), ("console", "hand-heart"),
        ("kind", "hand-heart"), ("fond", "heart"), ("flirt", "smiley-wink"), ("kiss", "heart"), ("hug", "hand-heart"), ("move in", "house-line"), ("partner", "heart"),
        ("baby", "baby"), ("child", "baby"), ("cot", "baby"), ("adopt", "baby"), ("walk", "person-simple-walk"), ("joke", "mask-happy"), ("tease", "mask-happy"),
        ("gift", "gift"), ("memory", "clock"), ("old times", "clock"), ("complain", "megaphone"), ("gossip", "megaphone"), ("storm", "cloud-lightning"), ("weather", "cloud"),
        ("share the table", "fork-knife"), ("wash clothes", "t-shirt"), ("dry clothes", "t-shirt"), ("launder", "washing-machine"), ("laundry", "washing-machine"),
        ("dish", "bathtub"), ("snack", "carrot"), ("meal", "cooking-pot"), ("cook", "cooking-pot"), ("stew", "cooking-pot"), ("bak", "cooking-pot"), ("soup", "cooking-pot"),
        ("eat", "fork-knife"), ("supper", "fork-knife"), ("breakfast", "fork-knife"), ("tea", "coffee"), ("coffee", "coffee"), ("wine", "wine"), ("drink", "wine"),
        ("nap", "moon"), ("sleep", "bed"), ("bed", "bed"), ("shower", "shower"), ("bath", "bathtub"), ("toilet", "toilet"), ("wash", "drop"), ("freshen", "drop"),
        ("tv", "television"), ("television", "television"), ("watch", "television"), ("radio", "music-notes"), ("music", "music-notes"), ("dance", "music-notes"), ("guitar", "guitar"),
        ("play", "game-controller"), ("read", "book"), ("book", "book"), ("study", "book"), ("write", "pencil-simple"), ("draw", "pencil-simple"), ("paint", "paint-brush-broad"),
        ("water", "drop"), ("plant", "plant"), ("garden", "plant"), ("tend", "plant"), ("clean", "broom"), ("tidy", "broom"), ("sweep", "broom"), ("trash", "trash"),
        ("repair", "wrench"), ("fix", "wrench"), ("lamp", "lamp"), ("light", "lamp"), ("fire", "fire"), ("cry", "smiley-sad"), ("train", "barbell"), ("exercise", "barbell"),
        ("fish", "fish"), ("buy", "coins"), ("marks", "coins"), ("shop", "storefront"), ("work", "briefcase"), ("wait", "clock"), ("stair", "stairs"), ("upstairs", "stairs"), ("downstairs", "stairs"),
        ("change", "t-shirt"), ("dress", "t-shirt"), ("mirror", "eye"), ("look", "eye"), ("phone", "phone"), ("call", "phone"), ("deep", "chats"), ("properly", "chats"),
        ("talk", "chat-circle-dots"), ("chat", "chat-circle-dots"), ("sit", "armchair"), ("join", "users"), ("leave", "sign-out"), ("step away", "sign-out"), ("go here", "person-simple-walk"), ("walk here", "person-simple-walk"),
        ("door", "door"),
    };

    /// <summary>The picture for something a person can do, from its id and its words.</summary>
    public static string Action(string id, string label)
    {
        var said = label.ToLowerInvariant();
        foreach (var (word, icon) in actions) if (said.StartsWith(word) || said.Contains(" " + word)) return icon;
        id = id.ToLowerInvariant();
        foreach (var (word, icon) in actions) if (id.Contains(word)) return icon;
        return "sparkle";
    }
}
