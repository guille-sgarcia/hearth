import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { loadHumanAsset } from "../src/view/figure/human";
import { poseFigure } from "../src/view/character";
import { DESK_CHAIR_CUSHION, DINING_CUSHION, LOUNGE_CUSHION, cushionAboveFloor, foldSeat, soleLocal } from "../src/view/seat-contact";
import { figureFor, inGroup, posedVertices, wrapped } from "./posed-figure";

beforeAll(async () => {
  await loadHumanAsset();
});

const MIRA = makeAppearance({
  frame: "feminine", height: 0.48, weight: 0.42, muscle: 0.35, chest: 0.55, waist: 0.42, hips: 0.6,
  topStyle: "croptop", bottomStyle: "jeans", shoeStyle: "sneakers",
});

const SOLES: Appearance[] = [
  MIRA,
  makeAppearance({
    frame: "feminine", height: 0.3, weight: 0.3, muscle: 0.45, chest: 0.4, waist: 0.4, hips: 0.45,
    topStyle: "collar", bottomStyle: "skirt", shoeStyle: "flats",
  }),
  makeAppearance({
    frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoulders: 0.68, chest: 0.6, waist: 0.42, hips: 0.4,
    topStyle: "tee", bottomStyle: "trousers", shoeStyle: "sneakers",
  }),
];

describe("sit clip contact", () => {
  it("names a cushion for the lounge, the dining chair, and the desk chair", () => {
    expect(cushionAboveFloor({ id: "ash-sofa", kind: "sofa", label: "Lounge" })).toBe(LOUNGE_CUSHION);
    expect(cushionAboveFloor({ id: "ash-chair", kind: "sofa", label: "Dining chair" })).toBe(DINING_CUSHION);
    expect(cushionAboveFloor({ id: "ash-desk-chair", kind: "sofa", label: "Desk chair" })).toBe(DESK_CHAIR_CUSHION);
  });

  it("puts the clothed seat on each cushion and the sole on the floor", () => {
    const figure = figureFor("seat-mira", MIRA);
    wrapped(figure);
    const plan = figure.plan;
    const hipY = plan.marks.hipY;
    for (const cushion of [LOUNGE_CUSHION, DINING_CUSHION, DESK_CHAIR_CUSHION]) {
      poseFigure(figure, "sit", 0, 0, 0);
      foldSeat(figure.bones, plan, cushion);
      let low = Infinity;
      // The seat: skin and cloth under the hips (rest), wherever the sit has put it.
      for (const vertex of posedVertices(figure)) {
        const { x, y, z } = vertex.rest;
        if (y < hipY - 0.09 || y > hipY + 0.05 || Math.abs(x) > plan.marks.hipHalf + 0.02 || z > 0.04) continue;
        const at = inGroup(figure, vertex.world);
        if (at.y < low) low = at.y;
      }
      expect(Math.abs(low - cushion)).toBeLessThan(0.02);
      expect(Math.abs(soleLocal(figure.bones, plan) * plan.marks.scale)).toBeLessThan(0.015);
    }
    SOLES.forEach((look, index) => {
      const body = figureFor(`seat-${index}`, look);
      wrapped(body);
      for (const cushion of [LOUNGE_CUSHION, DINING_CUSHION, DESK_CHAIR_CUSHION]) {
        poseFigure(body, "sit", 0, 0, 0);
        foldSeat(body.bones, body.plan, cushion);
        expect(Math.abs(soleLocal(body.bones, body.plan) * body.plan.marks.scale)).toBeLessThan(0.015);
      }
    });
  }, 300000);
});
