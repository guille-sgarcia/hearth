import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { beginShift } from "../src/sim/shift";
import { stopAction } from "../src/sim/actions";
import {
  chooseCommute,
  commuteLabel,
  commuteMeters,
  laneIsWet,
  rideStops,
  WALK_ALWAYS,
  WALK_WHEN_FAIR,
  WALK_WHEN_PRESSED,
} from "../src/sim/commute";
import { LANE_Z } from "../src/sim/street-map";
import { simulate } from "../src/sim/simulate";
import type { Agent } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { workSiteById } from "../src/sim/workplaces";
import { syncStreetRides } from "../src/view/street-ride";

function actionOf(agent: Agent): Agent["action"] {
  return agent.action;
}

function resident(id: string): Agent {
  const agent = createWorld(1).agents.find((item) => item.id === id);
  if (!agent) throw new Error(id);
  return agent;
}

function ready(world: ReturnType<typeof createWorld>, id: string): Agent {
  const agent = world.agents.find((item) => item.id === id);
  if (!agent) throw new Error(id);
  for (const other of world.agents) {
    if (other.action?.type === "talk") other.action = null;
  }
  agent.action = null;
  return agent;
}

describe("walk or ride", () => {
  it("walks a short hop and rides when the trip is long, wet, or late", () => {
    expect(chooseCommute({ meters: WALK_ALWAYS, wet: true, late: true })).toBe("walk");
    expect(chooseCommute({ meters: 20, wet: false, late: false })).toBe("walk");
    expect(chooseCommute({ meters: 20, wet: true, late: false })).toBe("ride");
    expect(chooseCommute({ meters: 20, wet: false, late: true })).toBe("ride");
    expect(chooseCommute({ meters: WALK_WHEN_PRESSED, wet: true, late: false })).toBe("walk");
    expect(chooseCommute({ meters: WALK_WHEN_PRESSED + 0.1, wet: false, late: true })).toBe("ride");
    expect(chooseCommute({ meters: WALK_WHEN_FAIR, wet: false, late: false })).toBe("walk");
    expect(chooseCommute({ meters: WALK_WHEN_FAIR + 1, wet: false, late: false })).toBe("ride");
  });

  it("treats rain and storms as a wet street, and not every hour", () => {
    let wet = false;
    let dry = false;
    for (let day = 1; day <= 48 && !(wet && dry); day += 1) {
      for (const minute of [8 * 60, 11 * 60, 14 * 60]) {
        if (laneIsWet(4, day, minute)) wet = true;
        else dry = true;
      }
    }
    expect(wet).toBe(true);
    expect(dry).toBe(true);
    expect(laneIsWet(4, 1, 8 * 60)).toBe(laneIsWet(4, 1, 8 * 60 + 30));
  });

  it("keeps the cab on the carriageway between home and the press", () => {
    const adele = resident("adele");
    const press = workSiteById("press");
    if (!press) throw new Error("press");
    const meters = commuteMeters({ x: adele.x, z: adele.z }, { x: press.useX, z: press.useZ });
    expect(meters).toBeGreaterThan(WALK_WHEN_FAIR);
    const stops = rideStops(10, press.doorX);
    expect(stops.length).toBeGreaterThan(0);
    for (const stop of stops) {
      expect(stop.z).toBeLessThan(2.2);
      expect(stop.z).toBeGreaterThan(-12);
    }
    expect(stops[stops.length - 1]).toEqual({ x: press.doorX, z: LANE_Z });
  });

  it("sends Adele along the street in a ride when she is late for the press", () => {
    const world = createWorld(1);
    const adele = ready(world, "adele");
    const press = workSiteById("press")!;
    let rode = false;
    for (let t = 0; t < 22 && !rode; t += 0.05) {
      simulate(world, 0.05);
      rode = actionOf(adele)?.type === "ride";
    }
    const riding = actionOf(adele);
    expect(riding?.type).toBe("ride");
    if (riding?.type !== "ride") return;
    expect(riding.aim).toEqual({ place: "work", workplaceId: press.id });
    expect(adele.z).toBeCloseTo(LANE_Z, 0);
    const x = adele.x;
    simulate(world, 1.2);
    expect(adele.x).toBeGreaterThan(x + 2);
    expect(Math.abs(adele.z - LANE_Z)).toBeLessThan(1.5);
    const later = actionOf(adele)?.type;
    expect(later === "ride" || later === "go").toBe(true);
  });

  it("walks the last few meters instead of hailing a cab at the door", () => {
    const world = createWorld(2);
    const adele = ready(world, "adele");
    const press = workSiteById("press")!;
    adele.x = press.doorX;
    adele.z = 1.2;
    simulate(world, 0.2);
    expect(adele.action?.type).toBe("go");
    if (adele.action?.type !== "go") return;
    expect(adele.action.next).toMatchObject({ type: "arrive", aim: { place: "work", workplaceId: "press" }, by: "walk" });
  });

  it("rides home along the street when the shift closes", () => {
    const world = createWorld(3);
    const adele = ready(world, "adele");
    const press = workSiteById("press")!;
    world.clock.minute = 16 * 60 + 10;
    adele.x = press.useX;
    adele.z = press.useZ;
    adele.action = { type: "shift", workplaceId: press.id, banked: 0 };
    let headingHome = false;
    for (let t = 0; t < 16 && !headingHome; t += 0.05) {
      simulate(world, 0.05);
      const action = actionOf(adele);
      headingHome =
        (action?.type === "ride" && action.aim.place === "home") ||
        (action?.type === "go" && (action.next.type === "board" || action.next.type === "arrive") && action.next.aim.place === "home");
    }
    expect(headingHome).toBe(true);
    let onLane = false;
    for (let t = 0; t < 20 && !onLane; t += 0.05) simulate(world, 0.05);
    const homeRide = actionOf(adele);
    expect(homeRide?.type).toBe("ride");
    if (homeRide?.type !== "ride") return;
    expect(homeRide.aim.place).toBe("home");
    expect(adele.z).toBeCloseTo(LANE_Z, 0);
    const x = adele.x;
    simulate(world, 1.2);
    expect(adele.x).toBeLessThan(x - 2);
  });

  it("names the ride so it can be seen and stopped", () => {
    expect(commuteLabel({ type: "ride", waypoints: [], aim: { place: "work", workplaceId: "press" } })).toBe("Ride to the Print shop");
    expect(commuteLabel({ type: "go", waypoints: [], next: { type: "board", aim: { place: "work", workplaceId: "press" } }, stuck: 0 })).toBe("Walk out to the cab");
    expect(commuteLabel({ type: "go", waypoints: [], next: { type: "idle" }, stuck: 0 })).toBeNull();
  });

  it("pays the print shop only after the trip is finished", () => {
    const press = workSiteById("press")!;
    const stand = (status: "arrived" | "left" | "missed") => {
      const world = createWorld(1);
      const adele = ready(world, "adele");
      adele.x = press.useX;
      adele.z = press.useZ;
      adele.thinkAt = 1e9;
      adele.commute = { day: world.clock.day, workplaceId: press.id, status, by: "ride" };
      beginShift(adele, press.id, world);
      const shift = adele.channels?.posture?.type === "shift" ? adele.channels.posture : adele.action;
      if (shift?.type !== "shift") throw new Error("expected a shift");
      shift.banked = 3500;
      const before = adele.money;
      simulate(world, 3);
      return adele.money - before;
    };
    expect(stand("arrived")).toBeGreaterThan(0);
    expect(stand("left")).toBe(0);
    expect(stand("missed")).toBe(0);
  });

  it("stopping the cab forfeits the day's pay", () => {
    const world = createWorld(1);
    const adele = ready(world, "adele");
    let rode = false;
    for (let t = 0; t < 22 && !rode; t += 0.05) {
      simulate(world, 0.05);
      rode = actionOf(adele)?.type === "ride";
    }
    expect(actionOf(adele)?.type).toBe("ride");
    stopAction(world, adele);
    expect(adele.commute?.status).toBe("left");
    expect(actionOf(adele)?.type === "ride").toBe(false);
    const press = workSiteById("press")!;
    adele.x = press.useX;
    adele.z = press.useZ;
    adele.thinkAt = 1e9;
    beginShift(adele, press.id, world);
    const shift = adele.channels?.posture;
    if (shift?.type !== "shift") throw new Error("expected a shift");
    shift.banked = 3500;
    const before = adele.money;
    simulate(world, 3);
    expect(adele.money).toBe(before);
  });

  it("missing the trip keeps the shift from paying", () => {
    const world = createWorld(1);
    const adele = ready(world, "adele");
    adele.thinkAt = 1e9;
    world.clock.minute = 16 * 60 + 10;
    simulate(world, 0.2);
    expect(adele.commute?.status).toBe("missed");
    const press = workSiteById("press")!;
    world.clock.minute = 10 * 60;
    adele.x = press.useX;
    adele.z = press.useZ;
    adele.thinkAt = 1e9;
    beginShift(adele, press.id, world);
    const shift = adele.channels?.posture;
    if (shift?.type !== "shift") throw new Error("expected a shift");
    shift.banked = 3500;
    const before = adele.money;
    simulate(world, 3);
    expect(adele.money).toBe(before);
    expect(adele.memory.some((item) => item.text.includes("will not pay"))).toBe(true);
  });

  it("draws the cab on the street and takes it away when the ride ends", () => {
    const world = createWorld(1);
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    adele.x = 18;
    adele.z = LANE_Z;
    adele.yaw = Math.PI / 2;
    adele.action = { type: "ride", waypoints: [{ x: 40, z: LANE_Z }], aim: { place: "work", workplaceId: "press" } };
    const scene = new THREE.Scene();
    syncStreetRides(scene, world, 0.05);
    const cab = scene.getObjectByName("ride-adele");
    expect(cab).toBeTruthy();
    expect(cab?.position.x).toBeCloseTo(18);
    expect(cab?.position.z).toBeCloseTo(LANE_Z);
    expect(cab?.position.y).toBe(0);
    adele.action = null;
    syncStreetRides(scene, world, 0.05);
    expect(scene.getObjectByName("ride-adele")).toBeUndefined();
  });
});
