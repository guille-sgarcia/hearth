import { BODY_RADIUS, bodyBlocked } from "./grid";
import { PROP_TEMPLATES } from "./layout";
import { activitiesOf } from "./channels";
import type { Agent, ClipId, Fixture, ObjectKind, QueuedUse, SimObject, UseVerb, World } from "./types";

/** Real seconds for the authored get-in and get-out. The hold between them is in sim-minutes. */
export const ENTER_SECONDS: Record<ClipId, number> = {
  sleep: 3.4,
  nap: 3.0,
  tidy: 1.35,
  sit: 0.9,
  recline: 2.0,
  eat: 0.85,
  work: 0.95,
  snack: 1.15,
  cook: 1.05,
  dish: 1.15,
  wash: 1.05,
  dry: 1.0,
  toilet: 0.95,
  rinse: 0.85,
  bathe: 1.05,
  soak: 1.35,
  watch: 0.9,
  call: 0.8,
  answer: 0.55,
  read: 2.4,
  listen: 0.9,
};

export const EXIT_SECONDS: Record<ClipId, number> = {
  sleep: 2.8,
  nap: 2.5,
  tidy: 0.85,
  sit: 0.75,
  recline: 1.8,
  eat: 0.65,
  work: 0.75,
  snack: 0.7,
  cook: 0.65,
  dish: 0.7,
  wash: 0.7,
  dry: 0.65,
  toilet: 0.75,
  rinse: 0.65,
  bathe: 0.8,
  soak: 1.05,
  watch: 0.75,
  call: 0.6,
  answer: 0.4,
  read: 1.1,
  listen: 0.7,
};

export type ObjectOffer = {
  id: string;
  label: string;
  verb: UseVerb;
  clip: ClipId;
  /** Sim-minutes to stay in the pose before the authored get-up. */
  hold: number;
  /** Sleep ends early once rest is full. A nap does not. */
  untilRested?: boolean;
  /** Set the lamp. Present only on a switch, which does not walk anyone over. */
  light?: boolean;
};

const BED: readonly ObjectOffer[] = [
  { id: "sleep", label: "Sleep", verb: "sleep", clip: "sleep", hold: 36, untilRested: true },
  { id: "nap", label: "Nap", verb: "sleep", clip: "nap", hold: 8 },
  { id: "tidy", label: "Make bed", verb: "work", clip: "tidy", hold: 3 },
];

const SEAT: readonly ObjectOffer[] = [{ id: "sit", label: "Sit", verb: "sit", clip: "sit", hold: 12 }];

const LOUNGE: readonly ObjectOffer[] = [
  { id: "sit", label: "Sit", verb: "sit", clip: "sit", hold: 14 },
  { id: "nap", label: "Nap", verb: "sleep", clip: "recline", hold: 10 },
];

const DESK: readonly ObjectOffer[] = [
  { id: "sit", label: "Sit", verb: "sit", clip: "sit", hold: 12 },
  { id: "work", label: "Work", verb: "work", clip: "work", hold: 16 },
  // Play on the computer: the same seat at the desk, for fun rather than work.
  { id: "computer", label: "Use computer", verb: "sit", clip: "work", hold: 16 },
];

const OFFERS: Record<Fixture, readonly ObjectOffer[]> = {
  bed: BED,
  seat: SEAT,
  bench: SEAT,
  lounge: LOUNGE,
  table: [{ id: "eat", label: "Eat", verb: "eat", clip: "eat", hold: 6 }],
  desk: DESK,
  larder: [{ id: "snack", label: "Get a snack", verb: "eat", clip: "snack", hold: 4 }],
  counter: [{ id: "cook", label: "Prepare a meal", verb: "work", clip: "cook", hold: 8 }],
  cupboard: [{ id: "dish", label: "Grab a dish", verb: "eat", clip: "dish", hold: 4 }],
  washer: [{ id: "wash", label: "Wash clothes", verb: "work", clip: "wash", hold: 6 }],
  dryer: [{ id: "dry", label: "Dry clothes", verb: "work", clip: "dry", hold: 6 }],
  lamp: [
    { id: "turn-on", label: "Turn on", verb: "work", clip: "work", hold: 0, light: true },
    { id: "turn-off", label: "Turn off", verb: "work", clip: "work", hold: 0, light: false },
  ],
  grill: [{ id: "cook-out", label: "Cook out", verb: "work", clip: "cook", hold: 8 }],
  toilet: [{ id: "use", label: "Use", verb: "sit", clip: "toilet", hold: 6 }],
  sink: [{ id: "wash", label: "Wash", verb: "work", clip: "rinse", hold: 5 }],
  shower: [{ id: "wash-up", label: "Wash up", verb: "work", clip: "bathe", hold: 8 }],
  tub: [{ id: "wash-up", label: "Wash up", verb: "work", clip: "soak", hold: 8 }],
  television: [{ id: "watch", label: "Watch", verb: "sit", clip: "watch", hold: 12 }],
  phone: [{ id: "chat", label: "Chat", verb: "sit", clip: "call", hold: 5 }],
  bookcase: [{ id: "read", label: "Read", verb: "work", clip: "read", hold: 16 }],
  stereo: [{ id: "listen", label: "Listen", verb: "sit", clip: "listen", hold: 12 }],
};

const KIND_FIXTURE: Record<ObjectKind, Fixture> = {
  bed: "bed",
  fridge: "larder",
  desk: "desk",
  sofa: "lounge",
  counter: "counter",
  bench: "bench",
  cupboard: "cupboard",
  washer: "washer",
  dryer: "dryer",
  lamp: "lamp",
  grill: "grill",
  toilet: "toilet",
  sink: "sink",
  shower: "shower",
  tub: "tub",
  television: "television",
  phone: "phone",
  bookcase: "bookcase",
};

/** Seat, lounge, and table share a simulation kind. The fixture picks the menu. */
export function fixtureOf(object: SimObject): Fixture {
  if (object.fixture) return object.fixture;
  if (object.kind === "sofa" && /seat|chair/i.test(object.label)) return "seat";
  if (object.kind === "counter" && /table/i.test(object.label)) return "table";
  return KIND_FIXTURE[object.kind];
}

export function offersFor(object: SimObject): readonly ObjectOffer[] {
  const offers = OFFERS[fixtureOf(object)];
  if (fixtureOf(object) !== "lamp") return offers;
  const on = object.lit !== false;
  return offers.filter((offer) => offer.light !== on);
}

/** Flip a lamp switch. Other offers are walked to and played out. */
export function applyOffer(object: SimObject, offer: ObjectOffer): boolean {
  if (offer.light === undefined) return false;
  object.lit = offer.light;
  return true;
}

const SEAT_FIXTURES: readonly Fixture[] = ["seat", "bench", "lounge"];

/** How near a chair must stand to a table to be sat at for a meal. */
export const TABLE_SEAT_REACH = 1.3;

/**
 * The way a person sitting on the seat faces, as a unit plan vector. (The pieces' own yaws are
 * not authored as facings, so the use point decides, as it does for the sit clip: the lounge, a
 * bench and a placed chair are sat on from their front, so the sitter faces the use point; a
 * chair drawn up to a table is got into from behind, so the sitter faces away from it.)
 */
export function seatFacing(seat: SimObject): { x: number; z: number } {
  const dx = seat.x - seat.useX;
  const dz = seat.z - seat.useZ;
  const len = Math.hypot(dx, dz) || 1;
  const fixture = fixtureOf(seat);
  const fromFront = fixture === "lounge" || fixture === "bench" || (fixture === "seat" && seat.id.startsWith("raised-"));
  return fromFront ? { x: -dx / len, z: -dz / len } : { x: dx / len, z: dz / len };
}

/** How far (radians) a seat may face away from a screen and still be watched from. */
export const WATCH_SEAT_TURN = Math.PI / 3;

/** True when someone sitting on the seat faces the screen (within WATCH_SEAT_TURN). */
export function seatFaces(seat: SimObject, screen: SimObject): boolean {
  const facing = seatFacing(seat);
  const tx = screen.x - seat.x;
  const tz = screen.z - seat.z;
  const len = Math.hypot(tx, tz);
  if (len < 1e-6) return false;
  return (facing.x * tx + facing.z * tz) / len >= Math.cos(WATCH_SEAT_TURN);
}

/**
 * A free chair, bench, or lounge close enough to watch from (or, nearer, to eat at a table from);
 * one the watcher has taken counts. A screen is watched only from a seat that faces it: a chair
 * turned to the table is not sat on sideways to see the television.
 */
export function seatBeside(world: World, screen: SimObject, exceptId: string, reach = 2.5): SimObject | null {
  let best: SimObject | null = null;
  let bestDistance = reach;
  const watching = fixtureOf(screen) === "television";
  for (const object of world.objects) {
    if (object.id === screen.id) continue;
    if (!SEAT_FIXTURES.includes(fixtureOf(object))) continue;
    if (watching && !seatFaces(object, screen)) continue;
    if (object.occupantId && object.occupantId !== exceptId) continue;
    // Somebody walking over to sit there has it too.
    if (object.occupantId !== exceptId && world.agents.some((agent) => agent.id !== exceptId && activitiesOf(agent).some((action) => action.type === "go" && action.next.type === "use" && action.next.objectId === object.id))) continue;
    const distance = Math.hypot(object.x - screen.x, object.z - screen.z);
    if (distance >= bestDistance) continue;
    best = object;
    bestDistance = distance;
  }
  return best;
}

/**
 * Where a use begins. Watching sits down when a seat is close, and so does a meal at a table;
 * making a bed is done from beside the mattress, not from the foot where it is got into.
 */
export function approachOf(world: World, object: SimObject, agentId: string, clip?: ClipId): { x: number; z: number } {
  const fixture = fixtureOf(object);
  if (fixture === "television" || fixture === "table") {
    const seat = seatBeside(world, object, agentId, fixture === "table" ? TABLE_SEAT_REACH : undefined);
    if (seat) return { x: seat.useX, z: seat.useZ };
  }
  if (clip === "tidy") {
    const side = bedSide(object);
    if (side) return side;
  }
  return { x: object.useX, z: object.useZ };
}

/** How far out from the mattress's edge the middle of a body stands to make the bed. */
export const TIDY_OUT = BODY_RADIUS + 0.06;

/**
 * A spot beside a bed's long side, a body's width out from the mattress, a little toward the
 * foot (clear of a bedside table at the head): the side with room for a body, the one nearer the
 * get-in spot first. Null when neither side has room.
 */
export function bedSide(bed: SimObject): { x: number; z: number } | null {
  const dx = bed.x - bed.useX;
  const dz = bed.z - bed.useZ;
  const length = Math.hypot(dx, dz);
  if (length < 1e-6) return null;
  // Toward the head, and across the bed.
  const fx = dx / length;
  const fz = dz / length;
  const sx = -fz;
  const sz = fx;
  const across = bed.block ? Math.abs(sx) * (bed.block.sx / 2) + Math.abs(sz) * (bed.block.sz / 2) : 0.6;
  const story = bed.story ?? 0;
  for (const toFoot of [0.25, 0.05, 0.45]) {
    for (const sign of [1, -1]) {
      const x = bed.x + sx * sign * (across + TIDY_OUT) - fx * toFoot;
      const z = bed.z + sz * sign * (across + TIDY_OUT) - fz * toFoot;
      if (!bodyBlocked(x, z, BODY_RADIUS, story)) return { x, z };
    }
  }
  return null;
}

export function clipFor(verb: UseVerb): ClipId {
  if (verb === "sleep") return "sleep";
  if (verb === "eat") return "eat";
  if (verb === "work") return "work";
  return "sit";
}

export function toQueued(object: SimObject, offer: ObjectOffer): QueuedUse {
  return {
    objectId: object.id,
    verb: offer.verb,
    clip: offer.clip,
    label: offer.label,
    hold: offer.hold,
    untilRested: offer.untilRested,
  };
}

/** What a food piece holds when full: its authored servings, or a placed larder's or cupboard's. */
export function servingsHeld(object: SimObject): number {
  const authored = FULL.get(object.id);
  if (authored !== undefined) return authored;
  return object.kind === "fridge" ? 8 : object.kind === "cupboard" ? 6 : (object.servings ?? 0);
}

const FULL = new Map(PROP_TEMPLATES.filter((prop) => prop.servings !== null).map((prop) => [prop.id, prop.servings as number]));

/** Two pieces whose use points are this close are used from the same spot (a desk and its chair). */
const SHARED_SPOT = 0.45;

/**
 * The pieces used from the same spot as this one, itself first: the desk and the chair drawn up
 * to it are one place to sit, so taking either takes both.
 */
export function spotMates(world: World, object: SimObject): SimObject[] {
  const mates = [object];
  for (const other of world.objects) {
    if (other === object || (other.story ?? 0) !== (object.story ?? 0)) continue;
    if (Math.abs(other.useX - object.useX) > SHARED_SPOT || Math.abs(other.useZ - object.useZ) > SHARED_SPOT) continue;
    if (Math.hypot(other.useX - object.useX, other.useZ - object.useZ) <= SHARED_SPOT) mates.push(other);
  }
  return mates;
}

/**
 * True when someone else is walking to, queued for, or already using the object, or a piece
 * used from the same spot, or (for a seat) is sitting on it to watch the television.
 */
export function reservedBy(world: World, objectId: string, exceptId: string): boolean {
  const object = world.objects.find((item) => item.id === objectId);
  const ids = object ? spotMates(world, object).map((item) => item.id) : [objectId];
  for (const id of ids) {
    const piece = id === objectId ? object : world.objects.find((item) => item.id === id);
    if (piece?.occupantId && piece.occupantId !== exceptId) return true;
  }
  for (const agent of world.agents) {
    if (agent.id === exceptId) continue;
    if (agent.queue?.some((item) => ids.includes(item.objectId))) return true;
    for (const action of activitiesOf(agent)) {
      // Answering a call is a pose where they stand. It does not take the phone.
      if (action.type === "use" && action.clip === "answer") continue;
      if (action.type === "use" && ids.includes(action.objectId)) return true;
      if (action.type === "go" && action.next.type === "use" && ids.includes(action.next.objectId)) return true;
    }
  }
  return false;
}

/** Who else has the object (or a piece used from its spot): using it, walking to it, or queued for it. */
export function usedBy(world: World, objectId: string, exceptId: string): Agent | null {
  const object = world.objects.find((item) => item.id === objectId);
  const ids = object ? spotMates(world, object).map((item) => item.id) : [objectId];
  for (const agent of world.agents) {
    if (agent.id === exceptId) continue;
    for (const action of activitiesOf(agent)) {
      if (action.type === "use" && action.clip !== "answer" && ids.includes(action.objectId)) return agent;
      if (action.type === "go" && action.next.type === "use" && ids.includes(action.next.objectId)) return agent;
    }
    if (agent.queue?.some((item) => ids.includes(item.objectId))) return agent;
  }
  for (const id of ids) {
    const piece = world.objects.find((item) => item.id === id);
    const holder = piece?.occupantId && piece.occupantId !== exceptId ? world.agents.find((agent) => agent.id === piece.occupantId) : undefined;
    if (holder) return holder;
  }
  return null;
}

/**
 * The seat a watcher takes (or a diner at a table), claimed with the screen or the table so nobody
 * else sits down on it (let go with the rest at the use's end).
 */
export function claimWatchSeat(world: World, screen: SimObject, agentId: string): void {
  const fixture = fixtureOf(screen);
  if (fixture !== "television" && fixture !== "table") return;
  const seat = seatBeside(world, screen, agentId, fixture === "table" ? TABLE_SEAT_REACH : undefined);
  if (seat && !reservedBy(world, seat.id, agentId)) seat.occupantId = agentId;
}
