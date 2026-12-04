import { describe, expect, it } from "vitest";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { BODY_PRESETS, bodyPresetsFor } from "../src/sim/look/presets/body";
import { FACE_PRESETS } from "../src/sim/look/presets/face";
import { FEATURE_PRESETS, featurePresetsFor } from "../src/sim/look/presets/features";
import { STYLED_LOOKS } from "../src/sim/look/presets/styled";
import { BODY_KEYS, FACE_KEYS, SHAPE_DEF, SHAPE_KEYS, type ShapeKey } from "../src/sim/look/shape-keys";
import { shapeLive } from "../src/sim/look/support";
import { OCCASIONS, isColor, type ShapePreset } from "../src/sim/look/types";
import { denied, outfitIssues, pickIssues } from "./look-check";

const ALL: readonly ShapePreset[] = [...BODY_PRESETS, ...FACE_PRESETS, ...FEATURE_PRESETS];

describe("shape presets", () => {
  it("use real shape keys with values in [0, 1], live keys only, unique ids and our own names", () => {
    const ids = ALL.map((p) => p.id);
    expect(new Set(ids).size).toBe(ids.length);
    for (const p of ALL) {
      expect(Object.keys(p.patch).length, p.id).toBeGreaterThan(0);
      for (const [key, value] of Object.entries(p.patch)) {
        expect(SHAPE_KEYS, p.id).toContain(key);
        expect(value, `${p.id}.${key}`).toBeGreaterThanOrEqual(0);
        expect(value, `${p.id}.${key}`).toBeLessThanOrEqual(1);
        expect(shapeLive(key as ShapeKey), `${p.id}.${key} is not live`).toBe(true);
      }
      expect(denied(p.label), p.label).toBe(false);
    }
  });

  it("body presets touch body keys only; about ten per frame", () => {
    for (const p of BODY_PRESETS) {
      expect(p.scope).toBe("body");
      for (const key of Object.keys(p.patch)) expect(BODY_KEYS as readonly string[]).toContain(key);
    }
    expect(bodyPresetsFor("feminine").length).toBeGreaterThanOrEqual(8);
    expect(bodyPresetsFor("masculine").length).toBeGreaterThanOrEqual(8);
  });

  it("face presets touch face keys only; twelve of them", () => {
    expect(FACE_PRESETS).toHaveLength(12);
    for (const p of FACE_PRESETS) {
      expect(p.scope).toBe("face");
      for (const key of Object.keys(p.patch)) expect(FACE_KEYS as readonly string[]).toContain(key);
    }
  });

  it("feature presets touch only their own group", () => {
    for (const p of FEATURE_PRESETS) {
      expect(p.scope).toBe("feature");
      expect(p.group).toBeDefined();
      for (const key of Object.keys(p.patch)) expect(SHAPE_DEF.get(key as ShapeKey)!.group, `${p.id}.${key}`).toBe(p.group);
    }
    expect(featurePresetsFor("eyes")).toHaveLength(8);
    expect(featurePresetsFor("nose")).toHaveLength(10);
    expect(featurePresetsFor("mouth")).toHaveLength(8);
    expect(featurePresetsFor("jaw").length + featurePresetsFor("chin").length).toBe(6);
    expect(featurePresetsFor("brow")).toHaveLength(6);
    expect(featurePresetsFor("ears")).toHaveLength(5);
  });
});

describe("styled looks", () => {
  it("has 12-16 looks with unique ids and our own names", () => {
    expect(STYLED_LOOKS.length).toBeGreaterThanOrEqual(12);
    expect(STYLED_LOOKS.length).toBeLessThanOrEqual(16);
    expect(new Set(STYLED_LOOKS.map((s) => s.id)).size).toBe(STYLED_LOOKS.length);
    for (const s of STYLED_LOOKS) expect(denied(s.label), s.label).toBe(false);
  });

  it("validates: live items in the right slots, dressed outfits, good colours", () => {
    const issues: string[] = [];
    for (const s of STYLED_LOOKS) {
      issues.push(...pickIssues(s.hair, "hair", CATALOGUE, `${s.id}.hair`, true));
      if (s.hairColor && !isColor(s.hairColor.base)) issues.push(`${s.id}.hairColor`);
      if (s.facialHair) issues.push(...pickIssues(s.facialHair, "facialHair", CATALOGUE, `${s.id}.facialHair`, true));
      for (const [layer, l] of Object.entries(s.makeup ?? {})) {
        issues.push(...pickIssues(l, layer as never, CATALOGUE, `${s.id}.makeup.${layer}`, true));
        if (l && !(l.amount >= 0 && l.amount <= 1)) issues.push(`${s.id}.makeup.${layer}.amount`);
      }
      const occasions = Object.keys(s.outfits);
      if (!occasions.length) issues.push(`${s.id}: no outfits`);
      for (const occ of occasions) {
        if (!(OCCASIONS as readonly string[]).includes(occ)) issues.push(`${s.id}: bad occasion ${occ}`);
        issues.push(...outfitIssues(s.outfits[occ as keyof typeof s.outfits]!, CATALOGUE, `${s.id}.${occ}`, true));
      }
    }
    expect(issues).toEqual([]);
  });

  it("never sets shape, skin, eyes, piercings or tattoos", () => {
    for (const s of STYLED_LOOKS) {
      for (const key of ["shape", "skin", "eyes", "piercings", "tattoos", "details", "frame"]) {
        expect(Object.prototype.hasOwnProperty.call(s, key), `${s.id}.${key}`).toBe(false);
      }
    }
  });

  it("dresses sleep and swim barefoot", () => {
    for (const s of STYLED_LOOKS) {
      if (s.outfits.sleep) expect(s.outfits.sleep.wear.shoes?.id).toBe("shoe.bare");
      if (s.outfits.swim) expect(s.outfits.swim.wear.shoes?.id).toBe("shoe.bare");
    }
  });
});
