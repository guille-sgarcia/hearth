using System;
using System.Collections.Generic;

namespace Hearth.Hud.Glass;

/// <summary>
/// The picture beside something a person can do. What it is decides, by its id; words are only looked at where there is no id
/// (what is running, a list) or none that is known. (Tests: every offer of the game has a picture of its own kind.)
/// </summary>
public static class ActionIcons
{
    /// <summary>What to show when nothing is known of it.</summary>
    public const string None = "sparkle";

    /// <summary>The picture for a mood. (Tests: only a good one smiles.)</summary>
    public static string Emotion(string emotion) => emotion switch
    {
        "happy" or "cheerful" or "content" => "smiley",
        "flirty" => "smiley-wink",
        "angry" => "smiley-angry",
        "hungry" => "fork-knife",
        "tired" => "moon",
        "lonely" => "users",
        "grubby" => "drop",
        "bored" or "restless" => "smiley-meh",
        _ => "smiley-sad",
    };

    /// <summary>Between people. What stands behind a colon ("topic:gossip", "betray_secret:ren") is cut off or looked up by itself.</summary>
    static readonly Dictionary<string, string> social = new()
    {
        ["chat"] = "chat-circle-dots", ["small_talk"] = "chat-circle-dots", ["confide"] = "chats", ["deep"] = "chats", ["join"] = "users", ["leave"] = "sign-out",
        ["joke"] = "mask-happy", ["tease"] = "smiley-wink", ["kind"] = "hand-heart", ["walk"] = "person-simple-walk", ["sit"] = "armchair", ["meal"] = "fork-knife",
        ["play"] = "game-controller", ["gift"] = "gift", ["present"] = "gift", ["apology"] = "handshake", ["argue"] = "smiley-angry", ["insult"] = "thumbs-down",
        ["fond"] = "heart", ["flirt"] = "smiley-wink", ["kiss"] = "heart", ["partner"] = "heart", ["movein"] = "house-line", ["breakup"] = "heart-break",
        ["plan_date"] = "calendar-heart", ["propose"] = "ring", ["wedding"] = "ring", ["child"] = "baby", ["adopt"] = "baby",
        ["favour"] = "broom", ["tell_secret"] = "lock-key", ["keep_secret"] = "lock-key", ["betray_secret"] = "lock-key-open",
        ["lie"] = "mask-sad", ["challenge_lie"] = "question", ["warn"] = "warning", ["introduce"] = "hand-waving", ["opening"] = "storefront",
        // What to talk about.
        ["weather"] = "cloud", ["work"] = "briefcase", ["hobby"] = "palette", ["event"] = "calendar-dots", ["gossip"] = "megaphone", ["memory"] = "clock", ["complain"] = "chat-teardrop-text",
    };

    /// <summary>With things. An id not here goes by its words: "Cook angrily", "Relax".</summary>
    static readonly Dictionary<string, string> things = new()
    {
        ["sleep"] = "bed", ["nap"] = "moon", ["tidy"] = "broom", ["computer"] = "laptop", ["eat"] = "fork-knife", ["snack"] = "carrot", ["dish"] = "fork-knife", ["cook"] = "cooking-pot",
        ["cook-out"] = "fire", ["use"] = "toilet", ["wash-up"] = "shower", ["watch"] = "television", ["read"] = "book", ["listen"] = "music-notes", ["dance"] = "music-notes",
        ["water"] = "plant", ["shake"] = "broom", ["admire"] = "eye", ["chess"] = "game-controller", ["look"] = "star", ["exercise"] = "barbell", ["turn-on"] = "lamp", ["turn-off"] = "lamp",
        ["mend"] = "wrench", ["service"] = "wrench", ["better"] = "coins", ["busk"] = "guitar", ["sing"] = "music-notes", ["carve"] = "hammer", ["preserve"] = "cooking-pot", ["herbs"] = "plant",
        ["accounts"] = "coins", ["paint"] = "paint-brush-broad", ["relax"] = "couch", ["cuddle"] = "heart", ["brood"] = "smiley-sad", ["cry"] = "smiley-sad", ["study"] = "book", ["homework"] = "book",
        ["write"] = "pencil-simple", ["plan"] = "calendar-dots", ["browse"] = "book", ["cookbook"] = "book", ["poetry"] = "book", ["sofa-chat"] = "chats", ["sofa-bed"] = "moon", ["chair-bed"] = "moon",
        ["baby-feed"] = "baby", ["baby-comfort"] = "baby", ["baby-change"] = "baby", ["baby-bed"] = "baby", ["baby-play"] = "baby", ["lane-supper"] = "fork-knife",
        ["go"] = "person-simple-walk", ["travel"] = "stairs",
        // At the Bellows, and its machines at home.
        ["tread-walk"] = "person-simple-walk", ["tread-run"] = "person-simple-walk", ["cycle"] = "barbell", ["press"] = "barbell", ["dumbbells"] = "barbell", ["pull-ups"] = "barbell", ["punch"] = "barbell",
        ["yoga"] = "person-arms-spread", ["stretch"] = "person-arms-spread", ["club-day"] = "coins", ["club-join"] = "hand-coins", ["club-change"] = "t-shirt", ["club-back"] = "t-shirt",
        ["club-water"] = "drop", ["club-drink"] = "wine", ["club-snack"] = "carrot", ["club-chess"] = "game-controller", ["club-dance"] = "music-notes", ["club-perch"] = "armchair", ["club-notices"] = "calendar-dots",
    };

    /// <summary>What to look for in the words, first match first; a word is met at the start of one of theirs.</summary>
    static readonly (string Word, string Icon)[] words =
    {
        // (These say something else further on: a lie about cooking, a present for thirty marks.)
        ("lie about", "mask-sad"), ("question the story", "question"), ("gossip", "megaphone"), ("mention", "storefront"), ("present", "gift"), ("small gift", "gift"), ("insult", "thumbs-down"), ("secret", "lock-key"),
        ("warn", "warning"), ("introduce", "hand-waving"), ("marriage", "ring"), ("wedding", "ring"), ("date on", "calendar-heart"), ("ask for help", "broom"), ("break up", "heart-break"),
        ("step off", "sign-out"), ("ride", "sign-out"), ("commute", "sign-out"), ("shift", "briefcase"), ("sofa", "armchair"), ("couch", "couch"),
        ("argue", "smiley-angry"), ("have it out", "smiley-angry"), ("apolog", "handshake"), ("peace offering", "handshake"), ("comfort", "hand-heart"), ("console", "hand-heart"),
        ("kind", "hand-heart"), ("fond", "heart"), ("cuddle", "heart"), ("love", "heart"), ("flirt", "smiley-wink"), ("kiss", "heart"), ("hug", "hand-heart"), ("move in", "house-line"), ("partner", "heart"),
        ("baby", "baby"), ("child", "baby"), ("cot", "baby"), ("adopt", "baby"), ("walk", "person-simple-walk"), ("joke", "mask-happy"), ("tease", "smiley-wink"),
        ("gift", "gift"), ("memory", "clock"), ("old times", "clock"), ("complain", "chat-teardrop-text"), ("storm", "cloud-lightning"), ("weather", "cloud"),
        ("share the table", "fork-knife"), ("lay places", "fork-knife"), ("lunch", "fork-knife"), ("wash clothes", "t-shirt"), ("dry clothes", "t-shirt"), ("launder", "washing-machine"), ("laundry", "washing-machine"),
        ("dish", "bathtub"), ("snack", "carrot"), ("cookbook", "book"), ("meal", "cooking-pot"), ("cook", "cooking-pot"), ("stew", "cooking-pot"), ("bak", "cooking-pot"), ("soup", "cooking-pot"),
        ("eat", "fork-knife"), ("supper", "fork-knife"), ("breakfast", "fork-knife"), ("tea", "coffee"), ("coffee", "coffee"), ("wine", "wine"), ("drink", "wine"),
        ("nap", "moon"), ("sleep", "bed"), ("duvet", "bed"), ("bed", "bed"), ("shower", "shower"), ("bath", "bathtub"), ("toilet", "toilet"), ("hair", "scissors"), ("wash", "drop"), ("freshen", "drop"), ("wrists", "drop"),
        ("tv", "television"), ("television", "television"), ("birds", "eye"), ("watch", "television"), ("radio", "music-notes"), ("music", "music-notes"), ("dance", "music-notes"), ("sing", "music-notes"), ("guitar", "guitar"),
        ("play", "game-controller"), ("chess", "game-controller"), ("read", "book"), ("book", "book"), ("study", "book"), ("homework", "book"), ("write", "pencil-simple"), ("draw", "pencil-simple"), ("paint", "paint-brush-broad"),
        ("water", "drop"), ("plant", "plant"), ("herb", "plant"), ("garden", "plant"), ("tend", "plant"), ("clean", "broom"), ("tidy", "broom"), ("sweep", "broom"), ("shake", "broom"), ("trash", "trash"),
        ("repair", "wrench"), ("mend", "wrench"), ("fix", "wrench"), ("lamp", "lamp"), ("light", "lamp"), ("fire", "fire"), ("cry", "smiley-sad"), ("brood", "smiley-sad"), ("train", "barbell"), ("exercise", "barbell"), ("steam", "barbell"),
        ("fish", "fish"), ("buy", "coins"), ("marks", "coins"), ("shop", "storefront"), ("promotion", "briefcase"), ("work", "briefcase"), ("wait", "clock"), ("stair", "stairs"), ("upstairs", "stairs"), ("downstairs", "stairs"),
        ("change", "t-shirt"), ("dress", "t-shirt"), ("mirror", "eye"), ("look", "eye"), ("phone", "phone"), ("call", "phone"), ("ring round", "phone"), ("deep", "chats"), ("properly", "chats"),
        ("relax", "couch"), ("quiet corner", "couch"), ("talk", "chat-circle-dots"), ("chat", "chat-circle-dots"), ("sit", "armchair"), ("join", "users"), ("leave", "sign-out"), ("step away", "sign-out"), ("go here", "person-simple-walk"),
        ("use computer", "laptop"), ("visit", "door"), ("door", "door"),
    };

    /// <summary>The name of the picture (game/ui/icons) for an action's id and its words.</summary>
    /// <param name="person">It is done with a person ("walk", "sit" and "work" mean something else with a thing).</param>
    public static string For(string id, string label, bool person = false)
    {
        id = id.ToLowerInvariant();
        var colon = id.IndexOf(':');
        var (kind, of) = colon < 0 ? (id, "") : (id[..colon], id[(colon + 1)..]);
        if (kind == "topic") return social.GetValueOrDefault(of) ?? Said(label) ?? "chat-circle-dots";
        if (colon > 0 && social.TryGetValue(kind, out var opened)) return opened;
        if (person && social.TryGetValue(kind, out var with)) return with;
        if (things.TryGetValue(kind, out var icon)) return icon;
        // (An id with an underscore, or one that no thing has, is something between people.)
        if (Said(label) is { } said) return social.TryGetValue(kind, out var known) && !Shared.Contains(kind) ? known : said;
        return social.GetValueOrDefault(kind) ?? Said(kind.Replace('-', ' ').Replace('_', ' ')) ?? None;
    }

    /// <summary>Ids that things use too, for something else ("Sit", "Work", "Play guitar", "Chat" on the telephone).</summary>
    static readonly HashSet<string> Shared = new() { "sit", "work", "play", "chat", "walk" };

    static string? Said(string label)
    {
        var said = " " + label.ToLowerInvariant();
        foreach (var (word, icon) in words) if (said.Contains(" " + word, StringComparison.Ordinal)) return icon;
        return null;
    }
}
