import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { HAIR_STYLES, BOTTOM_STYLES, SHOE_STYLES, TOP_STYLES, makeAppearance, randomAppearance, type Appearance } from "../src/sim/appearance";
import { BONE, planBody, skinWeights } from "../src/view/figure/body";
import { buildField, meshField, sphere, type Surface } from "../src/view/figure/field";
import { buildOutfit, shoeLift } from "../src/view/figure/outfit";
import { buildFoot } from "../src/view/figure/foot";
import { planHair } from "../src/view/figure/hair";
import { Swing, makeChain } from "../src/view/figure/swing";
import { faceMoves, planHead, sculptHead } from "../src/view/figure/head";

function bounds(surface: Surface): { min: number[]; max: number[] } {
  const min = [Infinity, Infinity, Infinity];
  const max = [-Infinity, -Infinity, -Infinity];
  for (let i = 0; i < surface.positions.length; i++) {
    min[i % 3] = Math.min(min[i % 3], surface.positions[i]);
    max[i % 3] = Math.max(max[i % 3], surface.positions[i]);
  }
  return { min, max };
}

function sculpt(look: Appearance) {
  const plan = planBody(look, shoeLift(look.shoeStyle));
  const field = buildField(plan.min, plan.max, 0.012, plan.ops);
  return { plan, field, surface: meshField(field) };
}

describe("sculpted figure", () => {
  it("meshes a sphere as a closed surface with outward normals", () => {
    const surface = meshField(buildField([-0.3, -0.3, -0.3], [0.3, 0.3, 0.3], 0.02, [{ shape: sphere([0, 0, 0], 0.2), mode: "add", k: 0 }]));
    expect(surface.indices.length).toBeGreaterThan(600);
    for (let i = 0; i < surface.positions.length; i += 3) {
      const [x, y, z] = [surface.positions[i], surface.positions[i + 1], surface.positions[i + 2]];
      const r = Math.hypot(x, y, z);
      expect(r).toBeGreaterThan(0.185);
      expect(r).toBeLessThan(0.215);
      expect((x * surface.normals[i] + y * surface.normals[i + 1] + z * surface.normals[i + 2]) / r).toBeGreaterThan(0.9);
    }
    // Every edge is shared by exactly two triangles.
    const edges = new Map<string, number>();
    for (let t = 0; t < surface.indices.length; t += 3) {
      for (let e = 0; e < 3; e++) {
        const a = surface.indices[t + e], b = surface.indices[t + ((e + 1) % 3)];
        const key = a < b ? `${a}-${b}` : `${b}-${a}`;
        edges.set(key, (edges.get(key) ?? 0) + 1);
      }
    }
    expect([...edges.values()].every((count) => count === 2)).toBe(true);
  });

  it("stands on the ground as one body of human size", () => {
    const { plan, surface } = sculpt(makeAppearance({ shoeStyle: "barefoot" }));
    const box = bounds(surface);
    // The body ends at the ankle; the foot, sculpted separately, reaches the ground.
    expect(box.min[1]).toBeLessThan(0.1);
    const sole = bounds(buildFoot(makeAppearance({ shoeStyle: "barefoot" }), plan, 1)[0].surface).min[1];
    expect(sole).toBeGreaterThan(-0.004);
    expect(sole).toBeLessThan(0.012);
    expect(box.max[1]).toBeGreaterThan(1.45);
    expect(Math.abs(box.min[0] + box.max[0])).toBeLessThan(0.03);
    expect(plan.marks.headPivot[1] * plan.marks.scale).toBeGreaterThan(1.4);
    expect(plan.marks.headPivot[1] * plan.marks.scale).toBeLessThan(1.6);
  });

  it("answers the sliders", () => {
    const base = makeAppearance();
    const heavy = planBody(makeAppearance({ weight: 1 })).marks;
    const light = planBody(makeAppearance({ weight: 0 })).marks;
    expect(heavy.waistHalf).toBeGreaterThan(light.waistHalf * 1.3);
    expect(planBody(makeAppearance({ hips: 1 })).marks.hipHalf).toBeGreaterThan(planBody(makeAppearance({ hips: 0 })).marks.hipHalf * 1.2);
    expect(planBody(makeAppearance({ height: 1 })).marks.scale).toBeGreaterThan(planBody(makeAppearance({ height: 0 })).marks.scale * 1.1);
    expect(planBody(makeAppearance({ frame: "masculine" })).marks.shoulder[0]).toBeGreaterThan(planBody(base).marks.shoulder[0]);
    expect(planBody(base, shoeLift("heels")).marks.hipY).toBeGreaterThan(planBody(base, 0).marks.hipY + 0.05);
    const neck = { from: [0, -0.1, 0] as const, to: [0, 0.03, 0] as const, r0: 0.045, r1: 0.042 };
    expect(planHead(makeAppearance({ eyeSpacing: 1 }), neck).eye.x).toBeGreaterThan(planHead(makeAppearance({ eyeSpacing: 0 }), neck).eye.x);
  });

  it("ties each limb to its own bones", () => {
    const { plan } = sculpt(makeAppearance());
    const bones = [0, 0, 0, 0];
    const weights = [0, 0, 0, 0];
    const at = (p: readonly [number, number, number]) => skinWeights(plan, p[0], p[1], p[2], bones, weights);
    const m = plan.marks;
    at([(m.elbow[0] + m.wrist[0]) / 2, (m.elbow[1] + m.wrist[1]) / 2, 0]);
    expect(bones[0]).toBe(BONE.foreL);
    expect(weights[0]).toBeGreaterThan(0.9);
    at([-m.knee[0], (m.knee[1] + m.hip[1]) / 2, 0]);
    expect(bones[0]).toBe(BONE.legR);
    at([m.elbow[0], m.elbow[1], m.elbow[2]]);
    expect(new Set([bones[0], bones[1]])).toEqual(new Set([BONE.armL, BONE.foreL]));
    expect(weights[0] + weights[1] + weights[2] + weights[3]).toBeCloseTo(1, 5);
  });

  it("cuts every garment, shoe, and hairstyle", () => {
    const { plan, field } = sculpt(makeAppearance());
    for (const topStyle of TOP_STYLES) {
      const outfit = buildOutfit(makeAppearance({ topStyle, bottomStyle: "jeans", shoeStyle: "barefoot" }), plan, field);
      expect(outfit.garments.length).toBeGreaterThan(0);
      for (const garment of outfit.garments) expect(garment.surface.indices.length, `${topStyle}/${garment.name}`).toBeGreaterThan(300);
      // The chest is under cloth; the face is not.
      expect(outfit.covered(0, plan.marks.ribY, 0.02)).toBe(true);
      expect(outfit.covered(0, plan.marks.headPivot[1] + 0.1, 0.05)).toBe(false);
    }
    for (const bottomStyle of BOTTOM_STYLES) {
      const outfit = buildOutfit(makeAppearance({ topStyle: "tee", bottomStyle, shoeStyle: "barefoot" }), plan, field);
      const piece = outfit.garments.find((garment) => garment.name === bottomStyle);
      expect(piece, bottomStyle).toBeTruthy();
      const box = bounds(piece!.surface);
      expect(box.max[1]).toBeGreaterThan(plan.marks.hipY);
      expect(box.max[1]).toBeLessThan(plan.marks.waistY + 0.05);
    }
    for (const shoeStyle of SHOE_STYLES) {
      const look = makeAppearance({ shoeStyle });
      const shod = sculpt(look);
      const pieces = buildFoot(look, shod.plan, 1);
      const names = pieces.map((piece) => piece.name);
      // Bare skin shows unless the shoe closes over the whole foot.
      expect(names.includes("foot"), shoeStyle).toBe(shoeStyle !== "sneakers" && shoeStyle !== "boots");
      expect(names.includes(shoeStyle), shoeStyle).toBe(shoeStyle !== "barefoot");
      for (const piece of pieces) {
        const box = bounds(piece.surface);
        expect(piece.surface.indices.length, `${shoeStyle}/${piece.name}`).toBeGreaterThan(600);
        expect(box.min[1], `${shoeStyle}/${piece.name}`).toBeGreaterThan(-0.004);
        expect(box.min[0], `${shoeStyle}/${piece.name}`).toBeGreaterThan(0);
      }
      const heeled = buildFoot(makeAppearance({ shoeStyle: "heels" }), sculpt(makeAppearance({ shoeStyle: "heels" })).plan, 1).find((piece) => piece.name === "foot")!;
      const flat = buildFoot(makeAppearance({ shoeStyle: "barefoot" }), sculpt(makeAppearance({ shoeStyle: "barefoot" })).plan, 1).find((piece) => piece.name === "foot")!;
      expect(bounds(heeled.surface).max[1]).toBeGreaterThan(bounds(flat.surface).max[1] + 0.04);
    }
    const head = planHead(makeAppearance(), { from: [0, -0.1, 0], to: [0, 0.03, 0], r0: 0.045, r1: 0.042 });
    for (const hair of HAIR_STYLES) {
      const hairPlan = planHair(makeAppearance({ hair }), head);
      if (hair === "bald") expect(hairPlan).toBeNull();
      else expect(meshField(buildField(hairPlan!.min, hairPlan!.max, 0.008, hairPlan!.ops)).indices.length, hair).toBeGreaterThan(500);
    }
  });

  it("moves the face without tearing it", () => {
    const head = planHead(makeAppearance(), { from: [0, -0.1, 0], to: [0, 0.03, 0], r0: 0.04, r1: 0.037 });
    const surface = meshField(sculptHead(head).field);
    const moves = faceMoves(head, surface.positions);
    const reach = (move: Float32Array, pick: (x: number, y: number, z: number) => boolean): number => {
      let most = 0;
      for (let i = 0; i < move.length; i += 3) {
        if (pick(surface.positions[i], surface.positions[i + 1], surface.positions[i + 2])) most = Math.max(most, Math.hypot(move[i], move[i + 1], move[i + 2]));
      }
      return most;
    };
    const { y: mouthY, half } = head.mouth;
    // The jaw drops the chin by more than a centimetre and leaves the brow and the back of the head alone.
    expect(reach(moves.jaw, (_x, y, z) => y < mouthY - 0.012 && z > 0.04)).toBeGreaterThan(0.01);
    expect(reach(moves.jaw, (_x, y) => y > head.eye.y)).toBe(0);
    expect(reach(moves.jaw, (_x, _y, z) => z < -0.02)).toBe(0);
    // A smile lifts the corners of the mouth; raised brows move the brow, not the mouth.
    expect(reach(moves.smile, (x, y) => Math.abs(Math.abs(x) - half) < 0.004 && Math.abs(y - mouthY) < 0.006)).toBeGreaterThan(0.004);
    expect(reach(moves.browUp, (_x, y) => Math.abs(y - head.eye.y - 0.0175) < 0.004)).toBeGreaterThan(0.003);
    expect(reach(moves.browUp, (_x, y) => y < mouthY + 0.01)).toBeLessThan(0.0003);
    // Nothing moves far enough to turn the surface inside out.
    for (const move of Object.values(moves)) expect(reach(move, () => true)).toBeLessThan(0.03);
  });

  it("swings a hanging weight behind a walk and lets it settle", () => {
    const stopAtBody = (offset: THREE.Vector3) => {
      offset.z = Math.min(offset.z, 0.008);
    };
    const chain = makeChain(new THREE.Vector3(0, 0.1, -0.09), [new THREE.Vector3(0, -0.07, -0.1), new THREE.Vector3(0, -0.25, -0.1)], stopAtBody);
    const swing = new Swing([chain]);
    const place = new THREE.Vector3(0, 1.5, 0);
    const facing = Math.PI / 2;
    const tip = chain.offsets[1];
    // Walking forward, the tip trails behind, further than the weight above it.
    for (let i = 0; i < 90; i++) {
      place.x += 1.7 / 60;
      swing.update(1 / 60, place, facing, 1);
    }
    expect(tip.z).toBeLessThan(-0.05);
    expect(tip.z).toBeLessThan(chain.offsets[0].z);
    expect(Math.abs(tip.x)).toBeLessThan(0.002);
    // On stopping it swings forward past where it hangs, but not into the body.
    let furthest = -1;
    for (let i = 0; i < 40; i++) {
      swing.update(1 / 60, place, facing, 1);
      furthest = Math.max(furthest, tip.z);
    }
    expect(furthest).toBeGreaterThan(0);
    expect(furthest).toBeLessThanOrEqual(0.008 + 1e-6);
    // Then it comes to rest.
    for (let i = 0; i < 400; i++) swing.update(1 / 60, place, facing, 1);
    expect(tip.length()).toBeLessThan(0.002);
    // A link never stretches.
    const link = chain.weights[1].p.distanceTo(chain.weights[0].p);
    expect(link).toBeCloseTo(0.18, 3);
  });

  it("draws the same stranger from the same seed", () => {
    const roll = (seed: number) => {
      let state = seed;
      return randomAppearance(() => {
        state = (state * 1664525 + 1013904223) >>> 0;
        return state / 4294967296;
      });
    };
    expect(roll(11)).toEqual(roll(11));
    expect(roll(11)).not.toEqual(roll(12));
    const look = roll(5);
    for (const key of ["height", "weight", "eyeSize", "lips"] as const) {
      expect(look[key]).toBeGreaterThanOrEqual(0);
      expect(look[key]).toBeLessThanOrEqual(1);
    }
  });
});
