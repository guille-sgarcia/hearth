/**
 * What the figure can draw today. This is the only place a render key or a fast-path stage
 * becomes live (WP5 owns it); the creator hides items and sliders that are not live.
 *
 * Live now:
 * - today's flat Appearance keys, plus `earL`/`earR`, which are live through wornLook's earrings
 *   shim (both ears equal and stud or hoop ⇒ v1 `earrings`);
 * - every new shape key the figure has targets for (`src/view/figure/human.ts`, SLIDER_TARGETS:
 *   the already-baked face rows and the tier A and B bake). Tier C keys (neck length, arm length,
 *   bust firmness) wait for their bake;
 * - jewellery, piercings and glasses (`src/view/figure/wear`), and the face's painting: brows, painted
 *   facial hair and makeup.
 *
 * Not yet: wrists, rings, hats, nails, tattoos, marks, skin shade, the eye's second colour,
 * and the garment variants.
 */
import { V1_KEYS } from "./render";
import type { RenderKey, RenderLook } from "./render";
import type { KeyStage } from "./stages";
import { SHAPE_DEFS, type ShapeKey } from "./shape-keys";
import type { CatalogueItem, Channel, VariantOption } from "./types";

/** Render keys the figure draws. Grows as the figure learns keys. */
export const LIVE_KEYS: ReadonlySet<RenderKey> = new Set<RenderKey>([
  ...V1_KEYS,
  "earL", "earR",
  // Jewellery and piercings (src/view/figure/wear): each ear on its own, metals, the upper ear and the face.
  "earLColor", "earRColor", "necklaceColor", "earUpL", "earUpR", "earUpColor",
  "noseL", "noseR", "septum", "browPierceL", "browPierceR", "lipPierce", "facePierceColor",
  "glasses", "glassesColor", "lensTint", "lensShade",
  // The face's painting (src/view/figure/facepaint.ts): brow shapes and colour, painted facial hair,
  // and makeup in its own colours (eyeshadow, liner styles and colour, blush colour, lip finish,
  // face art, contour).
  "browShape", "browColor", "facialHair", "beardColor",
  "shadowStyle", "shadowColor", "shadowAmount", "linerStyle", "linerColor", "blushColor", "lipFinish",
  "faceArt", "faceArtColor", "faceArtAmount", "contour",
  // Hats (game/src/People/Hat.cs).
  "hat", "hatColor", "hatAccent",
  ...SHAPE_DEFS.filter((def) => def.tier === "rows" || def.tier === "A" || def.tier === "B").map((def) => def.key),
]);

/**
 * Stages the figure can redraw fast enough for hover previews and live scrubbing (see PREVIEWABLE).
 * Cloth colours (`Figure.recolor`) and jewellery and piercings (`Figure.dress`) have one.
 */
export const LIVE_FAST: ReadonlySet<KeyStage> = new Set<KeyStage>(["colour", "jewel"]);

function wearLive(wear: Partial<RenderLook>): boolean {
  for (const key of Object.keys(wear) as RenderKey[]) if (!LIVE_KEYS.has(key)) return false;
  return true;
}

/** A variant option is live when it is not planned and every key it writes is live. */
export function optionLive(option: VariantOption): boolean {
  return option.status !== "planned" && wearLive(option.wear);
}

/** A channel is live when the colour key it fills is live (an item can be live with a dead channel). */
export function channelLive(channel: Channel): boolean {
  return LIVE_KEYS.has(channel.key);
}

/**
 * Status live and every key of the base wear and of the chosen variant options live.
 * `v` picks the options (a missing axis uses the axis default), as on a `Pick`.
 */
export function itemLive(item: CatalogueItem, v?: Readonly<Record<string, string>>): boolean {
  if (item.status !== "live" || !wearLive(item.wear)) return false;
  for (const axis of item.variants ?? []) {
    const id = v?.[axis.id] ?? axis.default;
    const option = axis.options.find((o) => o.id === id);
    if (option && !optionLive(option)) return false;
  }
  return true;
}

export function shapeLive(key: ShapeKey): boolean {
  return LIVE_KEYS.has(key);
}
