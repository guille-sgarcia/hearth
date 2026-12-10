/**
 * Appearance v2: what a person looks like (`PersonLook`), what they own to wear per occasion
 * (`outfits`), and the catalogue items both are made of. This is the saved truth; the figure only
 * ever sees the flat `RenderLook` projected from it (project.ts).
 */
import type { Frame } from "../appearance";
import type { ShapeGroup, ShapeKey } from "./shape-keys";
import type { RenderKey, RenderLook } from "./render";

export type Hex = string;                      // "#rrggbb", checked by isColor
export type ItemId = string;                   // "<prefix>.<kebab>"; permanent once shipped (renames.ts maps old ids)

export function isColor(value: unknown): value is Hex {
  return typeof value === "string" && /^#[0-9a-fA-F]{6}$/.test(value);
}

// ── occasions ───────────────────────────────────────────────────────────────
export const OCCASIONS = ["everyday", "formal", "active", "sleep", "party", "swim"] as const;
export type Occasion = (typeof OCCASIONS)[number];
export const OCCASION_LABELS: Record<Occasion, string> = {
  everyday: "Everyday", formal: "Dressy", active: "Active", sleep: "Sleepwear", party: "Going out", swim: "Swim",
};
export const MIN_OUTFITS = 1;
export const MAX_OUTFITS = 5;
// Reserved for later (weather, careers): "warm" | "cold" | "work". normalize fills a new occasion from defaults.

// ── slots ───────────────────────────────────────────────────────────────────
export const GARMENT_SLOTS = ["top", "bottom", "full", "shoes", "socks", "tights"] as const;
export const ACCESSORY_SLOTS = ["hat", "glasses", "earL", "earR", "neck", "wristL", "wristR", "ringL", "ringR", "belt"] as const;
export const PIERCING_SLOTS = ["earUpL", "earUpR", "noseL", "noseR", "septum", "browL", "browR", "lip"] as const;
export const HEAD_SLOTS = ["hair", "brows", "facialHair"] as const;
export const MAKEUP_LAYERS = ["shadow", "liner", "blush", "lips", "contour", "paint", "nails"] as const;
export const DETAIL_SLOTS = ["freckles", "moles", "beautyMark", "birthmark", "lines", "underEye", "scar"] as const;
export const TATTOO_ZONES = [
  "upperArmL", "upperArmR", "forearmL", "forearmR", "handL", "handR", "chestL", "chestR", "ribsL", "ribsR",
  "upperBack", "lowerBack", "nape", "neckSide", "thighL", "thighR", "calfL", "calfR", "ankleL", "ankleR",
] as const;
export const MAX_TATTOOS = 8;                  // shader projector budget

export type GarmentSlot = (typeof GARMENT_SLOTS)[number];
export type AccessorySlot = (typeof ACCESSORY_SLOTS)[number];
export type PiercingSlot = (typeof PIERCING_SLOTS)[number];
export type HeadSlot = (typeof HEAD_SLOTS)[number];
export type MakeupLayer = (typeof MAKEUP_LAYERS)[number];
export type DetailSlot = (typeof DETAIL_SLOTS)[number];
export type TattooZone = (typeof TATTOO_ZONES)[number];
export type Slot = GarmentSlot | AccessorySlot | PiercingSlot | HeadSlot | MakeupLayer | DetailSlot | "tattoo";
export const SLOTS: readonly Slot[] = [
  ...GARMENT_SLOTS, ...ACCESSORY_SLOTS, ...PIERCING_SLOTS, ...HEAD_SLOTS, ...MAKEUP_LAYERS, ...DETAIL_SLOTS, "tattoo",
];

export type ChannelId = "primary" | "accent" | "under" | "metal" | "lens" | "ink";

/** A chosen catalogue item. Colours are stored as hex, so saves never depend on palette order. */
export type Pick = {
  id: ItemId;
  /** Colour per channel. A missing channel uses the item's channel default. */
  c?: Partial<Record<ChannelId, Hex>>;
  /** Variant choice per axis id ({ print: "stripes", sleeve: "long" }). A missing axis uses the axis default. */
  v?: Record<string, string>;
};
export type Layer = Pick & { amount: number };                              // 0..1
export type Tattoo = Layer & { scale: number /* 0.5..1.5 */; turn: number /* -1..1 → ±90° */; mirror?: boolean };

// ── person ──────────────────────────────────────────────────────────────────
export type PersonLook = {
  frame: Frame;
  /** Which clothing pool is shown first and drawn first by random. Never a lock. */
  wearPref: "feminine" | "masculine" | "any";
  shape: Record<ShapeKey, number>;                     // 0..1; every key present
  skin: { tone: Hex; shade: number };                  // shade 0..1, 0.5 = tone as is
  eyes: { iris: Hex; irisR?: Hex };                    // irisR = odd eyes (should-have)
  hair: Pick;                                          // style only; colour is hairColor
  hairColor: { base: Hex; tips?: Hex };                // shared across styles and outfit overrides
  brows: Pick & { follow: boolean };                   // follow = colour derived from hairColor
  facialHair: (Pick & { follow: boolean }) | null;
  makeup: Partial<Record<MakeupLayer, Layer>>;
  details: Partial<Record<DetailSlot, Layer>>;
  tattoos: Partial<Record<TattooZone, Tattoo>>;        // ≤ MAX_TATTOOS entries
  piercings: Partial<Record<PiercingSlot, Pick>>;      // in every outfit
};

// ── outfits ─────────────────────────────────────────────────────────────────
export type Outfit = {
  id: string;                                          // unique within the person: "everyday-1", "o7"
  name?: string;
  /** Invariant: full set ⇒ no top and no bottom. Required: (top & bottom) | full, and shoes. */
  wear: Partial<Record<GarmentSlot, Pick>>;
  acc: Partial<Record<AccessorySlot, Pick>>;
  /** Overrides; undefined = use the person's. */
  hair?: Pick;
  makeup?: Partial<Record<MakeupLayer, Layer | null>>; // null = "no <layer> in this outfit"
};

export type LookV2 = {
  v: 2;
  person: PersonLook;
  outfits: Record<Occasion, Outfit[]>;                 // each MIN..MAX_OUTFITS
  rotate: "random" | "first";                          // how the sim chooses within an occasion
};

/** What the person has on now: sim state, saved on the agent, never in the library. */
export type Wearing = { occasion: Occasion; outfit: string /* Outfit.id */ };

// ── catalogue ───────────────────────────────────────────────────────────────
export type Status = "live" | "planned";
export type Lean = "fem" | "masc" | "any";
export type Mood = "casual" | "smart" | "sporty" | "cosy" | "bold" | "classic" | "boho" | "utility" | "romantic" | "minimal";
export const MOODS: readonly Mood[] = ["casual", "smart", "sporty", "cosy", "bold", "classic", "boho", "utility", "romantic", "minimal"];
export type Facet =
  | "short" | "medium" | "long" | "straight" | "wavy" | "curly" | "coily" | "tied" | "hatSafe"   // hair
  | "plain" | "pattern" | "warm" | "cool";
export type ColourFamily = "red" | "orange" | "yellow" | "green" | "teal" | "blue" | "purple" | "pink" | "brown" | "neutral" | "dark" | "light";

export type SwatchSetId =
  | "cloth" | "clothBright" | "denim" | "leather" | "knit" | "metal" | "hair" | "eyes" | "skin"
  | "lip" | "shadow" | "liner" | "blush" | "nail" | "ink" | "lens" | "paint";
export const SWATCH_SETS: readonly SwatchSetId[] = [
  "cloth", "clothBright", "denim", "leather", "knit", "metal", "hair", "eyes", "skin",
  "lip", "shadow", "liner", "blush", "nail", "ink", "lens", "paint",
];
export type Swatch = { key: string; hex: Hex; family: ColourFamily };

export type Channel = {
  id: ChannelId;
  key: RenderKey;                      // the flat colour key it fills (must be in COLOUR_KEYS)
  label: string;                       // "Main", "Trim", "Metal"
  swatches: SwatchSetId | readonly Hex[];
  default: Hex;
};
export type VariantOption = { id: string; label: string; status?: Status; wear: Partial<RenderLook> };
export type VariantAxis = { id: string; label: string; default: string; options: readonly VariantOption[] };

export type IconSpec =
  | { kind: "garment"; shape: "tee" | "tank" | "knit" | "crop" | "open" | "shirt" | "hood" | "dress" | "trousers"
      | "jeans" | "leggings" | "shorts" | "skirt" | "mini" | "shoe" | "boot" | "heel" | "flat" | "bare" | "sock" | "tights";
      sleeve?: number; length?: number }
  | { kind: "hair"; style: string }
  | { kind: "glyph"; glyph: string }   // jewellery, makeup, details, tattoo designs, all drawn by us
  | { kind: "thumb"; file: string };   // later: pre-rendered from our own figure

export type CatalogueItem = {
  id: ItemId;
  slot: Slot;
  label: string;                       // our own plain words: "Plain tee", "Side stud", "Wing liner"
  status: Status;
  occasions: readonly Occasion[] | "all";
  moods: readonly Mood[];
  facets?: readonly Facet[];
  lean: Lean;                          // random weight and filter only
  formality: 0 | 1 | 2 | 3;            // 0 lounge/sleep … 3 formal
  wear: Partial<RenderLook>;           // base recipe; never writes ShapeKeys (tested)
  channels: readonly Channel[];
  variants?: readonly VariantAxis[];
  clears?: readonly Slot[];            // "full" clears top+bottom; a top/bottom clears "full"
  hatHair?: "keep" | "compact";        // hats: keep hair or map through HAT_HAIR
  weight?: number;                     // random weight, default 1; 0 = never random
  words?: readonly string[];           // extra search words
  v1?: true;                           // exactly one item per v1 enum value (migration index)
  none?: true;                         // the "none" tile of an optional slot (sorted first)
  icon: IconSpec;
};

export type Catalogue = {
  items: readonly CatalogueItem[];
  byId: ReadonlyMap<ItemId, CatalogueItem>;
  bySlot: ReadonlyMap<Slot, readonly CatalogueItem[]>;
  sets: Readonly<Record<SwatchSetId, readonly Swatch[]>>;
  none(slot: Slot): CatalogueItem | undefined;
};

// ── slot rules ──────────────────────────────────────────────────────────────
export type Framing = "full" | "upper" | "head" | "ear" | "legs" | "feet" | "hands" | "back";
export type SlotRule = {
  owner: "person" | "outfit" | "both";   // both = person value with optional outfit override
  required: boolean;
  label: string;
  framing: Framing;
  pair?: Slot;                           // earL↔earR, wristL↔wristR… gives the "both sides" toggle
};

/**
 * One rule per slot. "required" is per slot; the outfit rule "(top and bottom) or full" is a
 * combination, so top, bottom and full are each marked not required and validate.ts checks it.
 */
export const SLOT_RULES: Readonly<Record<Slot, SlotRule>> = {
  // garments (per outfit)
  top: { owner: "outfit", required: false, label: "Top", framing: "upper" },
  bottom: { owner: "outfit", required: false, label: "Bottom", framing: "legs" },
  full: { owner: "outfit", required: false, label: "Full-body piece", framing: "full" },
  shoes: { owner: "outfit", required: true, label: "Shoes", framing: "feet" },
  socks: { owner: "outfit", required: false, label: "Socks", framing: "feet" },
  tights: { owner: "outfit", required: false, label: "Tights", framing: "legs" },
  // accessories (per outfit)
  hat: { owner: "outfit", required: false, label: "Hat", framing: "head" },
  glasses: { owner: "outfit", required: false, label: "Glasses", framing: "head" },
  earL: { owner: "outfit", required: false, label: "Left earring", framing: "ear", pair: "earR" },
  earR: { owner: "outfit", required: false, label: "Right earring", framing: "ear", pair: "earL" },
  neck: { owner: "outfit", required: false, label: "Necklace", framing: "upper" },
  wristL: { owner: "outfit", required: false, label: "Left wrist", framing: "hands", pair: "wristR" },
  wristR: { owner: "outfit", required: false, label: "Right wrist", framing: "hands", pair: "wristL" },
  ringL: { owner: "outfit", required: false, label: "Left hand ring", framing: "hands", pair: "ringR" },
  ringR: { owner: "outfit", required: false, label: "Right hand ring", framing: "hands", pair: "ringL" },
  belt: { owner: "outfit", required: false, label: "Belt", framing: "upper" },
  // piercings (person, in every outfit)
  earUpL: { owner: "person", required: false, label: "Upper ear, left", framing: "ear", pair: "earUpR" },
  earUpR: { owner: "person", required: false, label: "Upper ear, right", framing: "ear", pair: "earUpL" },
  noseL: { owner: "person", required: false, label: "Nose, left", framing: "head", pair: "noseR" },
  noseR: { owner: "person", required: false, label: "Nose, right", framing: "head", pair: "noseL" },
  septum: { owner: "person", required: false, label: "Septum", framing: "head" },
  browL: { owner: "person", required: false, label: "Brow, left", framing: "head", pair: "browR" },
  browR: { owner: "person", required: false, label: "Brow, right", framing: "head", pair: "browL" },
  lip: { owner: "person", required: false, label: "Lip", framing: "head" },
  // head
  hair: { owner: "both", required: true, label: "Hair", framing: "head" },
  brows: { owner: "person", required: true, label: "Brows", framing: "head" },
  facialHair: { owner: "person", required: false, label: "Facial hair", framing: "head" },
  // makeup (person, with optional outfit override)
  shadow: { owner: "both", required: false, label: "Eye colour wash", framing: "head" },
  liner: { owner: "both", required: false, label: "Eyeliner", framing: "head" },
  blush: { owner: "both", required: false, label: "Blush", framing: "head" },
  lips: { owner: "both", required: false, label: "Lip colour", framing: "head" },
  contour: { owner: "both", required: false, label: "Contour", framing: "head" },
  paint: { owner: "both", required: false, label: "Face art", framing: "head" },
  nails: { owner: "both", required: false, label: "Nails", framing: "hands" },
  // skin details (person)
  freckles: { owner: "person", required: false, label: "Freckles", framing: "head" },
  moles: { owner: "person", required: false, label: "Moles", framing: "head" },
  beautyMark: { owner: "person", required: false, label: "Beauty mark", framing: "head" },
  birthmark: { owner: "person", required: false, label: "Birthmark", framing: "full" },
  lines: { owner: "person", required: false, label: "Lines", framing: "head" },
  underEye: { owner: "person", required: false, label: "Under-eye shadow", framing: "head" },
  scar: { owner: "person", required: false, label: "Scar", framing: "full" },
  tattoo: { owner: "person", required: false, label: "Tattoo", framing: "full" },
};

// ── presets and styled looks ────────────────────────────────────────────────
export type ShapePatch = Partial<Record<ShapeKey, number>>;
export type ShapePreset = {
  id: string; label: string;
  scope: "body" | "face" | "feature";
  group?: ShapeGroup;                          // for feature presets
  frames?: readonly Frame[];
  patch: ShapePatch;                           // body/face presets reset their scope to defaults first
};
/** Replaces hair, makeup and the listed occasions' outfits; never shape, skin, eyes, piercings or tattoos. */
export type StyledLook = {
  id: string; label: string; frames?: readonly Frame[]; moods: readonly Mood[];
  hair?: Pick; hairColor?: PersonLook["hairColor"]; facialHair?: PersonLook["facialHair"];
  makeup?: PersonLook["makeup"];
  outfits: Partial<Record<Occasion, Omit<Outfit, "id">>>;
};

// ── randomizer parts (defined here so contracts need no service import; random.ts re-exports) ──
export const RANDOM_PARTS = ["body", "face", "skin", "eyes", "hair", "brows", "facialHair", "makeup", "details",
  "tattoos", "piercings", "accessories", "outfits", "currentOutfit"] as const;
/**
 * A part the randomizer re-rolls and a padlock keeps. `eyeShape` (the eye-shape keys only) is a
 * drawer part (the Eyes tab), not in the whole-person menu, where the face covers it.
 */
export type RandomPart = (typeof RANDOM_PARTS)[number] | "eyeShape";

// ── library ─────────────────────────────────────────────────────────────────
export type SavedLook =
  | { kind: "person"; id: string; name: string; savedAt: string; look: LookV2; displayName?: string }
  | { kind: "outfit"; id: string; name: string; savedAt: string; occasion: Occasion; outfit: Omit<Outfit, "id"> }
  | { kind: "styled"; id: string; name: string; savedAt: string; styled: StyledLook };
export const LIBRARY_KEY = "hearth.looks.v1";
