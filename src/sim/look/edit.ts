/**
 * Immutable look edits with structural sharing: an edit returns a new LookV2 that shares every
 * untouched branch with the old one, or the very same object when the edit changes nothing or is
 * refused (removing the last outfit, a sixth outfit, taking off required pieces, an item in the
 * wrong slot...). Inputs are never written.
 *
 * Invariants kept: every shape value in [0, 1]; each occasion holds MIN..MAX_OUTFITS outfits with
 * unique ids; an outfit wears (top and bottom) or full, never both, and always shoes; at most
 * MAX_TATTOOS tattoos; "none" items are stored as absence.
 *
 * Touched convention (frame edit): a session marks an occasion as touched by putting
 * "outfits.<occasion>" or any "outfits.<occasion>.<...>" path in the set; a frame change re-runs
 * the default outfits only for occasions that are not touched.
 */
import type { Frame } from "../appearance";
import { defaultOutfit } from "./defaults";
import { fallbackOutfit, plainLook } from "./migrate";
import { itemOf } from "./project";
import { BODY_KEYS, FACE_KEYS, SHAPE_DEF, SHAPE_KEYS, shapeDefault, type ShapeGroup, type ShapeKey } from "./shape-keys";
import { validateLook } from "./validate";
import {
  ACCESSORY_SLOTS, DETAIL_SLOTS, GARMENT_SLOTS, MAKEUP_LAYERS, MAX_OUTFITS, MAX_TATTOOS, MIN_OUTFITS, OCCASIONS, PIERCING_SLOTS,
  isColor,
  type AccessorySlot, type Catalogue, type CatalogueItem, type ChannelId, type DetailSlot, type GarmentSlot, type Hex, type Layer,
  type LookV2, type MakeupLayer, type Occasion, type Outfit, type PersonLook, type Pick, type PiercingSlot, type ShapePatch,
  type Slot, type StyledLook, type Tattoo, type TattooZone, type Wearing,
} from "./types";

export type SlotAddress = { slot: Slot; scope: "person" | Wearing };

export type LookEdit =
  | { k: "shape"; key: ShapeKey; value: number }
  | { k: "shapes"; patch: ShapePatch; reset?: "body" | "face" | ShapeGroup }
  | { k: "frame"; frame: Frame; touched: ReadonlySet<string> }
  | { k: "wearPref"; pref: PersonLook["wearPref"] }
  | { k: "skin"; tone?: Hex; shade?: number }
  | { k: "eyes"; iris?: Hex; irisR?: Hex | null }
  | { k: "hair"; scope: "person" | Wearing; pick: Pick | null /* null clears an outfit override */ }
  | { k: "hairColor"; base?: Hex; tips?: Hex | null }
  | { k: "brows"; pick?: Pick; follow?: boolean }
  | { k: "facialHair"; pick: (Pick & { follow: boolean }) | null }
  | { k: "makeup"; scope: "person" | Wearing; layer: MakeupLayer; value: Layer | null }
  | { k: "detail"; slot: DetailSlot; value: Layer | null }
  | { k: "tattoo"; zone: TattooZone; value: Tattoo | null }
  | { k: "piercing"; slot: PiercingSlot; pick: Pick | null }
  | { k: "wear"; at: Wearing; slot: GarmentSlot; pick: Pick | null; remembered?: Partial<Record<GarmentSlot, Pick>> }
  | { k: "acc"; at: Wearing; slot: AccessorySlot; pick: Pick | null; everywhere?: boolean }
  | { k: "colour"; at: SlotAddress; channel: ChannelId; hex: Hex }
  | { k: "variant"; at: SlotAddress; axis: string; option: string }
  | { k: "amount"; at: SlotAddress; amount: number }
  | { k: "outfitAdd"; occasion: Occasion; from: "copy" | "default"; source?: string; next: () => number }
  | { k: "outfitRemove"; occasion: Occasion; id: string }
  | { k: "outfitMove"; occasion: Occasion; id: string; to: number }
  | { k: "outfitRename"; occasion: Occasion; id: string; name: string }
  | { k: "outfitPut"; occasion: Occasion; outfit: Omit<Outfit, "id">; replace?: string }   // library / copy to occasion
  | { k: "styled"; styled: StyledLook; where: Wearing | "all" }
  | { k: "replace"; look: LookV2 };                                                       // randomize, library person

// ── helpers ─────────────────────────────────────────────────────────────────

const clamp01 = (v: number): number => (Number.isFinite(v) ? Math.min(1, Math.max(0, v)) : 0);
const GARMENTS: ReadonlySet<string> = new Set(GARMENT_SLOTS);
const ACCESSORIES: ReadonlySet<string> = new Set(ACCESSORY_SLOTS);
const PIERCINGS: ReadonlySet<string> = new Set(PIERCING_SLOTS);
const MAKEUP: ReadonlySet<string> = new Set(MAKEUP_LAYERS);
const DETAILS: ReadonlySet<string> = new Set(DETAIL_SLOTS);

function person(look: LookV2, patch: Partial<PersonLook>): LookV2 {
  return { ...look, person: { ...look.person, ...patch } };
}

function isOccasion(value: unknown): value is Occasion {
  return typeof value === "string" && (OCCASIONS as readonly string[]).includes(value);
}

/** Replace one outfit (by address). `fn` returning the same outfit means no change. */
function mapOutfit(look: LookV2, at: Wearing, fn: (o: Outfit) => Outfit): LookV2 {
  if (!at || !isOccasion(at.occasion)) return look;
  const list = look.outfits[at.occasion];
  const i = list.findIndex((o) => o.id === at.outfit);
  if (i < 0) return look;
  const next = fn(list[i]);
  if (next === list[i]) return look;
  const copy = list.slice();
  copy[i] = next;
  return { ...look, outfits: { ...look.outfits, [at.occasion]: copy } };
}

function setList(look: LookV2, occasion: Occasion, list: Outfit[]): LookV2 {
  return { ...look, outfits: { ...look.outfits, [occasion]: list } };
}

/** A valid item for `slot`, or undefined. */
function itemIn(cat: Catalogue, pick: Pick | null | undefined, slot: Slot): CatalogueItem | undefined {
  if (!pick) return undefined;
  const item = itemOf(cat, pick.id);
  return item && item.slot === slot ? item : undefined;
}

function clonePick<T extends Pick>(pick: T): T {
  return structuredClone(pick);
}

function freshId(list: readonly Outfit[], occasion: Occasion): string {
  const used = new Set(list.map((o) => o.id));
  let n = 1;
  while (used.has(`${occasion}-${n}`)) n += 1;
  return `${occasion}-${n}`;
}

function seeded(text: string): () => number {
  let s = 2166136261;
  for (let i = 0; i < text.length; i++) s = Math.imul(s ^ text.charCodeAt(i), 16777619);
  s >>>= 0;
  return () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 4294967296;
  };
}

/** The catalogue's default outfit for an occasion, else the v1-piece fallback. */
function defaultFor(p: PersonLook, occasion: Occasion, cat: Catalogue, next: () => number, id: string, everyday?: Outfit): Outfit {
  try {
    const made = defaultOutfit(p, occasion, cat, next, id);
    if (made && made.wear && made.wear.shoes) return { ...made, id };
  } catch {
    // defaults.ts not implemented yet (WP2): fall through
  }
  return fallbackOutfit(p, occasion, cat, next, id, everyday);
}

/** Separates to put back when a full piece comes off: remembered, else the person's plain default. */
function separates(look: LookV2, cat: Catalogue, remembered?: Partial<Record<GarmentSlot, Pick>>): { top: Pick; bottom: Pick } {
  const plain = plainLook(look.person.frame, cat).outfits.everyday[0].wear;
  const top = itemIn(cat, remembered?.top, "top") ? remembered!.top! : plain.top!;
  const bottom = itemIn(cat, remembered?.bottom, "bottom") ? remembered!.bottom! : plain.bottom!;
  return { top: clonePick(top), bottom: clonePick(bottom) };
}

// ── garment and accessory rules ─────────────────────────────────────────────

function wearEdit(look: LookV2, o: Outfit, slot: GarmentSlot, pick: Pick | null, cat: Catalogue, remembered?: Partial<Record<GarmentSlot, Pick>>): Outfit {
  let item: CatalogueItem | undefined;
  if (pick) {
    item = itemIn(cat, pick, slot);
    if (!item) return o;                         // unknown item or wrong slot: refused
    if (item.none) pick = null;
  }
  const wear = { ...o.wear };
  if (!pick) {
    if (!wear[slot]) return o;
    if (slot === "shoes") return o;              // required
    if ((slot === "top" || slot === "bottom") && !wear.full) return o;   // required without a full piece
    delete wear[slot];
    if (slot === "full") Object.assign(wear, separates(look, cat, remembered));
    return { ...o, wear };
  }
  wear[slot] = clonePick(pick);
  if (slot === "full") {
    delete wear.top;
    delete wear.bottom;
  } else if ((slot === "top" || slot === "bottom") && wear.full) {
    delete wear.full;
    const other = slot === "top" ? "bottom" : "top";
    if (!wear[other]) wear[other] = separates(look, cat, remembered)[other];
  }
  const acc = { ...o.acc };
  let accChanged = false;
  for (const clear of item!.clears ?? []) {
    if (clear === slot) continue;
    if (GARMENTS.has(clear)) {
      const c = clear as GarmentSlot;
      if (c === "shoes") continue;
      if ((c === "top" || c === "bottom") && !wear.full) continue;
      delete wear[c];
      if (c === "full" && !(wear.top && wear.bottom)) Object.assign(wear, { ...separates(look, cat, remembered), ...pickPair(wear) });
    } else if (ACCESSORIES.has(clear) && acc[clear as AccessorySlot]) {
      delete acc[clear as AccessorySlot];
      accChanged = true;
    }
  }
  return accChanged ? { ...o, wear, acc } : { ...o, wear };
}

function pickPair(wear: Outfit["wear"]): Partial<Record<"top" | "bottom", Pick>> {
  const out: Partial<Record<"top" | "bottom", Pick>> = {};
  if (wear.top) out.top = wear.top;
  if (wear.bottom) out.bottom = wear.bottom;
  return out;
}

function accEdit(o: Outfit, slot: AccessorySlot, pick: Pick | null): Outfit {
  if (!pick) {
    if (!o.acc[slot]) return o;
    const acc = { ...o.acc };
    delete acc[slot];
    return { ...o, acc };
  }
  return { ...o, acc: { ...o.acc, [slot]: clonePick(pick) } };
}

// ── addressed picks (colour, variant, amount) ───────────────────────────────

type PickFn = (pick: Pick, item: CatalogueItem) => Pick | null;

function atAddress(look: LookV2, at: SlotAddress, cat: Catalogue, fn: PickFn): LookV2 {
  const { slot, scope } = at;
  const p = look.person;
  const apply = <T extends Pick>(pick: T | null | undefined): T | null => {
    if (!pick) return null;
    const item = itemIn(cat, pick, slot);
    if (!item) return null;
    const out = fn(pick, item);
    return out ? (out as T) : null;
  };
  if (GARMENTS.has(slot) || ACCESSORIES.has(slot)) {
    if (scope === "person") return look;
    return mapOutfit(look, scope, (o) => {
      if (GARMENTS.has(slot)) {
        const next = apply(o.wear[slot as GarmentSlot]);
        return next ? { ...o, wear: { ...o.wear, [slot]: next } } : o;
      }
      const next = apply(o.acc[slot as AccessorySlot]);
      return next ? { ...o, acc: { ...o.acc, [slot]: next } } : o;
    });
  }
  if (PIERCINGS.has(slot)) {
    const next = apply(p.piercings[slot as PiercingSlot]);
    return next ? person(look, { piercings: { ...p.piercings, [slot]: next } }) : look;
  }
  if (DETAILS.has(slot)) {
    const next = apply(p.details[slot as DetailSlot]);
    return next ? person(look, { details: { ...p.details, [slot]: next } }) : look;
  }
  if (slot === "brows") {
    const next = apply(p.brows);
    return next ? person(look, { brows: next }) : look;
  }
  if (slot === "facialHair") {
    const next = apply(p.facialHair);
    return next ? person(look, { facialHair: next }) : look;
  }
  if (slot === "hair") {
    if (scope === "person") {
      const next = apply(p.hair);
      return next ? person(look, { hair: next }) : look;
    }
    return mapOutfit(look, scope, (o) => {
      const next = apply(o.hair ?? p.hair);
      return next ? { ...o, hair: next } : o;
    });
  }
  if (MAKEUP.has(slot)) {
    const layer = slot as MakeupLayer;
    if (scope === "person") {
      const next = apply(p.makeup[layer]);
      return next ? person(look, { makeup: { ...p.makeup, [layer]: next } }) : look;
    }
    return mapOutfit(look, scope, (o) => {
      const own = o.makeup?.[layer];
      const next = apply(own === undefined ? p.makeup[layer] : own);
      return next ? { ...o, makeup: { ...o.makeup, [layer]: next } } : o;
    });
  }
  return look;   // "tattoo" has no zone in a SlotAddress: tattoos are edited whole with { k: "tattoo" }
}

// ── the edit ────────────────────────────────────────────────────────────────

/** Pure; enforces every invariant. */
export function editLook(look: LookV2, e: LookEdit, cat: Catalogue): LookV2 {
  const p = look.person;
  switch (e.k) {
    case "shape": {
      if (!SHAPE_DEF.has(e.key)) return look;
      const value = clamp01(e.value);
      if (p.shape[e.key] === value) return look;
      return person(look, { shape: { ...p.shape, [e.key]: value } });
    }
    case "shapes": {
      const base = e.reset ? resetScope(look, e.reset) : look;
      const shape = { ...base.person.shape };
      for (const [key, value] of Object.entries(e.patch)) {
        if (SHAPE_DEF.has(key as ShapeKey) && typeof value === "number") shape[key as ShapeKey] = clamp01(value);
      }
      return person(base, { shape });
    }
    case "frame": {
      if (e.frame !== "feminine" && e.frame !== "masculine") return look;
      if (p.frame === e.frame) return look;
      const wearPref = p.wearPref === p.frame ? e.frame : p.wearPref;
      let next = person(look, { frame: e.frame, wearPref });
      const touched = (occasion: Occasion): boolean => {
        // (The creator's session names an outfit change "occasion:<o>"; "outfits.<o>…" is the path form.)
        for (const t of e.touched) if (t === `occasion:${occasion}` || t === `outfits.${occasion}` || t.startsWith(`outfits.${occasion}.`)) return true;
        return false;
      };
      const outfits = { ...next.outfits };
      for (const occasion of OCCASIONS) {
        if (touched(occasion)) continue;
        const rng = seeded(`${e.frame}:${occasion}`);
        outfits[occasion] = outfits[occasion].map((o) => {
          const made = defaultFor(next.person, occasion, cat, rng, o.id, outfits.everyday[0]);
          return o.name ? { ...made, name: o.name } : made;
        });
      }
      next = { ...next, outfits };
      return next;
    }
    case "wearPref":
      if (e.pref !== "feminine" && e.pref !== "masculine" && e.pref !== "any") return look;
      return p.wearPref === e.pref ? look : person(look, { wearPref: e.pref });
    case "skin": {
      const skin = { ...p.skin };
      if (e.tone !== undefined && isColor(e.tone)) skin.tone = e.tone;
      if (e.shade !== undefined) skin.shade = clamp01(e.shade);
      return skin.tone === p.skin.tone && skin.shade === p.skin.shade ? look : person(look, { skin });
    }
    case "eyes": {
      const eyes = { ...p.eyes };
      if (e.iris !== undefined && isColor(e.iris)) eyes.iris = e.iris;
      if (e.irisR === null) delete eyes.irisR;
      else if (e.irisR !== undefined && isColor(e.irisR)) eyes.irisR = e.irisR;
      return person(look, { eyes });
    }
    case "hair": {
      if (e.scope === "person") {
        if (!e.pick || !itemIn(cat, e.pick, "hair")) return look;
        return person(look, { hair: clonePick(e.pick) });
      }
      if (e.pick && !itemIn(cat, e.pick, "hair")) return look;
      return mapOutfit(look, e.scope, (o) => {
        if (!e.pick) {
          if (!o.hair) return o;
          const copy = { ...o };
          delete copy.hair;
          return copy;
        }
        return { ...o, hair: clonePick(e.pick) };
      });
    }
    case "hairColor": {
      const hairColor = { ...p.hairColor };
      if (e.base !== undefined && isColor(e.base)) hairColor.base = e.base;
      if (e.tips === null) delete hairColor.tips;
      else if (e.tips !== undefined && isColor(e.tips)) hairColor.tips = e.tips;
      return person(look, { hairColor });
    }
    case "brows": {
      if (e.pick && !itemIn(cat, e.pick, "brows")) return look;
      const brows = { ...(e.pick ? clonePick(e.pick) : p.brows), follow: e.follow ?? p.brows.follow };
      return person(look, { brows });
    }
    case "facialHair": {
      if (!e.pick) return p.facialHair ? person(look, { facialHair: null }) : look;
      const item = itemIn(cat, e.pick, "facialHair");
      if (!item) return look;
      return person(look, { facialHair: item.none ? null : { ...clonePick(e.pick), follow: e.pick.follow !== false } });
    }
    case "makeup": {
      if (e.value && !itemIn(cat, e.value, e.layer)) return look;
      const value = e.value ? { ...clonePick(e.value), amount: clamp01(e.value.amount) } : null;
      if (e.scope === "person") {
        const makeup = { ...p.makeup };
        if (value) makeup[e.layer] = value;
        else delete makeup[e.layer];
        return person(look, { makeup });
      }
      return mapOutfit(look, e.scope, (o) => ({ ...o, makeup: { ...o.makeup, [e.layer]: value } }));
    }
    case "detail": {
      const details = { ...p.details };
      if (e.value) {
        const item = itemIn(cat, e.value, e.slot);
        if (!item) return look;
        if (item.none) delete details[e.slot];
        else details[e.slot] = { ...clonePick(e.value), amount: clamp01(e.value.amount) };
      } else delete details[e.slot];
      return person(look, { details });
    }
    case "tattoo": {
      const tattoos = { ...p.tattoos };
      if (e.value) {
        if (!itemIn(cat, e.value, "tattoo")) return look;
        if (!tattoos[e.zone] && Object.keys(tattoos).length >= MAX_TATTOOS) return look;   // projector budget
        const t = clonePick(e.value);
        tattoos[e.zone] = {
          ...t, amount: clamp01(t.amount),
          scale: Number.isFinite(t.scale) ? Math.min(1.5, Math.max(0.5, t.scale)) : 1,
          turn: Number.isFinite(t.turn) ? Math.min(1, Math.max(-1, t.turn)) : 0,
        };
      } else delete tattoos[e.zone];
      return person(look, { tattoos });
    }
    case "piercing": {
      const piercings = { ...p.piercings };
      if (e.pick) {
        const item = itemIn(cat, e.pick, e.slot);
        if (!item) return look;
        if (item.none) delete piercings[e.slot];
        else piercings[e.slot] = clonePick(e.pick);
      } else delete piercings[e.slot];
      return person(look, { piercings });
    }
    case "wear":
      return mapOutfit(look, e.at, (o) => wearEdit(look, o, e.slot, e.pick, cat, e.remembered));
    case "acc": {
      let pick = e.pick;
      if (pick) {
        const item = itemIn(cat, pick, e.slot);
        if (!item) return look;
        if (item.none) pick = null;
      }
      if (!e.everywhere) return mapOutfit(look, e.at, (o) => accEdit(o, e.slot, pick));
      const outfits = { ...look.outfits };
      for (const occasion of OCCASIONS) outfits[occasion] = outfits[occasion].map((o) => accEdit(o, e.slot, pick));
      return { ...look, outfits };
    }
    case "colour":
      if (!isColor(e.hex)) return look;
      return atAddress(look, e.at, cat, (pick, item) =>
        item.channels.some((c) => c.id === e.channel) ? { ...pick, c: { ...pick.c, [e.channel]: e.hex } } : null);
    case "variant":
      return atAddress(look, e.at, cat, (pick, item) => {
        const axis = item.variants?.find((a) => a.id === e.axis);
        if (!axis || !axis.options.some((o) => o.id === e.option)) return null;
        return { ...pick, v: { ...pick.v, [e.axis]: e.option } };
      });
    case "amount":
      return atAddress(look, e.at, cat, (pick) =>
        "amount" in pick ? { ...pick, amount: clamp01(e.amount) } as Pick : null);
    case "outfitAdd": {
      if (!isOccasion(e.occasion)) return look;
      const list = look.outfits[e.occasion];
      if (list.length >= MAX_OUTFITS) return look;
      const id = freshId(list, e.occasion);
      let made: Outfit;
      if (e.from === "copy") {
        const src = list.find((o) => o.id === e.source) ?? list[0];
        made = { ...structuredClone(src), id };
        delete made.name;
      } else made = defaultFor(p, e.occasion, cat, e.next, id, look.outfits.everyday[0]);
      return setList(look, e.occasion, [...list, made]);
    }
    case "outfitRemove": {
      if (!isOccasion(e.occasion)) return look;
      const list = look.outfits[e.occasion];
      if (list.length <= MIN_OUTFITS || !list.some((o) => o.id === e.id)) return look;
      return setList(look, e.occasion, list.filter((o) => o.id !== e.id));
    }
    case "outfitMove": {
      if (!isOccasion(e.occasion)) return look;
      const list = look.outfits[e.occasion];
      const from = list.findIndex((o) => o.id === e.id);
      if (from < 0) return look;
      const to = Math.min(list.length - 1, Math.max(0, Math.round(e.to)));
      if (to === from) return look;
      const copy = list.slice();
      const [moved] = copy.splice(from, 1);
      copy.splice(to, 0, moved);
      return setList(look, e.occasion, copy);
    }
    case "outfitRename": {
      const name = typeof e.name === "string" ? e.name.trim().slice(0, 40) : "";
      return mapOutfit(look, { occasion: e.occasion, outfit: e.id }, (o) => {
        if ((o.name ?? "") === name) return o;
        const copy = { ...o };
        if (name) copy.name = name;
        else delete copy.name;
        return copy;
      });
    }
    case "outfitPut": {
      if (!isOccasion(e.occasion)) return look;
      const list = look.outfits[e.occasion];
      const i = e.replace === undefined ? -1 : list.findIndex((o) => o.id === e.replace);
      if (e.replace !== undefined && i < 0) return look;
      if (i < 0 && list.length >= MAX_OUTFITS) return look;
      const copy = list.slice();
      if (i >= 0) copy[i] = { ...structuredClone(e.outfit), id: list[i].id };
      else copy.push({ ...structuredClone(e.outfit), id: freshId(list, e.occasion) });
      return repaired(setList(look, e.occasion, copy), cat);
    }
    case "styled": {
      const s = e.styled;
      const patch: Partial<PersonLook> = {};
      if (s.hair) patch.hair = clonePick(s.hair);
      if (s.hairColor) patch.hairColor = structuredClone(s.hairColor);
      if (s.facialHair !== undefined) patch.facialHair = s.facialHair ? structuredClone(s.facialHair) : null;
      if (s.makeup) patch.makeup = structuredClone(s.makeup);
      const outfits = { ...look.outfits };
      if (e.where === "all") {
        for (const occasion of OCCASIONS) {
          const o = s.outfits[occasion];
          if (!o) continue;
          const copy = outfits[occasion].slice();
          copy[0] = { ...structuredClone(o), id: copy[0].id };
          outfits[occasion] = copy;
        }
      } else {
        const at = e.where;
        const o = s.outfits[at.occasion] ?? s.outfits.everyday;
        if (o && isOccasion(at.occasion)) {
          const list = outfits[at.occasion];
          const i = Math.max(0, list.findIndex((x) => x.id === at.outfit));
          const copy = list.slice();
          copy[i] = { ...structuredClone(o), id: list[i].id };
          outfits[at.occasion] = copy;
        }
      }
      return repaired({ ...look, person: { ...p, ...patch }, outfits }, cat);
    }
    case "replace":
      return repaired(e.look, cat);
  }
  return look;
}

/** Data from outside (library, styled looks, randomize) goes through the repairing validator. */
function repaired(look: LookV2, cat: Catalogue): LookV2 {
  return validateLook(look, cat).value;
}

export function resetScope(look: LookV2, scope: "body" | "face" | ShapeGroup): LookV2 {
  const keys: readonly ShapeKey[] = scope === "body" ? BODY_KEYS : scope === "face" ? FACE_KEYS : SHAPE_KEYS.filter((k) => SHAPE_DEF.get(k)?.group === scope);
  const shape = { ...look.person.shape };
  let changed = false;
  for (const key of keys) {
    const def = shapeDefault(key);
    if (shape[key] !== def) {
      shape[key] = def;
      changed = true;
    }
  }
  return changed ? person(look, { shape }) : look;
}
