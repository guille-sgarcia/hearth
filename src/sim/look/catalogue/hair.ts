/**
 * Hairstyles: the ten v1 styles, tagged by length, texture, tied and hat-safe. Colour lives on the
 * person (`hairColor`), so hair items have no channels and colour carries across styles.
 */
import type { HairStyle } from "../../appearance";
import type { CatalogueItem, Facet, Lean, Mood } from "../types";
import { item } from "./types-helpers";

type HairRow = { style: HairStyle; label: string; facets: readonly Facet[]; lean: Lean; moods: readonly Mood[]; words?: readonly string[] };

const ROWS: readonly HairRow[] = [
  { style: "long", label: "Long and loose", facets: ["long", "straight"], lean: "fem", moods: ["classic", "romantic", "minimal"], words: ["straight"] },
  { style: "waves", label: "Soft waves", facets: ["long", "wavy"], lean: "fem", moods: ["romantic", "boho"], words: ["wave"] },
  { style: "bob", label: "Rounded bob", facets: ["medium", "straight"], lean: "fem", moods: ["smart", "classic", "minimal"], words: ["chin length"] },
  { style: "pony", label: "High tail", facets: ["long", "straight", "tied", "hatSafe"], lean: "fem", moods: ["sporty", "casual"], words: ["ponytail", "tied up"] },
  { style: "tie", label: "Low knot", facets: ["medium", "straight", "tied", "hatSafe"], lean: "any", moods: ["minimal", "smart", "utility"], words: ["bun", "tied back"] },
  { style: "curls", label: "Springy curls", facets: ["medium", "curly"], lean: "any", moods: ["boho", "bold", "casual"], words: ["curl", "coils"] },
  { style: "crop", label: "Short crop", facets: ["short", "straight", "hatSafe"], lean: "masc", moods: ["casual", "minimal", "sporty"], words: ["short back"] },
  { style: "sidepart", label: "Side parting", facets: ["short", "straight", "hatSafe"], lean: "masc", moods: ["smart", "classic"], words: ["parted", "combed"] },
  { style: "buzz", label: "Close clip", facets: ["short", "hatSafe"], lean: "masc", moods: ["sporty", "utility", "minimal"], words: ["buzz", "clipper"] },
  { style: "bald", label: "Shaved head", facets: ["short", "hatSafe"], lean: "masc", moods: ["minimal", "bold"], words: ["bald", "no hair"] },
];

export const HAIR: readonly CatalogueItem[] = ROWS.map((r) => item({
  id: `hair.${r.style}`, slot: "hair", label: r.label, v1: true,
  occasions: "all", moods: r.moods, facets: r.facets, lean: r.lean, formality: 1, words: r.words,
  wear: { hair: r.style },
  icon: { kind: "hair", style: r.style },
}));
