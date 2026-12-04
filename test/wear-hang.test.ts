import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance } from "../src/sim/appearance";
import type { RenderLook } from "../src/sim/look/render";
import { BONE } from "../src/view/figure/body";
import { buildFigure, renderLookOf, type Figure } from "../src/view/figure/build";
import { loadHumanAsset } from "../src/view/figure/human";
import { shapePerson } from "../src/view/figure/person";
import { lobeSpot } from "../src/view/figure/wear/earrings";
import { glassesFit } from "../src/view/figure/wear/glasses";
import { hangAll, makeHanger } from "../src/view/figure/wear/hang";
import type { WearContext } from "../src/view/figure/wear/pin";

beforeAll(async () => {
  await loadHumanAsset();
});

const contextFor = (look: RenderLook): WearContext => {
  const person = shapePerson(look);
  return { person, plan: person.plan, bones: [], solids: [], influences: () => undefined };
};

/** The swinging pivots of a figure's hanging pieces (a group whose only child is the piece). */
function pivots(figure: Figure, name: string): THREE.Object3D[] {
  const out: THREE.Object3D[] = [];
  figure.group.traverse((o) => {
    if (o.name === name && !(o as THREE.Mesh).isMesh && o.parent && (o.parent as THREE.Bone).isBone && o.children.length === 1 && !(o.children[0] as THREE.Mesh).isMesh) out.push(o);
  });
  return out;
}

/** Which way a pivot's piece hangs, in the world. */
function hangDir(pivot: THREE.Object3D): THREE.Vector3 {
  pivot.updateWorldMatrix(true, false);
  const q = pivot.getWorldQuaternion(new THREE.Quaternion());
  return new THREE.Vector3(0, -1, 0).applyQuaternion(q);
}

/** One frame as the game runs it: the pendulums stepped by dt, then the figure settled. */
function frame(figure: Figure, dt: number): void {
  figure.swing.tick(dt);
  figure.settle();
}

const down = new THREE.Vector3(0, -1, 0);
const degrees = (a: THREE.Vector3, b: THREE.Vector3) => (a.angleTo(b) * 180) / Math.PI;

describe("wear: hanging pieces", () => {
  it("a pendulum hangs along world gravity from a turned bone and stays out of the plane it is kept from", () => {
    const bone = new THREE.Bone();
    const pivot = new THREE.Group();
    pivot.position.set(0.09, 0, 0);
    bone.add(pivot);
    const hanger = makeHanger(pivot, 0.02, new THREE.Vector3(1, 0, 0), -0.2);
    bone.rotation.z = -0.5;
    hangAll([hanger], 0);
    expect(degrees(hangDir(pivot), down)).toBeLessThan(1);
    // Turned the other way the piece would hang in toward the head: it stops at the plane.
    hanger.ready = 0;
    bone.rotation.z = 1.2;
    hangAll([hanger], 0);
    const local = new THREE.Vector3(0, -1, 0).applyQuaternion(pivot.quaternion);
    expect(local.x).toBeGreaterThanOrEqual(-0.2 - 1e-6);
  });

  it("hoops and drops hang straight down whatever the head does, swing when it moves, and come to rest", () => {
    for (const frameKind of ["feminine", "masculine"] as const) {
      const look = { ...renderLookOf(makeAppearance({ frame: frameKind, hair: "buzz" })), earL: "hoop" as const, earR: "drop" as const };
      const figure = buildFigure(look);
      const hanging = pivots(figure, "earring");
      expect(hanging.length).toBe(2);
      const head = figure.bones[BONE.head];
      // Tilted toward the left shoulder, pitched down, then up: still straight down in the world.
      for (const [x, z] of [[0, -0.45], [0.5, 0], [-0.45, 0.2]]) {
        head.rotation.set(x, 0, z);
        // (Two seconds held there, for the swing the turn set off to die away.)
        for (let i = 0; i < 120; i++) frame(figure, 1 / 60);
        for (const p of hanging) {
          const d = hangDir(p);
          // (The ear going up toward the shoulder may push the piece off straight down, never into the head.)
          const local = d.clone().applyQuaternion(head.getWorldQuaternion(new THREE.Quaternion()).invert());
          const side = Math.sign(p.position.x);
          expect(local.x * side, "not in through the jaw or neck").toBeGreaterThanOrEqual(-0.21);
          if (local.x * side > -0.19) expect(degrees(d, down), `${frameKind} hangs down at head ${x},${z}`).toBeLessThan(2);
        }
      }
      // A shake of the head swings the pieces off straight down a little; let go, they settle.
      head.rotation.set(0, 0, 0);
      frame(figure, 1 / 60);
      let most = 0;
      for (let i = 0; i < 60; i++) {
        head.rotation.y = Math.sin(i * 0.16) * 0.4;
        head.rotation.z = Math.sin(i * 0.16) * 0.15;
        frame(figure, 1 / 60);
        for (const p of hanging) most = Math.max(most, degrees(hangDir(p), down));
      }
      expect(most, "it swings").toBeGreaterThan(2);
      expect(most, "but only a little").toBeLessThan(60);
      for (let i = 0; i < 240; i++) frame(figure, 1 / 60);
      for (const p of hanging) expect(degrees(hangDir(p), down), "comes to rest").toBeLessThan(1.5);
      figure.dispose();
    }
  }, 120000);

  it("a pendant lies on the chest, never in it, standing or lying on the back", () => {
    const figure = buildFigure({ ...renderLookOf(makeAppearance({ hair: "buzz", topStyle: "tank" })), necklace: "pendant" });
    const [pendant] = pivots(figure, "necklace");
    expect(pendant).toBeDefined();
    const chest = figure.bones[BONE.chest];
    const inChest = () => new THREE.Vector3(0, -1, 0).applyQuaternion(pendant.quaternion);
    figure.settle();
    // Standing: hanging down the chest, leaning out with it.
    expect(inChest().y).toBeLessThan(-0.6);
    expect(inChest().z).toBeGreaterThan(0);
    // Lying on the back: gravity is into the chest, so it lies along it.
    figure.group.rotation.x = -Math.PI / 2;
    for (let i = 0; i < 120; i++) frame(figure, 1 / 60);
    const kept = pendant.userData.keepOut as { normal: THREE.Vector3; min: number };
    expect(kept.normal.z, "kept from the chest's front").toBeGreaterThan(0.5);
    expect(inChest().dot(kept.normal), "not into the chest").toBeGreaterThan(kept.min - 0.01);
    // (Lying along it toward the neck, not hanging down the body as it did standing.)
    expect(inChest().y).toBeGreaterThan(-0.6);
    expect(chest.parent).toBeTruthy();
    figure.dispose();
  }, 60000);
});

describe("wear: fitted to the sculpted face", () => {
  it("pierces each lobe a few millimetres above its edge, inside it", () => {
    for (const patch of [{}, { frame: "masculine" as const, ears: 1, earLobe: 1 }, { ears: 0, earHeight: 1 }]) {
      const ctx = contextFor(renderLookOf(makeAppearance(patch)));
      for (const side of [1, -1] as const) {
        const spot = lobeSpot(ctx, side);
        expect(spot.hole[1] - spot.bottom).toBeGreaterThan(0.0015);
        expect(spot.hole[1] - spot.bottom).toBeLessThan(0.008);
        expect(Math.abs(spot.hole[0])).toBeLessThanOrEqual(Math.abs(spot.face[0]));
        expect(spot.normal[0] * side).toBeGreaterThan(0.2);
      }
    }
  }, 60000);

  it("rests the glasses' bridge on the nose and the arms on the ears' roots, close to the head", () => {
    for (const patch of [{}, { frame: "masculine" as const, headSize: 1, noseSize: 1 }, { headSize: 0, noseSize: 0, eyeSpacing: 0 }]) {
      const ctx = contextFor(renderLookOf(makeAppearance(patch)));
      const { person } = ctx;
      const P = person.human.positions;
      for (const style of ["round", "rect", "cat", "aviator"] as const) {
        const fit = glassesFit(person, style);
        let nose = -Infinity;
        for (let v = 0; v < person.major.length; v++) {
          if (person.major[v] !== BONE.head || Math.abs(P[v * 3]) > 0.006 || Math.abs(P[v * 3 + 1] - (fit.centre[0][1] + fit.h * 0.3)) > 0.004) continue;
          nose = Math.max(nose, P[v * 3 + 2]);
        }
        // On the nose: neither in it nor floating off it.
        expect(fit.bridgeZ - nose).toBeGreaterThan(0.0005);
        expect(fit.bridgeZ - nose).toBeLessThan(0.0035);
        // The lenses no more than 2 cm before the eye's surface.
        expect(fit.z - (person.eyes.centre[0][2] + person.eyes.radius)).toBeLessThan(0.02);
        for (const [i, arm] of fit.arms.entries()) {
          const s = i === 0 ? 1 : -1;
          const rest = arm[arm.length - 2];
          // The ear's rim stands out from the head: the arm rests in under it, not out on it.
          let rim = 0;
          for (let v = 0; v < person.ear.length; v++) if (person.ear[v] > 0.5 && P[v * 3] * s > 0) rim = Math.max(rim, Math.abs(P[v * 3]));
          expect(Math.abs(rest[0])).toBeLessThan(rim - 0.006);
        }
      }
    }
  }, 120000);
});
