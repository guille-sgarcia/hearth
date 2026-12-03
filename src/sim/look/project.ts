/**
 * LookV2 → the flat RenderLook the figure draws. Pure: inputs are never written.
 *
 * Items resolve through the catalogue first and then through `V1_ITEMS`, a small bridge of one item
 * per v1 enum value with the plan's ids ("top.tee", "full.day-dress", "shoe.bare", "hair.bob"...).
 * The bridge keeps every v1 look representable (and the game running) whatever the state of the
 * real catalogue; once the catalogue carries an item with the same id, the catalogue wins.
 */
import { BELTS, BOTTOM_STYLES, HAIR_STYLES, NECKLACES, PRINTS, SHOE_STYLES, TOP_STYLES } from "../appearance";
import { encodeMarks, encodeTattoos } from "./encode";
import { COLOUR_MAY_BE_EMPTY, DEFAULT_RENDER, type RenderKey, type RenderLook } from "./render";
import { SHAPE_KEYS, shapeDefault } from "./shape-keys";
import {
  ACCESSORY_SLOTS, GARMENT_SLOTS, MAKEUP_LAYERS, PIERCING_SLOTS,
  type Catalogue, type CatalogueItem, type Channel, type ChannelId, type DetailSlot, type Hex, type ItemId, type LookV2,
  type MakeupLayer, type Outfit, type PersonLook, type Pick, type Slot, type VariantAxis, type Wearing,
} from "./types";

// ── the v1 bridge ───────────────────────────────────────────────────────────

const PRINT_LABEL: Record<string, string> = { none: "Plain", stripes: "Stripes", dots: "Dots", heart: "Heart", star: "Star" };
const PRINT_AXIS: VariantAxis = {
  id: "print", label: "Print", default: "none",
  options: PRINTS.map((p) => ({ id: p, label: PRINT_LABEL[p], wear: { print: p } })),
};

function bridge(id: ItemId, slot: Slot, label: string, wear: Partial<RenderLook>, channels: readonly Channel[] = [], variants?: readonly VariantAxis[]): CatalogueItem {
  const item: CatalogueItem = {
    id, slot, label, status: "live", occasions: "all", moods: [], lean: "any", formality: 1,
    wear, channels, v1: true, weight: 0, icon: { kind: "glyph", glyph: id },
  };
  if (variants) item.variants = variants;
  return Object.freeze(item);
}

const cloth = (id: ChannelId, key: RenderKey, label: string, def: Hex): Channel => ({ id, key, label, swatches: "cloth", default: def });

const TOP_CH = [cloth("primary", "top", "Main", "#f4f1ec"), cloth("accent", "topAccent", "Trim", "#f4f1ec")];

/** One item per v1 enum value, plus the v1 makeup layers. Ids follow the plan's v1 ids. */
export const V1_ITEMS: readonly CatalogueItem[] = Object.freeze([
  ...TOP_STYLES.filter((s) => s !== "dress").map((s) => bridge(`top.${s}`, "top", s, { topStyle: s }, TOP_CH, [PRINT_AXIS])),
  bridge("full.day-dress", "full", "Day dress", { topStyle: "dress" }, [...TOP_CH, cloth("under", "bottom", "Under", "#2b2b30")], [
    { id: "under", label: "Underneath", default: "leggings", options: BOTTOM_STYLES.map((b) => ({ id: b, label: b, wear: { bottomStyle: b } })) },
    PRINT_AXIS,
  ]),
  ...BOTTOM_STYLES.map((s) => bridge(`bottom.${s}`, "bottom", s, { bottomStyle: s }, [cloth("primary", "bottom", "Main", "#4a5a7a")])),
  ...SHOE_STYLES.map((s) => bridge(s === "barefoot" ? "shoe.bare" : `shoe.${s}`, "shoes", s, { shoeStyle: s }, [cloth("primary", "shoes", "Main", "#f4f1ec")])),
  ...HAIR_STYLES.map((s) => bridge(`hair.${s}`, "hair", s, { hair: s })),
  bridge("brow.natural", "brows", "Natural", { browShape: "natural" }, [{ id: "primary", key: "browColor", label: "Colour", swatches: "hair", default: "#3a2619" }]),
  ...NECKLACES.filter((n) => n !== "none").map((n) => bridge(`neck.${n}`, "neck", n, { necklace: n })),
  bridge("ear.stud", "earL", "Stud", { earL: "stud" }),
  bridge("ear.stud.r", "earR", "Stud", { earR: "stud" }),
  bridge("ear.hoop", "earL", "Hoop", { earL: "hoop" }),
  bridge("ear.hoop.r", "earR", "Hoop", { earR: "hoop" }),
  bridge("belt.plain", "belt", "Plain belt", {}, [], [
    { id: "colour", label: "Colour", default: "brown", options: BELTS.filter((b) => b !== "none").map((b) => ({ id: b, label: b, wear: { belt: b } })) },
  ]),
  bridge("makeup.blush", "blush", "Blush", {}),
  bridge("makeup.liner", "liner", "Liner", {}),
  bridge("makeup.lips", "lips", "Lip colour", {}, [{ id: "primary", key: "lipColor", label: "Colour", swatches: "lip", default: "#c2525a" }]),
  bridge("detail.freckles", "freckles", "Freckles", {}),
]);

const BRIDGE: ReadonlyMap<ItemId, CatalogueItem> = new Map(V1_ITEMS.map((item) => [item.id, item]));

/** The item an id names: the catalogue's, else the v1 bridge's. */
export function itemOf(cat: Catalogue, id: ItemId): CatalogueItem | undefined {
  return cat.byId.get(id) ?? BRIDGE.get(id);
}

/** Candidates for a slot: the catalogue's items, then bridge items whose ids the catalogue lacks. */
export function itemsFor(cat: Catalogue, slot: Slot): CatalogueItem[] {
  const own = cat.bySlot.get(slot) ?? [];
  return [...own, ...V1_ITEMS.filter((item) => item.slot === slot && !cat.byId.has(item.id))];
}

// ── projection ──────────────────────────────────────────────────────────────

/** Compact hair under hats, by hair item id. */
export const HAT_HAIR: Partial<Record<string, string>> = {
  "hair.long": "hair.tie", "hair.waves": "hair.tie", "hair.pony": "hair.tie", "hair.curls": "hair.bob",
};

/** The flat key a layer's amount fills. Details other than freckles go into the `marks` encoding. */
export const AMOUNT_KEY: Partial<Record<MakeupLayer | DetailSlot, RenderKey>> = {
  blush: "blush", liner: "liner", lips: "lipTint", shadow: "shadowAmount", contour: "contour", paint: "faceArtAmount",
  freckles: "freckles",
};

const SHAPE_SET: ReadonlySet<string> = new Set<string>(SHAPE_KEYS);
type Writable = Record<string, unknown>;

/** The base every projection starts from: today's defaults with every amount layer off. */
const BASE: RenderLook = Object.freeze({ ...DEFAULT_RENDER, blush: 0, lipTint: 0, liner: 0, freckles: 0 });

function writeWear(out: Writable, wear: Partial<RenderLook>): void {
  for (const key in wear) {
    if (SHAPE_SET.has(key)) continue;   // recipes never write shape keys
    const value = (wear as Writable)[key];
    if (value !== undefined) out[key] = value;
  }
}

/** The chosen option of each axis (a missing or unknown choice uses the axis default). */
export function chosenOption(axis: VariantAxis, pick: Pick) {
  const id = pick.v?.[axis.id];
  return axis.options.find((o) => o.id === id) ?? axis.options.find((o) => o.id === axis.default) ?? axis.options[0];
}

/** Write one pick's recipe onto a flat look: base wear, chosen variants, then channel colours. */
export function applyPick(out: RenderLook, pick: Pick, item: CatalogueItem): void {
  const w = out as unknown as Writable;
  writeWear(w, item.wear);
  for (const axis of item.variants ?? []) {
    const option = chosenOption(axis, pick);
    if (option) writeWear(w, option.wear);
  }
  for (const ch of item.channels) {
    // A colour key whose "" means "today's look" (COLOUR_MAY_BE_EMPTY) keeps it until a colour is chosen.
    if (COLOUR_MAY_BE_EMPTY.has(ch.key) && !pick.c?.[ch.id]) continue;
    const hex = pickColour(pick, ch.id, item);
    if (hex) w[ch.key] = hex;
  }
}

function put(out: RenderLook, pick: Pick | null | undefined, cat: Catalogue): void {
  if (!pick) return;
  const item = itemOf(cat, pick.id);
  if (item) applyPick(out, pick, item);
}

function clamp01(value: number): number {
  return Number.isFinite(value) ? Math.min(1, Math.max(0, value)) : 0;
}

export function lookFor(person: PersonLook, outfit: Outfit, cat: Catalogue): RenderLook {
  const out: RenderLook = { ...BASE };
  const w = out as unknown as Writable;
  out.frame = person.frame;
  for (const key of SHAPE_KEYS) {
    const value = person.shape[key];
    w[key] = typeof value === "number" ? value : shapeDefault(key);
  }
  out.skin = person.skin.tone;
  out.skinShade = person.skin.shade;
  out.eye = person.eyes.iris;
  out.eyeR = person.eyes.irisR ?? "";

  // hair: the outfit override wins; a compacting hat maps long styles to a tied one
  let hair = outfit.hair ?? person.hair;
  const hat = outfit.acc.hat ? itemOf(cat, outfit.acc.hat.id) : undefined;
  if (hat?.hatHair === "compact") {
    const mapped = HAT_HAIR[hair.id];
    if (mapped && itemOf(cat, mapped)) hair = { ...hair, id: mapped };
  }
  put(out, hair, cat);
  out.hairColor = person.hairColor.base;

  put(out, person.brows, cat);
  if (person.brows.follow) out.browColor = "";
  if (person.facialHair) {
    put(out, person.facialHair, cat);
    if (person.facialHair.follow) out.beardColor = "";
  }

  for (const layer of MAKEUP_LAYERS) {
    const override = outfit.makeup?.[layer];
    const value = override === undefined ? person.makeup[layer] : override;
    if (!value) continue;
    put(out, value, cat);
    const key = AMOUNT_KEY[layer];
    if (key) w[key] = clamp01(value.amount);
  }
  const freckles = person.details.freckles;
  if (freckles) {
    put(out, freckles, cat);
    out.freckles = clamp01(freckles.amount);
  }
  out.marks = encodeMarks(person.details, cat);
  out.tattoos = encodeTattoos(person.tattoos, cat);

  for (const slot of PIERCING_SLOTS) put(out, person.piercings[slot], cat);

  const full = outfit.wear.full;
  for (const slot of GARMENT_SLOTS) {
    if (full && (slot === "top" || slot === "bottom")) continue;
    put(out, outfit.wear[slot], cat);
  }
  for (const slot of ACCESSORY_SLOTS) put(out, outfit.acc[slot], cat);

  // Earrings shim: v1 draws one pair. Removed when the figure learns split ears.
  out.earrings = out.earL === out.earR && out.earL === "stud" ? "studs" : out.earL === out.earR && out.earL === "hoop" ? "hoops" : "none";
  return out;
}

/** Falls back to the occasion's first outfit, then everyday[0]. */
export function wornLook(look: LookV2, wearing: Wearing, cat: Catalogue): RenderLook {
  return lookFor(look.person, outfitOf(look, wearing), cat);
}

/** The outfit `wearing` names; else the occasion's first outfit; else everyday[0]. */
export function outfitOf(look: LookV2, wearing: Wearing): Outfit {
  const list = Object.prototype.hasOwnProperty.call(look.outfits, wearing?.occasion) ? look.outfits[wearing.occasion] : [];
  return list.find((o) => o.id === wearing.outfit) ?? list[0] ?? look.outfits.everyday[0];
}

/** The pick's colour for a channel, else the item's channel default ("" if the item has no such channel). */
export function pickColour(pick: Pick, ch: ChannelId, item: CatalogueItem): Hex {
  return pick.c?.[ch] ?? item.channels.find((c) => c.id === ch)?.default ?? "";
}
