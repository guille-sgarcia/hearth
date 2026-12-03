/**
 * Full-body pieces. The v1 "dress" top becomes the day dress, which keeps the v1 under-layer
 * exactly (a variant over every v1 bottom). The gown, the sleep set and the swimsuit are drawn
 * with the cuts the figure has (a dress over a long slip; a tee over long legs; a vest over
 * shorts, one colour); the all-in-one is still planned.
 */
import { BOTTOM_STYLES, type BottomStyle } from "../../appearance";
import type { CatalogueItem } from "../types";
import { axis, channel, item, option, planned } from "./types-helpers";
import { PRINT_AXIS } from "./tops";

const UNDER_LABEL: Record<BottomStyle, string> = {
  jeans: "Over jeans", trousers: "Over trousers", leggings: "Leggings", shorts: "Shorts", mini: "Short slip", skirt: "Long slip",
};

export const FULL: readonly CatalogueItem[] = [
  item({
    id: "full.day-dress", slot: "full", label: "Day dress", v1: true,
    occasions: ["everyday", "formal", "party"], moods: ["romantic", "smart", "boho"], lean: "fem", formality: 2,
    facets: ["plain"], words: ["dress", "frock"],
    wear: { topStyle: "dress" },
    channels: [
      channel("primary", "top", "Main", "cloth", "#b5534a"),
      channel("accent", "topAccent", "Trim", "cloth", "#f4f1ec"),
      channel("under", "bottom", "Under", "cloth", "#2b2b30"),
    ],
    variants: [
      axis("under", "Underneath", "leggings", BOTTOM_STYLES.map((b) => option(b, UNDER_LABEL[b], { bottomStyle: b }))),
      PRINT_AXIS,
    ],
    clears: ["top", "bottom"], icon: { kind: "garment", shape: "dress", length: 0.7 },
  }),
  planned({
    id: "full.jumpsuit", slot: "full", label: "All-in-one", occasions: ["everyday", "party"], moods: ["utility", "bold", "minimal"],
    lean: "any", formality: 1, words: ["jumpsuit", "overall"], wear: { topStyle: "tee", bottomStyle: "trousers" },
    channels: [channel("primary", "top", "Main", "cloth", "#3f8a5c"), channel("under", "bottom", "Legs", "cloth", "#3f8a5c")],
    clears: ["top", "bottom"], icon: { kind: "garment", shape: "dress", length: 1 },
  }),
  item({
    id: "full.gown", slot: "full", label: "Evening gown", occasions: ["formal", "party"], moods: ["romantic", "smart"],
    lean: "fem", formality: 3, words: ["gown", "long dress"], wear: { topStyle: "dress", bottomStyle: "skirt" },
    channels: [channel("primary", "top", "Main", "cloth", "#2c3e6b"), channel("under", "bottom", "Skirt", "cloth", "#2c3e6b")],
    clears: ["top", "bottom"], icon: { kind: "garment", shape: "dress", length: 1 },
  }),
  item({
    id: "full.sleep-set", slot: "full", label: "Sleep set", occasions: ["sleep"], moods: ["cosy", "minimal"],
    lean: "any", formality: 0, words: ["pyjamas", "nightwear"], wear: { topStyle: "tee", bottomStyle: "trousers" },
    channels: [channel("primary", "top", "Main", "knit", "#c9d6e0"), channel("under", "bottom", "Legs", "knit", "#c9d6e0")],
    clears: ["top", "bottom"], icon: { kind: "garment", shape: "tee", sleeve: 1, length: 1 },
  }),
  item({
    id: "full.swimsuit", slot: "full", label: "One-piece swimsuit", occasions: ["swim"], moods: ["sporty", "bold"],
    lean: "fem", formality: 0, words: ["swimsuit", "bathing"], wear: { topStyle: "tank", bottomStyle: "shorts" },
    channels: [channel("primary", "top", "Main", "clothBright", "#2fa4e0"), channel("under", "bottom", "Lower", "clothBright", "#2fa4e0")],
    clears: ["top", "bottom"], icon: { kind: "garment", shape: "tank", length: 0.3 },
  }),
];
