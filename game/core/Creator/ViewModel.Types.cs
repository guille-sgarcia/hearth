using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

// viewmodel.ts: the state the shell keeps outside the session, and the plain objects every
// control is drawn from. Each click a control can make is a VmAction built here.

/// <summary>viewmodel.ts TabDef.</summary>
public sealed record TabDef(string Id, string Label);

/// <summary>viewmodel.ts FilterState. Lean and Family null = off.</summary>
public sealed record FilterState(string Text, bool Everything, string? Lean, IReadOnlyList<string> Moods, IReadOnlyList<string> Facets, string? Family)
{
    public static readonly FilterState EMPTY = new("", false, null, Array.Empty<string>(), Array.Empty<string>(), null);
}

/// <summary>viewmodel.ts UiState. Channel: per slot, which channel the swatch row edits. Sides: per pair (keyed by the left slot): both, left or right.</summary>
public sealed record UiState(
    FilterState Filters,
    IReadOnlyDictionary<string, string> Channel,
    IReadOnlyDictionary<string, string> Sides,
    string DetailSlot,
    string TattooZone,
    string StyledWhere,
    string? StyledLast,
    IReadOnlyList<string> Locks,
    IReadOnlyList<string> ShuffleParts,
    IReadOnlyDictionary<string, string> LastTab)
{
    public static UiState Initial() => new(
        FilterState.EMPTY, new OrderedMap<string>(), new OrderedMap<string>(), "freckles", "forearmL", "all", null,
        Array.Empty<string>(), LookRandom.RANDOM_PARTS.Where((p) => p != "currentOutfit").ToList(), new OrderedMap<string>());

    /// <summary>`{ ...ui, ...patch }`.</summary>
    public UiState With(UiPatch? p) => p == null ? this : this with
    {
        Filters = p.Filters ?? Filters, Channel = p.Channel ?? Channel, Sides = p.Sides ?? Sides, DetailSlot = p.DetailSlot ?? DetailSlot,
        TattooZone = p.TattooZone ?? TattooZone, StyledWhere = p.StyledWhere ?? StyledWhere, StyledLast = p.StyledLast ?? StyledLast,
        Locks = p.Locks ?? Locks, ShuffleParts = p.ShuffleParts ?? ShuffleParts, LastTab = p.LastTab ?? LastTab,
    };
}

/// <summary>Partial&lt;UiState&gt;: the fields an action sets.</summary>
public sealed record UiPatch
{
    public FilterState? Filters { get; init; }
    public IReadOnlyDictionary<string, string>? Channel { get; init; }
    public IReadOnlyDictionary<string, string>? Sides { get; init; }
    public string? DetailSlot { get; init; }
    public string? TattooZone { get; init; }
    public string? StyledWhere { get; init; }
    public string? StyledLast { get; init; }
    public IReadOnlyList<string>? Locks { get; init; }
    public IReadOnlyList<string>? ShuffleParts { get; init; }
    public IReadOnlyDictionary<string, string>? LastTab { get; init; }
}

/// <summary>viewmodel.ts Presets.</summary>
public sealed record CreatorPresets(IReadOnlyList<ShapePreset> Body, IReadOnlyList<ShapePreset> Face, IReadOnlyList<ShapePreset> Features, IReadOnlyList<StyledLook> Styled)
{
    public static readonly CreatorPresets NONE = new(Array.Empty<ShapePreset>(), Array.Empty<ShapePreset>(), Array.Empty<ShapePreset>(), Array.Empty<StyledLook>());

    /// <summary>The game's presets (presets/*.ts).</summary>
    public static CreatorPresets Game() => new(LookPresets.BODY_PRESETS, LookPresets.FACE_PRESETS, LookPresets.FEATURE_PRESETS, LookPresets.STYLED_LOOKS);
}

/// <summary>viewmodel.ts VMContext. Dev: planned items and sliders show, marked "Soon". Initial: the members' looks when the creator opened, by index (for section reset).</summary>
/// <summary>Neighbours: the people a backstory can tie to (the household first, as <see cref="CreatorDraft.NeighboursOf"/>); none outside the game.</summary>
public sealed record VMContext(Catalogue Cat, bool Dev, CreatorPresets Presets, IReadOnlyList<LookV2?> Initial, IReadOnlyList<Hearth.Core.Sim.StoryPerson>? Neighbours = null);

/// <summary>What the session reports besides the draft.</summary>
public sealed record SessionFlags(bool CanUndo, bool CanRedo, string? UndoLabel, string? RedoLabel, bool Dirty, IReadOnlySet<string> Touched)
{
    public static SessionFlags Of(ISession s) => new(s.CanUndo(), s.CanRedo(), s.UndoLabel(), s.RedoLabel(), s.Dirty(), s.Touched());
}

/// <summary>
/// viewmodel.ts Action: session ops (one undo step together), a view change, a UI-state change.
/// SelectNew: after the ops, select the outfit that appeared in this occasion. Toast: a short message.
/// </summary>
public sealed record VmAction
{
    public IReadOnlyList<Op>? Ops { get; init; }
    public ViewPatch? View { get; init; }
    public UiPatch? Ui { get; init; }
    public string? SelectNew { get; init; }
    public string? Toast { get; init; }

    public static readonly VmAction NONE = new();

    /// <summary>`{}`: does nothing.</summary>
    public bool IsEmpty => Ops == null && View == null && Ui == null && SelectNew == null && Toast == null;

    public static VmAction Of(params Op[] ops) => new() { Ops = ops };
}

public sealed record TileVM(string Id, string Label, bool Selected, bool Planned, bool None, IconSpec Icon, IReadOnlyList<string> Colours, bool Disabled = false);

/// <summary>Preview: a look to show while dragging (shape keys only); null = no preview.</summary>
public sealed record SliderVM(
    string Key, string Label, double Value, double Min, double Max, double Step, double Def, bool Planned, bool Unipolar,
    Func<double, VmAction> Set, Func<double, LookV2?> Preview);

public sealed record SwatchVM(string Hex, string Label, bool Selected);
public sealed record OptionVM(string Id, string Label, bool Selected, bool Planned = false, bool Disabled = false);
public sealed record PresetVM(string Id, string Label, bool Selected, OrderedMap<double> Patch, string Frame);
public sealed record LayerRowVM(string Id, string Label, string Detail, string? Colour, bool Selected, SliderVM Amount, VmAction Select, VmAction Remove);
public sealed record ChipVM(string Id, string Label, string Value, string? Colour, VmAction Go);
public sealed record MapRegionVM(string Id, string Label, bool Selected, bool Marked, VmAction Go);
public sealed record ButtonVM(string Id, string Label, VmAction Act, bool Disabled = false);
public sealed record SwatchGroup(string Label, int From);

/// <summary>viewmodel.ts Section: one block of the drawer.</summary>
public abstract record Section(string Id)
{
    public abstract string Kind { get; }

    /// <summary>Tone: null, "muted" or "warn".</summary>
    public sealed record Note(string Id, string Text, string? Tone = null) : Section(Id) { public override string Kind => "note"; }
    public sealed record Heading(string Id, string Text, string? Scope = null) : Section(Id) { public override string Kind => "heading"; }
    public sealed record Pad(string Id, SliderVM X, SliderVM Y, Func<double, double, LookV2> Preview, Func<double, double, VmAction> Set) : Section(Id) { public override string Kind => "pad"; }
    public sealed record Sliders(string Id, IReadOnlyList<SliderVM> Rows, string? Title = null) : Section(Id) { public override string Kind => "sliders"; }
    public sealed record Tiles(string Id, string Title, string? Scope, string Slot, IReadOnlyList<TileVM> List, string Empty, Func<string, VmAction> Choose, bool Filterable, bool Wide = false) : Section(Id)
    {
        public override string Kind => "tiles";
    }
    public sealed record Segmented(string Id, string Label, IReadOnlyList<OptionVM> Options, Func<string, VmAction> Choose) : Section(Id) { public override string Kind => "segmented"; }
    public sealed record Swatches(string Id, string Label, IReadOnlyList<SwatchVM> List, string Value, bool Custom, Func<string, VmAction> Choose, IReadOnlyList<SwatchGroup>? Groups = null) : Section(Id)
    {
        public override string Kind => "swatches";
    }
    public sealed record Toggle(string Id, string Label, bool On, Func<bool, VmAction> Set) : Section(Id) { public override string Kind => "toggle"; }
    public sealed record Presets(string Id, string Title, IReadOnlyList<PresetVM> List, bool Body, Func<string, VmAction> Choose, string Empty) : Section(Id) { public override string Kind => "presets"; }
    public sealed record Layers(string Id, string Title, IReadOnlyList<LayerRowVM> Rows, string Empty) : Section(Id) { public override string Kind => "layers"; }
    /// <summary>Mode: "tattoo" or "regions".</summary>
    public sealed record Bodymap(string Id, string Mode, IReadOnlyList<MapRegionVM> Regions) : Section(Id) { public override string Kind => "bodymap"; }
    public sealed record Chips(string Id, string Title, IReadOnlyList<ChipVM> List) : Section(Id) { public override string Kind => "chips"; }
    public sealed record Buttons(string Id, IReadOnlyList<ButtonVM> List) : Section(Id) { public override string Kind => "buttons"; }
    public sealed record Library(string Id) : Section(Id) { public override string Kind => "library"; }
    /// <summary>A labelled drop-down (the Story tab's ties and memories). Detail is a quieter second line.</summary>
    public sealed record Pick(string Id, string Label, string? Detail, IReadOnlyList<OptionVM> Options, Func<string, VmAction> Choose) : Section(Id) { public override string Kind => "pick"; }
    /// <summary>A line of the player's own words, kept when it is entered or left.</summary>
    public sealed record Words(string Id, string Label, string Value, string Placeholder, int Max, Func<string, VmAction> Set) : Section(Id) { public override string Kind => "words"; }
}

public sealed record FilterOptionVM(string Id, string Label, bool On, double? Count = null, string? Hex = null);
/// <summary>Id: lean, mood, facet or family.</summary>
public sealed record FilterGroupVM(string Id, string Label, IReadOnlyList<FilterOptionVM> Options);
/// <summary>Everything: null when the slot has no occasion (the "every occasion" switch is not offered).</summary>
public sealed record FiltersVM(string Text, int Active, bool? Everything, IReadOnlyList<FilterGroupVM> Groups);

/// <summary>Filters apply to the first filterable tiles section.</summary>
public sealed record DrawerVM(
    string Zone, string Tab, string Title, string Crumb, string? Part, bool Locked, bool CanReset,
    Func<double, VmAction>? Shuffle, VmAction? Reset, VmAction? ToggleLock, FiltersVM? Filters, IReadOnlyList<Section> Sections);

public sealed record OutfitPipVM(string Id, string Label, string Name, bool Selected, bool IsDefault, int Index);
public sealed record OccasionVM(string Id, string Label, bool Selected, IReadOnlyList<OutfitPipVM> Outfits);
public sealed record StripCurrentVM(string Occasion, string Id, string Name, int Index, int Count);

public sealed record StripVM(
    IReadOnlyList<OccasionVM> Occasions, StripCurrentVM Current, bool CanAdd, bool CanDelete, bool IsDefault, string Rotate,
    Func<string, string?, VmAction> Select,
    Func<int, VmAction> Step,
    /// <summary>From "copy" or "default".</summary>
    Func<string, double, VmAction> Add,
    Func<VmAction> Remove,
    Func<string, VmAction> Rename,
    Func<VmAction> MakeDefault,
    Func<double, VmAction> Reroll,
    Func<string, VmAction> SetRotate);

public sealed record MemberVM(int Index, string First, string Family, string Initials, string Tone, bool Selected, bool IsNew);

public sealed record TopVM(
    IReadOnlyList<MemberVM> Members, string First, string Family, string Frame, string WearPref,
    bool CanUndo, bool CanRedo, string UndoTitle, string RedoTitle, bool Dirty, bool CanRemove,
    Func<int, VmAction> SelectMember, Func<bool, VmAction> AddMember, Func<int, VmAction> RemoveMember,
    Func<string, string, VmAction> SetName, Func<string, VmAction> SetFrame, Func<string, VmAction> SetWearPref);

public sealed record ZoneVM(string Id, string Label, bool Selected, string Key);
public sealed record TabVM(string Id, string Label, bool Selected);
public sealed record ShufflePartVM(string Id, string Label, bool On, bool Locked);
public sealed record ShuffleVM(IReadOnlyList<ShufflePartVM> Parts, Func<double, VmAction> Run);

public sealed record ShellVM(
    TopVM Top, IReadOnlyList<ZoneVM> Zones, IReadOnlyList<TabVM> Tabs, DrawerVM Drawer, StripVM? Strip, string Framing,
    IReadOnlyList<string> OutfitColours, ShuffleVM Shuffle, Func<string, VmAction> GoZone, Func<string, VmAction> GoTab);
