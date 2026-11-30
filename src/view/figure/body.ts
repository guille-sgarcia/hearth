import type { Appearance } from "../../sim/appearance";
import { cone, ellipsoid, loft, sphere, stretch, type Op, type Shape, type V3 } from "./field";

export const BONE_NAMES = [
  "hips", "spine", "chest", "neck", "head",
  "armL", "foreL", "handL",
  "armR", "foreR", "handR",
  "legL", "shinL", "footL",
  "legR", "shinR", "footR",
] as const;
export type BoneName = (typeof BONE_NAMES)[number];

export const BONE = Object.fromEntries(BONE_NAMES.map((name, index) => [name, index])) as Record<BoneName, number>;
export const BONE_PARENT: readonly number[] = [-1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 9, 0, 11, 12, 0, 14, 15];

/** Arms rest this far out from straight down, so the sides stay open while sculpting. */
export const REST_ARM_ANGLE = 0.56;

/** Slider at 0, 0.5, 1 gives lo, mid, hi. */
export function tri(value: number, lo: number, mid: number, hi: number): number {
  return value < 0.5 ? lo + (mid - lo) * value * 2 : mid + (hi - mid) * (value - 0.5) * 2;
}

export type Landmarks = {
  feminine: boolean;
  /** Extra girth from weight: about -0.6 (thin) to 1 (heavy). */
  fat: number;
  /** Extra girth from muscle: about -0.6 to 1. */
  muscle: number;
  lift: number;
  hipY: number;
  crotchY: number;
  waistY: number;
  ribY: number;
  shoulderY: number;
  neckBase: V3;
  headPivot: V3;
  neckRadius: number;
  shoulder: V3;
  elbow: V3;
  wrist: V3;
  wristRadius: number;
  armRadius: number;
  hip: V3;
  knee: V3;
  ankle: V3;
  thighRadius: number;
  ankleRadius: number;
  toe: V3;
  heel: V3;
  waistHalf: number;
  hipHalf: number;
  /** Widest reach of the hips or thighs from the centre line. */
  seatHalf: number;
  /** Half-width of the ribs, and how far the chest reaches forward and back. */
  chestHalf: number;
  chestFront: number;
  chestBack: number;
  /** Uniform scale applied to the finished figure. */
  scale: number;
};

export type BodyPlan = {
  marks: Landmarks;
  /** Rest position of every bone's joint, in metres before `scale`. */
  joints: V3[];
  ops: Op[];
  /** Volumes that decide which bones move a point. */
  pulls: { shape: Shape; bone: number }[];
  min: V3;
  max: V3;
};

const mirror = (p: V3): V3 => [-p[0], p[1], p[2]];

export function planBody(look: Appearance, lift = 0): BodyPlan {
  const fem = look.frame === "feminine";
  const fat = (look.weight - 0.4) / 0.6;
  const fatUp = Math.max(fat, 0);
  const muscle = (look.muscle - 0.4) / 0.6;
  const limb = 1 + 0.3 * fatUp + 0.14 * Math.min(fat, 0) + 0.13 * muscle;

  const legs = tri(look.legs, -0.035, 0, 0.035);
  const hipY = (fem ? 0.93 : 0.925) + legs + lift;
  const kneeY = (hipY - lift) * 0.545 + lift;
  const ankleY = 0.072 + lift;
  const torso = fem ? 0.95 : 1.03;
  const waistY = hipY + 0.2 * torso;
  const ribY = hipY + 0.335 * torso;
  const shoulderY = hipY + 0.485 * torso;
  const headY = shoulderY + (fem ? 0.068 : 0.054);

  const shoulderX = (fem ? 0.134 : 0.182) * tri(look.shoulders, 0.9, 1, 1.11) * (1 + 0.04 * muscle);
  const hipHalf = (fem ? 0.16 : 0.146) * tri(look.hips, 0.88, 1, 1.15) * (1 + 0.16 * fatUp + 0.05 * Math.min(fat, 0));
  const waistHalf = (fem ? 0.104 : 0.134) * tri(look.waist, 0.86, 1, 1.17) * (1 + 0.42 * fatUp + 0.08 * Math.min(fat, 0));
  const waistDeep = (fem ? 0.078 : 0.096) * (1 + 0.8 * fatUp + 0.06 * Math.min(fat, 0));
  const ribHalf = (fem ? 0.124 : 0.156) * (1 + 0.2 * fatUp + 0.06 * muscle) * tri(look.shoulders, 0.96, 1, 1.04);
  const ribDeep = (fem ? 0.09 : 0.106) * (1 + 0.3 * fatUp + 0.08 * muscle);
  const neckRadius = (fem ? 0.0405 : 0.0475) * (1 + 0.12 * fatUp + 0.08 * muscle);

  const armRadius = (fem ? 0.0335 : 0.046) * limb;
  const elbowRadius = (fem ? 0.028 : 0.038) * (1 + 0.2 * fatUp + 0.08 * muscle);
  const wristRadius = (fem ? 0.0215 : 0.0275) * (1 + 0.1 * fatUp);
  const thighRadius = (fem ? 0.084 : 0.084) * (1 + 0.28 * fatUp + 0.1 * Math.min(fat, 0) + 0.08 * muscle) * tri(look.hips, 0.95, 1, 1.07);
  const kneeRadius = (fem ? 0.047 : 0.054) * (1 + 0.16 * fatUp);
  const calfRadius = (fem ? 0.047 : 0.054) * (1 + 0.2 * fatUp + 0.12 * muscle);
  const ankleRadius = (fem ? 0.028 : 0.034) * (1 + 0.1 * fatUp);

  const sin = Math.sin(REST_ARM_ANGLE);
  const cos = Math.cos(REST_ARM_ANGLE);
  const upper = fem ? 0.262 : 0.285;
  const lower = fem ? 0.238 : 0.262;
  const shoulder: V3 = [shoulderX, shoulderY, -0.008];
  const elbow: V3 = [shoulderX + sin * upper, shoulderY - cos * upper, -0.014];
  const wrist: V3 = [elbow[0] + sin * lower, elbow[1] - cos * lower, 0.004];

  // Thighs sit inside the hips; on a heavy body they press together.
  const hipX = Math.min(Math.max(fem ? 0.086 : 0.082, thighRadius * 0.98), Math.max(0.07, hipHalf - thighRadius * 0.8));
  const hip: V3 = [hipX, hipY, 0];
  const knee: V3 = [hipX * 0.93, kneeY, 0.006];
  const ankle: V3 = [hipX * 0.9, ankleY, -0.018];
  const footLength = fem ? 0.235 : 0.262;
  // A raised heel keeps the foot's length and tips it onto the ball.
  const drop = Math.min(lift, footLength * 0.6);
  const reach = Math.sqrt(Math.max(0.01, (footLength * 0.72) ** 2 - drop * drop));
  const toe: V3 = [ankle[0] + 0.012, 0.026, ankle[2] + reach];
  const heel: V3 = [ankle[0], 0.034 + lift, ankle[2] - 0.028];

  const neckBase: V3 = [0, shoulderY + 0.012, -0.014];
  const headPivot: V3 = [0, headY, 0];

  const ops: Op[] = [];
  const pulls: BodyPlan["pulls"] = [];
  const pull = (shape: Shape, bone: number) => pulls.push({ shape, bone });
  const add = (shape: Shape, bone: number, k = 0.03) => {
    ops.push({ shape, mode: "add", k });
    pull(shape, bone);
  };
  const both = (make: (side: 1 | -1) => Shape, boneL: number, boneR: number, k = 0.03) => {
    add(make(1), boneL, k);
    add(make(-1), boneR, k);
  };
  const side = (p: V3, s: 1 | -1): V3 => (s === 1 ? p : mirror(p));

  // The trunk is one column from the crotch to the base of the neck.
  const hipDeep = (fem ? 0.097 : 0.094) * (1 + 0.36 * fatUp + 0.04 * Math.min(fat, 0));
  const yoke = shoulderX * (fem ? 0.86 : 0.9);
  ops.push({
    mode: "add",
    k: 0,
    shape: loft([
      { y: hipY - 0.085, rx: hipHalf * 0.5, rz: hipDeep * 0.62, cz: -0.004 },
      { y: hipY - 0.03, rx: hipHalf * 0.97, rz: hipDeep * 0.96, cz: -0.006 },
      { y: hipY + 0.045, rx: hipHalf, rz: hipDeep, cz: -0.006 + 0.012 * fatUp },
      { y: hipY + 0.125, rx: (hipHalf + waistHalf) * 0.5 + 0.004, rz: (hipDeep + waistDeep) * 0.5, cz: 0.012 * fatUp },
      { y: waistY, rx: waistHalf, rz: waistDeep, cz: 0.002 + 0.02 * fatUp },
      { y: waistY + 0.07 * torso, rx: (waistHalf + ribHalf) * 0.5, rz: (waistDeep + ribDeep) * 0.5, cz: 0.012 * fatUp },
      { y: ribY, rx: ribHalf, rz: ribDeep, cz: -0.002 },
      { y: shoulderY - 0.075 * torso, rx: ribHalf * 0.5 + yoke * 0.52, rz: ribDeep * 0.97, cz: -0.006 },
      { y: shoulderY - 0.02, rx: yoke, rz: ribDeep * 0.8, cz: -0.012 },
      { y: shoulderY + 0.022, rx: yoke * 0.66, rz: ribDeep * 0.6, cz: -0.016 },
      { y: shoulderY + 0.05, rx: yoke * 0.3, rz: 0.04, cz: -0.016 },
    ]),
  });
  pull(ellipsoid([0, hipY + 0.02, -0.004], [hipHalf, 0.105, hipDeep]), BONE.hips);
  pull(ellipsoid([0, waistY - 0.01, 0.004], [waistHalf, 0.075, waistDeep]), BONE.spine);
  pull(ellipsoid([0, ribY + 0.03, -0.004], [Math.max(ribHalf, yoke), 0.15, ribDeep]), BONE.chest);

  // Seat and belly.
  both((s) => ellipsoid([s * hipHalf * 0.47, hipY + 0.005, -0.045 - 0.02 * fatUp], [hipHalf * 0.5, 0.088, 0.075 * (1 + 0.4 * fatUp + 0.1 * muscle)]), BONE.hips, BONE.hips, 0.035);
  if (fatUp > 0.05) add(ellipsoid([0, waistY - 0.02, 0.026 + 0.03 * fatUp], [waistHalf * 0.88, 0.11, 0.046 + 0.032 * fatUp]), BONE.spine, 0.09);

  // Chest.
  let chestFront = ribDeep;
  if (fem) {
    const bust = tri(look.chest, 0.034, 0.05, 0.072) * (1 + 0.16 * fatUp);
    chestFront = ribDeep * 0.66 + bust;
    both((s) => ellipsoid([s * (0.05 + bust * 0.34), ribY + 0.03 - bust * 0.25, ribDeep * 0.66 + bust * 0.22], [bust * 1.12, bust * 1.02, bust * 0.78], [0.2, s * 0.25, 0]), BONE.chest, BONE.chest, 0.05);
  } else {
    const pec = tri(look.chest, 0.6, 1, 1.35) * (1 + 0.3 * muscle + 0.25 * fatUp);
    chestFront = ribDeep * 0.7 + 0.017 * pec;
    both((s) => ellipsoid([s * 0.072, ribY + 0.062, ribDeep * 0.7], [0.076, 0.05, 0.017 * pec]), BONE.chest, BONE.chest, 0.05);
  }

  // Neck and the slope to the shoulders.
  // The neck is sculpted with the head. The body keeps only the root it rises from.
  // It stands up the lower neck as a gently tapering column, so the head's neck can
  // come out of it at a grazing angle (see neckRoot) and the skin runs on unbroken.
  {
    const root = neckRoot(neckBase, neckRadius, fem);
    ops.push({ shape: cone(root.a, root.b, root.ra, root.rb), mode: "add", k: 0.03 });
  }
  pull(cone(neckBase, [0, headY + 0.03, 0.002], neckRadius * 1.08, neckRadius), BONE.neck);
  both((s) => cone([s * 0.03, shoulderY + 0.045, -0.024], side([shoulderX * 0.84, shoulderY + 0.004, -0.014], s), (fem ? 0.022 : 0.03) * (1 + 0.35 * muscle), fem ? 0.028 : 0.034), BONE.chest, BONE.chest, 0.04);

  // Arms.
  both((s) => sphere(side([shoulderX, shoulderY - 0.018, -0.008], s), armRadius * (0.94 + 0.2 * muscle)), BONE.armL, BONE.armR, 0.04);
  both((s) => cone(side(shoulder, s), side(elbow, s), armRadius, elbowRadius), BONE.armL, BONE.armR, 0.02);
  both((s) => cone(side(elbow, s), side([wrist[0] + sin * 0.012, wrist[1] - cos * 0.012, wrist[2]], s), elbowRadius * 1.03, wristRadius), BONE.foreL, BONE.foreR, 0.02);
  if (muscle > 0.1) {
    both((s) => ellipsoid(side([(shoulder[0] + elbow[0]) / 2, (shoulder[1] + elbow[1]) / 2, 0.006], s), [armRadius * 0.8, 0.07, armRadius * (0.85 + 0.25 * muscle)], [0, 0, s * REST_ARM_ANGLE]), BONE.armL, BONE.armR, 0.025);
  }

  // Legs.
  both((s) => stretch(cone(side(hip, s), side(knee, s), thighRadius, kneeRadius), side(hip, s), [1, 1, 1.06]), BONE.legL, BONE.legR, 0.022);
  both((s) => cone(side(knee, s), side(ankle, s), kneeRadius * 0.96, ankleRadius), BONE.shinL, BONE.shinR, 0.02);
  both((s) => ellipsoid(side([knee[0] * 0.99, kneeY - (kneeY - ankleY) * 0.3, -0.016], s), [calfRadius * 0.92, (kneeY - ankleY) * 0.3, calfRadius]), BONE.shinL, BONE.shinR, 0.03);

  // Feet are sculpted separately on a finer grid. These only say which bone moves a cuff or hem near them.
  for (const s of [1, -1] as const) {
    pull(stretch(cone(side(heel, s), side(toe, s), 0.031, 0.02), side(heel, s), [1.18, 1, 1]), s === 1 ? BONE.footL : BONE.footR);
  }

  const joints: V3[] = [
    [0, hipY + 0.03, 0],
    [0, waistY - 0.04, 0],
    [0, ribY - 0.03, 0],
    [0, shoulderY + 0.03, -0.01],
    headPivot,
    shoulder, elbow, wrist,
    mirror(shoulder), mirror(elbow), mirror(wrist),
    hip, knee, ankle,
    mirror(hip), mirror(knee), mirror(ankle),
  ];

  const base = fem ? 0.985 : 1.035;
  const scale = base * tri(look.height, 0.92, 1, 1.08);
  const marks: Landmarks = {
    feminine: fem, fat, muscle, lift,
    hipY, crotchY: hipY - 0.065, waistY, ribY, shoulderY,
    neckBase, headPivot, neckRadius,
    shoulder, elbow, wrist, wristRadius, armRadius,
    hip, knee, ankle, thighRadius, ankleRadius, toe, heel,
    waistHalf, hipHalf, seatHalf: Math.max(hipHalf, hipX + thighRadius), chestHalf: ribHalf, chestFront, chestBack: ribDeep, scale,
  };

  const spanX = wrist[0] + 0.08;
  const min: V3 = [-spanX, -0.03, -0.24 - 0.08 * fatUp];
  const max: V3 = [spanX, headY + 0.08, 0.27 + 0.1 * fatUp];
  return { marks, joints, ops, pulls, min, max };
}

const FALLOFF = 0.016;

/**
 * How much each bone moves a point. A point follows the volumes it sits on;
 * where two volumes blend, as at an elbow, it follows both.
 */
export function skinWeights(plan: BodyPlan, x: number, y: number, z: number, outBones: number[], outWeights: number[]): void {
  const per = new Float64Array(BONE_NAMES.length);
  for (const { shape, bone } of plan.pulls) {
    const d = Math.max(shape.dist(x, y, z), 0);
    const w = Math.exp(-d / FALLOFF);
    if (w > per[bone]) per[bone] = w;
  }
  let nearest = 0;
  for (let b = 0; b < per.length; b++) nearest = Math.max(nearest, per[b]);
  for (let slot = 0; slot < 4; slot++) {
    let best = -1;
    let bestW = 0;
    for (let b = 0; b < per.length; b++) {
      if (per[b] > bestW) {
        bestW = per[b];
        best = b;
      }
    }
    // Ignore bones far weaker than the nearest one; they only smear.
    if (best < 0 || bestW < nearest * 0.04) {
      outBones[slot] = 0;
      outWeights[slot] = 0;
    } else {
      outBones[slot] = best;
      outWeights[slot] = bestW;
      per[best] = 0;
    }
  }
  const total = outWeights[0] + outWeights[1] + outWeights[2] + outWeights[3] || 1;
  for (let slot = 0; slot < 4; slot++) outWeights[slot] /= total;
}

/**
 * The root of the neck that the body keeps: a column from just under the base of
 * the neck up the lower neck. The head's own neck is laid along the same axis, a
 * little inside it at the bottom and a little outside it near the top, so the two
 * surfaces cross at a grazing angle and no seam shows where one takes over.
 * Positions are relative to whatever `base` is given relative to.
 */
export function neckRoot(base: V3, neckRadius: number, fem: boolean): { a: V3; b: V3; ra: number; rb: number } {
  return {
    a: [base[0], base[1] - 0.01, base[2]],
    // The top reaches up into the head, under the jaw, so all of the neck that shows is
    // this root's skin and the head's own neck stays inside it (head.ts).
    b: [base[0], base[1] + (fem ? 0.066 : 0.06), base[2] + 0.008],
    ra: neckRadius * 1.16,
    rb: neckRadius * (fem ? 1.04 : 1.1),
  };
}
