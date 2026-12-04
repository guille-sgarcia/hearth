/**
 * A small catalogue for WP1's look tests: a handful of items exercising channels, variants,
 * clears, hats with compact hair, sided jewellery, a planned item and the tattoo/detail slots.
 * v1 pieces resolve through the bridge in project.ts, so the fixture does not repeat them.
 */
import { makeCatalogue } from "../src/sim/look/catalogue";
import type { CatalogueItem, Swatch, SwatchSetId } from "../src/sim/look/types";
import { SWATCH_SETS } from "../src/sim/look/types";

const base = { status: "live" as const, occasions: "all" as const, moods: [], lean: "any" as const, formality: 1 as const, icon: { kind: "glyph" as const, glyph: "x" } };

export const FIXTURE_ITEMS: CatalogueItem[] = [
  {
    ...base, id: "top.fixture-tee", slot: "top", label: "Fixture tee", wear: { topStyle: "tee" },
    channels: [{ id: "primary", key: "top", label: "Main", swatches: "cloth", default: "#111111" },
      { id: "accent", key: "topAccent", label: "Trim", swatches: "cloth", default: "#222222" }],
    variants: [
      { id: "print", label: "Print", default: "none", options: [{ id: "none", label: "Plain", wear: { print: "none" } }, { id: "dots", label: "Dots", wear: { print: "dots" } }] },
      { id: "sleeve", label: "Sleeves", default: "std", options: [{ id: "std", label: "Short", wear: {} }, { id: "long", label: "Long", status: "planned", wear: { topSleeve: "long" } }] },
    ],
    clears: ["full", "belt"],
  },
  {
    ...base, id: "full.fixture-gown", slot: "full", label: "Fixture gown", wear: { topStyle: "dress", bottomStyle: "leggings" },
    channels: [{ id: "primary", key: "top", label: "Main", swatches: "cloth", default: "#333333" }], clears: ["top", "bottom"],
  },
  {
    ...base, id: "hat.fixture-knit", slot: "hat", label: "Fixture knit", wear: { hat: "knit" }, hatHair: "compact",
    channels: [{ id: "primary", key: "hatColor", label: "Main", swatches: "knit", default: "#444444" }],
  },
  { ...base, id: "hat.none", slot: "hat", label: "No hat", wear: {}, channels: [], none: true },
  {
    ...base, id: "ear.fixture-drop", slot: "earL", label: "Drop", wear: { earL: "drop" },
    channels: [{ id: "metal", key: "earLColor", label: "Metal", swatches: "metal", default: "#c9ccd2" }],
  },
  { ...base, id: "pierce.fixture-stud", slot: "noseL", label: "Stud", status: "planned", wear: { noseL: "stud" }, channels: [] },
  {
    ...base, id: "tattoo.fixture-rose", slot: "tattoo", label: "Rose", wear: {},
    channels: [{ id: "ink", key: "faceArtColor", label: "Ink", swatches: "ink", default: "#1a1a1a" }],
  },
  {
    ...base, id: "detail.fixture-mole", slot: "moles", label: "Moles", wear: {},
    channels: [{ id: "primary", key: "faceArtColor", label: "Colour", swatches: "skin", default: "#3a2a20" }],
  },
  { ...base, id: "makeup.fixture-shadow", slot: "shadow", label: "Wash", wear: { shadowStyle: "wash" }, channels: [{ id: "primary", key: "shadowColor", label: "Colour", swatches: "shadow", default: "#8a6a5a" }] },
  // a broken recipe that tries to write a shape key: the projection must ignore it
  { ...base, id: "belt.fixture-wide", slot: "belt", label: "Wide", wear: { belt: "black", weight: 0.99 } as CatalogueItem["wear"], channels: [] },
];

const SETS = Object.fromEntries(SWATCH_SETS.map((id) => [id, [] as readonly Swatch[]])) as Record<SwatchSetId, readonly Swatch[]>;

export const FIXTURE = makeCatalogue(FIXTURE_ITEMS, SETS);

/** A deterministic next() for tests. */
export function seq(seed: number): () => number {
  let s = seed >>> 0 || 1;
  return () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 4294967296;
  };
}
