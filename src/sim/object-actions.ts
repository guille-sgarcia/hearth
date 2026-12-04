import type { ClipId, Fixture, ObjectKind, QueuedUse, SimObject, UseVerb, World } from "./types";

/** Real seconds for the authored get-in and get-out. The hold between them is in sim-minutes. */
export const ENTER_SECONDS: Record<ClipId, number> = {
  sleep: 2.2,
  nap: 1.8,
  tidy: 1.35,
  sit: 0.9,
  recline: 1.45,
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
  sleep: 1.7,
  nap: 1.4,
  tidy: 0.85,
  sit: 0.75,
  recline: 1.15,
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
  { id: "computer", label: "Use computer", verb: "work", clip: "work", hold: 16 },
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

/** A free chair, bench, or lounge close enough to watch from (or, nearer, to eat at a table from). */
export function seatBeside(world: World, screen: SimObject, exceptId: string, reach = 2.5): SimObject | null {
  let best: SimObject | null = null;
  let bestDistance = reach;
  for (const object of world.objects) {
    if (object.id === screen.id) continue;
    if (!SEAT_FIXTURES.includes(fixtureOf(object))) continue;
    if (object.occupantId && object.occupantId !== exceptId) continue;
    const distance = Math.hypot(object.x - screen.x, object.z - screen.z);
    if (distance >= bestDistance) continue;
    best = object;
    bestDistance = distance;
  }
  return best;
}

/** Where a use begins. Watching sits down when a seat is close, and so does a meal at a table. */
export function approachOf(world: World, object: SimObject, agentId: string): { x: number; z: number } {
  const fixture = fixtureOf(object);
  if (fixture === "television" || fixture === "table") {
    const seat = seatBeside(world, object, agentId, fixture === "table" ? TABLE_SEAT_REACH : undefined);
    if (seat) return { x: seat.useX, z: seat.useZ };
  }
  return { x: object.useX, z: object.useZ };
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

/** True when someone else is walking to, queued for, or already using the object. */
export function reservedBy(world: World, objectId: string, exceptId: string): boolean {
  const object = world.objects.find((item) => item.id === objectId);
  if (object?.occupantId && object.occupantId !== exceptId) return true;
  for (const agent of world.agents) {
    if (agent.id === exceptId) continue;
    if (agent.queue?.some((item) => item.objectId === objectId)) return true;
    const action = agent.action;
    if (!action) continue;
    // Answering a call is a pose where they stand. It does not take the phone.
    if (action.type === "use" && action.clip === "answer") continue;
    if (action.type === "use" && action.objectId === objectId) return true;
    if (action.type === "go" && action.next.type === "use" && action.next.objectId === objectId) return true;
  }
  return false;
}
