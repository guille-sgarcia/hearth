import type { HouseholdModel } from "../building/model.ts";
import type { EconomyState } from "../economy/types.ts";
import type { CityRelationships } from "../../relationships/src/types.ts";

export const SCHEMA_VERSION = 1 as const;

export type NeedId = "hunger" | "energy" | "social" | "purpose";

export type HairStyle = "crop" | "bob" | "waves" | "tie";
export type FaceShape = "round" | "soft" | "angular";
export type Clothes = "tee" | "collar" | "wrap" | "tunic";
export type Build = "slight" | "steady" | "broad";
export type Height = "short" | "average" | "tall";
export type Sex = "female" | "male";
export type Mass = "lean" | "average" | "heavy";
export type Muscle = "soft" | "fit" | "muscular";
export type Width = "narrow" | "average" | "wide";
export type Fullness = "flat" | "average" | "full";
export type EyeShape = "narrow" | "round" | "wide";
export type NoseShape = "button" | "straight" | "strong";
export type MouthShape = "small" | "soft" | "full";

/** Edited from the Look panel. The mesh names stay the Blender exports. */
export type Appearance = {
  skin: string;
  hair: HairStyle;
  hairColor: string;
  top: string;
  bottom: string;
  shoes: string;
  eye: string;
  face: FaceShape;
  clothes: Clothes;
  build: Build;
  height: Height;
  sex: Sex;
  fat: Mass;
  muscle: Muscle;
  shoulders: Width;
  chest: Fullness;
  waist: Width;
  hips: Width;
  eyes: EyeShape;
  nose: NoseShape;
  mouth: MouthShape;
};

export type Traits = {
  sociability: number;
  diligence: number;
  nightOwl: boolean;
};

export type Memory = {
  minute: number;
  day: number;
  text: string;
};

export type Followup =
  | { type: "idle" }
  | { type: "use"; objectId: string; verb: "sleep" | "eat" | "work" | "sit" }
  | { type: "talk"; partnerId: string };

export type Action =
  | {
      type: "go";
      waypoints: { x: number; z: number }[];
      next: Followup;
      stuck: number;
    }
  | {
      type: "use";
      objectId: string;
      verb: "sleep" | "eat" | "work" | "sit";
      remaining: number;
    }
  | { type: "talk"; partnerId: string; remaining: number }
  | {
      /** Standing a workplace shift. `banked` is unpaid economy-seconds toward the next hour. */
      type: "shift";
      workplaceId: string;
      banked: number;
    };

export type Agent = {
  id: string;
  name: string;
  role: "player" | "resident";
  householdId: string;
  homeChunkId: string;
  x: number;
  z: number;
  yaw: number;
  needs: Record<NeedId, number>;
  traits: Traits;
  money: number;
  action: Action | null;
  memory: Memory[];
  socialCooldown: number;
  /** Absolute sim-minute (day * 1440 + minute) when a wander may be reconsidered. */
  thinkAt: number;
  appearance: Appearance;
};

export type ObjectKind = "bed" | "fridge" | "desk" | "sofa" | "counter" | "bench" | "cupboard";

export type SimObject = {
  id: string;
  kind: ObjectKind;
  chunkId: string;
  label: string;
  x: number;
  z: number;
  yaw: number;
  useX: number;
  useZ: number;
  block: { sx: number; sz: number } | null;
  servings: number | null;
  occupantId: string | null;
};

export type Relationship = {
  a: string;
  b: string;
  affinity: number;
  talks: number;
};

export type Household = {
  id: string;
  name: string;
  homeChunkId: string;
  memberIds: string[];
};

export type Clock = {
  day: number;
  minute: number;
  timeScale: number;
  accumulator: number;
};

export type Control = {
  wishX: number;
  wishZ: number;
  interact: boolean;
};

export type World = {
  schemaVersion: typeof SCHEMA_VERSION;
  seed: number;
  rng: number;
  clock: Clock;
  agents: Agent[];
  objects: SimObject[];
  relationships: Relationship[];
  households: Household[];
  activeChunks: string[];
  control: Control;
  /** Household purse, jobs, and the city clock from `src/economy`. */
  economy: EconomyState;
  /** Sim seconds not yet handed to the economy clock. */
  economyRemainder: number;
  /** Bonds the player reads, from `relationships/`. */
  bondCity: CityRelationships;
  /** Building session on this street. Empty until the player calls a tool. */
  building: HouseholdModel;
  buildRevision: number;
};

export type SaveEnvelope = {
  schemaVersion: typeof SCHEMA_VERSION;
  savedAt: string;
  world: Omit<World, "control">;
};
