using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One thing a body keeps doing in an act: a looping clip, the things it is done with (in a hand, or set down in front), and how often it comes up beside the act's others.</summary>
public sealed record ActMove(string Clip, double Weight = 1, params string[] With);

/// <summary>
/// What a body does through one action. The moves take turns while the action lasts; the opening plays
/// once as it starts (a hand to the fridge door); the asides come over the moves now and then (a taste,
/// a laugh at the television). <see cref="Face"/> is laid over the mood's own. Clips, tools and faces
/// are named here and drawn by the view (<c>src/Anim/Acts</c>); a test holds the two together.
/// </summary>
public sealed record Act(string Id, string Face, ActMove[] Moves)
{
    public string? Opening { get; init; }
    public ActAside[] Asides { get; init; } = Array.Empty<ActAside>();
    /// <summary>Seconds between asides, about.</summary>
    public double Every { get; init; } = 7;
    /// <summary>
    /// The moves are the steps of one job, done in this order and once: each has its <see cref="ActMove.Weight"/> of the time
    /// there is, and where there is too little for all of them the slightest are left out.
    /// </summary>
    public bool InOrder { get; init; }
    /// <summary>The body does no more than stand, sit or lie as its pose has it (asleep, on the way somewhere).</summary>
    public bool Still => Moves.Length == 0;
    /// <summary>The hands are free: talk gestures and the idle's own habits go on over it.</summary>
    public bool Loose { get; init; }
}

/// <summary>A one-shot over an act or an idle, with the face that goes with it.</summary>
public sealed record ActAside(string Clip, string Face = "", double Weight = 1);

/// <summary>What a listener or a speaker does on one line of talk: a gesture (or none) and a face, and how strongly the face shows.</summary>
public sealed record TalkAct(string Clip, string Face, double Strength = 1);

/// <summary>
/// Which body goes with which action: a pure table from what the sim says someone is doing (a use's clip,
/// fixture and label; a talk's topic, tone and how a line landed; a feeling and the air) to an <see cref="Act"/>.
/// It reads nothing and decides nothing for the sim. <see cref="Uses"/>, <see cref="Topics.ALL"/>,
/// <see cref="TONES"/>, <see cref="REACTIONS"/>, <see cref="LINGERS"/> and <see cref="Moods.EMOTIONS"/> are
/// everything it has to answer for.
/// </summary>
public static class Acts
{
    static ActMove M(string clip, double weight = 1, params string[] with) => new(clip, weight, with);
    static ActAside A(string clip, string face = "", double weight = 1) => new(clip, face, weight);

    static readonly Act[] ALL =
    {
        // ---- the body's own pose is all there is to it
        new("asleep", "", Array.Empty<ActMove>()),
        new("walking", "", Array.Empty<ActMove>()),
        new("standing", "", Array.Empty<ActMove>()) { Loose = true },

        // ---- the kitchen
        new("cook", "focus", new[] { M("stir", 3, "spoon", "pan"), M("chop", 3, "knife", "board") }) { Opening = "reach out", Asides = new[] { A("taste", "savour", 3), A("wipe brow", "effort"), A("season", "focus", 2) } },
        new("cook with care", "focus", new[] { M("stir", 2, "spoon", "pan"), M("chop", 2, "knife", "board") }) { Opening = "reach out", Asides = new[] { A("taste", "savour", 3), A("season", "focus", 2) }, Every = 5 },
        new("cook angrily", "stern", new[] { M("chop hard", 1, "knife", "board") }) { Opening = "reach out", Asides = new[] { A("head shake", "stern"), A("huff", "stern", 2) }, Every = 5 },
        new("grill", "focus", new[] { M("open lid", 1, "turner", "griddle"), M("turn food", 4, "turner", "griddle"), M("shut lid", 1, "turner", "griddle") }) { InOrder = true, Asides = new[] { A("wave smoke", "disgust", 2), A("wipe brow", "effort") }, Every = 9 },
        // (One built of brick has no lid.)
        new("grill, open", "focus", new[] { M("turn food", 1, "turner", "griddle") }) { Asides = new[] { A("wave smoke", "disgust", 2), A("wipe brow", "effort") } },
        new("fridge snack", "", new[] { M("open fridge", 1), M("take from fridge", 1.5, "bowl in hand"), M("nibble", 1.7, "bowl in hand") }) { InOrder = true, Asides = new[] { A("bite", "savour") }, Every = 2.4 },
        new("eat standing", "", new[] { M("pick at plate", 1, "fork", "plate in hand") }) { Opening = "reach up", Asides = new[] { A("fork bite", "savour") }, Every = 2.6 },
        // (Out of a cupboard with a door to open.)
        new("dish from the cupboard", "", new[] { M("open cupboard", 1), M("take a dish", 1.5, "plate in hand"), M("pick at plate", 1.7, "fork", "plate in hand") }) { InOrder = true, Asides = new[] { A("fork bite", "savour") }, Every = 2.6 },
        new("eat", "", new[] { M("fork and plate", 1, "fork", "plate") }) { Asides = new[] { A("fork bite", "savour", 5), A("look up", "") }, Every = 2.6 },

        // ---- the bathroom and the washing
        new("wash hands", "focus", new[] { M("rub hands") }) { Opening = "reach out", Asides = new[] { A("splash face", "scrunch", 2), A("shake hands dry", "") } },
        new("brush teeth", "scrub", new[] { M("brush teeth", 1, "toothbrush") }) { Opening = "reach out", Asides = new[] { A("lean and spit", "scrunch") }, Every = 8 },
        new("shower", "bliss", new[] { M("wash hair", 3), M("scrub arms", 1.6), M("wash front", 2), M("wash back", 1.4), M("rinse", 2.2) }) { InOrder = true },
        new("shower, singing", "delight", new[] { M("rinse", 1.6), M("sing to the bottle", 2.4), M("wash hair", 2.6), M("wash back", 1.2), M("rinse", 1.5) }) { InOrder = true },
        new("bath", "bliss", new[] { M("bath in"), M("bath down"), M("soak", 2), M("wash leg seated"), M("scrub arms seated"), M("bath rise"), M("bath out") }) { Asides = new[] { A("sigh", "bliss") }, Every = 11 },
        new("toilet", "", new[] { M("wait seated") }) { Asides = new[] { A("look up", "") }, Every = 12 },
        new("toilet, undone", "", new[] { M("wait seated", 1, "lap towel", "lowered trousers") }) { Asides = new[] { A("look up", "") }, Every = 12 },
        new("load clothes", "focus", new[] { M("open drum", 1, "washing on arm"), M("fill drum", 1.9, "washing"), M("shut drum", 1), M("set dial", 1) }) { InOrder = true },
        new("change clothes", "focus", new[] { M("fold in hands", 1, "towel in hand") }),
        new("fold clothes", "focus", new[] { M("open drum", 1), M("empty drum", 1.5, "washing"), M("shut drum", 1, "washing on other arm"), M("fold in hands", 1.5, "towel in hand") }) { InOrder = true },

        // ---- the house
        new("make bed", "focus", new[] { M("throw cover", 1), M("smooth sheet", 1.3) }) { InOrder = true },
        new("shake rug", "scrunch", new[] { M("shake cloth") }) { Asides = new[] { A("wave smoke", "disgust") }, Every = 5 },
        new("sweep", "focus", new[] { M("sweep", 1, "broom") }) { Asides = new[] { A("wipe brow", "effort") }, Every = 9 },
        new("water plant", "tender", new[] { M("pour", 1, "watering can") }) { Asides = new[] { A("lean in", "tender") }, Every = 5 },
        new("switch", "", new[] { M("hold switch") }) { Opening = "reach out" },
        new("admire", "tender", new[] { M("hand on chin") }) { Asides = new[] { A("nod", "smile"), A("lean in", "surprise") }, Every = 5 },

        new("rock the baby", "tender", new[] { M("rock") }) { Asides = new[] { A("chuckle", "smile") }, Every = 8 },
        new("change the baby", "focus", new[] { M("fold") }) { Asides = new[] { A("lean in", "smile", 2), A("wave smoke", "disgust") }, Every = 4 },

        // ---- sitting about
        new("sit", "", new[] { M("rest seated") }) { Loose = true, Asides = new[] { A("look round", ""), A("stretch", "") }, Every = 13 },
        new("lounge", "", new[] { M("lean back") }) { Loose = true, Asides = new[] { A("sigh", "bliss"), A("look round", "") }, Every = 12 },
        new("cuddle", "tender", new[] { M("lean close") }) { Loose = true, Asides = new[] { A("sigh", "bliss") }, Every = 9 },
        new("brood", "sorrow", new[] { M("chin on hand") }) { Asides = new[] { A("sigh", "sorrow", 2) }, Every = 8 },
        new("cry", "weep", new[] { M("weep") }) { Asides = new[] { A("wipe eyes", "weep") }, Every = 6 },

        // ---- the desk and the shelf
        new("type", "focus", new[] { M("type", 3, "laptop"), M("mouse", 1, "laptop") }) { Asides = new[] { A("look up", "", 2), A("sit back", "", 2), A("scratch head", "puzzle"), A("stretch", "yawn") }, Every = 11 },
        new("computer", "", new[] { M("mouse", 2, "laptop"), M("type", 1, "laptop") }) { Asides = new[] { A("sit back", "smile"), A("fist up", "delight", 2), A("lean in", "surprise", 2), A("throw hands", "stern") }, Every = 8 },
        new("write", "focus", new[] { M("write", 2, "pen", "paper"), M("pore over", 1, "paper") }) { Asides = new[] { A("sit back", "focus", 2), A("scratch head", "puzzle", 2), A("look up", "", 2), A("nod", "smile") }, Every = 8 },
        new("study", "focus", new[] { M("write", 1, "pen", "paper"), M("pore over", 2, "paper") }) { Asides = new[] { A("scratch head", "puzzle", 2), A("rub neck", "effort") }, Every = 9 },
        new("read", "focus", new[] { M("read", 1.3, "book in hand"), M("read low", 1, "book in hand") }) { Asides = new[] { A("turn page", "", 5), A("chuckle", "smile") }, Every = 3.6 },
        new("read poetry", "tender", new[] { M("read", 1, "book in hand"), M("read low", 1, "book in hand") }) { Asides = new[] { A("turn page", "", 2), A("heart", "tender", 1), A("sigh", "bliss") }, Every = 6 },
        new("browse shelf", "", new[] { M("browse") }) { Asides = new[] { A("reach up", ""), A("turn page", "puzzle") }, Every = 5 },

        new("drive", "focus", new[] { M("hold wheel") }) { Asides = new[] { A("look round", "") }, Every = 16 },

        // ---- screens, sound and the telephone
        new("watch television", "", new[] { M("watch screen") }) { Asides = new[] { A("laugh seated", "delight", 3), A("gasp", "surprise", 2), A("lean in", "worry", 2), A("yawn", "yawn"), A("point at screen", "delight") }, Every = 6 },
        new("telephone", "", new[] { M("lift receiver", 1.1, "receiver"), M("phone to ear", 1.5, "receiver"), M("hang up", 1.1, "receiver") }) { InOrder = true, Asides = new[] { A("phone hand", "smile", 3), A("nod", "", 2), A("laugh", "delight") }, Every = 3.5 },
        // (Called up where they are, on one of their own.)
        new("answer the telephone", "", new[] { M("phone to ear", 1, "phone") }) { Asides = new[] { A("phone hand", "smile", 3), A("nod", "", 2), A("laugh", "delight") }, Every = 3.5 },
        new("listen to music", "bliss", new[] { M("groove") }) { Asides = new[] { A("nod", "smile"), A("snap fingers", "smile", 2) }, Every = 5 },
        new("dance", "delight", new[] { M("dance step"), M("dance twist"), M("dance swing") }) { Asides = new[] { A("fist up", "delight") }, Every = 7 },
        new("paint at easel", "focus", new[] { M("paint strokes", 2, "pen"), M("look at the picture", 1, "pen") }) { Asides = new[] { A("nod", "smile") }, Every = 9 },
        new("play guitar", "bliss", new[] { M("strum") }) { Asides = new[] { A("nod", "smile") }, Every = 6 },
        new("exercise", "effort", new[] { M("squat", 2), M("star jumps", 1.5), M("arm raises") }) { Asides = new[] { A("wipe brow", "effort") }, Every = 11 },

        // ---- training (at a machine, on a mat; where the body is at each: Station in the view)
        new("treadmill walk", "", new[] { M("treadmill walk") }) { Opening = "hold the rails", Asides = new[] { A("look round", "") }, Every = 9 },
        new("treadmill run", "effort", new[] { M("treadmill run") }) { Opening = "hold the rails", Asides = new[] { A("wipe brow", "effort") }, Every = 9 },
        new("bike", "effort", new[] { M("bike"), M("bike on", 0) }) { Asides = new[] { A("wipe brow", "effort") }, Every = 11 },
        new("bench press", "effort", new[] { M("bench press", 1, "barbell") }),
        new("dumbbells", "effort", new[] { M("dumbbells", 1, "dumbbell", "other dumbbell") }),
        new("pull ups", "effort", new[] { M("pull ups") }),
        new("punch bag", "stern", new[] { M("punch bag") }) { Asides = new[] { A("shake hands dry", "effort") }, Every = 10 },
        new("yoga", "bliss", new[] { M("yoga", 3), M("yoga lunge") }) { InOrder = true },
        new("stretch down", "bliss", new[] { M("stretch down") }),

        // ---- making and mending
        new("paint picture", "focus", new[] { M("write", 1, "pen", "paper") }) { Asides = new[] { A("lean in", "tender", 2), A("look up", "", 2), A("nod", "smile"), A("scratch head", "puzzle") }, Every = 6 },
        new("mend", "focus", new[] { M("load"), M("sort") }) { Asides = new[] { A("press button", "puzzle", 2), A("wipe brow", "effort"), A("scratch head", "puzzle") }, Every = 5 },
        new("carve", "focus", new[] { M("chop", 1, "knife", "board") }) { Asides = new[] { A("lean in", "tender") }, Every = 6 },
        new("pick herbs", "tender", new[] { M("pick a leaf", 1, "sprigs") }) { Asides = new[] { A("lean in", "smile") }, Every = 9 },
        new("sing", "delight", new[] { M("sing out", 3), M("groove") }) { Asides = new[] { A("snap fingers", "smile", 2) }, Every = 9 },

        // ---- at work, and out in the lane
        new("shift", "focus", new[] { M("sort"), M("write standing", 0.6, "pen", "paper") }) { Asides = new[] { A("look up", "", 2), A("reach out", "", 2), A("wipe brow", "effort"), A("stretch", "yawn", 0.5) }, Every = 8 },
        new("bake", "focus", new[] { M("sort", 3), M("load") }) { Asides = new[] { A("reach out", "focus", 2), A("wipe brow", "effort", 2), A("look up", "smile") }, Every = 7 },
        // (Each trade of the lane at its own bench: the view has them stand up to it.)
        new("harbor", "focus", new[] { M("write standing", 1, "pen", "paper") }) { Asides = new[] { A("look up", "", 2), A("scratch head", "puzzle"), A("nod", "") }, Every = 7 },
        new("bakery", "effort", new[] { M("knead", 1, "dough") }) { Asides = new[] { A("wipe brow", "effort"), A("huff", "") }, Every = 10 },
        new("ferry", "focus", new[] { M("steer") }),
        new("dye-works", "effort", new[] { M("stir vat", 1, "paddle") }),
        new("orchard-rows", "focus", new[] { M("grade fruit", 1, "apple") }),
        new("kiln-market", "focus", new[] { M("shape pot", 1, "pot") }) { Asides = new[] { A("lean in", "tender") }, Every = 11 },
        new("ellison-stall", "smile", new[] { M("grade fruit", 1, "apple"), M("write standing", 1, "pen", "paper") }) { Asides = new[] { A("look up", "smile", 2), A("nod", "smile") }, Every = 7 },
        new("press", "focus", new[] { M("fold", 1, "paper"), M("load", 1, "paper") }) { Asides = new[] { A("lean in", "focus"), A("wipe brow", "effort") }, Every = 8 },
        new("clinic", "focus", new[] { M("write standing", 2, "pen", "paper"), M("sort") }) { Asides = new[] { A("look up", "smile", 2), A("nod", "smile") }, Every = 7 },
        new("reading-room", "smile", new[] { M("read", 1, "book in hand") }) { Asides = new[] { A("turn page", "", 2), A("look up", "smile", 2), A("nod", "smile") }, Every = 4 },
        // (An officer's: asked for by name, <see cref="ById"/>, by whatever duty they are at.)
        new("take notes", "focus", new[] { M("take notes", 1, "notepad", "pen") }) { Asides = new[] { A("nod", "") }, Every = 9 },
        new("take prints", "focus", new[] { M("take prints", 1, "swab", "sample card") }),
        new("photograph", "focus", new[] { M("photograph", 1, "camera") }),
        new("photograph low", "focus", new[] { M("photograph low", 1, "camera") }),
        new("interview", "", new[] { M("interview") }) { Asides = new[] { A("lean in", "focus") }, Every = 13 },
        new("answer questions", "worry", new[] { M("answer questions") }) { Asides = new[] { A("rub neck", "worry") }, Every = 14 },
        new("review board", "focus", new[] { M("review board") }) { Asides = new[] { A("hand on chin once", "puzzle") }, Every = 10 },
        new("in cuffs", "worry", new[] { M("in cuffs", 1, "handcuffs") }),
        new("escorting", "", new[] { M("escorting") }),
        new("warm hands", "bliss", new[] { M("warm hands", 2), M("close to the fire") }) { Asides = new[] { A("rub palms", "smile", 2) }, Every = 6 },
        new("market", "", new[] { M("look over", 2), M("weigh in hand", 1, "apple") }) { Asides = new[] { A("reach out", "puzzle", 2), A("lean in", "surprise"), A("hand on chin once", "puzzle") }, Every = 5 },
        new("audience", "delight", new[] { M("groove", 2), M("clap") }) { Asides = new[] { A("fist up", "delight") }, Every = 8 },
        new("picnic", "", new[] { M("sip and stand", 1, "cup") }) { Asides = new[] { A("sip", "savour", 3), A("look round", "smile") }, Every = 5 },
        // (Down on a blanket, or on their knees at a bed, where there is room at one: the view leads them down and up.)
        new("picnic, seated", "smile", new[] { M("down on the grass"), M("picnic sip", 1, "cup"), M("picnic eat", 1, "bowl in hand") }) { Asides = new[] { A("sip", "savour", 3), A("bite", "savour", 3), A("look round", "smile") }, Every = 4 },
        new("planting, kneeling", "tender", new[] { M("kneel down", 1, "trowel"), M("dig kneeling", 1, "trowel"), M("set seedling") }) { Asides = new[] { A("wipe brow", "effort"), A("look up", "smile") }, Every = 7 },
        new("chess", "focus", new[] { M("ponder board", 2), M("move a piece", 1, "chessman") }) { Asides = new[] { A("scratch head", "puzzle"), A("nod", "smile") }, Every = 8 },
        new("planting", "effort", new[] { M("dig", 1, "trowel") }) { Asides = new[] { A("wipe brow", "effort") }, Every = 7 },
        new("gathering", "smile", new[] { M("sip and stand", 1, "cup") }) { Asides = new[] { A("sip", "savour", 2), A("chuckle", "delight") }, Every = 6 },
        new("birthday", "delight", new[] { M("clap", 2), M("sip and stand", 1, "cup") }) { Asides = new[] { A("fist up", "delight") }, Every = 6 },
    };

    static readonly Dictionary<string, Act> BY_ID = ALL.ToDictionary((act) => act.Id);

    /// <summary>Every act there is.</summary>
    public static IReadOnlyList<Act> All => ALL;

    public static bool Has(string id) => BY_ID.ContainsKey(id);

    public static Act ById(string id) => BY_ID[id];

    // ---- pieces

    /// <summary>Whether an aside goes with what is in hand: nobody tastes from a knife, or wipes their brow with one.</summary>
    public static bool Fits(string clip, string[] with) => clip switch
    {
        "taste" => Array.IndexOf(with, "spoon") >= 0,
        "fork bite" => Array.IndexOf(with, "fork") >= 0,
        "sip" => Array.IndexOf(with, "cup") >= 0,
        "bite" => Array.IndexOf(with, "bowl in hand") >= 0,
        "wipe brow" or "wave smoke" or "season" => Array.IndexOf(with, "knife") < 0,
        "reach out" or "hand on chin once" => Array.IndexOf(with, "apple") < 0,
        _ => true,
    };

    /// <summary>
    /// The act of using a piece: by the label where an offer is its own thing to do, else by the clip and
    /// the piece. <paramref name="roll"/> (0..1, the view's, the same all through one use) picks where one offer covers two things.
    /// </summary>
    public static Act ForUse(string? clip, string? fixture, string? label = null, double roll = 0)
    {
        // (Asked of the machine alone, before anybody has chosen what to do on it.)
        if (label == null && clip == "exercise" && Workouts.At(fixture) is { } machine) return BY_ID[Workouts.ActOf(machine)];
        if (label != null)
        {
            if (label.StartsWith("Cuddle with ", StringComparison.Ordinal) || label == LiveOffers.CUDDLE) return BY_ID["cuddle"];
            if (Workouts.Of(label) is { } workout) return BY_ID[Workouts.ActOf(workout)];
            switch (label)
            {
                case Club.WATER: case Club.DRINK: case Club.SNACK: return BY_ID["picnic"];
                case Club.CHANGE: case Club.BACK: return BY_ID["change clothes"];
                case Club.PAY: case Club.JOIN: return BY_ID["write"];
                case LiveOffers.COOK_ANGRY: return BY_ID["cook angrily"];
                case LiveOffers.COOK_FAMILY: case LiveOffers.COOK_MEAL: return BY_ID["cook with care"];
                case LiveOffers.BROOD: return BY_ID["brood"];
                case LiveOffers.CRY: return BY_ID["cry"];
                case LiveOffers.STUDY: return BY_ID["study"];
                case LiveOffers.WRITE: case LiveOffers.PLAN: return BY_ID["write"];
                case LiveOffers.BROWSE: return BY_ID["browse shelf"];
                case LiveOffers.POETRY: return BY_ID["read poetry"];
                case Crafts.PAINT: return BY_ID[fixture == "easel" ? "paint at easel" : "paint picture"];
                case Crafts.ACCOUNTS: return BY_ID["write"];
                case Crafts.CARVE: case Crafts.PRESERVE: return BY_ID["carve"];
                case Crafts.HERBS: return BY_ID["pick herbs"];
                case Crafts.SING: case Crafts.BUSK: return BY_ID["sing"];
                case Upkeep.MEND: case Upkeep.SERVICE: return BY_ID["mend"];
                case "Use computer": return BY_ID["computer"];
                case Care.FEED: case Care.COMFORT: case Care.BED: case Care.PLAY: return BY_ID["rock the baby"];
                case Care.CHANGE: return BY_ID["change the baby"];
                // (In bed there is nothing to write on.)
                case Upbringing.HOMEWORK: return BY_ID[clip == "recline" ? "read" : "study"];
            }
        }
        // (What a story sends somebody to do at a piece: Actions.WorkAt. Nobody cleans their teeth over the washing-up, or spreads a cover over a broken stove.)
        if (label != null && label.StartsWith("Mending the ", StringComparison.Ordinal)) return BY_ID["mend"];
        if (clip == "rinse" && label != null && (label.StartsWith("Washing up", StringComparison.Ordinal) || label.StartsWith("Cleaning", StringComparison.Ordinal))) return BY_ID["wash hands"];
        // (Training: the clip by its own name, or a machine by what it is.)
        if (clip != null && TRAINING.Contains(clip)) return BY_ID[clip];
        if (clip == "exercise" && TrainingAt(fixture, label, roll) is { } training) return BY_ID[training];
        return BY_ID[clip switch
        {
            "sleep" or "nap" => "asleep",
            "tidy" => fixture == "rug" ? "shake rug" : "make bed",
            "sit" => fixture == "lounge" ? "lounge" : "sit",
            "recline" => "lounge",
            "eat" => "eat",
            "work" => fixture == "lamp" ? "switch" : "type",
            "snack" => "fridge snack",
            "cook" => fixture == "grill" ? "grill" : "cook",
            "dish" => "eat standing",
            "wash" => "load clothes",
            "dry" => "fold clothes",
            "toilet" => "toilet",
            "rinse" => roll < 0.5 ? "brush teeth" : "wash hands",
            "bathe" => roll < 0.7 ? "shower" : "shower, singing",
            "soak" => "bath",
            "watch" => "watch television",
            "call" => "telephone",
            "answer" => "answer the telephone",
            "read" => "read",
            "listen" => "listen to music",
            "water" => "water plant",
            "admire" => fixture == "chess" ? "chess" : "admire",
            "dance" => "dance",
            // (Asked for by name, for pieces yet to come.)
            "sweep" => "sweep",
            "exercise" => "exercise",
            "strum" => "play guitar",
            "craft" => "mend",
            _ => "standing",
        }];
    }

    /// <summary>Whether that clip is a way of training by its own name.</summary>
    public static bool Trains(string clip) => TRAINING.Contains(clip);

    static readonly HashSet<string> TRAINING = new() { "treadmill walk", "treadmill run", "bike", "bench press", "dumbbells", "pull ups", "punch bag", "yoga", "stretch down" };

    /// <summary>What is done at a piece to train on, by the piece's kind and the offer's words (null: no such piece).</summary>
    static string? TrainingAt(string? fixture, string? label, double roll) => fixture switch
    {
        "treadmill" => label?.Contains("run", StringComparison.OrdinalIgnoreCase) == true ? "treadmill run" : label?.Contains("walk", StringComparison.OrdinalIgnoreCase) == true || roll < 0.4 ? "treadmill walk" : "treadmill run",
        "bike" or "exercise bike" => "bike",
        "bench press" or "weights" or "weight bench" => "bench press",
        "dumbbells" => "dumbbells",
        "pull-up bar" or "pull ups" => "pull ups",
        "punch bag" => "punch bag",
        "mat" or "yoga mat" => roll < 0.7 ? "yoga" : "stretch down",
        _ => null,
    };

    /// <summary>Every use a piece can offer anyone: the piece, the clip and the label (a test walks them).</summary>
    public static IEnumerable<(string Fixture, string Clip, string Label)> Uses =>
        ObjectActions.EveryOffer.Concat(LiveOffers.EveryOffer).Select((o) => (o.Fixture, o.Offer.Clip, o.Offer.Label));

    /// <summary>What a piece may be used for: every act of its offers (with <paramref name="clip"/>: of those done in that way), whichever way the roll falls.</summary>
    public static HashSet<Act> At(string fixture, string? clip = null)
    {
        var acts = new HashSet<Act>();
        foreach (var (at, way, label) in Uses)
        {
            if (at != fixture || clip != null && way != clip) continue;
            for (var roll = 0.0; roll < 1; roll += 0.1) acts.Add(ForUse(way, at, label, roll));
        }
        if (acts.Contains(BY_ID["grill"])) acts.Add(BY_ID["grill, open"]);
        if (acts.Contains(BY_ID["eat standing"])) acts.Add(BY_ID["dish from the cupboard"]);
        if (acts.Contains(BY_ID["toilet"])) acts.Add(BY_ID["toilet, undone"]);
        return acts;
    }

    // ---- what is not a use

    /// <summary>The kinds of happening people stand about at (Happenings), and one a caller names.</summary>
    public static readonly string[] LINGERS = { "music", "bonfire", "lanterns", "market", "planting", "picnic", "cider", "gathering", "birthday", "club" };

    /// <summary>The act of anything else someone may be at: a shift, a happening, on the way, nothing.</summary>
    public static Act ForAction(string? type, string? happening = null) => type switch
    {
        "shift" => BY_ID["shift"],
        "go" or "ride" => BY_ID["walking"],
        "linger" => BY_ID[happening switch
        {
            "bonfire" or "lanterns" => "warm hands",
            "music" or "club" => "audience",
            "market" => "market",
            "planting" => "planting",
            "picnic" or "cider" => "picnic",
            "birthday" => "birthday",
            _ => "gathering",
        }],
        _ => BY_ID["standing"],
    };

    /// <summary>What is done at a workplace's own bench (null: a place without one).</summary>
    public static Act? ForTrade(string site) => BY_ID.GetValueOrDefault(site) is { } act && Workplaces.WorkSiteById(site) != null ? act : null;

    // ---- talk

    /// <summary>The tones a conversation can have (Conversation.Tone): what was offered, as the social card has it.</summary>
    public static readonly string[] TONES = { "chat", "joke", "kind", "fond", "confide", "fight", "apology", "breakup", "opening", "walk", "sit", "meal", "kiss", "partner", "movein" };

    /// <summary>How a line can land with a listener.</summary>
    public static readonly string[] REACTIONS = { "lands", "flat", "awkward", "offends" };

    /// <summary>What someone does about a person they see (Reactions).</summary>
    public static readonly string[] SIGHTS = { "nod", "wave", "warm", "smile", "comfort", "away", "hurt", "sting", "stare" };

    /// <summary>What the one saying the line does. A <paramref name="roll"/> of 0..1 picks between two ways of it.</summary>
    public static TalkAct Says(string? topic, double roll = 0) => topic switch
    {
        "small_talk" => roll < 0.5 ? new("open", "smile", 0.6) : new("beat", "smile", 0.6),
        "weather" => roll < 0.5 ? new("look at sky", "puzzle", 0.6) : new("shrug", "", 0),
        "work" => new("count off", "focus", 0.5),
        "hobby" => new("show size", "delight", 0.7),
        "event" => new("point aside", "delight", 0.6),
        "gossip" => new("whisper", "smirk", 0.9),
        "memory" => new("look back", "tender", 0.8),
        "flirt" => roll < 0.5 ? new("hair flick", "flirt", 1) : new("heart", "flirt", 1),
        "deep" => new("heart", "tender", 0.8),
        "complain" => new("throw hands", "stern", 0.8),
        "joke" => new("joke", "smirk", 0.9),
        "tease" => new("nudge", "smirk", 0.9),
        _ => new("open", "", 0),
    };

    /// <summary>What a listener does, by the topic and how the line landed.</summary>
    public static TalkAct Hears(string? topic, string? reaction, double roll = 0) => reaction switch
    {
        "lands" => topic switch
        {
            "joke" => roll < 0.5 ? new("belly laugh", "laugh", 1) : new("laugh", "laugh", 1),
            "tease" => new("laugh", "delight", 0.8),
            "flirt" => new("bashful", "flirt", 1),
            "gossip" => new("gasp", "surprise", 0.9),
            "deep" or "memory" => new("slow nod", "tender", 0.9),
            "complain" => new("slow nod", "worry", 0.7),
            "event" or "hobby" => new("nod", "delight", 0.6),
            _ => new("nod", "smile", 0.7),
        },
        "awkward" => roll < 0.5 ? new("rub neck", "cringe", 0.9) : new("fidget hands", "cringe", 0.9),
        "offends" => new("recoil", "affront", 1),
        "flat" => topic == "joke" ? new("tilt", "puzzle", 0.7) : new("tilt", "", 0),
        _ => new("nod", "", 0),
    };

    /// <summary>What someone does about a person they see: a wave, a face turned away.</summary>
    public static TalkAct Sees(string? kind) => kind switch
    {
        "nod" => new("nod", "smile", 0.5),
        "wave" => new("wave", "smile", 0.8),
        "warm" => new("big wave", "delight", 1),
        "smile" => new("tilt", "tender", 0.8),
        "comfort" => new("comfort", "worry", 0.8),
        "away" => new("look away", "stern", 0.6),
        "hurt" => new("recoil", "affront", 1),
        "sting" => new("sink", "sorrow", 1),
        "stare" => new("gasp", "surprise", 0.7),
        _ => new("", "", 0),
    };

    /// <summary>
    /// How a pair in this tone carries itself between lines: null leaves the ordinary talk. In a row the
    /// one with the floor jabs a finger, and the other stands with arms folded.
    /// </summary>
    public static Act? ForTone(string? tone, bool speaking) => tone switch
    {
        "fight" or "breakup" => TONE_ACTS[speaking ? "row" : "arms folded"],
        "apology" => TONE_ACTS["sorry"],
        "fond" or "kiss" or "partner" or "movein" => TONE_ACTS["close"],
        "confide" => TONE_ACTS["quiet word"],
        _ => null,
    };

    static readonly Dictionary<string, Act> TONE_ACTS = new Act[]
    {
        new("row", "affront", new[] { M("square up") }) { Asides = new[] { A("jab finger", "affront", 3), A("throw hands", "affront", 2) }, Every = 1.2 },
        new("arms folded", "stern", new[] { M("arms folded") }) { Asides = new[] { A("head shake", "stern", 2), A("huff", "stern") }, Every = 3 },
        new("sorry", "sorrow", new[] { M("hang head") }) { Loose = true, Asides = new[] { A("open", "sorrow", 2), A("heart", "sorrow") }, Every = 4 },
        new("close", "flirt", new[] { M("sway close") }) { Loose = true, Asides = new[] { A("hair flick", "flirt"), A("bashful", "flirt") }, Every = 6 },
        new("quiet word", "tender", new[] { M("lean to them") }) { Loose = true, Asides = new[] { A("slow nod", "tender", 2) }, Every = 5 },
    }.ToDictionary((act) => act.Id);

    /// <summary>The acts of a conversation's tone.</summary>
    public static IEnumerable<Act> ToneActs => TONE_ACTS.Values;

    // ---- nothing on

    /// <summary>
    /// How someone with nothing on stands (or sits) by how they feel, who they are and the air round them. The
    /// cold and the heat come first (<paramref name="outside"/>, °C), then a strong feeling, then their nature.
    /// </summary>
    public static Act Idle(string? emotion, double strength, bool seated, bool outside = false, double celsius = 15, Traits? traits = null, bool child = false)
    {
        if (!seated && outside && celsius <= 3) return IDLES["cold"];
        if (!seated && outside && celsius >= 27) return IDLES["hot"];
        var feels = strength >= 0.3 ? emotion : null;
        var id = feels switch
        {
            "tired" => "tired",
            "cheerful" or "happy" => "bouncy",
            "flirty" => "coy",
            "sad" or "lonely" => "low",
            "tense" or "uneasy" or "restless" => "nervous",
            "angry" => "seething",
            "bored" => "bored",
            "hungry" => "hungry",
            "grubby" => "grubby",
            _ => "easy",
        };
        // (A child with nothing on plays at something, whatever their nature.)
        if (child && !seated && (id is "easy" or "bouncy" or "bored")) return IDLES["at play"];
        if (id == "easy" && !seated && traits != null)
        {
            if (Needs.TraitAxis(traits.Playfulness, 0.5) >= 0.68) id = "playful";
            else if (Needs.TraitAxis(traits.Neatness, 0.5) >= 0.68) id = "neat";
            else if (Needs.TraitAxis(traits.Sociability, 0.5) <= 0.32) id = "shy";
        }
        return IDLES[seated ? id + ", seated" : id];
    }

    static readonly Dictionary<string, Act> IDLES = MakeIdles();

    static Dictionary<string, Act> MakeIdles()
    {
        var list = new List<Act>
        {
            new("easy", "", new[] { M("stand easy") }) { Asides = new[] { A("look round"), A("watch"), A("stretch") }, Every = 14 },
            new("tired", "", new[] { M("droop") }) { Asides = new[] { A("yawn", "yawn", 3), A("rub neck", "effort"), A("rub eyes", "yawn", 2) }, Every = 7 },
            new("bouncy", "", new[] { M("bounce") }) { Asides = new[] { A("fist up", "delight"), A("look round", "smile", 2), A("snap fingers", "smile", 2) }, Every = 9 },
            new("coy", "", new[] { M("sway close") }) { Asides = new[] { A("hair flick", "flirt", 2), A("look round", "flirt") }, Every = 8 },
            new("low", "", new[] { M("hang head") }) { Asides = new[] { A("sigh", "sorrow", 3), A("hug self", "sorrow", 2), A("wipe eyes", "sorrow") }, Every = 9 },
            new("nervous", "", new[] { M("fidget") }) { Asides = new[] { A("fidget hands", "worry", 3), A("look round", "worry", 2), A("rub neck", "worry") }, Every = 6 },
            new("seething", "", new[] { M("square up") }) { Asides = new[] { A("huff", "stern", 2), A("head shake", "stern"), A("throw hands", "affront") }, Every = 7 },
            new("bored", "", new[] { M("slouch") }) { Asides = new[] { A("sigh", "", 2), A("watch", ""), A("look round", "") }, Every = 8 },
            new("hungry", "", new[] { M("stand easy") }) { Asides = new[] { A("pat belly", "worry", 3), A("look round", "") }, Every = 9 },
            new("grubby", "", new[] { M("stand easy") }) { Asides = new[] { A("sniff self", "disgust", 3), A("scratch head", "scrunch", 2) }, Every = 9 },
            new("cold", "cold", new[] { M("shiver") }) { Asides = new[] { A("rub palms", "cold", 2) }, Every = 6 },
            new("hot", "hot", new[] { M("wilt") }) { Asides = new[] { A("fan self", "hot", 3), A("wipe brow", "hot", 2) }, Every = 5 },
            new("playful", "", new[] { M("bounce") }) { Asides = new[] { A("snap fingers", "smile", 2), A("look round", "smile") }, Every = 11 },
            new("neat", "", new[] { M("stand easy") }) { Asides = new[] { A("straighten clothes", "", 3), A("look round", "") }, Every = 11 },
            new("shy", "", new[] { M("hug arm") }) { Asides = new[] { A("look away", ""), A("fidget hands", "") }, Every = 12 },
            new("at play", "smile", new[] { M("hopscotch", 2), M("aeroplane", 2), M("bounce") }) { Asides = new[] { A("fist up", "delight", 2), A("look round", "smile"), A("fidget hands", "") }, Every = 7 },
            // Seated, by the same names: what a chair leaves free.
            new("easy, seated", "", new[] { M("rest seated") }) { Asides = new[] { A("look round"), A("stretch") }, Every = 14 },
            new("tired, seated", "", new[] { M("nod off") }) { Asides = new[] { A("yawn", "yawn", 3), A("rub eyes", "yawn", 2) }, Every = 9 },
            new("bouncy, seated", "", new[] { M("tap knees") }) { Asides = new[] { A("look round", "smile"), A("chuckle", "smile") }, Every = 9 },
            new("coy, seated", "", new[] { M("rest seated") }) { Asides = new[] { A("hair flick", "flirt") }, Every = 9 },
            new("low, seated", "", new[] { M("chin on hand") }) { Asides = new[] { A("sigh", "sorrow", 2) }, Every = 9 },
            new("nervous, seated", "", new[] { M("tap knees") }) { Asides = new[] { A("look round", "worry", 2), A("rub neck", "worry") }, Every = 6 },
            new("seething, seated", "", new[] { M("rest seated") }) { Asides = new[] { A("huff", "stern", 2), A("head shake", "stern") }, Every = 7 },
            new("bored, seated", "", new[] { M("chin on hand") }) { Asides = new[] { A("sigh", ""), A("look round", "") }, Every = 9 },
            new("hungry, seated", "", new[] { M("rest seated") }) { Asides = new[] { A("look round", "") }, Every = 9 },
            new("grubby, seated", "", new[] { M("rest seated") }) { Asides = new[] { A("scratch head", "scrunch") }, Every = 9 },
        };
        return list.ToDictionary((act) => act.Id, (act) => act with { Loose = true });
    }

    /// <summary>The idles, by name.</summary>
    public static IEnumerable<Act> Idles => IDLES.Values;

    /// <summary>Every clip, tool and face the table names (the view must have each).</summary>
    public static (HashSet<string> Clips, HashSet<string> Tools, HashSet<string> Faces) Named()
    {
        HashSet<string> clips = new(), tools = new(), faces = new();
        void Face(string face) { if (face.Length > 0) faces.Add(face); }
        void Said(TalkAct act) { if (act.Clip.Length > 0) clips.Add(act.Clip); Face(act.Face); }
        foreach (var act in ALL.Concat(TONE_ACTS.Values).Concat(IDLES.Values))
        {
            Face(act.Face);
            if (act.Opening != null) clips.Add(act.Opening);
            foreach (var move in act.Moves) { clips.Add(move.Clip); tools.UnionWith(move.With); }
            foreach (var aside in act.Asides) { clips.Add(aside.Clip); Face(aside.Face); }
        }
        foreach (var roll in new[] { 0.0, 0.9 })
            foreach (var topic in Topics.ALL)
            {
                Said(Says(topic, roll));
                foreach (var reaction in REACTIONS) Said(Hears(topic, reaction, roll));
            }
        foreach (var kind in SIGHTS) Said(Sees(kind));
        return (clips, tools, faces);
    }
}
