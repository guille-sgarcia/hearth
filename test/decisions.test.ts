import { describe, expect, it } from "vitest";
import { chooseIntent } from "../src/sim/decisions";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import { affinityBetween, willAcceptTalk } from "../src/sim/relationships";
import type { Agent } from "../src/sim/types";

function world() {
  return createWorld(11);
}

describe("utility decisions", () => {
  it("sends a hungry person to food storage", () => {
    const w = world();
    const jonah = w.agents.find((agent) => agent.id === "jonah")!;
    jonah.x = 6.55;
    jonah.z = 4.15;
    jonah.needs = { hunger: 12, energy: 90, social: 90, purpose: 90 };
    jonah.socialCooldown = 30;
    expect(chooseIntent(w, jonah)).toMatchObject({ type: "eat" });
  });

  it("eats food already in hand instead of taking more from the fridge", () => {
    const w = world();
    const jonah = w.agents.find((agent) => agent.id === "jonah")!;
    jonah.x = 6.55;
    jonah.z = 4.15;
    jonah.needs = { hunger: 12, energy: 90, social: 90, purpose: 90 };
    jonah.socialCooldown = 30;
    jonah.carried = { kind: "food", from: "fridge" };
    const intent = chooseIntent(w, jonah);
    expect(intent.type).toBe("eat");
    if (intent.type === "eat") expect(intent.objectId).not.toBe("ash-fridge");
  });

  it("sends an exhausted person to a bed at night", () => {
    const w = world();
    w.clock.minute = 23 * 60;
    const ren = w.agents.find((agent) => agent.id === "ren")!;
    ren.x = 13.55;
    ren.z = 6.35;
    ren.needs = { hunger: 85, energy: 8, social: 85, purpose: 85 };
    ren.traits.nightOwl = false;
    ren.socialCooldown = 30;
    expect(chooseIntent(w, ren)).toMatchObject({ type: "sleep" });
  });

  it("sends a diligent person to the desk once the shift has closed", () => {
    const w = world();
    w.clock.minute = 18 * 60;
    const adele = w.agents.find((agent) => agent.id === "adele")!;
    adele.x = 13.15;
    adele.z = 7.15;
    adele.needs = { hunger: 92, energy: 92, social: 92, purpose: 8 };
    adele.traits.diligence = 0.95;
    adele.socialCooldown = 30;
    expect(chooseIntent(w, adele)).toMatchObject({ type: "work", objectId: "ash-desk" });
  });

  it("crosses toward a close bond and otherwise uses a social object", () => {
    const w = world();
    w.clock.minute = 19 * 60;
    const mira = w.agents.find((agent) => agent.id === "mira")!;
    const adele = w.agents.find((agent) => agent.id === "adele")!;
    const ren = w.agents.find((agent) => agent.id === "ren")!;
    adele.needs = { hunger: 95, energy: 95, social: 12, purpose: 95 };
    adele.traits.sociability = 0.8;
    adele.socialCooldown = 0;
    adele.x = 22.4;
    adele.z = 3.15;
    mira.x = 40;
    mira.z = 20;
    ren.x = 38;
    ren.z = 18;
    for (const rel of w.relationships) rel.affinity = 8;
    expect(chooseIntent(w, adele).type).toBe("social");

    const close = w.relationships.find((rel) => rel.a === "adele" && rel.b === "mira")!;
    close.affinity = 84;
    mira.x = 4;
    mira.z = 3.2;
    adele.x = 24;
    adele.z = 4;
    expect(chooseIntent(w, adele)).toMatchObject({ type: "seek", partnerId: "mira" });
  });

  it("lets a distant acquaintance decline and a friend accept", () => {
    const w = world();
    const jonah = w.agents.find((agent) => agent.id === "jonah")!;
    const ren = w.agents.find((agent) => agent.id === "ren")!;
    ren.needs = { hunger: 80, energy: 80, social: 82, purpose: 80 };
    const rel = w.relationships.find((item) => item.a === "jonah" && item.b === "ren")!;
    rel.affinity = 2;
    expect(willAcceptTalk(w, jonah, ren)).toBe(false);
    rel.affinity = 70;
    expect(willAcceptTalk(w, jonah, ren)).toBe(true);
  });

  it("does not autopilot the player", () => {
    const w = world();
    const mira = w.agents.find((agent) => agent.id === "mira")!;
    const start = { x: mira.x, z: mira.z };
    simulate(w, 4);
    expect(mira.x).toBeCloseTo(start.x, 5);
    expect(mira.z).toBeCloseTo(start.z, 5);
    expect(mira.action).toBeNull();
  });

  it("raises affinity after a conversation and keeps it on the same agents", () => {
    const w = world();
    const jonah = w.agents.find((agent) => agent.id === "jonah")!;
    const ren = w.agents.find((agent) => agent.id === "ren")!;
    // Evening at the house favors the phone. Out on open ground, the person beside them is the conversation.
    jonah.x = -10;
    jonah.z = -18;
    ren.x = -9.4;
    ren.z = -18;
    jonah.action = null;
    ren.action = null;
    jonah.thinkAt = 0;
    ren.thinkAt = 0;
    jonah.needs = { hunger: 90, energy: 90, social: 10, purpose: 90 };
    ren.needs = { hunger: 90, energy: 90, social: 20, purpose: 90 };
    for (const agent of w.agents) {
      if (agent.id !== "jonah" && agent.id !== "ren") {
        agent.x = -36;
        agent.z = -8;
        agent.needs = { hunger: 95, energy: 95, social: 95, purpose: 95 };
      }
    }
    w.clock.minute = 19 * 60;
    const before = affinityBetween(w, "jonah", "ren");
    simulate(w, 14);
    expect(affinityBetween(w, "jonah", "ren")).toBeGreaterThan(before);
    expect(w.agents.map((agent) => agent.id)).toEqual(["mira", "jonah", "adele", "ren", "nia"]);
  });

  it("leaves a stroll for hunger, energy, or fun and keeps one when those are fine", () => {
    function stroll(seed: number) {
      const sim = createWorld(seed);
      const ren = sim.agents.find((agent) => agent.id === "ren")!;
      for (const other of sim.agents) {
        if (other.id === "ren") continue;
        other.action = { type: "talk", partnerId: "ren", remaining: 8000 };
        delete other.channels;
        other.queue = [];
        other.thinkAt = 9_000_000;
        other.x = 80;
        other.z = 40;
      }
      ren.x = 13.55;
      ren.z = 6.35;
      ren.goals = [];
      ren.socialCooldown = 400;
      ren.queue = [];
      ren.lastAct = undefined;
      ren.traits.nightOwl = false;
      ren.needs = { hunger: 92, energy: 92, social: 92, purpose: 92 };
      ren.motives = { fun: 92, hygiene: 92, comfort: 92 };
      ren.action = { type: "go", waypoints: [{ x: ren.x + 4, z: ren.z }], next: { type: "idle" }, stuck: 0 };
      ren.thinkAt = 9_000_000;
      delete ren.channels;
      return { sim, ren };
    }
    function aim(ren: Agent): string {
      const action = ren.action;
      if (action?.type === "go" && action.next.type === "idle") return "wander";
      if (action?.type === "go" && action.next.type === "use") {
        if (action.next.verb === "eat" || action.next.verb === "sleep") return action.next.verb;
        return action.next.clip ?? action.next.verb;
      }
      if (action?.type === "use") {
        if (action.verb === "eat" || action.verb === "sleep") return action.verb;
        return action.clip ?? action.verb;
      }
      return action?.type ?? "none";
    }

    const fed = stroll(2);
    const same = fed.ren.action;
    simulate(fed.sim, 1);
    expect(fed.ren.action).toBe(same);
    expect(aim(fed.ren)).toBe("wander");

    const hungry = stroll(3);
    hungry.ren.needs.hunger = 12;
    simulate(hungry.sim, 1);
    expect(aim(hungry.ren)).toBe("eat");

    const tired = stroll(4);
    tired.sim.clock.minute = 23 * 60;
    tired.ren.needs.energy = 8;
    simulate(tired.sim, 1);
    expect(aim(tired.ren)).toBe("sleep");

    const bored = stroll(5);
    bored.ren.motives = { fun: 8, hygiene: 92, comfort: 92 };
    simulate(bored.sim, 1);
    expect(["watch", "listen", "read", "work"]).toContain(aim(bored.ren));
  });
});
