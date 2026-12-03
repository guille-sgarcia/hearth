/** Tops: the seven v1 cuts (print as a variant), plus planned sleeve, neck, length and fit variants. */
import { PRINTS, type TopStyle } from "../../appearance";
import type { CatalogueItem, IconSpec, Mood, Occasion, VariantAxis } from "../types";
import { axis, channel, item, option } from "./types-helpers";

const PRINT_LABEL: Record<(typeof PRINTS)[number], string> = {
  none: "Plain", stripes: "Stripes", dots: "Dots", heart: "Heart", star: "Star",
};

/** The v1 print, shared by every top and the day dress. */
export const PRINT_AXIS: VariantAxis = axis("print", "Print", "none",
  PRINTS.map((p) => option(p, PRINT_LABEL[p], { print: p })));

const SLEEVE_AXIS: VariantAxis = axis("sleeve", "Sleeves", "std", [
  option("std", "As cut", {}),
  option("none", "Sleeveless", { topSleeve: "none" }, "planned"),
  option("cap", "Cap", { topSleeve: "cap" }, "planned"),
  option("short", "Short", { topSleeve: "short" }, "planned"),
  option("elbow", "Elbow", { topSleeve: "elbow" }, "planned"),
  option("three-quarter", "Three-quarter", { topSleeve: "three-quarter" }, "planned"),
  option("long", "Long", { topSleeve: "long" }, "planned"),
]);
const NECK_AXIS: VariantAxis = axis("neck", "Neckline", "std", [
  option("std", "As cut", {}),
  option("crew", "Round", { topNeck: "crew" }, "planned"),
  option("scoop", "Scoop", { topNeck: "scoop" }, "planned"),
  option("vee", "V", { topNeck: "vee" }, "planned"),
  option("deep-vee", "Deep V", { topNeck: "deep-vee" }, "planned"),
  option("boat", "Wide", { topNeck: "boat" }, "planned"),
  option("square", "Square", { topNeck: "square" }, "planned"),
  option("mock", "High", { topNeck: "mock" }, "planned"),
]);
const LENGTH_AXIS: VariantAxis = axis("length", "Length", "std", [
  option("std", "As cut", {}),
  option("crop", "Cropped", { topLength: "crop" }, "planned"),
  option("waist", "Waist", { topLength: "waist" }, "planned"),
  option("hip", "Hip", { topLength: "hip" }, "planned"),
  option("tunic", "Long line", { topLength: "tunic" }, "planned"),
]);
const FIT_AXIS: VariantAxis = axis("fit", "Fit", "std", [
  option("std", "As cut", {}),
  option("fitted", "Close", { topFit: "fitted" }, "planned"),
  option("regular", "Regular", { topFit: "regular" }, "planned"),
  option("loose", "Easy", { topFit: "loose" }, "planned"),
  option("oversized", "Roomy", { topFit: "oversized" }, "planned"),
]);

type TopRow = {
  style: Exclude<TopStyle, "dress">; label: string; occasions: readonly Occasion[]; moods: readonly Mood[];
  lean: CatalogueItem["lean"]; formality: CatalogueItem["formality"]; icon: IconSpec; words?: readonly string[];
  main: string; trim: string;
};

const ROWS: readonly TopRow[] = [
  { style: "tee", label: "Plain tee", occasions: ["everyday", "active", "sleep", "party"], moods: ["casual", "minimal", "sporty"],
    lean: "any", formality: 1, icon: { kind: "garment", shape: "tee", sleeve: 0.3 }, words: ["t-shirt", "shirt"], main: "#f4f1ec", trim: "#3b3f4a" },
  { style: "tank", label: "Vest top", occasions: ["everyday", "active", "sleep", "swim", "party"], moods: ["sporty", "casual", "bold"],
    lean: "any", formality: 0, icon: { kind: "garment", shape: "tank", sleeve: 0 }, words: ["sleeveless", "singlet"], main: "#1f1d22", trim: "#f4f1ec" },
  { style: "sweater", label: "Soft jumper", occasions: ["everyday"], moods: ["cosy", "classic", "casual"],
    lean: "any", formality: 1, icon: { kind: "garment", shape: "knit", sleeve: 1 }, words: ["sweater", "knit", "pullover"], main: "#8a7a66", trim: "#d9cdb8" },
  { style: "croptop", label: "Short top", occasions: ["everyday", "party", "active"], moods: ["bold", "sporty", "casual"],
    lean: "fem", formality: 1, icon: { kind: "garment", shape: "crop", sleeve: 0.2 }, words: ["crop", "cropped"], main: "#f2a7c0", trim: "#f4f1ec" },
  { style: "cardigan", label: "Open knit", occasions: ["everyday"], moods: ["cosy", "classic", "romantic", "boho"],
    lean: "any", formality: 2, icon: { kind: "garment", shape: "open", sleeve: 1 }, words: ["cardigan", "layer"], main: "#d9cdb8", trim: "#f4f1ec" },
  { style: "collar", label: "Button shirt", occasions: ["everyday", "formal", "party"], moods: ["smart", "classic", "minimal"],
    lean: "any", formality: 2, icon: { kind: "garment", shape: "shirt", sleeve: 1 }, words: ["collar", "shirt", "blouse"], main: "#9fb4c8", trim: "#f4f1ec" },
  { style: "hoodie", label: "Hooded top", occasions: ["everyday", "active"], moods: ["casual", "sporty", "utility"],
    lean: "any", formality: 0, icon: { kind: "garment", shape: "hood", sleeve: 1 }, words: ["hoodie", "hood"], main: "#4a5a7a", trim: "#f4f1ec" },
];

export const TOPS: readonly CatalogueItem[] = ROWS.map((r) => item({
  id: `top.${r.style}`, slot: "top", label: r.label, v1: true,
  occasions: r.occasions, moods: r.moods, lean: r.lean, formality: r.formality,
  facets: ["plain"], words: r.words,
  wear: { topStyle: r.style },
  channels: [
    channel("primary", "top", "Main", "cloth", r.main),
    channel("accent", "topAccent", "Trim", "cloth", r.trim),
  ],
  variants: [PRINT_AXIS, SLEEVE_AXIS, NECK_AXIS, LENGTH_AXIS, FIT_AXIS],
  clears: ["full"],
  icon: r.icon,
}));
