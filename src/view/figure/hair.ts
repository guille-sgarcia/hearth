import type { Appearance, HairStyle } from "../../sim/appearance";
import { cone, ellipsoid, region, sphere, type Op, type Shape, type V3 } from "./field";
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
};

export const HAIR_CELL = 0.005;

function inflate(shape: Shape, by: number): Shape {
  return {
    min: [shape.min[0] - by, shape.min[1] - by, shape.min[2] - by],
    max: [shape.max[0] + by, shape.max[1] + by, shape.max[2] + by],
    dist: (x, y, z) => shape.dist(x, y, z) - by,
  };
}

export function planHair(look: Appearance, head: HeadPlan): HairPlan | null {
  const style: HairStyle = look.hair;
  if (style === "bald") return null;
  const ops: Op[] = [];
  const add = (shape: Shape, k = 0.012) => ops.push({ shape, mode: "add", k });
  const cut = (shape: Shape, k = 0.006) => ops.push({ shape, mode: "sub", k });
  const pair = (make: (s: 1 | -1) => Shape, k = 0.012) => {
    add(make(1), k);
    add(make(-1), k);
  };

  // The face opening: forehead down to the chin, between the temples.
  const faceWindow = (top: number, wide = 0.064): Shape => ellipsoid([0, top - 0.088, 0.082], [wide, 0.088, 0.066]);
  // Below the nape nothing grows.
  const nape = (drop = 0): Shape => region((_x, y, z) => y - 0.064 + drop - 0.36 * z);
  const earGap = (s: 1 | -1): Shape => ellipsoid([s * 0.086, 0.08, -0.002], [0.03, 0.027, 0.021]);

  let strands = 36;
  let wave = 0;
  let part = 0;
  let low = 0.02;
  const cap = (thick: number) => add(inflate(head.cranium, thick), 0);

  if (style === "buzz") {
    cap(0.0035);
    cut(faceWindow(0.172, 0.06));
    cut(nape(-0.004), 0.004);
    cut(earGap(1), 0.004);
    cut(earGap(-1), 0.004);
    strands = 0;
  } else if (style === "crop") {
    cap(0.011);
    add(ellipsoid([0, 0.206, 0.0], [0.066, 0.032, 0.082]), 0.024);
    add(ellipsoid([0.004, 0.196, 0.06], [0.052, 0.024, 0.03], [0.5, 0, 0]), 0.018);
    cut(faceWindow(0.168, 0.061));
    cut(nape(), 0.008);
    cut(earGap(1));
    cut(earGap(-1));
  } else if (style === "sidepart") {
    part = -0.03;
    cap(0.01);
    add(ellipsoid([0.014, 0.21, 0.0], [0.066, 0.03, 0.082], [0, 0, -0.14]), 0.02);
    cut(faceWindow(0.17, 0.061));
    // A fringe swept across the forehead from the part.
    add(ellipsoid([0.02, 0.176, 0.07], [0.056, 0.018, 0.022], [0.3, 0, -0.34]), 0.012);
    cut(nape(), 0.008);
    cut(earGap(1));
    cut(earGap(-1));
  } else if (style === "curls") {
    cap(0.022);
    // Coils set over the scalp on an even spiral.
    const count = 170;
    for (let i = 0; i < count; i++) {
      const t = (i + 0.5) / count;
      const polar = Math.acos(1 - 1.36 * t);
      const turn = i * 2.39996;
      const nx = Math.sin(polar) * Math.cos(turn), ny = Math.cos(polar), nz = Math.sin(polar) * Math.sin(turn);
      const r = 0.0125 + 0.004 * Math.sin(i * 1.7);
      const out = 1 + 0.05 * Math.sin(i * 2.9);
      add(sphere([nx * 0.098 * out, 0.132 + ny * 0.114 * out, -0.014 + nz * 0.116 * out], r), 0.0035);
    }
    cut(faceWindow(0.166, 0.06), 0.008);
    cut(nape(0.012), 0.008);
    strands = 0;
  } else if (style === "tie") {
    cap(0.008);
    add(sphere([0, 0.222, -0.062], 0.042), 0.012);
    cut(faceWindow(0.168, 0.061));
    cut(nape(), 0.006);
    cut(earGap(1));
    cut(earGap(-1));
  } else if (style === "pony") {
    cap(0.009);
    add(sphere([0, 0.158, -0.108], 0.026), 0.012);
    add(cone([0, 0.156, -0.118], [0, 0.07, -0.152], 0.03, 0.034), 0.012);
    add(cone([0, 0.07, -0.152], [0, -0.07, -0.128], 0.034, 0.016), 0.014);
    cut(faceWindow(0.168, 0.061));
    cut(nape(), 0.006);
    cut(earGap(1));
    cut(earGap(-1));
    low = -0.1;
  } else {
    // Bob, long, waves: hair that falls past the ears.
    const length = style === "bob" ? 0.0 : -0.2;
    const full = style === "waves" ? 1.12 : 1;
    part = style === "bob" ? 0 : 0.022;
    cap(0.012 * full);
    add(ellipsoid([0, 0.192, -0.006], [0.07, 0.04, 0.086]), 0.02);
    // Curtains beside the face.
    pair((s) => cone([s * 0.07, 0.13, 0.012], [s * 0.078, 0.03, 0.006], 0.03 * full, 0.032 * full), 0.016);
    if (style === "bob") {
      pair((s) => ellipsoid([s * 0.068, 0.03, -0.02], [0.03, 0.05, 0.062]), 0.016);
      add(ellipsoid([0, 0.045, -0.072], [0.078, 0.066, 0.04]), 0.02);
      cut(region((_x, y) => y - 0.006), 0.012);
    } else {
      pair((s) => cone([s * 0.078, 0.03, 0.0], [s * 0.088, -0.09, -0.03], 0.034 * full, 0.036 * full), 0.02);
      pair((s) => cone([s * 0.088, -0.09, -0.03], [s * 0.07, length, -0.058], 0.036 * full, 0.024 * full), 0.02);
      add(ellipsoid([0, -0.03, -0.088], [0.094 * full, 0.2, 0.04 * full]), 0.024);
      wave = style === "waves" ? 0.0055 : 0.0012;
    }
    cut(faceWindow(0.163, 0.056), 0.008);
    if (style === "bob") {
      // A fringe across the brow.
      add(ellipsoid([0, 0.158, 0.076], [0.057, 0.024, 0.017], [0.25, 0, 0]), 0.01);
    } else {
      // Locks that leave the part, cross the corners of the forehead, and hang by the cheeks.
      const sweep = (s: 1 | -1): V3[] => [
        [part + s * 0.012, 0.2, 0.058],
        [s * 0.056, 0.162, 0.066],
        [s * 0.079, 0.09, 0.048],
        [s * 0.08, 0.012, 0.036],
        [s * 0.072, -0.09, 0.052],
        [s * 0.064, -0.18, 0.07],
      ];
      const girth = [0.013, 0.015, 0.015, 0.015, 0.017, 0.011].map((r) => r * full);
      for (const s of [1, -1] as const) {
        const line = sweep(s);
        for (let i = 0; i + 1 < line.length; i++) add(cone(line[i], line[i + 1], girth[i], girth[i + 1]), 0.012);
      }
    }
    low = length - 0.05;
  }

  return {
    ops,
    min: [-0.15, Math.min(low, 0.02) - 0.01, -0.2],
    max: [0.15, 0.285, 0.125],
    strands,
    wave,
    part,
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
