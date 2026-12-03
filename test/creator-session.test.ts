import { describe, expect, it } from "vitest";
import { createSession, previewAllowed } from "../src/creator/session";
import { fakeMember } from "../src/creator/fakes";
import type { Draft, Op } from "../src/creator/contracts";
import { SHAPE_KEYS } from "../src/sim/look/shape-keys";
import { DEFAULT_RENDER } from "../src/sim/look/render";
import { OCCASIONS, RANDOM_PARTS } from "../src/sim/look/types";

function expectValid(d: Draft): void {
  expect(d.members.length).toBeGreaterThan(0);
  expect(d.view.member).toBeGreaterThanOrEqual(0);
  expect(d.view.member).toBeLessThan(d.members.length);
  const m = d.members[d.view.member];
  expect(m.look.outfits[d.view.occasion].some((o) => o.id === d.view.outfit)).toBe(true);
  for (const member of d.members) {
    expect(member.look.v).toBe(2);
    for (const key of SHAPE_KEYS) {
      const v = member.look.person.shape[key];
      expect(v).toBeGreaterThanOrEqual(0);
      expect(v).toBeLessThanOrEqual(1);
    }
    for (const o of OCCASIONS) expect(member.look.outfits[o].length).toBeGreaterThan(0);
  }
}

const OPS: Op[] = [
  { t: "edit", edit: { k: "shape", key: "weight", value: 1.7 } },
  { t: "edit", edit: { k: "shapes", patch: { jaw: 0.2, chin: 0.9 }, reset: "face" } },
  { t: "edit", edit: { k: "skin", tone: "#6f432b" } },
  { t: "edit", edit: { k: "eyes", iris: "#3f7f6a" } },
  { t: "edit", edit: { k: "hair", scope: "person", pick: { id: "hair.bob" } } },
  { t: "edit", edit: { k: "hairColor", base: "#c9416b" } },
  { t: "edit", edit: { k: "wear", at: { occasion: "everyday", outfit: "everyday-1" }, slot: "top", pick: { id: "top.hoodie" } } },
  { t: "edit", edit: { k: "colour", at: { slot: "top", scope: { occasion: "everyday", outfit: "everyday-1" } }, channel: "primary", hex: "#2c3e6b" } },
  { t: "edit", edit: { k: "outfitAdd", occasion: "party", from: "copy", source: "party-1", next: () => 0.5 } },
  { t: "view", view: { occasion: "party", outfit: "party-2" } },
  { t: "edit", edit: { k: "outfitRemove", occasion: "party", id: "party-2" } },
  { t: "randomize", parts: ["body", "face", "hair"], seed: 42 },
  { t: "member", op: "add" },
  { t: "name", first: "Pell", family: "Marsh" },
  { t: "member", op: "duplicate", index: 0 },
  { t: "member", op: "remove" },
  { t: "view", view: { member: 0, zone: "face", tab: "eyes" } },
];

describe("creator session", () => {
  it("each op gives a valid draft", () => {
    const s = createSession([fakeMember(), fakeMember("Ben", "Marsh", "masculine")]);
    expectValid(s.draft());
    for (const op of OPS) {
      s.dispatch(op);
      expectValid(s.draft());
    }
    expect(s.draft().view.framing).toBe("head");
    // Back to the start, one step at a time, valid all the way.
    while (s.canUndo()) {
      s.undo();
      expectValid(s.draft());
    }
    expect(s.draft().members.length).toBe(2);
    expect(s.dirty()).toBe(false);
  });

  it("edits apply to the current member only", () => {
    const s = createSession([fakeMember(), fakeMember("Ben", "Marsh", "masculine")], { focus: 1 });
    expect(s.draft().view.member).toBe(1);
    s.dispatch({ t: "edit", edit: { k: "shape", key: "muscle", value: 0.95 } });
    expect(s.draft().members[1].look.person.shape.muscle).toBe(0.95);
    expect(s.draft().members[0].look.person.shape.muscle).toBe(fakeMember().look.person.shape.muscle);
    expect(s.current().render.muscle).toBe(0.95);
    expect(s.current().render.frame).toBe("masculine");
  });

  it("preview never enters history and is what current() shows", () => {
    const s = createSession([fakeMember()]);
    const base = s.current();
    const look = structuredClone(base.look);
    look.person.shape.height = 0.9;
    let calls = 0;
    const off = s.subscribe(() => calls++);
    s.preview(look);
    expect(calls).toBe(1);
    expect(s.canUndo()).toBe(false);
    expect(s.dirty()).toBe(false);
    expect(s.current().look).toBe(look);
    expect(s.current().render.height).toBe(0.9);
    s.preview(null);
    expect(s.current().render.height).toBe(base.render.height);
    // A dispatch clears the preview.
    s.preview(look);
    s.dispatch({ t: "edit", edit: { k: "shape", key: "weight", value: 0.2 } });
    expect(s.current().render.height).toBe(base.render.height);
    off();
    s.preview(null);
    expect(calls).toBe(4);
  });

  it("randomize with the same seed gives the same draft", () => {
    const run = (seed: number) => {
      const s = createSession([fakeMember()]);
      s.dispatch({ t: "randomize", parts: [...RANDOM_PARTS], seed });
      return s.draft().members;
    };
    expect(run(7)).toEqual(run(7));
    expect(run(7)).not.toEqual(run(8));
    // Redo replays exactly.
    const s = createSession([fakeMember()]);
    s.dispatch({ t: "randomize", parts: ["body", "face"], seed: 99 });
    const after = s.draft().members;
    s.undo();
    s.redo();
    expect(s.draft().members).toEqual(after);
  });

  it("randomize leaves unchosen parts alone", () => {
    const s = createSession([fakeMember()]);
    const before = s.draft().members[0].look;
    s.dispatch({ t: "randomize", parts: ["body"], seed: 3 });
    const after = s.draft().members[0].look;
    expect(after.person.hair).toEqual(before.person.hair);
    expect(after.person.shape.noseSize).toBe(before.person.shape.noseSize);
  });

  it("commit validates and returns copies", () => {
    const s = createSession([fakeMember()]);
    s.dispatch({ t: "edit", edit: { k: "shape", key: "hips", value: 0.8 } });
    s.dispatch({ t: "member", op: "add" });
    s.dispatch({ t: "name", first: "Tam" });
    const out = s.commit();
    expect(out.length).toBe(2);
    expect(out[0].look.person.shape.hips).toBe(0.8);
    expect(out[1].agentId).toBeNull();
    expect(out[1].first).toBe("Tam");
    for (const m of out) expect(m.look.outfits[m.wearing.occasion].some((o) => o.id === m.wearing.outfit)).toBe(true);
    out[0].look.person.shape.hips = 0.1;
    expect(s.draft().members[0].look.person.shape.hips).toBe(0.8);
  });

  it("tracks touched keys and the dirty flag", () => {
    const s = createSession([fakeMember()]);
    expect(s.dirty()).toBe(false);
    s.dispatch({ t: "view", view: { zone: "hair" } });
    expect(s.dirty()).toBe(false);
    s.dispatch({ t: "edit", edit: { k: "shape", key: "chin", value: 0.3 } });
    s.dispatch({ t: "edit", edit: { k: "wear", at: { occasion: "formal", outfit: "formal-1" }, slot: "shoes", pick: { id: "shoe.boots" } } });
    expect(s.dirty()).toBe(true);
    const t = s.touched();
    expect(t.has("chin")).toBe(true);
    expect(t.has("occasion:formal")).toBe(true);
    expect(t.has("occasion:everyday")).toBe(false);
    s.undo();
    s.undo();
    expect(s.dirty()).toBe(false);
  });

  it("drags coalesce into one step per group", () => {
    const s = createSession([fakeMember()]);
    for (const v of [0.6, 0.7, 0.8]) s.dispatch({ t: "edit", edit: { k: "shape", key: "weight", value: v } }, "drag:weight");
    s.endGroup();
    s.dispatch({ t: "edit", edit: { k: "shape", key: "weight", value: 0.2 } }, "drag:weight");
    expect(s.undoLabel()).toBe("Shape");
    s.undo();
    expect(s.draft().members[0].look.person.shape.weight).toBe(0.8);
    s.undo();
    expect(s.canUndo()).toBe(false);
  });

  it("people already in the world cannot be removed; new ones can", () => {
    const m = { ...fakeMember(), agentId: "mira" };
    const s = createSession([m]);
    s.dispatch({ t: "member", op: "remove" });
    expect(s.draft().members.length).toBe(1);
    expect(s.canUndo()).toBe(false);
    s.dispatch({ t: "member", op: "add" });
    expect(s.draft().view.member).toBe(1);
    s.dispatch({ t: "member", op: "remove" });
    expect(s.draft().members.length).toBe(1);
    expect(s.draft().view.member).toBe(0);
  });

  it("previewAllowed only for previewable stages with a fast path", () => {
    expect(previewAllowed(DEFAULT_RENDER, { ...DEFAULT_RENDER, top: "#000000" })).toBe(true);
    expect(previewAllowed(DEFAULT_RENDER, { ...DEFAULT_RENDER, weight: 0.9 })).toBe(false);
    expect(previewAllowed(DEFAULT_RENDER, DEFAULT_RENDER)).toBe(true);
  });
});
