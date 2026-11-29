import type { Appearance, HairStyle } from "../../sim/appearance";
import { ellipsoid, region, unionOf, type Op, type Shape, type V3 } from "./field";
import type { HeadPlan } from "./head";

/**
 * Hair is sculpted as solid groomed volumes in the head's space, then combed:
 * shallow ridges run along the direction the hair falls.
 */
export type HairPlan = {
  ops: Op[];
  min: V3;
  max: V3;
  /** Ridges around the head. Zero leaves the surface smooth. */
  strands: number;
  /** Depth of side-to-side waves down the length, in metres. */
  wave: number;
  /** Where the hair parts, as an x offset on top of the head. */
  part: number;
  /** The bare face the hair stops short of, to soften the hairline toward. */
  face?: Shape;
};

export const HAIR_CELL = 0.005;

function inflate(shape: Shape, by: number): Shape {
  return {
    min: [shape.min[0] - by, shape.min[1] - by, shape.min[2] - by],
    max: [shape.max[0] + by, shape.max[1] + by, shape.max[2] + by],
    dist: (x, y, z) => shape.dist(x, y, z) - by,
  };
}

/**
 * A smooth dome over the skull for hair to lie on. Hair does not follow every
 * bump of the skull: it bridges them, so its outline is a clean round crown.
 * The dome is fitted to the skull's height, width, and depth.
 */
export function crownFit(head: HeadPlan): { cy: number; cz: number; rx: number; ry: number; rz: number } {
  const scalp = head.scalp;
  const cy = 0.13;
  const reach = (dx: number, dy: number, dz: number, cz: number): number => {
    let lo = 0, hi = 0.2;
    for (let i = 0; i < 24; i++) {
      const mid = (lo + hi) / 2;
      if (scalp.dist(dx * mid, cy + dy * mid, cz + dz * mid) < 0) lo = mid;
      else hi = mid;
    }
    return lo;
  };
  const front = reach(0, 0, 1, -0.014), back = reach(0, 0, -1, -0.014);
  const cz = -0.014 + (front - back) / 2;
  return { cy, cz, rx: reach(1, 0, 0, cz), ry: reach(0, 1, 0, cz), rz: (front + back) / 2 };
}

export function crownShell(head: HeadPlan): Shape {
  const { cy, cz, rx, ry, rz } = crownFit(head);
  // Wide enough to pass over the sides, and just under the very top.
  return ellipsoid([0, cy, cz], [rx * 0.985, ry - 0.001, rz * 0.985]);
}

export function planHair(look: Appearance, head: HeadPlan): HairPlan | null {
  const style: HairStyle = look.hair;
  if (style === "bald") return null;
  const ops: Op[] = [];
  const add = (shape: Shape, k = 0.012) => ops.push({ shape, mode: "add", k });
  const cut = (shape: Shape, k = 0.006) => ops.push({ shape, mode: "sub", k });

  // The face opening: forehead down to the chin, between the temples.
  const faceWindow = (top: number, wide = 0.064): Shape => ellipsoid([0, top - 0.088, 0.082], [wide, 0.088, 0.066]);
  // Below the nape nothing grows.
  const nape = (drop = 0): Shape => region((_x, y, z) => y - 0.064 + drop - 0.36 * z);
  const earGap = (s: 1 | -1): Shape => ellipsoid([s * 0.086, 0.08, -0.002], [0.03, 0.027, 0.021]);

  let strands = 36;
  let wave = 0;
  let part = 0;
  let low = 0.02;
  let face: Shape | undefined;
  const cap = (thick: number, over: Shape = head.cranium) => add(inflate(over, thick), 0);

  if (style === "buzz") {
    cap(0.0014, unionOf([head.scalp, crownShell(head)]));
    cut(faceWindow(0.172, 0.06));
    cut(nape(-0.004), 0.004);
    cut(earGap(1), 0.004);
    cut(earGap(-1), 0.004);
    strands = 0;
  } else {
    // Every other style is grown as locks (see locks.ts). Under them lies a thin
    // dark layer, so the scalp does not show between locks; it stops short of
    // the hairline, where the first locks are rooted.
    const curly = style === "curls";
    const long = style === "long" || style === "waves";
    cap(curly ? 0.005 : style === "crop" || style === "sidepart" ? 0.003 : 0.0012, unionOf([head.scalp, crownShell(head)]));
    // Under curls the layer stops well back from the hairline, so the curls themselves make the edge.
    // Under hair cut short or drawn back the layer stops a little inside the hairline, so the locks themselves make the edge.
    const close = style === "crop" || style === "sidepart" || style === "pony" || style === "tie";
    // Under a short cut the layer reaches right to the hairline and makes it: one soft,
    // continuous curve that the tufts over it need not draw edge by edge.
    const cropped = close;
    face = faceWindow(curly ? 0.19 : cropped ? 0.164 : close ? 0.184 : 0.178, curly ? 0.07 : cropped ? 0.058 : close ? 0.069 : 0.066);
    cut(face, 0.01);
    cut(nape(curly ? 0.008 : 0.004), 0.008);
    // Nothing grows on the cheek below the sideburn, in front of the ear: no scrap of the under-layer is left there.
    cut(region((_x, y, z) => Math.max(y - (curly ? 0.122 : 0.096), -0.014 - z)), curly ? 0.014 : 0.006);
    // Clear of the ears. Hair drawn back tight still covers the temples above and in front of them.
    const tied = style === "pony" || style === "tie";
    for (const s of [1, -1]) cut(tied ? ellipsoid([s * 0.09, 0.088, -0.006], [0.03, 0.03, 0.022]) : ellipsoid([s * 0.09, 0.098, 0.006], [0.034, 0.04, 0.03]), 0.008);
    strands = 0;
    part = style === "sidepart" ? -0.028 : style === "bob" ? 0 : 0.016;
    if (style === "pony") low = -0.1;
    if (long) low = -0.25;
  }

  return {
    ops,
    min: [-0.15, Math.min(low, 0.02) - 0.01, -0.2],
    max: [0.15, 0.285, 0.125],
    strands,
    wave,
    part,
    face,
  };
}

/** Height of the combed ridge at a point: -1 in a furrow, 1 on a crest. */
export function strandRidge(plan: HairPlan, x: number, y: number, z: number): number {
  if (plan.strands === 0) return 0;
  // Around the crown the hair radiates from the part; lower down it hangs.
  const around = Math.atan2(x - plan.part, z + 0.012);
  const drift = Math.sin(y * 23 + around * 3) * 0.5 + (plan.wave > 0.003 ? Math.sin(y * 46 + around * 2) * 0.9 : 0);
  // Broad locks, each split into a few finer strands of uneven weight.
  const lock = Math.sin(around * 9 + drift * 0.6);
  const strand = Math.sin(around * plan.strands + drift);
  const fine = Math.sin(around * plan.strands * 2.3 + 1.7 + drift * 1.4);
  return Math.max(-1, Math.min(1, lock * 0.5 + strand * 0.42 + fine * 0.2));
}

/** How far the comb moves the surface, in metres. Locks deepen toward the ends. */
export function combDepth(plan: HairPlan, x: number, y: number, z: number): number {
  const ends = Math.min(1, Math.max(0, (0.12 - y) * 5));
  const waves = plan.wave > 0 && y < 0.1 ? Math.sin(y * 46 + Math.atan2(x, z) * 2) * plan.wave * Math.min(1, (0.1 - y) * 12) : 0;
  return strandRidge(plan, x, y, z) * (0.0013 + 0.0022 * ends) + waves;
}
