/**
 * Coherent random looks. `randomize` re-rolls only the parts asked for; every other part of the
 * look is returned unchanged (same values; untouched subtrees are shared, not copied).
 *
 * Rules (PLAN §6): one mood per person and per outfit; one colour scheme per outfit with at most
 * one pop colour; formality inside the occasion's range; 0-3 accessories by mood and one metal per
 * outfit 85% of the time; piercings 0 for 70%, 1 for 20%, 2 for 10%; tattoos 0 for 80%; natural
 * hair colour about 87% of the time with brows and facial hair following it; shapes at
 * 0.5 + N(0, spread) clamped to [0.08, 0.92]; faces from a face preset plus σ 0.08.
 * `liveOnly` (default true) never draws planned items or keys the figure cannot draw.
 */
import type { Frame } from "../appearance";
import { NATURAL_HAIR } from "./catalogue/swatches";
import {
  OCCASION_TEMPLATE, candidates, chance, defaultPerson, drawAccessories, drawGarments, drawItem, drawPalette, dressItem,
  leanWeight, makeOutfit, moodWeight, oneOf, outfitMood, weighted,
} from "./defaults";
import { outfitOf } from "./project";
import { FACE_PRESETS } from "./presets/face";
import { BODY_KEYS, FACE_KEYS, SHAPE_DEF, UNIPOLAR, shapeDefault, shapesIn, type ShapeKey } from "./shape-keys";
import { LIVE_KEYS, itemLive, shapeLive } from "./support";
import type {
  Catalogue, DetailSlot, Layer, LookV2, MakeupLayer, Mood, Occasion, Outfit, PersonLook, Pick, PiercingSlot, Slot,
  Tattoo, TattooZone, Wearing,
} from "./types";
import { DETAIL_SLOTS, MAKEUP_LAYERS, MAX_TATTOOS, MOODS, OCCASIONS, PIERCING_SLOTS, TATTOO_ZONES } from "./types";

export { RANDOM_PARTS } from "./types";
export type { RandomPart } from "./types";
import type { RandomPart } from "./types";

const clamp = (v: number, lo: number, hi: number): number => Math.min(hi, Math.max(lo, v));

/** A standard normal draw (Box-Muller; two draws). */
export function gauss(next: () => number): number {
  const u = Math.max(1e-9, next());
  const v = next();
  return Math.sqrt(-2 * Math.log(u)) * Math.cos(2 * Math.PI * v);
}

function frameApplies(key: ShapeKey, frame: Frame): boolean {
  const frames = SHAPE_DEF.get(key)?.frames;
  return !frames || frames.includes(frame);
}

function personMood(person: PersonLook, next: () => number): Mood {
  const lean: Mood[] = person.wearPref === "masculine" ? ["casual", "utility", "classic", "sporty", "minimal", "smart"]
    : person.wearPref === "feminine" ? ["romantic", "casual", "boho", "classic", "bold", "minimal", "cosy"]
      : [...MOODS];
  return oneOf(next, lean);
}

const ADORNED: ReadonlySet<Mood> = new Set<Mood>(["romantic", "bold", "boho", "smart", "classic"]);

// ── person parts ────────────────────────────────────────────────────────────

function randomBody(shape: Record<ShapeKey, number>, frame: Frame, next: () => number, liveOnly: boolean): void {
  for (const key of BODY_KEYS) {
    if (liveOnly && !shapeLive(key)) continue;
    if (!frameApplies(key, frame)) continue;
    const spread = SHAPE_DEF.get(key)!.spread;
    shape[key] = clamp(0.5 + gauss(next) * spread, 0.08, 0.92);
  }
}

/** The eye-shape keys (the face's "eyes" group): what the `eyeShape` part re-rolls. */
export const EYE_SHAPE_KEYS: ReadonlySet<ShapeKey> = new Set(shapesIn("eyes"));

/** Re-roll the face keys that `only` lets through (all of them by default). */
function randomFace(shape: Record<ShapeKey, number>, frame: Frame, next: () => number, liveOnly: boolean, only?: (key: ShapeKey) => boolean): void {
  const presets = FACE_PRESETS.filter((p) => !p.frames || p.frames.includes(frame));
  const preset = oneOf(next, presets);
  for (const key of FACE_KEYS) {
    if (liveOnly && !shapeLive(key)) continue;
    if (only && !only(key)) continue;
    if (UNIPOLAR.has(key)) {
      shape[key] = chance(next, 0.2) ? clamp(next() * 0.6, 0, 1) : 0;
      continue;
    }
    const base = preset.patch[key] ?? shapeDefault(key);
    shape[key] = clamp(base + gauss(next) * SHAPE_DEF.get(key)!.spread, 0.08, 0.92);
  }
}

function randomHairColour(cat: Catalogue, next: () => number): PersonLook["hairColor"] {
  const natural = cat.sets.hair.filter((s) => NATURAL_HAIR.includes(s.hex));
  const fashion = cat.sets.hair.filter((s) => !NATURAL_HAIR.includes(s.hex));
  const list = chance(next, 0.87) || !fashion.length ? natural : fashion;
  return { base: oneOf(next, list.length ? list : cat.sets.hair).hex };
}

function drawPersonItem(cat: Catalogue, slot: Slot, person: PersonLook, mood: Mood, next: () => number, liveOnly: boolean): Pick | null {
  const pool = candidates(cat, slot, liveOnly);
  const item = weighted(next, pool, (i) => (i.weight ?? 1) * leanWeight(i, person.wearPref) * moodWeight(i, mood));
  if (!item) return null;
  const pick: Pick = { id: item.id };
  const metal = item.channels.find((c) => c.id === "metal");
  if (metal) pick.c = { metal: oneOf(next, cat.sets.metal).hex };
  return pick;
}

/** Makeup chance and amount ranges by wear preference: [chance, min, max] per layer. */
const MAKEUP_ODDS: Record<PersonLook["wearPref"], Record<MakeupLayer, readonly [number, number, number]>> = {
  feminine: { shadow: [0.4, 0.2, 0.7], liner: [0.8, 0.2, 0.8], blush: [0.8, 0.1, 0.6], lips: [0.85, 0.2, 0.9], contour: [0.2, 0.1, 0.5], paint: [0.03, 0.4, 0.8], nails: [0.4, 1, 1] },
  any: { shadow: [0.25, 0.1, 0.5], liner: [0.4, 0.1, 0.5], blush: [0.4, 0.05, 0.4], lips: [0.4, 0.1, 0.5], contour: [0.1, 0.1, 0.4], paint: [0.03, 0.4, 0.8], nails: [0.2, 1, 1] },
  masculine: { shadow: [0.05, 0.1, 0.3], liner: [0.1, 0.05, 0.2], blush: [0.15, 0.02, 0.15], lips: [0.15, 0.02, 0.15], contour: [0.05, 0.1, 0.3], paint: [0.02, 0.4, 0.8], nails: [0.05, 1, 1] },
};

function randomMakeup(person: PersonLook, cat: Catalogue, mood: Mood, next: () => number, liveOnly: boolean): PersonLook["makeup"] {
  const out: PersonLook["makeup"] = {};
  for (const layer of MAKEUP_LAYERS) {
    const [p, lo, hi] = MAKEUP_ODDS[person.wearPref][layer];
    const pool = candidates(cat, layer, liveOnly);
    if (!pool.length || !chance(next, p)) continue;
    const item = weighted(next, pool, (i) => moodWeight(i, mood));
    if (!item) continue;
    const pal = drawPalette(cat, next, "everyday");
    const pick = dressItem(cat, item, pal, next, liveOnly);
    out[layer] = { ...pick, amount: Math.round((lo + next() * (hi - lo)) * 1000) / 1000 };
  }
  return out;
}

function randomDetails(cat: Catalogue, next: () => number, liveOnly: boolean): PersonLook["details"] {
  const out: PersonLook["details"] = {};
  for (const slot of DETAIL_SLOTS as readonly DetailSlot[]) {
    const pool = candidates(cat, slot, liveOnly);
    if (!pool.length || !chance(next, slot === "freckles" ? 0.3 : 0.1)) continue;
    const item = oneOf(next, pool);
    const layer: Layer = { id: item.id, amount: Math.round((0.4 + next() * 0.6) * 1000) / 1000 };
    out[slot] = layer;
  }
  return out;
}

function randomTattoos(cat: Catalogue, next: () => number, liveOnly: boolean): PersonLook["tattoos"] {
  const pool = candidates(cat, "tattoo", liveOnly);
  const out: PersonLook["tattoos"] = {};
  if (!pool.length || chance(next, 0.8)) return out;
  const count = 1 + Math.floor(next() * 3);
  const zones = [...TATTOO_ZONES];
  for (let i = 0; i < count && i < MAX_TATTOOS && zones.length; i++) {
    const zone = zones.splice(Math.floor(next() * zones.length) % zones.length, 1)[0] as TattooZone;
    const item = oneOf(next, pool);
    const ink = item.channels.find((c) => c.id === "ink");
    const t: Tattoo = {
      id: item.id, amount: Math.round((0.7 + next() * 0.3) * 1000) / 1000,
      scale: Math.round((0.7 + next() * 0.6) * 1000) / 1000, turn: Math.round((next() * 2 - 1) * 0.3 * 1000) / 1000,
    };
    if (ink) t.c = { ink: oneOf(next, cat.sets.ink).hex };
    out[zone] = t;
  }
  return out;
}

function randomPiercings(cat: Catalogue, person: PersonLook, mood: Mood, next: () => number, liveOnly: boolean): PersonLook["piercings"] {
  const out: PersonLook["piercings"] = {};
  const roll = next();
  const count = roll < 0.7 ? 0 : roll < 0.9 ? 1 : 2;
  const slots = PIERCING_SLOTS.filter((s) => candidates(cat, s, liveOnly).length > 0) as PiercingSlot[];
  const metal = oneOf(next, cat.sets.metal).hex;
  for (let i = 0; i < count && slots.length; i++) {
    const slot = slots.splice(Math.floor(next() * slots.length) % slots.length, 1)[0];
    const pick = drawPersonItem(cat, slot, person, mood, next, liveOnly);
    if (pick) out[slot] = pick.c?.metal ? { ...pick, c: { ...pick.c, metal } } : pick;
  }
  return out;
}

// ── outfits ─────────────────────────────────────────────────────────────────

function rerollGarments(o: Outfit, person: PersonLook, occasion: Occasion, cat: Catalogue, mood: Mood, next: () => number, liveOnly: boolean): Outfit {
  const pal = drawPalette(cat, next, occasion);
  return { ...o, wear: drawGarments(person, occasion, cat, next, outfitMood(occasion, next, mood), liveOnly, pal) };
}

function rerollAccessories(o: Outfit, person: PersonLook, occasion: Occasion, cat: Catalogue, mood: Mood, next: () => number, liveOnly: boolean): Outfit {
  const pal = drawPalette(cat, next, occasion);
  const anchor = cat.byId.get((o.wear.full ?? o.wear.top)?.id ?? "")?.formality;
  const m = outfitMood(occasion, next, ADORNED.has(mood) ? mood : undefined);
  return { ...o, acc: drawAccessories(person, occasion, cat, next, m, liveOnly, pal, anchor) };
}

// ── public ──────────────────────────────────────────────────────────────────

const NO_PARTS: ReadonlySet<RandomPart> = new Set();

/**
 * Re-roll `parts` of the look. `keep` names padlocked parts: a kept part survives even where a
 * wider part would re-roll it (a kept `currentOutfit` is skipped by `outfits` and `accessories`;
 * kept `accessories` stay on a re-rolled current outfit; a kept `eyeShape` stays when the face is
 * re-rolled).
 */
export function randomize(
  look: LookV2, parts: ReadonlySet<RandomPart>, at: Wearing, cat: Catalogue, next: () => number, liveOnly = true,
  keep: ReadonlySet<RandomPart> = NO_PARTS,
): LookV2 {
  const before = look.person;
  const mood = personMood(before, next);
  const person: PersonLook = { ...before };
  const has = (p: RandomPart): boolean => parts.has(p) && !keep.has(p);

  if (has("body") || has("face") || has("eyeShape")) {
    const shape = { ...before.shape };
    if (has("body")) randomBody(shape, person.frame, next, liveOnly);
    if (has("face")) randomFace(shape, person.frame, next, liveOnly, keep.has("eyeShape") ? (k) => !EYE_SHAPE_KEYS.has(k) : undefined);
    else if (has("eyeShape")) randomFace(shape, person.frame, next, liveOnly, (k) => EYE_SHAPE_KEYS.has(k));
    person.shape = shape;
  }
  if (has("skin")) {
    const tone = oneOf(next, cat.sets.skin).hex;
    const shadeLive = !liveOnly || LIVE_KEYS.has("skinShade");
    person.skin = { tone, shade: shadeLive ? Math.round(clamp(0.5 + gauss(next) * 0.1, 0, 1) * 1000) / 1000 : before.skin.shade };
  }
  if (has("eyes")) {
    const iris = oneOf(next, cat.sets.eyes).hex;
    const odd = (!liveOnly || LIVE_KEYS.has("eyeR")) && chance(next, 0.03);
    person.eyes = odd ? { iris, irisR: oneOf(next, cat.sets.eyes).hex } : { iris };
  }
  if (has("hair")) {
    person.hair = drawPersonItem(cat, "hair", person, mood, next, liveOnly) ?? before.hair;
    person.hairColor = randomHairColour(cat, next);
  }
  if (has("brows")) {
    const pick = drawPersonItem(cat, "brows", person, mood, next, liveOnly);
    person.brows = pick ? { ...pick, follow: chance(next, 0.9) } : before.brows;
    if (!person.brows.follow && person.brows.id) {
      const item = cat.byId.get(person.brows.id);
      const ch = item?.channels.find((c) => c.id === "primary");
      if (ch) person.brows = { ...person.brows, c: { primary: oneOf(next, cat.sets.hair).hex } };
    }
  }
  if (has("facialHair")) {
    const bearded = person.frame === "masculine" || person.wearPref === "masculine" ? 0.45 : 0.02;
    const pick = chance(next, bearded) ? drawPersonItem(cat, "facialHair", person, mood, next, liveOnly) : null;
    person.facialHair = pick ? { ...pick, follow: true } : null;
  }
  if (has("makeup")) person.makeup = randomMakeup(person, cat, mood, next, liveOnly);
  if (has("details")) person.details = randomDetails(cat, next, liveOnly);
  if (has("tattoos")) person.tattoos = randomTattoos(cat, next, liveOnly);
  if (has("piercings")) person.piercings = randomPiercings(cat, person, mood, next, liveOnly);

  let outfits = look.outfits;
  const garments = has("outfits");
  const accessories = has("accessories");
  // The outfit on show, when its padlock keeps it out of a wider shuffle.
  const kept = keep.has("currentOutfit") ? outfitOf(look, at) : null;
  if (garments || accessories) {
    outfits = { ...outfits };
    for (const occasion of OCCASIONS) {
      outfits[occasion] = outfits[occasion].map((o) => {
        if (o === kept) return o;
        let out = o;
        if (garments) out = rerollGarments(out, person, occasion, cat, mood, next, liveOnly);
        if (accessories) out = rerollAccessories(out, person, occasion, cat, mood, next, liveOnly);
        return out;
      });
    }
  }
  if (has("currentOutfit")) {
    const current = outfitOf({ ...look, outfits }, at);
    const occasion = (OCCASIONS as readonly string[]).includes(at.occasion) && outfits[at.occasion].includes(current)
      ? at.occasion
      : (OCCASIONS.find((occ) => outfits[occ].includes(current)) ?? "everyday");
    const fresh = makeOutfit(person, occasion, cat, next, current.id, { mood: outfitMood(occasion, next, mood), liveOnly });
    const replaced: Outfit = { ...current, wear: fresh.wear, acc: keep.has("accessories") ? current.acc : fresh.acc };
    outfits = { ...outfits, [occasion]: outfits[occasion].map((o) => (o === current ? replaced : o)) };
  }

  const changedPerson = (Object.keys(person) as (keyof PersonLook)[]).some((k) => person[k] !== before[k]);
  return { ...look, person: changedPerson ? person : before, outfits };
}

const ALL_PARTS: ReadonlySet<RandomPart> = new Set<RandomPart>([
  "body", "face", "skin", "eyes", "hair", "brows", "facialHair", "makeup", "details", "tattoos", "piercings", "accessories", "outfits",
]);

/** A whole new random person (replaces randomAppearance for new residents). */
export function randomLook(cat: Catalogue, next: () => number, frame?: Frame): LookV2 {
  const f: Frame = frame ?? (next() < 0.5 ? "feminine" : "masculine");
  const person = defaultPerson(f);
  if (chance(next, 0.08)) person.wearPref = "any";
  // Outfit ids are fixed; the contents are drawn by randomize below.
  const outfits = Object.fromEntries(OCCASIONS.map((o) => [o, [{ id: `${o}-1`, wear: {}, acc: {} } satisfies Outfit]])) as Record<Occasion, Outfit[]>;
  const base: LookV2 = { v: 2, person, outfits, rotate: "random" };
  return randomize(base, ALL_PARTS, { occasion: "everyday", outfit: "everyday-1" }, cat, next, true);
}

/** One random pick for a slot, suited to the occasion (null when nothing live fits). */
export function randomPick(slot: Slot, person: PersonLook, occasion: Occasion, cat: Catalogue, next: () => number): Pick | null {
  const mood = outfitMood(occasion, next);
  const item = drawItem(cat, slot, { person, occasion, mood, liveOnly: true }, next);
  if (!item || !itemLive(item)) return null;
  return dressItem(cat, item, drawPalette(cat, next, occasion), next, true);
}

/** The occasion templates' moods, re-exported for UIs that offer a mood picker. */
export const OCCASION_MOODS: Readonly<Record<Occasion, readonly Mood[]>> = Object.fromEntries(
  OCCASIONS.map((o) => [o, OCCASION_TEMPLATE[o].moods]),
) as Record<Occasion, readonly Mood[]>;
