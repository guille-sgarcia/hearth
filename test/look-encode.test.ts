import { describe, expect, it } from "vitest";
import { decodeMarks, decodeTattoos, encodeMarks, encodeTattoos } from "../src/sim/look/encode";
import type { PersonLook } from "../src/sim/look/types";
import { FIXTURE } from "./look-fixture";

describe("encode", () => {
  it("round-trips tattoos and keeps zone order whatever the insertion order", () => {
    const a: PersonLook["tattoos"] = {
      nape: { id: "tattoo.fixture-rose", amount: 0.5, scale: 1.2, turn: -0.25, mirror: true },
      upperArmL: { id: "tattoo.fixture-rose", amount: 1, scale: 1, turn: 0, c: { ink: "#AA0000" } },
    };
    const b: PersonLook["tattoos"] = { upperArmL: a.upperArmL, nape: a.nape };
    const text = encodeTattoos(a, FIXTURE);
    expect(text).toBe(encodeTattoos(b, FIXTURE));
    expect(decodeTattoos(text)).toEqual([
      { zone: "upperArmL", design: "tattoo.fixture-rose", ink: "#aa0000", amount: 1, scale: 1, turn: 0, mirror: false },
      { zone: "nape", design: "tattoo.fixture-rose", ink: "#1a1a1a", amount: 0.5, scale: 1.2, turn: -0.25, mirror: true },
    ]);
    expect(encodeTattoos({}, FIXTURE)).toBe("");
    expect(decodeTattoos("")).toEqual([]);
  });

  it("round-trips marks without freckles, in slot order", () => {
    const d: PersonLook["details"] = {
      scar: { id: "detail.fixture-mole", amount: 0.33333, c: { primary: "#102030" } },
      moles: { id: "detail.fixture-mole", amount: 0.7 },
      freckles: { id: "detail.freckles", amount: 0.4 },
    };
    const text = encodeMarks(d, FIXTURE);
    expect(text).toBe(encodeMarks({ moles: d.moles, freckles: d.freckles, scar: d.scar }, FIXTURE));
    expect(decodeMarks(text)).toEqual([
      { slot: "moles", style: "detail.fixture-mole", colour: "#3a2a20", amount: 0.7 },
      { slot: "scar", style: "detail.fixture-mole", colour: "#102030", amount: 0.333 },
    ]);
  });
});
