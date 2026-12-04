/** Brows and painted facial hair, all live (src/view/figure/facepaint.ts paints them). */
import type { CatalogueItem } from "../types";
import { channel, item, none } from "./types-helpers";

const BROW_ROWS = [
  ["straight", "Level brow"], ["arched", "Lifted arch"], ["angled", "Peaked brow"],
  ["thin", "Fine line"], ["full", "Bushy brow"], ["none", "Bare brow"],
] as const;

const BEARD_ROWS = [
  ["stubble", "Shadow", ["casual", "utility"]],
  ["moustache", "Top lip", ["classic", "bold"]],
  ["goatee", "Chin tuft", ["bold", "boho"]],
  ["strap", "Jaw line", ["smart", "minimal"]],
  ["sideburns", "Long sideburns", ["boho", "classic"]],
  ["short", "Short beard", ["casual", "classic"]],
  ["full", "Full beard", ["boho", "utility"]],
] as const;

const browColour = channel("primary", "browColor", "Colour", "hair", "#3a2619");
const beardColour = channel("primary", "beardColor", "Colour", "hair", "#3a2619");

export const FACE: readonly CatalogueItem[] = [
  // The natural brow is today's brow: it writes nothing, so it renders exactly as now.
  item({ id: "brow.natural", slot: "brows", label: "Natural brow", moods: ["minimal", "classic"], words: ["eyebrow"],
    channels: [browColour], icon: { kind: "glyph", glyph: "brow-natural" } }),
  ...BROW_ROWS.map(([id, label]) => item({
    id: `brow.${id === "none" ? "bare" : id}`, slot: "brows", label, words: ["eyebrow"], moods: id === "full" ? ["bold", "boho"] : ["smart", "minimal"],
    wear: { browShape: id }, channels: id === "none" ? [] : [browColour], icon: { kind: "glyph", glyph: `brow-${id}` },
  })),
  none("beard.none", "facialHair", "Clean shaven", { kind: "glyph", glyph: "beard-none" }),
  ...BEARD_ROWS.map(([id, label, moods]) => item({
    id: `beard.${id}`, slot: "facialHair", label, moods, lean: "masc", words: ["facial hair", "beard"],
    wear: { facialHair: id }, channels: [beardColour], icon: { kind: "glyph", glyph: `beard-${id}` },
  })),
];
