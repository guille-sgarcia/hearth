import type { HouseholdModel } from "../building/model.ts";
import type { EconomyState } from "../economy/types.ts";
import type { CityRelationships } from "../../relationships/src/types.ts";
import type { Society } from "./social/types";
import type { Appearance } from "./appearance";
import type { DutyState } from "./duties";
import type { LookV2, Occasion, Wearing } from "./look/types";

/** 2: agents carry `look` and `wearing` (Appearance v2); `appearance` is derived and not saved. */
export const SCHEMA_VERSION = 2 as const;

export type NeedId = "hunger" | "energy" | "social" | "purpose";

/** Hunger, energy, fun, and hygiene. The player starts here. */
export type NeedSet = "simple" | "wellbeing";

/** One practiced part of a skill. The tick rises with use and fades when that part is unused. */
export type Skill = {
  id: "reading";
  part: "page";
  tick: number;
};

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
  /** A walk to a point on the floor, with nothing to use at the end. */
  to?: { x: number; z: number; story: number };
};

/** Home, or a Cinder Lane workplace, for a walk or a street ride. */
export type CommuteAim = { place: "work"; workplaceId: string } | { place: "home" };

/** Whether today's trip to a workplace was finished. Left or missed means the shift does not pay. */
export type CommuteTrip = {
  day: number;
  workplaceId: string;
  status: "going" | "arrived" | "left" | "missed";
  by: "walk" | "ride";
};

export type Followup =
  | { type: "idle"; label?: string }
  | { type: "use"; objectId: string; verb: UseVerb; clip?: ClipId; hold?: number; untilRested?: boolean; label?: string }
  | { type: "talk"; partnerId: string }
  /** Walk out to the carriageway, then take the ride. */
  | { type: "board"; aim: CommuteAim }
  /** The trip is over: start the shift, or stop at the front door. */
  | { type: "arrive"; aim: CommuteAim; by: "walk" | "ride" }
  | { type: "shift"; workplaceId: string }
  | { type: "visit"; hostHouseholdId: string };

export type Action =
  | {
      type: "go";
      waypoints: { x: number; z: number; story?: number }[];
      next: Followup;
      stuck: number;
      /** Times this walk has found a new way round someone in the way. */
      replans?: number;
      /** The watchdog: the closest it has come to the current step, how many steps were left then, and seconds since. */
      best?: number;
      bestLeft?: number;
      idle?: number;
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
      /** Seconds the carriage has stood blocked by someone in its way. */
      stuck?: number;
    };

/**
 * What a body can do at the same time.
 * Posture is how they are planted or moving. Hands are what they hold and use.
 * Attention is who or what they are with. Sleep takes posture and blocks the other two.
 */
export type ChannelId = "posture" | "hands" | "attention";

export type PausedActivity = {
  channel: ChannelId;
  action: Action;
};

export type BodyChannels = {
  posture: Action | null;
  hands: Action | null;
  attention: Action | null;
  /** Set aside by something that needed the same channel, or by sleep. Oldest first. */
  paused: PausedActivity[];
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
  /** Years of age. The clock adds to this at `ageYearsPerDay`. */
  ageYears: number;
  /** Child, adult, or elder. Rewritten from `ageYears` whenever age moves. */
  lifeStage: LifeStage;
  /** Ground is 0. A stair the player climbs sets the next story. */
  story?: number;
  /**
   * The posture, or the only thing running when the other channels are empty.
   * Hands and attention live on `channels` and can run at the same time.
   */
  action: Action | null;
  /**
   * Today's trip between home and a Cinder Lane workplace.
   * `left` or `missed` keeps that workplace from paying for the day.
   */
  commute?: CommuteTrip;
  /**
   * Posture, hands, and attention. Absent on older saves: the single `action` is filed
   * into its channel the next time the person is stepped.
   */
  channels?: BodyChannels;
  /** Player-directed uses waiting behind the one already underway. */
  queue?: QueuedUse[];
  memory: Memory[];
  /** What this person is working toward, at each horizon. They pursue it with no click. */
  goals?: Goal[];
  /** Read from needs and from what they remember. Scoring uses it; it does not pick an action by itself. */
  emotion?: { name: EmotionName; strength: number };
  /** Kind of the last thing they finished. Doing it again scores lower for a while. */
  lastAct?: string;
  /**
   * The first place they set out for this morning.
   * The next morning that same stop scores lower, so the day does not open as a copy.
   * Omitted on older saves.
   */
  dawn?: { day: number; kind: string; objectId: string };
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
   * Skills practiced at a training place. Omitted until the first tick.
   * Simple money does not buy these.
   */
  skills?: Skill[];
  /**
   * Derived: wornLook(look, wearing). Not saved. Holds a full RenderLook object; written only by
   * src/sim/look/apply.ts (setLook, setWearing).
   */
  appearance: Appearance;
  /**
   * What the hands are holding while a use is underway. Cleared when that use
   * ends, not when the camera arrives.
   */
  hands?: { objectId: string; clip: ClipId };
  /**
   * Food taken from a fridge or a counter. It stays in the hands until a later
   * meal. A dish from that meal stays dirty until it is washed.
   */
  carried?: Carried;
};

/** Food still in the hands, or a dish left dirty after it was used. */
export type Carried =
  | { kind: "food"; from: "fridge" | "counter" }
  | { kind: "dish"; dirty: true };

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

/** Rent pays on the clock. Own paid once, and the clock leaves the purse alone. */
export type Tenure = "rent" | "own";

export type Household = {
  id: string;
  name: string;
  homeChunkId: string;
  memberIds: string[];
  /** Missing on saves from before tenure. Load treats that as rent, unless the lease is already free. */
  tenure?: Tenure;
};

/** Age band. It follows years of age: under 18, from 18 until 65, and 65 on. */
export type LifeStage = "child" | "adult" | "elder";

/**
 * How full the block feels. Bustle walks toward the life on the street.
 * It is not rewritten the moment a door opens, and it never moves a person.
 */
export type NeighborhoodRecord = {
  /** 0 is a still block, 1 is a full one. */
  bustle: number;
  /** Who lives here and which shops are open, as a pull bustle is walking toward. */
  pull: number;
  /** People counted as living on the block, in a stable order. */
  residentIds: string[];
  /** Shops open on the last reading. */
  openShopIds: string[];
  /** Newest last. A line when the block grows busier or quieter, or someone moves. */
  drift: string[];
};

/** A person from one household spending time in another household's rooms. */
export type Visit = {
  guestId: string;
  hostHouseholdId: string;
  /** When the guest was let in (absolute sim-minutes). A visit without one is timed from when it is next seen. */
  since?: number;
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
  /**
   * Years of age gained across one sim day.
   * The play pace still speeds the clock. This is how fast a year passes on that clock.
   * 0 keeps everyone's age while the day keeps moving.
   */
  ageYearsPerDay: number;
  /** Who lives on the block, which shops are open, and whether that has made it busier or quieter. */
  neighborhood: NeighborhoodRecord;
  agents: Agent[];
  objects: SimObject[];
  relationships: Relationship[];
  /** Directional feelings, family, conversation groups, and news. */
  society: Society;
  households: Household[];
  /** Guests currently welcomed into a household that is not their own. */
  visits: Visit[];
  activeChunks: string[];
  control: Control;
  /**
   * simple: one purse. A shift pays its wage, and it can run without anyone standing there.
   * tracked: envelopes and rent. Pay only while someone is inside their workplace.
   */
  moneyMode: "simple" | "tracked";
  /** People whose job pays on its own. Everyone else plays the shift by going there. */
  shiftRun: string[];
  /** Unpaid economy-seconds toward the next hour, for a shift that is running on its own. */
  shiftBank: Record<string, number>;
  /** Household purse, jobs, and the city clock from `src/economy`. */
  economy: EconomyState;
  /** Sim seconds not yet handed to the economy clock. */
  economyRemainder: number;
  /** Bonds the player reads, from `relationships/`. */
  bondCity: CityRelationships;
  /** Building session on this street. Empty until the player calls a tool. */
  building: HouseholdModel;
  buildRevision: number;
  /** What each workplace is asking for today, and how the household is attending it. */
  duties: DutyState;
  /**
   * Unpaid seconds at the Ellison stall, toward the next hour.
   * The stall pays the household purse (simple money). Older saves omit this.
   */
  shopBank?: number;
  /**
   * Camera on the ground plane. Absent in tests and in saves: everyone is then
   * simulated in full. The view sends it to the sim each frame. It is not stored.
   */
  watch?: { x: number; z: number };
};

export type SaveEnvelope = {
  schemaVersion: typeof SCHEMA_VERSION;
  savedAt: string;
  world: Omit<World, "control" | "agents"> & { agents: SavedAgent[] };
};
