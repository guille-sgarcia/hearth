import { describe, expect, it } from "vitest";
import { DEFAULT_YEARS_PER_DAY, agePeople, lifeStageOf, setAgeSpeed, yearsOf } from "../src/sim/aging";
import { BUSY_AT, DAY_SHIFT, QUIET_AT, blockToneLabel, bustleTone, dayLine, driftNeighborhood, shopOpen } from "../src/sim/block";
import { atHome } from "../src/sim/commute";
import { applyTick, captureTick } from "../src/sim/live-tick";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import { STRUCTURES } from "../src/sim/layout";
import { applyStream } from "../src/sim/stream";
import { createWorld } from "../src/sim/world";
import { WORK_SITES } from "../src/sim/workplaces";

const openAt = (day: number, minute: number) => WORK_SITES.filter((site) => shopOpen(site.id, day, minute)).map((site) => site.id);

describe("age on the clock", () => {
  it("starts the lane as adults and names a stage from age", () => {
    const world = createWorld(1);
    expect(yearsOf(world.agents.find((agent) => agent.id === "mira")!)).toBe(29);
    expect(yearsOf(world.agents.find((agent) => agent.id === "jonah")!)).toBe(31);
    expect(yearsOf(world.agents.find((agent) => agent.id === "adele")!)).toBe(44);
    expect(yearsOf(world.agents.find((agent) => agent.id === "ren")!)).toBe(27);
    for (const agent of world.agents) expect(agent.lifeStage).toBe("adult");
    expect(lifeStageOf(17.9)).toBe("child");
    expect(lifeStageOf(18)).toBe("adult");
    expect(lifeStageOf(64.9)).toBe("adult");
    expect(lifeStageOf(65)).toBe("elder");
    expect(world.ageYearsPerDay).toBe(DEFAULT_YEARS_PER_DAY);
  });

  it("ages with the clock, and a higher speed or pace ages further", () => {
    const slow = createWorld(1);
    const fast = createWorld(1);
    slow.ageYearsPerDay = 1;
    fast.ageYearsPerDay = 4;
    const before = yearsOf(slow.agents[0]);
    agePeople(slow, 1440);
    agePeople(fast, 1440);
    expect(yearsOf(slow.agents[0]) - before).toBeCloseTo(1);
    expect(yearsOf(fast.agents[0]) - before).toBeCloseTo(4);

    const calm = createWorld(1);
    const rush = createWorld(1);
    calm.ageYearsPerDay = 365;
    rush.ageYearsPerDay = 365;
    rush.clock.timeScale = 6;
    const calmBefore = yearsOf(calm.agents[0]);
    const rushBefore = yearsOf(rush.agents[0]);
    simulate(calm, 1);
    simulate(rush, 1);
    expect(yearsOf(rush.agents[0]) - rushBefore).toBeGreaterThan((yearsOf(calm.agents[0]) - calmBefore) * 3);
  });

  it("can hold age while the day still moves", () => {
    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const age = yearsOf(mira);
    const minute = world.clock.minute;
    setAgeSpeed(world, 0);
    simulate(world, 2);
    expect(world.clock.minute).toBeGreaterThan(minute);
    expect(yearsOf(mira)).toBe(age);
    setAgeSpeed(world, -5);
    expect(world.ageYearsPerDay).toBe(DEFAULT_YEARS_PER_DAY);
    setAgeSpeed(world, Number.NaN);
    expect(world.ageYearsPerDay).toBe(DEFAULT_YEARS_PER_DAY);
  });

  it("follows a birthday into the next stage without moving the person", () => {
    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const x = mira.x;
    const z = mira.z;
    mira.ageYears = 17.5;
    mira.lifeStage = "child";
    world.ageYearsPerDay = 365;
    simulate(world, 2);
    expect(mira.lifeStage).toBe("adult");
    expect(yearsOf(mira)).toBeGreaterThan(18);
    expect(mira.memory.some((item) => item.text === "Mira is an adult now")).toBe(true);
    expect(mira.x).toBe(x);
    expect(mira.z).toBe(z);

    mira.ageYears = 64.2;
    mira.lifeStage = "adult";
    agePeople(world, 1440);
    expect(mira.lifeStage).toBe("elder");
    expect(mira.memory.some((item) => item.text === "Mira is an elder now")).toBe(true);
    expect(mira.x).toBe(x);
    expect(mira.z).toBe(z);
  });

  it("keeps age, stage, and the block record in a save, and fills them for an older one", () => {
    const world = createWorld(4);
    world.ageYearsPerDay = 2;
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    mira.ageYears = 12;
    mira.lifeStage = "child";
    world.clock.minute = 3 * 60;
    driftNeighborhood(world, 12 * 60);
    const loaded = deserializeWorld(serializeWorld(world));
    const again = loaded.agents.find((agent) => agent.id === "mira")!;
    expect(loaded.ageYearsPerDay).toBe(2);
    expect(again.ageYears).toBe(12);
    expect(again.lifeStage).toBe("child");
    expect(loaded.neighborhood.bustle).toBeCloseTo(world.neighborhood.bustle);
    expect(loaded.neighborhood.drift).toEqual(world.neighborhood.drift);

    const envelope = JSON.parse(serializeWorld(world)) as { world: { ageYearsPerDay?: number; neighborhood?: unknown; agents: Record<string, unknown>[] } };
    delete envelope.world.ageYearsPerDay;
    delete envelope.world.neighborhood;
    for (const agent of envelope.world.agents) {
      delete agent.ageYears;
      delete agent.lifeStage;
    }
    const older = deserializeWorld(JSON.stringify(envelope));
    expect(older.ageYearsPerDay).toBe(DEFAULT_YEARS_PER_DAY);
    expect(older.agents.find((agent) => agent.id === "mira")!.ageYears).toBe(29);
    expect(older.agents.every((agent) => agent.lifeStage === "adult")).toBe(true);
    expect(older.neighborhood.residentIds).toEqual(["adele", "jonah", "mira", "nia", "ren"]);
  });
});

describe("neighborhood record", () => {
  it("reads a busy morning, a thinner Saturday, and a shut night", () => {
    const world = createWorld(1);
    expect(world.neighborhood.openShopIds).toEqual(openAt(1, 9 * 60 + 24));
    expect(world.neighborhood.openShopIds).toHaveLength(WORK_SITES.length);
    expect(bustleTone(world.neighborhood.bustle)).toBe("busy");
    expect(blockToneLabel(world.neighborhood.bustle)).toBe("busy block");
    expect(openAt(6, 10 * 60).length).toBeGreaterThan(0);
    expect(openAt(6, 10 * 60).length).toBeLessThan(WORK_SITES.length);
    expect(openAt(7, 12 * 60)).toHaveLength(0);
    expect(openAt(1, 3 * 60)).toHaveLength(0);
    expect(world.neighborhood.bustle).toBeGreaterThanOrEqual(BUSY_AT);
  });

  it("drifts quieter when the shops shut, and busier when they open again", () => {
    const world = createWorld(1);
    const started = world.neighborhood.bustle;
    world.clock.minute = 3 * 60;
    driftNeighborhood(world, 60);
    expect(world.neighborhood.openShopIds).toHaveLength(0);
    expect(world.neighborhood.bustle).toBeLessThan(started);
    expect(world.neighborhood.bustle).toBeGreaterThan(QUIET_AT);
    expect(bustleTone(world.neighborhood.bustle)).toBe("busy");
    expect(world.neighborhood.drift).toEqual([]);

    driftNeighborhood(world, 12 * 60);
    expect(bustleTone(world.neighborhood.bustle)).toBe("quiet");
    expect(world.neighborhood.drift).toContain("The block grew quieter");

    world.clock.day = 2;
    world.clock.minute = 10 * 60;
    driftNeighborhood(world, 12 * 60);
    expect(bustleTone(world.neighborhood.bustle)).toBe("busy");
    expect(world.neighborhood.drift).toContain("The block grew busier");
  });

  it("lets a new day nudge bustle a little from who is home and which doors are open", () => {
    expect(dayLine(0, 4, 0, 8)).toBe(0);
    expect(dayLine(4, 4, 8, 8)).toBeCloseTo(1);
    expect(dayLine(2, 4, 4, 8)).toBeCloseTo(0.5);

    const shut = createWorld(1);
    shut.clock.day = 7;
    shut.clock.minute = 12 * 60;
    shut.neighborhood.bustle = 0.36;
    const ids = shut.agents.map((agent) => agent.id);
    const spots = shut.agents.map((agent) => ({ id: agent.id, x: agent.x, z: agent.z }));
    const homes = shut.households.map((home) => home.homeChunkId);
    driftNeighborhood(shut, 0, true);
    expect(shut.neighborhood.openShopIds).toHaveLength(0);
    expect(shut.agents.filter((agent) => atHome(agent)).length).toBeLessThan(shut.agents.length);
    expect(shut.neighborhood.bustle).toBeCloseTo(0.36 - DAY_SHIFT);
    expect(shut.neighborhood.drift).toContain("A new day shifted the block");
    expect(shut.agents.map((agent) => agent.id)).toEqual(ids);
    expect(shut.households.map((home) => home.homeChunkId)).toEqual(homes);
    for (const agent of shut.agents) {
      const spot = spots.find((item) => item.id === agent.id)!;
      expect(agent.x).toBe(spot.x);
      expect(agent.z).toBe(spot.z);
    }

    const full = createWorld(1);
    full.clock.day = 7;
    full.clock.minute = 12 * 60;
    full.neighborhood.bustle = 0.36;
    for (const agent of full.agents) {
      if (atHome(agent)) continue;
      const home = STRUCTURES.find((item) => item.id === agent.homeChunkId);
      if (!home) continue;
      agent.x = (home.minX + home.maxX) / 2;
      agent.z = (home.minZ + home.maxZ) / 2;
    }
    expect(full.agents.filter((agent) => atHome(agent))).toHaveLength(full.agents.length);
    driftNeighborhood(full, 0, true);
    expect(full.agents).toHaveLength(ids.length);
    expect(full.neighborhood.bustle).toBeCloseTo(0.36 + DAY_SHIFT);

    const open = createWorld(1);
    open.clock.minute = 10 * 60;
    open.neighborhood.bustle = 0.5;
    driftNeighborhood(open, 0, true);
    expect(open.neighborhood.openShopIds).toHaveLength(WORK_SITES.length);
    expect(open.neighborhood.bustle).toBeCloseTo(0.5 + DAY_SHIFT);

    const held = createWorld(1);
    held.clock.day = 7;
    held.clock.minute = 12 * 60;
    held.neighborhood.bustle = 0.36;
    driftNeighborhood(held, 0);
    expect(held.neighborhood.bustle).toBeCloseTo(0.36);
    expect(held.neighborhood.drift).toEqual([]);
  });

  it("nudges the block when the clock crosses midnight", () => {
    const world = createWorld(1);
    world.clock.minute = 1439;
    world.neighborhood.bustle = 0.5;
    const ids = world.agents.map((agent) => agent.id);
    const homes = world.households.map((home) => home.homeChunkId);
    simulate(world, 1);
    expect(world.clock.day).toBe(2);
    expect(world.agents.map((agent) => agent.id)).toEqual(ids);
    expect(world.households.map((home) => home.homeChunkId)).toEqual(homes);
    expect(world.neighborhood.bustle).toBeCloseTo(0.5 - DAY_SHIFT, 2);
    expect(world.neighborhood.drift).toContain("A new day shifted the block");
  });

  it("notes who moved onto the block and who left", () => {
    const world = createWorld(1);
    const ren = world.agents.findIndex((agent) => agent.id === "ren");
    const gone = world.agents.splice(ren, 1)[0];
    driftNeighborhood(world, 0);
    expect(world.neighborhood.drift).toContain("Someone left the block");
    expect(world.neighborhood.residentIds).not.toContain("ren");
    const leftAt = { x: gone.x, z: gone.z };

    world.agents.push(gone);
    driftNeighborhood(world, 0);
    expect(world.neighborhood.drift).toContain("Someone moved onto the block");
    expect(world.neighborhood.residentIds).toContain("ren");
    expect(gone.x).toBe(leftAt.x);
    expect(gone.z).toBe(leftAt.z);
  });

  it("does not teleport anyone when a chunk comes back on screen", () => {
    const world = createWorld(2);
    const mira = world.agents.find((agent) => agent.role === "player")!;
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    const sofa = world.objects.find((object) => object.id === "ash-sofa")!;
    expect(sofa.occupantId).toBe(adele.id);
    expect(adele.action?.type).toBe("use");
    const placed = world.agents.map((agent) => ({ id: agent.id, x: agent.x, z: agent.z, yaw: agent.yaw }));

    mira.x = 110;
    mira.z = 6;
    applyStream(world, 8, 2);
    expect(world.activeChunks).not.toContain("ash-house");
    const offscreen = world.agents.map((agent) => ({ id: agent.id, x: agent.x, z: agent.z, yaw: agent.yaw, action: agent.action }));

    world.clock.minute = 3 * 60;
    world.ageYearsPerDay = 12;
    agePeople(world, 1440);
    driftNeighborhood(world, 12 * 60);
    for (const agent of world.agents) {
      const spot = offscreen.find((item) => item.id === agent.id)!;
      expect(agent.x).toBe(spot.x);
      expect(agent.z).toBe(spot.z);
      expect(agent.yaw).toBe(spot.yaw);
      expect(agent.action).toBe(spot.action);
    }
    expect(sofa.occupantId).toBe(adele.id);

    const home = placed.find((item) => item.id === mira.id)!;
    mira.x = home.x;
    mira.z = home.z;
    applyStream(world, 8, 2);
    expect(world.activeChunks).toContain("ash-house");
    for (const agent of world.agents) {
      if (agent.id === mira.id) continue;
      const spot = placed.find((item) => item.id === agent.id)!;
      expect(agent.x).toBe(spot.x);
      expect(agent.z).toBe(spot.z);
      expect(agent.yaw).toBe(spot.yaw);
    }
    expect(adele.action?.type).toBe("use");
    if (adele.action?.type === "use") expect(adele.action.objectId).toBe("ash-sofa");
    expect(sofa.occupantId).toBe(adele.id);
  });
});

describe("live tick", () => {
  it("carries age and the block record, and puts people back where the step left them", () => {
    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    world.ageYearsPerDay = 3;
    mira.ageYears = 10;
    mira.lifeStage = "child";
    world.neighborhood.bustle = 0.2;
    world.neighborhood.drift = ["The block grew quieter"];
    const tick = captureTick(world, 4, [], 1);
    mira.x += 5;
    mira.ageYears = 80;
    mira.lifeStage = "elder";
    world.ageYearsPerDay = 0;
    world.neighborhood.bustle = 0.9;
    world.neighborhood.drift = [];
    applyTick(world, tick);
    expect(mira.x).toBe(tick.agents.find((agent) => agent.id === mira.id)!.x);
    expect(mira.ageYears).toBe(10);
    expect(mira.lifeStage).toBe("child");
    expect(world.ageYearsPerDay).toBe(3);
    expect(world.neighborhood.bustle).toBeCloseTo(0.2);
    expect(world.neighborhood.drift).toEqual(["The block grew quieter"]);
  });
});
