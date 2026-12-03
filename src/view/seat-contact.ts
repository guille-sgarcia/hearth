import * as THREE from "three";
import type { BodyPlan } from "./figure/body";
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

/** How far the clothed seat hangs below the hip bone, in unscaled figure units. */
function seatDrop(plan: BodyPlan): number {
  return 0.072 + 0.6 * plan.marks.thighRadius;
}

/**
 * Hip-bone height, in figure units, that puts the clothed seat on `cushion`.
 * A steeper thigh on a higher chair brings the underside of the thigh a
 * little below the hip bone's rest drop, so that bite is added back.
 */
export function seatedHip(plan: BodyPlan, cushion: number): number {
  const thighBite = Math.max(0, cushion - LOUNGE_CUSHION) * 0.15;
  return (cushion + thighBite) / plan.marks.scale + seatDrop(plan);
}

function bone(bones: readonly THREE.Bone[], name: string): THREE.Bone {
  const found = bones.find((item) => item.name === name);
  if (!found) throw new Error(`Missing ${name}`);
  return found;
}

/** Sole height above the figure origin, in unscaled figure units. */
export function soleLocal(bones: readonly THREE.Bone[], plan: BodyPlan): number {
  const hips = bone(bones, "hips");
  const foot = bone(bones, "footL");
  hips.updateMatrixWorld(true);
  const parentScale = hips.parent ? hips.parent.getWorldScale(new THREE.Vector3()).y : 1;
  const origin = new THREE.Vector3();
  hips.parent?.getWorldPosition(origin);
  const ankle = plan.joints[bones.findIndex((item) => item.name === "footL")];
  const at = (point: readonly [number, number, number]): number => {
    const placed = new THREE.Vector3(point[0] - ankle[0], point[1] - ankle[1], point[2] - ankle[2]).applyMatrix4(foot.matrixWorld);
    return (placed.y - origin.y) / parentScale;
  };
  return Math.min(at(plan.marks.heel), at(plan.marks.toe));
}

/**
 * Sit-clip contact. The hip bone drops until the clothed seat meets the
 * cushion, then the knee folds until the sole meets the floor.
 */
export function foldSeat(bones: THREE.Bone[], plan: BodyPlan, cushion: number): void {
  const hips = bone(bones, "hips");
  const legL = bone(bones, "legL");
  const legR = bone(bones, "legR");
  const shinL = bone(bones, "shinL");
  const shinR = bone(bones, "shinR");
  hips.position.y = seatedHip(plan, cushion);
  legL.rotation.z = 0.05;
  legR.rotation.z = -0.05;
  let thigh = -1.5;
  for (let pass = 0; pass < 5; pass++) {
    thigh = Math.min(-1.05, Math.max(-1.7, thigh));
    legL.rotation.x = thigh;
    legR.rotation.x = thigh;
    let lo = 0.55;
    let hi = 1.8;
    for (let step = 0; step < 14; step++) {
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
    if (Math.abs(sole) <= 0.012) return;
    thigh += sole > 0 ? 0.1 : -0.08;
  }
}
