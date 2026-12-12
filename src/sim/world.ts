import { seedDuties } from "./duties";
import { knownAge, lifeStageOf, DEFAULT_YEARS_PER_DAY } from "./aging";
import { freshNeighborhood } from "./block";
import { attachModules } from "./link";
import { ensureSociety } from "./social/model";
import { PROP_TEMPLATES, type PropTemplate } from "./layout";
import type { Fixture } from "./types";
import { DEFAULT_TIMESCALE } from "./time";
import { applyStream } from "./stream";
import { seedGoals } from "./goals";
import { startingMotives } from "./needs";
import { makeAppearance, type Appearance } from "./appearance";
import { CATALOGUE } from "./look/catalogue";
import { lookFromV1 } from "./look/migrate";
import { wornLook } from "./look/project";
import { streamFrom } from "./look/rand";
import type { Agent, Household, Relationship, SimObject, World } from "./types";
import { SCHEMA_VERSION } from "./types";

/**
 * A starting person's look, wearing and appearance from a v1 flat look: what they wear becomes
 * their Everyday outfit, and the other occasions are filled with defaults. The outfit choices use
 * their own stream (not world.rng), so the world's random stream is unchanged.
 */
function dressed(seed: number, id: string, flat: Appearance): Pick<Agent, "look" | "wearing" | "appearance"> {
  let h = (seed >>> 0) || 1;
  for (let i = 0; i < id.length; i++) h = Math.imul(h ^ id.charCodeAt(i), 16777619) >>> 0;
  const look = lookFromV1(flat, CATALOGUE, streamFrom(h).next);
  const wearing = { occasion: "everyday" as const, outfit: look.outfits.everyday[0].id };
  return { look, wearing, appearance: wornLook(look, wearing, CATALOGUE) };
}

const ASH: Household = {
  id: "ash",
  name: "Ash House",
  homeChunkId: "ash-house",
  memberIds: ["mira", "jonah"],
  tenure: "rent",
};

const BIRCH: Household = {
  id: "birch",
  name: "Birch House",
  homeChunkId: "birch-house",
  memberIds: ["adele", "ren"],
  tenure: "rent",
};

const MAPLE: Household = {
  id: "maple",
  name: "Maple House",
  homeChunkId: "maple-house",
  memberIds: ["nia"],
  tenure: "own",
};

function resident(
  partial: Omit<Agent, "householdId" | "homeChunkId" | "action" | "memory" | "socialCooldown" | "role" | "thinkAt" | "ageYears" | "lifeStage"> & { role?: Agent["role"] },
  home: Household = ASH,
): Agent {
  const ageYears = knownAge(partial.id);
  return {
    ...partial,
    role: partial.role ?? "resident",
    householdId: home.id,
    homeChunkId: home.homeChunkId,
    ageYears,
    lifeStage: lifeStageOf(ageYears),
    action: null,
    memory: [],
    socialCooldown: 0,
    thinkAt: 0,
  };
}

function fixtureFor(prop: PropTemplate): Fixture {
  if (prop.id.includes("bookcase")) return "bookcase";
  if (prop.id.includes("stereo")) return "stereo";
  // A chair (the dining chair, the desk chair) is sat on facing the table or desk it is drawn up to.
  if (prop.id.includes("seat") || prop.id.includes("chair")) return "seat";
  if (prop.id.includes("table")) return "table";
  if (prop.kind === "bed") return "bed";
  if (prop.kind === "fridge") return "larder";
  if (prop.kind === "desk") return "desk";
  if (prop.kind === "grill") return "grill";
  if (prop.kind === "bench") return "bench";
  if (prop.kind === "cupboard") return "cupboard";
  if (prop.kind === "washer") return "washer";
  if (prop.kind === "dryer") return "dryer";
  if (prop.kind === "toilet") return "toilet";
  if (prop.kind === "sink") return "sink";
  if (prop.kind === "shower") return "shower";
  if (prop.kind === "tub") return "tub";
  if (prop.kind === "phone") return "phone";
  if (prop.kind === "bookcase") return "bookcase";
  if (prop.kind === "sofa") return "lounge";
  if (prop.kind === "lamp") return "lamp";
  if (prop.kind === "television") return "television";
  return "counter";
}

/** The authored furniture of the lot, fresh: every piece free, lamps lit. */
export function templateObjects(): SimObject[] {
  return PROP_TEMPLATES.map((prop) => ({
    ...prop,
    fixture: fixtureFor(prop),
    block: prop.block ? { ...prop.block } : null,
    lit: prop.kind === "lamp" ? true : undefined,
    occupantId: null,
  }));
}

export function createWorld(seed = 1): World {
  const world: World = {
    schemaVersion: SCHEMA_VERSION,
    seed,
    rng: (seed >>> 0) || 1,
    clock: { day: 1, minute: 9 * 60 + 24, timeScale: DEFAULT_TIMESCALE, accumulator: 0 },
    ageYearsPerDay: DEFAULT_YEARS_PER_DAY,
    neighborhood: { bustle: 0, pull: 0, residentIds: [], openShopIds: [], drift: [] },
    agents: [
      resident({
        id: "mira",
        name: "Mira Ellison",
        role: "player",
        x: 12.9,
        z: 6.45,
        yaw: -1.752,
        needs: { hunger: 72, energy: 78, social: 64, purpose: 70 },
        traits: { sociability: 0.55, diligence: 0.62, nightOwl: false, playfulness: 0.58, neatness: 0.5 },
        money: 24,
        ...dressed(seed, "mira", makeAppearance({
          frame: "feminine", height: 0.48, weight: 0.42, muscle: 0.35, chest: 0.55, waist: 0.42, hips: 0.6,
          skin: "#e2ab85", eye: "#5d7a3c", hair: "long", hairColor: "#b5522a",
          eyeSize: 0.62, lips: 0.6, cheeks: 0.55, jaw: 0.42, browArch: 0.6, blush: 0.4, lipTint: 0.5, liner: 0.5, lipColor: "#b8615c",
          topStyle: "croptop", top: "#c8202c", topAccent: "#f4f1ec", bottomStyle: "jeans", bottom: "#4a5a7a", shoeStyle: "sneakers", shoes: "#f4f1ec",
          belt: "pink", necklace: "pendant", earrings: "studs", freckles: 0.7, smile: 0.6,
        })),
      }),
      resident({
        id: "jonah",
        name: "Jonah Ellison",
        x: 24.0,
        z: 1.05,
        yaw: -0.87,
        needs: { hunger: 38, energy: 74, social: 58, purpose: 66 },
        traits: { sociability: 0.86, diligence: 0.34, nightOwl: false, playfulness: 0.88, neatness: 0.24 },
        money: 18,
        ...dressed(seed, "jonah", makeAppearance({
          frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoulders: 0.68, chest: 0.6, waist: 0.42, hips: 0.4,
          skin: "#efc4a4", eye: "#4f7fae", hair: "sidepart", hairColor: "#d9a860",
          jaw: 0.62, chin: 0.6, browWeight: 0.6, noseSize: 0.55, lips: 0.45, blush: 0.05, lipTint: 0.05, liner: 0.05,
          topStyle: "tee", top: "#2f6f8f", topAccent: "#f4f1ec", print: "star", belt: "brown", bottomStyle: "trousers", bottom: "#4b4f44", shoeStyle: "sneakers", shoes: "#2a2a2e",
        })),
      }),
      resident({
        id: "adele",
        name: "Adele Voss",
        x: 7.1,
        z: 10.05,
        yaw: 0,
        needs: { hunger: 70, energy: 76, social: 62, purpose: 34 },
        traits: { sociability: 0.36, diligence: 0.92, nightOwl: false, playfulness: 0.2, neatness: 0.9 },
        money: 42,
        ...dressed(seed, "adele", makeAppearance({
          frame: "feminine", height: 0.3, weight: 0.3, muscle: 0.45, shoulders: 0.4, chest: 0.4, waist: 0.4, hips: 0.45,
          skin: "#94603c", eye: "#4a2c17", hair: "bob", hairColor: "#17120f",
          jaw: 0.36, cheeks: 0.42, eyeSize: 0.55, eyeTilt: 0.62, noseWidth: 0.55, lips: 0.66, blush: 0.2, lipTint: 0.6, liner: 0.6, lipColor: "#8a3d52",
          topStyle: "collar", top: "#f4f1ec", topAccent: "#2c3e6b", bottomStyle: "skirt", bottom: "#2c3e6b", shoeStyle: "flats", shoes: "#1f1d22",
          necklace: "pearls", earrings: "hoops",
        })),
      }, BIRCH),
      resident({
        id: "ren",
        name: "Ren Park",
        x: 21.15,
        z: 4.55,
        yaw: 0.9,
        needs: { hunger: 64, energy: 68, social: 36, purpose: 60 },
        traits: { sociability: 0.48, diligence: 0.4, nightOwl: true, playfulness: 0.74, neatness: 0.36 },
        money: 15,
        ...dressed(seed, "ren", makeAppearance({
          frame: "masculine", height: 0.5, weight: 0.5, muscle: 0.4, shoulders: 0.5, chest: 0.45, waist: 0.52, hips: 0.5,
          skin: "#e8c4a4", eye: "#3f7f6a", hair: "crop", hairColor: "#3a2619",
          jaw: 0.5, cheeks: 0.58, eyeSize: 0.5, eyeTilt: 0.58, noseSize: 0.42, lips: 0.5, blush: 0.05, lipTint: 0.05, liner: 0.05,
          topStyle: "hoodie", top: "#f0c94a", topAccent: "#f4f1ec", bottomStyle: "shorts", bottom: "#4a5a7a", shoeStyle: "boots", shoes: "#5a3a22",
        })),
      }, BIRCH),
      resident({
        id: "nia",
        name: "Nia Calder",
        x: 10,
        z: -16,
        yaw: Math.PI,
        needs: { hunger: 70, energy: 74, social: 52, purpose: 64 },
        traits: { sociability: 0.42, diligence: 0.58, nightOwl: false, playfulness: 0.4, neatness: 0.66 },
        money: 22,
        ...dressed(seed, "nia", makeAppearance({
          frame: "feminine", height: 0.58, weight: 0.48, muscle: 0.4, shoulders: 0.46, chest: 0.5, waist: 0.46, hips: 0.55,
          skin: "#c48862", eye: "#6a3a28", hair: "pony", hairColor: "#1c140f",
          jaw: 0.4, cheeks: 0.5, eyeSize: 0.58, lips: 0.55, blush: 0.25, lipTint: 0.35,
          topStyle: "sweater", top: "#6e8f72", topAccent: "#f4f1ec", bottomStyle: "trousers", bottom: "#3d342c", shoeStyle: "flats", shoes: "#2a2420",
        })),
      }, MAPLE),
    ],
    objects: templateObjects(),
    relationships: [
      { a: "adele", b: "mira", affinity: 18, talks: 1 },
      { a: "jonah", b: "mira", affinity: 46, talks: 4 },
      { a: "mira", b: "ren", affinity: 14, talks: 0 },
      { a: "adele", b: "jonah", affinity: 22, talks: 1 },
      { a: "jonah", b: "ren", affinity: 16, talks: 0 },
      { a: "adele", b: "ren", affinity: 11, talks: 0 },
    ] satisfies Relationship[],
    society: null!,
    households: [
      { ...ASH, memberIds: [...ASH.memberIds] },
      { ...BIRCH, memberIds: [...BIRCH.memberIds] },
      { ...MAPLE, memberIds: [...MAPLE.memberIds] },
    ],
    // Adele and Ren live at Birch and are over at Ash when the lane opens.
    visits: [
      { guestId: "adele", hostHouseholdId: "ash" },
      { guestId: "ren", hostHouseholdId: "ash" },
    ],
    activeChunks: [],
    control: { wishX: 0, wishZ: 0, interact: false },
    moneyMode: "simple",
    shiftRun: [],
    shiftBank: {},
    economy: null!,
    economyRemainder: 0,
    bondCity: null!,
    building: null!,
    buildRevision: 0,
    duties: seedDuties(),
    shopBank: 0,
  };
  const opened = world.clock.day * 1440 + world.clock.minute;
  // Their visit runs its course from the opening (VISIT_MINUTES), then they go home.
  for (const visit of world.visits) visit.since = opened;
  for (const agent of world.agents) {
    agent.motives = startingMotives(agent);
    agent.needSet = agent.role === "player" ? "simple" : "wellbeing";
    agent.goals = seedGoals(agent, opened);
  }
  world.neighborhood = freshNeighborhood(world);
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
  adele.action = { type: "use", objectId: "ash-sofa", verb: "sit", clip: "sit", remaining: 40, stage: "hold", label: "Sit" };
  const sofa = world.objects.find((object) => object.id === "ash-sofa");
  if (sofa) sofa.occupantId = adele.id;
  ren.action = { type: "talk", partnerId: "adele", remaining: 25 };
  ensureSociety(world);
  return world;
}
