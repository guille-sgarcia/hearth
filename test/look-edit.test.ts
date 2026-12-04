import { describe, expect, it } from "vitest";
import { DEFAULT_APPEARANCE } from "../src/sim/appearance";
import { editLook, resetScope, type LookEdit } from "../src/sim/look/edit";
import { lookFromV1 } from "../src/sim/look/migrate";
import { wornLook } from "../src/sim/look/project";
import { BODY_KEYS, shapesIn } from "../src/sim/look/shape-keys";
import { MAX_OUTFITS, OCCASIONS, type LookV2, type StyledLook } from "../src/sim/look/types";
import { validateLook } from "../src/sim/look/validate";
import { FIXTURE, seq } from "./look-fixture";

function deepFreeze<T>(value: T): T {
  if (value && typeof value === "object") {
    for (const v of Object.values(value)) deepFreeze(v);
    Object.freeze(value);
  }
  return value;
}

const fresh = (): LookV2 => deepFreeze(lookFromV1({ ...DEFAULT_APPEARANCE, earrings: "studs" }, FIXTURE, seq(4)));
const at = { occasion: "everyday" as const, outfit: "everyday-1" };
const edit = (look: LookV2, e: LookEdit) => editLook(look, e, FIXTURE);
const ev = (look: LookV2) => look.outfits.everyday[0];

describe("editLook", () => {
  it("full and separates: a full piece clears both; a top brings back the remembered bottom", () => {
    const look = fresh();
    const before = ev(look).wear;
    const dressed = edit(look, { k: "wear", at, slot: "full", pick: { id: "full.fixture-gown" } });
    expect(ev(dressed).wear.full?.id).toBe("full.fixture-gown");
    expect(ev(dressed).wear.top).toBeUndefined();
    expect(ev(dressed).wear.bottom).toBeUndefined();
    const back = edit(dressed, { k: "wear", at, slot: "top", pick: { id: "top.hoodie" }, remembered: { bottom: before.bottom } });
    expect(ev(back).wear.full).toBeUndefined();
    expect(ev(back).wear.top?.id).toBe("top.hoodie");
    expect(ev(back).wear.bottom).toEqual(before.bottom);
    // without a memory, a plain default bottom comes back so the outfit stays complete
    const plain = edit(dressed, { k: "wear", at, slot: "top", pick: { id: "top.hoodie" } });
    expect(ev(plain).wear.bottom).toBeTruthy();
    // taking the full piece off puts separates back
    const off = edit(dressed, { k: "wear", at, slot: "full", pick: null, remembered: before });
    expect(ev(off).wear.top).toEqual(before.top);
    expect(ev(off).wear.full).toBeUndefined();
  });

  it("follows an item's clears", () => {
    let look = edit(fresh(), { k: "acc", at, slot: "belt", pick: { id: "belt.plain" } });
    expect(ev(look).acc.belt).toBeTruthy();
    look = edit(look, { k: "wear", at, slot: "top", pick: { id: "top.fixture-tee" } });
    expect(ev(look).acc.belt).toBeUndefined();
  });

  it("refuses to take off required pieces or put an item in the wrong slot", () => {
    const look = fresh();
    expect(edit(look, { k: "wear", at, slot: "shoes", pick: null })).toBe(look);
    expect(edit(look, { k: "wear", at, slot: "top", pick: null })).toBe(look);
    expect(edit(look, { k: "wear", at, slot: "top", pick: { id: "bottom.jeans" } })).toBe(look);
    expect(edit(look, { k: "wear", at, slot: "top", pick: { id: "top.nope" } })).toBe(look);
  });

  it("wears an accessory in every outfit, or takes it off everywhere", () => {
    let look = edit(fresh(), { k: "acc", at, slot: "hat", pick: { id: "hat.fixture-knit" }, everywhere: true });
    for (const o of OCCASIONS) for (const outfit of look.outfits[o]) expect(outfit.acc.hat?.id).toBe("hat.fixture-knit");
    look = edit(look, { k: "acc", at, slot: "hat", pick: { id: "hat.none" }, everywhere: true });
    for (const o of OCCASIONS) for (const outfit of look.outfits[o]) expect(outfit.acc.hat).toBeUndefined();
  });

  it("refuses removing the last outfit and adding a sixth", () => {
    let look: LookV2 = fresh();
    expect(edit(look, { k: "outfitRemove", occasion: "party", id: look.outfits.party[0].id })).toBe(look);
    for (let i = 1; i < MAX_OUTFITS; i++) look = edit(look, { k: "outfitAdd", occasion: "party", from: "copy", next: seq(i) });
    expect(look.outfits.party).toHaveLength(MAX_OUTFITS);
    expect(new Set(look.outfits.party.map((o) => o.id)).size).toBe(MAX_OUTFITS);
    expect(edit(look, { k: "outfitAdd", occasion: "party", from: "default", next: seq(9) })).toBe(look);
    const fewer = edit(look, { k: "outfitRemove", occasion: "party", id: look.outfits.party[2].id });
    expect(fewer.outfits.party).toHaveLength(MAX_OUTFITS - 1);
    const moved = edit(fewer, { k: "outfitMove", occasion: "party", id: fewer.outfits.party[0].id, to: 9 });
    expect(moved.outfits.party.at(-1)!.id).toBe(fewer.outfits.party[0].id);
    const named = edit(moved, { k: "outfitRename", occasion: "party", id: moved.outfits.party[0].id, name: "  Night  " });
    expect(named.outfits.party[0].name).toBe("Night");
    const added = edit(fresh(), { k: "outfitAdd", occasion: "sleep", from: "default", next: seq(3) });
    expect(added.outfits.sleep).toHaveLength(2);
    expect(validateLook(added, FIXTURE).issues).toEqual([]);
  });

  it("clamps values", () => {
    const look = fresh();
    expect(edit(look, { k: "shape", key: "weight", value: 7 }).person.shape.weight).toBe(1);
    expect(edit(look, { k: "shape", key: "weight", value: -1 }).person.shape.weight).toBe(0);
    expect(edit(look, { k: "skin", shade: 4 }).person.skin.shade).toBe(1);
    const shapes = edit(look, { k: "shapes", patch: { muscle: 2, hips: 0.3 }, reset: "body" });
    expect(shapes.person.shape.muscle).toBe(1);
    expect(shapes.person.shape.hips).toBe(0.3);
    expect(shapes.person.shape.weight).toBe(0.5);   // reset to the default first
    expect(edit(look, { k: "skin", tone: "not a colour" })).toBe(look);
  });

  it("re-defaults only untouched occasions on a frame change", () => {
    const look = fresh();
    const touched = new Set(["outfits.party", "outfits.everyday.everyday-1.wear.top"]);
    const next = edit(look, { k: "frame", frame: "masculine", touched });
    expect(next.person.frame).toBe("masculine");
    expect(next.person.wearPref).toBe("masculine");
    expect(next.outfits.party).toBe(look.outfits.party);
    expect(next.outfits.everyday).toBe(look.outfits.everyday);
    expect(next.outfits.formal).not.toBe(look.outfits.formal);
    expect(next.outfits.formal[0].id).toBe(look.outfits.formal[0].id);
    expect(next.person.shape).toBe(look.person.shape);   // bust keys keep their values
    expect(validateLook(next, FIXTURE).issues).toEqual([]);
  });

  it("applies a styled look without touching shape, skin, eyes, piercings or tattoos", () => {
    let look = edit(fresh(), { k: "tattoo", zone: "nape", value: { id: "tattoo.fixture-rose", amount: 0.8, scale: 1, turn: 0 } });
    const styled: StyledLook = {
      id: "s", label: "Market morning", moods: ["casual"],
      hair: { id: "hair.bob" }, hairColor: { base: "#8a5a2e" },
      makeup: { blush: { id: "makeup.blush", amount: 0.2 } },
      outfits: { everyday: { wear: { full: { id: "full.fixture-gown" }, shoes: { id: "shoe.flats" } }, acc: {} } },
    };
    const next = edit(look, { k: "styled", styled, where: "all" });
    expect(next.person.hair.id).toBe("hair.bob");
    expect(next.person.hairColor.base).toBe("#8a5a2e");
    expect(ev(next).wear.full?.id).toBe("full.fixture-gown");
    expect(ev(next).id).toBe("everyday-1");
    for (const key of ["shape", "skin", "eyes", "piercings", "tattoos", "frame"] as const) expect(next.person[key]).toEqual(look.person[key]);
    look = next;
  });

  it("edits colours, variants and amounts at an address", () => {
    let look = edit(fresh(), { k: "wear", at, slot: "top", pick: { id: "top.fixture-tee" } });
    look = edit(look, { k: "colour", at: { slot: "top", scope: at }, channel: "primary", hex: "#00ff00" });
    look = edit(look, { k: "variant", at: { slot: "top", scope: at }, axis: "print", option: "dots" });
    const r = wornLook(look, at, FIXTURE);
    expect(r.top).toBe("#00ff00");
    expect(r.print).toBe("dots");
    expect(edit(look, { k: "variant", at: { slot: "top", scope: at }, axis: "print", option: "plaid" })).toBe(look);
    expect(edit(look, { k: "colour", at: { slot: "top", scope: at }, channel: "metal", hex: "#00ff00" })).toBe(look);
    look = edit(look, { k: "amount", at: { slot: "lips", scope: "person" }, amount: 0.9 });
    expect(look.person.makeup.lips?.amount).toBe(0.9);
    // an outfit-scope amount becomes an override and leaves the person's layer alone
    const party = { occasion: "party" as const, outfit: look.outfits.party[0].id };
    const over = edit(look, { k: "amount", at: { slot: "lips", scope: party }, amount: 0.1 });
    expect(over.person.makeup.lips?.amount).toBe(0.9);
    expect(wornLook(over, party, FIXTURE).lipTint).toBe(0.1);
    expect(wornLook(over, at, FIXTURE).lipTint).toBe(0.9);
  });

  it("hair overrides per outfit, and null clears them", () => {
    let look = edit(fresh(), { k: "hair", scope: at, pick: { id: "hair.pony" } });
    expect(wornLook(look, at, FIXTURE).hair).toBe("pony");
    look = edit(look, { k: "hair", scope: at, pick: null });
    expect(ev(look).hair).toBeUndefined();
    expect(wornLook(look, at, FIXTURE).hair).toBe("long");
  });

  it("is pure and shares untouched branches", () => {
    const look = fresh();
    const next = edit(look, { k: "shape", key: "jaw", value: 0.2 });
    expect(next).not.toBe(look);
    expect(next.outfits).toBe(look.outfits);
    expect(next.person.makeup).toBe(look.person.makeup);
    expect(edit(look, { k: "shape", key: "jaw", value: look.person.shape.jaw })).toBe(look);
    const worn = edit(look, { k: "wear", at, slot: "shoes", pick: { id: "shoe.boots" } });
    expect(worn.person).toBe(look.person);
    expect(worn.outfits.sleep).toBe(look.outfits.sleep);
  });

  it("resetScope puts a group back to defaults", () => {
    const look = edit(fresh(), { k: "shapes", patch: { noseSize: 0.9, noseWidth: 0.1, weight: 0.9 } });
    const reset = resetScope(look, "nose");
    for (const key of shapesIn("nose")) expect(reset.person.shape[key]).toBe(0.5);
    expect(reset.person.shape.weight).toBe(0.9);
    const body = resetScope(look, "body");
    for (const key of BODY_KEYS) expect(body.person.shape[key]).toBe(0.5);
  });

  it("limits tattoos to the budget", () => {
    let look: LookV2 = fresh();
    const zones = ["upperArmL", "upperArmR", "forearmL", "forearmR", "handL", "handR", "chestL", "chestR", "ribsL"] as const;
    for (const zone of zones) look = edit(look, { k: "tattoo", zone, value: { id: "tattoo.fixture-rose", amount: 1, scale: 3, turn: 0 } });
    expect(Object.keys(look.person.tattoos)).toHaveLength(8);
    expect(look.person.tattoos.upperArmL?.scale).toBe(1.5);
  });
});
