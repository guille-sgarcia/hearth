/**
 * Repairing validator for saved looks. It never throws, always returns a complete LookV2 built
 * from fresh objects (no aliasing with the input), and lists what it had to repair. Running it
 * on its own output gives no issues (idempotent).
 */
import type { Frame } from "../appearance";
import { fallbackOutfit, plainLook } from "./migrate";
import { itemOf } from "./project";
import { SHAPE_KEYS, shapeDefault } from "./shape-keys";
import {
  ACCESSORY_SLOTS, DETAIL_SLOTS, GARMENT_SLOTS, MAKEUP_LAYERS, MAX_OUTFITS, MAX_TATTOOS, OCCASIONS, PIERCING_SLOTS, TATTOO_ZONES,
  isColor,
  type Catalogue, type ChannelId, type Layer, type LookV2, type Occasion, type Outfit, type PersonLook, type Pick, type Slot,
  type Tattoo, type Wearing,
} from "./types";

export type IssueCode =
  | "not-object" | "bad-version" | "shape-range" | "shape-missing" | "bad-colour" | "unknown-item" | "wrong-slot"
  | "variant-unknown" | "planned-item" | "full-with-separates" | "required-empty" | "occasion-empty"
  | "too-many-outfits" | "duplicate-outfit-id" | "too-many-tattoos" | "bad-wearing";
export type Issue = { path: string; code: IssueCode; detail?: string };

type Raw = Record<string, unknown>;

function obj(value: unknown): Raw | null {
  return value && typeof value === "object" && !Array.isArray(value) ? (value as Raw) : null;
}

function num01(value: unknown, fallback: number): number {
  return typeof value === "number" && Number.isFinite(value) ? Math.min(1, Math.max(0, value)) : fallback;
}

function seeded(seed: number): () => number {
  let s = seed >>> 0;
  return () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 4294967296;
  };
}

class Checker {
  issues: Issue[] = [];
  constructor(readonly cat: Catalogue) {}

  flag(path: string, code: IssueCode, detail?: string): void {
    this.issues.push(detail === undefined ? { path, code } : { path, code, detail });
  }

  colour(value: unknown, fallback: string, path: string): string {
    if (isColor(value)) return value;
    this.flag(path, "bad-colour", String(value));
    return fallback;
  }

  /** A clean copy of a pick for `slot`, or null when it cannot be kept. */
  pick(raw: unknown, slot: Slot, path: string): Pick | null {
    const src = obj(raw);
    if (!src || typeof src.id !== "string") {
      this.flag(path, "unknown-item", "not a pick");
      return null;
    }
    const item = itemOf(this.cat, src.id);
    if (!item) {
      this.flag(path, "unknown-item", src.id);
      return null;
    }
    if (item.slot !== slot) {
      this.flag(path, "wrong-slot", `${src.id} is ${item.slot}`);
      return null;
    }
    if (item.status !== "live") {
      this.flag(path, "planned-item", src.id);
      return null;
    }
    const out: Pick = { id: item.id };
    const c = obj(src.c);
    if (c) {
      const kept: Partial<Record<ChannelId, string>> = {};
      for (const [ch, hex] of Object.entries(c)) {
        if (!item.channels.some((x) => x.id === ch)) continue;   // a channel the item lost: drop quietly
        if (isColor(hex)) kept[ch as ChannelId] = hex;
        else this.flag(`${path}.c.${ch}`, "bad-colour", String(hex));
      }
      if (Object.keys(kept).length) out.c = kept;
    }
    const v = obj(src.v);
    if (v) {
      const kept: Record<string, string> = {};
      for (const [axisId, option] of Object.entries(v)) {
        const axis = item.variants?.find((a) => a.id === axisId);
        const opt = axis?.options.find((o) => o.id === option);
        if (!axis || !opt) {
          this.flag(`${path}.v.${axisId}`, "variant-unknown", String(option));
          continue;
        }
        if (opt.status === "planned") {
          this.flag(`${path}.v.${axisId}`, "planned-item", String(option));
          continue;
        }
        kept[axisId] = opt.id;
      }
      if (Object.keys(kept).length) out.v = kept;
    }
    return out;
  }

  layer(raw: unknown, slot: Slot, path: string): Layer | null {
    const p = this.pick(raw, slot, path);
    if (!p) return null;
    const amount = (raw as Raw).amount;
    if (typeof amount !== "number" || !Number.isFinite(amount) || amount < 0 || amount > 1) this.flag(`${path}.amount`, "shape-range", String(amount));
    return { ...p, amount: num01(amount, 0.5) };
  }

  tattoo(raw: unknown, path: string): Tattoo | null {
    const l = this.layer(raw, "tattoo", path);
    if (!l) return null;
    const src = raw as Raw;
    const range = (key: string, lo: number, hi: number, def: number): number => {
      const value = src[key];
      if (typeof value === "number" && Number.isFinite(value) && value >= lo && value <= hi) return value;
      this.flag(`${path}.${key}`, "shape-range", String(value));
      return typeof value === "number" && Number.isFinite(value) ? Math.min(hi, Math.max(lo, value)) : def;
    };
    const t: Tattoo = { ...l, scale: range("scale", 0.5, 1.5, 1), turn: range("turn", -1, 1, 0) };
    if (src.mirror === true) t.mirror = true;
    return t;
  }

  person(raw: unknown, base: PersonLook): PersonLook {
    const src = obj(raw);
    if (!src) {
      this.flag("person", "not-object");
      return structuredClone(base);
    }
    const frame: Frame = src.frame === "feminine" || src.frame === "masculine" ? src.frame : base.frame;
    if (frame !== src.frame) this.flag("person.frame", "not-object", String(src.frame));
    const wearPref = src.wearPref === "feminine" || src.wearPref === "masculine" || src.wearPref === "any" ? src.wearPref : frame;
    if (wearPref !== src.wearPref) this.flag("person.wearPref", "not-object", String(src.wearPref));

    const shapeSrc = obj(src.shape) ?? {};
    const shape = {} as PersonLook["shape"];
    for (const key of SHAPE_KEYS) {
      const value = shapeSrc[key];
      if (typeof value !== "number" || !Number.isFinite(value)) {
        this.flag(`person.shape.${key}`, "shape-missing");
        shape[key] = shapeDefault(key);
      } else if (value < 0 || value > 1) {
        this.flag(`person.shape.${key}`, "shape-range", String(value));
        shape[key] = Math.min(1, Math.max(0, value));
      } else shape[key] = value;
    }

    const skinSrc = obj(src.skin) ?? {};
    const shade = skinSrc.shade;
    if (typeof shade !== "number" || !(shade >= 0 && shade <= 1)) this.flag("person.skin.shade", "shape-range", String(shade));
    const skin = { tone: this.colour(skinSrc.tone, base.skin.tone, "person.skin.tone"), shade: num01(shade, 0.5) };

    const eyesSrc = obj(src.eyes) ?? {};
    const eyes: PersonLook["eyes"] = { iris: this.colour(eyesSrc.iris, base.eyes.iris, "person.eyes.iris") };
    if (eyesSrc.irisR !== undefined) {
      if (isColor(eyesSrc.irisR)) eyes.irisR = eyesSrc.irisR;
      else this.flag("person.eyes.irisR", "bad-colour", String(eyesSrc.irisR));
    }

    const hair = this.pick(src.hair, "hair", "person.hair") ?? structuredClone(base.hair);
    const hcSrc = obj(src.hairColor) ?? {};
    const hairColor: PersonLook["hairColor"] = { base: this.colour(hcSrc.base, base.hairColor.base, "person.hairColor.base") };
    if (hcSrc.tips !== undefined) {
      if (isColor(hcSrc.tips)) hairColor.tips = hcSrc.tips;
      else this.flag("person.hairColor.tips", "bad-colour", String(hcSrc.tips));
    }

    const browPick = this.pick(src.brows, "brows", "person.brows");
    const brows = browPick
      ? { ...browPick, follow: (src.brows as Raw).follow !== false }
      : structuredClone(base.brows);

    let facialHair: PersonLook["facialHair"] = null;
    if (src.facialHair !== null && src.facialHair !== undefined) {
      const p = this.pick(src.facialHair, "facialHair", "person.facialHair");
      if (p) facialHair = { ...p, follow: (src.facialHair as Raw).follow !== false };
    }

    const makeup: PersonLook["makeup"] = {};
    const mSrc = obj(src.makeup) ?? {};
    for (const layer of MAKEUP_LAYERS) {
      if (mSrc[layer] === undefined || mSrc[layer] === null) continue;
      const l = this.layer(mSrc[layer], layer, `person.makeup.${layer}`);
      if (l) makeup[layer] = l;
    }
    const details: PersonLook["details"] = {};
    const dSrc = obj(src.details) ?? {};
    for (const slot of DETAIL_SLOTS) {
      if (dSrc[slot] === undefined || dSrc[slot] === null) continue;
      const l = this.layer(dSrc[slot], slot, `person.details.${slot}`);
      if (l) details[slot] = l;
    }
    const tattoos: PersonLook["tattoos"] = {};
    const tSrc = obj(src.tattoos) ?? {};
    let count = 0;
    for (const zone of TATTOO_ZONES) {
      if (tSrc[zone] === undefined || tSrc[zone] === null) continue;
      if (count >= MAX_TATTOOS) {
        this.flag(`person.tattoos.${zone}`, "too-many-tattoos");
        continue;
      }
      const t = this.tattoo(tSrc[zone], `person.tattoos.${zone}`);
      if (t) {
        tattoos[zone] = t;
        count += 1;
      }
    }
    const piercings: PersonLook["piercings"] = {};
    const pSrc = obj(src.piercings) ?? {};
    for (const slot of PIERCING_SLOTS) {
      if (pSrc[slot] === undefined || pSrc[slot] === null) continue;
      const p = this.pick(pSrc[slot], slot, `person.piercings.${slot}`);
      if (p && !itemOf(this.cat, p.id)?.none) piercings[slot] = p;
    }
    return { frame, wearPref, shape, skin, eyes, hair, hairColor, brows, facialHair, makeup, details, tattoos, piercings };
  }

  outfit(raw: unknown, path: string, fill: Outfit): Outfit | null {
    const src = obj(raw);
    if (!src) {
      this.flag(path, "not-object");
      return null;
    }
    const out: Outfit = { id: typeof src.id === "string" && src.id ? src.id : "", wear: {}, acc: {} };
    if (typeof src.name === "string" && src.name.trim()) out.name = src.name.trim().slice(0, 40);
    const wSrc = obj(src.wear) ?? {};
    for (const slot of GARMENT_SLOTS) {
      if (wSrc[slot] === undefined || wSrc[slot] === null) continue;
      const p = this.pick(wSrc[slot], slot, `${path}.wear.${slot}`);
      if (p && !itemOf(this.cat, p.id)?.none) out.wear[slot] = p;
    }
    if (out.wear.full && (out.wear.top || out.wear.bottom)) {
      this.flag(`${path}.wear`, "full-with-separates");
      delete out.wear.top;
      delete out.wear.bottom;
    }
    if (!out.wear.full) {
      for (const slot of ["top", "bottom"] as const) {
        if (out.wear[slot]) continue;
        this.flag(`${path}.wear.${slot}`, "required-empty");
        const from = fill.wear[slot];
        if (from) out.wear[slot] = structuredClone(from);
        else if (fill.wear.full) {
          // the filler wears a full piece: take it whole
          delete out.wear.top;
          delete out.wear.bottom;
          out.wear.full = structuredClone(fill.wear.full);
          break;
        }
      }
    }
    if (!out.wear.shoes) {
      this.flag(`${path}.wear.shoes`, "required-empty");
      if (fill.wear.shoes) out.wear.shoes = structuredClone(fill.wear.shoes);
    }
    const aSrc = obj(src.acc) ?? {};
    for (const slot of ACCESSORY_SLOTS) {
      if (aSrc[slot] === undefined || aSrc[slot] === null) continue;
      const p = this.pick(aSrc[slot], slot, `${path}.acc.${slot}`);
      if (p && !itemOf(this.cat, p.id)?.none) out.acc[slot] = p;
    }
    if (src.hair !== undefined && src.hair !== null) {
      const p = this.pick(src.hair, "hair", `${path}.hair`);
      if (p) out.hair = p;
    }
    const mSrc = obj(src.makeup);
    if (mSrc) {
      const makeup: NonNullable<Outfit["makeup"]> = {};
      for (const layer of MAKEUP_LAYERS) {
        if (mSrc[layer] === undefined) continue;
        if (mSrc[layer] === null) {
          makeup[layer] = null;
          continue;
        }
        const l = this.layer(mSrc[layer], layer, `${path}.makeup.${layer}`);
        if (l) makeup[layer] = l;
      }
      if (Object.keys(makeup).length) out.makeup = makeup;
    }
    return out;
  }
}

function seedOf(text: string): number {
  let h = 2166136261;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 16777619);
  return h >>> 0;
}

/** Never throws, deep-copies. */
export function validateLook(raw: unknown, cat: Catalogue): { value: LookV2; issues: Issue[] } {
  const check = new Checker(cat);
  try {
    return { value: run(check, raw, cat), issues: check.issues };
  } catch (error) {
    // Defensive: anything unexpected (a getter that throws, a cyclic oddity) becomes a fresh look.
    check.flag("", "not-object", String(error));
    return { value: structuredClone(plainLook("feminine", cat)), issues: check.issues };
  }
}

function run(check: Checker, raw: unknown, cat: Catalogue): LookV2 {
  const src = obj(raw);
  if (!src) {
    check.flag("", "not-object");
    return structuredClone(plainLook("feminine", cat));
  }
  if (src.v !== 2) check.flag("v", "bad-version", String(src.v));
  const srcFrame = obj(src.person)?.frame === "masculine" ? "masculine" : "feminine";
  const base = plainLook(srcFrame, cat);
  const person = check.person(src.person, base.person);
  const outfitsSrc = obj(src.outfits) ?? {};
  if (!obj(src.outfits)) check.flag("outfits", "not-object");

  const outfits = {} as Record<Occasion, Outfit[]>;
  // everyday first: the other occasions refill from it
  const order: Occasion[] = ["everyday", ...OCCASIONS.filter((o) => o !== "everyday")];
  for (const occasion of order) {
    const list = Array.isArray(outfitsSrc[occasion]) ? (outfitsSrc[occasion] as unknown[]) : [];
    if (!Array.isArray(outfitsSrc[occasion])) check.flag(`outfits.${occasion}`, "occasion-empty");
    if (list.length > MAX_OUTFITS) check.flag(`outfits.${occasion}`, "too-many-outfits", String(list.length));
    const fill = occasion === "everyday" ? base.outfits.everyday[0] : outfits.everyday[0];
    const kept: Outfit[] = [];
    const ids = new Set<string>();
    for (let i = 0; i < list.length && kept.length < MAX_OUTFITS; i++) {
      const o = check.outfit(list[i], `outfits.${occasion}.${i}`, fill);
      if (!o) continue;
      if (!o.id || ids.has(o.id)) {
        check.flag(`outfits.${occasion}.${i}.id`, "duplicate-outfit-id", o.id);
        let n = kept.length + 1;
        while (ids.has(`${occasion}-${n}`) || list.some((x) => obj(x)?.id === `${occasion}-${n}`)) n += 1;
        o.id = `${occasion}-${n}`;
      }
      ids.add(o.id);
      kept.push(o);
    }
    if (kept.length === 0) {
      if (Array.isArray(outfitsSrc[occasion])) check.flag(`outfits.${occasion}`, "occasion-empty");
      kept.push(occasion === "everyday"
        ? structuredClone(fill)
        : fallbackOutfit(person, occasion, cat, seeded(seedOf(occasion)), `${occasion}-1`, outfits.everyday[0]));
    }
    outfits[occasion] = kept;
  }
  const rotate = src.rotate === "first" || src.rotate === "random" ? src.rotate : "random";
  if (rotate !== src.rotate) check.flag("rotate", "not-object", String(src.rotate));
  return { v: 2, person, outfits, rotate };
}

export function validateWearing(raw: unknown, look: LookV2): Wearing {
  const src = obj(raw);
  const occasion = src && typeof src.occasion === "string" && (OCCASIONS as readonly string[]).includes(src.occasion)
    ? (src.occasion as Occasion) : "everyday";
  const list = look.outfits[occasion];
  const outfit = src && typeof src.outfit === "string" && list.some((o) => o.id === src.outfit) ? src.outfit : list[0].id;
  return { occasion, outfit };
}
