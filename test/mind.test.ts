import { describe, expect, it } from "vitest";
import { chooseIntent, pickIntent } from "../src/sim/decisions";
import { clockMinute, HORIZON_MINUTES, maintainGoals, seedGoals } from "../src/sim/goals";
import { fadeMemories, recordMemory } from "../src/sim/memory";
import { motiveLevels, setNeedSet, shownNeedIds } from "../src/sim/needs";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import type { Agent, Goal, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";

function resident(world: World, id: string): Agent {
  const agent = world.agents.find((person) => person.id === id);
  if (!agent) throw new Error(`missing ${id}`);
  return agent;
}

function holdStill(agent: Agent): void {
  agent.action = {
    type: "use",
    objectId: "ash-sofa",
    verb: "sit",
    clip: "sit",
    remaining: 800,
    stage: "hold",
  };
  agent.socialCooldown = 400;
}

describe("needs", () => {
  it("decays while idle and recovers through the action", () => {
    const world = createWorld(3);
    const jonah = resident(world, "jonah");
    jonah.needs.hunger = 80;
    jonah.motives = { fun: 80, hygiene: 80, comfort: 30 };
    // The bakery shift is open at the usual morning. A sit gives way to that trip,
    // so this check runs after the shift, when the sit is what he is doing.
    world.clock.minute = 20 * 60;
    holdStill(jonah);
    const hunger = jonah.needs.hunger;
    const comfort = motiveLevels(jonah).comfort;
    simulate(world, 12);
    expect(jonah.needs.hunger).toBeLessThan(hunger);
    expect(motiveLevels(jonah).comfort).toBeGreaterThan(comfort);
  });

  it("lets the player keep the simple set and a resident the wellbeing set", () => {
    const world = createWorld(1);
    const mira = resident(world, "mira");
    const adele = resident(world, "adele");
    expect(shownNeedIds(mira)).toEqual(["hunger", "energy", "fun", "hygiene"]);
    expect(shownNeedIds(adele)).toEqual(["hunger", "energy", "fun", "hygiene", "social", "purpose", "comfort"]);
    setNeedSet(adele, "simple");
    expect(shownNeedIds(adele)).toEqual(["hunger", "energy", "fun", "hygiene"]);
  });
});

describe("personality", () => {
  it("makes two people in the same room want different actions", () => {
    const world = createWorld(4);
    world.clock.minute = 15 * 60;
    const spot = { x: 12.7, z: 11.2 };
    const playful = resident(world, "jonah");
    const neat = resident(world, "adele");
    for (const agent of [playful, neat]) {
      agent.x = spot.x;
      agent.z = spot.z;
      agent.action = null;
      agent.goals = [];
      agent.lastAct = undefined;
      agent.socialCooldown = 400;
      agent.needSet = "wellbeing";
      agent.needs = { hunger: 92, energy: 92, social: 92, purpose: 92 };
      agent.motives = { fun: 40, hygiene: 40, comfort: 90 };
      agent.traits.sociability = 0.5;
      agent.traits.diligence = 0.5;
      agent.traits.nightOwl = false;
    }
    playful.traits.playfulness = 0.92;
    playful.traits.neatness = 0.12;
    neat.traits.playfulness = 0.12;
    neat.traits.neatness = 0.92;
    expect(chooseIntent(world, playful).type).toBe("fun");
    expect(chooseIntent(world, neat).type).toBe("wash");
    const playfulDays = seedGoals(playful, clockMinute(world)).map((goal) => goal.action).join(",");
    const neatDays = seedGoals(neat, clockMinute(world)).map((goal) => goal.action).join(",");
    expect(playfulDays).not.toBe(neatDays);
  });
});

describe("utility ties", () => {
  it("can choose either high score and keeps a clear winner", () => {
    const seen = new Set<string>();
    for (let seed = 1; seed <= 40; seed++) {
      const world = createWorld(seed);
      const picked = pickIntent(world, [
        { score: 20, intent: { type: "fun", objectId: "ash-television", offerId: "watch" } },
        { score: 18, intent: { type: "wash", objectId: "ash-shower", offerId: "rinse" } },
      ]);
      seen.add(picked.type);
    }
    expect(seen.has("fun")).toBe(true);
    expect(seen.has("wash")).toBe(true);

    for (let seed = 1; seed <= 12; seed++) {
      const world = createWorld(seed);
      const picked = pickIntent(world, [
        { score: 40, intent: { type: "eat", objectId: "ash-fridge" } },
        { score: 12, intent: { type: "wander" } },
      ]);
      expect(picked.type).toBe("eat");
    }
  });
});

describe("goals", () => {
  it("covers every horizon and is pursued with no click from the player", () => {
    const world = createWorld(5);
    const adele = resident(world, "adele");
    const horizons = seedGoals(adele, 0).map((goal) => goal.horizon);
    expect(horizons).toEqual(["now", "today", "week", "month", "year", "life"]);
    expect(HORIZON_MINUTES.life).toBe(Number.POSITIVE_INFINITY);

    // 6:30 is after the night and before the shift, so the week goal is what sends her to the desk.
    world.clock.minute = 6 * 60 + 30;
    adele.x = 13.15;
    adele.z = 7.15;
    adele.action = null;
    adele.thinkAt = 0;
    adele.socialCooldown = 400;
    adele.needSet = "wellbeing";
    adele.lastAct = undefined;
    adele.traits.diligence = 0.5;
    adele.traits.playfulness = 0.5;
    adele.traits.neatness = 0.5;
    adele.traits.sociability = 0.5;
    adele.traits.nightOwl = false;
    adele.needs = { hunger: 96, energy: 95, social: 95, purpose: 88 };
    adele.motives = { fun: 95, hygiene: 95, comfort: 95 };
    const week: Goal = { id: "adele:week", horizon: "week", action: "work", progress: 0, weight: 40, since: 0 };
    adele.goals = [week];
    expect(chooseIntent(world, adele)).toMatchObject({ type: "work", objectId: "ash-desk" });

    adele.goals = [];
    expect(chooseIntent(world, adele).type).not.toBe("work");

    adele.goals = [{ ...week }];
    adele.action = null;
    const mira = resident(world, "mira");
    const start = { x: mira.x, z: mira.z };
    simulate(world, 28);
    expect(mira.action).toBeNull();
    expect(mira.x).toBeCloseTo(start.x, 1);
    expect(adele.goals[0].progress).toBeGreaterThan(0);
  });

  it("resets a finished period and leaves a life goal in place", () => {
    const world = createWorld(2);
    const ren = resident(world, "ren");
    const today: Goal = { id: "ren:today", horizon: "today", action: "eat", progress: 0.8, weight: 9, since: 0 };
    const life: Goal = { id: "ren:life", horizon: "life", action: "fun", progress: 0.4, weight: 4, since: 0 };
    ren.goals = [today, life];
    world.clock.day = 4;
    world.clock.minute = 20;
    maintainGoals(world);
    expect(today.progress).toBe(0);
    expect(today.since).toBe(4 * 1440 + 20);
    expect(life.progress).toBe(0.4);
  });
});

describe("memory", () => {
  it("stores participants, place, time, and weight, and two people disagree", () => {
    const world = createWorld(6);
    const jonah = resident(world, "jonah");
    const ren = resident(world, "ren");
    for (const agent of world.agents) {
      agent.action = null;
      agent.memory = [];
    }
    jonah.x = 4;
    jonah.z = 3;
    ren.x = 4.4;
    ren.z = 3.1;
    jonah.action = { type: "talk", partnerId: "ren", remaining: 0.01 };
    ren.action = { type: "talk", partnerId: "jonah", remaining: 0.01 };
    simulate(world, 0.05);
    const jonahTalk = jonah.memory.find((item) => item.participants?.includes("ren"));
    const renTalk = ren.memory.find((item) => item.participants?.includes("jonah"));
    expect(jonahTalk).toBeTruthy();
    expect(renTalk).toBeTruthy();
    if (!jonahTalk || !renTalk) return;
    expect(jonahTalk.text).not.toBe(renTalk.text);
    expect(jonahTalk.slant).not.toBe(renTalk.slant);
    expect(jonahTalk.participants?.slice().sort()).toEqual(["jonah", "ren"]);
    expect(renTalk.participants?.slice().sort()).toEqual(["jonah", "ren"]);
    expect(jonahTalk.place?.length).toBeGreaterThan(0);
    expect(renTalk.place).toBe(jonahTalk.place);
    expect(jonahTalk.day).toBe(world.clock.day);
    expect(typeof jonahTalk.weight).toBe("number");
    expect(jonahTalk.weight).not.toBe(renTalk.weight);
  });

  it("fades until it is gone", () => {
    const world = createWorld(1);
    const mira = resident(world, "mira");
    mira.memory = [];
    recordMemory(world, mira, { text: "A small thing", weight: 40, slant: 0.2, place: "ash-house" });
    fadeMemories(mira, 100);
    expect(mira.memory[0].weight).toBeLessThan(40);
    fadeMemories(mira, 2000);
    expect(mira.memory).toEqual([]);
  });

  it("keeps an older note that had no weight yet", () => {
    const world = createWorld(1);
    const raw = JSON.parse(serializeWorld(world)) as { world: { agents: Record<string, unknown>[] } };
    raw.world.agents[0].memory = [{ minute: 12, day: 2, text: "Old note" }];
    delete raw.world.agents[0].goals;
    const loaded = deserializeWorld(JSON.stringify(raw));
    expect(loaded.agents[0].memory[0]).toMatchObject({ minute: 12, day: 2, text: "Old note" });
    expect(loaded.agents[0].memory[0].weight).toBeUndefined();
    expect(loaded.agents[0].goals?.map((goal) => goal.horizon)).toEqual(["now", "today", "week", "month", "year", "life"]);
  });
});

describe("the player stands aside", () => {
  it("lets residents act while the player does not", () => {
    const world = createWorld(7);
    const mira = resident(world, "mira");
    mira.action = null;
    const start = { x: mira.x, z: mira.z };
    simulate(world, 6);
    expect(mira.action).toBeNull();
    expect(mira.x).toBeCloseTo(start.x, 4);
    expect(mira.z).toBeCloseTo(start.z, 4);
    expect(world.agents.some((agent) => agent.role === "resident" && agent.action)).toBe(true);
  });

  it("drops company, purpose, and comfort from a simple resident's choice", () => {
    const world = createWorld(8);
    const jonah = resident(world, "jonah");
    for (const agent of world.agents) {
      if (agent.id === jonah.id) continue;
      agent.action = null;
      agent.x = 40;
      agent.z = 20;
    }
    jonah.action = null;
    jonah.goals = [];
    jonah.socialCooldown = 0;
    jonah.needs = { hunger: 95, energy: 95, social: 5, purpose: 5 };
    jonah.motives = { fun: 95, hygiene: 95, comfort: 95 };
    setNeedSet(jonah, "simple");
    const simple = chooseIntent(world, jonah).type;
    expect(simple === "seek" || simple === "social" || simple === "work").toBe(false);
    setNeedSet(jonah, "wellbeing");
    const full = chooseIntent(world, jonah).type;
    expect(full === "seek" || full === "social" || full === "work").toBe(true);
  });
});
