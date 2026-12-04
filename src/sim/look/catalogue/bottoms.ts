/** Bottoms: the six v1 cuts, plus planned length and cut variants. */
import type { BottomStyle } from "../../appearance";
import type { CatalogueItem, IconSpec, Mood, Occasion, SwatchSetId, VariantAxis } from "../types";
import { axis, channel, item, option } from "./types-helpers";

const LENGTH_AXIS: VariantAxis = axis("length", "Length", "std", [
  option("std", "As cut", {}),
  option("micro", "Very short", { bottomLength: "micro" }, "planned"),
  option("short", "Short", { bottomLength: "short" }, "planned"),
  option("bermuda", "Knee", { bottomLength: "bermuda" }, "planned"),
  option("capri", "Calf", { bottomLength: "capri" }, "planned"),
  option("full", "Ankle", { bottomLength: "full" }, "planned"),
]);
const CUT_AXIS: VariantAxis = axis("cut", "Cut", "std", [
  option("std", "As cut", {}),
  option("skinny", "Narrow", { bottomCut: "skinny" }, "planned"),
  option("straight", "Straight", { bottomCut: "straight" }, "planned"),
  option("wide", "Wide", { bottomCut: "wide" }, "planned"),
  option("flare", "Flared", { bottomCut: "flare" }, "planned"),
]);

type BottomRow = {
  style: BottomStyle; label: string; occasions: readonly Occasion[]; moods: readonly Mood[];
  lean: CatalogueItem["lean"]; formality: CatalogueItem["formality"]; icon: IconSpec; words?: readonly string[];
  swatches: SwatchSetId; main: string; legs: boolean;
};

const ROWS: readonly BottomRow[] = [
  { style: "jeans", label: "Denim jeans", occasions: ["everyday", "party"], moods: ["casual", "utility", "classic"],
    lean: "any", formality: 1, icon: { kind: "garment", shape: "jeans", length: 1 }, words: ["denim", "trousers"], swatches: "denim", main: "#4a6a8f", legs: true },
  { style: "trousers", label: "Pressed trousers", occasions: ["everyday", "formal", "party"], moods: ["smart", "classic", "minimal"],
    lean: "any", formality: 2, icon: { kind: "garment", shape: "trousers", length: 1 }, words: ["pants", "slacks"], swatches: "cloth", main: "#2b2b30", legs: true },
  { style: "leggings", label: "Stretch leggings", occasions: ["everyday", "active", "sleep"], moods: ["sporty", "casual"],
    lean: "fem", formality: 0, icon: { kind: "garment", shape: "leggings", length: 1 }, words: ["yoga"], swatches: "cloth", main: "#1f1d22", legs: true },
  { style: "shorts", label: "Shorts", occasions: ["everyday", "active", "sleep", "swim"], moods: ["casual", "sporty", "utility"],
    lean: "any", formality: 0, icon: { kind: "garment", shape: "shorts", length: 0.3 }, words: ["short"], swatches: "cloth", main: "#8a7a66", legs: false },
  { style: "mini", label: "Short skirt", occasions: ["everyday", "party"], moods: ["bold", "romantic", "casual"],
    lean: "fem", formality: 1, icon: { kind: "garment", shape: "mini", length: 0.3 }, words: ["mini", "skirt"], swatches: "cloth", main: "#1f1d22", legs: false },
  { style: "skirt", label: "Long skirt", occasions: ["everyday", "formal", "party"], moods: ["romantic", "classic", "boho"],
    lean: "fem", formality: 2, icon: { kind: "garment", shape: "skirt", length: 0.8 }, words: ["midi", "maxi"], swatches: "cloth", main: "#7a5a9a", legs: false },
];

export const BOTTOMS: readonly CatalogueItem[] = ROWS.map((r) => item({
  id: `bottom.${r.style}`, slot: "bottom", label: r.label, v1: true,
  occasions: r.occasions, moods: r.moods, lean: r.lean, formality: r.formality,
  facets: ["plain"], words: r.words,
  wear: { bottomStyle: r.style },
  channels: [channel("primary", "bottom", "Main", r.swatches, r.main)],
  variants: r.legs ? [LENGTH_AXIS, CUT_AXIS] : [LENGTH_AXIS],
  clears: ["full"],
  icon: r.icon,
}));
