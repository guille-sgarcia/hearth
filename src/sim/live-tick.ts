import type { DutyState } from "./duties";
import { ensureDuties } from "./duties";
import { setWearing } from "./look/apply";
import type { Society } from "./social/types";
import type { Action, Agent, BodyChannels, Clock, CommuteTrip, Household, LifeStage, NeighborhoodRecord, QueuedUse, Relationship, SimObject, Skill, Visit, World } from "./types";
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
  commute?: CommuteTrip;
  channels?: BodyChannels;
  queue?: QueuedUse[];
  socialCooldown: number;
  thinkAt: number;
  money: number;
  ageYears: number;
  lifeStage: LifeStage;
  wearing: Wearing;
  lastWorn?: Agent["lastWorn"];
  dressLock?: number;
  memory: Agent["memory"];
  skills?: Skill[];
  /** Food in the hands, or a dish left dirty. Absent when the hands are empty. */
  carried?: Agent["carried"];
  /** What the hands hold now (a book, the phone). Absent when empty. */
  hands?: Agent["hands"];
  /** Unfinished goals, the last kind of thing done, this morning's first stop, and the mood read. */
  goals?: Agent["goals"];
  lastAct?: string;
  dawn?: Agent["dawn"];
  emotion?: Agent["emotion"];
};

/** One step of the simulation, sent from the worker to the window. */
export type SimTick = {
  generation: number;
  paceStamp: number;
  clock: Clock;
  ageYearsPerDay: number;
  neighborhood: NeighborhoodRecord;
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
  duties: DutyState;
  shopBank?: number;
  society: Society;
  /** Guests in other households, and shifts left running with their unpaid time. */
  visits: Visit[];
  shiftRun: string[];
  shiftBank: Record<string, number>;
  notices: string[];
};

export function captureTick(world: World, generation: number, notices: string[], paceStamp: number): SimTick {
  return {
    generation,
    paceStamp,
    clock: { ...world.clock },
    ageYearsPerDay: world.ageYearsPerDay,
    neighborhood: {
      bustle: world.neighborhood.bustle,
      pull: world.neighborhood.pull,
      residentIds: [...world.neighborhood.residentIds],
      openShopIds: [...world.neighborhood.openShopIds],
      drift: [...world.neighborhood.drift],
    },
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
      commute: agent.commute ? { ...agent.commute } : undefined,
      channels: agent.channels,
      queue: agent.queue,
      socialCooldown: agent.socialCooldown,
      thinkAt: agent.thinkAt,
      money: agent.money,
      ageYears: agent.ageYears,
      lifeStage: agent.lifeStage,
      wearing: { ...agent.wearing },
      lastWorn: agent.lastWorn ? { ...agent.lastWorn } : undefined,
      dressLock: agent.dressLock,
      memory: agent.memory,
      ...(agent.skills ? { skills: agent.skills.map((skill) => ({ ...skill })) } : {}),
      ...(agent.carried ? { carried: { ...agent.carried } } : {}),
      ...(agent.hands ? { hands: { ...agent.hands } } : {}),
      ...(agent.goals ? { goals: agent.goals.map((goal) => ({ ...goal })) } : {}),
      ...(agent.lastAct !== undefined ? { lastAct: agent.lastAct } : {}),
      ...(agent.dawn ? { dawn: { ...agent.dawn } } : {}),
      ...(agent.emotion ? { emotion: { ...agent.emotion } } : {}),
    })),
    objects: world.objects,
    relationships: world.relationships,
    households: world.households,
    economy: world.economy,
    bondCity: world.bondCity,
    building: world.building,
    buildRevision: world.buildRevision,
    duties: world.duties,
    shopBank: world.shopBank,
    society: world.society,
    visits: world.visits.map((visit) => ({ ...visit })),
    shiftRun: [...world.shiftRun],
    shiftBank: { ...world.shiftBank },
    notices,
  };
}

/** Copy a worker step onto the world the view already draws. Appearance stays unless the outfit changed. */
export function applyTick(world: World, tick: SimTick): void {
  world.clock.day = tick.clock.day;
  world.clock.minute = tick.clock.minute;
  world.clock.timeScale = tick.clock.timeScale;
  world.clock.accumulator = tick.clock.accumulator;
  world.ageYearsPerDay = tick.ageYearsPerDay;
  world.neighborhood = {
    bustle: tick.neighborhood.bustle,
    pull: tick.neighborhood.pull,
    residentIds: [...tick.neighborhood.residentIds],
    openShopIds: [...tick.neighborhood.openShopIds],
    drift: [...tick.neighborhood.drift],
  };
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
  world.duties = ensureDuties(tick.duties);
  world.shopBank = tick.shopBank;
  if (tick.society) world.society = tick.society;
  // (A tick from before these were sent leaves them as they are.)
  if (Array.isArray(tick.visits)) world.visits = tick.visits.map((visit) => ({ ...visit }));
  if (Array.isArray(tick.shiftRun)) world.shiftRun = [...tick.shiftRun];
  if (tick.shiftBank) world.shiftBank = { ...tick.shiftBank };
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
    agent.commute = next.commute ? { ...next.commute } : undefined;
    agent.channels = next.channels;
    agent.queue = next.queue;
    agent.socialCooldown = next.socialCooldown;
    agent.thinkAt = next.thinkAt;
    agent.money = next.money;
    agent.ageYears = next.ageYears;
    agent.lifeStage = next.lifeStage;
    agent.memory = next.memory;
    if (next.carried) agent.carried = { ...next.carried };
    else delete agent.carried;
    if (next.hands) agent.hands = { ...next.hands };
    else delete agent.hands;
    if (next.goals) agent.goals = next.goals.map((goal) => ({ ...goal }));
    else delete agent.goals;
    if (next.lastAct !== undefined) agent.lastAct = next.lastAct;
    else delete agent.lastAct;
    if (next.dawn) agent.dawn = { ...next.dawn };
    else delete agent.dawn;
    if (next.emotion) agent.emotion = { ...next.emotion };
    else delete agent.emotion;
    if (next.skills) agent.skills = next.skills.map((skill) => ({ ...skill }));
    else delete agent.skills;
    agent.dressLock = next.dressLock;
    agent.lastWorn = next.lastWorn;
    if (agent.wearing.occasion !== next.wearing.occasion || agent.wearing.outfit !== next.wearing.outfit) {
      setWearing(agent, next.wearing);
    }
  }
}
