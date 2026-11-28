import { cone, ellipsoid, type Op, type Shape, type V3 } from "./field";

/**
 * A relaxed hand, sculpted hanging straight down from the wrist at the origin.
 * `side` is 1 for the left hand, whose palm faces -x, toward the body.
 */
export const HAND_CELL = 0.0022;

export function planHand(side: 1 | -1, wristRadius: number, size: number): { ops: Op[]; min: V3; max: V3 } {
  const ops: Op[] = [];
  const p = (x: number, y: number, z: number): V3 => [side * x * size, y * size, z * size];
  const add = (shape: Shape, k = 0.005) => ops.push({ shape, mode: "add", k: k * size });

  add(cone(p(0, 0.03, 0), p(0, -0.012, 0.001), wristRadius, wristRadius * 0.96), 0);
  // Palm: thin through, broad across, with a heel under the thumb.
  add(ellipsoid(p(-0.001, -0.05, 0.002), [0.0125 * size, 0.04 * size, 0.035 * size]), 0.012);
  add(ellipsoid(p(-0.006, -0.036, 0.02), [0.011 * size, 0.022 * size, 0.014 * size]), 0.008);

  // Fingers curl a little toward the palm and fan apart at the tips.
  const fingers: [z: number, length: number, radius: number][] = [
    [0.0255, 0.064, 0.0074],
    [0.0085, 0.072, 0.0078],
    [-0.0085, 0.066, 0.0074],
    [-0.0245, 0.052, 0.0066],
  ];
  for (const [z, length, radius] of fingers) {
    const knuckle = p(0, -0.084, z);
    const middle = p(-0.006, -0.084 - length * 0.5, z * 1.12);
    const tip = p(-0.02, -0.084 - length * 0.94, z * 1.2);
    add(cone(knuckle, middle, radius * size, radius * 0.92 * size), 0.004);
    add(cone(middle, tip, radius * 0.92 * size, radius * 0.8 * size), 0.003);
  }

  // Thumb: out of the heel of the palm, forward and across.
  const base = p(-0.006, -0.032, 0.028);
  const joint = p(-0.014, -0.062, 0.048);
  const end = p(-0.022, -0.09, 0.05);
  add(cone(base, joint, 0.0105 * size, 0.0088 * size), 0.007);
  add(cone(joint, end, 0.0088 * size, 0.0074 * size), 0.003);

  const reach = 0.05 * size;
  return { ops, min: [-reach, -0.165 * size, -0.05 * size], max: [reach, 0.022, 0.07 * size] };
}
