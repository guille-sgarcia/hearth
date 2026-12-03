/**
 * Swatch sets: the colour rows an item channel offers. Colours are saved as hex on the pick, so
 * reordering or extending a set never changes a saved look. Families are computed, not typed.
 */
import { CLOTH_COLORS, EYE_COLORS, HAIR_COLORS, LIP_COLORS, SKIN_TONES } from "../../appearance";
import { familyOf } from "../colour";
import type { Hex, Swatch, SwatchSetId } from "../types";

const RAW: Record<SwatchSetId, readonly Hex[]> = {
  cloth: [
    ...CLOTH_COLORS,
    "#e8e2d6", "#3b3f4a", "#6b7f5a", "#a8574a", "#c9a46a", "#5a4a6a", "#2b2b30", "#b5534a", "#9fb4c8", "#e3c9c3",
  ],
  clothBright: [
    "#e83f3f", "#ff7a3d", "#ffc93d", "#7fd14a", "#1fb58f", "#2fa4e0", "#3d5ce8", "#8f4ae0", "#e04aa8", "#ff9ec4",
    "#f4f1ec", "#1f1d22",
  ],
  denim: ["#9fb4c8", "#6f8bab", "#4a6a8f", "#2f4a6f", "#1f2c44", "#3a3a40", "#1d1d22", "#e8e2d6"],
  leather: ["#1f1d22", "#3a2619", "#5a3a22", "#8a5a3a", "#b07a4a", "#c9a46a", "#7a2a2a", "#f4f1ec"],
  knit: ["#efe6d8", "#d9cdb8", "#c9d6e0", "#d8c9e0", "#e8c9cf", "#cfe0c9", "#f0e0b4", "#a8b4c0", "#8a7a66", "#4a5a7a"],
  metal: ["#d4b26a", "#e0c98a", "#c9ccd2", "#a7abb3", "#c98a6a", "#2a2a2e"],
  hair: [
    ...HAIR_COLORS,
    "#241a14", "#6b4428", "#a8743c", "#c98a4a", "#e8c98a", "#d8d4cc", "#6a3a7a", "#3f9a7a",
  ],
  eyes: [...EYE_COLORS, "#8a6a2a", "#2f5f8f", "#6a8f9a", "#4a5a3a", "#9a8a5a"],
  skin: [
    ...SKIN_TONES,
    "#f2cdb0", "#e8b894", "#d8a076", "#c2875a", "#a56d45", "#835233", "#5c3724", "#3a2418",
  ],
  lip: [...LIP_COLORS, "#c2525a", "#9a4a4a", "#d8a090", "#6a2a3a", "#e8907a", "#b04a7a"],
  shadow: ["#8a6a5a", "#c9a48a", "#6a5a7a", "#4a5a6a", "#5a6a4a", "#b08a6a", "#2a2a30", "#d8b0a8", "#3f6fb0", "#7a3a5a"],
  liner: ["#1f1d22", "#3a2619", "#2c3e6b", "#3f6a4a", "#5a3a6a", "#7f8e9c", "#a8323a", "#f4f1ec"],
  blush: ["#e8907a", "#d86a6a", "#e8a0a8", "#c9706a", "#b8615c", "#d8846a", "#a8505a"],
  nail: ["#f4e0d8", "#c8202c", "#a8323a", "#e06a8c", "#1f1d22", "#2c3e6b", "#3f8a5c", "#f0c94a", "#d4b26a", "#f4f1ec"],
  ink: ["#1f1d22", "#2c3e6b", "#3a2619", "#7a2a2a", "#3f6a4a", "#5a3a6a"],
  lens: ["#a8b8c8", "#3a3a40", "#6a4a2a", "#4a6a4a", "#c9a46a", "#e8a0a8"],
  paint: ["#f4f1ec", "#1f1d22", "#c8202c", "#f0c94a", "#2fa4e0", "#3f8a5c", "#8f4ae0", "#e04aa8"],
};

function build(id: SwatchSetId, list: readonly Hex[]): readonly Swatch[] {
  const seen = new Set<string>();
  const out: Swatch[] = [];
  for (const hex of list) {
    const h = hex.toLowerCase();
    if (seen.has(h)) continue;
    seen.add(h);
    out.push(Object.freeze({ key: `${id}-${out.length}`, hex: h, family: familyOf(h) }));
  }
  return Object.freeze(out);
}

export const SWATCHES: Readonly<Record<SwatchSetId, readonly Swatch[]>> = Object.freeze(
  Object.fromEntries((Object.keys(RAW) as SwatchSetId[]).map((id) => [id, build(id, RAW[id])])) as Record<SwatchSetId, readonly Swatch[]>,
);

/** Hair colours a randomizer treats as natural (the rest are fashion colours). */
export const NATURAL_HAIR: readonly Hex[] = [
  "#17120f", "#3a2619", "#5a3a22", "#8a5a2e", "#b5522a", "#d9a860", "#efe0b4", "#8c8c92",
  "#241a14", "#6b4428", "#a8743c", "#c98a4a", "#e8c98a", "#d8d4cc",
];
