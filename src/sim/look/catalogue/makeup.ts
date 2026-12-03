/**
 * Makeup layers. A layer's `amount` fills its amount key (blush → `blush`, liner → `liner`,
 * lips → `lipTint`, shadow → `shadowAmount`, paint → `faceArtAmount`, contour → `contour`).
 * Every layer is live (the figure paints it over the skin) except nails, which are planned.
 */
import type { CatalogueItem, MakeupLayer } from "../types";
import { axis, channel, item, none, option, planned } from "./types-helpers";

/** The flat amount key each makeup layer fills (nails have no amount key: their amount is ignored). */
export const MAKEUP_AMOUNT_KEY = {
  shadow: "shadowAmount", liner: "liner", blush: "blush", lips: "lipTint", contour: "contour", paint: "faceArtAmount", nails: null,
} as const satisfies Record<MakeupLayer, string | null>;

const SHADOW_ROWS = [
  ["wash", "Lid wash", ["minimal", "casual"]], ["crease", "Crease line", ["classic", "smart"]],
  ["halo", "Halo glow", ["romantic", "bold"]], ["smoky", "Smoulder", ["bold", "romantic"]], ["cut", "Sharp cut", ["bold"]],
] as const;
const LINER_ROWS = [
  ["tight", "Lash line", ["minimal"]], ["wing", "Flick", ["bold", "romantic", "classic"]],
  ["graphic", "Bold shape", ["bold"]], ["lower", "Under line", ["boho", "bold"]],
] as const;
const ART_ROWS = [
  ["stripes", "Cheek stripes"], ["dots", "Dot trail"], ["stars", "Tiny stars"], ["band", "Eye band"], ["freckle-paint", "Painted freckles"],
] as const;

const fem = "fem" as const;

export const MAKEUP: readonly CatalogueItem[] = [
  none("makeup.none-shadow", "shadow", "No lid colour"),
  ...SHADOW_ROWS.map(([id, label, moods]) => item({
    id: `makeup.shadow-${id}`, slot: "shadow", label, moods, lean: fem, words: ["eyeshadow", "lid"],
    wear: { shadowStyle: id }, channels: [channel("primary", "shadowColor", "Colour", "shadow", "#8a6a5a")],
    icon: { kind: "glyph", glyph: `shadow-${id}` },
  })),

  none("makeup.none-liner", "liner", "No liner"),
  // Today's liner: the classic line, amount only.
  item({ id: "makeup.liner", slot: "liner", label: "Soft liner", moods: ["classic", "minimal"], lean: fem, words: ["eyeliner", "kohl"],
    channels: [channel("primary", "linerColor", "Colour", "liner", "#1f1d22")], icon: { kind: "glyph", glyph: "liner-classic" } }),
  ...LINER_ROWS.map(([id, label, moods]) => item({
    id: `makeup.liner-${id}`, slot: "liner", label, moods, lean: fem, words: ["eyeliner"],
    wear: { linerStyle: id }, channels: [channel("primary", "linerColor", "Colour", "liner", "#1f1d22")],
    icon: { kind: "glyph", glyph: `liner-${id}` },
  })),

  none("makeup.none-blush", "blush", "No blush"),
  item({ id: "makeup.blush", slot: "blush", label: "Cheek flush", moods: ["romantic", "casual"], lean: fem, words: ["blusher", "rouge"],
    channels: [channel("primary", "blushColor", "Colour", "blush", "#e8907a")], icon: { kind: "glyph", glyph: "blush" } }),

  none("makeup.none-lips", "lips", "Bare lips"),
  item({ id: "makeup.lips", slot: "lips", label: "Lip colour", moods: ["classic", "romantic", "bold"], lean: fem, words: ["lipstick", "tint"],
    channels: [channel("primary", "lipColor", "Colour", "lip", "#c2525a")],
    variants: [axis("finish", "Finish", "satin", [
      option("satin", "Soft sheen", {}),
      option("sheer", "Sheer", { lipFinish: "sheer" }),
      option("matte", "Flat", { lipFinish: "matte" }),
      option("gloss", "Shine", { lipFinish: "gloss" }),
    ])],
    icon: { kind: "glyph", glyph: "lips" } }),

  none("makeup.none-contour", "contour", "No contour"),
  item({ id: "makeup.contour", slot: "contour", label: "Soft sculpt", moods: ["smart", "bold"], lean: fem, words: ["contour", "bronzer"],
    icon: { kind: "glyph", glyph: "contour" } }),

  none("makeup.none-paint", "paint", "No face art"),
  ...ART_ROWS.map(([id, label]) => item({
    id: `makeup.paint-${id === "freckle-paint" ? "freckles" : id}`, slot: "paint", label, moods: ["bold", "boho"], words: ["face paint", "art"],
    wear: { faceArt: id }, channels: [channel("primary", "faceArtColor", "Colour", "paint", "#f4f1ec")],
    icon: { kind: "glyph", glyph: `paint-${id}` },
  })),

  none("makeup.none-nails", "nails", "Bare nails"),
  planned({ id: "makeup.nails", slot: "nails", label: "Painted nails", moods: ["romantic", "bold", "smart"], words: ["polish", "manicure"],
    channels: [channel("primary", "nailColor", "Colour", "nail", "#c8202c")],
    variants: [
      axis("finish", "Finish", "gloss", [
        option("gloss", "Shine", { nailFinish: "gloss" }), option("sheer", "Sheer", { nailFinish: "sheer" }), option("matte", "Flat", { nailFinish: "matte" }),
      ]),
      axis("toes", "Toes too", "no", [option("no", "Hands only", { nailToes: 0 }), option("yes", "Hands and toes", { nailToes: 1 })]),
    ],
    icon: { kind: "glyph", glyph: "nails" } }),
];
