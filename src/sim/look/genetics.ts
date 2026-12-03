/**
 * A possible child of two people: shapes blend with a little noise, skin mixes between the two,
 * eyes and hair come from one parent or the other. Clothes are drawn fresh for the child's frame.
 * (Later feature; the creator's genetics grid is not built yet.)
 */
import type { Frame } from "../appearance";
import { mix } from "./colour";
import { chance, defaultOutfits, defaultPerson, oneOf } from "./defaults";
import { gauss } from "./random";
import { SHAPE_KEYS, SHAPE_DEF, UNIPOLAR, type ShapeKey } from "./shape-keys";
import type { Catalogue, LookV2, PersonLook } from "./types";

const clamp = (v: number, lo: number, hi: number): number => Math.min(hi, Math.max(lo, v));

export function childOf(a: PersonLook, b: PersonLook, cat: Catalogue, next: () => number, frame?: Frame): LookV2 {
  const f: Frame = frame ?? (next() < 0.5 ? "feminine" : "masculine");
  const person: PersonLook = defaultPerson(f);
  const shape = { ...person.shape };
  for (const key of SHAPE_KEYS as readonly ShapeKey[]) {
    const t = next();
    const base = a.shape[key] * t + b.shape[key] * (1 - t);
    const spread = (SHAPE_DEF.get(key)?.spread ?? 0.08) * 0.5;
    shape[key] = UNIPOLAR.has(key) ? clamp(base, 0, 1) : clamp(base + gauss(next) * spread, 0.05, 0.95);
  }
  person.shape = shape;
  person.skin = { tone: mix(a.skin.tone, b.skin.tone, 0.25 + next() * 0.5), shade: 0.5 };
  person.eyes = { iris: oneOf(next, [a.eyes.iris, b.eyes.iris]) };
  const hairFrom = chance(next, 0.5) ? a : b;
  person.hairColor = { base: hairFrom.hairColor.base };
  const style = oneOf(next, [a.hair, b.hair]);
  if (cat.byId.get(style.id)?.slot === "hair") person.hair = { id: style.id };
  return { v: 2, person, outfits: defaultOutfits(person, cat, next), rotate: "random" };
}
