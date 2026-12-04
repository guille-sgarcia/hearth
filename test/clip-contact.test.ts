import { beforeAll, describe, expect, it } from "vitest";
import * as THREE from "three";
import { makeAppearance } from "../src/sim/appearance";
import type { SimObject } from "../src/sim/types";
import { loadHumanAsset } from "../src/view/figure/human";
import { poseFigure } from "../src/view/character";
import { planContact, planLie } from "../src/view/clip-contact";
import type { ContactProbe } from "../src/view/contact-probe";
import { reachArm } from "../src/view/reach";
import { foldSeat, soleLocal } from "../src/view/seat-contact";
import { figureFor, wrapped } from "./posed-figure";

beforeAll(async () => {
  await loadHumanAsset();
});

const FLOOR = 0.34;

/** Boxes standing on the floor, each with a flat top: a probe over them, as the drawn furniture gives. */
type Box = { x0: number; x1: number; z0: number; z1: number; top: number };
function boxProbe(boxes: Box[]): ContactProbe {
  return (_id, x, z, from, to) => {
    let best: number | null = null;
    for (const box of boxes) {
      if (x < box.x0 || x > box.x1 || z < box.z0 || z > box.z1) continue;
      const top = box.top + FLOOR;
      if (top > from || top < to) continue;
      if (best === null || top > best) best = top;
    }
    return best;
  };
}

function piece(id: string, kind: string, useX: number, useZ: number): SimObject {
  return { id, kind, label: id, x: 0, z: 0, useX, useZ } as unknown as SimObject;
}

// A double bed along z, its headboard at -z, two pillows, got into from its foot (+z).
const MATTRESS: Box = { x0: -0.7, x1: 0.7, z0: -1, z1: 1, top: 0.53 };
const BED: Box[] = [
  MATTRESS,
  { x0: -0.7, x1: 0.7, z0: -1.06, z1: -1, top: 0.89 },
  { x0: 0.08, x1: 0.62, z0: -0.95, z1: -0.62, top: 0.63 },
  { x0: -0.62, x1: -0.08, z0: -0.95, z1: -0.62, top: 0.63 },
];

describe("lying contact", () => {
  it("lies along a bed with the head on a pillow at the headboard end", () => {
    const plan = planLie(piece("bed", "bed", 0, 1.4), boxProbe(BED), FLOOR, false);
    expect(plan).not.toBeNull();
    if (!plan) return;
    // Head end toward the headboard: the lying line runs toward the foot (+z).
    expect(plan.az).toBeCloseTo(1, 3);
    expect(plan.headZ).toBeGreaterThan(-0.95);
    expect(plan.headZ).toBeLessThan(-0.62);
    // On a pillow (not on the gap between the two), and that pillow's top is what the head meets.
    expect(Math.abs(plan.headX)).toBeGreaterThan(0.08);
    expect(Math.abs(plan.headX)).toBeLessThan(0.62);
    expect(plan.bed).toBeCloseTo(FLOOR + 0.53, 3);
    expect(plan.pillow).toBeCloseTo(FLOOR + 0.63, 3);
    expect(plan.length).toBeGreaterThan(1.5);
  });

  it("gets in from the free side of a bed standing against a wardrobe", () => {
    const wardrobe: Box = { x0: -1.5, x1: -0.8, z0: -1, z1: 1, top: 1.0 };
    const plan = planLie(piece("bed", "bed", 0, 1.4), boxProbe([...BED, wardrobe]), FLOOR, false);
    expect(plan).not.toBeNull();
    if (!plan) return;
    // Across toward +x, the side away from the wardrobe; the pillow taken is on that side too.
    expect(plan.sx).toBeCloseTo(1, 3);
    expect(plan.headX).toBeGreaterThan(0.08);
    // The entry edge is the mattress's +x side.
    expect(plan.headX + plan.edge).toBeCloseTo(0.7, 1);
  });

  it("lies along a lounge's seat, the head in from an arm, not on the back", () => {
    const lounge: Box[] = [
      { x0: -0.9, x1: 0.9, z0: -0.1, z1: 0.45, top: 0.31 },
      { x0: -0.9, x1: 0.9, z0: -0.45, z1: -0.1, top: 0.66 },
      { x0: -1.05, x1: -0.9, z0: -0.45, z1: 0.45, top: 0.51 },
      { x0: 0.9, x1: 1.05, z0: -0.45, z1: 0.45, top: 0.51 },
    ];
    const plan = planLie(piece("sofa", "sofa", 0, 1), boxProbe(lounge), FLOOR, true);
    expect(plan).not.toBeNull();
    if (!plan) return;
    expect(Math.abs(plan.ax)).toBeCloseTo(1, 3);
    expect(plan.bed).toBeCloseTo(FLOOR + 0.31, 3);
    expect(plan.headZ).toBeGreaterThan(-0.1);
    expect(plan.headZ).toBeLessThan(0.45);
    expect(Math.abs(plan.headX)).toBeGreaterThan(0.55);
    expect(Math.abs(plan.headX)).toBeLessThan(0.9);
  });

  it("lies along a two-cushion lounge, over the seam between the cushions, not down in it", () => {
    // Two seat cushions with a 16 cm wide groove between them, down near the frame.
    const lounge: Box[] = [
      { x0: -0.9, x1: -0.08, z0: -0.1, z1: 0.45, top: 0.44 },
      { x0: 0.08, x1: 0.9, z0: -0.1, z1: 0.45, top: 0.44 },
      { x0: -0.08, x1: 0.08, z0: -0.1, z1: 0.45, top: 0.28 },
      { x0: -0.9, x1: 0.9, z0: -0.45, z1: -0.1, top: 0.78 },
      { x0: -1.05, x1: -0.9, z0: -0.45, z1: 0.45, top: 0.62 },
      { x0: 0.9, x1: 1.05, z0: -0.45, z1: 0.45, top: 0.62 },
    ];
    const plan = planLie(piece("sofa", "sofa", 0, 1), boxProbe(lounge), FLOOR, true);
    expect(plan).not.toBeNull();
    if (!plan) return;
    expect(plan.bed).toBeCloseTo(FLOOR + 0.44, 3);
    expect(Math.abs(plan.ax)).toBeCloseTo(1, 3);
    // The whole seat, arm to arm, is lain along.
    expect(plan.length + plan.headRoom).toBeGreaterThan(1.6);
  });
});

describe("seat and stance contact", () => {
  it("sits back against a backrest it measures", () => {
    // A chair facing +z (the person sits facing +z): seat 0.47 high, backrest at z -0.2.
    const chair: Box[] = [
      { x0: -0.25, x1: 0.25, z0: -0.2, z1: 0.25, top: 0.47 },
      { x0: -0.25, x1: 0.25, z0: -0.26, z1: -0.2, top: 0.95 },
    ];
    const plan = planContact("sit", piece("chair", "chair", 0, 0.7), boxProbe(chair), FLOOR, 0, { x: 0, z: 0.1 }, 0.12, true);
    expect(plan.seat).toBeCloseTo(FLOOR + 0.47, 3);
    // The hips come back until the seat's back meets the backrest (the joint a seat's depth in front).
    expect(plan.hipZ).toBeLessThan(0.1);
    expect(plan.hipZ - 0.12).toBeGreaterThan(-0.2 - 0.03);
  });

  it("stands a little back from a counter, the hands on its top", () => {
    const counter: Box[] = [{ x0: -0.4, x1: 0.4, z0: -0.3, z1: 0.3, top: 0.86 }];
    // Used from +z: the person faces -z.
    const plan = planContact("rinse", piece("sink", "sink", 0, 0.9), boxProbe(counter), FLOOR, Math.PI, { x: 0, z: 0.5 }, 0.12, false);
    expect(plan.hipZ).toBeGreaterThan(0.3);
    expect(plan.hipZ).toBeLessThan(0.75);
    expect(plan.hands.length).toBe(2);
  });

  it("brings the knees up on a low seat, the soles on the floor", () => {
    const look = makeAppearance({ frame: "masculine", height: 0.8, weight: 0.4, topStyle: "tee", bottomStyle: "trousers", shoeStyle: "sneakers" });
    const figure = figureFor("low-seat", look);
    wrapped(figure);
    poseFigure(figure, "sit", 0, 0, 0);
    foldSeat(figure.bones, figure.plan, 0.3);
    const sole = soleLocal(figure.bones, figure.plan) * figure.plan.marks.scale;
    expect(Math.abs(sole)).toBeLessThan(0.02);
    // The thigh rises above level (knees up), not the legs out straight.
    expect(figure.bones.find((bone) => bone.name === "legL")!.rotation.x).toBeLessThan(-1.5);
  });

  it("reaches a hand to a point within the arm's length", () => {
    const look = makeAppearance({ frame: "feminine", height: 0.5, weight: 0.4, topStyle: "tee", bottomStyle: "jeans", shoeStyle: "sneakers" });
    const figure = figureFor("reach", look);
    const wrapper = wrapped(figure);
    poseFigure(figure, "idle", 0, 0, 0);
    wrapper.updateMatrixWorld(true);
    const bone = (name: string) => figure.bones.find((item) => item.name === name)!;
    const shoulder = bone("armR").getWorldPosition(new THREE.Vector3());
    const target = shoulder.clone().add(new THREE.Vector3(-0.05, -0.25, 0.3));
    reachArm(bone("armR"), bone("foreR"), bone("handR"), target, new THREE.Vector3(-1, -1, -0.3), 1);
    wrapper.updateMatrixWorld(true);
    expect(bone("handR").getWorldPosition(new THREE.Vector3()).distanceTo(target)).toBeLessThan(0.02);
  });
});
