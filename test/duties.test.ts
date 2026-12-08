import { describe, expect, it } from "vitest";
import { attendWork, queueWalk } from "../src/sim/actions";
import {
  chooseDuty,
  dutyKind,
  dutyOpen,
  dutyPost,
  dutyView,
  rollDuties,
  settleLay,
  skipRoutine,
} from "../src/sim/duties";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";
import { WORK_SITES } from "../src/sim/workplaces";

const SIX = ["desk", "counter", "clinic", "design", "class", "shop"] as const;

describe("playable workplaces", () => {
  it("gives every place on the lane a person, a routine, and a choice that comes from the room", () => {
    const world = createWorld(3);
    const kinds = new Set(WORK_SITES.map((site) => dutyKind(site.id)));
    for (const kind of SIX) expect(kinds.has(kind), kind).toBe(true);
    for (const site of WORK_SITES) {
      const view = dutyView(world, site.id);
      expect(view, site.id).toBeTruthy();
      expect(view!.faces.length, site.id).toBeGreaterThan(0);
      expect(view!.routine.length, site.id).toBeGreaterThan(0);
      expect(view!.choices, site.id).toHaveLength(2);
      expect(view!.demand.length, site.id).toBeGreaterThan(0);
      expect(view!.demand.toLowerCase(), site.id).not.toContain("checklist");
    }
    const ferry = dutyView(world, "ferry");
    expect(ferry?.choices.map((choice) => choice.id)).toEqual(["take", "hold"]);
  });

  it("lets a choice rewrite the next day's board", () => {
    const world = createWorld(4);
    chooseDuty(world, "bakery", "sera");
    expect(dutyView(world, "bakery")?.choice).toBe("sera");
    rollDuties(world);
    const next = dutyView(world, "bakery");
    expect(next?.choice).toBeNull();
    expect(next?.demand).toContain("Sera is back");
    expect(next?.demand).toContain("Ludo");
    expect(next?.choices.find((choice) => choice.id === "sera")?.label).toBe("Bake Sera another tart");
    expect(next?.faces.some((face) => face.name === "Ludo")).toBe(false);
    expect(next?.faces.some((face) => face.name === "Sera")).toBe(true);

    chooseDuty(world, "harbor", "hold");
    rollDuties(world);
    world.clock.minute = 16 * 60 + 30;
    expect(dutyPost(world, "harbor")?.late).toBe(true);
    expect(dutyOpen(world, "harbor", true)).toBe(true);
    expect(dutyOpen(world, "harbor", false)).toBe(false);
    expect(dutyView(world, "harbor")?.open).toBe(true);
  });

  it("finishes routine work on its own after the player leaves, without paying a followed shift", () => {
    const world = createWorld(5);
    const player = world.agents.find((agent) => agent.role === "player")!;
    const harbor = WORK_SITES[0]!;
    player.x = harbor.useX;
    player.z = harbor.useZ;
    world.control.interact = true;
    simulate(world, 0.05);
    expect(player.action !== null && player.action.type === "shift").toBe(true);
    expect(queueWalk(world, player, player.x + 6, player.z, player.story ?? 0).ok).toBe(true);
    simulate(world, 0.25);
    expect(player.action?.type).not.toBe("shift");
    const before = player.money;
    world.clock.timeScale = 30;
    simulate(world, 0.25);
    expect(dutyPost(world, "harbor")?.routineDone).toBe(true);
    expect(player.money).toBe(before);
  });

  it("skips paperwork and still keeps the choice", () => {
    const world = createWorld(6);
    skipRoutine(world, "harbor");
    expect(dutyView(world, "harbor")?.routineDone).toBe(true);
    chooseDuty(world, "harbor", "hold");
    expect(dutyPost(world, "harbor")?.late).toBe(true);
    expect(dutyPost(world, "harbor")?.routineDone).toBe(true);
  });

  it("pays the stall while Bram is left running and the player is elsewhere", () => {
    const world = createWorld(7);
    const player = world.agents.find((agent) => agent.role === "player")!;
    player.x = 0;
    player.z = 0;
    attendWork(world, player, "ellison-stall", "alone");
    const before = player.money;
    world.clock.timeScale = 60;
    simulate(world, 1.2);
    expect(player.money - before).toBe(3);
    expect(dutyPost(world, "ellison-stall")?.running).toBe(true);
    expect(player.action === null).toBe(true);
  });

  it("switches attendance during the day and steps in only when asked", () => {
    const world = createWorld(8);
    const player = world.agents.find((agent) => agent.role === "player")!;
    const clinic = WORK_SITES.find((site) => site.id === "clinic")!;
    player.x = clinic.useX;
    player.z = clinic.useZ;
    attendWork(world, player, "clinic", "watch");
    expect(player.action === null).toBe(true);
    expect(dutyPost(world, "clinic")?.attendance).toBe("watch");
    attendWork(world, player, "clinic", "assign");
    expect(player.action !== null && player.action.type === "shift").toBe(true);
    attendWork(world, player, "clinic", "alone");
    expect(player.action === null).toBe(true);
    expect(dutyPost(world, "clinic")?.attendance).toBe("alone");
  });

  it("records a piece set in build mode as the kiln's decision", () => {
    const world = createWorld(9);
    chooseDuty(world, "kiln-market", "lay");
    expect(dutyPost(world, "kiln-market")?.wantsBuild).toBe(true);
    world.building.furniture.push({
      id: "kiln-piece",
      kind: "table",
      position: { x: 0, z: 0 },
      rotation: 0,
      footprint: { width: 1, depth: 1 },
    });
    settleLay(world);
    expect(dutyPost(world, "kiln-market")?.choice).toBe("lay");
    expect(dutyPost(world, "kiln-market")?.laid).toBe("table");
    expect(dutyPost(world, "kiln-market")?.wantsBuild).toBe(false);
    rollDuties(world);
    expect(dutyView(world, "kiln-market")?.demand).toContain("table");
  });

  it("keeps today's choice in a save", () => {
    const world = createWorld(10);
    chooseDuty(world, "reading-room", "oven");
    const loaded = deserializeWorld(serializeWorld(world));
    expect(dutyPost(loaded, "reading-room")?.choice).toBe("oven");
    rollDuties(loaded);
    expect(dutyView(loaded, "reading-room")?.demand).toContain("oven book");
  });
});
