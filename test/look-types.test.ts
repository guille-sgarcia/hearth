import { describe, expect, it } from "vitest";
import { DEFAULT_APPEARANCE } from "../src/sim/appearance";
import {
  COLOUR_KEYS, COLOUR_MAY_BE_EMPTY, DEFAULT_RENDER, EXTRA_DEFAULTS, RENDER_ENUMS, RENDER_KEYS, V1_KEYS,
  type RenderKey,
} from "../src/sim/look/render";
import { NEW_SHAPE_KEYS, SHAPE_DEF, SHAPE_DEFS, SHAPE_KEYS, UNIPOLAR, shapeDefault } from "../src/sim/look/shape-keys";
import { KEY_STAGE, PREVIEWABLE, STAGE_ORDER, changeStage, keysAt } from "../src/sim/look/stages";
import { OCCASIONS, SLOTS, SLOT_RULES, isColor } from "../src/sim/look/types";
import { LIVE_FAST, LIVE_KEYS, itemLive, shapeLive } from "../src/sim/look/support";
import { streamFrom } from "../src/sim/look/rand";
import { nextRng } from "../src/sim/rng";

describe("look contracts", () => {
  it("KEY_STAGE has every RenderKey and nothing else", () => {
    expect(Object.keys(KEY_STAGE).sort()).toEqual([...RENDER_KEYS].sort());
    for (const key of RENDER_KEYS) expect(STAGE_ORDER).toContain(KEY_STAGE[key]);
  });

  it("RENDER_KEYS are the keys of DEFAULT_RENDER, and the v1 keys come first unchanged", () => {
    expect(new Set(RENDER_KEYS)).toEqual(new Set(Object.keys(DEFAULT_RENDER)));
    expect(new Set(RENDER_KEYS).size).toBe(RENDER_KEYS.length);
    expect(V1_KEYS).toEqual(Object.keys(DEFAULT_APPEARANCE));
    for (const key of V1_KEYS) expect(DEFAULT_RENDER[key]).toEqual(DEFAULT_APPEARANCE[key]);
  });

  it("SHAPE_DEFS covers every ShapeKey once, with defaults by polarity", () => {
    expect(SHAPE_DEFS.map((d) => d.key)).toEqual([...SHAPE_KEYS]);
    expect(new Set(SHAPE_KEYS).size).toBe(SHAPE_KEYS.length);
    expect(SHAPE_DEF.size).toBe(SHAPE_KEYS.length);
    for (const def of SHAPE_DEFS) {
      expect(def.label.length).toBeGreaterThan(0);
      expect(def.spread).toBeGreaterThan(0);
      expect(Boolean(def.unipolar)).toBe(UNIPOLAR.has(def.key));
    }
    for (const key of NEW_SHAPE_KEYS) expect(EXTRA_DEFAULTS[key]).toBe(shapeDefault(key));
  });

  it("SLOT_RULES covers every Slot", () => {
    expect(Object.keys(SLOT_RULES).sort()).toEqual([...SLOTS].sort());
    for (const slot of SLOTS) {
      const pair = SLOT_RULES[slot].pair;
      if (pair) expect(SLOT_RULES[pair].pair).toBe(slot);
    }
  });

  it("EXTRA_DEFAULTS fit each enum and colour rule", () => {
    for (const [key, values] of Object.entries(RENDER_ENUMS) as [RenderKey, readonly string[]][]) {
      expect(values).toContain(DEFAULT_RENDER[key]);
    }
    for (const key of COLOUR_KEYS) {
      const value = DEFAULT_RENDER[key];
      if (value === "") expect(COLOUR_MAY_BE_EMPTY.has(key)).toBe(true);
      else expect(isColor(value)).toBe(true);
    }
  });

  it("OCCASIONS order is stable", () => {
    expect(OCCASIONS).toEqual(["everyday", "formal", "active", "sleep", "party", "swim"]);
  });

  it("changeStage picks the costliest changed stage", () => {
    expect(changeStage(DEFAULT_RENDER, { ...DEFAULT_RENDER })).toBeNull();
    expect(changeStage(DEFAULT_RENDER, { ...DEFAULT_RENDER, top: "#000000" })).toBe("colour");
    expect(changeStage(DEFAULT_RENDER, { ...DEFAULT_RENDER, top: "#000000", earL: "stud" })).toBe("jewel");
    expect(changeStage(DEFAULT_RENDER, { ...DEFAULT_RENDER, top: "#000000", weight: 0.9 })).toBe("shape");
    expect(changeStage(DEFAULT_RENDER, { ...DEFAULT_RENDER, jaw: 0.9, hair: "bob" })).toBe("head");
    expect(PREVIEWABLE.has("colour")).toBe(true);
    expect(PREVIEWABLE.has("shape")).toBe(false);
    expect(keysAt("colour").has("top")).toBe(true);
  });

  it("support lists exactly today's live keys", () => {
    for (const key of V1_KEYS) expect(LIVE_KEYS.has(key)).toBe(true);
    // (WP5's tier A and B bake made the regional body and detailed face keys live; tier C waits for its bake.)
    expect(LIVE_KEYS.has("upperArmFat")).toBe(true);
    expect(shapeLive("weight")).toBe(true);
    expect(shapeLive("thighFat")).toBe(true);
    for (const key of ["neckLength", "armLength", "breastFirmness"] as const) expect(shapeLive(key)).toBe(false);
    for (const stage of LIVE_FAST) expect(PREVIEWABLE.has(stage)).toBe(true);
    const base = {
      id: "top.tee", slot: "top" as const, label: "Plain tee", status: "live" as const, occasions: "all" as const,
      moods: [], lean: "any" as const, formality: 1 as const, channels: [], icon: { kind: "glyph" as const, glyph: "x" },
    };
    expect(itemLive({ ...base, wear: { topStyle: "tee" } })).toBe(true);
    expect(itemLive({ ...base, status: "planned", wear: { topStyle: "tee" } })).toBe(false);
    // (Face piercings and glasses went live with WP5's wear pieces, and hats since; a sleeve of its own length is still planned.)
    expect(itemLive({ ...base, wear: { topSleeve: "long" } })).toBe(false);
    const sleeve = { id: "sleeve", label: "Sleeves", default: "std", options: [
      { id: "std", label: "Short", wear: {} }, { id: "long", label: "Long", status: "planned" as const, wear: { topSleeve: "long" as const } },
    ] };
    expect(itemLive({ ...base, wear: { topStyle: "tee" }, variants: [sleeve] })).toBe(true);
    expect(itemLive({ ...base, wear: { topStyle: "tee" }, variants: [sleeve] }, { sleeve: "long" })).toBe(false);
  });

  it("streamFrom follows the world's mulberry32 stream", () => {
    const s = streamFrom(1234);
    const a = nextRng(1234);
    const b = nextRng(a.state);
    expect(s.next()).toBe(a.value);
    expect(s.next()).toBe(b.value);
    expect(s.state()).toBe(b.state);
  });
});
