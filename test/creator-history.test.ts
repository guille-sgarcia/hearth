import { describe, expect, it } from "vitest";
import { createHistory } from "../src/creator/history";
import { createSession } from "../src/creator/session";
import { fakeMember } from "../src/creator/fakes";

describe("creator history", () => {
  it("commits, undoes and redoes", () => {
    const h = createHistory(0);
    h.push("a", 1);
    h.push("b", 2);
    expect(h.present()).toBe(2);
    expect(h.undoLabel()).toBe("b");
    expect(h.undo()).toBe(true);
    expect(h.present()).toBe(1);
    expect(h.redoLabel()).toBe("b");
    expect(h.redo()).toBe(true);
    expect(h.present()).toBe(2);
    expect(h.redo()).toBe(false);
    h.undo();
    h.undo();
    expect(h.present()).toBe(0);
    expect(h.canUndo()).toBe(false);
    expect(h.undo()).toBe(false);
  });

  it("a new commit clears the future", () => {
    const h = createHistory("x");
    h.push("1", "y");
    h.push("2", "z");
    h.undo();
    expect(h.canRedo()).toBe(true);
    h.push("3", "w");
    expect(h.canRedo()).toBe(false);
    h.undo();
    expect(h.present()).toBe("y");
  });

  it("coalesces a group into one step until the group ends", () => {
    const h = createHistory(0);
    h.push("drag", 1, "drag:weight");
    h.push("drag", 2, "drag:weight");
    h.push("drag", 3, "drag:weight");
    expect(h.depth()).toBe(1);
    h.endGroup();
    h.push("drag", 4, "drag:weight");
    expect(h.depth()).toBe(2);
    h.push("other", 5, "drag:height");
    expect(h.depth()).toBe(3);
    h.undo();
    h.undo();
    expect(h.present()).toBe(3);
    h.undo();
    expect(h.present()).toBe(0);
  });

  it("keeps at most the limit (200 by default)", () => {
    const h = createHistory(0);
    for (let i = 1; i <= 250; i++) h.push(`s${i}`, i);
    expect(h.depth()).toBe(200);
    expect(h.trimmed()).toBe(true);
    while (h.undo());
    expect(h.present()).toBe(50);
    const small = createHistory(0, 3);
    for (let i = 1; i <= 5; i++) small.push("s", i);
    expect(small.depth()).toBe(3);
  });

  it("set changes the present without a step", () => {
    const h = createHistory({ n: 0, view: "a" });
    h.set({ n: 0, view: "b" });
    expect(h.canUndo()).toBe(false);
    h.push("edit", { n: 1, view: "b" });
    h.set({ n: 1, view: "c" });
    h.undo();
    expect(h.present()).toEqual({ n: 0, view: "b" });
  });

  it("in a session, view ops are not steps and undo restores the view", () => {
    const s = createSession([fakeMember(), fakeMember("Ben", "Marsh", "masculine")]);
    s.dispatch({ t: "view", view: { zone: "face", tab: "nose" } });
    expect(s.canUndo()).toBe(false);
    s.dispatch({ t: "edit", edit: { k: "shape", key: "noseSize", value: 0.8 } });
    s.dispatch({ t: "view", view: { member: 1, zone: "clothes", tab: "top", occasion: "party" } });
    expect(s.canUndo()).toBe(true);
    s.dispatch({ t: "edit", edit: { k: "shape", key: "weight", value: 0.9 } });
    expect(s.draft().view.member).toBe(1);
    s.undo();
    // Back to the moment before the weight change: member 1, Wear, Going out.
    expect(s.draft().view.member).toBe(1);
    expect(s.draft().view.zone).toBe("clothes");
    expect(s.draft().view.occasion).toBe("party");
    expect(s.draft().members[1].look.person.shape.weight).toBe(fakeMember().look.person.shape.weight);
    s.undo();
    // Before the nose change: member 0 in the Face zone, nose tab.
    expect(s.draft().view.member).toBe(0);
    expect(s.draft().view.zone).toBe("face");
    expect(s.draft().view.tab).toBe("nose");
    expect(s.draft().members[0].look.person.shape.noseSize).toBe(0.5);
    s.redo();
    expect(s.draft().members[0].look.person.shape.noseSize).toBe(0.8);
  });
});
