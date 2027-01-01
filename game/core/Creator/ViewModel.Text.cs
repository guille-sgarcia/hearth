using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

/// <summary>viewmodel.ts TEXT: every fixed string the creator shows. One table, so the label test can check them all.</summary>
public static class CreatorText
{
    public const string Title = "Make a person";
    public const string Done = "Done", Cancel = "Cancel", Undo = "Undo", Redo = "Redo";
    public const string UndoNamed = "Undo: {0}", RedoNamed = "Redo: {0}";
    public const string Shuffle = "Shuffle", ShuffleTitle = "Shuffle these parts", ShuffleRun = "Shuffle now", ShuffleAll = "All", ShuffleNone = "None";
    public const string ShuffleLocked = "Locked in its section";
    public const string Looks = "Saved looks";
    public const string AddPerson = "Add a person", NewPerson = "New person", CopyPerson = "Copy of {0}", RemovePerson = "Remove {0}";
    public const string FirstName = "First name", FamilyName = "Family name";
    public const string Frame = "Frame", FrameFeminine = "Feminine", FrameMasculine = "Masculine";
    public const string WearPref = "Show clothes for", WearFem = "Feminine", WearMasc = "Masculine", WearAny = "Anyone";
    public const string SectionShuffle = "Shuffle this section", SectionLock = "Keep this section when shuffling", SectionUnlock = "Let shuffle change this section";
    public const string SectionReset = "Put this section back as it was";
    public const string Scope = "Applies to", ScopePerson = "Every outfit", ScopeOutfit = "This outfit only";
    public const string EveryOutfit = "in every outfit", ThisOutfit = "in this outfit";
    public const string Search = "Search", Filters = "Filters", ClearFilters = "Clear", ShowEverything = "Show items for every occasion";
    public const string LeanLabel = "Cut", LeanFem = "Feminine", LeanMasc = "Masculine", LeanAny = "Anyone";
    public const string MoodsLabel = "Mood", ColourLabel = "Colour", LengthLabel = "Length", TextureLabel = "Texture", OtherLabel = "Other";
    public const string NoItems = "Nothing matches these filters.", NothingYet = "Nothing to choose here yet.", Soon = "Soon";
    public const string Custom = "Custom colour", AddColour = "Pick any colour", Recent = "Recent", FromOutfit = "From this outfit", Hex = "Hex";
    public const string Apply = "Use", Close = "Close", Save = "Save";
    public const string ReplacedByFull = "Replaced by a full-body piece.", BackToSeparates = "Wear separates again";
    public const string WearEverywhere = "Wear in every outfit", TakeOffEverywhere = "Take off everywhere";
    public const string Sides = "Sides", SideBoth = "Both", SideLeft = "Left", SideRight = "Right";
    public const string Outfit = "Outfit {0}", OutfitAdd = "New outfit", OutfitAddFresh = "Start fresh", OutfitAddCopy = "Copy this one";
    public const string OutfitDuplicate = "Duplicate", OutfitRename = "Rename", OutfitDelete = "Delete", OutfitDefault = "Make default";
    public const string OutfitIsDefault = "Default", OutfitReroll = "Shuffle this outfit", OutfitSave = "Save outfit";
    public const string OutfitName = "Outfit name", OutfitList = "Outfits";
    public const string Rotate = "When dressing", RotateFirst = "Always the default", RotateRandom = "Mix them up";
    public const string DeleteOutfitQ = "Delete this outfit?", DeleteOutfitBody = "“{0}” will be removed from {1}.";
    public const string RemovePersonQ = "Remove {0}?", RemovePersonBody = "They leave this household when you press Done.";
    public const string CancelQ = "Leave without saving?", CancelBody = "Your changes to this household will be lost.";
    public const string KeepEditing = "Keep editing", Discard = "Discard changes", ConfirmDelete = "Delete", ConfirmRemove = "Remove";
    public const string MatchHair = "Match hair colour", OddEyes = "Different right eye", RightEye = "Right eye";
    public const string Shade = "Fine shade", Amount = "Strength", Size = "Size", Turn = "Turn", Mirror = "Mirror";
    public const string NoTattoo = "No tattoo here", TattooCount = "{0} of {1} placed", TattooFull = "All {0} places are used. Remove one first.";
    public const string Placed = "Placed", DetailsPlaced = "On the skin", AddDetail = "Add a detail", Remove = "Remove";
    public const string Pad = "Build", PadX = "Softness", PadY = "Muscle", PadHint = "Drag the dot. Arrow keys nudge it.";
    public const string Lean = "Lean", Heavy = "Heavy", Toned = "Toned", Slight = "Slight";
    public const string Proportions = "Proportions", Stature = "Stature", Regions = "Jump to a part of the body";
    public const string PresetsNone = "No presets yet.", StyledApplyTo = "Apply to", StyledAll = "Every occasion", StyledHere = "This outfit";
    public const string StyledApplied = "Applied to {0}", StyledAppliedHere = "Applied to this {0} outfit", StyledAppliedHair = "Hair and makeup applied";
    public const string OverviewPieces = "Pieces in this outfit", BothSides = "{0} (both)", OverviewPick = "Choose a part of the body";
    public const string LibPeople = "People", LibOutfits = "Outfits", LibStyles = "Styles", LibSavePerson = "Save this person";
    public const string LibSaveOutfit = "Save this outfit", LibSaveStyle = "Save hair, makeup and clothes", LibEmpty = "Nothing saved yet.";
    public const string LibApply = "Use", LibAddMember = "Add as new person", LibExport = "Copy as text", LibDelete = "Delete";
    public const string LibImport = "Paste a look", LibImportGo = "Add to library", LibImportHint = "Paste text that starts with hearth-look:";
    public const string LibNoStore = "Saving looks needs browser storage, which is off here.", LibSaved = "Saved to your looks.";
    public const string LibCopied = "Copied. Paste it anywhere to share.", LibDeleteQ = "Delete “{0}”?", LibDeleteBody = "It is removed from your saved looks.";
    public const string LibUnavailable = "Saved looks are not ready yet.", LibName = "Name";
    public const string LibOutfitsFull = "{0} already has {1} outfits. Remove one to add this.", LibOutfitAdded = "Added to {0}";
    public const string Fitting = "Fitting…", TurnLeft = "Turn left", TurnRight = "Turn right", Front = "Face front", Sculpt = "Shape by hand";
    public const string SculptHint = "Drag a part of the body: away from the middle makes it more, toward it less; up and down moves its second control. A drag follows one direction unless you go diagonally. Alt-click a part to reset it.";
    public const string SculptHintFace = "Drag a feature: outward makes it more, inward less; up and down moves its second control. Alt-click to reset it.";
    public const string SculptOut = "drag out for more", SculptUp = "drag up for more", SculptReset = "{0} back to default";
    public const string EscAgain = "Press Esc again to leave", Poses = "Pose", DoneFailed = "The new look could not be kept. Nothing was changed; try Done again or Cancel.";
    public const string SheetGrow = "Show more", SheetShrink = "Show less";
    public static readonly OrderedMap<string> Framings = Map(
        ("full", "Whole body"), ("upper", "Upper body"), ("head", "Head"), ("ear", "Ear"), ("legs", "Legs"), ("feet", "Feet"), ("hands", "Hands"), ("back", "Back"));
    public static readonly OrderedMap<string> PoseNames = Map(("stand", "Stand"), ("walk", "Walk"), ("sit", "Sit"), ("lie", "Lie down"));
    public static readonly OrderedMap<string> ZoneNames = Map(
        ("body", "Body"), ("face", "Face"), ("hair", "Hair"), ("skin", "Skin"), ("makeup", "Makeup"), ("clothes", "Outfits"), ("extras", "Accessories"), ("looks", "Looks"), ("story", "Story"));
    public const string KeysHelp = "1–9 sections  ·  R shuffle  ·  ← → turn  ·  F front  ·  , . outfits  ·  Ctrl+Z undo";

    internal static OrderedMap<string> Map(params (string Key, string Value)[] pairs)
    {
        var map = new OrderedMap<string>();
        foreach (var (k, v) in pairs) map[k] = v;
        return map;
    }

    /// <summary>Every string in this table, in declaration order.</summary>
    public static IEnumerable<string> All()
    {
        foreach (var f in typeof(CreatorText).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (f.IsLiteral && f.FieldType == typeof(string)) yield return (string)f.GetRawConstantValue()!;
            else if (f.GetValue(null) is OrderedMap<string> map) foreach (var v in map.Values) yield return v;
        }
    }

    static readonly Regex SLOT = new(@"\{(\d)\}");

    /// <summary>viewmodel.ts fmt: "{0}" … "{9}" from the arguments ("" past the end).</summary>
    public static string Fmt(string s, params object[] args) =>
        SLOT.Replace(s, (m) =>
        {
            var i = m.Groups[1].Value[0] - '0';
            return i < args.Length ? JsText(args[i]) : "";
        });

    static string JsText(object v) => v switch
    {
        double d => JsMath.Str(d),
        int i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };
}

/// <summary>viewmodel.ts label tables.</summary>
public static class CreatorLabels
{
    static OrderedMap<string> Map(params (string, string)[] pairs) => CreatorText.Map(pairs);

    public static readonly OrderedMap<string> PART_LABELS = Map(
        ("body", "Body shape"), ("face", "Face"), ("skin", "Skin tone"), ("eyes", "Eye colour"), ("hair", "Hairstyle and colour"), ("brows", "Brows"),
        ("facialHair", "Facial hair"), ("makeup", "Makeup"), ("details", "Skin details"), ("tattoos", "Tattoos"), ("piercings", "Piercings"),
        ("accessories", "Accessories"), ("outfits", "Every outfit"), ("currentOutfit", "This outfit"), ("eyeShape", "Eye shape"));

    public static readonly OrderedMap<string> MOOD_LABELS = Map(
        ("casual", "Easy"), ("smart", "Sharp"), ("sporty", "Active"), ("cosy", "Snug"), ("bold", "Loud"), ("classic", "Timeless"), ("boho", "Free"),
        ("utility", "Practical"), ("romantic", "Soft"), ("minimal", "Spare"));

    public static readonly OrderedMap<string> FACET_LABELS = Map(
        ("short", "Short"), ("medium", "Medium"), ("long", "Long"), ("straight", "Straight"), ("wavy", "Wavy"), ("curly", "Curly"), ("coily", "Coily"),
        ("tied", "Tied up"), ("hatSafe", "Fits under a hat"), ("plain", "Plain"), ("pattern", "Patterned"), ("warm", "Warm"), ("cool", "Cool"));

    public static readonly OrderedMap<string> FAMILY_LABELS = Map(
        ("red", "Red"), ("orange", "Orange"), ("yellow", "Yellow"), ("green", "Green"), ("teal", "Teal"), ("blue", "Blue"), ("purple", "Purple"), ("pink", "Pink"),
        ("brown", "Brown"), ("neutral", "Grey"), ("dark", "Dark"), ("light", "Light"));

    public static readonly OrderedMap<string> FAMILY_HEX = Map(
        ("red", "#c4453c"), ("orange", "#e08a3c"), ("yellow", "#e6c44f"), ("green", "#5d8a4c"), ("teal", "#3f8f87"), ("blue", "#3f6fb0"), ("purple", "#7a5aa8"),
        ("pink", "#d46a95"), ("brown", "#7a5232"), ("neutral", "#9a9a9a"), ("dark", "#25232a"), ("light", "#f1ece2"));

    public static readonly OrderedMap<string> TATTOO_ZONE_LABELS = Map(
        ("upperArmL", "Left upper arm"), ("upperArmR", "Right upper arm"), ("forearmL", "Left forearm"), ("forearmR", "Right forearm"),
        ("handL", "Left hand"), ("handR", "Right hand"), ("chestL", "Left chest"), ("chestR", "Right chest"), ("ribsL", "Left side"), ("ribsR", "Right side"),
        ("upperBack", "Upper back"), ("lowerBack", "Lower back"), ("nape", "Back of neck"), ("neckSide", "Side of neck"),
        ("thighL", "Left thigh"), ("thighR", "Right thigh"), ("calfL", "Left calf"), ("calfR", "Right calf"), ("ankleL", "Left ankle"), ("ankleR", "Right ankle"));

    public static readonly OrderedMap<string> GROUP_LABELS = Map(
        ("build", "Shape"), ("neck", "Neck"), ("torso", "Torso"), ("bust", "Bust"), ("arms", "Arms"), ("legs", "Legs"), ("hands-feet", "Hands and feet"),
        ("head", "Head"), ("forehead", "Forehead"), ("brow", "Brow"), ("eyes", "Eyes"), ("nose", "Nose"), ("mouth", "Mouth"), ("cheeks", "Cheeks"), ("jaw", "Jaw and chin"),
        ("chin", "Chin"), ("ears", "Ears"));

    /// <summary>types.ts OCCASION_LABELS.</summary>
    public static readonly OrderedMap<string> OCCASION_LABELS = Map(
        ("everyday", "Everyday"), ("formal", "Dressy"), ("active", "Active"), ("sleep", "Sleepwear"), ("party", "Going out"), ("swim", "Swim"));

    /// <summary>Words for an undo step label ("shape" → "body shape"). Session labels are op kinds or free text.</summary>
    public static readonly OrderedMap<string> STEP_WORDS = Map(
        ("shape", "shape"), ("shapes", "shape"), ("frame", "frame"), ("wearPref", "clothes shown"), ("skin", "skin"), ("eyes", "eyes"), ("hair", "hair"),
        ("hairColor", "hair colour"), ("brows", "brows"), ("facialHair", "facial hair"), ("makeup", "makeup"), ("detail", "skin detail"), ("tattoo", "tattoo"),
        ("piercing", "piercing"), ("wear", "clothes"), ("acc", "accessory"), ("colour", "colour"), ("variant", "style"), ("amount", "strength"),
        ("outfitAdd", "new outfit"), ("outfitRemove", "delete outfit"), ("outfitMove", "outfit order"), ("outfitRename", "outfit name"), ("outfitPut", "outfit"),
        ("styled", "styled look"), ("replace", "look"), ("randomize", "shuffle"), ("name", "name"));

    public static string StepLabel(string label) => STEP_WORDS.TryGetValue(label, out var w) ? w : label;

    /// <summary>Which drawers a hotspot on the figure offers.</summary>
    public static readonly OrderedMap<IReadOnlyList<HotChip>> HOTSPOT_CHIPS = new()
    {
        ["head"] = new HotChip[] { new("Hair", "hair", "hair"), new("Hat", "extras", "hat"), new("Face", "face", "head") },
        ["ear"] = new HotChip[] { new("Earrings", "extras", "ears"), new("Ear piercing", "extras", "ears") },
        ["face"] = new HotChip[] { new("Face", "face", "head"), new("Makeup", "makeup", "eyes"), new("Glasses", "extras", "glasses") },
        ["torso"] = new HotChip[] { new("Top", "clothes", "top"), new("Necklace", "extras", "neck") },
        ["wrist"] = new HotChip[] { new("Wrist", "extras", "wrists"), new("Rings", "extras", "rings") },
        ["hand"] = new HotChip[] { new("Rings", "extras", "rings"), new("Nails", "makeup", "nails") },
        ["legs"] = new HotChip[] { new("Bottom", "clothes", "bottom"), new("Legwear", "clothes", "legwear") },
        ["feet"] = new HotChip[] { new("Shoes", "clothes", "shoes") },
    };

    /// <summary>Every string the UI can show from its fixed tables (for the label test).</summary>
    public static List<string> AllLabels()
    {
        var output = new List<string>(CreatorText.All());
        foreach (var map in new[] { PART_LABELS, MOOD_LABELS, FACET_LABELS, FAMILY_LABELS, TATTOO_ZONE_LABELS, GROUP_LABELS, STEP_WORDS, OCCASION_LABELS })
            output.AddRange(map.Values);
        foreach (var z in CreatorVM.TABS.Values) output.AddRange(z.Select((t) => t.Label));
        foreach (var list in HOTSPOT_CHIPS.Values) output.AddRange(list.Select((x) => x.Label));
        output.AddRange(CreatorVM.BODY_REGIONS.Select((r) => r.Label));
        output.AddRange(SlotRules.SLOT_RULES.Values.Select((r) => r.Label));
        return output;
    }
}
