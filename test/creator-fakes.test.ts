import { describe, expect, it } from "vitest";
import { fakeLook, fakeMember, fakeSession, fakeStage } from "../src/creator/fakes";
import { OCCASIONS } from "../src/sim/look/types";
import { SHAPE_KEYS } from "../src/sim/look/shape-keys";

describe("creator fakes", () => {
  it("fakeLook is complete", () => {
    const look = fakeLook("masculine");
    for (const key of SHAPE_KEYS) expect(typeof look.person.shape[key]).toBe("number");
    for (const o of OCCASIONS) expect(look.outfits[o].length).toBeGreaterThan(0);
    expect(look.outfits.sleep[0].wear.shoes?.id).toBe("shoe.bare");
  });

  it("fakeSession undoes, redoes, groups drags and keeps view ops out of history", () => {
    const s = fakeSession([fakeMember()]);
    s.dispatch({ t: "view", view: { zone: "face" } });
    expect(s.canUndo()).toBe(false);
    expect(s.draft().view.zone).toBe("face");
    s.dispatch({ t: "edit", edit: { k: "shape", key: "weight", value: 0.7 } }, "drag:weight");
    s.dispatch({ t: "edit", edit: { k: "shape", key: "weight", value: 0.9 } }, "drag:weight");
    s.endGroup();
    expect(s.current().render.weight).toBe(0.9);
    expect(s.touched().has("weight")).toBe(true);
    s.undo();
    expect(s.canUndo()).toBe(false);
    expect(s.current().render.weight).toBe(fakeLook().person.shape.weight);
    s.redo();
    expect(s.current().render.weight).toBe(0.9);
    expect(s.dirty()).toBe(true);
    let seen = 0;
    const off = s.subscribe(() => seen++);
    s.dispatch({ t: "name", first: "Bea" });
    off();
    expect(seen).toBe(1);
    expect(s.commit()[0].first).toBe("Bea");
  });

  it("fakeStage records calls without a DOM", () => {
    const stage = fakeStage();
    stage.frame("head");
    stage.dispose();
    expect(stage.calls.map((c) => c[0])).toEqual(["frame", "dispose"]);
    expect(stage.disposed).toBe(true);
  });
});
