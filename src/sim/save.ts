import { cleanAgentLife, cleanAgeSpeed, knownAge } from "./aging";
import { cleanNeighborhood } from "./block";
import { normalizeAppearance } from "./appearance";
import { seedGoals } from "./goals";
import { clampSlant, clampWeight } from "./memory";
import { startingMotives } from "./needs";
import { ensureDuties } from "./duties";
import { ensureTenure } from "./housing";
import { attachModules, ensureBondPeople } from "./link";
import { ensureSociety } from "./social/model";
import { setLook } from "./look/apply";
import { CATALOGUE } from "./look/catalogue";
import { lookFromV1 } from "./look/migrate";
import { streamFrom } from "./look/rand";
import { validateLook, validateWearing } from "./look/validate";
import { OCCASIONS, type Occasion } from "./look/types";
import {
  SCHEMA_VERSION,
  type Agent,
  type ClipId,
  type EmotionName,
  type Goal,
  type Skill,
  type GoalAction,
  type GoalHorizon,
  type Memory,
  type SaveEnvelope,
  type SavedAgent,
  type SimObject,
  type World,
} from "./types";
import { templateObjects } from "./world";

function strip(world: World): SaveEnvelope["world"] {
  ensureSociety(world);
  return {
    schemaVersion: world.schemaVersion,
    seed: world.seed,
    rng: world.rng,
    clock: { ...world.clock },
    ageYearsPerDay: world.ageYearsPerDay,
    neighborhood: {
      bustle: world.neighborhood.bustle,
      pull: world.neighborhood.pull,
      residentIds: [...world.neighborhood.residentIds],
      openShopIds: [...world.neighborhood.openShopIds],
      drift: [...world.neighborhood.drift],
    },
    agents: world.agents.map((agent): SavedAgent => {
      // The appearance is derived from look + wearing and is never saved.
      const { appearance: _derived, ...rest } = agent;
      return {
        ...rest,
        needs: { ...agent.needs },
        ...(agent.motives ? { motives: { ...agent.motives } } : {}),
        traits: { ...agent.traits },
        look: structuredClone(agent.look),
        wearing: { ...agent.wearing },
        ...(agent.lastWorn ? { lastWorn: { ...agent.lastWorn } } : {}),
        memory: agent.memory.map((item) => ({ ...item })),
        ...(agent.skills ? { skills: agent.skills.map((skill) => ({ ...skill })) } : {}),
        action: agent.action ? structuredClone(agent.action) : null,
        ...(agent.channels ? { channels: structuredClone(agent.channels) } : {}),
      };
    }),
    objects: world.objects.map((object) => ({ ...object, block: object.block ? { ...object.block } : null })),
    relationships: world.relationships.map((rel) => ({ ...rel })),
    society: structuredClone(world.society),
    households: world.households.map((home) => ({ ...home, memberIds: [...home.memberIds] })),
    visits: world.visits.map((visit) => ({ ...visit })),
    activeChunks: [...world.activeChunks],
    moneyMode: world.moneyMode === "tracked" ? "tracked" : "simple",
    shiftRun: [...world.shiftRun],
    shiftBank: { ...world.shiftBank },
    economy: structuredClone(world.economy),
    economyRemainder: world.economyRemainder,
    bondCity: structuredClone(world.bondCity),
    building: structuredClone(world.building),
    buildRevision: world.buildRevision,
    duties: structuredClone(world.duties),
    ...(typeof world.shopBank === "number" ? { shopBank: world.shopBank } : {}),
  };
}

export function serializeWorld(world: World, savedAt = new Date().toISOString()): string {
  const envelope: SaveEnvelope = {
    schemaVersion: SCHEMA_VERSION,
    savedAt,
    world: strip(world),
  };
  return JSON.stringify(envelope);
}

type RawWorld = { seed?: unknown; agents: Record<string, unknown>[] } & Record<string, unknown>;

/** A seed per agent for the migration's outfit choices: deterministic per save and person. */
function agentSeed(world: RawWorld, id: unknown): number {
  let h = (typeof world.seed === "number" ? world.seed : 1) >>> 0 || 1;
  const text = String(id);
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 16777619) >>> 0;
  return h || 1;
}

/** Schema 1 → 2: each flat appearance becomes a look whose Everyday outfit is what they wore. */
function upgradeV1toV2(world: RawWorld): void {
  for (const agent of world.agents) {
    const look = lookFromV1(normalizeAppearance(agent.appearance), CATALOGUE, streamFrom(agentSeed(world, agent.id)).next);
    agent.look = look;
    agent.wearing = { occasion: "everyday", outfit: look.outfits.everyday[0].id };
    delete agent.appearance;
  }
  world.schemaVersion = 2;
}

/** Upgrade steps by the version they upgrade from. */
const UPGRADES: Record<number, (world: RawWorld) => void> = { 1: upgradeV1toV2 };

export function deserializeWorld(raw: string): World {
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    throw new Error("Save is not valid JSON");
  }
  if (!parsed || typeof parsed !== "object") throw new Error("Save is empty");
  const envelope = parsed as { schemaVersion?: unknown; world?: unknown };
  let version = envelope.schemaVersion;
  if (typeof version !== "number" || !(version === SCHEMA_VERSION || version in UPGRADES)) {
    throw new Error(`Unsupported save schema ${String(envelope.schemaVersion)}`);
  }
  const world = envelope.world as RawWorld | undefined;
  if (!world || !Array.isArray(world.agents) || !Array.isArray(world.objects) || !Array.isArray(world.relationships)) {
    throw new Error("Save is missing simulation state");
  }
  for (const agent of world.agents) {
    if (!agent || typeof agent !== "object" || !agent.needs) throw new Error("Save agent is missing needs");
  }
  while (version !== SCHEMA_VERSION) {
    UPGRADES[version as number](world);
    version = (version as number) + 1;
  }
  for (const agent of world.agents as unknown as Agent[]) {
    agent.needs.hunger = clamp(agent.needs.hunger);
    agent.needs.energy = clamp(agent.needs.energy);
    agent.needs.social = clamp(agent.needs.social);
    agent.needs.purpose = clamp(agent.needs.purpose);
    // Fun and hygiene: kept since schema 2's motives; a save without them seeds them on use.
    const motives = agent.motives as unknown;
    if (motives && typeof motives === "object") {
      const raw = motives as Record<string, unknown>;
      const seeded = startingMotives(agent);
      const read = (value: unknown, fallback: number) => (typeof value === "number" && Number.isFinite(value) ? clamp(value) : fallback);
      const comfort = typeof raw.comfort === "number" && Number.isFinite(raw.comfort) ? clamp(raw.comfort) : undefined;
      agent.motives = {
        fun: read(raw.fun, seeded.fun),
        hygiene: read(raw.hygiene, seeded.hygiene),
        ...(comfort !== undefined ? { comfort } : {}),
      };
    } else delete agent.motives;
    cleanTraits(agent);
    cleanMemory(agent);
    cleanGoals(agent, world);
    cleanMind(agent);
    cleanSkills(agent);
    const look = validateLook(agent.look, CATALOGUE).value;
    agent.wearing = validateWearing(agent.wearing, look);
    agent.lastWorn = cleanLastWorn(agent.lastWorn);
    if (agent.lastWorn === undefined) delete agent.lastWorn;
    if (typeof agent.dressLock !== "number" || !Number.isFinite(agent.dressLock)) delete agent.dressLock;
    if (typeof agent.ageYears !== "number" || !Number.isFinite(agent.ageYears)) agent.ageYears = knownAge(agent.id);
    else agent.ageYears = Math.max(0, Math.min(120, agent.ageYears));
    const hands = agent.hands as { objectId?: unknown; clip?: unknown } | undefined;
    if (!hands || typeof hands.objectId !== "string" || typeof hands.clip !== "string") delete agent.hands;
    else agent.hands = { objectId: hands.objectId, clip: hands.clip as ClipId };
    const carried = cleanCarried(agent.carried);
    if (carried) agent.carried = carried;
    else delete agent.carried;
    setLook(agent, look, CATALOGUE);
    cleanAgentLife(agent);
  }
  world.objects = refreshFurniture(world.objects as SimObject[]) as typeof world.objects;
  const loaded = {
    ...world,
    schemaVersion: SCHEMA_VERSION,
    control: { wishX: 0, wishZ: 0, interact: false },
    economyRemainder: world.economyRemainder ?? 0,
    buildRevision: world.buildRevision ?? 0,
    shopBank: cleanShopBank(world.shopBank),
  } as unknown as World;
  loaded.visits = Array.isArray(loaded.visits)
    ? loaded.visits.filter((visit) => visit && typeof visit.guestId === "string" && typeof visit.hostHouseholdId === "string")
    : [];
  if (loaded.moneyMode !== "simple" && loaded.moneyMode !== "tracked") loaded.moneyMode = "simple";
  loaded.shiftRun = Array.isArray(loaded.shiftRun) ? loaded.shiftRun.filter((id): id is string => typeof id === "string") : [];
  const bank: Record<string, number> = {};
  const rawBank = loaded.shiftBank;
  if (rawBank && typeof rawBank === "object") {
    for (const [key, value] of Object.entries(rawBank)) {
      if (typeof value === "number" && Number.isFinite(value) && value >= 0) bank[key] = value;
    }
  }
  loaded.shiftBank = bank;
  delete loaded.watch;
  ensureTenure(loaded);
  if (!loaded.economy || !loaded.bondCity || !loaded.building) attachModules(loaded);
  else ensureBondPeople(loaded);
  ensureSociety(loaded);
  loaded.duties = ensureDuties(loaded.duties);
  loaded.ageYearsPerDay = cleanAgeSpeed(world.ageYearsPerDay);
  loaded.neighborhood = cleanNeighborhood(loaded, world.neighborhood);
  return loaded;
}

/**
 * The authored furniture follows the current layout: a save keeps only what happened to each
 * piece (servings left, who is using it, a lamp's switch), and pieces added since the save was
 * made (an older save's house had no washer, lamp, tub, ...) are put in. Pieces raised in build
 * mode, which the layout does not know, are kept as saved.
 */
function refreshFurniture(saved: SimObject[]): SimObject[] {
  const fresh = templateObjects();
  const byId = new Map(saved.map((object) => [object.id, object]));
  const known = new Set(fresh.map((object) => object.id));
  const authored = fresh.map((piece): SimObject => {
    const was = byId.get(piece.id);
    if (!was) return piece;
    return {
      ...piece,
      servings: was.servings === null || typeof was.servings === "number" ? was.servings : piece.servings,
      occupantId: typeof was.occupantId === "string" ? was.occupantId : null,
      ...(piece.lit !== undefined ? { lit: typeof was.lit === "boolean" ? was.lit : piece.lit } : {}),
    };
  });
  return [...authored, ...saved.filter((object) => !known.has(object.id))];
}

/** Food in the hands, or a dirty dish. Anything else is dropped. */
function cleanCarried(raw: unknown): Agent["carried"] {
  if (!raw || typeof raw !== "object") return undefined;
  const kind = (raw as { kind?: unknown }).kind;
  if (kind === "food") {
    const from = (raw as { from?: unknown }).from;
    if (from !== "fridge" && from !== "counter") return undefined;
    return { kind: "food", from };
  }
  if (kind === "dish" && (raw as { dirty?: unknown }).dirty === true) return { kind: "dish", dirty: true };
  return undefined;
}

function cleanLastWorn(raw: unknown): Agent["lastWorn"] {
  if (!raw || typeof raw !== "object") return undefined;
  const out: Partial<Record<Occasion, string>> = {};
  for (const occasion of OCCASIONS) {
    const id = (raw as Record<string, unknown>)[occasion];
    if (typeof id === "string") out[occasion] = id;
  }
  return Object.keys(out).length ? out : undefined;
}

const EMOTIONS = new Set<EmotionName>([
  "content",
  "cheerful",
  "hungry",
  "tired",
  "lonely",
  "bored",
  "grubby",
  "restless",
  "uneasy",
]);

const HORIZONS = new Set<GoalHorizon>(["now", "today", "week", "month", "year", "life"]);
const GOAL_ACTIONS = new Set<GoalAction>(["eat", "sleep", "work", "fun", "wash", "social", "comfort"]);

function cleanTraits(agent: Agent): void {
  const traits = agent.traits;
  if (!traits || typeof traits !== "object") return;
  if (typeof traits.playfulness === "number" && Number.isFinite(traits.playfulness)) {
    traits.playfulness = Math.max(0, Math.min(1, traits.playfulness));
  } else delete traits.playfulness;
  if (typeof traits.neatness === "number" && Number.isFinite(traits.neatness)) {
    traits.neatness = Math.max(0, Math.min(1, traits.neatness));
  } else delete traits.neatness;
}

function cleanMemory(agent: Agent): void {
  if (!Array.isArray(agent.memory)) {
    agent.memory = [];
    return;
  }
  const next: Memory[] = [];
  for (const raw of agent.memory as unknown[]) {
    if (!raw || typeof raw !== "object") continue;
    const item = raw as Record<string, unknown>;
    const memory: Memory = {
      minute: typeof item.minute === "number" && Number.isFinite(item.minute) ? item.minute : 0,
      day: typeof item.day === "number" && Number.isFinite(item.day) ? item.day : 1,
      text: typeof item.text === "string" ? item.text : "",
    };
    if (Array.isArray(item.participants)) {
      const participants = item.participants.filter((id): id is string => typeof id === "string" && id.length > 0);
      if (participants.length > 0) memory.participants = participants;
    }
    if (typeof item.place === "string" && item.place.length > 0) memory.place = item.place;
    if (typeof item.weight === "number") memory.weight = clampWeight(item.weight);
    if (typeof item.slant === "number") memory.slant = clampSlant(item.slant);
    next.push(memory);
  }
  agent.memory = next;
}

function cleanGoals(agent: Agent, world: RawWorld): void {
  const clock = world.clock as { day?: unknown; minute?: unknown } | undefined;
  const day = typeof clock?.day === "number" && Number.isFinite(clock.day) ? clock.day : 1;
  const minute = typeof clock?.minute === "number" && Number.isFinite(clock.minute) ? clock.minute : 0;
  const now = day * 1440 + minute;
  if (!Array.isArray(agent.goals)) {
    agent.goals = seedGoals(agent, now);
    return;
  }
  const next: Goal[] = [];
  for (const raw of agent.goals as unknown[]) {
    if (!raw || typeof raw !== "object") continue;
    const item = raw as Record<string, unknown>;
    const horizon = item.horizon as GoalHorizon;
    const action = item.action as GoalAction;
    if (typeof item.id !== "string" || item.id.length === 0 || !HORIZONS.has(horizon) || !GOAL_ACTIONS.has(action)) continue;
    const progress = typeof item.progress === "number" && Number.isFinite(item.progress) ? Math.max(0, Math.min(1, item.progress)) : 0;
    const weight = typeof item.weight === "number" && Number.isFinite(item.weight) ? Math.max(0, item.weight) : 4;
    const since = typeof item.since === "number" && Number.isFinite(item.since) ? item.since : now;
    next.push({ id: item.id, horizon, action, progress, weight, since });
  }
  agent.goals = next.length > 0 ? next : seedGoals(agent, now);
}

function cleanShopBank(value: unknown): number {
  if (typeof value !== "number" || !Number.isFinite(value) || value < 0) return 0;
  return value;
}

function cleanSkills(agent: Agent): void {
  if (!Array.isArray(agent.skills)) {
    delete agent.skills;
    return;
  }
  const next: Skill[] = [];
  for (const raw of agent.skills as unknown[]) {
    if (!raw || typeof raw !== "object") continue;
    const item = raw as Record<string, unknown>;
    if (item.id !== "reading" || item.part !== "page") continue;
    if (typeof item.tick !== "number" || !Number.isFinite(item.tick)) continue;
    next.push({ id: "reading", part: "page", tick: clamp(item.tick) });
  }
  if (next.length === 0) delete agent.skills;
  else agent.skills = next;
}

function cleanMind(agent: Agent): void {
  if (agent.needSet !== "simple" && agent.needSet !== "wellbeing") delete agent.needSet;
  if (typeof agent.lastAct !== "string" || agent.lastAct.length === 0) delete agent.lastAct;
  const dawn = agent.dawn;
  if (!dawn || typeof dawn !== "object" || typeof dawn.day !== "number" || !Number.isFinite(dawn.day) || typeof dawn.kind !== "string" || dawn.kind.length === 0 || typeof dawn.objectId !== "string" || dawn.objectId.length === 0) {
    delete agent.dawn;
  } else {
    agent.dawn = { day: Math.floor(dawn.day), kind: dawn.kind, objectId: dawn.objectId };
  }
  const emotion = agent.emotion as { name?: unknown; strength?: unknown } | undefined;
  if (!emotion || typeof emotion.strength !== "number" || !Number.isFinite(emotion.strength) || !EMOTIONS.has(emotion.name as EmotionName)) {
    delete agent.emotion;
    return;
  }
  agent.emotion = { name: emotion.name as EmotionName, strength: Math.max(0, Math.min(1, emotion.strength)) };
}

function clamp(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, value));
}
