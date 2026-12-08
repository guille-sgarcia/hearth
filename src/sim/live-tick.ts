import { setWearing } from "./look/apply";
import type { Action, Agent, Clock, Household, QueuedUse, Relationship, SimObject, Skill, World } from "./types";
import type { Wearing } from "./look/types";
import type { EconomyState } from "../economy/types";
import type { CityRelationships } from "../../relationships/src/types";
import type { HouseholdModel } from "../building/model";

/** Sim fields the view and HUD read. Looks stay on the window thread. */
export type AgentTick = {
  id: string;
  x: number;
  z: number;
  yaw: number;
  story?: number;
  needs: Agent["needs"];
  motives?: Agent["motives"];
  action: Action | null;
  queue?: QueuedUse[];
  socialCooldown: number;
  thinkAt: number;
  money: number;
  wearing: Wearing;
  lastWorn?: Agent["lastWorn"];
  dressLock?: number;
  memory: Agent["memory"];
  skills?: Skill[];
};

/** One step of the simulation, sent from the worker to the window. */
export type SimTick = {
  generation: number;
  paceStamp: number;
  clock: Clock;
  rng: number;
  economyRemainder: number;
  activeChunks: string[];
  agents: AgentTick[];
  objects: SimObject[];
  relationships: Relationship[];
  households: Household[];
  economy: EconomyState;
  bondCity: CityRelationships;
  building: HouseholdModel;
  buildRevision: number;
  shopBank?: number;
  notices: string[];
};

export function captureTick(world: World, generation: number, notices: string[], paceStamp: number): SimTick {
  return {
    generation,
    paceStamp,
    clock: { ...world.clock },
    rng: world.rng,
    economyRemainder: world.economyRemainder,
    activeChunks: [...world.activeChunks],
    agents: world.agents.map((agent) => ({
      id: agent.id,
      x: agent.x,
      z: agent.z,
      yaw: agent.yaw,
      story: agent.story,
      needs: { ...agent.needs },
      motives: agent.motives ? { ...agent.motives } : undefined,
      action: agent.action,
      queue: agent.queue,
      socialCooldown: agent.socialCooldown,
      thinkAt: agent.thinkAt,
      money: agent.money,
      wearing: { ...agent.wearing },
      lastWorn: agent.lastWorn ? { ...agent.lastWorn } : undefined,
      dressLock: agent.dressLock,
      memory: agent.memory,
      ...(agent.skills ? { skills: agent.skills.map((skill) => ({ ...skill })) } : {}),
    })),
    objects: world.objects,
    relationships: world.relationships,
    households: world.households,
    economy: world.economy,
    bondCity: world.bondCity,
    building: world.building,
    buildRevision: world.buildRevision,
    shopBank: world.shopBank,
    notices,
  };
}

/** Copy a worker step onto the world the view already draws. Appearance stays unless the outfit changed. */
export function applyTick(world: World, tick: SimTick): void {
  world.clock.day = tick.clock.day;
  world.clock.minute = tick.clock.minute;
  world.clock.timeScale = tick.clock.timeScale;
  world.clock.accumulator = tick.clock.accumulator;
  world.rng = tick.rng;
  world.economyRemainder = tick.economyRemainder;
  world.activeChunks = tick.activeChunks;
  world.objects = tick.objects;
  world.relationships = tick.relationships;
  world.households = tick.households;
  world.economy = tick.economy;
  world.bondCity = tick.bondCity;
  world.building = tick.building;
  world.buildRevision = tick.buildRevision;
  world.shopBank = tick.shopBank;
  const byId = new Map(tick.agents.map((agent) => [agent.id, agent]));
  for (const agent of world.agents) {
    const next = byId.get(agent.id);
    if (!next) continue;
    agent.x = next.x;
    agent.z = next.z;
    agent.yaw = next.yaw;
    agent.story = next.story;
    agent.needs = next.needs;
    agent.motives = next.motives;
    agent.action = next.action;
    agent.queue = next.queue;
    agent.socialCooldown = next.socialCooldown;
    agent.thinkAt = next.thinkAt;
    agent.money = next.money;
    agent.memory = next.memory;
    if (next.skills) agent.skills = next.skills.map((skill) => ({ ...skill }));
    else delete agent.skills;
    agent.dressLock = next.dressLock;
    agent.lastWorn = next.lastWorn;
    if (agent.wearing.occasion !== next.wearing.occasion || agent.wearing.outfit !== next.wearing.outfit) {
      setWearing(agent, next.wearing);
    }
  }
}
