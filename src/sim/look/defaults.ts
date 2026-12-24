/**
 * Default outfits per occasion and a fresh look, drawn from the tagged catalogue items.
 *
 * The outfit generator lives here (random.ts reuses it):
 * - an occasion template says which slots are needed, which are "maybe" (with a chance), which
 *   moods suit it and the formality range;
 * - items are drawn by weight: mood (×3 match, ×0.3 opposing), lean against the person's wear
 *   preference (×2 match, ×0.15 mismatch, never 0) and the item's own weight;
 * - every piece sits in the occasion's formality range and within one step of the first piece;
 * - colours come from one scheme per outfit (at most one "pop" colour), and one metal per outfit
 *   85% of the time.
 * Fallback (documented): if no item fits a needed slot, the formality rule is dropped first, then
 * the occasion rule; so a needed slot is always filled when the slot has any live item.
 */
import type { Frame } from "../appearance";
import { DEFAULT_APPEARANCE } from "../appearance";
import { drawScheme, isNeutral, scoreSwatch, type Scheme } from "./colour";
import { channelSwatches } from "./catalogue/index";
import { SHAPE_KEYS, shapeDefault, type ShapeKey } from "./shape-keys";
import { itemLive, optionLive } from "./support";
import type {
  AccessorySlot, Catalogue, CatalogueItem, GarmentSlot, Hex, LookV2, Mood, Occasion, Outfit, PersonLook, Pick, Slot,
} from "./types";
import { MAX_OUTFITS, OCCASIONS } from "./types";

export const OCCASION_TEMPLATE: Record<Occasion, { need: readonly Slot[]; maybe: readonly [Slot, number][]; moods: readonly Mood[]; formality: readonly [number, number] }> = {
  everyday: {
    need: ["top", "bottom", "shoes"],
    maybe: [["full", 0.15], ["neck", 0.3], ["earL", 0.35], ["belt", 0.2], ["wristL", 0.25], ["glasses", 0.1], ["hat", 0.08]],
    moods: ["casual", "minimal", "classic", "boho", "utility", "cosy"], formality: [0, 2],
  },
  formal: {
    need: ["top", "bottom", "shoes"],
    maybe: [["full", 0.45], ["neck", 0.5], ["earL", 0.5], ["belt", 0.3], ["wristL", 0.35], ["ringL", 0.2]],
    moods: ["smart", "classic", "romantic"], formality: [2, 3],
  },
  active: {
    need: ["top", "bottom", "shoes"],
    maybe: [["wristL", 0.3], ["hat", 0.15]],
    moods: ["sporty", "utility", "casual"], formality: [0, 1],
  },
  sleep: {
    need: ["top", "bottom", "shoes"],
    maybe: [["full", 0.7]],
    moods: ["cosy", "minimal"], formality: [0, 1],
  },
  party: {
    need: ["top", "bottom", "shoes"],
    maybe: [["full", 0.3], ["neck", 0.6], ["earL", 0.6], ["wristL", 0.35], ["ringL", 0.2]],
    moods: ["bold", "romantic", "smart"], formality: [1, 3],
  },
  swim: {
    need: ["top", "bottom", "shoes"],
    maybe: [["full", 0.6], ["glasses", 0.2], ["hat", 0.15]],
    moods: ["sporty", "bold", "minimal"], formality: [0, 1],
  },
};

/** Moods that clash: an item tagged with one is less likely in an outfit of the other. */
const OPPOSES: Record<Mood, readonly Mood[]> = {
  casual: ["smart"], smart: ["casual", "sporty", "cosy"], sporty: ["smart", "romantic", "classic"],
  cosy: ["smart", "bold"], bold: ["minimal", "cosy", "classic"], classic: ["bold", "sporty"],
  boho: ["minimal", "smart"], utility: ["romantic"], romantic: ["utility", "sporty"], minimal: ["bold", "boho"],
};

/** Accessories per outfit by mood (0..3). */
const ACCESSORY_BUDGET: Record<Mood, number> = {
  casual: 2, smart: 2, sporty: 1, cosy: 1, bold: 3, classic: 2, boho: 3, utility: 1, romantic: 3, minimal: 1,
};

// ── small rng helpers ───────────────────────────────────────────────────────

export function chance(next: () => number, p: number): boolean {
  return next() < p;
}

export function oneOf<T>(next: () => number, list: readonly T[]): T {
  return list[Math.floor(next() * list.length) % list.length];
}

/** Weighted draw; undefined when every weight is 0 or the list is empty. */
export function weighted<T>(next: () => number, list: readonly T[], weight: (t: T) => number): T | undefined {
  let total = 0;
  const ws = list.map((t) => {
    const w = Math.max(0, weight(t));
    total += w;
    return w;
  });
  if (total <= 0) return undefined;
  let roll = next() * total;
  for (let i = 0; i < list.length; i++) {
    roll -= ws[i];
    if (roll < 0) return list[i];
  }
  return list[list.length - 1];
}

// ── weights ─────────────────────────────────────────────────────────────────

export function leanWeight(item: CatalogueItem, pref: PersonLook["wearPref"]): number {
  if (pref === "any" || item.lean === "any") return 1;
  const want = pref === "feminine" ? "fem" : "masc";
  return item.lean === want ? 2 : 0.15;
}

export function moodWeight(item: CatalogueItem, mood: Mood | undefined): number {
  if (!mood) return 1;
  if (item.moods.includes(mood)) return 3;
  if (item.moods.some((m) => OPPOSES[mood].includes(m))) return 0.3;
  return 1;
}

export function suits(item: CatalogueItem, occasion: Occasion): boolean {
  return item.occasions === "all" || item.occasions.includes(occasion);
}

/** Slots only ever filled by choice: a figure made up at random wears nothing there. */
const CHOSEN: ReadonlySet<Slot> = new Set<Slot>(["hat"]);

/** Items a draw may use for a slot (never the none tile, never weight 0). */
export function candidates(cat: Catalogue, slot: Slot, liveOnly: boolean): CatalogueItem[] {
  return (cat.bySlot.get(slot) ?? []).filter((item) => !item.none && (item.weight ?? 1) > 0 && (!liveOnly || (itemLive(item) && !CHOSEN.has(slot))));
}

export type DrawContext = {
  person: PersonLook;
  occasion: Occasion;
  mood?: Mood;
  liveOnly: boolean;
  /** Formality of the first piece drawn; later pieces stay within one step of it. */
  anchor?: number;
  /** Optional slots: never fall back past the occasion and formality rules (draw nothing instead). */
  strict?: boolean;
};

/** Draw an item for a slot, honouring occasion and formality, with the documented fallback. */
export function drawItem(cat: Catalogue, slot: Slot, ctx: DrawContext, next: () => number): CatalogueItem | undefined {
  const all = candidates(cat, slot, ctx.liveOnly);
  const [lo, hi] = OCCASION_TEMPLATE[ctx.occasion].formality;
  const inRange = (i: CatalogueItem): boolean => i.formality >= lo && i.formality <= hi;
  const nearAnchor = (i: CatalogueItem): boolean => ctx.anchor === undefined || Math.abs(i.formality - ctx.anchor) <= 1;
  const tiers: CatalogueItem[][] = [
    all.filter((i) => suits(i, ctx.occasion) && inRange(i) && nearAnchor(i)),
    all.filter((i) => suits(i, ctx.occasion) && inRange(i)),
    ...(ctx.strict ? [] : [all.filter((i) => suits(i, ctx.occasion)), all]),
  ];
  const pool = tiers.find((t) => t.length > 0) ?? [];
  return weighted(next, pool, (i) => (i.weight ?? 1) * leanWeight(i, ctx.person.wearPref) * moodWeight(i, ctx.mood));
}

// ── colours and variants ────────────────────────────────────────────────────

export type Palette = {
  scheme: Scheme;
  /** The outfit's metal (null = each piece draws its own). */
  metal: Hex | null;
  /** A non-neutral "pop" colour has been used in a neutral-pop scheme. */
  popUsed: boolean;
  soft: boolean;
};

export function drawPalette(cat: Catalogue, next: () => number, occasion: Occasion): Palette {
  const scheme = drawScheme(next);
  const metal = chance(next, 0.85) ? oneOf(next, cat.sets.metal).hex : null;
  return { scheme, metal, popUsed: false, soft: occasion === "sleep" };
}

function drawColour(list: readonly Hex[], pal: Palette, next: () => number): Hex {
  const hex = weighted(next, list, (h) => {
    let w = scoreSwatch(h, pal.scheme) ** 2;
    if (pal.scheme.harmony === "neutral-pop" && pal.popUsed && !isNeutral(h)) w *= 0.05;
    return w;
  }) ?? list[0];
  if (!isNeutral(hex)) pal.popUsed = true;
  return hex;
}

/** A full pick for an item: every channel coloured, variants drawn from live options. */
export function dressItem(cat: Catalogue, item: CatalogueItem, pal: Palette, next: () => number, liveOnly: boolean): Pick {
  const pick: Pick = { id: item.id };
  if (item.channels.length) {
    const c: NonNullable<Pick["c"]> = {};
    for (const ch of item.channels) {
      if (ch.id === "metal") {
        c.metal = pal.metal ?? oneOf(next, cat.sets.metal).hex;
        continue;
      }
      if (ch.id === "accent" && chance(next, 0.5)) {
        c.accent = ch.default;
        continue;
      }
      const set = pal.soft && ch.id === "primary" && typeof ch.swatches === "string" && ch.swatches.startsWith("cloth") ? "knit" : ch.swatches;
      const list = channelSwatches(cat, set);
      c[ch.id] = list.length ? drawColour(list, pal, next) : ch.default;
    }
    pick.c = c;
  }
  for (const axis of item.variants ?? []) {
    const options = axis.options.filter((o) => !liveOnly || optionLive(o));
    if (options.length < 2) continue;
    // Prints and other optional styling: mostly the default; under-layers weigh leggings and slips up.
    const stay = axis.id === "print" ? 0.65 : axis.id === "under" ? 0.35 : 0.7;
    if (chance(next, stay)) continue;
    const others = options.filter((o) => o.id !== axis.default);
    const choice = oneOf(next, others);
    if (choice) (pick.v ??= {})[axis.id] = choice.id;
  }
  return pick;
}

// ── outfits ─────────────────────────────────────────────────────────────────

export type OutfitOptions = { mood?: Mood; liveOnly?: boolean };

/** The garments of an outfit: (top and bottom) or full, and shoes, plus optional legwear. */
export function drawGarments(person: PersonLook, occasion: Occasion, cat: Catalogue, next: () => number, mood: Mood, liveOnly: boolean, pal: Palette): Outfit["wear"] {
  const tpl = OCCASION_TEMPLATE[occasion];
  const ctx: DrawContext = { person, occasion, mood, liveOnly };
  const wear: Outfit["wear"] = {};
  const fullChance = tpl.maybe.find(([s]) => s === "full")?.[1] ?? 0;
  let full: CatalogueItem | undefined;
  if (fullChance > 0 && chance(next, fullChance)) {
    const fulls = candidates(cat, "full", liveOnly).filter((i) => suits(i, occasion));
    // A full piece against the wear preference is rarer still (lean weight applied to the chance).
    const best = Math.max(0, ...fulls.map((i) => leanWeight(i, person.wearPref)));
    if (fulls.length && chance(next, Math.min(1, best))) full = drawItem(cat, "full", ctx, next);
  }
  if (full) {
    wear.full = dressItem(cat, full, pal, next, liveOnly);
    ctx.anchor = full.formality;
  } else {
    const top = drawItem(cat, "top", ctx, next);
    if (top) {
      wear.top = dressItem(cat, top, pal, next, liveOnly);
      ctx.anchor = top.formality;
    }
    const bottom = drawItem(cat, "bottom", ctx, next);
    if (bottom) wear.bottom = dressItem(cat, bottom, pal, next, liveOnly);
  }
  const shoes = drawItem(cat, "shoes", ctx, next);
  if (shoes) wear.shoes = dressItem(cat, shoes, pal, next, liveOnly);
  for (const slot of ["socks", "tights"] as const) {
    const pool = candidates(cat, slot, liveOnly).filter((i) => suits(i, occasion));
    if (pool.length && wear.shoes?.id !== "shoe.bare" && chance(next, slot === "socks" ? 0.3 : 0.15)) {
      const it = drawItem(cat, slot, { ...ctx, strict: true }, next);
      if (it) wear[slot] = dressItem(cat, it, pal, next, liveOnly);
    }
  }
  return wear;
}

const PAIRS: Partial<Record<AccessorySlot, AccessorySlot>> = { earL: "earR", wristL: "wristR", ringL: "ringR" };

/** The accessories of an outfit, within the mood's budget; sided pairs match 85% of the time (ears always). */
export function drawAccessories(person: PersonLook, occasion: Occasion, cat: Catalogue, next: () => number, mood: Mood, liveOnly: boolean, pal: Palette, anchor?: number): Outfit["acc"] {
  const tpl = OCCASION_TEMPLATE[occasion];
  const ctx: DrawContext = { person, occasion, mood, liveOnly, anchor, strict: true };
  const acc: Outfit["acc"] = {};
  let budget = Math.min(3, ACCESSORY_BUDGET[mood]);
  for (const [slot, p] of tpl.maybe) {
    if (slot === "full" || budget <= 0) continue;
    const aslot = slot as AccessorySlot;
    const pool = candidates(cat, aslot, liveOnly).filter((i) => suits(i, occasion));
    if (!pool.length || !chance(next, p)) continue;
    const it = drawItem(cat, aslot, ctx, next);
    if (!it) continue;
    const pick = dressItem(cat, it, pal, next, liveOnly);
    acc[aslot] = pick;
    budget--;
    const other = PAIRS[aslot];
    if (other) {
      const twin = cat.byId.get(`${it.id}.r`);
      const matched = aslot === "earL" || chance(next, 0.85);
      if (twin && twin.slot === other && (!liveOnly || itemLive(twin)) && matched) acc[other] = { ...pick, id: twin.id };
    }
  }
  return acc;
}

/** Draw an outfit mood from the occasion's moods, leaning toward the person's own mood. */
export function outfitMood(occasion: Occasion, next: () => number, personMood?: Mood): Mood {
  const moods = OCCASION_TEMPLATE[occasion].moods;
  if (personMood && moods.includes(personMood) && chance(next, 0.5)) return personMood;
  return oneOf(next, moods);
}

/** One outfit for an occasion, drawn from live items (unless `liveOnly` is false). */
export function makeOutfit(person: PersonLook, occasion: Occasion, cat: Catalogue, next: () => number, id: string, opts: OutfitOptions = {}): Outfit {
  const liveOnly = opts.liveOnly ?? true;
  const mood = opts.mood ?? outfitMood(occasion, next);
  const pal = drawPalette(cat, next, occasion);
  const wear = drawGarments(person, occasion, cat, next, mood, liveOnly, pal);
  const anchor = cat.byId.get((wear.full ?? wear.top)?.id ?? "")?.formality;
  const acc = drawAccessories(person, occasion, cat, next, mood, liveOnly, pal, anchor);
  return { id, wear, acc };
}

export function defaultOutfit(person: PersonLook, occasion: Occasion, cat: Catalogue, next: () => number, id: string, mood?: Mood): Outfit {
  return makeOutfit(person, occasion, cat, next, id, { mood });
}

/** All six occasions; `keep` supplies occasions that already have outfits (kept as they are, at most MAX_OUTFITS). */
export function defaultOutfits(person: PersonLook, cat: Catalogue, next: () => number, keep?: Partial<Record<Occasion, Outfit[]>>): Record<Occasion, Outfit[]> {
  const out = {} as Record<Occasion, Outfit[]>;
  for (const occasion of OCCASIONS) {
    const kept = keep?.[occasion];
    out[occasion] = kept && kept.length ? kept.slice(0, MAX_OUTFITS) : [defaultOutfit(person, occasion, cat, next, `${occasion}-1`)];
  }
  return out;
}

// ── a fresh person ──────────────────────────────────────────────────────────

/** Today's default person on a frame: default shape, skin, eyes and hair colour; no outfits drawn. */
export function defaultPerson(frame: Frame): PersonLook {
  const shape = Object.fromEntries(SHAPE_KEYS.map((key) => [key, shapeDefault(key)])) as Record<ShapeKey, number>;
  shape.weight = DEFAULT_APPEARANCE.weight;
  shape.muscle = DEFAULT_APPEARANCE.muscle;
  const fem = frame === "feminine";
  return {
    frame,
    wearPref: frame,
    shape,
    skin: { tone: DEFAULT_APPEARANCE.skin, shade: 0.5 },
    eyes: { iris: DEFAULT_APPEARANCE.eye },
    hair: { id: fem ? "hair.long" : "hair.crop" },
    hairColor: { base: DEFAULT_APPEARANCE.hairColor },
    brows: { id: "brow.natural", follow: true },
    facialHair: null,
    makeup: fem
      ? {
        blush: { id: "makeup.blush", amount: DEFAULT_APPEARANCE.blush },
        liner: { id: "makeup.liner", amount: DEFAULT_APPEARANCE.liner },
        lips: { id: "makeup.lips", amount: DEFAULT_APPEARANCE.lipTint, c: { primary: DEFAULT_APPEARANCE.lipColor } },
      }
      : {},
    details: {},
    tattoos: {},
    piercings: {},
  };
}

export function newLook(frame: Frame, cat: Catalogue, next: () => number): LookV2 {
  const person = defaultPerson(frame);
  return { v: 2, person, outfits: defaultOutfits(person, cat, next), rotate: "random" };
}

/** Is this garment slot one the occasion template needs? (For callers that check coverage.) */
export function needs(occasion: Occasion, slot: GarmentSlot): boolean {
  return OCCASION_TEMPLATE[occasion].need.includes(slot);
}
