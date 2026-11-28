import { attachModules } from "./link";
import { SCHEMA_VERSION, type SaveEnvelope, type World } from "./types";

function strip(world: World): SaveEnvelope["world"] {
  return {
    schemaVersion: world.schemaVersion,
    seed: world.seed,
    rng: world.rng,
    clock: { ...world.clock },
    agents: world.agents.map((agent) => ({
      ...agent,
      needs: { ...agent.needs },
      traits: { ...agent.traits },
      appearance: { ...agent.appearance },
      memory: agent.memory.map((item) => ({ ...item })),
      action: agent.action ? structuredClone(agent.action) : null,
    })),
    objects: world.objects.map((object) => ({ ...object, block: object.block ? { ...object.block } : null })),
    relationships: world.relationships.map((rel) => ({ ...rel })),
    households: world.households.map((home) => ({ ...home, memberIds: [...home.memberIds] })),
    activeChunks: [...world.activeChunks],
    economy: structuredClone(world.economy),
    economyRemainder: world.economyRemainder,
    bondCity: structuredClone(world.bondCity),
    building: structuredClone(world.building),
    buildRevision: world.buildRevision,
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

export function deserializeWorld(raw: string): World {
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    throw new Error("Save is not valid JSON");
  }
  if (!parsed || typeof parsed !== "object") throw new Error("Save is empty");
  const envelope = parsed as Partial<SaveEnvelope>;
  if (envelope.schemaVersion !== SCHEMA_VERSION) {
    throw new Error(`Unsupported save schema ${String(envelope.schemaVersion)}`);
  }
  const world = envelope.world;
  if (!world || !Array.isArray(world.agents) || !Array.isArray(world.objects) || !Array.isArray(world.relationships)) {
    throw new Error("Save is missing simulation state");
  }
  for (const agent of world.agents) {
    if (!agent.needs) throw new Error("Save agent is missing needs");
    agent.needs.hunger = clamp(agent.needs.hunger);
    agent.needs.energy = clamp(agent.needs.energy);
    agent.needs.social = clamp(agent.needs.social);
    agent.needs.purpose = clamp(agent.needs.purpose);
    const look = agent.appearance;
    if (look) {
      look.face ??= "soft";
      look.clothes ??= "tee";
      look.build ??= "steady";
      look.height ??= "average";
      look.sex ??= "female";
      look.fat ??= "average";
      look.muscle ??= "fit";
      look.shoulders ??= "average";
      look.chest ??= "average";
      look.waist ??= "average";
      look.hips ??= "average";
      look.eyes ??= "round";
      look.nose ??= "straight";
      look.mouth ??= "soft";
    }
  }
  const loaded: World = {
    ...world,
    schemaVersion: SCHEMA_VERSION,
    control: { wishX: 0, wishZ: 0, interact: false },
    economyRemainder: world.economyRemainder ?? 0,
    buildRevision: world.buildRevision ?? 0,
  };
  if (!loaded.economy || !loaded.bondCity || !loaded.building) attachModules(loaded);
  return loaded;
}

function clamp(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, value));
}
