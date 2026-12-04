import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type HairStyle } from "../src/sim/appearance";
import { BONE } from "../src/view/figure/body";
import { jointOf, loadHumanAsset } from "../src/view/figure/human";
import { buildFigure, type Figure } from "../src/view/figure/build";
import { sample, type Field } from "../src/view/figure/field";
import { RIG_LINKS, deformHairPoint, hairQuality, type HairRig } from "../src/view/figure/hairrig";
import { MATTRESS_ABOVE_FLOOR, PILLOW_ABOVE_MATTRESS, lieSupport, poseFigure, swingFigure, type Pose } from "../src/view/character";

/**
 * Hair in the game's own activities: the phone at the ear, asleep on the bed's pillow, leaning back on a
 * lounge, a head turned far over a clothed back, and how finely a person's hair is stepped on the camera.
 */

beforeAll(async () => {
  await loadHumanAsset();
});

const L = RIG_LINKS;

function settle(figure: Figure, wrapper: THREE.Object3D = figure.group, frames = 90): void {
  for (let i = 0; i < frames; i++) swingFigure(figure, wrapper, wrapper.rotation.y, 1 / 60);
}

/** Pose between two poses as the game's clips do (each bone's turn eased from one to the other). */
function blend(figure: Figure, from: Pose, to: Pose, mix: number, phase = 0): void {
  poseFigure(figure, from, phase, 0, 0);
  const start = figure.bones.map((bone) => ({ q: bone.quaternion.clone(), p: bone.position.clone() }));
  poseFigure(figure, to, phase, 0, 0);
  figure.bones.forEach((bone, i) => {
    bone.quaternion.copy(start[i].q.clone().slerp(bone.quaternion.clone(), mix));
    bone.position.copy(start[i].p.clone().lerp(bone.position.clone(), mix));
  });
}

/** Every joint of chain `k`, in the world. */
function joints(figure: Figure, k: number): THREE.Vector3[] {
  const rig = figure.swing.hair as HairRig;
  const head = figure.group.getObjectByName("head-shape")!;
  head.updateWorldMatrix(true, false);
  const out: THREE.Vector3[] = [];
  for (let j = 1; j <= L; j++) out.push(rig.uniforms.joints[k * (L + 1) + j].clone().applyMatrix4(head.matrixWorld));
  return out;
}

/** The chest's frame in the world: where it is, its right and its forward. */
function chestFrame(figure: Figure): { at: THREE.Vector3; right: THREE.Vector3; fwd: THREE.Vector3 } {
  figure.group.updateMatrixWorld(true);
  const chest = figure.bones[BONE.chest];
  const q = chest.getWorldQuaternion(new THREE.Quaternion());
  return { at: chest.getWorldPosition(new THREE.Vector3()), right: new THREE.Vector3(1, 0, 0).applyQuaternion(q), fwd: new THREE.Vector3(0, 0, 1).applyQuaternion(q) };
}

describe("hair in the game's activities", () => {
  it("on the phone, sweeps the hair on the phone's side back behind the shoulder: never flung out sideways as the arm comes up", () => {
    for (const hair of ["long", "waves"] as const) {
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      const rig = figure.swing.hair as HairRig;
      poseFigure(figure, "idle", 0, 0, 0);
      settle(figure);
      // The arm comes up over a second, as the call clip brings it, and the call is held.
      for (let f = 0; f <= 150; f++) {
        blend(figure, "idle", "call", Math.min(1, f / 60), f / 60);
        swingFigure(figure, figure.group, 0, 1 / 60);
        const { at, right } = chestFrame(figure);
        const across = (p: THREE.Vector3) => Math.abs(p.clone().sub(at).dot(right));
        const shoulders = Math.max(across(figure.bones[BONE.armL].getWorldPosition(new THREE.Vector3())), across(figure.bones[BONE.armR].getWorldPosition(new THREE.Vector3())));
        rig.spec.chains.forEach((_, k) => {
          // (Swept back, it passes over the top of the shoulder: never more than a few centimetres out past it.)
          for (const p of joints(figure, k)) expect(across(p) - shoulders, `${hair} frame ${f}: chain ${k} out past the shoulder`).toBeLessThan(0.06);
        });
      }
      // Held at the ear, the hair in front on the phone's side (the right) hangs behind the shoulder.
      const { at, fwd } = chestFrame(figure);
      const shoulder = figure.bones[BONE.armR].getWorldPosition(new THREE.Vector3());
      const inv = figure.group.getObjectByName("head-shape")!.matrixWorld.clone().invert();
      let tucked = 0;
      rig.spec.chains.forEach((_, k) => {
        const root = rig.uniforms.rest[k * (L + 1)];
        if (!rig.spec.front[k] || root.x - rig.spec.centre[0] > 0) return;
        tucked++;
        const tip = joints(figure, k)[L - 1];
        expect(tip.clone().sub(shoulder).dot(fwd), `${hair}: chain ${k} still in front of the shoulder`).toBeLessThan(0);
        void inv;
        void at;
      });
      expect(tucked, hair).toBeGreaterThan(0);
      // And the other side is left in front.
      rig.spec.chains.forEach((_, k) => {
        const root = rig.uniforms.rest[k * (L + 1)];
        if (!rig.spec.front[k] || root.x - rig.spec.centre[0] < 0) return;
        const left = figure.bones[BONE.armL].getWorldPosition(new THREE.Vector3());
        expect(joints(figure, k)[L - 1].clone().sub(left).dot(fwd), `${hair}: chain ${k} on the free side`).toBeGreaterThan(0);
      });
      // Put down, the hair comes back over the shoulder in front.
      for (let f = 0; f <= 120; f++) {
        blend(figure, "call", "idle", Math.min(1, f / 60), f / 60);
        swingFigure(figure, figure.group, 0, 1 / 60);
      }
      rig.spec.chains.forEach((_, k) => {
        if (!rig.spec.front[k]) return;
        const side = figure.bones[rig.uniforms.rest[k * (L + 1)].x > rig.spec.centre[0] ? BONE.armL : BONE.armR].getWorldPosition(new THREE.Vector3());
        expect(joints(figure, k)[L - 1].clone().sub(side).dot(chestFrame(figure).fwd), `${hair}: chain ${k} back in front after the call`).toBeGreaterThan(0);
      });
      figure.dispose();
    }
  }, 240000);

  it("asleep on the bed, lays the hair behind the head on the bed's pillow", () => {
    for (const [hair, frame] of [["long", "feminine"], ["waves", "feminine"], ["long", "masculine"]] as const) {
      const figure = buildFigure(makeAppearance({ hair, frame, weight: 0.5 }));
      const rig = figure.swing.hair as HairRig;
      // As the game holds a sleeper on the mattress: the sleep pose, its hips and feet set down on the duvet.
      const wrapper = new THREE.Group();
      wrapper.add(figure.group);
      poseFigure(figure, "sleep", 0, 0, 0);
      wrapper.updateMatrixWorld(true);
      wrapper.position.y = MATTRESS_ABOVE_FLOOR - lieSupport(figure).y;
      const pillow = MATTRESS_ABOVE_FLOOR + PILLOW_ABOVE_MATTRESS;
      rig.setSupport(pillow);
      settle(figure, wrapper, 120);
      const head = figure.bones[BONE.head].getWorldPosition(new THREE.Vector3());
      let near = 0;
      rig.spec.chains.forEach((_, k) => {
        if (rig.spec.front[k]) return;
        joints(figure, k).forEach((p, j) => {
          // (Behind the head and the nape, on the pillow: further down it is under the shoulders, and out to
          // the side it rests on the tops of the shoulders.)
          if (j < 1 || p.distanceTo(head) > 0.2 || Math.abs(p.x - head.x) > 0.1) return;
          near++;
          expect(Math.abs(p.y - pillow), `${hair} ${frame}: chain ${k} joint ${j + 1} off the pillow`).toBeLessThan(0.015);
        });
      });
      expect(near, hair).toBeGreaterThan(3);
      figure.dispose();
    }
  }, 120000);

  it("leaning back on a lounge, lays the hair behind on the backrest: not through it, nor hanging off behind it", () => {
    for (const hair of ["long", "waves", "bob"] as const satisfies readonly HairStyle[]) {
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      const rig = figure.swing.hair as HairRig;
      poseFigure(figure, "recline", 0, 0, 0);
      figure.group.rotation.x = -0.3;
      rig.setBackrest(true);
      settle(figure, figure.group, 120);
      const u = rig.uniforms;
      expect(u.floor.w, hair).toBeGreaterThan(-100);
      const normal = new THREE.Vector3(u.floor.x, u.floor.y, u.floor.z);
      const locks = figure.group.getObjectByName("hair-locks") as THREE.Mesh;
      const pos = locks.geometry.getAttribute("position");
      const att = locks.geometry.getAttribute("hairRig");
      for (let i = 0; i < pos.count; i += 7) {
        if (att.getW(i) < 0.3) continue;
        const bent = deformHairPoint(u, [att.getX(i), att.getY(i), att.getZ(i), att.getW(i)], new THREE.Vector3().fromBufferAttribute(pos, i), new THREE.Vector3());
        expect(bent.dot(normal) - u.floor.w, `${hair}: hair through the backrest`).toBeGreaterThan(-1e-4);
      }
      // The long hair behind lies on it, its ends within a few centimetres.
      if (hair !== "bob") {
        const { at, fwd } = chestFrame(figure);
        const plane = Math.min(...rig.spec.chains.flatMap((_, k) => (rig.spec.front[k] ? [] : joints(figure, k).map((p) => p.clone().sub(at).dot(fwd)))));
        rig.spec.chains.forEach((_, k) => {
          if (rig.spec.front[k]) return;
          const tip = joints(figure, k)[L - 1].clone().sub(at).dot(fwd);
          expect(tip - plane, `${hair}: chain ${k} off the backrest`).toBeLessThan(0.04);
        });
      }
      // Up again, the backrest is gone.
      rig.setBackrest(false);
      figure.group.rotation.x = 0;
      poseFigure(figure, "idle", 0, 0, 0);
      settle(figure, figure.group, 60);
      expect(u.floor.w).toBeLessThan(-100);
      figure.dispose();
    }
  }, 120000);

  it("keeps long hair out of the clothed back when the head turns far: no hole through to the shirt", () => {
    const look = { hair: "long", topStyle: "croptop", bottomStyle: "jeans", necklace: "pendant" } as const;
    for (const [extra, turn] of [[{ frame: "feminine", weight: 0.5 }, 0.9], [{ frame: "feminine", weight: 0.5 }, -0.9], [{ frame: "feminine", weight: 0.9 }, 0.9], [{ frame: "masculine", weight: 0.9, muscle: 0.7 }, 0.9]] as const) {
      const figure = buildFigure(makeAppearance({ ...look, ...extra }));
      const rig = figure.swing.hair as HairRig;
      poseFigure(figure, "idle", 0, 0, 0);
      figure.bones[BONE.head].rotation.y += turn;
      settle(figure, figure.group, 120);
      figure.group.updateMatrixWorld(true);
      // Every hanging vertex, bent, carried back into the chest's rest frame and measured on the clothed body.
      const wear = figure.group.userData.wear as { solids: Field[]; person: { human: Parameters<typeof jointOf>[0] } };
      const J = new THREE.Vector3(...jointOf(wear.person.human, "chest"));
      const inv = figure.bones[BONE.chest].matrixWorld.clone().invert();
      const head = figure.group.getObjectByName("head-shape")!;
      const shoulderY = figure.plan.marks.shoulderY;
      const locks = figure.group.getObjectByName("hair-locks") as THREE.Mesh;
      const pos = locks.geometry.getAttribute("position");
      const att = locks.geometry.getAttribute("hairRig");
      let inside = 0, worst = 0;
      for (let i = 0; i < pos.count; i += 3) {
        if (att.getW(i) < 0.3) continue;
        const b = deformHairPoint(rig.uniforms, [att.getX(i), att.getY(i), att.getZ(i), att.getW(i)], new THREE.Vector3().fromBufferAttribute(pos, i), new THREE.Vector3()).applyMatrix4(head.matrixWorld).applyMatrix4(inv).add(J);
        // (Over the chest and the back, under the shoulders' tops: the part of the body the chest carries.)
        if (b.y > shoulderY || Math.abs(b.x) > Math.abs(figure.plan.joints[BONE.armL][0])) continue;
        let d = Infinity;
        for (const f of wear.solids) {
          if (b.x > f.ox && b.y > f.oy && b.z > f.oz && b.x < f.ox + (f.nx - 1) * f.cell && b.y < f.oy + (f.ny - 1) * f.cell && b.z < f.oz + (f.nz - 1) * f.cell) d = Math.min(d, sample(f, b.x, b.y, b.z));
        }
        if (d < -0.004) inside++;
        worst = Math.min(worst, d);
      }
      // (Before, a few hundred of these lay a centimetre or more inside the shirt, and it showed through.)
      expect(inside, `${JSON.stringify(extra)} turned ${turn}: hair inside the clothes`).toBeLessThan(5);
      expect(worst, `${JSON.stringify(extra)} turned ${turn}: deepest in the clothes`).toBeGreaterThan(-0.008);
      figure.dispose();
    }
  }, 240000);

  it("steps the hair finely only where it is seen close: half beyond, a quarter off the screen", () => {
    const camera = new THREE.PerspectiveCamera(50, 16 / 9, 0.1, 300);
    camera.position.set(0, 1.6, 0);
    camera.lookAt(0, 1.6, -1);
    camera.updateMatrixWorld();
    expect(hairQuality(new THREE.Vector3(0, 1.6, -2.5), camera, 720)).toBe(1);
    expect(hairQuality(new THREE.Vector3(0.3, 1.5, -12), camera, 720)).toBe(0.5);
    // (Far, but on a big screen still large enough to see the hair move.)
    expect(hairQuality(new THREE.Vector3(0, 1.6, -5), camera, 2160)).toBe(1);
    expect(hairQuality(new THREE.Vector3(0, 1.6, 3), camera, 720)).toBe(0.25);
    expect(hairQuality(new THREE.Vector3(40, 1.6, -3), camera, 720)).toBe(0.25);
  });
});
