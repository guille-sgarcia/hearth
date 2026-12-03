import { describe, expect, it } from "vitest";
import { DEFAULT_APPEARANCE } from "../src/sim/appearance";
import { lookFromV1 } from "../src/sim/look/migrate";
import { TATTOO_ZONES, type LookV2 } from "../src/sim/look/types";
import { validateLook, validateWearing, type IssueCode } from "../src/sim/look/validate";
import { FIXTURE, seq } from "./look-fixture";

const good = (): LookV2 => lookFromV1(DEFAULT_APPEARANCE, FIXTURE, seq(3));

function broken(fn: (raw: any) => void): unknown {
  const raw = JSON.parse(JSON.stringify(good()));
  fn(raw);
  return raw;
}

const FIXTURES: Record<Exclude<IssueCode, "bad-wearing">, unknown> = {
  "not-object": 42,
  "bad-version": broken((r) => { r.v = 1; }),
  "shape-range": broken((r) => { r.person.shape.weight = 3; }),
  "shape-missing": broken((r) => { delete r.person.shape.jaw; }),
  "bad-colour": broken((r) => { r.person.skin.tone = "pink"; }),
  "unknown-item": broken((r) => { r.person.hair = { id: "hair.nope" }; }),
  "wrong-slot": broken((r) => { r.outfits.everyday[0].wear.top = { id: "bottom.jeans" }; }),
  "variant-unknown": broken((r) => { r.outfits.everyday[0].wear.top = { id: "top.fixture-tee", v: { print: "plaid" } }; }),
  "planned-item": broken((r) => { r.person.piercings.noseL = { id: "pierce.fixture-stud" }; }),
  "full-with-separates": broken((r) => { r.outfits.everyday[0].wear.full = { id: "full.fixture-gown" }; }),
  "required-empty": broken((r) => { delete r.outfits.everyday[0].wear.shoes; }),
  "occasion-empty": broken((r) => { r.outfits.party = []; }),
  "too-many-outfits": broken((r) => { r.outfits.active = Array.from({ length: 7 }, (_, i) => ({ ...r.outfits.active[0], id: `a${i}` })); }),
  "duplicate-outfit-id": broken((r) => { r.outfits.formal = [r.outfits.formal[0], r.outfits.formal[0]]; }),
  "too-many-tattoos": broken((r) => {
    for (const zone of TATTOO_ZONES) r.person.tattoos[zone] = { id: "tattoo.fixture-rose", amount: 1, scale: 1, turn: 0 };
  }),
};

describe("validateLook", () => {
  it("accepts a good look with no issues and copies it", () => {
    const look = good();
    const { value, issues } = validateLook(look, FIXTURE);
    expect(issues).toEqual([]);
    expect(value).toEqual(look);
    expect(value).not.toBe(look);
    expect(value.person.shape).not.toBe(look.person.shape);
  });

  for (const [code, raw] of Object.entries(FIXTURES)) {
    it(`reports ${code} and repairs it`, () => {
      const { value, issues } = validateLook(raw, FIXTURE);
      expect(issues.map((i) => i.code)).toContain(code);
      expect(validateLook(value, FIXTURE).issues).toEqual([]);
    });
  }

  it("repairs in the expected ways", () => {
    expect(validateLook(FIXTURES["too-many-outfits"], FIXTURE).value.outfits.active).toHaveLength(5);
    const dup = validateLook(FIXTURES["duplicate-outfit-id"], FIXTURE).value.outfits.formal;
    expect(new Set(dup.map((o) => o.id)).size).toBe(2);
    expect(Object.keys(validateLook(FIXTURES["too-many-tattoos"], FIXTURE).value.person.tattoos)).toHaveLength(8);
    const full = validateLook(FIXTURES["full-with-separates"], FIXTURE).value.outfits.everyday[0].wear;
    expect(full.full?.id).toBe("full.fixture-gown");
    expect(full.top).toBeUndefined();
    expect(full.bottom).toBeUndefined();
    expect(validateLook(FIXTURES["shape-range"], FIXTURE).value.person.shape.weight).toBe(1);
    expect(validateLook(FIXTURES["required-empty"], FIXTURE).value.outfits.everyday[0].wear.shoes).toBeTruthy();
  });

  it("never throws on junk and is idempotent", () => {
    const junk: unknown[] = [null, undefined, 0, NaN, "look", [], [1, 2], { v: 2 }, { v: 2, person: [], outfits: [] },
      { v: 2, person: { shape: "x", skin: 4, hair: [], brows: null, makeup: { lips: 7 } }, outfits: { everyday: [null, 3, { wear: 5 }] } },
      { v: 2, person: { tattoos: { nape: { id: "tattoo.fixture-rose", amount: "x", scale: 9, turn: NaN } } }, outfits: { swim: "x" }, rotate: 5 }];
    for (const raw of junk) {
      const once = validateLook(raw, FIXTURE);
      expect(once.issues.length).toBeGreaterThan(0);
      const twice = validateLook(once.value, FIXTURE);
      expect(twice.issues).toEqual([]);
      expect(twice.value).toEqual(once.value);
    }
  });

  it("returns independent results (no aliasing)", () => {
    const raw = good();
    const a = validateLook(raw, FIXTURE).value;
    const b = validateLook(raw, FIXTURE).value;
    a.person.shape.weight = 0.01;
    a.outfits.everyday[0].wear.top!.id = "x";
    expect(b.person.shape.weight).toBe(raw.person.shape.weight);
    expect(b.outfits.everyday[0].wear.top!.id).toBe(raw.outfits.everyday[0].wear.top!.id);
  });
});

describe("validateWearing", () => {
  it("keeps a good wearing and repairs a bad one (bad-wearing)", () => {
    const look = good();
    expect(validateWearing({ occasion: "sleep", outfit: look.outfits.sleep[0].id }, look)).toEqual({ occasion: "sleep", outfit: look.outfits.sleep[0].id });
    expect(validateWearing({ occasion: "sleep", outfit: "zzz" }, look)).toEqual({ occasion: "sleep", outfit: look.outfits.sleep[0].id });
    expect(validateWearing({ occasion: "moon" }, look)).toEqual({ occasion: "everyday", outfit: look.outfits.everyday[0].id });
    expect(validateWearing(null, look)).toEqual({ occasion: "everyday", outfit: look.outfits.everyday[0].id });
  });
});
