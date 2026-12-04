/**
 * Which part of the figure a render key changes, so a change can be judged cheap or costly.
 * The v1 rows match the hand lists in `src/view/figure/build.ts` today (NOT_SHAPE, NOT_HAIR, CUT,
 * CLOTH_COLOURS); WP5 derives those lists from this table once it takes the figure over.
 */
import type { NewShapeKey } from "./shape-keys";
import { BODY_KEYS_NEW, NEW_SHAPE_KEYS } from "./shape-keys";
import type { RenderKey, RenderLook } from "./render";
import { RENDER_KEYS } from "./render";

export type KeyStage =
  | "shape"      // body morph → field → cut → hair (most expensive)
  | "head"       // face morph; below-chest caches survive
  | "hair"       // hair cap and locks, hats included
  | "cut"        // outfit recut (memo keyed by CUT)
  | "feet"       // shoes
  | "colour"     // Figure.recolor (cloth colours today)
  | "jewel"      // rigid/skinned accessory rebuild only (Figure.dress)
  | "facePaint"  // repaint the makeup over-canvas only
  | "skinPaint"  // skin shader uniforms or attributes only
  | "eyes";      // iris material

/** Most expensive first. */
export const STAGE_ORDER: readonly KeyStage[] = ["shape", "head", "hair", "cut", "feet", "skinPaint", "facePaint", "eyes", "jewel", "colour"];

const BASE: { readonly [K in Exclude<RenderKey, NewShapeKey>]: KeyStage } = {
  // body (v1). Height only scales the figure today (it is in build.ts's NOT_SHAPE); "shape" is the safe bound.
  frame: "shape", height: "shape", weight: "shape", muscle: "shape", shoulders: "shape", chest: "shape",
  waist: "shape", hips: "shape", legs: "shape",
  // face (v1). Today a face change rebuilds like a body change; "head" lets WP5 keep below-chest caches.
  headSize: "head", jaw: "head", chin: "head", cheeks: "head", eyeSize: "head", eyeSpacing: "head", eyeTilt: "head",
  browWeight: "head", browArch: "head", noseSize: "head", noseWidth: "head", lips: "head", mouthWidth: "head",
  smile: "head", ears: "head",
  // paint and colours (v1)
  blush: "facePaint", lipTint: "facePaint", liner: "facePaint", freckles: "facePaint", lipColor: "facePaint",
  skin: "skinPaint", eye: "eyes",
  hair: "hair", hairColor: "hair",
  // clothes (v1)
  topStyle: "cut", print: "cut", belt: "cut", bottomStyle: "cut", shoeStyle: "feet",
  top: "colour", topAccent: "colour", bottom: "colour", shoes: "colour",
  necklace: "jewel", earrings: "jewel",
  // extras
  skinShade: "skinPaint", eyeR: "eyes",
  browShape: "facePaint", browColor: "facePaint", facialHair: "facePaint", beardColor: "facePaint",
  shadowStyle: "facePaint", shadowColor: "facePaint", shadowAmount: "facePaint",
  linerStyle: "facePaint", linerColor: "facePaint", blushColor: "facePaint", lipFinish: "facePaint",
  faceArt: "facePaint", faceArtColor: "facePaint", faceArtAmount: "facePaint", contour: "facePaint",
  nailColor: "skinPaint", nailFinish: "skinPaint", nailToes: "skinPaint", marks: "skinPaint", tattoos: "skinPaint",
  earL: "jewel", earR: "jewel", earLColor: "jewel", earRColor: "jewel", necklaceColor: "jewel",
  earUpL: "jewel", earUpR: "jewel", earUpColor: "jewel",
  noseL: "jewel", noseR: "jewel", septum: "jewel", browPierceL: "jewel", browPierceR: "jewel", lipPierce: "jewel",
  facePierceColor: "jewel",
  wristL: "jewel", wristR: "jewel", wristLColor: "jewel", wristRColor: "jewel",
  ringL: "jewel", ringR: "jewel", ringColor: "jewel",
  glasses: "jewel", glassesColor: "jewel", lensTint: "jewel", lensShade: "jewel",
  hat: "hair", hatColor: "colour", hatAccent: "colour",
  socks: "cut", socksColor: "colour", tights: "cut", tightsColor: "colour",
  topSleeve: "cut", topNeck: "cut", topLength: "cut", topFit: "cut",
  bottomLength: "cut", bottomCut: "cut",
};

const BODY_NEW: ReadonlySet<string> = new Set<string>(BODY_KEYS_NEW);
const SHAPE_STAGES = Object.fromEntries(
  NEW_SHAPE_KEYS.map((key) => [key, BODY_NEW.has(key) ? "shape" : "head"]),
) as { [K in NewShapeKey]: KeyStage };

export const KEY_STAGE: { readonly [K in RenderKey]: KeyStage } = Object.freeze({ ...BASE, ...SHAPE_STAGES });

export function keysAt(...stages: KeyStage[]): ReadonlySet<RenderKey> {
  const want = new Set(stages);
  return new Set(RENDER_KEYS.filter((key) => want.has(KEY_STAGE[key])));
}

const RANK = new Map(STAGE_ORDER.map((stage, i) => [stage, i]));

/** The most expensive stage among the changed keys (null = no change). Order: shape > head > hair > cut > feet > skinPaint > facePaint > eyes > jewel > colour. */
export function changeStage(a: RenderLook, b: RenderLook): KeyStage | null {
  let best: KeyStage | null = null;
  let bestRank = Infinity;
  for (const key of RENDER_KEYS) {
    if (a[key] === b[key]) continue;
    const stage = KEY_STAGE[key];
    const rank = RANK.get(stage)!;
    if (rank < bestRank) {
      best = stage;
      bestRank = rank;
      if (rank === 0) break;
    }
  }
  return best;
}

/** Stages cheap enough for hover previews and live swatch scrubbing, once the figure supports them. */
export const PREVIEWABLE: ReadonlySet<KeyStage> = new Set<KeyStage>(["colour", "jewel", "facePaint", "skinPaint", "eyes"]);
