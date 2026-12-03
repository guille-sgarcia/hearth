import { describe, expect, it } from "vitest";
import { createPump } from "../src/creator/stage/pump";
import { createTurntable } from "../src/creator/stage/turntable";
import { FRAMINGS } from "../src/creator/framing";

function* build(look: string, stages: number, log: string[]): Generator<string, string, void> {
  for (let i = 0; i < stages; i++) {
    log.push(`${look}:${i}`);
    yield `s${i}`;
  }
  return `fig(${look})`;
}

describe("creator stage pump", () => {
  it("runs one build, keeps one waiting, newest wins", () => {
    const log: string[] = [];
    const ready: string[] = [];
    let clock = 0;
    const pump = createPump<string, string>({ start: (l) => build(l, 3, log), ready: (f) => ready.push(f), budget: 0, now: () => clock });
    pump.request("a");
    pump.request("b");
    pump.request("c");
    expect(pump.queue()).toEqual({ running: "a", waiting: "c" });
    expect(pump.busySince()).toBe(0);
    clock = 5;
    while (pump.step()) clock++;
    // "a" finishes (never abandoned), "b" was replaced by "c".
    expect(ready).toEqual(["fig(a)", "fig(c)"]);
    expect(log.some((l) => l.startsWith("b"))).toBe(false);
    expect(pump.busySince()).toBeNull();
  });

  it("a waiting step lets the frame go on", () => {
    let waits = 2;
    function* slow(): Generator<string, string, void> {
      while (waits-- > 0) yield "wait";
      return "done";
    }
    const ready: string[] = [];
    const pump = createPump<string, string>({ start: () => slow(), ready: (f) => ready.push(f), budget: 1000 });
    pump.request("x");
    expect(pump.step()).toBe(true);
    expect(ready).toEqual([]);
    pump.step();
    pump.step();
    expect(ready).toEqual(["done"]);
  });

  it("dispose stops it", () => {
    const ready: string[] = [];
    const pump = createPump<string, string>({ start: (l) => build(l, 2, []), ready: (f) => ready.push(f) });
    pump.request("a");
    pump.dispose();
    expect(pump.step()).toBe(false);
    pump.request("b");
    expect(ready).toEqual([]);
  });
});

describe("creator turntable", () => {
  it("eases to the framing, turns by drag and comes back to the front", () => {
    const t = createTurntable("full");
    const aim = [0, 0.92, 0] as const;
    let pose = t.snap(aim);
    expect(pose.position[2]).toBeGreaterThan(4);
    t.setFraming("head");
    for (let i = 0; i < 60; i++) pose = t.step(1 / 60, [0, 1.65, 0]);
    expect(pose.target[1]).toBeCloseTo(1.65, 2);
    expect(Math.hypot(pose.position[1] - pose.target[1], pose.position[2] - pose.target[2])).toBeCloseTo(FRAMINGS.head.distance, 1);
    t.drag(100);
    for (let i = 0; i < 60; i++) pose = t.step(1 / 60, [0, 1.65, 0]);
    expect(pose.yaw).toBeGreaterThan(0.9);
    t.front();
    for (let i = 0; i < 60; i++) pose = t.step(1 / 60, [0, 1.65, 0]);
    expect(Math.abs(pose.yaw)).toBeLessThan(0.02);
    t.setFraming("full", true);
    for (let i = 0; i < 60; i++) pose = t.step(1 / 60, aim);
    expect(pose.yaw).toBeCloseTo(Math.PI / 2, 1);
  });
});
