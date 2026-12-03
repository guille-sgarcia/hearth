import { describe, expect, it } from "vitest";
import { FRAMINGS, GROUP_FRAMING, ZONE_FRAMING, ZOOM_MAX, ZOOM_MIN, ease, framingFor, framingForGroup, framingForSlot, zoomBy } from "../src/creator/framing";
import { ZONES } from "../src/creator/contracts";
import { BODY_GROUPS, FACE_GROUPS } from "../src/sim/look/shape-keys";
import { SLOTS } from "../src/sim/look/types";

const FRAMING_IDS = Object.keys(FRAMINGS);

describe("creator framing", () => {
  it("every slot maps to a framing", () => {
    for (const slot of SLOTS) expect(FRAMING_IDS).toContain(framingForSlot(slot));
  });

  it("every shape group maps to a framing", () => {
    for (const group of [...BODY_GROUPS, ...FACE_GROUPS]) expect(FRAMING_IDS).toContain(framingForGroup(group));
    expect(Object.keys(GROUP_FRAMING).sort()).toEqual([...BODY_GROUPS, ...FACE_GROUPS].sort());
  });

  it("every zone has a framing and any tab resolves", () => {
    for (const zone of ZONES) {
      expect(FRAMING_IDS).toContain(ZONE_FRAMING[zone]);
      expect(FRAMING_IDS).toContain(framingFor(zone, "anything"));
      for (const slot of SLOTS) expect(FRAMING_IDS).toContain(framingFor(zone, slot));
    }
  });

  it("follows the plan's table", () => {
    expect(framingFor("face", "nose")).toBe("head");
    expect(framingFor("hair", "hair")).toBe("upper");
    expect(framingFor("hair", "brows")).toBe("head");
    expect(framingFor("extras", "earL")).toBe("ear");
    expect(framingFor("makeup", "lips")).toBe("head");
    expect(framingFor("clothes", "shoes")).toBe("feet");
    expect(framingFor("extras", "ringL")).toBe("hands");
    expect(framingFor("body", "legs")).toBe("legs");
    expect(framingFor("body", "build")).toBe("full");
    expect(FRAMINGS.full).toMatchObject({ aim: "hips", height: 0.92, distance: 4.6 });
    expect(FRAMINGS.head.distance).toBe(1.1);
    expect(Math.abs(FRAMINGS.ear.yaw)).toBeGreaterThan(0.5);
    expect(FRAMINGS.back.yaw).toBeCloseTo(Math.PI);
  });

  it("eases and zooms within limits", () => {
    expect(ease(0)).toBe(0);
    expect(ease(1)).toBe(1);
    expect(ease(0.5)).toBeCloseTo(0.5);
    let z = 1;
    for (let i = 0; i < 100; i++) z = zoomBy(z, 100);
    expect(z).toBe(ZOOM_MAX);
    for (let i = 0; i < 100; i++) z = zoomBy(z, -100);
    expect(z).toBe(ZOOM_MIN);
  });
});
