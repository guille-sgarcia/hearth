/** Hats and glasses. Glasses are live (src/view/figure/wear/glasses.ts); hats are planned until the figure draws them. */
import type { CatalogueItem, Occasion } from "../types";
import { channel, item, none, planned } from "./types-helpers";

const OUT: readonly Occasion[] = ["everyday", "active", "party"];

const frameColour = channel("primary", "glassesColor", "Frame", "leather", "#1f1d22");
const lens = channel("lens", "lensTint", "Lens", "lens", "#a8b8c8");

export const HEADWEAR: readonly CatalogueItem[] = [
  none("hat.none", "hat", "No hat"),
  planned({ id: "hat.knit", slot: "hat", label: "Knit beanie", occasions: ["everyday", "active"], moods: ["cosy", "casual", "utility"],
    formality: 0, words: ["beanie", "hat"], hatHair: "compact", wear: { hat: "knit" },
    channels: [channel("primary", "hatColor", "Main", "knit", "#4a5a7a"), channel("accent", "hatAccent", "Band", "knit", "#f4f1ec")],
    icon: { kind: "glyph", glyph: "hat-knit" } }),
  planned({ id: "hat.cap", slot: "hat", label: "Peak cap", occasions: OUT, moods: ["sporty", "casual"],
    formality: 0, words: ["cap", "hat"], hatHair: "compact", wear: { hat: "cap" },
    channels: [channel("primary", "hatColor", "Main", "cloth", "#2c3e6b"), channel("accent", "hatAccent", "Peak", "cloth", "#f4f1ec")],
    icon: { kind: "glyph", glyph: "hat-cap" } }),
  planned({ id: "hat.brim", slot: "hat", label: "Wide brim", occasions: ["everyday", "formal", "party", "swim"], moods: ["boho", "romantic", "classic"],
    formality: 2, words: ["sun hat", "hat"], hatHair: "keep", wear: { hat: "brim" },
    channels: [channel("primary", "hatColor", "Main", "cloth", "#d9cdb8"), channel("accent", "hatAccent", "Band", "cloth", "#1f1d22")],
    icon: { kind: "glyph", glyph: "hat-brim" } }),

  none("glasses.none", "glasses", "No glasses"),
  item({ id: "glasses.round", slot: "glasses", label: "Round frames", moods: ["boho", "classic"], words: ["specs", "spectacles"],
    wear: { glasses: "round" }, channels: [frameColour, lens], icon: { kind: "glyph", glyph: "glasses-round" } }),
  item({ id: "glasses.rect", slot: "glasses", label: "Square frames", moods: ["smart", "minimal", "utility"], words: ["specs", "spectacles"],
    wear: { glasses: "rect" }, channels: [frameColour, lens], icon: { kind: "glyph", glyph: "glasses-rect" } }),
  item({ id: "glasses.cat", slot: "glasses", label: "Upswept frames", moods: ["romantic", "bold"], lean: "fem", words: ["specs", "spectacles"],
    wear: { glasses: "cat" }, channels: [frameColour, lens], icon: { kind: "glyph", glyph: "glasses-cat" } }),
  item({ id: "glasses.aviator", slot: "glasses", label: "Teardrop shades", moods: ["bold", "sporty"], words: ["sunglasses", "shades"],
    wear: { glasses: "aviator" }, channels: [channel("primary", "glassesColor", "Frame", "metal", "#d4b26a"), { ...lens, default: "#3a3a40" }],
    icon: { kind: "glyph", glyph: "glasses-aviator" } }),
];
