import type { V3 } from "./field";

/**
 * Hearth's 17 bones, and the measurements of a person's body that clothes,
 * shoes and poses are cut to (filled from the MakeHuman mesh in person.ts).
 */

export const BONE_NAMES = [
  "hips", "spine", "chest", "neck", "head",
  "armL", "foreL", "handL",
  "armR", "foreR", "handR",
  "legL", "shinL", "footL",
  "legR", "shinR", "footR",
] as const;
export type BoneName = (typeof BONE_NAMES)[number];

export const BONE = Object.fromEntries(BONE_NAMES.map((name, index) => [name, index])) as Record<BoneName, number>;
/** A hand on the hip rests this far below the waist, on the top of the hip bone (build.ts measures the hip's reach there). */
/** Seated in a skirt or a dress, the knees are this many hip joints' widths apart (the seated skirt is laid on thighs at this spread). */
export const SIT_KNEES_SKIRT = 0.75;
export const HIP_REST_DROP = 0.065;

export const BONE_PARENT: readonly number[] = [-1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 9, 0, 11, 12, 0, 14, 15];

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
  /** How far the arms hang out from straight down at rest, radians. */
  armAngle: number;
  /** Seated, how high the hips' joint stands above the seat, before `scale`. */
  sitHeight: number;
  /** How far out the side of the hip reaches, clothes included, where a hand rests on it (set when built). */
  hipReach?: number;
  /** Uniform scale applied to the finished figure. */
  scale: number;
};

export type BodyPlan = {
  marks: Landmarks;
  /** Rest position of every bone's joint, in metres before `scale`. */
  joints: V3[];
  /** The box the body's distance field covers. */
  min: V3;
  max: V3;
};

