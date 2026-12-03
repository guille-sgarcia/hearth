/**
 * Tattoo designs: ten original procedural designs, placed by zone (the zone is where the person
 * wears it, not part of the item). All planned until the figure has tattoo projectors. The ink
 * channel fills the encoded `tattoos` key (encode.ts), not a plain colour key.
 */
import type { CatalogueItem, Mood } from "../types";
import { channel, none, planned } from "./types-helpers";

const ROWS: readonly (readonly [string, string, readonly Mood[]])[] = [
  ["wave", "Rolling wave", ["boho", "casual"]],
  ["fern", "Fern sprig", ["boho", "romantic"]],
  ["star-points", "Four-point star", ["minimal", "bold"]],
  ["moon", "Moon phases", ["boho", "minimal"]],
  ["crane", "Folded bird", ["classic", "minimal"]],
  ["dot-band", "Dot band", ["minimal", "utility"]],
  ["heart", "Open heart", ["romantic"]],
  ["peaks", "Mountain peaks", ["utility", "casual"]],
  ["bloom", "Bloom", ["romantic", "classic"]],
  ["knot", "Endless knot", ["bold", "classic"]],
];

export const TATTOOS: readonly CatalogueItem[] = [
  none("tattoo.none", "tattoo", "No tattoo"),
  ...ROWS.map(([id, label, moods]) => planned({
    id: `tattoo.${id}`, slot: "tattoo", label, moods, words: ["ink", "tattoo"],
    channels: [channel("ink", "tattoos", "Ink", "ink", "#1f1d22")],
    icon: { kind: "glyph", glyph: `tattoo-${id}` },
  })),
];
