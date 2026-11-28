import { attachModules } from "./link";
import { PROP_TEMPLATES } from "./layout";
import { DEFAULT_TIMESCALE } from "./time";
import { applyStream } from "./stream";
import type { Agent, Appearance, Fullness, Household, Mass, Muscle, Relationship, Sex, Width, World } from "./types";
import { SCHEMA_VERSION } from "./types";

const HOUSEHOLD: Household = {
  id: "ash",
  name: "Ash House",
  homeChunkId: "ash-house",
  memberIds: ["mira", "jonah", "adele", "ren"],
};

function look(
  skin: string,
  hair: Appearance["hair"],
  hairColor: string,
  top: string,
  bottom: string,
  shoes: string,
  eye: string,
  face: Appearance["face"],
  clothes: Appearance["clothes"],
  build: Appearance["build"],
  height: Appearance["height"],
  eyes: Appearance["eyes"],
  nose: Appearance["nose"],
  mouth: Appearance["mouth"],
  sex: Sex = "female",
  fat: Mass = "average",
  muscle: Muscle = "fit",
  shoulders: Width = "average",
  chest: Fullness = "average",
  waist: Width = "average",
  hips: Width = "average",
): Appearance {
  return { skin, hair, hairColor, top, bottom, shoes, eye, face, clothes, build, height, sex, fat, muscle, shoulders, chest, waist, hips, eyes, nose, mouth };
}

function resident(partial: Omit<Agent, "householdId" | "homeChunkId" | "action" | "memory" | "socialCooldown" | "role" | "thinkAt"> & { role?: Agent["role"] }): Agent {
  return {
    ...partial,
    role: partial.role ?? "resident",
    householdId: HOUSEHOLD.id,
    homeChunkId: HOUSEHOLD.homeChunkId,
    action: null,
    memory: [],
    socialCooldown: 0,
    thinkAt: 0,
  };
}

export function createWorld(seed = 1): World {
  const world: World = {
    schemaVersion: SCHEMA_VERSION,
    seed,
    rng: (seed >>> 0) || 1,
    clock: { day: 1, minute: 9 * 60 + 24, timeScale: DEFAULT_TIMESCALE, accumulator: 0 },
    agents: [
      resident({
        id: "mira",
        name: "Mira Ellison",
        role: "player",
        x: 12.9,
        z: 6.45,
        yaw: 1.752,
        needs: { hunger: 72, energy: 78, social: 64, purpose: 70 },
        traits: { sociability: 0.55, diligence: 0.62, nightOwl: false },
        money: 24,
        appearance: look("#e0a882", "waves", "#3a2a24", "#c4533a", "#2c3a4e", "#2a2420", "#3d6b4f", "soft", "wrap", "steady", "average", "round", "straight", "soft", "female", "heavy", "soft", "average", "full", "narrow", "wide"),
      }),
      resident({
        id: "jonah",
        name: "Jonah Ellison",
        x: 24.0,
        z: 1.05,
        yaw: -0.87,
        needs: { hunger: 38, energy: 74, social: 58, purpose: 66 },
        traits: { sociability: 0.86, diligence: 0.34, nightOwl: false },
        money: 18,
        appearance: look("#f0c7a8", "crop", "#d8a15a", "#2f6f6a", "#3e4a3a", "#2c2824", "#4a6a8a", "round", "tee", "broad", "tall", "wide", "button", "full", "male", "lean", "muscular", "wide", "full", "narrow", "narrow"),
      }),
      resident({
        id: "adele",
        name: "Adele Voss",
        x: 13.55,
        z: 6.2,
        yaw: 1.342,
        needs: { hunger: 70, energy: 76, social: 62, purpose: 34 },
        traits: { sociability: 0.36, diligence: 0.92, nightOwl: false },
        money: 42,
        appearance: look("#8c5a3c", "bob", "#1c1a1a", "#2c3e6b", "#4a3a32", "#241c18", "#6a4328", "angular", "collar", "slight", "short", "narrow", "strong", "small", "female", "lean", "fit", "narrow", "average", "narrow", "average"),
      }),
      resident({
        id: "ren",
        name: "Ren Park",
        x: 21.15,
        z: 4.55,
        yaw: 0.9,
        needs: { hunger: 64, energy: 68, social: 36, purpose: 60 },
        traits: { sociability: 0.58, diligence: 0.48, nightOwl: true },
        money: 15,
        appearance: look("#e8c4a4", "tie", "#4a2e28", "#c4962c", "#3a3e48", "#2a2424", "#3e5a48", "round", "tunic", "steady", "average", "round", "button", "soft", "male"),
      }),
    ],
    objects: PROP_TEMPLATES.map((prop) => ({ ...prop, block: prop.block ? { ...prop.block } : null, occupantId: null })),
    relationships: [
      { a: "adele", b: "mira", affinity: 18, talks: 1 },
      { a: "jonah", b: "mira", affinity: 46, talks: 4 },
      { a: "mira", b: "ren", affinity: 14, talks: 0 },
      { a: "adele", b: "jonah", affinity: 22, talks: 1 },
      { a: "jonah", b: "ren", affinity: 16, talks: 0 },
      { a: "adele", b: "ren", affinity: 11, talks: 0 },
    ] satisfies Relationship[],
    households: [{ ...HOUSEHOLD, memberIds: [...HOUSEHOLD.memberIds] }],
    activeChunks: [],
    control: { wishX: 0, wishZ: 0, interact: false },
    economy: null!,
    economyRemainder: 0,
    bondCity: null!,
    building: null!,
    buildRevision: 0,
  };
  applyStream(world);
  attachModules(world);
  const jonah = world.agents.find((agent) => agent.id === "jonah")!;
  const adele = world.agents.find((agent) => agent.id === "adele")!;
  const ren = world.agents.find((agent) => agent.id === "ren")!;
  jonah.action = {
    type: "go",
    waypoints: [{ x: 21.2, z: 3.3 }],
    next: { type: "idle" },
    stuck: 0,
  };
  jonah.thinkAt = 1 * 1440 + 9 * 60 + 80;
  adele.action = { type: "use", objectId: "ash-bed", verb: "sit", remaining: 40 };
  const bed = world.objects.find((object) => object.id === "ash-bed");
  if (bed) bed.occupantId = adele.id;
  ren.action = { type: "talk", partnerId: "adele", remaining: 25 };
  return world;
}
