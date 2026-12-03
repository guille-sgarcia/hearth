/**
 * Piercings, by slot. Person-owned: worn in every outfit. All live (src/view/figure/wear draws
 * them); each slot has a "none" tile. Sided slots are written for the left and mirrored.
 */
import type { CatalogueItem } from "../types";
import { bothSides, channel, item, none } from "./types-helpers";

const faceMetal = channel("metal", "facePierceColor", "Metal", "metal", "#c9ccd2");
const earMetal = channel("metal", "earUpColor", "Metal", "metal", "#c9ccd2");

const UPPER_EAR: readonly CatalogueItem[] = bothSides([
  none("earup.none", "earUpL", "Nothing up top"),
  item({ id: "earup.helix", slot: "earUpL", label: "Rim ring", moods: ["bold", "boho"], words: ["piercing", "cartilage"],
    wear: { earUpL: "helix" }, channels: [earMetal], icon: { kind: "glyph", glyph: "earup-helix" } }),
  item({ id: "earup.cuff", slot: "earUpL", label: "Clip cuff", moods: ["bold", "minimal"], words: ["piercing", "cuff"],
    wear: { earUpL: "cuff" }, channels: [earMetal], icon: { kind: "glyph", glyph: "earup-cuff" } }),
  item({ id: "earup.tragus", slot: "earUpL", label: "Inner stud", moods: ["minimal"], words: ["piercing"],
    wear: { earUpL: "tragus" }, channels: [earMetal], icon: { kind: "glyph", glyph: "earup-tragus" } }),
]);

const NOSE: readonly CatalogueItem[] = bothSides([
  none("pierce.none-nose", "noseL", "No nose piercing"),
  item({ id: "pierce.nose-stud", slot: "noseL", label: "Side stud", moods: ["minimal", "boho"], words: ["piercing", "nose"],
    wear: { noseL: "stud" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-stud" } }),
  item({ id: "pierce.nose-ring", slot: "noseL", label: "Side ring", moods: ["bold", "boho"], words: ["piercing", "nose"],
    wear: { noseL: "ring" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-ring" } }),
]);

const BROW: readonly CatalogueItem[] = bothSides([
  none("pierce.none-brow", "browL", "No brow piercing"),
  item({ id: "pierce.brow-bar", slot: "browL", label: "Brow bar", moods: ["bold"], words: ["piercing", "eyebrow"],
    wear: { browPierceL: "stud" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-bar" } }),
  item({ id: "pierce.brow-ring", slot: "browL", label: "Brow ring", moods: ["bold"], words: ["piercing", "eyebrow"],
    wear: { browPierceL: "ring" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-ring" } }),
]);

const CENTRE: readonly CatalogueItem[] = [
  none("pierce.none-septum", "septum", "No septum piercing"),
  item({ id: "pierce.septum-ring", slot: "septum", label: "Centre ring", moods: ["bold", "boho"], words: ["piercing", "nose", "septum"],
    wear: { septum: "ring" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-ring" } }),
  item({ id: "pierce.septum-stud", slot: "septum", label: "Centre bead", moods: ["minimal"], words: ["piercing", "nose", "septum"],
    wear: { septum: "stud" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-stud" } }),
  none("pierce.none-lip", "lip", "No lip piercing"),
  item({ id: "pierce.lip-stud", slot: "lip", label: "Lip bead", moods: ["minimal", "bold"], words: ["piercing", "lip"],
    wear: { lipPierce: "stud" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-stud" } }),
  item({ id: "pierce.lip-ring", slot: "lip", label: "Lip ring", moods: ["bold"], words: ["piercing", "lip"],
    wear: { lipPierce: "ring" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-ring" } }),
  item({ id: "pierce.lip-side", slot: "lip", label: "Corner ring", moods: ["bold", "boho"], words: ["piercing", "lip"],
    wear: { lipPierce: "side" }, channels: [faceMetal], icon: { kind: "glyph", glyph: "pierce-ring" } }),
];

export const PIERCINGS: readonly CatalogueItem[] = [...UPPER_EAR, ...NOSE, ...BROW, ...CENTRE];
