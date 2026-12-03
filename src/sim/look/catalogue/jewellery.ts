/**
 * Jewellery by slot: necklaces, earrings (left and right are separate slots), wrists, rings, belt.
 * Necklaces, earrings (each ear on its own) and the belt are live; wrists and rings are planned.
 * Sided items are written once for the left slot and mirrored by `bothSides`.
 */
import type { CatalogueItem, Mood } from "../types";
import { axis, bothSides, channel, item, none, option, planned } from "./types-helpers";

const neckMetal = channel("metal", "necklaceColor", "Metal", "metal", "#d4b26a");
const earMetal = channel("metal", "earLColor", "Metal", "metal", "#d4b26a");
const wristMetal = channel("metal", "wristLColor", "Metal", "metal", "#d4b26a");
const ringMetal = channel("metal", "ringColor", "Metal", "metal", "#d4b26a");

const NECK: readonly CatalogueItem[] = [
  none("neck.none", "neck", "No necklace"),
  item({ id: "neck.chain", slot: "neck", label: "Fine chain", v1: true, moods: ["minimal", "classic", "casual"], formality: 1,
    words: ["necklace"], wear: { necklace: "chain" }, channels: [neckMetal], icon: { kind: "glyph", glyph: "neck-chain" } }),
  item({ id: "neck.pendant", slot: "neck", label: "Drop pendant", v1: true, moods: ["romantic", "boho", "classic"], lean: "fem", formality: 2,
    words: ["necklace", "charm"], wear: { necklace: "pendant" }, channels: [neckMetal], icon: { kind: "glyph", glyph: "neck-pendant" } }),
  item({ id: "neck.pearls", slot: "neck", label: "Bead string", v1: true, moods: ["classic", "smart", "romantic"], lean: "fem", formality: 3,
    words: ["necklace", "pearls"], wear: { necklace: "pearls" }, channels: [neckMetal], icon: { kind: "glyph", glyph: "neck-pearls" } }),
];

const EAR_ROWS: readonly (readonly [string, string, readonly Mood[], 0 | 1 | 2 | 3])[] = [
  ["drop", "Long drop", ["romantic", "smart"], 2],
  ["huggie", "Small ring", ["minimal", "casual"], 1],
  ["chain", "Ear chain", ["bold", "boho"], 2],
];

const EARS: readonly CatalogueItem[] = bothSides([
  none("ear.none", "earL", "No earring"),
  item({ id: "ear.stud", slot: "earL", label: "Round stud", v1: true, moods: ["minimal", "classic", "casual"], formality: 2,
    words: ["earring", "studs"], wear: { earL: "stud" }, channels: [earMetal], icon: { kind: "glyph", glyph: "ear-stud" } }),
  item({ id: "ear.hoop", slot: "earL", label: "Open hoop", v1: true, moods: ["bold", "boho", "casual"], lean: "fem", formality: 1,
    words: ["earring", "hoops"], wear: { earL: "hoop" }, channels: [earMetal], icon: { kind: "glyph", glyph: "ear-hoop" } }),
  ...EAR_ROWS.map(([id, label, moods, formality]) => item({
    id: `ear.${id}`, slot: "earL", label, moods, formality, lean: id === "drop" ? "fem" : "any", words: ["earring"],
    wear: { earL: id as "drop" | "huggie" | "chain" }, channels: [earMetal], icon: { kind: "glyph", glyph: `ear-${id}` },
  })),
]);

const WRIST_ROWS = [
  ["bangle", "Plain bangle", ["classic", "boho"], "fem"],
  ["cuff", "Wide cuff", ["bold", "boho"], "any"],
  ["beads", "Bead bracelet", ["boho", "casual"], "any"],
  ["watch-round", "Round watch", ["classic", "smart"], "any"],
  ["watch-square", "Square watch", ["smart", "utility", "sporty"], "any"],
] as const;

const WRISTS: readonly CatalogueItem[] = bothSides([
  none("wrist.none", "wristL", "Bare wrist"),
  ...WRIST_ROWS.map(([id, label, moods, lean]) => planned({
    id: `wrist.${id}`, slot: "wristL", label, moods, lean, formality: id.startsWith("watch") ? 2 : 1,
    words: id.startsWith("watch") ? ["watch", "timepiece"] : ["bracelet"],
    wear: { wristL: id }, channels: [wristMetal], icon: { kind: "glyph", glyph: `wrist-${id}` },
  })),
]);

const RINGS: readonly CatalogueItem[] = bothSides([
  none("ring.none", "ringL", "No ring"),
  planned({ id: "ring.band", slot: "ringL", label: "Plain band", moods: ["minimal", "classic"], formality: 2, words: ["ring"],
    wear: { ringL: "band" }, channels: [ringMetal], icon: { kind: "glyph", glyph: "ring-band" } }),
  planned({ id: "ring.gem", slot: "ringL", label: "Stone ring", moods: ["romantic", "smart", "bold"], lean: "fem", formality: 3, words: ["ring", "gem"],
    wear: { ringL: "gem" }, channels: [ringMetal], icon: { kind: "glyph", glyph: "ring-gem" } }),
]);

const BELT: readonly CatalogueItem[] = [
  none("belt.none", "belt", "No belt"),
  // The v1 belt is an enum, not a colour: its colours are variant options, so the round trip is exact.
  item({ id: "belt.plain", slot: "belt", label: "Plain belt", v1: true, moods: ["classic", "utility", "smart"], formality: 2, words: ["waist"],
    wear: {},
    variants: [axis("colour", "Colour", "brown", [
      option("brown", "Tan", { belt: "brown" }), option("black", "Black", { belt: "black" }),
      option("white", "White", { belt: "white" }), option("pink", "Pink", { belt: "pink" }),
    ])],
    icon: { kind: "glyph", glyph: "belt" } }),
];

export const JEWELLERY: readonly CatalogueItem[] = [...NECK, ...EARS, ...WRISTS, ...RINGS, ...BELT];
