import { describe, expect, it } from "vitest";
import { AXIS_FLAT, AXIS_STEEP, HOTSPOT_CHIPS, HOT_PLACES, REGIONS, axisFor, dragToDelta, liveRegions, regionAxes, sculptPatch } from "../src/creator/regions";
import { SHAPE_KEYS, type ShapeKey } from "../src/sim/look/shape-keys";
import { shapeLive } from "../src/sim/look/support";
import { BONE_NAMES } from "../src/view/figure/body";

const KEYS: ReadonlySet<string> = new Set(SHAPE_KEYS);
const BONES: ReadonlySet<string> = new Set(BONE_NAMES);
/** A drag of `len` pixels at `deg` degrees above horizontal (screen y is down). */
const dir = (deg: number, len = 50): [number, number] => [Math.cos((deg * Math.PI) / 180) * len, -Math.sin((deg * Math.PI) / 180) * len];

describe("creator regions", () => {
  it("every region axis is a ShapeKey and every place names real bones", () => {
    const ids = new Set<string>();
    for (const r of REGIONS) {
      expect(ids.has(r.id)).toBe(false);
      ids.add(r.id);
      for (const axes of [r.front, r.profile]) {
        if (axes.h) expect(KEYS.has(axes.h)).toBe(true);
        if (axes.v) expect(KEYS.has(axes.v)).toBe(true);
        expect(axes.h || axes.v).toBeTruthy();
      }
      const bones = r.at.kind === "segment" ? [r.at.from, r.at.to] : [r.at.bone];
      for (const b of bones) expect(BONES.has(b)).toBe(true);
      expect(HOTSPOT_CHIPS[r.hot].length).toBeGreaterThan(0);
    }
    for (const p of HOT_PLACES) expect(HOTSPOT_CHIPS[p.hot].length).toBeGreaterThan(0);
  });

  it("drops axes that are not live", () => {
    const live = (key: ShapeKey) => key === "upperArmFat";
    expect(regionAxes("upperArm", false, "feminine", live)).toEqual({ h: "upperArmFat" });
    expect(regionAxes("calf", false, "feminine", live)).toBeNull();
    expect(regionAxes("nope", false)).toBeNull();
    // The live set after the tier A/B bake: waist height and thighs are live; neck length (tier C) is not.
    expect(shapeLive("neckLength")).toBe(false);
    expect(regionAxes("waist", false)).toEqual({ h: "waist", v: "waistHeight" });
    expect(regionAxes("thigh", false)).not.toBeNull();
    expect(regionAxes("neck", false)).toEqual({ h: "neckWidth" });
    const names = liveRegions("face").map((r) => r.id);
    expect(names).toContain("nose");
    expect(liveRegions("face", "feminine", () => false)).toEqual([]);
    const all = liveRegions("body", "feminine", () => true).map((r) => r.id);
    expect(all).toContain("thigh");
  });

  it("dragToDelta: outward and up are positive, mirrored by side", () => {
    expect(dragToDelta(32, 0, 1).h).toBeCloseTo(0.1);
    expect(dragToDelta(32, 0, -1).h).toBeCloseTo(-0.1);
    expect(dragToDelta(-32, 0, -1).h).toBeCloseTo(0.1);
    expect(dragToDelta(0, -64, 1).v).toBeCloseTo(0.2);
    expect(dragToDelta(0, 64, -1).v).toBeCloseTo(-0.2);
  });

  it("axisFor: flat below 35°, steep above 60°, hysteresis between", () => {
    expect(axisFor(...dir(AXIS_FLAT - 5))).toBe("h");
    expect(axisFor(...dir(AXIS_STEEP + 5))).toBe("v");
    expect(axisFor(...dir(47))).toBe("both");
    // Locked horizontal: stays until past 60°.
    expect(axisFor(...dir(50), "h")).toBe("h");
    expect(axisFor(...dir(AXIS_STEEP + 2), "h")).toBe("v");
    // Locked vertical: stays until below 35°.
    expect(axisFor(...dir(40), "v")).toBe("v");
    expect(axisFor(...dir(AXIS_FLAT - 2), "v")).toBe("h");
    // Any quadrant.
    expect(axisFor(-50, 5)).toBe("h");
    expect(axisFor(-5, 50)).toBe("v");
    expect(axisFor(0, 0, "v")).toBe("v");
  });

  it("sculptPatch moves only the locked axis and clamps", () => {
    const start = { waist: 0.5, waistHeight: 0.5 };
    expect(sculptPatch(start, { h: "waist", v: "waistHeight" }, { h: 0.2, v: 0.1 }, "h")).toEqual({ waist: 0.7 });
    expect(sculptPatch(start, { h: "waist", v: "waistHeight" }, { h: 0.2, v: 0.9 }, "both")).toEqual({ waist: 0.7, waistHeight: 1 });
    expect(sculptPatch(start, { h: "waist" }, { h: -0.9, v: 0 })).toEqual({ waist: 0 });
  });
});
