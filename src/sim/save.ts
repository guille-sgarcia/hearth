import { normalizeAppearance } from "./appearance";
import { knownAge, refreshDistrict } from "./life";
import { startingMotives } from "./needs";
import { attachModules, ensureBondPeople } from "./link";
import { setLook } from "./look/apply";
import { CATALOGUE } from "./look/catalogue";
import { lookFromV1 } from "./look/migrate";
import { streamFrom } from "./look/rand";
import { validateLook, validateWearing } from "./look/validate";
import { OCCASIONS, type Occasion } from "./look/types";
import { SCHEMA_VERSION, type Agent, type ClipId, type District, type SaveEnvelope, type SavedAgent, type SimObject, type World } from "./types";
import { templateObjects } from "./world";

function strip(world: World): SaveEnvelope["world"] {
  return {
    schemaVersion: world.schemaVersion,
    seed: world.seed,
    rng: world.rng,
    clock: { ...world.clock },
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
        action: agent.action ? structuredClone(agent.action) : null,
      };
    }),
    objects: world.objects.map((object) => ({ ...object, block: object.block ? { ...object.block } : null })),
    relationships: world.relationships.map((rel) => ({ ...rel })),
    households: world.households.map((home) => ({ ...home, memberIds: [...home.memberIds] })),
    activeChunks: [...world.activeChunks],
    economy: structuredClone(world.economy),
    economyRemainder: world.economyRemainder,
    bondCity: structuredClone(world.bondCity),
    building: structuredClone(world.building),
    buildRevision: world.buildRevision,
    district: districtOf(world.district),
  };
}

function districtOf(district: District): District {
  return {
    line: district?.line ?? "",
    drift: Array.isArray(district?.drift) ? [...district.drift] : [],
    residents: district?.residents ?? 0,
    built: district?.built ?? 0,
    stages: district?.stages ?? "",
    stamp: district?.stamp ?? "",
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
      agent.motives = { fun: read(raw.fun, seeded.fun), hygiene: read(raw.hygiene, seeded.hygiene) };
    } else delete agent.motives;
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
    setLook(agent, look, CATALOGUE);
  }
  world.objects = refreshFurniture(world.objects as SimObject[]) as typeof world.objects;
  const loaded = {
    ...world,
    schemaVersion: SCHEMA_VERSION,
    control: { wishX: 0, wishZ: 0, interact: false },
    economyRemainder: world.economyRemainder ?? 0,
    buildRevision: world.buildRevision ?? 0,
  } as unknown as World;
  delete loaded.watch;
  if (!loaded.district) loaded.district = { line: "", drift: [], residents: 0, built: 0, stages: "", stamp: "" };
  if (!loaded.economy || !loaded.bondCity || !loaded.building) attachModules(loaded);
  else ensureBondPeople(loaded);
  refreshDistrict(loaded);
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

function cleanLastWorn(raw: unknown): Agent["lastWorn"] {
  if (!raw || typeof raw !== "object") return undefined;
  const out: Partial<Record<Occasion, string>> = {};
  for (const occasion of OCCASIONS) {
    const id = (raw as Record<string, unknown>)[occasion];
    if (typeof id === "string") out[occasion] = id;
  }
  return Object.keys(out).length ? out : undefined;
}

function clamp(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, value));
}
