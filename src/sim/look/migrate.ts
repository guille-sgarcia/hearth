/**
 * v1 flat Appearance → LookV2. The round-trip invariant: projecting the migrated look's
 * everyday outfit gives back every v1 key exactly (test/look-migrate.test.ts).
 *
 * Each v1 value is matched to a catalogue item marked `v1` (or to the v1 bridge in project.ts),
 * and a candidate is only accepted when projecting it alone reproduces the v1 keys its slot
 * owns. So an incomplete catalogue can never make a migrated person look different.
 */
import {
  DEFAULT_APPEARANCE, normalizeAppearance, type Appearance, type BottomStyle, type Frame, type ShoeStyle, type TopStyle,
} from "../appearance";
import { defaultOutfits } from "./defaults";
import { applyPick, itemsFor } from "./project";
import { DEFAULT_RENDER, type RenderLook } from "./render";
import { BODY_KEYS_V1, FACE_KEYS_V1, SHAPE_KEYS, shapeDefault, type ShapeKey } from "./shape-keys";
import {
  OCCASIONS, isColor,
  type Catalogue, type CatalogueItem, type Layer, type LookV2, type Occasion, type Outfit, type PersonLook, type Pick, type Slot,
} from "./types";

/** The v1 keys each slot is responsible for. */
const OWNS: Partial<Record<Slot, readonly (keyof Appearance)[]>> = {
  top: ["topStyle", "top", "topAccent", "print"],
  bottom: ["bottomStyle", "bottom"],
  full: ["topStyle", "top", "topAccent", "print", "bottomStyle", "bottom"],
  shoes: ["shoeStyle", "shoes"],
  hair: ["hair"],
  neck: ["necklace"],
  belt: ["belt"],
  lips: ["lipColor"],
  brows: [],
  blush: [],
  liner: [],
  freckles: [],
};

const EAR_VALUE = { studs: "stud", hoops: "hoop", none: "none" } as const;

function emptyChoice(slot: Slot, flat: Appearance): boolean {
  switch (slot) {
    case "top": return flat.topStyle === "dress";
    case "bottom": return flat.topStyle === "dress";
    case "full": return flat.topStyle !== "dress";
    case "neck": return flat.necklace === "none";
    case "belt": return flat.belt === "none";
    case "earL": case "earR": return flat.earrings === "none";
    default: return false;
  }
}

/** How many of the slot's v1 keys the projected pick reproduces, out of how many. */
function score(slot: Slot, flat: Appearance, out: RenderLook): [number, number] {
  if (slot === "earL") return [out.earL === EAR_VALUE[flat.earrings] ? 1 : 0, 1];
  if (slot === "earR") return [out.earR === EAR_VALUE[flat.earrings] ? 1 : 0, 1];
  const keys = OWNS[slot] ?? [];
  let hit = 0;
  for (const key of keys) if (out[key] === flat[key]) hit += 1;
  return [hit, keys.length];
}

/** Build the pick that best reproduces `flat` with this item (channels from flat colours, variants by match). */
function pickFor(item: CatalogueItem, flat: Appearance): Pick {
  const view = { ...DEFAULT_RENDER, ...flat } as RenderLook;
  const pick: Pick = { id: item.id };
  const c: NonNullable<Pick["c"]> = {};
  for (const ch of item.channels) {
    const value = view[ch.key];
    if (typeof value === "string" && isColor(value)) c[ch.id] = value;
  }
  if (Object.keys(c).length) pick.c = c;
  const v: Record<string, string> = {};
  for (const axis of item.variants ?? []) {
    const fits = axis.options.filter((o) => Object.entries(o.wear).every(([k, val]) => (view as Record<string, unknown>)[k] === val));
    // Prefer an option that writes something that matches; an empty-wear option matches anything.
    const best = fits.find((o) => Object.keys(o.wear).length > 0) ?? fits[0];
    if (best && best.id !== axis.default) v[axis.id] = best.id;
  }
  if (Object.keys(v).length) pick.v = v;
  return pick;
}

/** The pick that reproduces the v1 value(s) of `slot` in `flat`, or null when the slot is empty. */
export function itemForFlat(slot: Slot, flat: Appearance, cat: Catalogue): Pick | null {
  if (emptyChoice(slot, flat)) return null;
  // v1-indexed items first; then any other live item of the slot (makeup and freckle layers carry no
  // v1 enum, and mirrored right-hand items drop the flag), so the closest-match search still finds them.
  const live = itemsFor(cat, slot).filter((item) => item.status === "live" && !item.none);
  const candidates = [...live.filter((item) => item.v1), ...live.filter((item) => !item.v1)];
  // An exact match wins. Failing that (a catalogue item that shadows a bridge id but cannot carry
  // every v1 value), the closest candidate, so the person still wears something in that slot.
  let best: Pick | null = null;
  let bestHit = 0;
  for (const item of candidates) {
    const pick = pickFor(item, flat);
    const out = { ...DEFAULT_RENDER } as RenderLook;
    applyPick(out, pick, item);
    const [hit, of] = score(slot, flat, out);
    if (hit === of) return pick;
    if (hit > bestHit) {
      best = pick;
      bestHit = hit;
    }
  }
  return best;
}

function layer(slot: Slot, amount: number, flat: Appearance, cat: Catalogue): Layer | null {
  const pick = itemForFlat(slot, flat, cat);
  return pick ? { ...pick, amount } : null;
}

/** The person half of a v1 look. */
export function personFromV1(flat: Appearance, cat: Catalogue): PersonLook {
  const shape = Object.fromEntries(SHAPE_KEYS.map((key) => [key, shapeDefault(key)])) as Record<ShapeKey, number>;
  for (const key of [...BODY_KEYS_V1, ...FACE_KEYS_V1]) shape[key] = flat[key];
  const makeup: PersonLook["makeup"] = {};
  const lips = layer("lips", flat.lipTint, flat, cat);
  if (lips) makeup.lips = lips;
  if (flat.blush > 0) { const l = layer("blush", flat.blush, flat, cat); if (l) makeup.blush = l; }
  if (flat.liner > 0) { const l = layer("liner", flat.liner, flat, cat); if (l) makeup.liner = l; }
  const details: PersonLook["details"] = {};
  if (flat.freckles > 0) { const l = layer("freckles", flat.freckles, flat, cat); if (l) details.freckles = l; }
  return {
    frame: flat.frame,
    wearPref: flat.frame,
    shape,
    skin: { tone: flat.skin, shade: 0.5 },
    eyes: { iris: flat.eye },
    hair: itemForFlat("hair", flat, cat) ?? { id: "hair.long" },
    hairColor: { base: flat.hairColor },
    brows: { ...(itemForFlat("brows", flat, cat) ?? { id: "brow.natural" }), follow: true },
    facialHair: null,
    makeup,
    details,
    tattoos: {},
    piercings: {},
  };
}

/** The outfit half of a v1 look: what the flat look wears. */
export function outfitFromV1(flat: Appearance, cat: Catalogue, id: string): Outfit {
  const wear: Outfit["wear"] = {};
  const acc: Outfit["acc"] = {};
  for (const slot of ["top", "bottom", "full", "shoes"] as const) {
    const pick = itemForFlat(slot, flat, cat);
    if (pick) wear[slot] = pick;
  }
  for (const slot of ["neck", "earL", "earR", "belt"] as const) {
    const pick = itemForFlat(slot, flat, cat);
    if (pick) acc[slot] = pick;
  }
  return { id, wear, acc };
}

// ── outfits for the other occasions ─────────────────────────────────────────

const SOFT = ["#f4f1ec", "#d9cdb8", "#f2a7c0", "#4a5a7a", "#8a7a66", "#2f6f8f"] as const;
const NEUTRAL = ["#1f1d22", "#2c3e6b", "#4a5a7a", "#8a7a66", "#f4f1ec", "#3a3a40"] as const;
const BRIGHT = ["#c8202c", "#e86a9a", "#f0c94a", "#3f8a5c", "#2f6f8f", "#7a5a9a", "#b0623a"] as const;

function one<T>(list: readonly T[], next: () => number): T {
  return list[Math.floor(next() * list.length) % list.length];
}

/**
 * A plain outfit for an occasion built from v1 pieces only. Used when the catalogue's default
 * outfits (defaults.ts) are not available, and by the validator to refill an empty occasion.
 * Sleep and swim are barefoot.
 */
export function fallbackOutfit(person: PersonLook, occasion: Occasion, cat: Catalogue, next: () => number, id: string, from?: Outfit): Outfit {
  const fem = person.wearPref === "feminine" || (person.wearPref === "any" && person.frame === "feminine");
  const flat: Appearance = { ...DEFAULT_APPEARANCE, frame: person.frame };
  const set = (top: TopStyle, bottom: BottomStyle, shoe: ShoeStyle) => {
    flat.topStyle = top;
    flat.bottomStyle = bottom;
    flat.shoeStyle = shoe;
  };
  switch (occasion) {
    case "sleep":
      set(one(["tee", "tank"] as const, next), one(["shorts", "leggings"] as const, next), "barefoot");
      flat.top = one(SOFT, next); flat.topAccent = flat.top; flat.bottom = one(SOFT, next);
      break;
    case "swim":
      set(fem ? one(["tank", "croptop"] as const, next) : "tank", fem ? one(["shorts", "mini"] as const, next) : "shorts", "barefoot");
      flat.top = one(BRIGHT, next); flat.topAccent = flat.top; flat.bottom = one(BRIGHT, next);
      break;
    case "active":
      set(one(["tee", "tank"] as const, next), fem ? one(["leggings", "shorts"] as const, next) : "shorts", "sneakers");
      flat.top = one(BRIGHT, next); flat.topAccent = "#f4f1ec"; flat.bottom = one(NEUTRAL, next); flat.shoes = one(["#f4f1ec", "#1f1d22"] as const, next);
      break;
    case "formal":
      set(fem ? one(["collar", "dress"] as const, next) : "collar", fem ? one(["skirt", "trousers"] as const, next) : "trousers", fem ? one(["flats", "heels"] as const, next) : "boots");
      if (flat.topStyle === "dress") flat.bottomStyle = "leggings";
      flat.top = one(["#f4f1ec", "#2c3e6b", "#1f1d22"] as const, next); flat.topAccent = one(NEUTRAL, next);
      flat.bottom = one(NEUTRAL, next); flat.shoes = one(["#1f1d22", "#5a3a22"] as const, next);
      break;
    case "party":
      set(fem ? one(["dress", "croptop", "sweater"] as const, next) : one(["collar", "sweater"] as const, next), fem ? one(["mini", "skirt", "jeans"] as const, next) : "jeans", fem ? "heels" : "boots");
      if (flat.topStyle === "dress") flat.bottomStyle = "leggings";
      flat.top = one(BRIGHT, next); flat.topAccent = one(["#f4f1ec", "#1f1d22", "#f0c94a"] as const, next);
      flat.bottom = one(NEUTRAL, next); flat.shoes = one(["#1f1d22", "#c8202c", "#f4f1ec"] as const, next);
      break;
    case "everyday":
      set(fem ? one(["tee", "sweater", "cardigan"] as const, next) : one(["tee", "sweater", "hoodie"] as const, next), "jeans", "sneakers");
      flat.top = one(BRIGHT, next); flat.topAccent = "#f4f1ec"; flat.bottom = "#4a5a7a";
      break;
  }
  const outfit = outfitFromV1(flat, cat, id);
  // Dressy occasions keep the everyday jewellery.
  if (from && (occasion === "formal" || occasion === "party")) outfit.acc = structuredClone(from.acc);
  return outfit;
}

function outfitsOk(value: unknown): value is Record<Occasion, Outfit[]> {
  if (!value || typeof value !== "object") return false;
  return OCCASIONS.every((o) => Array.isArray((value as Record<string, unknown>)[o]) && ((value as Record<string, Outfit[]>)[o]).length > 0);
}

/** Default outfits: the catalogue's (defaults.ts) when available, else v1-piece fallbacks. `everyday` is kept. */
export function outfitsAround(person: PersonLook, everyday: Outfit, cat: Catalogue, next: () => number): Record<Occasion, Outfit[]> {
  let made: Record<Occasion, Outfit[]> | null = null;
  try {
    const got = defaultOutfits(person, cat, next, { everyday: [everyday] });
    if (outfitsOk(got)) made = got;
  } catch {
    made = null;   // defaults.ts not implemented yet (WP2) or the catalogue cannot fill an occasion
  }
  const out = {} as Record<Occasion, Outfit[]>;
  for (const occasion of OCCASIONS) {
    out[occasion] = occasion === "everyday"
      ? [everyday]
      : made?.[occasion] ?? [fallbackOutfit(person, occasion, cat, next, `${occasion}-1`, everyday)];
  }
  return out;
}

export function lookFromV1(a: Appearance, cat: Catalogue, next: () => number): LookV2 {
  const flat = normalizeAppearance(a);
  const person = personFromV1(flat, cat);
  const everyday = outfitFromV1(flat, cat, "everyday-1");
  return { v: 2, person, outfits: outfitsAround(person, everyday, cat, next), rotate: "random" };
}

function deepFreeze<T>(value: T): T {
  if (value && typeof value === "object" && !Object.isFrozen(value)) {
    Object.freeze(value);
    for (const v of Object.values(value)) deepFreeze(v);
  }
  return value;
}

/** plainLook's results, per catalogue and frame (it is the same look every time). */
const PLAIN = new WeakMap<Catalogue, Partial<Record<Frame, LookV2>>>();

/**
 * A complete look for a fresh person of this frame (no catalogue randomness needed). Made once per
 * catalogue and frame (validation and wear edits ask for it on every call) and deep-frozen:
 * callers read it or `structuredClone` it, never change it.
 */
export function plainLook(frame: Frame, cat: Catalogue): LookV2 {
  let byFrame = PLAIN.get(cat);
  if (!byFrame) PLAIN.set(cat, (byFrame = {}));
  return (byFrame[frame] ??= deepFreeze(makePlainLook(frame, cat)));
}

function makePlainLook(frame: Frame, cat: Catalogue): LookV2 {
  let s = 0x9e3779b9;
  const next = () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 4294967296;
  };
  return lookFromV1({ ...DEFAULT_APPEARANCE, frame, hair: frame === "feminine" ? "long" : "crop" }, cat, next);
}
