import { describe, expect, it } from "vitest";
import { promptFor } from "../src/hud/hud";
import { chooseIntent } from "../src/sim/decisions";
import { findPath } from "../src/sim/grid";
import { arriveGuest, doorStep, isGuest, leaveGuest, mayEnter, switchHousehold, welcome } from "../src/sim/households";
import { pointBlocked } from "../src/sim/layout";
import { setShiftRun } from "../src/sim/jobs";
import { purseMarks } from "../src/sim/link";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";

describe("households on the same street", () => {
  it("keeps Birch next door and welcomes them at Ash when the lane opens", () => {
    const world = createWorld(1);
    expect(world.households.map((home) => home.id)).toEqual(["ash", "birch"]);
    expect(world.agents.find((agent) => agent.id === "adele")?.householdId).toBe("birch");
    expect(world.agents.find((agent) => agent.id === "ren")?.householdId).toBe("birch");
    expect(isGuest(world, "adele", "ash")).toBe(true);
    expect(isGuest(world, "ren", "ash")).toBe(true);
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    expect(chooseIntent(world, adele).type).not.toBe("visit");
    const door = doorStep("birch-house");
    expect(door).not.toBeNull();
    expect(pointBlocked(door!.x, door!.z)).toBe(false);
    expect(findPath(10.4, 1.7, door!.x, door!.z)).not.toBeNull();
  });

  it("switches who you play without unloading the street or the shift", () => {
    const world = createWorld(2);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    mira.action = { type: "shift", workplaceId: "harbor", banked: 40 };
    jonah.action = { type: "go", waypoints: [{ x: 30, z: 1.2 }], next: { type: "shift", workplaceId: "bakery" }, stuck: 0 };
    const ids = world.agents.map((agent) => agent.id);
    const minute = world.clock.minute;
    const played = switchHousehold(world, "birch");
    expect(played?.id).toBe("adele");
    expect(played?.role).toBe("player");
    expect(mira.role).toBe("resident");
    expect(mira.action).toMatchObject({ type: "shift", workplaceId: "harbor" });
    expect(jonah.action?.type).toBe("go");
    expect(world.agents.map((agent) => agent.id)).toEqual(ids);
    expect(world.objects.length).toBeGreaterThan(10);
    simulate(world, 0.4);
    expect(world.clock.minute).toBeGreaterThan(minute);
    expect(world.agents.find((agent) => agent.id === "mira")).toBe(mira);
    expect(promptFor(world, played!)).not.toMatch(/loading/i);
  });

  it("keeps the old household's shift paying after you play the other home", () => {
    const world = createWorld(3);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    jonah.action = { type: "talk", partnerId: "mira", remaining: 100000 };
    setShiftRun(world, "mira", true);
    switchHousehold(world, "birch");
    expect(mira.role).toBe("resident");
    const before = purseMarks(world);
    world.clock.timeScale = 90;
    simulate(world, 1.2);
    expect(purseMarks(world)).toBe(before + 6);
    expect(mira.money).toBe(purseMarks(world));
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    expect(adele.money).not.toBe(mira.money);
  });

  it("lets a guest in when they are known, and keeps the door shut when they are not", () => {
    const world = createWorld(4);
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    leaveGuest(world, "adele");
    leaveGuest(world, "ren");
    world.clock.minute = 19 * 60;
    jonah.needs = { hunger: 90, energy: 90, social: 20, purpose: 90 };
    jonah.socialCooldown = 0;
    jonah.x = doorStep("birch-house")!.x;
    jonah.z = doorStep("birch-house")!.z;
    jonah.action = null;
    expect(welcome(world, jonah, "birch")).toBe(true);
    expect(chooseIntent(world, jonah)).toMatchObject({ type: "visit", hostHouseholdId: "birch" });
    simulate(world, 0.2);
    expect(isGuest(world, "jonah", "birch")).toBe(true);
    const bed = world.objects.find((object) => object.id === "birch-bed")!;
    expect(mayEnter(world, jonah, bed)).toBe(true);
    leaveGuest(world, "jonah");
    expect(mayEnter(world, jonah, bed)).toBe(false);
    expect(arriveGuest(world, jonah, "birch")).toBe(true);

    leaveGuest(world, "jonah");
    for (const rel of world.relationships) {
      if (rel.a === "jonah" || rel.b === "jonah") rel.affinity = 0;
    }
    expect(welcome(world, jonah, "birch")).toBe(false);
    expect(arriveGuest(world, jonah, "birch")).toBe(false);
    expect(isGuest(world, "jonah", "birch")).toBe(false);
  });

  it("remembers the visit and who is played", () => {
    const world = createWorld(5);
    switchHousehold(world, "birch");
    const loaded = deserializeWorld(serializeWorld(world, "2026-11-10T00:00:00.000Z"));
    expect(loaded.visits).toEqual(world.visits);
    expect(loaded.agents.find((agent) => agent.role === "player")?.id).toBe("adele");
    expect(loaded.households.map((home) => home.memberIds)).toEqual([["mira", "jonah"], ["adele", "ren"]]);
  });
});
