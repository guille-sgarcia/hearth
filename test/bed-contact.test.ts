import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { BONE_NAMES, BONE_PARENT, planBody, type BodyPlan } from "../src/view/figure/body";
import { buildField, sample } from "../src/view/figure/field";
import { buildFoot } from "../src/view/figure/foot";
import { shoeLift } from "../src/view/figure/outfit";
import { MATTRESS_ABOVE_FLOOR, lieSupport, poseFigure, type Pose } from "../src/view/character";
import type { Figure } from "../src/view/figure/build";

function assemble(look: Appearance): { figure: Figure; plan: BodyPlan; group: THREE.Group } {
  const plan = planBody(look, shoeLift(look.shoeStyle));
  const group = new THREE.Group();
  group.scale.setScalar(plan.marks.scale);
  const bones = BONE_NAMES.map((name) => {
    const bone = new THREE.Bone();
    bone.name = name;
    return bone;
  });
  bones.forEach((bone, index) => {
    const parent = BONE_PARENT[index];
    const at = plan.joints[index];
    if (parent < 0) bone.position.set(at[0], at[1], at[2]);
    else {
      const from = plan.joints[parent];
      bone.position.set(at[0] - from[0], at[1] - from[1], at[2] - from[2]);
      bones[parent].add(bone);
    }
  });
  group.add(bones[0]);
  const figure = { bones, plan, group } as Figure;
  return { figure, plan, group };
}

/** Skin points on the seat: the back and both sides, in unscaled group metres. */
function seatPoints(plan: BodyPlan): THREE.Vector3[] {
  const field = buildField(plan.min, plan.max, 0.01, plan.ops);
  const marks = plan.marks;
  const y = marks.hipY + 0.01;
  const march = (origin: THREE.Vector3, dir: THREE.Vector3): THREE.Vector3 => {
    let lo = 0;
    let hi = 0.28;
    for (let i = 0; i < 16; i++) {
      const mid = (lo + hi) / 2;
      const p = origin.clone().addScaledVector(dir, mid);
      if (sample(field, p.x, p.y, p.z) < 0) lo = mid;
      else hi = mid;
    }
    return origin.clone().addScaledVector(dir, hi);
  };
  const origin = new THREE.Vector3(0, y, 0);
  return [
    march(origin, new THREE.Vector3(0, 0, -1)),
    march(origin, new THREE.Vector3(1, 0, 0)),
    march(origin, new THREE.Vector3(-1, 0, 0)),
  ];
}

function posed(look: Appearance, pose: Pose) {
  const { figure, plan, group } = assemble(look);
  group.updateMatrixWorld(true);
  const bind = figure.bones.map((bone) => bone.matrixWorld.clone());
  poseFigure(figure, pose, 0, 0, 0);
  group.updateMatrixWorld(true);
  return { figure, plan, group, bind };
}

function skinPoint(group: THREE.Group, bone: THREE.Bone, bind: THREE.Matrix4, point: THREE.Vector3, scale: number): THREE.Vector3 {
  const world = point.clone().multiplyScalar(scale).applyMatrix4(bind.clone().invert());
  world.applyMatrix4(bone.matrixWorld);
  group.worldToLocal(world);
  return world.multiplyScalar(scale);
}

describe("bed contact", () => {
  const people: { name: string; look: Appearance }[] = [
    { name: "mira", look: makeAppearance({ frame: "feminine", height: 0.48, weight: 0.42, hips: 0.6, shoeStyle: "sneakers" }) },
    { name: "jonah", look: makeAppearance({ frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoulders: 0.68, hips: 0.4, shoeStyle: "sneakers" }) },
    { name: "adele", look: makeAppearance({ frame: "feminine", height: 0.3, weight: 0.3, hips: 0.45, shoeStyle: "flats" }) },
  ];

  for (const pose of ["sleep", "nap"] as const) {
    for (const person of people) {
      it(`${person.name} ${pose} rests hips and feet on one plane`, () => {
        const { figure, plan, group, bind } = posed(person.look, pose);
        const support = lieSupport(figure);
        const hipBone = figure.bones.find((bone) => bone.name === "hips")!;
        const skinned = seatPoints(plan).map((point) => skinPoint(group, hipBone, bind[0], point, plan.marks.scale));
        const seat = skinned.reduce((low, point) => (point.y < low.y ? point : low));
        const shoes = [1, -1].map((side) => {
          const piece = buildFoot(person.look, plan, side as 1 | -1).at(-1)!;
          const bone = figure.bones.find((item) => item.name === (side === 1 ? "footL" : "footR"))!;
          const holder = new THREE.Object3D();
          const joint = plan.joints[side === 1 ? 13 : 16];
          holder.position.set(-joint[0], -joint[1], -joint[2]);
          bone.add(holder);
          holder.updateMatrixWorld(true);
          const positions = piece.surface.positions;
          const point = new THREE.Vector3();
          let y = Infinity;
          let z = 0;
          let local = new THREE.Vector3();
          for (let i = 0; i < positions.length; i += 3) {
            const body = new THREE.Vector3(positions[i], positions[i + 1], positions[i + 2]);
            point.copy(body);
            holder.localToWorld(point);
            group.worldToLocal(point);
            point.multiplyScalar(group.scale.x);
            if (point.y < y) {
              y = point.y;
              z = point.z;
              local = body.sub(new THREE.Vector3(joint[0], joint[1], joint[2]));
            }
          }
          return { y, z, local };
        });
        const lowerShoe = shoes[0].y < shoes[1].y ? shoes[0] : shoes[1];
        const footMesh = lowerShoe.y;
        const footZ = lowerShoe.z;
        expect(Math.abs(seat.y - footMesh)).toBeLessThan(0.02);
        expect(Math.abs(support.hipY - support.footY)).toBeLessThan(0.025);
        expect(seat.y - support.hipY).toBeGreaterThan(-0.008);
        expect(seat.y - support.hipY).toBeLessThan(0.025);
        expect(Math.abs(support.footY - footMesh)).toBeLessThan(0.02);
        expect(footZ).toBeGreaterThan(0.1);
        expect(footZ).toBeLessThan(0.75);
        expect(MATTRESS_ABOVE_FLOOR).toBeGreaterThan(0.5);
        expect(MATTRESS_ABOVE_FLOOR).toBeLessThan(0.58);
      });
    }
  }
});
