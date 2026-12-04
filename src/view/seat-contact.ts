import * as THREE from "three";
import { BONE, type BodyPlan } from "./figure/body";
import type { SimObject } from "../sim/types";

/**
 * Height of the sitting surface above the floor the body stands on.
 * Measured from the chair and lounge meshes: the lounge pad tops at 0.44
 * and stands on the boards; the dining chair pad tops at 0.50 and that
 * chair stands on the rug, 0.022 above the boards; the desk chair is the
 * same pad on the boards.
 */
export const LOUNGE_CUSHION = 0.44;
export const DINING_CUSHION = 0.522;
export const DESK_CHAIR_CUSHION = 0.5;

/** Metres above the floor the clothed hips should meet. */
export function cushionAboveFloor(object: Pick<SimObject, "id" | "kind" | "label">): number {
  if (object.id === "ash-sofa" || (object.kind === "sofa" && /lounge/i.test(object.label))) return LOUNGE_CUSHION;
  if (object.id === "ash-chair" || /dining/i.test(object.label)) return DINING_CUSHION;
  if (object.id === "ash-desk-chair" || /desk chair/i.test(object.label)) return DESK_CHAIR_CUSHION;
  if (object.kind === "bed") return 0.41;
  return DESK_CHAIR_CUSHION;
}

/**
 * The measured pad for the lounge, the dining chair, and the desk chair, or
 * undefined for any other seat (those keep the fixture height of their clip).
 */
export function namedCushion(object: Pick<SimObject, "id" | "kind" | "label">): number | undefined {
  if (object.id === "ash-sofa" || (object.kind === "sofa" && /lounge/i.test(object.label))) return LOUNGE_CUSHION;
  if (object.id === "ash-chair" || /dining/i.test(object.label)) return DINING_CUSHION;
  if (object.id === "ash-desk-chair" || /desk chair/i.test(object.label)) return DESK_CHAIR_CUSHION;
  return undefined;
}

/**
 * Hip-bone height, in figure units, that puts the clothed seat on `cushion`: the plan's
 * measured sitting height (the hips' joint above the seat it rests on) over the cushion.
 */
export function seatedHip(plan: BodyPlan, cushion: number): number {
  return cushion / plan.marks.scale + plan.marks.sitHeight;
}

function bone(bones: readonly THREE.Bone[], name: string): THREE.Bone {
  const found = bones.find((item) => item.name === name);
  if (!found) throw new Error(`Missing ${name}`);
  return found;
}

/**
 * Points on the underside of a shoe (or a bare sole), in the foot bone's rest frame: the back of
 * the heel, the ball and the toe. At rest the soles stand on the figure's origin (y 0).
 */
export function soleProbes(plan: BodyPlan, side: 1 | -1): [number, number, number][] {
  const marks = plan.marks;
  const ankle = plan.joints[side > 0 ? BONE.footL : BONE.footR];
  const x = ankle[0];
  const toeX = marks.toe[0] * side;
  const rel = (px: number, pz: number): [number, number, number] => [px - ankle[0], -ankle[1], pz - ankle[2]];
  return [
    rel(x, marks.heel[2] - 0.02),
    rel(x + side * 0.02, marks.heel[2] - 0.01),
    rel(toeX, marks.toe[2] - 0.06),
    rel(toeX, marks.toe[2] - 0.005),
  ];
}

/** Sole height above the figure origin, in unscaled figure units (the lower of the two feet). */
export function soleLocal(bones: readonly THREE.Bone[], plan: BodyPlan): number {
  const hips = bone(bones, "hips");
  hips.updateMatrixWorld(true);
  const parentScale = hips.parent ? hips.parent.getWorldScale(new THREE.Vector3()).y : 1;
  const origin = new THREE.Vector3();
  hips.parent?.getWorldPosition(origin);
  let low = Infinity;
  for (const side of [1, -1] as const) {
    const foot = bone(bones, side > 0 ? "footL" : "footR");
    for (const probe of soleProbes(plan, side)) {
      const placed = new THREE.Vector3(probe[0], probe[1], probe[2]).applyMatrix4(foot.matrixWorld);
      low = Math.min(low, (placed.y - origin.y) / parentScale);
    }
  }
  return low;
}

/**
 * Sit-clip contact. The hip bone drops until the clothed seat meets the
 * cushion, then the knee folds until the sole meets the floor (the thigh
 * slopes down when the shin alone cannot reach).
 */
export function foldSeat(bones: THREE.Bone[], plan: BodyPlan, cushion: number): void {
  const hips = bone(bones, "hips");
  const legL = bone(bones, "legL");
  const legR = bone(bones, "legR");
  const shinL = bone(bones, "shinL");
  const shinR = bone(bones, "shinR");
  hips.position.y = seatedHip(plan, cushion);
  let thigh = -1.5;
  for (let pass = 0; pass < 8; pass++) {
    thigh = Math.min(-1.0, Math.max(-1.85, thigh));
    legL.rotation.x = thigh;
    legR.rotation.x = thigh;
    // The shin from well forward to a little past upright under the knee: across that the sole only
    // rises as the knee opens, so the search finds the one fold with the foot flat in front (on a low
    // lounge the knees come up, rather than the legs reaching out with the heels off the floor).
    let lo = 0.3;
    const upright = Math.min(2.0, Math.max(0.6, -thigh + 0.12));
    let hi = upright;
    for (let step = 0; step < 16; step++) {
      const mid = (lo + hi) / 2;
      shinL.rotation.x = mid;
      shinR.rotation.x = mid;
      hips.updateMatrixWorld(true);
      const sole = soleLocal(bones, plan) * plan.marks.scale;
      if (sole > 0) lo = mid;
      else hi = mid;
    }
    const shin = (lo + hi) / 2;
    shinL.rotation.x = shin;
    shinR.rotation.x = shin;
    hips.updateMatrixWorld(true);
    const sole = soleLocal(bones, plan) * plan.marks.scale;
    if (Math.abs(sole) <= 0.008) {
      // The foot down, but far out in front with the leg near straight: the seat is low for these
      // legs, so the knees come up until the shin stands nearer upright.
      if (upright - shin < 0.5 || thigh <= -1.85) return;
      thigh -= 0.08;
      continue;
    }
    thigh += sole > 0 ? 0.1 : -0.08;
  }
}
