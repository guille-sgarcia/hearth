import { describe, expect, it } from "vitest";
import { beginIntent, cancelAction } from "../src/sim/actions";
import { runningActivities } from "../src/sim/channels";
import { chooseIntent, VISIT_BASE } from "../src/sim/decisions";
import { arriveGuest, doorStep, endVisits, isGuest, leaveGuest, mayEnter, VISIT_MINUTES } from "../src/sim/households";
import { setShiftRun } from "../src/sim/jobs";
import { applyTick, captureTick } from "../src/sim/live-tick";
import { purseMarks } from "../src/sim/link";
import { motiveLevels } from "../src/sim/needs";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { dropMember, formGroup } from "../src/sim/social/model";
import { performSocial } from "../src/sim/social/offers";
import { simulate } from "../src/sim/simulate";
import type { Agent, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";

function person(world: World, id: string): Agent {
  const found = world.agents.find((agent) => agent.id === id);
  if (!found) throw new Error(`missing ${id}`);
  return found;
}

describe("whole-game review: simulation fixes", () => {
  it("keeps every resident washed and moving, and ends visits, over two days", () => {
    const world = createWorld(7);
    world.clock.timeScale = 1.5;
    let lowestNia = 100;
    let visitsSeen = 0;
    let longestVisit = 0;
    const stuckSince = new Map<string, number>();
    let worstStuck = 0;
    for (let m = 0; m < 1440 * 2; m += 1) {
      for (let k = 0; k < 14; k++) simulate(world, 0.05);
      const now = world.clock.day * 1440 + world.clock.minute;
      for (const visit of world.visits) {
        visitsSeen += 1;
        longestVisit = Math.max(longestVisit, now - (visit.since ?? now));
      }
      if (m > 1440) lowestNia = Math.min(lowestNia, motiveLevels(person(world, "nia")).hygiene);
      for (const agent of world.agents) {
        if (agent.role === "player") continue;
        const arrived = runningActivities(agent).some((action) => action.type === "go" && action.waypoints.length === 0);
        if (!arrived) stuckSince.delete(agent.id);
        else {
          if (!stuckSince.has(agent.id)) stuckSince.set(agent.id, m);
          worstStuck = Math.max(worstStuck, m - (stuckSince.get(agent.id) ?? m));
        }
      }
    }
    // Maple House has a sink now: Nia washes (her hygiene sat at 0 for good).
    expect(lowestNia).toBeGreaterThan(0);
    // Visits happen and none outlives its time.
    expect(visitsSeen).toBeGreaterThan(0);
    expect(longestVisit).toBeLessThanOrEqual(VISIT_MINUTES + 1);
    expect(worstStuck).toBeLessThan(5);
    for (const agent of world.agents) if (agent.role !== "player") expect(agent.needs.hunger, agent.id).toBeGreaterThan(0);
  }, 180000);

  it("starts Adele and Ren as guests at Ash, and sees them home after the visit's time", () => {
    const world = createWorld(1);
    expect(isGuest(world, "adele", "ash")).toBe(true);
    expect(isGuest(world, "ren", "ash")).toBe(true);
    const opened = world.clock.day * 1440 + world.clock.minute;
    expect(world.visits.every((visit) => visit.since === opened)).toBe(true);
    world.clock.minute += VISIT_MINUTES - 1;
    endVisits(world);
    expect(isGuest(world, "adele", "ash")).toBe(true);
    world.clock.minute += 2;
    endVisits(world);
    expect(world.visits).toEqual([]);
    const sofa = world.objects.find((object) => object.id === "ash-sofa")!;
    expect(mayEnter(world, person(world, "adele"), sofa)).toBe(false);
  });

  it("ends a visit at night, and when the guest goes home to use something", () => {
    const world = createWorld(2);
    world.clock.minute = 21 * 60;
    endVisits(world);
    expect(world.visits).toEqual([]);

    world.clock.minute = 14 * 60;
    const adele = person(world, "adele");
    expect(arriveGuest(world, adele, "ash")).toBe(true);
    cancelAction(world, adele);
    beginIntent(world, adele, { type: "eat", objectId: "birch-cupboard" });
    expect(isGuest(world, "adele", "ash")).toBe(false);
  });

  it("scores a visit from a base of 30, and asks nobody over late at night", () => {
    expect(VISIT_BASE).toBe(30);
    const world = createWorld(4);
    leaveGuest(world, "adele");
    leaveGuest(world, "ren");
    const jonah = person(world, "jonah");
    jonah.needs = { hunger: 90, energy: 90, social: 20, purpose: 90 };
    jonah.socialCooldown = 0;
    const door = doorStep("birch-house")!;
    jonah.x = door.x;
    jonah.z = door.z + 4;
    world.clock.minute = 22 * 60;
    for (let i = 0; i < 20; i++) expect(chooseIntent(world, jonah).type).not.toBe("visit");
  });

  it("pays a shift that is left running", () => {
    const world = createWorld(3);
    world.clock.minute = 9 * 60;
    world.clock.timeScale = 90;
    setShiftRun(world, "jonah", true);
    const jonah = person(world, "jonah");
    const before = purseMarks(world);
    // Under an hour inside the bakery's shift: the time is banked.
    for (let i = 0; i < 10; i++) simulate(world, 0.05);
    expect(world.shiftBank.jonah ?? 0).toBeGreaterThan(0);
    // Over two hours: whole hours are paid, from the running shift.
    for (let i = 0; i < 20; i++) simulate(world, 0.05);
    expect(jonah.memory.some((line) => /^Earned \d+ marks from the /.test(line.text))).toBe(true);
    expect(purseMarks(world)).toBeGreaterThan(before);
  });

  it("lets a paused sit go when a chat ends through dropMember or a leave", () => {
    for (const how of ["drop", "leave"] as const) {
      const world = createWorld(5);
      const adele = person(world, "adele");
      const ren = person(world, "ren");
      cancelAction(world, adele);
      cancelAction(world, ren);
      const sofa = world.objects.find((object) => object.id === "ash-sofa")!;
      const sit = { type: "use" as const, objectId: sofa.id, verb: "sit" as const, clip: "sit" as const, remaining: 40, stage: "hold" as const, label: "Sit" };
      const talk = { type: "talk" as const, partnerId: "ren", remaining: 20 };
      // Got up off the sofa to chat across the room: the sit waits, still holding the sofa.
      adele.channels = { posture: null, hands: null, attention: talk, paused: [{ channel: "posture", action: sit }] };
      adele.action = talk;
      sofa.occupantId = adele.id;
      adele.x = sofa.useX + 4;
      adele.z = sofa.useZ;
      ren.channels = { posture: null, hands: null, attention: { type: "talk", partnerId: "adele", remaining: 20 }, paused: [] };
      ren.action = ren.channels.attention;
      formGroup(world, ["adele", "ren"], "stand", "chat", "ren", "ren", 20);
      if (how === "drop") dropMember(world, "ren");
      else performSocial(world, adele, ren, "leave");
      expect(adele.channels?.attention ?? null, how).toBeNull();
      expect(adele.action?.type === "talk", how).toBe(false);
      expect(sofa.occupantId, how).toBeNull();
    }
  });

  it("carries visits, shift banks, goals, last act, dawn, emotion and hands to the window's world", () => {
    const worker = createWorld(7);
    worker.clock.timeScale = 1.5;
    const view = deserializeWorld(serializeWorld(worker, "2026-12-09T00:00:00.000Z"));
    worker.shiftBank.mira = 123;
    const pick = (world: World) => ({
      visits: world.visits,
      shiftRun: world.shiftRun,
      shiftBank: world.shiftBank,
      agents: world.agents.map((agent) => ({
        id: agent.id,
        goals: agent.goals,
        lastAct: agent.lastAct,
        dawn: agent.dawn,
        emotion: agent.emotion,
        hands: agent.hands,
        carried: agent.carried,
      })),
    });
    let sawVisit = false;
    let sawDawn = false;
    for (let m = 0; m < 1440; m += 1) {
      for (let k = 0; k < 14; k++) simulate(worker, 0.05);
      if (m % 15 !== 0 && m !== 1439) continue;
      // As if posted from the worker: a structured clone.
      applyTick(view, structuredClone(captureTick(worker, m, [], 0)));
      expect(pick(view)).toEqual(pick(worker));
      sawVisit ||= worker.visits.length > 0;
      sawDawn ||= worker.agents.some((agent) => agent.dawn !== undefined);
    }
    expect(sawVisit).toBe(true);
    expect(sawDawn).toBe(true);
    expect(view.shiftBank.mira).toBe(123);
    // A save of the window's world keeps them.
    const saved = deserializeWorld(serializeWorld(view, "2026-12-09T00:00:00.000Z"));
    expect(saved.visits).toEqual(worker.visits);
    expect(saved.shiftBank).toEqual(worker.shiftBank);
  }, 120000);
});
