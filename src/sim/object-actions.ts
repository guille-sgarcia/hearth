import type { ObjectKind, QueuedUse, SimObject, UseVerb, World } from "./types";

/** Real seconds for the authored get-in and get-out. The hold between them is in sim-minutes. */
export const ENTER_SECONDS: Record<UseVerb, number> = {
  sleep: 2.05,
  sit: 0.8,
  eat: 0.45,
  work: 0.5,
};

export const EXIT_SECONDS: Record<UseVerb, number> = {
  sleep: 1.55,
  sit: 0.65,
  eat: 0.4,
  work: 0.45,
};

export type ObjectOffer = {
  id: string;
  label: string;
  verb: UseVerb;
  /** Sim-minutes to stay in the pose before the authored get-up. */
  hold: number;
  /** Sleep ends early once rest is full. A nap does not. */
  untilRested?: boolean;
};

const OFFERS: Record<ObjectKind, readonly ObjectOffer[]> = {
  bed: [
    { id: "sleep", label: "Sleep", verb: "sleep", hold: 36, untilRested: true },
    { id: "nap", label: "Nap", verb: "sleep", hold: 8, untilRested: false },
  ],
  sofa: [
    { id: "sit", label: "Sit", verb: "sit", hold: 14 },
    { id: "stay", label: "Stay awhile", verb: "sit", hold: 28 },
  ],
  bench: [
    { id: "sit", label: "Sit", verb: "sit", hold: 12 },
    { id: "rest", label: "Rest here", verb: "sit", hold: 20 },
  ],
  desk: [
    { id: "work", label: "Work", verb: "work", hold: 18 },
    { id: "write", label: "Write", verb: "work", hold: 8 },
  ],
  fridge: [
    { id: "meal", label: "Take a meal", verb: "eat", hold: 7 },
    { id: "bite", label: "Grab a bite", verb: "eat", hold: 4 },
  ],
  cupboard: [
    { id: "serving", label: "Take a serving", verb: "eat", hold: 6 },
    { id: "snack", label: "Snack", verb: "eat", hold: 4 },
  ],
  counter: [
    { id: "dine", label: "Eat here", verb: "eat", hold: 8 },
    { id: "prepare", label: "Prepare", verb: "work", hold: 8 },
  ],
};

export function offersFor(object: SimObject): readonly ObjectOffer[] {
  return OFFERS[object.kind];
}

export function toQueued(object: SimObject, offer: ObjectOffer): QueuedUse {
  return {
    objectId: object.id,
    verb: offer.verb,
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
    if (action.type === "use" && action.objectId === objectId) return true;
    if (action.type === "go" && action.next.type === "use" && action.next.objectId === objectId) return true;
  }
  return false;
}
