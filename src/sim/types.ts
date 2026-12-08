import type { HouseholdModel } from "../building/model.ts";
import type { EconomyState } from "../economy/types.ts";
import type { CityRelationships } from "../../relationships/src/types.ts";
import type { Appearance } from "./appearance";
import type { LookV2, Occasion, Wearing } from "./look/types";

/** 2: agents carry `look` and `wearing` (Appearance v2); `appearance` is derived and not saved. */
export const SCHEMA_VERSION = 2 as const;

export type NeedId = "hunger" | "energy" | "social" | "purpose";

/** Hunger, energy, fun, and hygiene. The player starts here. */
export type NeedSet = "simple" | "wellbeing";

/** How far ahead a goal looks. A life goal is not reset by the clock. */
export type GoalHorizon = "now" | "today" | "week" | "month" | "year" | "life";

export type GoalAction = "eat" | "sleep" | "work" | "fun" | "wash" | "social" | "comfort";

export type Goal = {
  id: string;
  horizon: GoalHorizon;
  action: GoalAction;
  /** 0..1, inside the current period of this horizon. */
  progress: number;
  weight: number;
  /** Absolute sim-minute (day * 1440 + minute) when this period opened. */
  since: number;
};

export type EmotionName =
  | "content"
  | "cheerful"
  | "hungry"
  | "tired"
  | "lonely"
  | "bored"
  | "grubby"
  | "restless"
  | "uneasy";

export type { Appearance } from "./appearance";

export type Traits = {
  sociability: number;
  diligence: number;
  nightOwl: boolean;
  /** 0..1. How much a pastime outranks duty. Omitted on older saves. */
  playfulness?: number;
  /** 0..1. How much a wash outranks a pastime. Omitted on older saves. */
  neatness?: number;
};

export type Memory = {
  minute: number;
  day: number;
  text: string;
  /** People who were part of it, including the one who remembers. Older saves omit this. */
  participants?: string[];
  /** Object id or place id where it happened. */
  place?: string;
  /** 0..100. Fades as sim time passes. Older saves omit this. */
  weight?: number;
  /**
   * This person's slant, from -1 to 1.
   * Two people store their own record of one event, so the slant and the words can differ.
   */
  slant?: number;
};

export type UseVerb = "sleep" | "eat" | "work" | "sit";

/** Which authored clip plays. The verb still decides the need it feeds. */
export type ClipId = "sleep" | "nap" | "tidy" | "sit" | "recline" | "eat" | "work" | "snack" | "cook" | "dish" | "wash" | "dry" | "toilet" | "rinse" | "bathe" | "soak" | "watch" | "call" | "answer" | "read" | "listen";

/** What the piece is for, when several pieces share one simulation kind. */
export type Fixture = "bed" | "seat" | "bench" | "lounge" | "table" | "desk" | "larder" | "counter" | "cupboard" | "washer" | "dryer" | "lamp" | "grill" | "toilet" | "sink" | "shower" | "tub" | "television" | "phone" | "bookcase" | "stereo";

/** Authored clip. Enter lies down or sits, hold stays, exit gets up. */
export type UseStage = "enter" | "hold" | "exit";

export type QueuedUse = {
  objectId: string;
  verb: UseVerb;
  clip: ClipId;
  label: string;
  /** Sim-minutes to hold the pose before the authored get-up. */
  hold: number;
  untilRested?: boolean;
};

/** Home, or a Cinder Lane workplace, for a walk or a street ride. */
export type CommuteAim = { place: "work"; workplaceId: string } | { place: "home" };

export type Followup =
  | { type: "idle" }
  | { type: "use"; objectId: string; verb: UseVerb; clip?: ClipId; hold?: number; untilRested?: boolean; label?: string }
  | { type: "talk"; partnerId: string }
  /** Walk out to the carriageway, then take the ride. */
  | { type: "board"; aim: CommuteAim }
  /** The trip is over: start the shift, or stop at the front door. */
  | { type: "arrive"; aim: CommuteAim; by: "walk" | "ride" };

export type Action =
  | {
      type: "go";
      waypoints: { x: number; z: number; story?: number }[];
      next: Followup;
      stuck: number;
      /** Times this walk has found a new way round someone in the way. */
      replans?: number;
    }
  | {
      type: "use";
      objectId: string;
      verb: UseVerb;
      clip?: ClipId;
      remaining: number;
      stage?: UseStage;
      /** Real seconds into enter or exit. */
      stageTime?: number;
      untilRested?: boolean;
      label?: string;
      /** The piece as it stood when it was moved or taken away mid-use: the get-up plays there. */
      from?: SimObject;
    }
  | { type: "talk"; partnerId: string; remaining: number }
  | {
      /** Standing a workplace shift. `banked` is unpaid economy-seconds toward the next hour. */
      type: "shift";
      workplaceId: string;
      banked: number;
    }
  | {
      /** A cab on the carriageway. The person rides; they are not walking the grid. */
      type: "ride";
      waypoints: { x: number; z: number }[];
      aim: CommuteAim;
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
  /**
   * Fun and hygiene, and comfort once the wellbeing set is in use.
   * Saved. Absent in older saves, then seeded from the needs.
   */
  motives?: { fun: number; hygiene: number; comfort?: number };
  /**
   * Simple keeps hunger, energy, fun, and hygiene.
   * Wellbeing also scores company, purpose, and comfort.
   * Omitted on older saves: the player is simple, a resident is wellbeing.
   */
  needSet?: NeedSet;
  traits: Traits;
  money: number;
  /** Ground is 0. A stair the player climbs sets the next story. */
  story?: number;
  action: Action | null;
  /** Player-directed uses waiting behind the one already underway. */
  queue?: QueuedUse[];
  memory: Memory[];
  /** What this person is working toward, at each horizon. They pursue it with no click. */
  goals?: Goal[];
  /** Read from needs and from what they remember. Scoring uses it; it does not pick an action by itself. */
  emotion?: { name: EmotionName; strength: number };
  /** Kind of the last thing they finished. Doing it again scores lower for a while. */
  lastAct?: string;
  socialCooldown: number;
  /** Absolute sim-minute (day * 1440 + minute) when a wander may be reconsidered. */
  thinkAt: number;
  /** What the person looks like and owns to wear. Saved; the truth. */
  look: LookV2;
  /** What the person has on now. Saved. */
  wearing: Wearing;
  /** Last outfit id worn per occasion, so a random rotation avoids repeats. Saved. */
  lastWorn?: Partial<Record<Occasion, string>>;
  /** Absolute sim-minute until which context will not redress (a player's choice). Saved. */
  dressLock?: number;
  /**
   * Derived: wornLook(look, wearing). Not saved. Holds a full RenderLook object; written only by
   * src/sim/look/apply.ts (setLook, setWearing).
   */
  appearance: Appearance;
};

/** An agent as stored in a save: the derived appearance is left out. */
export type SavedAgent = Omit<Agent, "appearance">;

export type ObjectKind = "bed" | "fridge" | "desk" | "sofa" | "counter" | "bench" | "cupboard" | "washer" | "dryer" | "lamp" | "grill" | "toilet" | "sink" | "shower" | "tub" | "television" | "phone" | "bookcase";

export type SimObject = {
  id: string;
  kind: ObjectKind;
  chunkId: string;
  label: string;
  /** Seat, lounge, and table share kinds. This picks the menu. */
  fixture?: Fixture;
  x: number;
  z: number;
  yaw: number;
  useX: number;
  useZ: number;
  block: { sx: number; sz: number } | null;
  servings: number | null;
  /** House lamps. Absent means the piece has no switch. True is lit. */
  lit?: boolean;
  occupantId: string | null;
  story?: number;
  /** A placed piece with no room for a body on any side: it cannot be used where it stands. */
  unreachable?: boolean;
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
  world: Omit<World, "control" | "agents"> & { agents: SavedAgent[] };
};
