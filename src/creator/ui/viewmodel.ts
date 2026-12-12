/**
 * The creator's view model: everything the DOM shows, computed from the session's draft, the
 * shell's local UI state and the catalogue. Pure and node-safe (no DOM): every control the drawer
 * renders is a plain object here, and every click it can make is an `Action` built here, so the
 * tests can check what is shown and what each control would dispatch.
 */
import { CLOTH_COLORS, EYE_COLORS, HAIR_COLORS, LIP_COLORS, SKIN_TONES, type Frame } from "../../sim/appearance";
import { filterItems, facetCounts, type ItemQuery } from "../../sim/look/filter";
import { outfitOf, pickColour } from "../../sim/look/project";
import { LIVE_KEYS, itemLive, optionLive, channelLive, shapeLive } from "../../sim/look/support";
import {
  BODY_KEYS, FACE_KEYS, SHAPE_DEF, SHAPE_DEFS, UNIPOLAR, shapeDefault, shapesIn, type ShapeGroup, type ShapeKey,
} from "../../sim/look/shape-keys";
import {
  DETAIL_SLOTS, MAX_OUTFITS, MAX_TATTOOS, MIN_OUTFITS, OCCASIONS, OCCASION_LABELS, RANDOM_PARTS, SLOT_RULES,
  type AccessorySlot, type Catalogue, type CatalogueItem, type Channel, type ChannelId, type ColourFamily,
  type DetailSlot, type Facet, type Framing, type GarmentSlot, type Hex, type IconSpec, type Layer, type Lean,
  type LookV2, type MakeupLayer, type Mood, type Occasion, type Outfit, type Pick, type PiercingSlot, type RandomPart,
  type SavedLook, type ShapePreset, type Slot, type StyledLook, type SwatchSetId, type Tattoo, type TattooZone, type Wearing,
} from "../../sim/look/types";
import { streamFrom } from "../../sim/look/rand";
import type { LookEdit, SlotAddress } from "../../sim/look/edit";
import type { Draft, HotRegion, Member, Op, View, Zone } from "../contracts";

// ── words ───────────────────────────────────────────────────────────────────
/** Every fixed string the creator shows. One table, so the label test can check them all. */
export const TEXT = {
  title: "Make a person",
  done: "Done", cancel: "Cancel", undo: "Undo", redo: "Redo",
  undoNamed: "Undo: {0}", redoNamed: "Redo: {0}",
  shuffle: "Shuffle", shuffleTitle: "Shuffle these parts", shuffleRun: "Shuffle now", shuffleAll: "All", shuffleNone: "None",
  shuffleLocked: "Locked in its section",
  looks: "Saved looks",
  addPerson: "Add a person", newPerson: "New person", copyPerson: "Copy of {0}", removePerson: "Remove {0}",
  firstName: "First name", familyName: "Family name",
  frame: "Frame", frameFeminine: "Feminine", frameMasculine: "Masculine",
  wearPref: "Show clothes for", wearFem: "Feminine", wearMasc: "Masculine", wearAny: "Anyone",
  sectionShuffle: "Shuffle this section", sectionLock: "Keep this section when shuffling", sectionUnlock: "Let shuffle change this section",
  sectionReset: "Put this section back as it was",
  scope: "Applies to", scopePerson: "Every outfit", scopeOutfit: "This outfit only",
  everyOutfit: "in every outfit", thisOutfit: "in this outfit",
  search: "Search", filters: "Filters", clearFilters: "Clear", showEverything: "Show items for every occasion",
  leanLabel: "Cut", leanFem: "Feminine", leanMasc: "Masculine", leanAny: "Anyone",
  moodsLabel: "Mood", colourLabel: "Colour", lengthLabel: "Length", textureLabel: "Texture", otherLabel: "Other",
  noItems: "Nothing matches these filters.", nothingYet: "Nothing to choose here yet.", soon: "Soon",
  custom: "Custom colour", addColour: "Pick any colour", recent: "Recent", fromOutfit: "From this outfit", hex: "Hex",
  apply: "Use", close: "Close", save: "Save",
  replacedByFull: "Replaced by a full-body piece.", backToSeparates: "Wear separates again",
  wearEverywhere: "Wear in every outfit", takeOffEverywhere: "Take off everywhere",
  sides: "Sides", sideBoth: "Both", sideLeft: "Left", sideRight: "Right",
  outfit: "Outfit {0}", outfitAdd: "New outfit", outfitAddFresh: "Start fresh", outfitAddCopy: "Copy this one",
  outfitDuplicate: "Duplicate", outfitRename: "Rename", outfitDelete: "Delete", outfitDefault: "Make default",
  outfitIsDefault: "Default", outfitReroll: "Shuffle this outfit", outfitSave: "Save outfit",
  outfitName: "Outfit name", outfitList: "Outfits",
  rotate: "When dressing", rotateFirst: "Always the default", rotateRandom: "Mix them up",
  deleteOutfitQ: "Delete this outfit?", deleteOutfitBody: "“{0}” will be removed from {1}.",
  removePersonQ: "Remove {0}?", removePersonBody: "They leave this household when you press Done.",
  cancelQ: "Leave without saving?", cancelBody: "Your changes to this household will be lost.",
  keepEditing: "Keep editing", discard: "Discard changes", confirmDelete: "Delete", confirmRemove: "Remove",
  matchHair: "Match hair colour", oddEyes: "Different right eye", rightEye: "Right eye",
  shade: "Fine shade", amount: "Strength", size: "Size", turn: "Turn", mirror: "Mirror",
  noTattoo: "No tattoo here", tattooCount: "{0} of {1} placed", tattooFull: "All {0} places are used. Remove one first.",
  placed: "Placed", detailsPlaced: "On the skin", addDetail: "Add a detail", remove: "Remove",
  pad: "Build", padX: "Softness", padY: "Muscle", padHint: "Drag the dot. Arrow keys nudge it.",
  lean: "Lean", heavy: "Heavy", toned: "Toned", slight: "Slight",
  proportions: "Proportions", stature: "Stature", regions: "Jump to a part of the body",
  presetsNone: "No presets yet.", styledApplyTo: "Apply to", styledAll: "Every occasion", styledHere: "This outfit",
  styledApplied: "Applied to {0}", styledAppliedHere: "Applied to this {0} outfit", styledAppliedHair: "Hair and makeup applied",
  overviewPieces: "Pieces in this outfit", bothSides: "{0} (both)", overviewPick: "Choose a part of the body",
  libPeople: "People", libOutfits: "Outfits", libStyles: "Styles", libSavePerson: "Save this person",
  libSaveOutfit: "Save this outfit", libSaveStyle: "Save hair, makeup and clothes", libEmpty: "Nothing saved yet.",
  libApply: "Use", libAddMember: "Add as new person", libExport: "Copy as text", libDelete: "Delete",
  libImport: "Paste a look", libImportGo: "Add to library", libImportHint: "Paste text that starts with hearth-look:",
  libNoStore: "Saving looks needs browser storage, which is off here.", libSaved: "Saved to your looks.",
  libCopied: "Copied. Paste it anywhere to share.", libDeleteQ: "Delete “{0}”?", libDeleteBody: "It is removed from your saved looks.",
  libUnavailable: "Saved looks are not ready yet.", libName: "Name",
  libOutfitsFull: "{0} already has {1} outfits. Remove one to add this.", libOutfitAdded: "Added to {0}",
  fitting: "Fitting…", turnLeft: "Turn left", turnRight: "Turn right", front: "Face front", sculpt: "Shape by hand",
  sculptHint: "Drag a part of the body: away from the middle makes it more, toward it less; up and down moves its second control. A drag follows one direction unless you go diagonally. Alt-click a part to reset it.",
  sculptHintFace: "Drag a feature: outward makes it more, inward less; up and down moves its second control. Alt-click to reset it.",
  sculptOut: "drag out for more", sculptUp: "drag up for more", sculptReset: "{0} back to default",
  escAgain: "Press Esc again to leave", poses: "Pose", doneFailed: "The new look could not be kept. Nothing was changed; try Done again or Cancel.",
  sheetGrow: "Show more", sheetShrink: "Show less",
  framings: { full: "Whole body", upper: "Upper body", head: "Head", ear: "Ear", legs: "Legs", feet: "Feet", hands: "Hands", back: "Back" } as Record<Framing, string>,
  poseNames: { stand: "Stand", walk: "Walk", sit: "Sit", lie: "Lie down" } as Record<string, string>,
  zones: {
    body: "Body", face: "Face", hair: "Hair", skin: "Skin", makeup: "Makeup", clothes: "Outfits", extras: "Accessories", looks: "Looks",
  } as Record<Zone, string>,
  keysHelp: "Keys: 1–8 sections, R shuffle, ←/→ turn, F front, , and . outfits, Ctrl+Z undo",
} as const;

export function fmt(s: string, ...args: (string | number)[]): string {
  return s.replace(/\{(\d)\}/g, (_, i: string) => String(args[Number(i)] ?? ""));
}

export const PART_LABELS: Record<RandomPart, string> = {
  body: "Body shape", face: "Face", skin: "Skin tone", eyes: "Eye colour", hair: "Hairstyle and colour", brows: "Brows",
  facialHair: "Facial hair", makeup: "Makeup", details: "Skin details", tattoos: "Tattoos", piercings: "Piercings",
  accessories: "Accessories", outfits: "Every outfit", currentOutfit: "This outfit", eyeShape: "Eye shape",
};

export const MOOD_LABELS: Record<Mood, string> = {
  casual: "Easy", smart: "Sharp", sporty: "Active", cosy: "Snug", bold: "Loud", classic: "Timeless", boho: "Free",
  utility: "Practical", romantic: "Soft", minimal: "Spare",
};
export const FACET_LABELS: Record<Facet, string> = {
  short: "Short", medium: "Medium", long: "Long", straight: "Straight", wavy: "Wavy", curly: "Curly", coily: "Coily",
  tied: "Tied up", hatSafe: "Fits under a hat", plain: "Plain", pattern: "Patterned", warm: "Warm", cool: "Cool",
};
export const FAMILY_LABELS: Record<ColourFamily, string> = {
  red: "Red", orange: "Orange", yellow: "Yellow", green: "Green", teal: "Teal", blue: "Blue", purple: "Purple", pink: "Pink",
  brown: "Brown", neutral: "Grey", dark: "Dark", light: "Light",
};
export const FAMILY_HEX: Record<ColourFamily, Hex> = {
  red: "#c4453c", orange: "#e08a3c", yellow: "#e6c44f", green: "#5d8a4c", teal: "#3f8f87", blue: "#3f6fb0", purple: "#7a5aa8",
  pink: "#d46a95", brown: "#7a5232", neutral: "#9a9a9a", dark: "#25232a", light: "#f1ece2",
};
export const TATTOO_ZONE_LABELS: Record<TattooZone, string> = {
  upperArmL: "Left upper arm", upperArmR: "Right upper arm", forearmL: "Left forearm", forearmR: "Right forearm",
  handL: "Left hand", handR: "Right hand", chestL: "Left chest", chestR: "Right chest", ribsL: "Left side", ribsR: "Right side",
  upperBack: "Upper back", lowerBack: "Lower back", nape: "Back of neck", neckSide: "Side of neck",
  thighL: "Left thigh", thighR: "Right thigh", calfL: "Left calf", calfR: "Right calf", ankleL: "Left ankle", ankleR: "Right ankle",
};
export const GROUP_LABELS: Record<ShapeGroup, string> = {
  build: "Shape", neck: "Neck", torso: "Torso", bust: "Bust", arms: "Arms", legs: "Legs", "hands-feet": "Hands and feet",
  head: "Head", forehead: "Forehead", brow: "Brow", eyes: "Eyes", nose: "Nose", mouth: "Mouth", cheeks: "Cheeks", jaw: "Jaw and chin",
  chin: "Chin", ears: "Ears",
};

// ── tabs ────────────────────────────────────────────────────────────────────
export type TabDef = { id: string; label: string };
export const TABS: Record<Zone, readonly TabDef[]> = {
  body: [
    { id: "build", label: "Shape" }, { id: "presets", label: "Presets" }, { id: "neck", label: "Neck" }, { id: "torso", label: "Torso" },
    { id: "bust", label: "Bust" }, { id: "arms", label: "Arms" }, { id: "legs", label: "Legs" }, { id: "hands-feet", label: "Hands and feet" },
  ],
  face: [
    { id: "presets", label: "Presets" }, { id: "head", label: "Head" }, { id: "brow", label: "Brow" }, { id: "eyes", label: "Eyes" },
    { id: "nose", label: "Nose" }, { id: "mouth", label: "Mouth" }, { id: "cheeks", label: "Cheeks" }, { id: "jaw", label: "Jaw and chin" },
    { id: "ears", label: "Ears" },
  ],
  hair: [{ id: "hair", label: "Hairstyle" }, { id: "brows", label: "Brows" }, { id: "facialHair", label: "Facial hair" }],
  skin: [{ id: "tone", label: "Tone" }, { id: "details", label: "Details" }, { id: "tattoo", label: "Tattoos" }],
  makeup: [{ id: "eyes", label: "Eyes" }, { id: "cheeks", label: "Cheeks" }, { id: "lips", label: "Lips" }, { id: "paint", label: "Face art" }, { id: "nails", label: "Nails" }],
  clothes: [
    { id: "overview", label: "Overview" }, { id: "top", label: "Tops" }, { id: "bottom", label: "Bottoms" }, { id: "full", label: "Full-body" },
    { id: "shoes", label: "Shoes" }, { id: "legwear", label: "Legwear" },
  ],
  extras: [
    { id: "ears", label: "Ears" }, { id: "piercings", label: "Face piercings" }, { id: "neck", label: "Neck" }, { id: "wrists", label: "Wrists" },
    { id: "rings", label: "Rings" }, { id: "glasses", label: "Glasses" }, { id: "hat", label: "Hats" }, { id: "belt", label: "Belt" },
  ],
  looks: [{ id: "styled", label: "Styled looks" }, { id: "library", label: "My library" }],
};

/** Face tabs gather these shape groups. */
const FACE_TAB_GROUPS: Record<string, readonly ShapeGroup[]> = {
  head: ["head", "forehead"], brow: ["brow"], eyes: ["eyes"], nose: ["nose"], mouth: ["mouth"], cheeks: ["cheeks"], jaw: ["jaw", "chin"], ears: ["ears"],
};

const GROUP_FRAMING: Record<ShapeGroup, Framing> = {
  build: "full", neck: "upper", torso: "upper", bust: "upper", arms: "upper", legs: "legs", "hands-feet": "hands",
  head: "head", forehead: "head", brow: "head", eyes: "head", nose: "head", mouth: "head", cheeks: "head", jaw: "head", chin: "head", ears: "head",
};

/** Where the camera goes for a zone and tab. */
export function framingFor(zone: Zone, tab: string): Framing {
  switch (zone) {
    case "body": return tab in GROUP_FRAMING ? GROUP_FRAMING[tab as ShapeGroup] : "full";
    case "face": return "head";
    case "hair": return tab === "hair" ? "upper" : "head";
    case "skin": return tab === "details" ? "head" : tab === "tattoo" ? "full" : "upper";
    case "makeup": return tab === "nails" ? "hands" : "head";
    case "clothes": return tab === "overview" || tab === "full" ? "full" : tab === "top" ? "upper" : tab === "shoes" ? "feet" : "legs";
    case "extras": return EXTRA_TABS[tab] ? SLOT_RULES[EXTRA_TABS[tab][0][0]].framing : "head";
    case "looks": return "full";
  }
}

/** The part a section's dice re-rolls and its padlock keeps. */
export function partFor(zone: Zone, tab: string): RandomPart | null {
  switch (zone) {
    case "body": return "body";
    case "face": return tab === "eyes" ? "eyes" : "face";
    case "hair": return tab === "brows" ? "brows" : tab === "facialHair" ? "facialHair" : "hair";
    case "skin": return tab === "details" ? "details" : tab === "tattoo" ? "tattoos" : "skin";
    case "makeup": return "makeup";
    case "clothes": return "currentOutfit";
    case "extras": return tab === "piercings" ? "piercings" : tab === "ears" ? "accessories" : "accessories";
    case "looks": return null;
  }
}

/**
 * Every part a section's dice re-rolls, its padlock keeps and its reset puts back. Most tabs have
 * one; the Eyes tab has the eye shape (its sliders) and the eye colour.
 */
export function partsFor(zone: Zone, tab: string): readonly RandomPart[] {
  if (zone === "face" && tab === "eyes") return ["eyeShape", "eyes"];
  const part = partFor(zone, tab);
  return part ? [part] : [];
}

/** The padlocked parts to keep in a shuffle of `parts` (a part being re-rolled is not kept). */
function keepOp(locks: readonly RandomPart[], parts: readonly RandomPart[]): { keep?: RandomPart[] } {
  const keep = locks.filter((p) => !parts.includes(p));
  return keep.length ? { keep } : {};
}

/** Extras tabs: each row is one slot (or a left/right pair). */
const EXTRA_TABS: Record<string, readonly [Slot, Slot?][]> = {
  ears: [["earL", "earR"], ["earUpL", "earUpR"]],
  piercings: [["noseL", "noseR"], ["septum"], ["browL", "browR"], ["lip"]],
  neck: [["neck"]], wrists: [["wristL", "wristR"]], rings: [["ringL", "ringR"]], glasses: [["glasses"]], hat: [["hat"]], belt: [["belt"]],
};

// ── state the shell keeps outside the session ───────────────────────────────
export type FilterState = {
  text: string; everything: boolean; lean: Lean | null; moods: Mood[]; facets: Facet[]; family: ColourFamily | null;
};
export const EMPTY_FILTERS: FilterState = { text: "", everything: false, lean: null, moods: [], facets: [], family: null };
export type Side = "both" | "left" | "right";
export type UiState = {
  filters: FilterState;
  channel: Partial<Record<string, ChannelId>>;   // per slot: which channel the swatch row edits
  sides: Partial<Record<string, Side>>;           // per pair (keyed by the left slot)
  detailSlot: DetailSlot;
  tattooZone: TattooZone;
  styledWhere: "all" | "here";
  /** The styled look applied last (its chip shows as chosen while the look still wears it). */
  styledLast: string | null;
  locks: RandomPart[];
  shuffleParts: RandomPart[];
  lastTab: Partial<Record<Zone, string>>;
};
export function initialUi(): UiState {
  return {
    filters: { ...EMPTY_FILTERS }, channel: {}, sides: {}, detailSlot: "freckles", tattooZone: "forearmL", styledWhere: "all", styledLast: null,
    locks: [], shuffleParts: RANDOM_PARTS.filter((p) => p !== "currentOutfit"), lastTab: {},
  };
}

export type Presets = { body: readonly ShapePreset[]; face: readonly ShapePreset[]; features: readonly ShapePreset[]; styled: readonly StyledLook[] };
export const NO_PRESETS: Presets = { body: [], face: [], features: [], styled: [] };

export type VMContext = {
  cat: Catalogue;
  /** `?create=dev`: planned items and sliders show, marked "Soon". */
  dev: boolean;
  presets: Presets;
  /** The members' looks when the creator opened, by member index (for section reset). */
  initial: readonly (LookV2 | undefined)[];
};

/** What the session reports besides the draft. */
export type SessionFlags = {
  canUndo: boolean; canRedo: boolean; undoLabel: string | null; redoLabel: string | null; dirty: boolean; touched: ReadonlySet<string>;
};

/** What a control does: session ops (one undo step together), a view change, a UI-state change. */
export type Action = {
  ops?: Op[];
  view?: Partial<View>;
  ui?: Partial<UiState>;
  /** After the ops, select the outfit that appeared in this occasion. */
  selectNew?: Occasion;
  /** A short message for the toast line. */
  toast?: string;
};

// ── section types ───────────────────────────────────────────────────────────
export type TileVM = {
  id: string; label: string; selected: boolean; planned: boolean; none: boolean; icon: IconSpec; colours: Hex[]; disabled?: boolean;
};
export type SliderVM = {
  key: string; label: string; value: number; min: number; max: number; step: number; def: number;
  planned: boolean; unipolar: boolean;
  set(v: number): Action;
  /** A look to preview while dragging (shape keys only); null = no preview. */
  preview(v: number): LookV2 | null;
};
export type SwatchVM = { hex: Hex; label: string; selected: boolean };
export type OptionVM = { id: string; label: string; selected: boolean; planned?: boolean; disabled?: boolean };
export type PresetVM = { id: string; label: string; selected: boolean; patch: ShapePreset["patch"]; frame: Frame };
export type LayerRowVM = {
  id: string; label: string; detail: string; colour: Hex | null; selected: boolean; amount: SliderVM; select: Action; remove: Action;
};
export type ChipVM = { id: string; label: string; value: string; colour: Hex | null; go: Action };
export type MapRegionVM = { id: string; label: string; selected: boolean; marked: boolean; go: Action };

export type Section =
  | { kind: "note"; id: string; text: string; tone?: "muted" | "warn" }
  | { kind: "heading"; id: string; text: string; scope?: string }
  | { kind: "pad"; id: string; x: SliderVM; y: SliderVM; preview(x: number, y: number): LookV2; set(x: number, y: number): Action }
  | { kind: "sliders"; id: string; title?: string; rows: SliderVM[] }
  | { kind: "tiles"; id: string; title: string; scope?: string; slot: Slot; tiles: TileVM[]; empty: string; choose(id: string): Action; filterable: boolean; wide?: boolean }
  | { kind: "segmented"; id: string; label: string; options: OptionVM[]; choose(id: string): Action }
  | { kind: "swatches"; id: string; label: string; swatches: SwatchVM[]; value: Hex; custom: boolean; groups?: { label: string; from: number }[]; choose(hex: Hex): Action }
  | { kind: "toggle"; id: string; label: string; on: boolean; set(on: boolean): Action }
  | { kind: "presets"; id: string; title: string; presets: PresetVM[]; body: boolean; choose(id: string): Action; empty: string }
  | { kind: "layers"; id: string; title: string; rows: LayerRowVM[]; empty: string }
  | { kind: "bodymap"; id: string; mode: "tattoo" | "regions"; regions: MapRegionVM[] }
  | { kind: "chips"; id: string; title: string; chips: ChipVM[] }
  | { kind: "buttons"; id: string; buttons: { id: string; label: string; act: Action; disabled?: boolean }[] }
  | { kind: "library"; id: string };

export type DrawerVM = {
  zone: Zone; tab: string; title: string; crumb: string;
  part: RandomPart | null; locked: boolean; canReset: boolean;
  shuffle: ((seed: number) => Action) | null; reset: Action | null; toggleLock: Action | null;
  /** Filters apply to the first filterable tiles section. */
  filters: FiltersVM | null;
  sections: Section[];
};
export type FiltersVM = {
  text: string; active: number; everything: boolean | null;
  groups: { id: "lean" | "mood" | "facet" | "family"; label: string; options: { id: string; label: string; on: boolean; count?: number; hex?: Hex }[] }[];
};
export type OutfitPipVM = { id: string; label: string; name: string; selected: boolean; isDefault: boolean; index: number };
export type StripVM = {
  occasions: { id: Occasion; label: string; selected: boolean; outfits: OutfitPipVM[] }[];
  current: { occasion: Occasion; id: string; name: string; index: number; count: number };
  canAdd: boolean; canDelete: boolean; isDefault: boolean; rotate: LookV2["rotate"];
  select(occasion: Occasion, id?: string): Action;
  step(delta: 1 | -1): Action;
  add(from: "copy" | "default", seed: number): Action;
  remove(): Action;
  rename(name: string): Action;
  makeDefault(): Action;
  reroll(seed: number): Action;
  setRotate(r: LookV2["rotate"]): Action;
};
export type MemberVM = { index: number; first: string; family: string; initials: string; tone: Hex; selected: boolean; isNew: boolean };
export type TopVM = {
  members: MemberVM[]; first: string; family: string; frame: Frame; wearPref: LookV2["person"]["wearPref"];
  canUndo: boolean; canRedo: boolean; undoTitle: string; redoTitle: string; dirty: boolean; canRemove: boolean;
  selectMember(i: number): Action; addMember(copy: boolean): Action; removeMember(i: number): Action;
  setName(first: string, family: string): Action; setFrame(f: Frame): Action; setWearPref(p: LookV2["person"]["wearPref"]): Action;
};
export type ShellVM = {
  top: TopVM;
  zones: { id: Zone; label: string; selected: boolean; key: string }[];
  tabs: { id: string; label: string; selected: boolean }[];
  drawer: DrawerVM;
  strip: StripVM | null;
  framing: Framing;
  outfitColours: Hex[];
  shuffle: { parts: { id: RandomPart; label: string; on: boolean; locked: boolean }[]; run(seed: number): Action };
  goZone(z: Zone): Action;
  goTab(t: string): Action;
};

// ── helpers ─────────────────────────────────────────────────────────────────
const lower = (h: string): string => h.toLowerCase();
const clamp = (v: number, lo: number, hi: number): number => Math.min(hi, Math.max(lo, v));
const edit = (e: LookEdit): Op => ({ t: "edit", edit: e });
const ops = (...list: Op[]): Action => ({ ops: list });

/** Fallback palettes for swatch sets the catalogue has not filled yet. */
const METAL_FALLBACK: readonly Hex[] = ["#d4b26a", "#e2c98f", "#c9ccd2", "#b88a6e", "#8a8f99", "#2a2a2e"];
const SET_FALLBACK: Partial<Record<SwatchSetId, readonly Hex[]>> = {
  cloth: CLOTH_COLORS, clothBright: CLOTH_COLORS, knit: CLOTH_COLORS, denim: CLOTH_COLORS, leather: CLOTH_COLORS,
  hair: HAIR_COLORS, eyes: EYE_COLORS, skin: SKIN_TONES, lip: LIP_COLORS, blush: LIP_COLORS, nail: LIP_COLORS, metal: METAL_FALLBACK,
};

export function swatchesOf(cat: Catalogue, src: SwatchSetId | readonly Hex[]): { hex: Hex; label: string }[] {
  if (typeof src !== "string") return src.map((hex, i) => ({ hex, label: `Colour ${i + 1}` }));
  const set = cat.sets[src] ?? [];
  if (set.length) return set.map((s) => ({ hex: s.hex, label: `${FAMILY_LABELS[s.family] ?? "Colour"} ${s.key}` }));
  return (SET_FALLBACK[src] ?? CLOTH_COLORS).map((hex, i) => ({ hex, label: `Colour ${i + 1}` }));
}

function swatchRow(id: string, label: string, list: { hex: Hex; label: string }[], value: Hex, choose: (hex: Hex) => Action): Section {
  const v = lower(value || "");
  const swatches = list.map((s) => ({ hex: s.hex, label: s.label, selected: lower(s.hex) === v }));
  const custom = !!value && !swatches.some((s) => s.selected);
  return { kind: "swatches", id, label, swatches, value, custom, choose };
}

/** The local search used until the catalogue's filterItems lands (and if it ever throws). */
export function fallbackFilter(cat: Catalogue, q: ItemQuery): CatalogueItem[] {
  const norm = (s: string): string => s.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();
  const words = norm(q.text ?? "").split(/\s+/).filter(Boolean);
  const list = (cat.bySlot.get(q.slot) ?? []).filter((it) => {
    if (q.liveOnly && !it.none && !itemLive(it)) return false;
    if (it.none) return true;
    if (!q.everything && q.occasion && it.occasions !== "all" && !it.occasions.includes(q.occasion)) return false;
    if (q.lean && q.lean !== "any" && it.lean !== "any" && it.lean !== q.lean) return false;
    if (q.moods?.length && !q.moods.some((m) => it.moods.includes(m))) return false;
    if (q.facets?.length && !q.facets.some((f) => it.facets?.includes(f))) return false;
    if (words.length) {
      const hay = norm([it.label, ...(it.words ?? []), ...(it.facets ?? [])].join(" ")).split(/[\s-]+/);
      if (!words.every((w) => hay.some((h) => h.startsWith(w)))) return false;
    }
    return true;
  });
  return list.sort((a, b) => Number(!!b.none) - Number(!!a.none));
}

export function listItems(cat: Catalogue, q: ItemQuery): CatalogueItem[] {
  try {
    return filterItems(cat, q);
  } catch {
    return fallbackFilter(cat, q);
  }
}

function counts(cat: Catalogue, q: ItemQuery): Record<string, number> | null {
  try {
    return facetCounts(cat, q);
  } catch {
    return null;
  }
}

/** Is an item shown at all (planned items only in dev mode)? */
const shown = (it: CatalogueItem, dev: boolean): boolean => dev || !!it.none || itemLive(it);

/** The right-side twin of a left-side item ("pierce.nose-stud" → "pierce.nose-stud.r"). */
export function mirrorItem(cat: Catalogue, id: string, slot: Slot): CatalogueItem | undefined {
  const here = cat.byId.get(id);
  if (here?.none) return cat.none(slot);
  for (const cand of [`${id}.r`, id.replace(/\.r$/, ""), id]) {
    const it = cat.byId.get(cand);
    if (it && it.slot === slot) return it;
  }
  return undefined;
}

function itemColours(it: CatalogueItem, pick: Pick | null): Hex[] {
  return it.channels.map((ch) => (pick && pick.id === it.id ? pickColour(pick, ch.id, it) : ch.default)).filter(Boolean);
}

function initials(first: string, family: string): string {
  return ((first.trim()[0] ?? "") + (family.trim()[0] ?? "")).toUpperCase() || "?";
}

/** Keep the colours the new item shares with the old pick (same channel ids). */
function carry(prev: Pick | null | undefined, it: CatalogueItem): Pick {
  const pick: Pick = { id: it.id };
  if (prev?.c) {
    const c: Pick["c"] = {};
    for (const ch of it.channels) if (prev.c[ch.id]) c[ch.id] = prev.c[ch.id];
    if (Object.keys(c).length) pick.c = c;
  }
  return pick;
}

// ── reading a slot ──────────────────────────────────────────────────────────
type Ctx = {
  look: LookV2; wearing: Wearing; outfit: Outfit; view: View; cat: Catalogue; dev: boolean;
  scope: "person" | Wearing; ui: UiState;
};

const GARMENTS = new Set<Slot>(["top", "bottom", "full", "shoes", "socks", "tights"]);
const ACCESSORIES = new Set<Slot>(["hat", "glasses", "earL", "earR", "neck", "wristL", "wristR", "ringL", "ringR", "belt"]);
const PIERCINGS = new Set<Slot>(["earUpL", "earUpR", "noseL", "noseR", "septum", "browL", "browR", "lip"]);
const MAKEUP = new Set<Slot>(["shadow", "liner", "blush", "lips", "contour", "paint", "nails"]);
const DETAILS = new Set<Slot>(DETAIL_SLOTS);

/** What is chosen in a slot now (null = nothing / the none item). */
export function slotPick(look: LookV2, wearing: Wearing, slot: Slot, scope: "person" | "outfit" = "person"): Pick | null {
  const outfit = outfitOf(look, wearing);
  const p = look.person;
  if (GARMENTS.has(slot)) return outfit.wear[slot as GarmentSlot] ?? null;
  if (ACCESSORIES.has(slot)) return outfit.acc[slot as AccessorySlot] ?? null;
  if (PIERCINGS.has(slot)) return p.piercings[slot as PiercingSlot] ?? null;
  if (slot === "hair") return scope === "outfit" ? outfit.hair ?? p.hair : p.hair;
  if (slot === "brows") return p.brows;
  if (slot === "facialHair") return p.facialHair;
  if (MAKEUP.has(slot)) {
    const layer = slot as MakeupLayer;
    if (scope === "outfit" && outfit.makeup && layer in outfit.makeup) return outfit.makeup[layer] ?? null;
    return p.makeup[layer] ?? null;
  }
  if (DETAILS.has(slot)) return p.details[slot as DetailSlot] ?? null;
  return null;
}

/** The edit that puts `pick` (or nothing) into a slot. */
export function pickEdit(c: Ctx, slot: Slot, pick: Pick | null, prev: Pick | null): LookEdit | null {
  const at = c.wearing;
  if (GARMENTS.has(slot)) return { k: "wear", at, slot: slot as GarmentSlot, pick };
  if (ACCESSORIES.has(slot)) return { k: "acc", at, slot: slot as AccessorySlot, pick };
  if (PIERCINGS.has(slot)) return { k: "piercing", slot: slot as PiercingSlot, pick };
  if (slot === "hair") return pick ? { k: "hair", scope: c.scope, pick } : null;
  if (slot === "brows") return pick ? { k: "brows", pick } : null;
  if (slot === "facialHair") return { k: "facialHair", pick: pick ? { ...pick, follow: c.look.person.facialHair?.follow ?? true } : null };
  if (MAKEUP.has(slot)) {
    const amount = (prev as Layer | null)?.amount ?? 0.5;
    return { k: "makeup", scope: c.scope, layer: slot as MakeupLayer, value: pick ? { ...pick, amount } : null };
  }
  if (DETAILS.has(slot)) {
    const amount = (prev as Layer | null)?.amount ?? 0.6;
    return { k: "detail", slot: slot as DetailSlot, value: pick ? { ...pick, amount } : null };
  }
  return null;
}

function addressOf(c: Ctx, slot: Slot): SlotAddress {
  const owner = SLOT_RULES[slot].owner;
  if (owner === "outfit") return { slot, scope: c.wearing };
  if (owner === "person") return { slot, scope: "person" };
  return { slot, scope: c.scope };
}

// ── sliders ─────────────────────────────────────────────────────────────────
function shapeSlider(c: Ctx, key: ShapeKey): SliderVM {
  const def = SHAPE_DEF.get(key)!;
  const value = c.look.person.shape[key] ?? shapeDefault(key);
  return {
    key, label: def.label, value, min: 0, max: 1, step: 0.01, def: shapeDefault(key), planned: !shapeLive(key), unipolar: UNIPOLAR.has(key),
    set: (v) => ops(edit({ k: "shape", key, value: clamp(v, 0, 1) })),
    preview: (v) => withShape(c.look, { [key]: clamp(v, 0, 1) }),
  };
}

function withShape(look: LookV2, patch: Partial<Record<ShapeKey, number>>): LookV2 {
  return { ...look, person: { ...look.person, shape: { ...look.person.shape, ...patch } as Record<ShapeKey, number> } };
}

/** Shape keys shown for a frame: live ones (all in dev), bust keys only on the feminine frame. */
export function visibleShapes(keys: readonly ShapeKey[], frame: Frame, dev: boolean): ShapeKey[] {
  return keys.filter((key) => {
    const def = SHAPE_DEF.get(key)!;
    if (def.frames && !def.frames.includes(frame)) return false;
    return dev || shapeLive(key);
  });
}

function groupKeys(groups: readonly ShapeGroup[]): ShapeKey[] {
  const keys = SHAPE_DEFS.filter((d) => groups.includes(d.group));
  return [...keys.filter((d) => d.simple), ...keys.filter((d) => !d.simple)].map((d) => d.key);
}

function amountSlider(key: string, label: string, value: number, set: (v: number) => Action, min = 0, max = 1, def = 0.5): SliderVM {
  return { key, label, value, min, max, step: 0.01, def, planned: false, unipolar: false, set, preview: () => null };
}

// ── item controls (tiles + variants + channels + amount) ────────────────────
function tilesFor(c: Ctx, slot: Slot, title: string, filterable: boolean, ctxOverrides: { pickSlots?: Slot[] } = {}): Section {
  const pick = slotPick(c.look, c.wearing, slot, c.view.scope);
  const owner = SLOT_RULES[slot].owner;
  const q: ItemQuery = {
    slot, liveOnly: !c.dev,
    ...(owner === "outfit" ? { occasion: c.wearing.occasion, everything: c.ui.filters.everything } : {}),
    ...(filterable ? {
      text: c.ui.filters.text || undefined, lean: c.ui.filters.lean ?? undefined,
      moods: c.ui.filters.moods.length ? c.ui.filters.moods : undefined,
      facets: c.ui.filters.facets.length ? c.ui.filters.facets : undefined,
      family: c.ui.filters.family ?? undefined,
    } : {}),
  };
  const items = listItems(c.cat, q).filter((it) => shown(it, c.dev));
  const noneItem = c.cat.none(slot);
  if (noneItem && !items.includes(noneItem)) items.unshift(noneItem);
  const selId = pick?.id ?? noneItem?.id ?? null;
  const tiles: TileVM[] = items.map((it) => ({
    id: it.id, label: it.label, selected: it.id === selId, planned: !it.none && !itemLive(it), none: !!it.none, icon: it.icon,
    colours: itemColours(it, pick),
  }));
  const slots = ctxOverrides.pickSlots ?? [slot];
  const scopeWord = owner === "outfit" ? TEXT.thisOutfit : owner === "person" ? TEXT.everyOutfit : c.view.scope === "outfit" ? TEXT.thisOutfit : TEXT.everyOutfit;
  const realItems = tiles.filter((t) => !t.none).length;
  return {
    kind: "tiles", id: `tiles:${slot}`, title, scope: scopeWord, slot, tiles, filterable,
    empty: realItems === 0 && !filterable ? TEXT.nothingYet : realItems === 0 && !c.ui.filters.text && c.ui.filters.facets.length === 0 ? TEXT.nothingYet : TEXT.noItems,
    choose: (id) => {
      const it = c.cat.byId.get(id);
      if (!it) return {};
      // (In "Both", the tile may match the left ear and still be news to the right: only a slot that
      // already wears it is left alone.)
      if (id === selId && slots.length === 1) return {};
      const list: Op[] = [];
      for (const s of slots) {
        const target = s === slot ? it : mirrorItem(c.cat, id, s);
        if (!target) continue;
        const prev = slotPick(c.look, c.wearing, s, c.view.scope);
        if (prev?.id === target.id) continue;
        const next = target.none ? null : carry(prev, target);
        const e = pickEdit(c, s, next, prev);
        if (e) list.push(edit(e));
      }
      return { ops: list };
    },
  };
}

/** Variant segments, channel switcher, swatches and (for layers) the amount, for the item in a slot. */
function itemControls(c: Ctx, slot: Slot, opts: { slots?: Slot[]; amount?: boolean } = {}): Section[] {
  const pick = slotPick(c.look, c.wearing, slot, c.view.scope);
  if (!pick) return [];
  const it = c.cat.byId.get(pick.id);
  if (!it || it.none) return [];
  const slots = opts.slots ?? [slot];
  const out: Section[] = [];
  for (const axis of it.variants ?? []) {
    const options = axis.options.filter((o) => c.dev || optionLive(o));
    if (options.length < 2) continue;
    const cur = pick.v?.[axis.id] ?? axis.default;
    out.push({
      kind: "segmented", id: `variant:${slot}:${axis.id}`, label: axis.label,
      options: options.map((o) => ({ id: o.id, label: o.label, selected: o.id === cur, planned: !optionLive(o) })),
      choose: (option) => ({ ops: slots.map((s) => edit({ k: "variant", at: addressOf(c, s), axis: axis.id, option })) }),
    });
  }
  const channels = it.channels.filter((ch) => c.dev || channelLive(ch));
  if (channels.length) {
    const want = c.ui.channel[slot];
    const ch: Channel = channels.find((x) => x.id === want) ?? channels[0];
    if (channels.length > 1) {
      out.push({
        kind: "segmented", id: `channel:${slot}`, label: TEXT.colourLabel,
        options: channels.map((x) => ({ id: x.id, label: x.label, selected: x.id === ch.id })),
        choose: (id) => ({ ui: { channel: { ...c.ui.channel, [slot]: id as ChannelId } } }),
      });
    }
    out.push(swatchRow(`swatch:${slot}:${ch.id}`, channels.length > 1 ? ch.label : TEXT.colourLabel, swatchesOf(c.cat, ch.swatches), pickColour(pick, ch.id, it),
      (hex) => ({ ops: slots.map((s) => edit({ k: "colour", at: addressOf(c, s), channel: ch.id, hex })) })));
  }
  if (opts.amount && "amount" in pick) {
    const layer = pick as Layer;
    out.push({
      kind: "sliders", id: `amount:${slot}`,
      rows: [amountSlider(`amount:${slot}`, TEXT.amount, layer.amount, (v) => ops(edit({ k: "amount", at: addressOf(c, slot), amount: clamp(v, 0, 1) })))],
    });
  }
  return out;
}

// ── zones ───────────────────────────────────────────────────────────────────
function presetSection(c: Ctx, id: string, title: string, list: readonly ShapePreset[], body: boolean, reset: "body" | "face" | ShapeGroup): Section {
  const frame = c.look.person.frame;
  const presets = list.filter((p) => !p.frames || p.frames.includes(frame));
  const shape = c.look.person.shape;
  const scopeKeys: readonly ShapeKey[] = reset === "body" ? BODY_KEYS : reset === "face" ? FACE_KEYS : SHAPE_DEFS.filter((d) => d.group === reset).map((d) => d.key);
  const target = (p: ShapePreset): Partial<Record<ShapeKey, number>> => {
    const full: Partial<Record<ShapeKey, number>> = {};
    if (p.scope !== "feature") for (const k of scopeKeys) full[k] = shapeDefault(k);
    return { ...full, ...p.patch };
  };
  return {
    kind: "presets", id, title, body, empty: TEXT.presetsNone,
    presets: presets.map((p) => ({
      id: p.id, label: p.label, patch: p.patch, frame,
      selected: Object.entries(target(p)).every(([k, v]) => Math.abs((shape[k as ShapeKey] ?? 0) - (v ?? 0)) < 0.006),
    })),
    choose: (pid) => {
      const p = presets.find((x) => x.id === pid);
      if (!p) return {};
      return ops(edit({ k: "shapes", patch: p.patch, reset: p.scope === "feature" ? p.group ?? reset : reset }));
    },
  };
}

const BODY_REGIONS: { id: string; label: string; tab: string }[] = [
  { id: "neck", label: "Neck", tab: "neck" }, { id: "torso", label: "Torso", tab: "torso" }, { id: "bust", label: "Bust", tab: "bust" },
  { id: "arms", label: "Arms", tab: "arms" }, { id: "legs", label: "Legs", tab: "legs" }, { id: "hands-feet", label: "Hands and feet", tab: "hands-feet" },
];

function bodySections(c: Ctx, tab: string, presets: Presets): Section[] {
  const p = c.look.person;
  if (tab === "presets") return [presetSection(c, "presets:body", TABS.body[1].label, presets.body, true, "body")];
  if (tab === "build") {
    const x = shapeSlider(c, "weight"), y = shapeSlider(c, "muscle");
    const out: Section[] = [
      { kind: "heading", id: "h:pad", text: TEXT.pad },
      {
        kind: "pad", id: "pad", x: { ...x, label: TEXT.padX }, y: { ...y, label: TEXT.padY },
        preview: (vx, vy) => withShape(c.look, { weight: clamp(vx, 0, 1), muscle: clamp(vy, 0, 1) }),
        set: (vx, vy) => ops(edit({ k: "shapes", patch: { weight: clamp(vx, 0, 1), muscle: clamp(vy, 0, 1) } })),
      },
      { kind: "sliders", id: "sl:weight-muscle", rows: [x, y] },
      { kind: "sliders", id: "sl:stature", title: TEXT.stature, rows: [shapeSlider(c, "height")] },
      { kind: "sliders", id: "sl:proportions", title: TEXT.proportions, rows: visibleShapes(["shoulders", "chest", "waist", "hips", "legs"], p.frame, c.dev).map((k) => shapeSlider(c, k)) },
    ];
    const regions = BODY_REGIONS.filter((r) => tabVisible(c, "body", r.tab));
    if (regions.length) {
      out.push({ kind: "heading", id: "h:regions", text: TEXT.regions });
      out.push({ kind: "bodymap", id: "map:body", mode: "regions", regions: regions.map((r) => ({ id: r.id, label: r.label, selected: false, marked: false, go: { view: { tab: r.tab } } })) });
    }
    return out;
  }
  const keys = visibleShapes(groupKeys([tab as ShapeGroup]), p.frame, c.dev);
  return [{ kind: "sliders", id: `sl:${tab}`, rows: keys.map((k) => shapeSlider(c, k)) }];
}

function faceSections(c: Ctx, tab: string, presets: Presets): Section[] {
  const p = c.look.person;
  if (tab === "presets") return [presetSection(c, "presets:face", TABS.face[0].label, presets.face, false, "face")];
  const groups = FACE_TAB_GROUPS[tab] ?? [];
  const out: Section[] = [];
  const feat = presets.features.filter((f) => f.group && groups.includes(f.group));
  if (feat.length) out.push(presetSection(c, `presets:${tab}`, GROUP_LABELS[groups[0]], feat, false, groups[0]));
  const keys = visibleShapes(groupKeys(groups), p.frame, c.dev);
  out.push({ kind: "sliders", id: `sl:${tab}`, rows: keys.map((k) => shapeSlider(c, k)) });
  if (tab === "eyes") {
    out.push(swatchRow("swatch:iris", "Iris", swatchesOf(c.cat, "eyes"), p.eyes.iris, (hex) => ops(edit({ k: "eyes", iris: hex }))));
    if (c.dev || LIVE_KEYS.has("eyeR")) {
      out.push({ kind: "toggle", id: "toggle:odd", label: TEXT.oddEyes, on: !!p.eyes.irisR, set: (on) => ops(edit({ k: "eyes", irisR: on ? p.eyes.iris : null })) });
      if (p.eyes.irisR) out.push(swatchRow("swatch:irisR", TEXT.rightEye, swatchesOf(c.cat, "eyes"), p.eyes.irisR, (hex) => ops(edit({ k: "eyes", irisR: hex }))));
    }
  }
  return out;
}

function scopeSection(c: Ctx): Section {
  return {
    kind: "segmented", id: "scope", label: TEXT.scope,
    options: [{ id: "person", label: TEXT.scopePerson, selected: c.view.scope === "person" }, { id: "outfit", label: TEXT.scopeOutfit, selected: c.view.scope === "outfit" }],
    choose: (id) => ({ view: { scope: id as View["scope"] } }),
  };
}

function hairSections(c: Ctx, tab: string): Section[] {
  const p = c.look.person;
  if (tab === "brows") {
    const out: Section[] = [tilesFor(c, "brows", SLOT_RULES.brows.label, false)];
    out.push({ kind: "toggle", id: "toggle:brow-follow", label: TEXT.matchHair, on: p.brows.follow, set: (on) => ops(edit({ k: "brows", follow: on })) });
    if (!p.brows.follow) out.push(...itemControls(c, "brows"));
    return out;
  }
  if (tab === "facialHair") {
    const out: Section[] = [tilesFor(c, "facialHair", SLOT_RULES.facialHair.label, false)];
    if (p.facialHair) {
      const fh = p.facialHair;
      out.push({ kind: "toggle", id: "toggle:beard-follow", label: TEXT.matchHair, on: fh.follow, set: (on) => ops(edit({ k: "facialHair", pick: { ...fh, follow: on } })) });
      if (!fh.follow) out.push(...itemControls(c, "facialHair"));
    }
    return out;
  }
  const out: Section[] = [scopeSection(c), tilesFor(c, "hair", SLOT_RULES.hair.label, true)];
  if (c.view.scope === "outfit" && c.outfit.hair) {
    out.push({ kind: "buttons", id: "btn:hair-clear", buttons: [{ id: "clear", label: `${TEXT.scopePerson}: ${c.cat.byId.get(p.hair.id)?.label ?? p.hair.id}`, act: ops(edit({ k: "hair", scope: c.wearing, pick: null })) }] });
  }
  out.push(swatchRow("swatch:hair", TEXT.colourLabel, swatchesOf(c.cat, "hair"), p.hairColor.base, (hex) => ops(edit({ k: "hairColor", base: hex }))));
  return out;
}

/** Light-to-dark skin rows, grouped by undertone. */
function skinGroups(list: { hex: Hex; label: string }[]): { list: { hex: Hex; label: string }[]; groups: { label: string; from: number }[] } {
  const tone = (hex: Hex): number => {
    const n = parseInt(hex.slice(1), 16);
    const r = n >> 16, g = (n >> 8) & 255, b = n & 255;
    return (r - b) / Math.max(1, r + g + b) - (g - b) / Math.max(1, r + g + b) * 0.5;
  };
  const lum = (hex: Hex): number => {
    const n = parseInt(hex.slice(1), 16);
    return 0.3 * (n >> 16) + 0.59 * ((n >> 8) & 255) + 0.11 * (n & 255);
  };
  const named = [
    { label: "Rosy", test: (t: number) => t > 0.19 },
    { label: "Golden", test: (t: number) => t > 0.13 && t <= 0.19 },
    { label: "Olive and neutral", test: (t: number) => t <= 0.13 },
  ];
  const buckets = named.map((g) => ({ label: g.label, items: list.filter((s) => g.test(tone(s.hex))).sort((a, b) => lum(b.hex) - lum(a.hex)) }));
  const used = buckets.filter((b) => b.items.length);
  if (used.length < 2) return { list: [...list].sort((a, b) => lum(b.hex) - lum(a.hex)), groups: [] };
  const groups: { label: string; from: number }[] = [];
  const out: { hex: Hex; label: string }[] = [];
  for (const b of used) {
    groups.push({ label: b.label, from: out.length });
    out.push(...b.items);
  }
  return { list: out, groups };
}

function skinSections(c: Ctx, tab: string): Section[] {
  const p = c.look.person;
  if (tab === "tone") {
    const { list, groups } = skinGroups(swatchesOf(c.cat, "skin"));
    const row = swatchRow("swatch:skin", TABS.skin[0].label, list, p.skin.tone, (hex) => ops(edit({ k: "skin", tone: hex })));
    if (row.kind === "swatches" && groups.length) row.groups = groups;
    const out: Section[] = [row];
    if (c.dev || LIVE_KEYS.has("skinShade")) {
      out.push({ kind: "sliders", id: "sl:shade", rows: [{ ...amountSlider("skinShade", TEXT.shade, p.skin.shade, (v) => ops(edit({ k: "skin", shade: clamp(v, 0, 1) }))), planned: !LIVE_KEYS.has("skinShade") }] });
    }
    return out;
  }
  if (tab === "details") {
    const rows: LayerRowVM[] = DETAIL_SLOTS.filter((s) => p.details[s]).map((s) => {
      const layer = p.details[s]!;
      const it = c.cat.byId.get(layer.id);
      return {
        id: s, label: SLOT_RULES[s].label, detail: it?.label ?? layer.id,
        colour: it?.channels[0] ? pickColour(layer, it.channels[0].id, it) : null, selected: c.ui.detailSlot === s,
        amount: amountSlider(`detail:${s}`, TEXT.amount, layer.amount, (v) => ops(edit({ k: "amount", at: { slot: s, scope: "person" }, amount: clamp(v, 0, 1) }))),
        select: { ui: { detailSlot: s } },
        remove: ops(edit({ k: "detail", slot: s, value: null })),
      };
    });
    const slots = DETAIL_SLOTS.filter((s) => c.dev || (c.cat.bySlot.get(s) ?? []).some((it) => !it.none && itemLive(it)) || p.details[s]);
    const out: Section[] = [{ kind: "layers", id: "layers:details", title: TEXT.detailsPlaced, rows, empty: TEXT.nothingYet }];
    if (slots.length) {
      const cur = slots.includes(c.ui.detailSlot) ? c.ui.detailSlot : slots[0];
      out.push({ kind: "heading", id: "h:add-detail", text: TEXT.addDetail, scope: TEXT.everyOutfit });
      out.push({
        kind: "segmented", id: "detail-slot", label: "",
        options: slots.map((s) => ({ id: s, label: SLOT_RULES[s].label, selected: s === cur })),
        choose: (id) => ({ ui: { detailSlot: id as DetailSlot } }),
      });
      out.push(tilesFor(c, cur, SLOT_RULES[cur].label, false));
      out.push(...itemControls(c, cur));
    } else {
      out.push({ kind: "note", id: "note:details", text: TEXT.nothingYet, tone: "muted" });
    }
    return out;
  }
  // tattoos
  const zone = c.ui.tattooZone;
  const placed = Object.keys(p.tattoos) as TattooZone[];
  const full = placed.length >= MAX_TATTOOS && !p.tattoos[zone];
  const cur = p.tattoos[zone] ?? null;
  const out: Section[] = [
    { kind: "bodymap", id: "map:tattoo", mode: "tattoo", regions: (Object.keys(TATTOO_ZONE_LABELS) as TattooZone[]).map((z) => ({ id: z, label: TATTOO_ZONE_LABELS[z], selected: z === zone, marked: !!p.tattoos[z], go: { ui: { tattooZone: z } } })) },
    { kind: "note", id: "note:tattoo-count", text: full ? fmt(TEXT.tattooFull, MAX_TATTOOS) : fmt(TEXT.tattooCount, placed.length, MAX_TATTOOS), tone: full ? "warn" : "muted" },
  ];
  const designs = listItems(c.cat, { slot: "tattoo", liveOnly: !c.dev }).filter((it) => !it.none && shown(it, c.dev));
  const tiles: TileVM[] = [
    { id: "none", label: TEXT.noTattoo, selected: !cur, planned: false, none: true, icon: { kind: "glyph", glyph: "none" }, colours: [] },
    ...designs.map((it) => ({ id: it.id, label: it.label, selected: cur?.id === it.id, planned: !itemLive(it), none: false, icon: it.icon, colours: itemColours(it, cur), disabled: full })),
  ];
  out.push({
    kind: "tiles", id: "tiles:tattoo", title: TATTOO_ZONE_LABELS[zone], scope: TEXT.everyOutfit, slot: "tattoo", tiles, filterable: false,
    empty: TEXT.nothingYet,
    choose: (id) => {
      if (id === "none") return cur ? ops(edit({ k: "tattoo", zone, value: null })) : {};
      if (full || cur?.id === id) return {};
      const it = c.cat.byId.get(id);
      if (!it) return {};
      const value: Tattoo = { ...carry(cur, it), amount: cur?.amount ?? 0.85, scale: cur?.scale ?? 1, turn: cur?.turn ?? 0 };
      if (cur?.mirror) value.mirror = true;
      return ops(edit({ k: "tattoo", zone, value }));
    },
  });
  if (cur) {
    const it = c.cat.byId.get(cur.id);
    const set = (patch: Partial<Tattoo>): Action => ops(edit({ k: "tattoo", zone, value: { ...cur, ...patch } }));
    const ink = it?.channels.find((ch) => ch.id === "ink") ?? it?.channels[0];
    if (it && ink) out.push(swatchRow(`swatch:tattoo:${zone}`, ink.label, swatchesOf(c.cat, ink.swatches), pickColour(cur, ink.id, it), (hex) => set({ c: { ...cur.c, [ink.id]: hex } })));
    out.push({
      kind: "sliders", id: `sl:tattoo:${zone}`, rows: [
        amountSlider(`tattoo:${zone}:amount`, TEXT.amount, cur.amount, (v) => set({ amount: clamp(v, 0, 1) }), 0, 1, 0.85),
        amountSlider(`tattoo:${zone}:scale`, TEXT.size, cur.scale, (v) => set({ scale: clamp(v, 0.5, 1.5) }), 0.5, 1.5, 1),
        amountSlider(`tattoo:${zone}:turn`, TEXT.turn, cur.turn, (v) => set({ turn: clamp(v, -1, 1) }), -1, 1, 0),
      ],
    });
    out.push({ kind: "toggle", id: `toggle:tattoo-mirror:${zone}`, label: TEXT.mirror, on: !!cur.mirror, set: (on) => set({ mirror: on }) });
  }
  const rows: LayerRowVM[] = placed.map((z) => {
    const t = p.tattoos[z]!;
    const it = c.cat.byId.get(t.id);
    return {
      id: z, label: TATTOO_ZONE_LABELS[z], detail: it?.label ?? t.id, colour: it?.channels[0] ? pickColour(t, it.channels[0].id, it) : null,
      selected: z === zone, select: { ui: { tattooZone: z } }, remove: ops(edit({ k: "tattoo", zone: z, value: null })),
      amount: amountSlider(`tattoo-row:${z}`, TEXT.amount, t.amount, (v) => ops(edit({ k: "tattoo", zone: z, value: { ...t, amount: clamp(v, 0, 1) } }))),
    };
  });
  out.push({ kind: "layers", id: "layers:tattoos", title: TEXT.placed, rows, empty: TEXT.nothingYet });
  return out;
}

const MAKEUP_TABS: Record<string, readonly MakeupLayer[]> = { eyes: ["shadow", "liner"], cheeks: ["blush", "contour"], lips: ["lips"], paint: ["paint"], nails: ["nails"] };

function makeupSections(c: Ctx, tab: string): Section[] {
  const out: Section[] = [scopeSection(c)];
  for (const layer of MAKEUP_TABS[tab] ?? []) {
    const items = (c.cat.bySlot.get(layer) ?? []).filter((it) => !it.none && shown(it, c.dev));
    if (!items.length && !slotPick(c.look, c.wearing, layer, c.view.scope)) {
      if (!c.dev) continue;
      out.push({ kind: "heading", id: `h:${layer}`, text: SLOT_RULES[layer].label });
      out.push({ kind: "note", id: `note:${layer}`, text: TEXT.nothingYet, tone: "muted" });
      continue;
    }
    out.push(tilesFor(c, layer, SLOT_RULES[layer].label, false));
    out.push(...itemControls(c, layer, { amount: true }));
  }
  return out;
}

/** What a left/right pair is called when both sides are worn. */
const PAIR_LABELS: Partial<Record<Slot, string>> = { earL: "Earrings", earUpL: "Upper ear", wristL: "Wrists", ringL: "Rings" };

function clothesSections(c: Ctx, tab: string): Section[] {
  const o = c.outfit;
  if (tab === "overview") {
    const chips: ChipVM[] = [];
    const worn = (slot: Slot) => {
      const pick = slotPick(c.look, c.wearing, slot);
      const it = pick ? c.cat.byId.get(pick.id) : undefined;
      return pick && it && !it.none ? { pick, it } : null;
    };
    const add = (slot: Slot, go: string, zone: Zone = "clothes", label: string = SLOT_RULES[slot].label): void => {
      const w = worn(slot);
      if (!w) return;
      const ch = w.it.channels[0];
      chips.push({ id: slot, label, value: w.it.label, colour: ch ? pickColour(w.pick, ch.id, w.it) : null, go: { view: { zone, tab: go } } });
    };
    add("full", "full"); add("top", "top"); add("bottom", "bottom"); add("shoes", "shoes"); add("socks", "legwear"); add("tights", "legwear");
    for (const [tabId, rows] of Object.entries(EXTRA_TABS)) {
      for (const [slot, pair] of rows) {
        if (SLOT_RULES[slot].owner !== "outfit") continue;
        if (pair && worn(slot) && worn(pair)) add(slot, tabId, "extras", fmt(TEXT.bothSides, PAIR_LABELS[slot] ?? SLOT_RULES[slot].label));
        else {
          add(slot, tabId, "extras");
          if (pair) add(pair, tabId, "extras");
        }
      }
    }
    const raw: { id: string; label: string; go: Action }[] = [
      { id: "head", label: "Head: hair and hats", go: { view: { zone: "hair", tab: "hair" } } },
      { id: "ears", label: "Ears", go: { view: { zone: "extras", tab: "ears" } } },
      { id: "torso", label: "Top", go: { view: { tab: o.wear.full ? "full" : "top" } } },
      { id: "wrists", label: "Wrists", go: { view: { zone: "extras", tab: "wrists" } } },
      { id: "legs", label: "Bottom", go: { view: { tab: o.wear.full ? "full" : "bottom" } } },
      { id: "feet", label: "Shoes", go: { view: { tab: "shoes" } } },
    ];
    const regions: MapRegionVM[] = raw.map((r) => ({ ...r, selected: false, marked: false }));
    return [
      { kind: "chips", id: "chips:outfit", title: TEXT.overviewPieces, chips },
      {
        kind: "segmented", id: "rotate", label: TEXT.rotate,
        options: [{ id: "first", label: TEXT.rotateFirst, selected: c.look.rotate === "first" }, { id: "random", label: TEXT.rotateRandom, selected: c.look.rotate === "random" }],
        choose: (id) => (id === c.look.rotate ? {} : ops(edit({ k: "replace", look: { ...c.look, rotate: id as LookV2["rotate"] } }))),
      },
      { kind: "heading", id: "h:map", text: TEXT.overviewPick },
      { kind: "bodymap", id: "map:outfit", mode: "regions", regions },
    ];
  }
  if (tab === "legwear") {
    return [tilesFor(c, "socks", SLOT_RULES.socks.label, false), ...itemControls(c, "socks"), tilesFor(c, "tights", SLOT_RULES.tights.label, false), ...itemControls(c, "tights")];
  }
  const slot = tab as GarmentSlot;
  const out: Section[] = [];
  if ((slot === "top" || slot === "bottom") && o.wear.full) {
    out.push({ kind: "note", id: "note:full", text: TEXT.replacedByFull, tone: "warn" });
  }
  out.push(tilesFor(c, slot, SLOT_RULES[slot].label, true));
  out.push(...itemControls(c, slot));
  return out;
}

function extrasSections(c: Ctx, tab: string): Section[] {
  const out: Section[] = [];
  for (const [left, right] of EXTRA_TABS[tab] ?? []) {
    const rule = SLOT_RULES[left];
    let slot: Slot = left;
    let slots: Slot[] = [left];
    let title = rule.label;
    if (right) {
      const side = c.ui.sides[left] ?? "both";
      slot = side === "right" ? right : left;
      slots = side === "both" ? [left, right] : [slot];
      title = side === "both" ? rule.label.replace(/^Left /, "").replace(/, left$/, "").replace(/^(.)/, (m) => m.toUpperCase()) : SLOT_RULES[slot].label;
      const hasItems = (c.cat.bySlot.get(left) ?? []).some((it) => !it.none && shown(it, c.dev));
      if (hasItems) {
        out.push({
          kind: "segmented", id: `sides:${left}`, label: TEXT.sides,
          options: (["both", "left", "right"] as const).map((s) => ({ id: s, label: s === "both" ? TEXT.sideBoth : s === "left" ? TEXT.sideLeft : TEXT.sideRight, selected: s === side })),
          choose: (id) => ({ ui: { sides: { ...c.ui.sides, [left]: id as Side } } }),
        });
      }
    }
    const tiles = tilesFor(c, slot, title, false, { pickSlots: slots });
    if (tiles.kind === "tiles" && !tiles.tiles.some((t) => !t.none)) {
      if (!c.dev) continue;
      out.push({ kind: "heading", id: `h:${left}`, text: title });
      out.push({ kind: "note", id: `note:${left}`, text: TEXT.nothingYet, tone: "muted" });
      continue;
    }
    out.push(tiles);
    out.push(...itemControls(c, slot, { slots }));
    if (rule.owner === "outfit") {
      const pick = slotPick(c.look, c.wearing, slot);
      out.push({
        kind: "buttons", id: `everywhere:${slot}`, buttons: [
          { id: "wear", label: TEXT.wearEverywhere, disabled: !pick, act: pick ? { ops: slots.map((s) => edit({ k: "acc", at: c.wearing, slot: s as AccessorySlot, pick: slotPick(c.look, c.wearing, s), everywhere: true })) } : {} },
          { id: "off", label: TEXT.takeOffEverywhere, act: { ops: slots.map((s) => edit({ k: "acc", at: c.wearing, slot: s as AccessorySlot, pick: null, everywhere: true })) } },
        ],
      });
    }
  }
  return out;
}

function looksSections(c: Ctx, tab: string, presets: Presets): Section[] {
  if (tab === "library") return [{ kind: "library", id: "library" }];
  const frame = c.look.person.frame;
  const list = presets.styled.filter((s) => !s.frames || s.frames.includes(frame));
  const where = c.ui.styledWhere;
  return [
    {
      kind: "segmented", id: "styled-where", label: TEXT.styledApplyTo,
      options: [{ id: "all", label: TEXT.styledAll, selected: where === "all" }, { id: "here", label: TEXT.styledHere, selected: where === "here" }],
      choose: (id) => ({ ui: { styledWhere: id as "all" | "here" } }),
    },
    {
      kind: "presets", id: "presets:styled", title: TABS.looks[0].label, body: false, empty: TEXT.presetsNone,
      presets: list.map((s) => ({ id: s.id, label: s.label, selected: s.id === c.ui.styledLast, patch: {}, frame })),
      choose: (id) => {
        const styled = list.find((s) => s.id === id);
        if (!styled) return {};
        return { ...styledAction(styled, c.look, c.wearing, where), ui: { styledLast: styled.id } };
      },
    },
  ];
}

/** Put a styled look on (everywhere it has an outfit for, or on the outfit on show), and say where it went. */
function styledAction(styled: StyledLook, look: LookV2, at: Wearing, where: "all" | "here"): Action {
  const out: Action = ops(edit({ k: "styled", styled, where: where === "all" ? "all" : at }));
  if (where !== "all") return { ...out, toast: fmt(TEXT.styledAppliedHere, OCCASION_LABELS[at.occasion]) };
  const covered = OCCASIONS.filter((o) => styled.outfits[o]);
  if (!covered.length) return { ...out, toast: TEXT.styledAppliedHair };
  // (A look made for Dressy and Going out changes nothing on Everyday but the hair: show
  // where it went.)
  const go = covered.includes(at.occasion) ? at.occasion : covered[0];
  const first = look.outfits[go][0];
  return {
    ...out,
    view: go !== at.occasion && first ? { occasion: go, outfit: first.id } : undefined,
    toast: fmt(TEXT.styledApplied, covered.map((o) => OCCASION_LABELS[o]).join(", ")),
  };
}

/** Is a tab shown for this person (live content, frame)? */
/** Does a slot have anything to choose (besides "none") for this player? */
function slotHasItems(cat: Catalogue | undefined, slot: Slot, dev: boolean): boolean {
  if (!cat) return true;
  return (cat.bySlot.get(slot) ?? []).some((it) => !it.none && shown(it, dev));
}

/**
 * Is a tab shown for this person (live content, frame)? A tab whose every slot is still empty
 * (nothing live to choose) is hidden outside `?create=dev`.
 */
export function tabVisible(c: { look: LookV2; dev: boolean; cat?: Catalogue }, zone: Zone, tab: string): boolean {
  if (!c.dev) {
    const slots: readonly Slot[] | undefined =
      zone === "extras" ? EXTRA_TABS[tab]?.flatMap(([l, r]) => (r ? [l, r] : [l]))
      : zone === "makeup" ? MAKEUP_TABS[tab]
      : zone === "skin" && tab === "tattoo" ? ["tattoo" as Slot]
      : zone === "clothes" && tab === "legwear" ? ["socks", "tights"]
      : undefined;
    if (slots && !slots.some((s) => slotHasItems(c.cat, s, c.dev))) return false;
  }
  if (zone === "body") {
    if (tab === "build" || tab === "presets") return true;
    return visibleShapes(groupKeys([tab as ShapeGroup]), c.look.person.frame, c.dev).length > 0;
  }
  if (zone === "face" && tab !== "presets" && tab !== "eyes") {
    return visibleShapes(groupKeys(FACE_TAB_GROUPS[tab] ?? []), c.look.person.frame, c.dev).length > 0;
  }
  return true;
}

// ── library and resets ──────────────────────────────────────────────────────
/**
 * A saved style, ready for "Apply to": on "here" a style saved from another occasion puts its
 * outfit on the outfit on show (the look model would otherwise find no outfit for this occasion).
 */
function savedStyled(e: Extract<SavedLook, { kind: "styled" }>, at: Wearing, where: "all" | "here"): StyledLook {
  const styled = structuredClone(e.styled);
  if (where === "here" && !styled.outfits[at.occasion] && !styled.outfits.everyday) {
    const only = OCCASIONS.map((o) => styled.outfits[o]).find((o) => o);
    if (only) styled.outfits = { [at.occasion]: only };
  }
  return styled;
}

/** The op a saved look applies to the current member (`where`: the Looks tab's "Apply to"). */
export function applySavedOp(e: SavedLook, look: LookV2, at: Wearing, asNewMember = false, where: "all" | "here" = "all"): Op | null {
  if (e.kind === "person") return asNewMember ? { t: "member", op: "add", look: structuredClone(e.look) } : edit({ k: "replace", look: structuredClone(e.look) });
  if (e.kind === "outfit") {
    const replace = e.occasion === at.occasion ? at.outfit : undefined;
    const outfit = structuredClone(e.outfit);
    return edit(replace ? { k: "outfitPut", occasion: e.occasion, outfit, replace } : { k: "outfitPut", occasion: e.occasion, outfit });
  }
  void look;
  return edit({ k: "styled", styled: savedStyled(e, at, where), where: where === "all" ? "all" : at });
}

/**
 * What "Use" on a saved look does: the op, plus where the view goes and what the toast says. A
 * saved outfit for another occasion is added there and shown; when that occasion already has
 * the most outfits it is refused, and the toast says so.
 */
export function applySavedAction(e: SavedLook, look: LookV2, at: Wearing, opts: { asNewMember?: boolean; where?: "all" | "here" } = {}): Action {
  const where = opts.where ?? "all";
  if (e.kind === "styled") return styledAction(savedStyled(e, at, where), look, at, where);
  if (e.kind === "outfit" && e.occasion !== at.occasion) {
    if (look.outfits[e.occasion].length >= MAX_OUTFITS) return { toast: fmt(TEXT.libOutfitsFull, OCCASION_LABELS[e.occasion], MAX_OUTFITS) };
    const op = applySavedOp(e, look, at);
    return op ? { ops: [op], selectNew: e.occasion, toast: fmt(TEXT.libOutfitAdded, OCCASION_LABELS[e.occasion]) } : {};
  }
  const op = applySavedOp(e, look, at, opts.asNewMember ?? false, where);
  return op ? { ops: [op] } : {};
}

/** The current look with one part put back to how it was when the creator opened. */
export function resetPart(cur: LookV2, init: LookV2, part: RandomPart, at: Wearing): LookV2 {
  const next: LookV2 = structuredClone(cur);
  const p = next.person, q = init.person;
  const copy = <T>(v: T): T => structuredClone(v);
  switch (part) {
    case "body": for (const k of BODY_KEYS) p.shape[k] = q.shape[k]; break;
    case "face": for (const k of FACE_KEYS) p.shape[k] = q.shape[k]; break;
    case "eyeShape": for (const k of shapesIn("eyes")) p.shape[k] = q.shape[k]; break;
    case "skin": p.skin = copy(q.skin); break;
    case "eyes": p.eyes = copy(q.eyes); break;
    case "hair": p.hair = copy(q.hair); p.hairColor = copy(q.hairColor); break;
    case "brows": p.brows = copy(q.brows); break;
    case "facialHair": p.facialHair = copy(q.facialHair); break;
    case "makeup": p.makeup = copy(q.makeup); break;
    case "details": p.details = copy(q.details); break;
    case "tattoos": p.tattoos = copy(q.tattoos); break;
    case "piercings": p.piercings = copy(q.piercings); break;
    case "outfits": next.outfits = copy(init.outfits); break;
    case "accessories": case "currentOutfit": {
      const list = next.outfits[at.occasion];
      const i = list.findIndex((o) => o.id === at.outfit);
      const was = init.outfits[at.occasion]?.find((o) => o.id === at.outfit);
      if (i >= 0 && was) list[i] = part === "accessories" ? { ...list[i], acc: copy(was.acc) } : copy(was);
      break;
    }
  }
  return next;
}

function sameJson(a: unknown, b: unknown): boolean {
  return JSON.stringify(a) === JSON.stringify(b);
}

// ── the whole shell ─────────────────────────────────────────────────────────
export function buildVM(draft: Draft, flags: SessionFlags, ui: UiState, ctx: VMContext): ShellVM {
  const view = draft.view;
  const at = Math.min(view.member, draft.members.length - 1);
  const member: Member = draft.members[at];
  const look = member.look;
  const wearing: Wearing = { occasion: view.occasion, outfit: view.outfit };
  const outfit = outfitOf(look, wearing);
  const c: Ctx = {
    look, wearing: { occasion: wearing.occasion, outfit: outfit.id }, outfit, view, cat: ctx.cat, dev: ctx.dev, ui,
    scope: view.scope === "outfit" ? { occasion: wearing.occasion, outfit: outfit.id } : "person",
  };
  const zone = view.zone;
  const visibleTabs = TABS[zone].filter((t) => tabVisible(c, zone, t.id));
  const tab = visibleTabs.some((t) => t.id === view.tab) ? view.tab : visibleTabs[0].id;

  let sections: Section[];
  switch (zone) {
    case "body": sections = bodySections(c, tab, ctx.presets); break;
    case "face": sections = faceSections(c, tab, ctx.presets); break;
    case "hair": sections = hairSections(c, tab); break;
    case "skin": sections = skinSections(c, tab); break;
    case "makeup": sections = makeupSections(c, tab); break;
    case "clothes": sections = clothesSections(c, tab); break;
    case "extras": sections = extrasSections(c, tab); break;
    case "looks": sections = looksSections(c, tab, ctx.presets); break;
  }

  const part = partFor(zone, tab);
  const parts = partsFor(zone, tab);
  const locked = parts.length > 0 && parts.every((p) => ui.locks.includes(p));
  const init = ctx.initial[at];
  const resetLook = parts.length && init ? parts.reduce((l, p) => resetPart(l, init, p, c.wearing), look) : null;
  const canReset = !!resetLook && !sameJson(resetLook, look);
  const firstTiles = sections.find((s) => s.kind === "tiles" && s.filterable);
  const filters = firstTiles && firstTiles.kind === "tiles" ? filtersVM(c, firstTiles.slot) : null;
  const tabLabel = visibleTabs.find((t) => t.id === tab)?.label ?? "";

  const drawer: DrawerVM = {
    zone, tab, title: tabLabel, crumb: TEXT.zones[zone], part, locked, canReset, filters, sections,
    shuffle: parts.length ? (seed) => ({ ops: [{ t: "randomize", parts, seed, ...keepOp(ui.locks, parts) }] }) : null,
    reset: canReset && resetLook ? ops(edit({ k: "replace", look: resetLook })) : null,
    toggleLock: parts.length
      ? { ui: { locks: locked ? ui.locks.filter((p) => !parts.includes(p)) : [...ui.locks, ...parts.filter((p) => !ui.locks.includes(p))] } }
      : null,
  };

  const stripShown = zone === "clothes" || (zone === "extras" && tab !== "piercings") || ((zone === "hair" || zone === "makeup") && view.scope === "outfit");
  const top = topVM(draft, flags, at, look);

  const outfitColours: Hex[] = [];
  for (const pick of [...Object.values(outfit.wear), ...Object.values(outfit.acc)]) {
    const it = pick && ctx.cat.byId.get(pick.id);
    if (!it || !pick) continue;
    for (const ch of it.channels) {
      const hex = pickColour(pick, ch.id, it);
      if (hex && !outfitColours.includes(lower(hex))) outfitColours.push(lower(hex));
    }
  }

  return {
    top,
    zones: (Object.keys(TEXT.zones) as Zone[]).map((z, i) => ({ id: z, label: TEXT.zones[z], selected: z === zone, key: String(i + 1) })),
    tabs: visibleTabs.map((t) => ({ id: t.id, label: t.label, selected: t.id === tab })),
    drawer,
    strip: stripShown ? stripVM(c) : null,
    framing: framingFor(zone, tab),
    outfitColours,
    shuffle: {
      parts: RANDOM_PARTS.map((p) => ({ id: p, label: PART_LABELS[p], on: ui.shuffleParts.includes(p) && !ui.locks.includes(p), locked: ui.locks.includes(p) })),
      run: (seed) => {
        const parts = ui.shuffleParts.filter((p) => !ui.locks.includes(p));
        return parts.length ? { ops: [{ t: "randomize", parts, seed, ...keepOp(ui.locks, parts) }] } : {};
      },
    },
    goZone: (z) => {
      const tabs = TABS[z].filter((t) => tabVisible(c, z, t.id));
      const want = ui.lastTab[z];
      const t = tabs.find((x) => x.id === want)?.id ?? tabs[0].id;
      return { view: { zone: z, tab: t, framing: framingFor(z, t) }, ui: { lastTab: { ...ui.lastTab, [zone]: tab } } };
    },
    goTab: (t) => ({ view: { tab: t, framing: framingFor(zone, t) } }),
  };
}

function filtersVM(c: Ctx, slot: Slot): FiltersVM {
  const f = c.ui.filters;
  const owner = SLOT_RULES[slot].owner;
  const base: ItemQuery = { slot, liveOnly: !c.dev, ...(owner === "outfit" ? { occasion: c.wearing.occasion, everything: f.everything } : {}) };
  const cnt = counts(c.cat, base);
  const items = (c.cat.bySlot.get(slot) ?? []).filter((it) => !it.none && shown(it, c.dev));
  const facets = new Set<Facet>(items.flatMap((it) => it.facets ?? []));
  const moods = new Set<Mood>(items.flatMap((it) => it.moods));
  const groups: FiltersVM["groups"] = [];
  if (slot === "hair") {
    const add = (label: string, list: Facet[]): void => {
      const opts = list.filter((x) => facets.has(x));
      if (opts.length) groups.push({ id: "facet", label, options: opts.map((x) => ({ id: x, label: FACET_LABELS[x], on: f.facets.includes(x), count: cnt?.[x] })) });
    };
    add(TEXT.lengthLabel, ["short", "medium", "long"]);
    add(TEXT.textureLabel, ["straight", "wavy", "curly", "coily"]);
    add(TEXT.otherLabel, ["tied", "hatSafe"]);
  } else {
    const opts = (["plain", "pattern", "warm", "cool"] as Facet[]).filter((x) => facets.has(x));
    if (opts.length) groups.push({ id: "facet", label: TEXT.otherLabel, options: opts.map((x) => ({ id: x, label: FACET_LABELS[x], on: f.facets.includes(x), count: cnt?.[x] })) });
  }
  groups.push({
    id: "lean", label: TEXT.leanLabel,
    options: (["fem", "masc"] as Lean[]).map((l) => ({ id: l, label: l === "fem" ? TEXT.leanFem : TEXT.leanMasc, on: f.lean === l })),
  });
  if (moods.size > 1) groups.push({ id: "mood", label: TEXT.moodsLabel, options: [...moods].map((m) => ({ id: m, label: MOOD_LABELS[m], on: f.moods.includes(m), count: cnt?.[m] })) });
  if (slot !== "hair") {
    groups.push({ id: "family", label: TEXT.colourLabel, options: (Object.keys(FAMILY_LABELS) as ColourFamily[]).map((x) => ({ id: x, label: FAMILY_LABELS[x], on: f.family === x, hex: FAMILY_HEX[x] })) });
  }
  const active = (f.lean ? 1 : 0) + f.moods.length + f.facets.length + (f.family ? 1 : 0) + (f.everything ? 1 : 0);
  return { text: f.text, active, everything: owner === "outfit" ? f.everything : null, groups };
}

/** Toggle a filter option in a FilterState (pure; used by the filter popover). */
export function toggleFilter(f: FilterState, group: FiltersVM["groups"][number]["id"], id: string): FilterState {
  switch (group) {
    case "lean": return { ...f, lean: f.lean === id ? null : (id as Lean) };
    case "family": return { ...f, family: f.family === id ? null : (id as ColourFamily) };
    case "mood": return { ...f, moods: f.moods.includes(id as Mood) ? f.moods.filter((m) => m !== id) : [...f.moods, id as Mood] };
    case "facet": return { ...f, facets: f.facets.includes(id as Facet) ? f.facets.filter((m) => m !== id) : [...f.facets, id as Facet] };
  }
}

function stripVM(c: Ctx): StripVM {
  const look = c.look;
  const occ = c.wearing.occasion;
  const list = look.outfits[occ];
  const index = Math.max(0, list.findIndex((o) => o.id === c.outfit.id));
  const nameOf = (o: Outfit, i: number): string => o.name?.trim() || fmt(TEXT.outfit, i + 1);
  const select = (occasion: Occasion, id?: string): Action => {
    const target = look.outfits[occasion].find((o) => o.id === id) ?? look.outfits[occasion][0];
    return { view: { occasion, outfit: target.id } };
  };
  return {
    occasions: OCCASIONS.map((o) => ({
      id: o, label: OCCASION_LABELS[o], selected: o === occ,
      outfits: look.outfits[o].map((x, i) => ({ id: x.id, label: String(i + 1), name: nameOf(x, i), selected: o === occ && x.id === c.outfit.id, isDefault: i === 0, index: i })),
    })),
    current: { occasion: occ, id: c.outfit.id, name: nameOf(c.outfit, index), index, count: list.length },
    canAdd: list.length < MAX_OUTFITS, canDelete: list.length > MIN_OUTFITS, isDefault: index === 0, rotate: look.rotate,
    select,
    step: (delta) => {
      // walk through every outfit of every occasion in strip order
      const all = OCCASIONS.flatMap((o) => look.outfits[o].map((x) => ({ o, id: x.id })));
      const i = all.findIndex((x) => x.o === occ && x.id === c.outfit.id);
      const n = all[(i + delta + all.length) % all.length];
      return { view: { occasion: n.o, outfit: n.id } };
    },
    add: (from, seed) => (list.length >= MAX_OUTFITS ? {} : {
      ops: [edit({ k: "outfitAdd", occasion: occ, from, source: from === "copy" ? c.outfit.id : undefined, next: streamFrom(seed).next })],
      selectNew: occ,
    }),
    remove: () => {
      if (list.length <= MIN_OUTFITS) return {};
      const neighbour = list[index + 1] ?? list[index - 1];
      return { ops: [edit({ k: "outfitRemove", occasion: occ, id: c.outfit.id })], view: { outfit: neighbour.id } };
    },
    rename: (name) => (name.trim() === (c.outfit.name ?? "").trim() ? {} : ops(edit({ k: "outfitRename", occasion: occ, id: c.outfit.id, name: name.trim() }))),
    makeDefault: () => (index === 0 ? {} : ops(edit({ k: "outfitMove", occasion: occ, id: c.outfit.id, to: 0 }))),
    reroll: (seed) => ({ ops: [{ t: "randomize", parts: ["currentOutfit"], seed, ...keepOp(c.ui.locks, ["currentOutfit"]) }] }),
    setRotate: (r) => (r === look.rotate ? {} : ops(edit({ k: "replace", look: { ...look, rotate: r } }))),
  };
}

function topVM(draft: Draft, flags: SessionFlags, at: number, look: LookV2): TopVM {
  const m = draft.members[at];
  return {
    members: draft.members.map((x, i) => ({
      index: i, first: x.first, family: x.family, initials: initials(x.first, x.family), tone: x.look.person.skin.tone, selected: i === at, isNew: x.agentId === null,
    })),
    first: m.first, family: m.family, frame: look.person.frame, wearPref: look.person.wearPref,
    canUndo: flags.canUndo, canRedo: flags.canRedo, dirty: flags.dirty, canRemove: draft.members.length > 1,
    undoTitle: flags.undoLabel ? fmt(TEXT.undoNamed, stepLabel(flags.undoLabel)) : TEXT.undo,
    redoTitle: flags.redoLabel ? fmt(TEXT.redoNamed, stepLabel(flags.redoLabel)) : TEXT.redo,
    selectMember: (i) => {
      const x = draft.members[i];
      if (!x || i === at) return {};
      return { view: { member: i, occasion: x.wearing.occasion, outfit: x.wearing.outfit } };
    },
    addMember: (copy) => ({ ops: [{ t: "member", op: copy ? "duplicate" : "add", index: copy ? at : undefined }] }),
    removeMember: (i) => (draft.members.length > 1 ? { ops: [{ t: "member", op: "remove", index: i }] } : {}),
    setName: (first, family) => {
      const f = first.trim() || m.first, g = family.trim() || m.family;
      return f === m.first && g === m.family ? {} : { ops: [{ t: "name", first: f, family: g }] };
    },
    setFrame: (frame) => (frame === look.person.frame ? {} : ops(edit({ k: "frame", frame, touched: flags.touched }))),
    setWearPref: (pref) => (pref === look.person.wearPref ? {} : ops(edit({ k: "wearPref", pref }))),
  };
}

/** Words for an undo step label ("shape" → "body shape"). Session labels are op kinds or free text. */
const STEP_WORDS: Record<string, string> = {
  shape: "shape", shapes: "shape", frame: "frame", wearPref: "clothes shown", skin: "skin", eyes: "eyes", hair: "hair",
  hairColor: "hair colour", brows: "brows", facialHair: "facial hair", makeup: "makeup", detail: "skin detail", tattoo: "tattoo",
  piercing: "piercing", wear: "clothes", acc: "accessory", colour: "colour", variant: "style", amount: "strength",
  outfitAdd: "new outfit", outfitRemove: "delete outfit", outfitMove: "outfit order", outfitRename: "outfit name", outfitPut: "outfit",
  styled: "styled look", replace: "look", randomize: "shuffle", name: "name",
};
export function stepLabel(label: string): string {
  return STEP_WORDS[label] ?? label;
}

/** Which drawers a hotspot on the figure offers. */
export const HOTSPOT_CHIPS: Record<HotRegion, { label: string; zone: Zone; tab: string }[]> = {
  head: [{ label: "Hair", zone: "hair", tab: "hair" }, { label: "Hat", zone: "extras", tab: "hat" }, { label: "Face", zone: "face", tab: "head" }],
  ear: [{ label: "Earrings", zone: "extras", tab: "ears" }, { label: "Ear piercing", zone: "extras", tab: "ears" }],
  face: [{ label: "Face", zone: "face", tab: "head" }, { label: "Makeup", zone: "makeup", tab: "eyes" }, { label: "Glasses", zone: "extras", tab: "glasses" }],
  torso: [{ label: "Top", zone: "clothes", tab: "top" }, { label: "Necklace", zone: "extras", tab: "neck" }],
  wrist: [{ label: "Wrist", zone: "extras", tab: "wrists" }, { label: "Rings", zone: "extras", tab: "rings" }],
  hand: [{ label: "Rings", zone: "extras", tab: "rings" }, { label: "Nails", zone: "makeup", tab: "nails" }],
  legs: [{ label: "Bottom", zone: "clothes", tab: "bottom" }, { label: "Legwear", zone: "clothes", tab: "legwear" }],
  feet: [{ label: "Shoes", zone: "clothes", tab: "shoes" }],
};

/** Every string the UI can show from its fixed tables (for the label test). */
export function allLabels(): string[] {
  const out: string[] = [];
  const walk = (v: unknown): void => {
    if (typeof v === "string") out.push(v);
    else if (v && typeof v === "object") for (const x of Object.values(v)) walk(x);
  };
  walk(TEXT); walk(PART_LABELS); walk(MOOD_LABELS); walk(FACET_LABELS); walk(FAMILY_LABELS); walk(TATTOO_ZONE_LABELS); walk(GROUP_LABELS);
  walk(STEP_WORDS); walk(OCCASION_LABELS);
  for (const z of Object.values(TABS)) for (const t of z) out.push(t.label);
  for (const list of Object.values(HOTSPOT_CHIPS)) for (const x of list) out.push(x.label);
  for (const r of BODY_REGIONS) out.push(r.label);
  for (const rule of Object.values(SLOT_RULES)) out.push(rule.label);
  return out;
}
