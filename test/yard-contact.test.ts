import { describe, expect, it } from "vitest";
import {
  ashProps,
  foundationBox,
  innerHedge,
  lawnPieces,
  onSidewalk,
  propSpan,
  restSpan,
  stepBox,
  yardLots,
  type Span,
} from "../src/view/yard-contact.ts";

const ash = yardLots().find((lot) => lot.id === "ash-house");
if (!ash) throw new Error("missing ash");

function clear(span: Span): boolean {
  const found = foundationBox(ash!);
  const step = stepBox(ash!);
  const hits =
    span.maxX > found.minX && span.minX < found.maxX && span.maxZ > found.minZ && span.minZ < found.maxZ;
  const onStep = span.maxX > step.minX && span.minX < step.maxX && span.maxZ > step.minZ && span.minZ < step.maxZ;
  const sidewalk =
    span.minZ < innerHedge(ash!) ||
    onSidewalk(span.minX, span.minZ, ash!) ||
    onSidewalk(span.maxX, span.maxZ, ash!);
  return !hits && !onStep && !sidewalk;
}

describe("yard contact", () => {
  it("keeps the grill, hose, pots, chairs, mailbox, and bird bath on the grass", () => {
    const spans = ashProps().map((prop) => {
      const moved = restSpan(propSpan(prop), ash!);
      expect(moved.x).toBe(0);
      expect(moved.z).toBe(0);
      expect(moved.y).toBe(0);
      return propSpan(prop);
    });
    for (const span of spans) expect(clear(span)).toBe(true);
    for (let i = 0; i < spans.length; i += 1) {
      for (let j = i + 1; j < spans.length; j += 1) {
        const a = spans[i];
        const b = spans[j];
        const overlap = a.maxX > b.minX && a.minX < b.maxX && a.maxZ > b.minZ && a.minZ < b.maxZ;
        expect(overlap).toBe(false);
      }
    }
  });

  it("walks a sidewalk mailbox and a front-strip grill onto the grass", () => {
    const mail = restSpan({ minX: 7.12, maxX: 7.74, minZ: 1.48, maxZ: 1.79 }, ash!);
    const mailBox = { minX: 7.12 + mail.x, maxX: 7.74 + mail.x, minZ: 1.48 + mail.z, maxZ: 1.79 + mail.z };
    expect(mail.y).toBe(0);
    expect(clear(mailBox)).toBe(true);

    const grill = restSpan({ minX: 6.845, maxX: 7.455, minZ: 2.315, maxZ: 2.925 }, ash!);
    const grillBox = { minX: 6.845 + grill.x, maxX: 7.455 + grill.x, minZ: 2.315 + grill.z, maxZ: 2.925 + grill.z };
    expect(grill.y).toBe(0);
    expect(clear(grillBox)).toBe(true);
  });

  it("lays lawn pieces on y = 0 inside the fence", () => {
    const pieces = lawnPieces(ash!);
    expect(pieces.map((piece) => piece.name)).toEqual([
      "ash_lawn_front_w",
      "ash_lawn_front_e",
      "ash_lawn_west",
      "ash_lawn_east",
      "ash_lawn_back",
    ]);
    for (const piece of pieces) {
      expect(piece.y).toBe(0);
      const span = {
        minX: piece.x - piece.sx / 2,
        maxX: piece.x + piece.sx / 2,
        minZ: piece.z - piece.sz / 2,
        maxZ: piece.z + piece.sz / 2,
      };
      expect(clear(span), piece.name).toBe(true);
    }
  });
});
