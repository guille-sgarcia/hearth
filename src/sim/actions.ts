import { applyStairStep, walkField, type StairPortal } from "../building/occupy.ts";
import { blockedByBody, bodiesOverlap, bodyClearance, touchingBody } from "./bodies";
import { publishHousehold } from "./build-life";
import { BODY_RADIUS, bodyBlocked, findPath, PINCH_RADIUS } from "./grid";
import { noteMeeting } from "./link";
import { performSocial } from "./social/offers";
import { closeGroup, conversationMoves, dropMember, groupOf, postureOf as socialPosture, sharedGroup } from "./social/model";
import { creditGoal } from "./goals";
import { BOUNDS, chunkContaining, insideClosedHouse } from "./layout";
import { recordMemory } from "./memory";
import { applyUseNeeds, useGain } from "./needs";
import { ENTER_SECONDS, EXIT_SECONDS, TABLE_SEAT_REACH, applyOffer, approachOf, claimWatchSeat, clipFor, fixtureOf, offersFor, reservedBy, seatBeside, spotMates, toQueued, usedBy, type ObjectOffer } from "./object-actions";
import {
  activitiesOf,
  blocksOf,
  channelOf,
  clearChannels,
  ensureChannels,
  isBlocked,
  liveTalk,
  mirror,
  place,
  resumePaused,
  runningActivities,
} from "./channels";
import { rangeRng } from "./rng";
import { LANE_Z, routeTo } from "./street-map";
import type { Action, Agent, CommuteAim, Followup, SimObject, World } from "./types";
import { affinityBetween, isBusy, shiftAffinity } from "./relationships";
import { noteUsed, type Intent } from "./decisions";
import { placeOpen } from "./calendar";
import { shopOpen as doorOpen } from "./block";
import { applyDuty, dutyKind, markAttendance, type Attendance, type DutyOrder } from "./duties";
import {
  alightAt,
  atHome,
  atWorkplace,
  chooseCommute,
  commuteMeters,
  laneIsWet,
  laneJob,
  markArrived,
  markGoing,
  markLeft,
  markMissed,
  minuteOfDay,
  rideStops,
  runningLate,
  shiftPhase,
  streetStop,
  workTrip,
  type CommuteMode,
} from "./commute";
import { arriveGuest, isGuest, leaveGuest, nearestHostDoor, doorStep, householdById } from "./households";
import { LANE_JOBS } from "./lane-jobs";
import { accrueShift, beginShift, careerWindowOpen } from "./shift";
import { changeInto, redress } from "./dress";
import { LANE_SHOP_ID } from "./lane-shop";
import { TRAINING_ROOM } from "./study";
import { nearestWorkSite, WORK_REACH, workSiteById } from "./workplaces";

export const WALK_SPEED = 1.65;
/** A cab along the carriageway, quicker than a walk and slow enough to watch. */
const RIDE_SPEED = 5.4;

const HELD_CLIPS = new Set<string>(["read", "snack", "call", "cook", "dish", "eat"]);

/** Keep or clear what the hands hold, from the action underway. A camera change does not call this. */
export function syncHands(agent: Agent): void {
  const running = [agent.channels?.posture, agent.channels?.hands, agent.channels?.attention, agent.action];
  for (const action of running) {
    if (action?.type === "use" && action.clip && HELD_CLIPS.has(action.clip) && (action.stage ?? "hold") !== "exit") {
      agent.hands = { objectId: action.objectId, clip: action.clip };
      return;
    }
  }
  delete agent.hands;
}

/** A posture use this far from its piece has been left behind, and does not resume. */
const RESUME_REACH = 1.6;

function sleeping(action: Action | null): boolean {
  return action?.type === "use" && action.verb === "sleep";
}

/** The piece a use or the walk to it has claimed. Answering a call claims nothing. */
function useTarget(action: Action): string | null {
  if (action.type === "use" && action.clip !== "answer") return action.objectId;
  if (action.type === "go" && action.next.type === "use" && action.next.clip !== "answer") return action.next.objectId;
  return null;
}

/**
 * True when a running or paused activity still needs this piece: it is the use,
 * a piece used from the same spot, or the seat borrowed to eat or to watch.
 */
function stillHeld(world: World, agent: Agent, id: string): boolean {
  for (const action of activitiesOf(agent)) {
    const objectId = useTarget(action);
    if (!objectId) continue;
    if (objectId === id) return true;
    const object = world.objects.find((item) => item.id === objectId);
    if (!object) continue;
    if (spotMates(world, object).some((item) => item.id === id)) return true;
    const fixture = fixtureOf(object);
    if (fixture !== "table" && fixture !== "television") continue;
    const seat = seatBeside(world, object, agent.id, fixture === "table" ? TABLE_SEAT_REACH : undefined);
    if (seat?.id === id) return true;
  }
  return false;
}

/** Drop claims no remaining activity needs, so a cancelled walk does not leave a seat taken. */
function releaseUnheld(world: World, agent: Agent): void {
  for (const object of world.objects) {
    if (object.occupantId !== agent.id || stillHeld(world, agent, object.id)) continue;
    object.occupantId = null;
  }
}

/** Let go of a finished use's piece, and of a seat it borrowed, when no channel still needs them. */
function releaseUse(world: World, agent: Agent, action: Extract<Action, { type: "use" }>): void {
  const releaseId = (id: string) => {
    if (stillHeld(world, agent, id)) return;
    const piece = world.objects.find((item) => item.id === id);
    if (piece?.occupantId === agent.id) piece.occupantId = null;
  };
  releaseId(action.objectId);
  const object = world.objects.find((item) => item.id === action.objectId);
  if (!object) return;
  for (const mate of spotMates(world, object)) releaseId(mate.id);
  const fixture = fixtureOf(object);
  if (fixture !== "table" && fixture !== "television") return;
  const seat = seatBeside(world, object, agent.id, fixture === "table" ? TABLE_SEAT_REACH : undefined);
  if (seat) releaseId(seat.id);
}

/** Let go of a use the walk was heading for, including a seat borrowed to eat or to watch. */
function releaseFollowup(world: World, agent: Agent, next: Followup): void {
  if (next.type !== "use" || next.clip === "answer") return;
  releaseUse(world, agent, {
    type: "use",
    objectId: next.objectId,
    verb: next.verb,
    clip: next.clip ?? clipFor(next.verb),
    remaining: 0,
  });
}

/**
 * `finished` has ended. `next`, when there is one, takes its channel (and any channel it blocks).
 * A paused activity comes back when its channel is free. Sleep sends a paused sit back to its seat.
 */
/** Seconds a walk may go without getting any closer before it is given up. */
const WALK_PATIENCE = 8;

/** Seconds a carriage waits behind someone in its way before the rider walks the rest. */
const RIDE_GIVE_UP = 3;

function commit(world: World, agent: Agent, finished: Action | null, next: Action | null): void {
  const channels = ensureChannels(agent);
  if (finished) {
    const channel = channelOf(finished);
    if (channels[channel] === finished) channels[channel] = null;
    channels.paused = channels.paused.filter((item) => item.action !== finished);
    if (finished.type === "use") releaseUse(world, agent, finished);
    // A walk that is cancelled lets the piece go. A walk that arrived hands it to the use,
    // which already holds it, so the claim is not cleared out from under the clip.
    if (!next && finished.type === "go" && finished.next.type === "use") releaseFollowup(world, agent, finished.next);
  }
  if (next) place(channels, next, next.type === "go");
  const wake = sleeping(finished);
  resumePaused(
    channels,
    wake,
    (action) => {
      if (action.type !== "use") return false;
      const object = world.objects.find((item) => item.id === action.objectId);
      if (!object) return true;
      if ((object.story ?? 0) !== (agent.story ?? 0)) return true;
      return Math.hypot(agent.x - object.useX, agent.z - object.useZ) > RESUME_REACH;
    },
    (action) => {
      if (action.type === "use") releaseUse(world, agent, action);
    },
  );
  if (wake) {
    const posture = channels.posture;
    if (posture?.type === "use") {
      const object = world.objects.find((item) => item.id === posture.objectId);
      if (object) {
        agent.x = object.useX;
        agent.z = object.useZ;
        agent.story = object.story ?? agent.story;
      }
    }
  }
  mirror(agent);
}

function take(agent: Agent, action: Action, redirect = false): void {
  place(ensureChannels(agent), action, redirect);
  mirror(agent);
}

/** Hands or attention can start where the person already stands. A posture still walks there. */
function canLayerHere(agent: Agent, next: Followup, x: number, z: number, story: number): boolean {
  if (next.type !== "use" || next.verb !== "eat") return false;
  if ((agent.story ?? 0) !== story) return false;
  return Math.hypot(agent.x - x, agent.z - z) < 1.15;
}

function placeOf(agent: Agent, place?: string): string {
  if (place && place.length > 0) return place;
  return chunkContaining(agent.x, agent.z)?.id ?? agent.homeChunkId;
}

function remember(
  world: World,
  agent: Agent,
  text: string,
  detail?: { participants?: string[]; place?: string; weight?: number; slant?: number },
): void {
  recordMemory(world, agent, {
    text,
    participants: detail?.participants,
    place: placeOf(agent, detail?.place),
    weight: detail?.weight,
    slant: detail?.slant,
  });
}

/** The kind a finished use counts as, for the repeat penalty and for goal progress. */
function finishedKind(verb: "sleep" | "eat" | "work" | "sit", clip: string): string {
  if (clip === "snack") return "take";
  if (verb === "eat") return "eat";
  if (verb === "sleep") return "sleep";
  if (verb === "work") return "work";
  const gain = useGain(verb, clip);
  if ((gain.hygiene ?? 0) >= 3 && (gain.hygiene ?? 0) >= (gain.fun ?? 0)) return "wash";
  if ((gain.social ?? 0) >= 2) return "social";
  if ((gain.comfort ?? 0) > (gain.fun ?? 0)) return "comfort";
  return "fun";
}

function noteFinished(agent: Agent, kind: string, also: string[] = []): void {
  agent.lastAct = kind;
  creditGoal(agent, kind);
  for (const extra of also) {
    if (extra !== kind) creditGoal(agent, extra);
  }
}

export function releaseObject(world: World, agent: Agent): void {
  for (const object of world.objects) {
    if (object.occupantId === agent.id) object.occupantId = null;
  }
}

export function cancelAction(world: World, agent: Agent): void {
  const talk = liveTalk(agent);
  const running = runningActivities(agent);
  const calling = running.find((action) => action.type === "use" && action.clip === "call");
  const slept = running.some((action) => action.type === "use" && action.verb === "sleep");
  const shifted = running.some((action) => action.type === "shift");
  if (talk) endPartnerTalk(world, agent, talk);
  releaseObject(world, agent);
  agent.queue = [];
  clearChannels(agent);
  if (calling?.type === "use") endAnswers(world, calling.objectId);
  if (slept) changeInto(world, agent, "everyday", "wake");
  else if (shifted) redress(world, agent);
  syncHands(agent);
}

/** A chat that was only waiting (sleep had paused it) ends for the other person too. */
function endPausedTalk(world: World, agent: Agent, talk: Extract<Action, { type: "talk" }>): void {
  const other = world.agents.find((item) => item.id === talk.partnerId);
  if (!other) return;
  const running = other.channels?.attention;
  if (running?.type === "talk" && running.partnerId === agent.id) {
    commit(world, other, running, null);
    other.socialCooldown = Math.max(other.socialCooldown, 8);
    promoteQueue(world, other);
    return;
  }
  if (other.channels) {
    other.channels.paused = other.channels.paused.filter((item) => !(item.action.type === "talk" && item.action.partnerId === agent.id));
  }
}

/** The other person's side of a chat, without bringing this person's paused activities back. */
function endPartnerTalk(world: World, agent: Agent, talk: Extract<Action, { type: "talk" }>): void {
  const other = world.agents.find((item) => item.id === talk.partnerId);
  const otherTalk = other ? liveTalk(other) : null;
  if (!other || !otherTalk || otherTalk.partnerId !== agent.id) return;
  commit(world, other, otherTalk, null);
  other.socialCooldown = Math.max(other.socialCooldown, 8);
  promoteQueue(world, other);
}

/**
 * The player's Stop: a walk ends where the person is, and a use is got out of with its own
 * get-up (from as far into the get-in as they were), never by snapping to standing. The queue
 * behind it is dropped. A get-up already under way plays out.
 */
export function stopAction(world: World, agent: Agent): void {
  agent.queue = [];
  dropMember(world, agent.id);
  const channels = ensureChannels(agent);
  // A paused sit or meal is not coming back. Its piece is free now, not left taken by nobody.
  const dropped = channels.paused.splice(0, channels.paused.length);
  for (const item of dropped) {
    if (item.action.type === "talk") endPausedTalk(world, agent, item.action);
    else if (item.action.type === "use") releaseUse(world, agent, item.action);
    else if (item.action.type === "go" && item.action.next.type === "use") releaseFollowup(world, agent, item.action.next);
  }
  const running = [channels.posture, channels.hands, channels.attention].filter((action): action is Action => action !== null);
  for (const action of running) {
    if (workTrip(action) && markLeft(agent)) {
      const site = agent.commute ? workSiteById(agent.commute.workplaceId) : undefined;
      remember(world, agent, `Left the trip to the ${site?.name ?? "workplace"}. The shift will not pay`, {
        place: site?.id ?? agent.homeChunkId,
        weight: 34,
        slant: -0.65,
      });
    }
    if (action.type === "talk") {
      leaveTalk(world, agent);
      continue;
    }
    if (action.type === "use" && action.clip !== "answer") {
      const clip = action.clip ?? clipFor(action.verb);
      const stage = action.stage ?? "hold";
      if (stage === "exit") continue;
      const into = stage === "enter" ? Math.min(1, (action.stageTime ?? 0) / ENTER_SECONDS[clip]) : 1;
      action.stage = "exit";
      action.stageTime = EXIT_SECONDS[clip] * (1 - into);
      action.remaining = 0;
      if (clip === "call") endAnswers(world, action.objectId);
      continue;
    }
    commit(world, agent, action, null);
  }
  // A seat sleep paused, or a walk sleep replaced, is free once nothing left is using it.
  // A get-up still under way keeps its piece until that clip finishes.
  releaseUnheld(world, agent);
  mirror(agent);
}

/** Where a stair takes the person from the floor they are on: up from its foot, down from its top. */
export function stairWay(
  agent: Agent,
  stairId: string,
): { label: string; story: number; x: number; z: number; here: { x: number; y: number; z: number } } | null {
  const stair = walkField().stairs.find((item) => item.id === stairId);
  if (!stair) return null;
  const story = agent.story ?? 0;
  // `here` is the stair's end on the person's own floor (where its card is drawn).
  if (story === stair.fromStory) return { label: "Go upstairs", story: stair.toStory, x: stair.land.x, z: stair.land.z, here: { x: stair.foot.x, y: stair.fromY, z: stair.foot.z } };
  if (story === stair.toStory) return { label: "Go downstairs", story: stair.fromStory, x: stair.foot.x, z: stair.foot.z, here: { x: stair.land.x, y: stair.toY, z: stair.land.z } };
  return null;
}

/**
 * The player's "Go upstairs" / "Go downstairs": a walk up or down the stair to the floor at its
 * other end. A walk or a chat under way gives way to it; someone in the middle of a use is
 * asked to stop first (the menu says so), so no get-up is ever skipped.
 */
export function takeStairs(world: World, agent: Agent, stairId: string): boolean {
  const way = stairWay(agent, stairId);
  if (!way || agent.action?.type === "use" || agent.action?.type === "shift") return false;
  cancelAction(world, agent);
  go(world, agent, way.x, way.z, { type: "idle" }, null, way.story);
  if (!agent.action) notify(world, "Can't find a way to the stairs");
  return agent.action !== null;
}

function releaseClaim(world: World, agent: Agent, objectId: string): void {
  const object = world.objects.find((item) => item.id === objectId);
  if (object?.occupantId === agent.id) object.occupantId = null;
}

function failRoute(world: World, agent: Agent, next: Followup, walk: Action | null = null): void {
  // A walk that already started and cannot finish is over. A route that never started leaves the body as it was.
  // Either way the piece, and a seat it borrowed, are free.
  if (walk) commit(world, agent, walk, null);
  else releaseFollowup(world, agent, next);
  promoteQueue(world, agent);
}

/** The one stair that joins these two stories, preferring the climb that starts on `fromStory`. */
function directStair(fromStory: number, toStory: number): StairPortal | undefined {
  const stairs = walkField().stairs;
  return (
    stairs.find((item) => item.fromStory === fromStory && item.toStory === toStory) ??
    stairs.find((item) => item.toStory === fromStory && item.fromStory === toStory)
  );
}

/**
 * Stairs that take a person from one walkable floor to another.
 * One flight is used when the stories share a stair. A third story is reached
 * by climbing the flight under it, then the next.
 */
function climbChain(fromStory: number, toStory: number): StairPortal[] | null {
  const direct = directStair(fromStory, toStory);
  if (direct) return [direct];
  const stairs = walkField().stairs;
  const queue: { story: number; chain: StairPortal[] }[] = [{ story: fromStory, chain: [] }];
  const seen = new Set<number>([fromStory]);
  while (queue.length > 0) {
    const node = queue.shift();
    if (!node || node.chain.length >= 4) continue;
    for (const stair of stairs) {
      const next = stair.fromStory === node.story ? stair.toStory : stair.toStory === node.story ? stair.fromStory : null;
      if (next === null || seen.has(next)) continue;
      const chain = [...node.chain, stair];
      if (next === toStory) return chain;
      seen.add(next);
      queue.push({ story: next, chain });
    }
  }
  return null;
}

/** A fridge with nothing left. Food already in the hands can still be eaten there. */
function outOfFood(object: SimObject, agent: Agent): boolean {
  return object.servings !== null && object.servings <= 0 && agent.carried?.kind !== "food";
}

/**
 * A new walk cancels the walk it replaces. That earlier use, and a seat it borrowed, are free
 * now, unless some other activity (a meal sleep has not cancelled) still needs the piece.
 * The same use keeps its claim. A sit that is only paused is left for sleep to resume.
 */
function releaseSupersededWalk(world: World, agent: Agent, next: Followup): void {
  const channels = agent.channels;
  if (!channels || channels.posture?.type !== "go") return;
  const previous = channels.posture;
  if (previous.next.type !== "use" || previous.next.clip === "answer") return;
  if (next.type === "use" && next.objectId === previous.next.objectId) return;
  channels.posture = null;
  mirror(agent);
  releaseFollowup(world, agent, previous.next);
}

function go(world: World, agent: Agent, x: number, z: number, next: Followup, spotId: string | null = null, story = 0): void {
  publishHousehold(world);
  releaseSupersededWalk(world, agent, next);
  // A walk over to answer the phone claims nothing (the caller holds the handset).
  const answering = next.type === "use" && next.clip === "answer";
  if (next.type === "use" && !answering) {
    const object = world.objects.find((item) => item.id === next.objectId);
    if (!object || reservedBy(world, object.id, agent.id) || outOfFood(object, agent)) {
      promoteQueue(world, agent);
      return;
    }
    object.occupantId = agent.id;
    claimWatchSeat(world, object, agent.id);
  }
  const fromStory = agent.story ?? 0;
  if (next.type === "use" && !answering) {
    const object = world.objects.find((item) => item.id === next.objectId);
    const stand = standPoint(agent, x, z, story, object ?? null);
    const fitted = standAside(world, agent, stand.x, stand.z, story, object ?? null);
    if (!fitted) {
      failRoute(world, agent, next);
      return;
    }
    x = fitted.x;
    z = fitted.z;
  } else if (next.type === "idle" || next.type === "talk") {
    const spot = clearSpot(world, agent, x, z, story);
    if (!spot && next.type === "idle") {
      failRoute(world, agent, next);
      return;
    }
    if (spot && (next.type === "idle" || Math.hypot(spot.x - x, spot.z - z) < 1.5)) {
      x = spot.x;
      z = spot.z;
    }
  }
  let waypoints: { x: number; z: number; story?: number }[] | null = null;
  if (fromStory === story) {
    const street = streetRoute(agent, x, z, spotId, story);
    const open = street && !routeCrowded(world, agent, street, story) ? street : null;
    const around = open ?? floorPath(world, agent, agent.x, agent.z, x, z, story);
    waypoints = around ? around.map((point) => ({ ...point, story })) : null;
  }
  // A spot the street graph does not know is just the destination. Walk the floor grid.
  if (waypoints && waypoints.length === 1 && Math.hypot(waypoints[0].x - agent.x, waypoints[0].z - agent.z) > 1.2) {
    const around = floorPath(world, agent, agent.x, agent.z, x, z, story);
    if (around && around.length > 1) waypoints = around.map((point) => ({ ...point, story }));
  }
  if (fromStory !== story) {
    // Up a stair from its foot to its landing, or down one, then on across that floor.
    // A third story is two flights: the landing of the first is the floor the next stair stands on.
    const chain = climbChain(fromStory, story);
    if (!chain) {
      failRoute(world, agent, next);
      return;
    }
    let cx = agent.x;
    let cz = agent.z;
    let cs = fromStory;
    const climbed: { x: number; z: number; story: number }[] = [];
    for (const stair of chain) {
      const up = stair.fromStory === cs;
      const enter = stairEnd(stair, up ? stair.foot : stair.land, cs);
      const leaveStory = up ? stair.toStory : stair.fromStory;
      const leave = stairEnd(stair, up ? stair.land : stair.foot, leaveStory);
      const climb = floorPath(world, agent, cx, cz, enter.x, enter.z, cs);
      if (!climb) {
        failRoute(world, agent, next);
        return;
      }
      climbed.push(...climb.map((point) => ({ x: point.x, z: point.z, story: cs })));
      climbed.push({ x: leave.x, z: leave.z, story: leaveStory });
      cx = leave.x;
      cz = leave.z;
      cs = leaveStory;
    }
    const onward = floorPath(world, agent, cx, cz, x, z, story);
    if (!onward) {
      failRoute(world, agent, next);
      return;
    }
    waypoints = [...climbed, ...onward.map((point) => ({ x: point.x, z: point.z, story }))];
  }
  if (!waypoints || waypoints.length === 0) {
    failRoute(world, agent, next);
    return;
  }
  waypoints = smoothWaypoints(waypoints);
  const current = postureOf(agent);
  const continuing = (next.type === "board" || next.type === "arrive") && sameAim(next.aim, aimOf(current));
  if (workTrip(current) && !continuing && markLeft(agent)) {
    const site = agent.commute ? workSiteById(agent.commute.workplaceId) : undefined;
    remember(world, agent, `Left the trip to the ${site?.name ?? "workplace"}. The shift will not pay`, {
      place: site?.id ?? agent.homeChunkId,
      weight: 34,
      slant: -0.65,
    });
  }
  // A new walk replaces another walk. A sit it interrupts is paused, and comes back if they are still there.
  take(agent, { type: "go", waypoints, next, stuck: 0 }, true);
}

function aimOf(action: Action | null): CommuteAim {
  if (action?.type === "ride") return action.aim;
  if (action?.type === "go" && (action.next.type === "board" || action.next.type === "arrive")) return action.next.aim;
  return { place: "home" };
}

function wrapAngle(delta: number): number {
  let turn = delta;
  while (turn > Math.PI) turn -= Math.PI * 2;
  while (turn < -Math.PI) turn += Math.PI * 2;
  return turn;
}

/**
 * Drop grid corners the body can see straight past, then shave a sharp corner into two points
 * so the walk bends instead of pivoting on a cell centre. A leg is kept only when the whole
 * body can walk it: a shortcut that would clip a jamb or a table stays on the grid. Stairs
 * stay a link: each story is smoothed on its own.
 */
function smoothWaypoints(points: { x: number; z: number; story?: number }[]): { x: number; z: number; story?: number }[] {
  const out: { x: number; z: number; story?: number }[] = [];
  let run: { x: number; z: number; story?: number }[] = [];
  let story = points[0]?.story;
  const flush = (): void => {
    if (run.length === 0) return;
    out.push(...smoothRun(run, story ?? 0));
    run = [];
  };
  for (const point of points) {
    if (run.length > 0 && point.story !== story) {
      flush();
      story = point.story;
    }
    run.push(point);
  }
  flush();
  return out;
}

function smoothRun(points: { x: number; z: number; story?: number }[], story: number): { x: number; z: number; story?: number }[] {
  if (points.length <= 2) return points;
  const pulled: { x: number; z: number; story?: number }[] = [points[0]];
  let i = 0;
  while (i < points.length - 1) {
    let j = points.length - 1;
    while (j > i + 1 && !segmentClear(points[i].x, points[i].z, points[j].x, points[j].z, story, BODY_RADIUS)) j -= 1;
    pulled.push(points[j]);
    i = j;
  }
  if (pulled.length < 3) return pulled;
  const cut: { x: number; z: number; story?: number }[] = [pulled[0]];
  for (let k = 1; k < pulled.length - 1; k += 1) {
    const prev = cut[cut.length - 1];
    const corner = pulled[k];
    const next = pulled[k + 1];
    const inDx = corner.x - prev.x;
    const inDz = corner.z - prev.z;
    const outDx = next.x - corner.x;
    const outDz = next.z - corner.z;
    const inLen = Math.hypot(inDx, inDz);
    const outLen = Math.hypot(outDx, outDz);
    if (inLen < 1e-4 || outLen < 1e-4) continue;
    const dot = (inDx / inLen) * (outDx / outLen) + (inDz / inLen) * (outDz / outLen);
    // Nearly straight: the kink was a cell centre, not a turn.
    if (dot > 0.985 && segmentClear(prev.x, prev.z, next.x, next.z, story, BODY_RADIUS)) continue;
    let placed = false;
    for (const reach of [0.62, 0.34, 0.18]) {
      const trim = Math.min(reach, inLen * 0.42, outLen * 0.42);
      if (trim < 0.08) continue;
      const a = { ...corner, x: corner.x - (inDx / inLen) * trim, z: corner.z - (inDz / inLen) * trim };
      const b = { ...corner, x: corner.x + (outDx / outLen) * trim, z: corner.z + (outDz / outLen) * trim };
      if (!segmentClear(prev.x, prev.z, a.x, a.z, story, BODY_RADIUS)) continue;
      if (!segmentClear(a.x, a.z, b.x, b.z, story, BODY_RADIUS)) continue;
      if (!segmentClear(b.x, b.z, next.x, next.z, story, BODY_RADIUS)) continue;
      cut.push(a, b);
      placed = true;
      break;
    }
    if (!placed) cut.push(corner);
  }
  cut.push(pulled[pulled.length - 1]);
  return cut;
}

/** Every standing spot already claimed: the walk under way, and each walk still waiting. */
function standingClaims(agent: Agent): { x: number; z: number; story: number }[] {
  const claims: { x: number; z: number; story: number }[] = [];
  const posture = agent.channels?.posture;
  const action = posture?.type === "go" ? posture : agent.action?.type === "go" ? agent.action : null;
  if (action?.type === "go" && action.waypoints.length > 0) {
    const last = action.waypoints[action.waypoints.length - 1];
    claims.push({ x: last.x, z: last.z, story: last.story ?? agent.story ?? 0 });
  }
  for (const item of agent.queue ?? []) {
    if (item.to) claims.push(item.to);
  }
  return claims;
}

/** True when a body, or a standing spot another body has claimed, already has this point. */
function spotTaken(world: World, agent: Agent, x: number, z: number, story: number): boolean {
  if (bodyBlocked(x, z, BODY_RADIUS, story)) return true;
  for (const other of world.agents) {
    if (other.id === agent.id || (other.story ?? 0) !== story) continue;
    const need = bodyClearance(agent.appearance, other.appearance);
    if (Math.hypot(other.x - x, other.z - z) < need) return true;
    for (const aim of standingClaims(other)) {
      if (aim.story === story && Math.hypot(aim.x - x, aim.z - z) < need) return true;
    }
  }
  return false;
}

/**
 * The clicked point when a body fits there and nobody else is bound for it. Otherwise the
 * nearest clear point, using the same body-clearance radius two standing people keep apart.
 */
export function clearSpot(
  world: World,
  agent: Agent,
  x: number,
  z: number,
  story: number,
): { x: number; z: number; story: number } | null {
  if (!spotTaken(world, agent, x, z, story)) return { x, z, story };
  for (let ring = 1; ring <= 18; ring += 1) {
    const radius = ring * 0.12;
    const count = 8 + ring * 2;
    for (let k = 0; k < count; k += 1) {
      const angle = (k / count) * Math.PI * 2;
      const cx = x + Math.cos(angle) * radius;
      const cz = z + Math.sin(angle) * radius;
      if (!spotTaken(world, agent, cx, cz, story)) return { x: cx, z: cz, story };
    }
  }
  return null;
}

/**
 * A stand for a use that nobody else is on or walking to. The authored point when it is free;
 * otherwise a step aside that still faces the piece. Null when every nearby point is taken.
 */
function standAside(
  world: World,
  agent: Agent,
  x: number,
  z: number,
  story: number,
  object: { x: number; z: number } | null,
): { x: number; z: number } | null {
  const faces = (px: number, pz: number): boolean => {
    if (!object) return true;
    const length = Math.hypot(object.x - px, object.z - pz);
    if (length < 0.2) return true;
    const stop = Math.max(0, length - 0.4) / length;
    return segmentClear(px, pz, px + (object.x - px) * stop, pz + (object.z - pz) * stop, story, LINE_RADIUS);
  };
  if (!spotTaken(world, agent, x, z, story)) return { x, z };
  for (let ring = 1; ring <= 8; ring += 1) {
    const radius = ring * 0.1;
    const count = 10;
    for (let k = 0; k < count; k += 1) {
      const angle = (k / count) * Math.PI * 2;
      const cx = x + Math.cos(angle) * radius;
      const cz = z + Math.sin(angle) * radius;
      if (spotTaken(world, agent, cx, cz, story) || !faces(cx, cz)) continue;
      return { x: cx, z: cz };
    }
  }
  // Nowhere beside it is free. Do not send a second person onto the spot.
  return null;
}

/** Other people on this floor, except someone already standing on the point we must reach. */
function bodiesToAvoid(world: World, agent: Agent, story: number, goalX: number, goalZ: number): { x: number; z: number; r: number }[] {
  const avoid: { x: number; z: number; r: number }[] = [];
  for (const other of world.agents) {
    if (other.id === agent.id || (other.story ?? 0) !== story) continue;
    if (Math.hypot(other.x - goalX, other.z - goalZ) < 0.35) continue;
    avoid.push({ x: other.x, z: other.z, r: bodyClearance(agent.appearance, other.appearance) + 0.06 });
  }
  return avoid;
}

/** Grid route that prefers to go round other people, and falls back to the plain floor when it cannot. */
function floorPath(
  world: World,
  agent: Agent,
  fromX: number,
  fromZ: number,
  x: number,
  z: number,
  story: number,
): { x: number; z: number }[] | null {
  const avoid = bodiesToAvoid(world, agent, story, x, z);
  const preferred = avoid.length > 0 ? roomy(findPath(fromX, fromZ, x, z, story, avoid), story) : null;
  if (preferred && preferred.length > 0) return preferred;
  return roomy(findPath(fromX, fromZ, x, z, story), story);
}

/** True when a street leg would walk through somebody who is not the person we are walking up to. */
function routeCrowded(world: World, agent: Agent, points: { x: number; z: number }[], story: number): boolean {
  const goal = points[points.length - 1];
  for (const other of world.agents) {
    if (other.id === agent.id || (other.story ?? 0) !== story) continue;
    const need = bodyClearance(agent.appearance, other.appearance);
    if (goal && Math.hypot(other.x - goal.x, other.z - goal.z) < need) continue;
    let ax = agent.x;
    let az = agent.z;
    for (const point of points) {
      const length = Math.hypot(point.x - ax, point.z - az);
      const slices = Math.max(1, Math.ceil(length / 0.25));
      for (let i = 1; i <= slices; i += 1) {
        const t = i / slices;
        const px = ax + (point.x - ax) * t;
        const pz = az + (point.z - az) * t;
        if (Math.hypot(px - other.x, pz - other.z) < need) return true;
      }
      ax = point.x;
      az = point.z;
    }
  }
  return false;
}

/**
 * Where a body steps on or off a stair: its foot or landing point, or, where a wall or a piece
 * stands too close to that point for a whole body, the nearest clear spot back toward the treads.
 */
function stairEnd(stair: { position: { x: number; z: number } }, end: { x: number; z: number }, story: number): { x: number; z: number } {
  for (const k of [1, 0.95, 0.9, 0.85, 0.8, 0.75]) {
    const x = stair.position.x + (end.x - stair.position.x) * k;
    const z = stair.position.z + (end.z - stair.position.z) * k;
    if (!bodyBlocked(x, z, BODY_RADIUS, story)) return { x, z };
  }
  return end;
}

/** Narrow enough to slip past a door jamb, wide enough to catch a table or a wall in the way. */
const LINE_RADIUS = 0.12;
/** A street-graph leg is walked only when this much of a body clears everything along it. */
const STREET_RADIUS = 0.3;

/** True when a straight walk from a to b stays off walls and furniture. */
function segmentClear(ax: number, az: number, bx: number, bz: number, story: number, radius = LINE_RADIUS): boolean {
  const length = Math.hypot(bx - ax, bz - az);
  const slices = Math.max(1, Math.ceil(length / 0.1));
  for (let i = 1; i < slices; i += 1) {
    const t = i / slices;
    if (bodyBlocked(ax + (bx - ax) * t, az + (bz - az) * t, radius, story)) return false;
  }
  return true;
}

/**
 * Grid paths run through cell centres, which can sit closer to a door jamb than a body fits.
 * Slide each such corner to the nearest spot with room for the body, so a doorway is walked
 * through its middle. The last point is left as asked.
 */
function roomy<T extends { x: number; z: number }>(path: T[] | null, story: number): T[] | null {
  if (!path) return path;
  const near = (point: T, radius: number): T | null => {
    for (let ring = 1; ring <= 8; ring += 1) {
      const r = ring * 0.05;
      for (let k = 0; k < 16; k += 1) {
        const angle = (k / 16) * Math.PI * 2;
        const cx = point.x + Math.cos(angle) * r;
        const cz = point.z + Math.sin(angle) * r;
        if (!bodyBlocked(cx, cz, radius, story)) return { ...point, x: cx, z: cz };
      }
    }
    return null;
  };
  return path.map((point, i) => {
    // A little more than a body's room, so the straight walk to the next corner clears a jamb too.
    if (i === path.length - 1 || !bodyBlocked(point.x, point.z, BODY_RADIUS + ROOMY, story)) return point;
    return near(point, BODY_RADIUS + ROOMY) ?? (bodyBlocked(point.x, point.z, BODY_RADIUS, story) ? near(point, BODY_RADIUS) : null) ?? point;
  });
}

const ROOMY = 0.08;

/**
 * The street graph's room route, only when it can be walked: every waypoint has room for a body
 * and no leg goes through a wall or a piece of furniture. Otherwise null, and the floor grid
 * finds the way.
 */
function streetRoute(agent: Agent, x: number, z: number, spotId: string | null, story: number): { x: number; z: number }[] | null {
  const route = routeTo({ x: agent.x, z: agent.z }, { x, z }, spotId);
  if (!route) return null;
  const last = route[route.length - 1];
  // A room spot route ends on the authored use point; the walk ends where the body fits.
  if (!last || Math.hypot(last.x - x, last.z - z) > 0.05) route.push({ x, z });
  let ax = agent.x;
  let az = agent.z;
  for (let i = 0; i < route.length; i += 1) {
    const point = route[i];
    const final = i === route.length - 1;
    if (!final && bodyBlocked(point.x, point.z, BODY_RADIUS, story)) return null;
    // A body's shoulders must pass too, not only its middle: a gap a body cannot take (behind
    // a hedge, between two pieces) sends the walk to the floor grid, which goes round.
    if (!segmentClear(ax, az, point.x, point.z, story, STREET_RADIUS)) return null;
    ax = point.x;
    az = point.z;
  }
  return route;
}

/**
 * Where a body can stand to use a piece. The authored use point when a body fits there;
 * otherwise the nearest spot that does, preferring one with nothing between it and the piece,
 * and that can be walked to from where the person is.
 */
export function standPoint(
  agent: Agent,
  x: number,
  z: number,
  story: number,
  object: { x: number; z: number } | null,
): { x: number; z: number } {
  if (!bodyBlocked(x, z, BODY_RADIUS, story)) return { x, z };
  const candidates: { x: number; z: number; d: number }[] = [];
  for (let ring = 1; ring <= 14; ring += 1) {
    const r = ring * 0.1;
    const count = 8 + ring * 4;
    for (let k = 0; k < count; k += 1) {
      const angle = (k / count) * Math.PI * 2;
      const cx = x + Math.cos(angle) * r;
      const cz = z + Math.sin(angle) * r;
      if (bodyBlocked(cx, cz, BODY_RADIUS, story)) continue;
      candidates.push({ x: cx, z: cz, d: r });
    }
  }
  candidates.sort((a, b) => a.d - b.d);
  const reach = (point: { x: number; z: number }) =>
    (story === (agent.story ?? 0) ? findPath(agent.x, agent.z, point.x, point.z, story) : true) !== null;
  // In reach of the piece: nothing solid between the body and the piece's near edge.
  const facing = (point: { x: number; z: number }) => {
    if (!object) return true;
    const length = Math.hypot(object.x - point.x, object.z - point.z);
    const stop = Math.max(0, length - 0.45) / Math.max(length, 1e-6);
    return segmentClear(point.x, point.z, point.x + (object.x - point.x) * stop, point.z + (object.z - point.z) * stop, story);
  };
  let tried = 0;
  for (const point of candidates) {
    if (!facing(point)) continue;
    if (reach(point)) return { x: point.x, z: point.z };
    tried += 1;
    if (tried > 24) break;
  }
  tried = 0;
  for (const point of candidates) {
    if (reach(point)) return { x: point.x, z: point.z };
    tried += 1;
    if (tried > 24) break;
  }
  return { x, z };
}

/**
 * Start the next queued use once the person is free. The object is taken as the walk begins.
 * A queued use that cannot start (taken, empty, no way there) is dropped, and the player is told
 * why unless `quiet` (their own click, which reports for itself).
 */
export function promoteQueue(world: World, agent: Agent, quiet = false): void {
  const queue = agent.queue ?? [];
  const tell = (text: string) => {
    if (!quiet && agent.role === "player") notify(world, text);
  };
  while (queue.length > 0) {
    const next = queue[0];
    if (next?.to) {
      // The list waits while the body is already walking or using something.
      if (ensureChannels(agent).posture) return;
      queue.shift();
      const spot = clearSpot(world, agent, next.to.x, next.to.z, next.to.story);
      if (!spot) {
        tell("Nowhere to stand there");
        continue;
      }
      go(world, agent, spot.x, spot.z, { type: "idle", label: next.label || "Go here" }, null, spot.story);
      if (agent.action) return;
      tell("Can't find a way there");
      continue;
    }
    const object = next ? world.objects.find((item) => item.id === next.objectId) : undefined;
    const holder = object && reservedBy(world, object.id, agent.id) ? usedBy(world, object.id, agent.id) : null;
    const taken = holder !== null || Boolean(object && object.occupantId && object.occupantId !== agent.id);
    if (taken) {
      // Chosen while it was free, or while this person finishes what they are already doing.
      // It stays on the list until the piece is free, instead of being dropped under them.
      return;
    }
    const blocked = !next || !object || outOfFood(object, agent);
    if (blocked) {
      if (object && outOfFood(object, agent)) tell(`${object.label} is empty`);
      queue.shift();
      continue;
    }
    const followup: Followup = {
      type: "use",
      objectId: object.id,
      verb: next.verb,
      clip: next.clip,
      hold: next.hold,
      untilRested: next.untilRested,
      label: next.label,
    };
    const probe: Action = {
      type: "use",
      objectId: object.id,
      verb: next.verb,
      clip: next.clip,
      remaining: next.hold,
      stage: "hold",
    };
    const channels = ensureChannels(agent);
    const channel = channelOf(probe);
    const blocking = blocksOf(probe);
    // A walk needs the posture. If that is already in use, the list waits.
    // Sleep does not wait: it pauses the posture, the hands, and the attention.
    const approach = approachOf(world, object, agent.id, next.clip);
    const here = canLayerHere(agent, followup, approach.x, approach.z, object.story ?? 0);
    if (blocking.length === 0 && !here && channels.posture) return;
    if (blocking.length === 0 && (channels[channel] || isBlocked(channels, channel))) return;
    queue.shift();
    agent.queue = queue;
    if (here) {
      startFollowup(world, agent, followup, null);
      const hands = agent.channels?.hands;
      if (hands?.type === "use" && hands.objectId === object.id) return;
      tell(`Can't find a way to the ${object.label.toLowerCase()}`);
      continue;
    }
    go(world, agent, approach.x, approach.z, followup, object.id, object.story ?? 0);
    const posture = agent.channels?.posture;
    const started =
      (posture?.type === "go" && posture.next.type === "use" && posture.next.objectId === object.id) ||
      runningActivities(agent).some((action) => action.type === "use" && action.objectId === object.id);
    if (started) return;
    tell(`Can't find a way to the ${object.label.toLowerCase()}`);
  }
  agent.queue = queue;
}

/** The pieces on the person's list or under way now (their current use or the walk to one). */
function onList(agent: Agent): string[] {
  const ids = (agent.queue ?? []).map((item) => item.objectId);
  for (const action of activitiesOf(agent)) {
    if (action.type === "use" && action.clip !== "answer") ids.push(action.objectId);
    if (action.type === "go" && action.next.type === "use") ids.push(action.next.objectId);
  }
  return ids;
}

/** True when this piece (or one used from the same spot) is already on the person's list. */
export function alreadyListed(world: World, agent: Agent, objectId: string): boolean {
  const object = world.objects.find((item) => item.id === objectId);
  const ids = object ? spotMates(world, object).map((item) => item.id) : [objectId];
  return onList(agent).some((id) => ids.includes(id));
}

export function dropQueued(agent: Agent, index: number): void {
  agent.queue = (agent.queue ?? []).filter((_, at) => at !== index);
}

/** The cafe counter serves only while the green is open. */
function cafeShut(world: World, object: { id: string }): boolean {
  return object.id === "green-counter" && !placeOpen("cinder-green", world.clock.day, world.clock.minute);
}

/** The bakery counter serves only while its door is open. */
function counterWorkplaceShut(world: World, workplaceId: string): boolean {
  return dutyKind(workplaceId) === "counter" && !doorOpen(workplaceId, world.clock.day, world.clock.minute);
}

/** A closed counter does not serve. The person steps away. */
function turnFromCounter(world: World, agent: Agent, replacing: Action | null, x: number, z: number, place: string): void {
  remember(world, agent, "The counter is closed", { place, weight: 24, slant: -0.25 });
  if (replacing) commit(world, agent, replacing, null);
  go(world, agent, x, z, { type: "idle" });
}

/** Append a use of this object. If the person is free, they set off at once. */
export function queueUse(
  world: World,
  agent: Agent,
  objectId: string,
  actionId: string,
): { ok: true } | { ok: false; reason: string } {
  const object = world.objects.find((item) => item.id === objectId);
  if (!object) return { ok: false, reason: "That is not here" };
  const offer = offersFor(object).find((item) => item.id === actionId);
  if (!offer) return { ok: false, reason: "Nothing to do there" };
  if (applyOffer(object, offer)) return { ok: true };
  if (object.unreachable) return { ok: false, reason: `Nowhere to stand at the ${object.label.toLowerCase()}` };
  if (offer.verb === "eat" && object.servings !== null && object.servings <= 0) {
    return { ok: false, reason: `${object.label} is empty` };
  }
  if (cafeShut(world, object)) {
    const atCounter = Math.hypot(agent.x - object.useX, agent.z - object.useZ) < 2.4;
    if (atCounter) turnFromCounter(world, agent, null, object.useX, object.useZ - 2, "cinder-green");
    else remember(world, agent, "The counter is closed", { place: "cinder-green", weight: 24, slant: -0.25 });
    return { ok: false, reason: "The counter is closed" };
  }
  if (alreadyListed(world, agent, object.id)) return { ok: false, reason: "Already on your list" };
  if (reservedBy(world, object.id, agent.id)) {
    const holder = usedBy(world, object.id, agent.id);
    return { ok: false, reason: holder ? `${holder.name.split(" ")[0]} is using the ${object.label.toLowerCase()}` : "Someone is already using that" };
  }
  agent.queue = [...(agent.queue ?? []), toQueued(object, offer)];
  // The player's own click wins over a chat they were drawn into.
  if (agent.role === "player" && liveTalk(agent)) leaveTalk(world, agent);
  promoteQueue(world, agent, true);
  const started = activitiesOf(agent).some(
    (action) =>
      (action.type === "use" && action.objectId === object.id) ||
      (action.type === "go" && action.next.type === "use" && action.next.objectId === object.id),
  );
  const listed = (agent.queue ?? []).some((item) => item.objectId === object.id);
  if (!started && !listed) return { ok: false, reason: `Can't find a way to the ${object.label.toLowerCase()}` };
  return { ok: true };
}

/** A shift ends where the person stands. A paused copy is not kept, so arriving does not clock them back in. */
function endShift(world: World, agent: Agent): void {
  const channels = ensureChannels(agent);
  const posture = channels.posture;
  if (posture?.type !== "shift") return;
  channels.posture = null;
  channels.paused = channels.paused.filter((item) => item.action !== posture);
  mirror(agent);
  redress(world, agent);
}

/**
 * Queue a walk to a point on the floor. If the person is free they set off at once; otherwise
 * it waits behind whatever they are already doing. Two people are not sent to the same spot.
 */
export function queueWalk(
  world: World,
  agent: Agent,
  x: number,
  z: number,
  story = agent.story ?? 0,
): { ok: true } | { ok: false; reason: string } {
  const spot = clearSpot(world, agent, x, z, story);
  if (!spot) return { ok: false, reason: "Nowhere to stand there" };
  if (agent.role === "player" && liveTalk(agent)) leaveTalk(world, agent);
  agent.queue = [...(agent.queue ?? []), { objectId: "", verb: "sit", clip: "sit", label: "Go here", hold: 0, to: spot }];
  // Choosing a place to walk ends a shift where they stand. It does not resume when they arrive.
  endShift(world, agent);
  promoteQueue(world, agent, true);
  const started = activitiesOf(agent).some((action) => action.type === "go" && action.next.type === "idle");
  const listed = (agent.queue ?? []).some((item) => item.to);
  if (!started && !listed) return { ok: false, reason: "Can't find a way there" };
  return { ok: true };
}

export function beginIntent(world: World, agent: Agent, intent: Intent): void {
  if (intent.type === "wander") {
    let state = world.rng;
    for (let i = 0; i < 8; i++) {
      const rollX = rangeRng(state, Math.max(BOUNDS.minX + 1, agent.x - 7), Math.min(BOUNDS.maxX - 1, agent.x + 7));
      state = rollX.state;
      const rollZ = rangeRng(state, Math.max(BOUNDS.minZ + 1, agent.z - 7), Math.min(BOUNDS.maxZ - 1, agent.z + 7));
      state = rollZ.state;
      if (!bodyBlocked(rollX.value, rollZ.value, 0.05, agent.story ?? 0)) {
        world.rng = state;
        go(world, agent, rollX.value, rollZ.value, { type: "idle" });
        return;
      }
    }
    world.rng = state;
    const posture = ensureChannels(agent).posture;
    if (posture?.type === "go") commit(world, agent, posture, null);
    return;
  }
  if (intent.type === "seek") {
    const partner = world.agents.find((item) => item.id === intent.partnerId);
    if (!partner) return;
    const near = Math.hypot(partner.x - agent.x, partner.z - agent.z) < 1.8;
    if (near && declinesDraft(agent, partner)) {
      agent.socialCooldown = Math.max(agent.socialCooldown, 15);
      return;
    }
    // Close enough to ask now. They may accept, refuse, or change it.
    if (near) {
      offerSocial(world, agent, partner.id, "chat");
      return;
    }
    // Still apart, or not accepted yet: walk over, and the arrival decides.
    go(world, agent, partner.x, partner.z, { type: "talk", partnerId: partner.id }, null, partner.story ?? 0);
    return;
  }
  if (intent.type === "job") {
    const site = workSiteById(intent.workplaceId);
    if (!site) return;
    leaveGuest(world, agent.id);
    if (Math.hypot(site.useX - agent.x, site.useZ - agent.z) <= 0.75) {
      beginShift(agent, site.id, world);
      return;
    }
    go(world, agent, site.useX, site.useZ, { type: "shift", workplaceId: site.id });
    return;
  }
  if (intent.type === "visit") {
    const home = householdById(world, intent.hostHouseholdId);
    const door = home ? doorStep(home.homeChunkId) : null;
    if (!home || !door) return;
    if (Math.hypot(door.x - agent.x, door.z - agent.z) <= 0.8) {
      if (!arriveGuest(world, agent, home.id) && agent.role === "player") notify(world, `${home.name} does not ask you in`);
      return;
    }
    go(world, agent, door.x, door.z, { type: "visit", hostHouseholdId: home.id });
    return;
  }
  if (intent.type === "tend") {
    const site = workSiteById(LANE_SHOP_ID);
    if (!site) return;
    go(world, agent, site.useX, site.useZ, { type: "idle" });
    return;
  }
  if (intent.type === "study") {
    beginIntent(world, agent, { type: "work", objectId: TRAINING_ROOM.objectId, offerId: "read" });
    return;
  }
  const object = world.objects.find((item) => item.id === intent.objectId);
  if (!object || reservedBy(world, object.id, agent.id)) return;
  // Off home to use something there: the visit is over.
  if (object.chunkId === agent.homeChunkId) leaveGuest(world, agent.id);
  const verb = intent.type === "eat" ? "eat" : intent.type === "sleep" ? "sleep" : intent.type === "work" ? "work" : "sit";
  // The piece's own use, as the player would pick it from its menu: its clip, its hold, its label.
  const offers = offersFor(object).filter((offer) => offer.light === undefined);
  const offer = offers.find((item) => item.id === intent.offerId) ?? offers.find((item) => item.verb === verb) ?? offers[0];
  const next: Followup = offer
    ? { type: "use", objectId: object.id, verb: offer.verb, clip: offer.clip, hold: offer.hold, untilRested: offer.untilRested, label: offer.label }
    : { type: "use", objectId: object.id, verb, clip: clipFor(verb) };
  const approach = approachOf(world, object, agent.id, next.clip);
  // Eating where they already are (in a seat, at the table) stays on the hands. The sit keeps going.
  if (canLayerHere(agent, next, approach.x, approach.z, object.story ?? 0)) {
    startFollowup(world, agent, next, null);
    return;
  }
  go(world, agent, approach.x, approach.z, next, object.id, object.story ?? 0);
}

/**
 * A resident does not put the player into a chat. The player joins by choosing the other person.
 * Coming over while they have not chosen is the same as finding them busy: try later, no hard feelings.
 */
function declinesDraft(agent: Agent, partner: Agent): boolean {
  return partner.role === "player" && agent.role !== "player";
}

function sameAim(a: CommuteAim, b: CommuteAim): boolean {
  if (a.place !== b.place) return false;
  return a.place === "home" || (b.place === "work" && a.workplaceId === b.workplaceId);
}

function postureOf(agent: Agent): Action | null {
  return agent.channels?.posture ?? agent.action;
}

function goingTo(agent: Agent, aim: CommuteAim): boolean {
  const action = postureOf(agent);
  if (!action) return false;
  if (action.type === "ride") return sameAim(action.aim, aim);
  if (action.type === "shift" && aim.place === "work") return action.workplaceId === aim.workplaceId;
  if (action.type === "go" && (action.next.type === "board" || action.next.type === "arrive")) return sameAim(action.next.aim, aim);
  return false;
}

/**
 * A conversation or a meal can finish. A sit gives way to the shift.
 * An amble, or standing with nothing to do, gives way once they are due to choose again.
 */
function canLeaveForWork(world: World, agent: Agent): boolean {
  if (liveTalk(agent)) return false;
  if (world.agents.some((other) => liveTalk(other)?.partnerId === agent.id)) return false;
  const action = postureOf(agent);
  const due = world.clock.day * 1440 + world.clock.minute >= agent.thinkAt;
  if (!action || action.type === "talk") return due;
  if (action.type === "go" && action.next.type === "idle") return due;
  if (action.type === "use") {
    const clip = action.clip ?? action.verb;
    return clip === "sit" || clip === "recline";
  }
  return false;
}

function startRide(world: World, agent: Agent, aim: CommuteAim): void {
  const stop = streetStop(agent, aim);
  const goal = alightAt(agent, aim);
  if (!stop || !goal) {
    agent.action = null;
    return;
  }
  const stops = rideStops(agent.x, stop.x);
  const only = stops.length === 1 ? stops[0] : undefined;
  const already = only !== undefined && Math.hypot(only.x - agent.x, only.z - agent.z) < 0.7 && Math.abs(agent.z - LANE_Z) < 1.3;
  if (stops.length === 0 || already) {
    go(world, agent, goal.x, goal.z, { type: "arrive", aim, by: "ride" });
    return;
  }
  const first = stops[0];
  if (!first) return;
  agent.story = 0;
  agent.yaw = Math.atan2(first.x - agent.x, first.z - agent.z);
  take(agent, { type: "ride", waypoints: stops, aim });
}

function depart(world: World, agent: Agent, aim: CommuteAim, mode: CommuteMode): void {
  const goal = alightAt(agent, aim);
  if (!goal) return;
  if (mode === "walk") {
    go(world, agent, goal.x, goal.z, { type: "arrive", aim, by: "walk" });
    return;
  }
  if (Math.abs(agent.z - LANE_Z) > 1.35) {
    const board = { x: Math.max(-40, Math.min(118, agent.x)), z: LANE_Z };
    go(world, agent, board.x, board.z, { type: "board", aim });
    return;
  }
  startRide(world, agent, aim);
}

function tripChoice(world: World, agent: Agent, aim: CommuteAim, late: boolean): CommuteMode {
  const goal = alightAt(agent, aim);
  if (!goal) return "walk";
  const meters = commuteMeters({ x: agent.x, z: agent.z }, goal);
  const wet = laneIsWet(world.seed, world.clock.day, minuteOfDay(world.clock.minute));
  return chooseCommute({ meters, wet, late });
}

/**
 * Residents with a Cinder Lane job walk or ride there while the shift is open,
 * and back home when it closes. The player is left to choose.
 */
export function updateCommutes(world: World): void {
  for (const agent of world.agents) {
    const job = laneJob(world, agent);
    if (!job) continue;
    const minute = minuteOfDay(world.clock.minute);
    const phase = shiftPhase(minute, job.start, job.end);
    const toWork: CommuteAim = { place: "work", workplaceId: job.site.id };
    const toHome: CommuteAim = { place: "home" };
    const there = atWorkplace(agent, job.site);
    const home = atHome(agent);

    if (phase === "after") {
      if (markMissed(agent, world.clock.day, job.site.id)) {
        remember(world, agent, `Missed the trip to the ${job.site.name}. The shift will not pay`, {
          place: job.site.id,
          weight: 36,
          slant: -0.7,
        });
      }
      const leavingWork = postureOf(agent)?.type === "shift" || goingTo(agent, toWork) || (there && !home);
      if (!leavingWork || home) continue;
      if (!goingTo(agent, toHome)) {
        cancelAction(world, agent);
        depart(world, agent, toHome, tripChoice(world, agent, toHome, false));
      }
      continue;
    }

    if (phase === "early") continue;

    if (there) {
      if (postureOf(agent)?.type === "shift" || goingTo(agent, toWork)) continue;
      if (!canLeaveForWork(world, agent)) continue;
      if (postureOf(agent)) cancelAction(world, agent);
      markArrived(agent, world.clock.day, job.site.id, "walk");
      beginShift(agent, job.site.id, world);
      continue;
    }

    if (goingTo(agent, toWork)) continue;
    if (!canLeaveForWork(world, agent)) continue;
    if (postureOf(agent)) cancelAction(world, agent);
    const late = phase === "open" && runningLate(minute, job.start, false);
    const mode = tripChoice(world, agent, toWork, late);
    markGoing(agent, world.clock.day, job.site.id, mode);
    depart(world, agent, toWork, mode);
  }
}

function startFollowup(world: World, agent: Agent, next: Followup, replacing: Action | null): void {
  const done = () => {
    commit(world, agent, replacing, null);
    promoteQueue(world, agent);
  };
  if (next.type === "board") {
    commit(world, agent, replacing, null);
    startRide(world, agent, next.aim);
    return;
  }
  if (next.type === "arrive") {
    if (next.aim.place === "work") {
      const site = workSiteById(next.aim.workplaceId);
      if (site && atWorkplace(agent, site)) {
        commit(world, agent, replacing, null);
        markArrived(agent, world.clock.day, site.id, next.by);
        beginShift(agent, site.id, world);
        const paid = agent.commute?.status === "arrived";
        remember(world, agent, next.by === "ride" ? `Took a ride to the ${site.name}` : `Walked to the ${site.name}`, {
          place: site.id,
          weight: 18,
          slant: paid ? 0.15 : -0.2,
        });
        if (!paid) remember(world, agent, `The ${site.name} will not pay today`, { place: site.id, weight: 30, slant: -0.55 });
        return;
      }
    } else if (atHome(agent)) {
      commit(world, agent, replacing, null);
      remember(world, agent, next.by === "ride" ? "Rode home along Cinder Lane" : "Walked home", {
        place: agent.homeChunkId,
        weight: 16,
        slant: 0.2,
      });
      return;
    }
    commit(world, agent, replacing, null);
    return;
  }
  if (next.type === "idle") {
    const group = groupOf(world, agent.id);
    if (group && group.memberIds.length >= 2 && (agent.queue?.length ?? 0) === 0) {
      const partnerId = group.memberIds.find((id) => id !== agent.id);
      if (partnerId) {
        commit(world, agent, replacing, null);
        take(agent, { type: "talk", partnerId, remaining: Math.max(1, group.remaining) });
        agent.yaw = Math.atan2(group.center.x - agent.x, group.center.z - agent.z);
        return;
      }
    }
    // (A use queued while stepping aside starts now: left alone it waited forever.)
    done();
    return;
  }
  if (next.type === "talk") {
    const partner = world.agents.find((item) => item.id === next.partnerId);
    if (!partner || partner.id === agent.id) {
      done();
      return;
    }
    const near = Math.hypot(partner.x - agent.x, partner.z - agent.z) < 1.8;
    const grouped = sharedGroup(world, agent.id, partner.id);
    if (grouped) {
      const slot = grouped.slots.find((item) => item.id === agent.id);
      const atSlot = Boolean(slot && Math.hypot(agent.x - slot.x, agent.z - slot.z) < 1.1);
      if (grouped.mode === "walk" && partner.action?.type === "go" && !atSlot && slot) {
        go(world, agent, slot.x, slot.z, { type: "talk", partnerId: partner.id }, null, grouped.story);
        return;
      }
      if (near || atSlot) {
        // The walk is over: off the posture channel, or it was mirrored back and arrived again every step.
        commit(world, agent, replacing, null);
        const existing = liveTalk(agent);
        if (!existing || existing.partnerId !== partner.id) {
          take(agent, { type: "talk", partnerId: partner.id, remaining: Math.max(1, grouped.remaining) });
        }
        agent.yaw = Math.atan2(grouped.center.x - agent.x, grouped.center.z - agent.z);
        return;
      }
    }
    const pose = socialPosture(partner);
    if (near && ((isBusy(partner) && pose !== "sit" && pose !== "eat") || declinesDraft(agent, partner))) {
      // Busy, or the player, who was not drafted: no hard feelings, they try again a little later.
      agent.socialCooldown = Math.max(agent.socialCooldown, 15);
      done();
      return;
    }
    if (!near) {
      done();
      return;
    }
    // Close enough to ask. They may accept, refuse, or change the offer. The walk ends here either way:
    // left on its channel it arrived again every step and asked again, for ever.
    commit(world, agent, replacing, null);
    offerSocial(world, agent, partner.id, "chat");
    return;
  }
  if (next.type === "shift") {
    if (counterWorkplaceShut(world, next.workplaceId)) {
      const site = workSiteById(next.workplaceId);
      turnFromCounter(world, agent, replacing, site?.doorX ?? agent.x, 1.7, next.workplaceId);
      return;
    }
    beginShift(agent, next.workplaceId, world);
    return;
  }
  if (next.type === "visit") {
    const home = householdById(world, next.hostHouseholdId);
    // Finished through commit, so the walk leaves the posture channel too: cleared by hand, the
    // finished walk was mirrored back from its channel and the guest stood at the door for good.
    commit(world, agent, replacing, null);
    if (home && !arriveGuest(world, agent, home.id) && agent.role === "player") notify(world, `${home.name} does not ask you in`);
    promoteQueue(world, agent);
    return;
  }
  if (next.clip === "answer") {
    // Came over to answer: the short answer is played where they now stand, if the call is on.
    const caller = callerOn(world, next.objectId);
    commit(world, agent, replacing, null);
    if (caller) {
      playAnswer(agent, caller, next.objectId);
      // The call goes on long enough for the answer to be heard.
      const call = runningActivities(caller).find((action) => action.type === "use" && action.clip === "call");
      if (call?.type === "use") call.remaining = Math.max(call.remaining, 3);
    }
    else promoteQueue(world, agent);
    return;
  }
  const object = world.objects.find((item) => item.id === next.objectId);
  if (!object || (object.occupantId && object.occupantId !== agent.id)) {
    done();
    return;
  }
  if (outOfFood(object, agent)) {
    releaseClaim(world, agent, object.id);
    done();
    return;
  }
  if (cafeShut(world, object)) {
    releaseClaim(world, agent, object.id);
    turnFromCounter(world, agent, replacing, object.useX, object.useZ - 2, "cinder-green");
    return;
  }
  object.occupantId = agent.id;
  // A snack leaves the serving in the fridge until the food is actually in hand.
  // Eating that food does not take a second serving.
  if (next.verb === "eat" && next.clip !== "snack" && object.servings !== null && agent.carried?.kind !== "food") object.servings -= 1;
  const remaining =
    next.hold ??
    (next.verb === "sleep" ? Math.max(8, (96 - agent.needs.energy) / 2.2) : next.verb === "eat" ? 6 : next.verb === "work" ? 18 : 10);
  commit(world, agent, replacing, {
    type: "use",
    objectId: object.id,
    verb: next.verb,
    clip: next.clip ?? clipFor(next.verb),
    remaining,
    stage: "enter",
    stageTime: 0,
    untilRested: next.untilRested,
    label: next.label,
  });
  agent.yaw = Math.atan2(object.x - agent.x, object.z - agent.z);
  // A meal at a table, or the television, is taken sitting on the seat by it: that seat is held
  // for the use too (let go with the rest at its end), so no one else sits down in it meanwhile.
  claimWatchSeat(world, object, agent.id);
  redress(world, agent);
}

/** A step may leave an overlap only by walking further apart. */
/** The widest body (in 5 cm steps, up to a full one) that fits at this point. */
function clearRadius(x: number, z: number, story: number): number {
  for (let r = BODY_RADIUS; r > 0.04; r -= 0.05) if (!bodyBlocked(x, z, r, story)) return r;
  return 0;
}

/** A full body fits, or the gap is the squeeze a doorway and a stair rail already allow. */
function gapFits(x: number, z: number, story: number): boolean {
  return !bodyBlocked(x, z, BODY_RADIUS, story) || !bodyBlocked(x, z, PINCH_RADIUS, story);
}

function stepFree(world: World, agent: Agent, x: number, z: number, squeeze = false): boolean {
  const story = agent.story ?? 0;
  if (bodyBlocked(x, z, BODY_RADIUS, story)) {
    // A routed walk may take a door or a rail tip that is narrower than the shoulders.
    if (!(squeeze && !bodyBlocked(x, z, PINCH_RADIUS, story))) {
      // Wedged against furniture already (a load, a moved piece): a step that does not press in
      // deeper is allowed, so they can walk out instead of standing stuck.
      if (!bodyBlocked(agent.x, agent.z, BODY_RADIUS, story)) return false;
      const there = clearRadius(x, z, story);
      if (there < 0.05 || there < clearRadius(agent.x, agent.z, story)) return false;
    }
  }
  for (const other of world.agents) {
    if (!bodiesOverlap(agent, other, x, z)) continue;
    const now = (agent.x - other.x) ** 2 + (agent.z - other.z) ** 2;
    const next = (x - other.x) ** 2 + (z - other.z) ** 2;
    // Already overlapping: a step that opens the gap is allowed.
    if (next > now + 1e-10) continue;
    return false;
  }
  return true;
}

function settle(world: World, agent: Agent): void {
  const x = agent.x;
  const z = agent.z;
  const story = agent.story;
  applyStairStep(agent);
  if ((agent.x !== x || agent.z !== z) && blockedByBody(world, agent, agent.x, agent.z)) {
    agent.x = x;
    agent.z = z;
    agent.story = story;
  }
}

function hitsBody(world: World, agent: Agent, x: number, z: number): boolean {
  const dist = Math.hypot(x - agent.x, z - agent.z);
  const slices = Math.max(1, Math.ceil(dist / 0.08));
  for (let i = 1; i <= slices; i += 1) {
    const t = i / slices;
    if (blockedByBody(world, agent, agent.x + (x - agent.x) * t, agent.z + (z - agent.z) * t)) return true;
  }
  return false;
}

const SLIDE_STEP = 0.08;
/** Turns (radians) tried to step round a person ahead: bear right first, then left. */
const PASS_TURNS = [-0.6, -1.1, -1.5, 0.6, 1.1, 1.5];

function slide(world: World, agent: Agent, dirX: number, dirZ: number, distance: number, pass = false): boolean {
  const tryAt = (x: number, z: number) => {
    if (!stepFree(world, agent, x, z, pass)) return false;
    agent.x = x;
    agent.z = z;
    settle(world, agent);
    return true;
  };
  const steps = Math.max(1, Math.ceil(distance / SLIDE_STEP));
  const sx = (dirX * distance) / steps;
  const sz = (dirZ * distance) / steps;
  // Close the last gap to a wall or a body in halving steps, so the body rests against it.
  const creep = (dx: number, dz: number): boolean => {
    let scale = 0.5;
    for (let h = 0; h < 6; h += 1) {
      if (tryAt(agent.x + dx * scale, agent.z + dz * scale)) return true;
      scale *= 0.5;
    }
    return false;
  };
  let moved = false;
  for (let i = 0; i < steps; i += 1) {
    if (tryAt(agent.x + sx, agent.z + sz)) {
      moved = true;
      continue;
    }
    const alongX = Math.abs(sx) > 0.0001 && tryAt(agent.x + sx, agent.z);
    const alongZ = !alongX && Math.abs(sz) > 0.0001 && tryAt(agent.x, agent.z + sz);
    if (alongX || alongZ) {
      moved = true;
      continue;
    }
    // The straight step clips a jamb or the tip of a stair rail. Shift toward the gap.
    if (pass) {
      const span = Math.hypot(sx, sz) || 1;
      const px = -sz / span;
      const pz = sx / span;
      let shifted = false;
      for (const side of [0.1, -0.1, 0.22, -0.22, 0.36, -0.36]) {
        if (tryAt(agent.x + sx + px * side, agent.z + sz + pz * side)) {
          shifted = true;
          break;
        }
      }
      if (shifted) {
        moved = true;
        continue;
      }
    }
    // A person in the way: step round them, keeping to one side (as two people passing in a
    // doorway both bear the same way), instead of pressing against them until the walk gives up.
    if (pass && blockedByBody(world, agent, agent.x + sx, agent.z + sz)) {
      let around = false;
      for (const turn of PASS_TURNS) {
        const c = Math.cos(turn);
        const s = Math.sin(turn);
        if (tryAt(agent.x + sx * c - sz * s, agent.z + sx * s + sz * c)) {
          around = true;
          break;
        }
      }
      if (around) {
        moved = true;
        continue;
      }
    }
    if (creep(sx, sz) || (Math.abs(sx) > 0.0001 && creep(sx, 0)) || (Math.abs(sz) > 0.0001 && creep(0, sz))) return true;
    break;
  }
  return moved;
}

export function moveAgent(world: World, agent: Agent, dirX: number, dirZ: number, realSeconds: number): void {
  const length = Math.hypot(dirX, dirZ);
  if (length < 1e-5) return;
  const nx = dirX / length;
  const nz = dirZ / length;
  slide(world, agent, nx, nz, WALK_SPEED * realSeconds);
  settle(world, agent);
  agent.yaw = Math.atan2(nx, nz);
}

/** Steps (of the walk's tick) a walker waits for someone to clear the spot a use starts from. */
const MAKE_WAY_WAIT = 60;
/** Steps blocked before a walk looks for a way round, and how many times it may. */
const REPLAN_EVERY = 8;
const MAX_REPLANS = 8;
/** Steps a walk waits behind somebody who does not move before it gives up and says so. */
const BODY_WAIT = 160;

/** The person standing in the way of a step in this direction, if any. */
function bodyAhead(world: World, agent: Agent, nx: number, nz: number): Agent | null {
  for (const probe of [0.12, 0.25, 0.4]) {
    const x = agent.x + nx * probe;
    const z = agent.z + nz * probe;
    const other = world.agents.find((item) => bodiesOverlap(agent, item, x, z));
    if (other) return other;
  }
  return null;
}

/** Who keeps on when two walkers meet head on: the player, then whoever has the earlier id. */
function hasWay(a: Agent, b: Agent): boolean {
  if (a.role !== b.role) return a.role === "player";
  return a.id < b.id;
}

/**
 * A walker meeting another walker who has the right of way steps to one side, out of the line
 * between them, and carries on from there.
 */
function giveWay(blocker: Agent, walker: Agent): void {
  const action = blocker.action;
  if (action?.type !== "go" || action.waypoints.length === 0 || hasWay(blocker, walker)) return;
  if ((action.replans ?? 0) >= MAX_REPLANS * 2) return;
  const story = blocker.story ?? 0;
  const ax = blocker.x - walker.x;
  const az = blocker.z - walker.z;
  const length = Math.max(Math.hypot(ax, az), 1e-6);
  const apart = bodyClearance(blocker.appearance, walker.appearance) + 0.12;
  // Sideways first, then sideways and back, then straight back.
  for (const [side, back] of [[1, 0.2], [-1, 0.2], [1, 0.7], [-1, 0.7], [0, 1]] as const) {
    const sx = (-az / length) * side + (ax / length) * back;
    const sz = (ax / length) * side + (az / length) * back;
    const norm = Math.max(Math.hypot(sx, sz), 1e-6);
    for (const reach of [0.5, 0.75, 1.0]) {
      const cx = blocker.x + (sx / norm) * reach;
      const cz = blocker.z + (sz / norm) * reach;
      if (bodyBlocked(cx, cz, BODY_RADIUS, story)) continue;
      if (Math.hypot(cx - walker.x, cz - walker.z) < apart) continue;
      if (!segmentClear(blocker.x, blocker.z, cx, cz, story)) continue;
      action.waypoints.unshift({ x: cx, z: cz, story });
      action.stuck = 0;
      action.replans = (action.replans ?? 0) + 1;
      return;
    }
  }
}

/**
 * A new way to the end of this leg of the walk, round the people standing near. True when one
 * was found and taken.
 */
function replanAround(world: World, agent: Agent, action: Extract<Agent["action"], { type: "go" }>): boolean {
  const story = agent.story ?? 0;
  const points = action.waypoints;
  if (points.length === 0 || (points[0].story ?? story) !== story) return false;
  let end = 0;
  while (end + 1 < points.length && (points[end + 1].story ?? story) === story) end += 1;
  const goal = points[end];
  const avoid = world.agents
    .filter((other) => other.id !== agent.id && (other.story ?? 0) === story && Math.hypot(other.x - agent.x, other.z - agent.z) < 5)
    .filter((other) => Math.hypot(other.x - goal.x, other.z - goal.z) > 0.3)
    .map((other) => ({ x: other.x, z: other.z, r: bodyClearance(agent.appearance, other.appearance) + 0.05 }));
  const path = roomy(findPath(agent.x, agent.z, goal.x, goal.z, story, avoid), story);
  action.replans = (action.replans ?? 0) + 1;
  if (!path || path.length === 0) return false;
  action.waypoints = smoothWaypoints([...path.map((point) => ({ x: point.x, z: point.z, story: goal.story })), ...points.slice(end + 1)]);
  action.stuck = 0;
  return true;
}

/** The walk cannot go on: it ends where they are, the piece is let go, and the player is told why. */
function giveUp(world: World, agent: Agent, walk: Extract<Action, { type: "go" }>, blocker: Agent | null): void {
  const next = walk.next;
  if (agent.role === "player" && next.type === "use") {
    const object = world.objects.find((item) => item.id === next.objectId);
    const name = object?.label.toLowerCase() ?? "there";
    notify(world, blocker ? `${blocker.name.split(" ")[0]} is in the way of the ${name}` : `Can't find a way to the ${name}`);
  }
  if (agent.role === "player" && next.type === "shift") {
    const site = workSiteById(next.workplaceId);
    notify(world, blocker ? `${blocker.name.split(" ")[0]} is in the way of the ${site?.name ?? "workplace"}` : `Can't find a way to the ${site?.name ?? "workplace"}`);
  }
  if (agent.role === "player" && next.type === "visit") {
    const home = householdById(world, next.hostHouseholdId);
    notify(world, blocker ? `${blocker.name.split(" ")[0]} is in the way` : `Can't find a way to ${home?.name ?? "the house"}`);
  }
  failRoute(world, agent, next, walk);
}

const NOTICES = new WeakMap<World, string[]>();

/** A line for the player (a walk that could not be finished). The HUD shows and clears them. */
export function notify(world: World, text: string): void {
  const list = NOTICES.get(world) ?? [];
  if (!list.includes(text)) list.push(text);
  NOTICES.set(world, list);
}

export function takeNotices(world: World): string[] {
  const list = NOTICES.get(world) ?? [];
  NOTICES.delete(world);
  return list;
}

/**
 * Someone idle or ambling who stands where another person needs to be steps aside: to the
 * nearest spot a body's width clear of that point and of the walker, that they can stand on.
 */
function makeWay(world: World, blocker: Agent, walker: Agent, x: number, z: number): void {
  const channels = blocker.channels ?? ensureChannels(blocker);
  const posture = channels.posture ?? (blocker.action?.type !== "talk" ? blocker.action : null);
  const talking = liveTalk(blocker);
  const free = !posture || (posture.type === "go" && posture.next.type === "idle");
  if (!free || (blocker.queue?.length ?? 0) > 0) return;
  if (posture?.type === "go" && posture.waypoints.length > 0) return;
  // The player is moved only when standing about, never out of a chat they chose.
  if (blocker.role === "player" && (posture || talking)) return;
  const story = blocker.story ?? 0;
  const apart = bodyClearance(blocker.appearance, walker.appearance) + 0.1;
  for (let ring = 1; ring <= 6; ring += 1) {
    const r = apart * (0.8 + ring * 0.2);
    for (let k = 0; k < 12; k += 1) {
      const angle = Math.atan2(blocker.z - z, blocker.x - x) + ((k % 2 ? 1 : -1) * Math.ceil(k / 2) * Math.PI) / 6;
      const cx = x + Math.cos(angle) * r;
      const cz = z + Math.sin(angle) * r;
      if (bodyBlocked(cx, cz, BODY_RADIUS, story)) continue;
      if (Math.hypot(cx - walker.x, cz - walker.z) < apart) continue;
      if (world.agents.some((other) => other !== blocker && other !== walker && (other.story ?? 0) === story && Math.hypot(other.x - cx, other.z - cz) < apart)) continue;
      if (!segmentClear(blocker.x, blocker.z, cx, cz, story)) continue;
      // A chat is attention, so it carries on while they step aside.
      take(blocker, { type: "go", waypoints: [{ x: cx, z: cz, story }], next: { type: "idle" }, stuck: 0 }, true);
      return;
    }
  }
}

/** A seat on the green or at the cafe: sitting there is being out among people. */
function inPublic(world: World, objectId: string): boolean {
  const object = world.objects.find((item) => item.id === objectId);
  return Boolean(object && !object.chunkId.endsWith("-house"));
}


/** The person holding a call on this phone, if one is (past the pick-up). */
function callerOn(world: World, objectId: string): Agent | null {
  return world.agents.find((agent) => agent.action?.type === "use" && agent.action.clip === "call" && agent.action.objectId === objectId && agent.action.stage === "hold") ?? null;
}

/** True while someone is walking over to answer this phone. */
function answererComing(world: World, objectId: string): boolean {
  return world.agents.some((agent) => agent.action?.type === "go" && agent.action.next.type === "use" && agent.action.next.clip === "answer" && agent.action.next.objectId === objectId);
}

/** Turned to the caller, the answerer plays the short answer where they stand. */
function playAnswer(partner: Agent, caller: Agent, objectId: string): void {
  partner.yaw = Math.atan2(caller.x - partner.x, caller.z - partner.z);
  take(partner, {
    type: "use",
    objectId,
    verb: "sit",
    clip: "answer",
    remaining: 4,
    stage: "enter",
    stageTime: 0,
    label: "Answer",
  });
}

/** Free to answer: standing about, ambling or chatting, not asleep or at something, nothing listed. */
function freeToAnswer(world: World, other: Agent, caller: Agent): boolean {
  const withCaller = other.householdId === caller.householdId || isGuest(world, other.id, caller.householdId);
  if (other.id === caller.id || !withCaller || other.role === "player") return false;
  if ((other.story ?? 0) !== (caller.story ?? 0)) return false;
  const running = runningActivities(other);
  const free = running.every((action) => action.type === "talk" || (action.type === "go" && action.next.type === "idle"));
  return free && (other.queue?.length ?? 0) === 0;
}

/**
 * Someone else in the house answers. One standing by plays the short answer where they are; if
 * nobody is, the nearest free member of the household in the same house walks over to the caller
 * and answers there. The player, who decides for themselves, is never drafted. No bond or talk
 * bookkeeping.
 */
function beginAnswer(world: World, caller: Agent, objectId: string): void {
  let partner: Agent | null = null;
  let best = ANSWER_REACH;
  for (const other of world.agents) {
    if (!freeToAnswer(world, other, caller)) continue;
    const distance = Math.hypot(other.x - caller.x, other.z - caller.z);
    if (distance >= best) continue;
    partner = other;
    best = distance;
  }
  if (partner) {
    releaseObject(world, partner);
    // A chat they were in ends for the other person too.
    leaveTalk(world, partner);
    playAnswer(partner, caller, objectId);
    return;
  }
  const home = insideClosedHouse(caller.x, caller.z)?.id ?? null;
  if (!home) return;
  let walker: Agent | null = null;
  let nearest = Infinity;
  for (const other of world.agents) {
    if (!freeToAnswer(world, other, caller) || insideClosedHouse(other.x, other.z)?.id !== home) continue;
    const distance = Math.hypot(other.x - caller.x, other.z - caller.z);
    if (distance < nearest) {
      walker = other;
      nearest = distance;
    }
  }
  if (!walker) return;
  const spot = answerSpot(world, caller, walker);
  if (!spot) return;
  leaveTalk(world, walker);
  releaseObject(world, walker);
  go(world, walker, spot.x, spot.z, { type: "use", objectId, verb: "sit", clip: "answer", hold: 4, label: "Answer" }, null, caller.story ?? 0);
}

/** A clear spot a step from the caller, on the answerer's side where there is room. */
function answerSpot(world: World, caller: Agent, walker: Agent): { x: number; z: number } | null {
  const story = caller.story ?? 0;
  const toward = Math.atan2(walker.x - caller.x, walker.z - caller.z);
  for (const turn of [0, 0.5, -0.5, 1, -1, 1.6, -1.6, 2.3, -2.3, Math.PI]) {
    for (const reach of [1.05, 1.3]) {
      const x = caller.x + Math.sin(toward + turn) * reach;
      const z = caller.z + Math.cos(toward + turn) * reach;
      if (bodyBlocked(x, z, BODY_RADIUS, story)) continue;
      if (world.agents.some((other) => other !== walker && other !== caller && (other.story ?? 0) === story && Math.hypot(other.x - x, other.z - z) < 0.7)) continue;
      return { x, z };
    }
  }
  return null;
}

function endAnswers(world: World, objectId: string): void {
  for (const other of world.agents) {
    const action = other.action;
    const answering = action?.type === "use" && action.clip === "answer" && action.objectId === objectId;
    // One still on the way over to answer stops where they are.
    const coming = action?.type === "go" && action.next.type === "use" && action.next.clip === "answer" && action.next.objectId === objectId;
    if (answering || coming) {
      commit(world, other, action, null);
      promoteQueue(world, other);
    }
  }
}

/** How near the caller someone must stand to be the one who answers. */
const ANSWER_REACH = 2.2;

/**
 * After a cook: the meal goes on the list first, at the nearest free table in the same house or
 * yard (the dining table for a meal off the grill), so cooking feeds the cook.
 */
function serveMeal(world: World, agent: Agent, cookedAt: string): void {
  const stove = world.objects.find((item) => item.id === cookedAt);
  if (!stove) return;
  let best: { object: SimObject; offer: ObjectOffer; distance: number } | null = null;
  for (const object of world.objects) {
    if (object.chunkId !== stove.chunkId || object.unreachable || reservedBy(world, object.id, agent.id)) continue;
    const offer = offersFor(object).find((item) => item.verb === "eat" && item.clip === "eat");
    if (!offer || object.servings !== null) continue;
    const distance = Math.hypot(object.x - stove.x, object.z - stove.z) + Math.abs((object.story ?? 0) - (stove.story ?? 0)) * 20;
    if (!best || distance < best.distance) best = { object, offer, distance };
  }
  if (!best || alreadyListed(world, agent, best.object.id)) return;
  agent.queue = [{ ...toQueued(best.object, best.offer), label: "Eat the meal" }, ...(agent.queue ?? [])];
}

function finishUse(world: World, agent: Agent, verb: "sleep" | "eat" | "work" | "sit", objectId: string, clip: string, label?: string): void {
  const object = world.objects.find((item) => item.id === objectId);
  if (clip === "call") endAnswers(world, objectId);
  const finished = runningActivities(agent).find((action) => action.type === "use" && action.objectId === objectId && action.verb === verb);
  if (clip === "answer") {
    commit(world, agent, finished ?? null, null);
    promoteQueue(world, agent);
    return;
  }
  noteUsed(world, agent, objectId);
  const kind = finishedKind(verb, clip);
  const gain = useGain(verb, clip);
  const also: string[] = [];
  if ((gain.comfort ?? 0) >= 0.3) also.push("comfort");
  if ((gain.fun ?? 0) >= 1.4 && kind !== "fun") also.push("fun");
  noteFinished(agent, kind, also);
  const at = object?.id;
  if (clip === "call") remember(world, agent, `Called on the ${object?.label ?? "phone"}`, { place: at, weight: 30, slant: 0.15 });
  else if (clip === "listen") remember(world, agent, "Listened to music", { place: at, weight: 22, slant: 0.25 });
  else if (clip === "read") remember(world, agent, "Read a book", { place: at, weight: 26, slant: 0.2 });
  else if (clip === "snack") remember(world, agent, `Took food from ${object?.label ?? "the fridge"}`, { place: at, weight: 18, slant: 0.1 });
  else if (verb === "eat") remember(world, agent, `Ate from ${object?.label ?? "the kitchen"}`, { place: at, weight: 24, slant: 0.1 });
  else if (verb === "sleep") {
    remember(world, agent, clip === "nap" || label === "Nap" ? "Napped" : "Slept", { place: at, weight: 20, slant: 0.15 });
    changeInto(world, agent, "everyday", "wake");
  }
  else if (verb === "work") remember(world, agent, label ?? "Worked at the desk", { place: at, weight: 28, slant: 0.05 });
  else if (clip === "work") remember(world, agent, "Played on the computer", { place: at, weight: 22, slant: 0.3 });
  else if (verb === "sit" && object && fixtureOf(object) === "television") remember(world, agent, "Watched the television", { place: at, weight: 18, slant: 0.2 });
  else if (verb === "sit") remember(world, agent, `Sat at ${object?.label ?? "a seat"}`, { place: at, weight: 14, slant: 0.05 });
  commit(world, agent, finished ?? null, null);
  promoteQueue(world, agent);
}

function finishTalk(world: World, agent: Agent, partnerId: string): void {
  const group = sharedGroup(world, agent.id, partnerId) ?? groupOf(world, agent.id);
  if (group) {
    settleGroup(world, group.id);
    return;
  }
  const partner = world.agents.find((item) => item.id === partnerId);
  const affinity = shiftAffinity(world, agent.id, partnerId, 7);
  noteMeeting(world, agent.id, partnerId);
  agent.socialCooldown = 8;
  const talk = liveTalk(agent);
  commit(world, agent, talk, null);
  if (partner) {
    partner.socialCooldown = 8;
    const partnerTalk = liveTalk(partner);
    if (partnerTalk && partnerTalk.partnerId === agent.id) commit(world, partner, partnerTalk, null);
    const names = [agent.id, partner.id];
    const where = placeOf(agent);
    const warm = agent.traits.sociability >= 0.5;
    remember(world, agent, warm ? `Enjoyed talking with ${partner.name.split(" ")[0]}` : `Talked with ${partner.name.split(" ")[0]}`, {
      participants: names,
      place: where,
      weight: 28 + agent.traits.sociability * 34,
      slant: (agent.traits.sociability - 0.4) * (affinity >= 40 ? 1 : 0.25),
    });
    const partnerWarm = partner.traits.sociability >= 0.55;
    remember(world, partner, partnerWarm ? `Glad to see ${agent.name.split(" ")[0]}` : `${agent.name.split(" ")[0]} kept me talking`, {
      participants: names,
      place: placeOf(partner, where),
      weight: 22 + partner.traits.sociability * 28,
      slant: (partner.traits.sociability - 0.72) * (affinity >= 55 ? 0.85 : -0.55),
    });
    noteFinished(agent, "seek");
    noteFinished(partner, "seek");
    if (affinity >= 55) {
      remember(world, agent, `Feeling closer to ${partner.name.split(" ")[0]}`, {
        participants: names,
        place: where,
        weight: 40,
        slant: 0.7,
      });
    }
    // Whatever either of them asked for during the chat starts now.
    promoteQueue(world, partner);
  }
  promoteQueue(world, agent);
}

const SHIFTED = new WeakMap<Agent, number>();

function headingTo(agent: Agent, x: number, z: number): boolean {
  const action = agent.action;
  if (action?.type !== "go") return false;
  const last = action.waypoints[action.waypoints.length - 1];
  return Boolean(last && Math.hypot(last.x - x, last.z - z) < 0.8);
}

/** Walk people onto the ring they share. Seated and eating members stay where they are. */
export function applyGroupShift(world: World): void {
  for (const move of conversationMoves(world)) {
    const agent = world.agents.find((item) => item.id === move.agentId);
    if (!agent || move.hold || agent.role === "player") continue;
    if (agent.action?.type === "use" || agent.action?.type === "shift") continue;
    if (agent.action?.type === "go" && agent.action.next.type === "use") continue;
    const partner = world.agents.find((item) => item.id === move.partnerId);
    const group = groupOf(world, agent.id);
    // Two people talk where they meet. The ring opens when someone joins or they walk together.
    if (group && group.memberIds.length < 3 && group.mode !== "walk") {
      if (partner && (agent.channels?.attention?.type === "talk" || agent.action?.type === "talk")) {
        agent.yaw = Math.atan2(partner.x - agent.x, partner.z - agent.z);
      }
      continue;
    }
    const talking = agent.channels?.attention?.type === "talk";
    if (talking && partner && Math.hypot(agent.x - partner.x, agent.z - partner.z) < 1.8) {
      agent.yaw = Math.atan2(partner.x - agent.x, partner.z - agent.z);
      continue;
    }
    const gap = Math.hypot(agent.x - move.x, agent.z - move.z);
    if (gap < 0.45 || (agent.action?.type === "talk" && gap < 1.15 && SHIFTED.get(agent) === move.revision)) {
      if (agent.action?.type !== "go") agent.yaw = move.yaw;
      continue;
    }
    if (SHIFTED.get(agent) === move.revision && headingTo(agent, move.x, move.z)) continue;
    const crowded = world.agents.some(
      (other) => other.id !== agent.id && (other.story ?? 0) === move.story && Math.hypot(other.x - move.x, other.z - move.z) < 0.9,
    );
    if (crowded) continue;
    SHIFTED.set(agent, move.revision);
    go(world, agent, move.x, move.z, { type: "talk", partnerId: move.partnerId }, null, move.story);
  }
}

/** Ask someone. They accept, refuse, or change the offer. The line is for the player. */
export function offerSocial(world: World, actor: Agent, targetId: string, offerId: string): string {
  const target = world.agents.find((agent) => agent.id === targetId);
  if (!target || target.id === actor.id) return "They aren't here";
  const result = performSocial(world, actor, target, offerId);
  if (result.refused) {
    actor.socialCooldown = 30;
    for (const action of runningActivities(actor)) {
      if (action.type === "talk" || (action.type === "go" && action.next.type === "talk")) commit(world, actor, action, null);
    }
    promoteQueue(world, actor);
  }
  for (const id of result.releaseIds) {
    const person = world.agents.find((agent) => agent.id === id);
    if (!person) continue;
    for (const action of [...runningActivities(person)]) {
      if (action.type === "use") commit(world, person, action, null);
    }
    releaseObject(world, person);
  }
  for (const move of result.moves) {
    const person = world.agents.find((agent) => agent.id === move.agentId);
    if (!person || (person.role === "player" && person.id !== actor.id)) continue;
    if (move.kind === "talk") {
      take(person, { type: "talk", partnerId: move.partnerId, remaining: move.minutes });
      const face = world.agents.find((agent) => agent.id === move.partnerId);
      if (face) person.yaw = Math.atan2(face.x - person.x, face.z - person.z);
    } else if (move.arrive === "idle") {
      go(world, person, move.x, move.z, { type: "idle" }, null, move.story);
    } else {
      go(world, person, move.x, move.z, { type: "talk", partnerId: move.partnerId }, null, move.story);
    }
  }
  if (result.tell && result.line) notify(world, result.line);
  return result.line;
}

function settleGroup(world: World, groupId: string): void {
  const closed = closeGroup(world, groupId);
  if (!closed) return;
  const names = new Map(world.agents.map((agent) => [agent.id, agent.name.split(" ")[0]]));
  for (const pair of closed.pairs) {
    if (pair.delta !== 0) shiftAffinity(world, pair.a, pair.b, pair.delta);
    if (pair.pleasant) noteMeeting(world, pair.a, pair.b);
  }
  for (const id of closed.memberIds) {
    const person = world.agents.find((agent) => agent.id === id);
    if (!person) continue;
    const others = closed.memberIds.filter((item) => item !== id).map((item) => names.get(item) ?? "them");
    const withWhom = others.join(" and ");
    const talk = liveTalk(person);
    if (talk) {
      commit(world, person, talk, null);
      promoteQueue(world, person);
    }
    person.socialCooldown = Math.max(person.socialCooldown, 8);
    if (closed.tone === "fight") remember(world, person, `Had it out with ${withWhom}`);
    else {
      remember(world, person, `Talked with ${withWhom}`);
      const pair = closed.pairs.find((item) => item.a === id || item.b === id);
      const otherId = pair ? (pair.a === id ? pair.b : pair.a) : "";
      if (pair && pair.delta > 0 && otherId && affinityBetween(world, id, otherId) >= 55) {
        remember(world, person, `Feeling closer to ${withWhom}`);
      }
    }
  }
}

/** Close conversations whose own timer ran out (a shared meal, with nobody on a talk timer). */
export function finishSocial(world: World, groupId: string): void {
  settleGroup(world, groupId);
}

/**
 * End a chat this person is in, for the other person too, without throwing away anything
 * either of them has waiting: each sets off on their own list.
 */
/**
 * End this person's own side of a chat through `commit`, so the talk leaves its channel and a
 * paused sit or meal comes back (or lets its piece go). Setting `agent.action` by hand did not.
 */
export function endTalk(world: World, agent: Agent): void {
  const talk = liveTalk(agent);
  if (!talk) return;
  commit(world, agent, talk, null);
  promoteQueue(world, agent);
}

export function leaveTalk(world: World, agent: Agent): void {
  dropMember(world, agent.id);
  const talk = liveTalk(agent);
  if (!talk) return;
  commit(world, agent, talk, null);
  const other = world.agents.find((item) => item.id === talk.partnerId);
  const otherTalk = other ? liveTalk(other) : null;
  if (other && otherTalk && otherTalk.partnerId === agent.id) {
    commit(world, other, otherTalk, null);
    other.socialCooldown = Math.max(other.socialCooldown, 8);
    promoteQueue(world, other);
  }
}

export function progressAction(world: World, agent: Agent, realSeconds: number, simMinutes: number): void {
  if ((agent.queue?.length ?? 0) > 0) promoteQueue(world, agent, true);
  if (!agent.action && !agent.channels) return;
  ensureChannels(agent);
  for (const id of ["posture", "hands", "attention"] as const) {
    const action = agent.channels?.[id];
    if (!action) continue;
    progressOne(world, agent, action, realSeconds, simMinutes);
  }
  if (agent.channels) mirror(agent);
}

function progressOne(world: World, agent: Agent, action: Action, realSeconds: number, simMinutes: number): void {
  if (agent.channels && agent.channels[channelOf(action)] !== action) return;
  if (action.type === "go") {
    const target = action.waypoints[0];
    if (!target) {
      const next = action.next;
      startFollowup(world, agent, next, action);
      return;
    }
    const dx = target.x - agent.x;
    const dz = target.z - agent.z;
    const distance = Math.hypot(dx, dz);
    // The watchdog: a walk that has not got closer (a step passed, or 10 cm nearer the next) for
    // WALK_PATIENCE seconds is given up. Rocking back and forth at a corner reset the stuck count
    // every other step, and a resident starved walking at a piece they could never reach.
    const left = action.waypoints.length;
    if (action.bestLeft === undefined || left < action.bestLeft || distance < (action.best ?? Infinity) - 0.1) {
      action.best = distance;
      action.bestLeft = left;
      action.idle = 0;
    } else {
      action.idle = (action.idle ?? 0) + realSeconds;
      if (action.idle > WALK_PATIENCE) {
        giveUp(world, agent, action, null);
        return;
      }
    }
    let speedScale = 1;
    // The player turns toward the next step before striding out, and eases to a stop at the end.
    if (agent.role === "player" && distance > 1e-5) {
      const heading = Math.atan2(dx, dz);
      const delta = wrapAngle(heading - agent.yaw);
      const turn = Math.min(Math.abs(delta), 5.5 * realSeconds);
      if (delta !== 0) agent.yaw += Math.sign(delta) * turn;
      const align = Math.cos(delta);
      speedScale = align > 0.9 ? 1 : align > 0.4 ? 0.42 : 0.1;
      let remain = distance;
      for (let i = 1; i < action.waypoints.length; i += 1) {
        const from = action.waypoints[i - 1];
        const toward = action.waypoints[i];
        remain += Math.hypot(toward.x - from.x, toward.z - from.z);
      }
      speedScale *= Math.min(1, Math.max(0.32, remain / 0.9));
    }
    const step = WALK_SPEED * realSeconds * speedScale;
    const occupied = blockedByBody(world, agent, target.x, target.z);
    const arriveStory = target.story ?? agent.story ?? 0;
    if (distance <= Math.max(0.12, step) && !hitsBody(world, agent, target.x, target.z) && gapFits(target.x, target.z, arriveStory)) {
      agent.x = target.x;
      agent.z = target.z;
      if (target.story !== undefined) agent.story = target.story;
      settle(world, agent);
      action.waypoints.shift();
      action.stuck = 0;
      if (action.waypoints.length === 0) startFollowup(world, agent, action.next, action);
      return;
    }
    slide(world, agent, dx / Math.max(distance, 1e-6), dz / Math.max(distance, 1e-6), Math.min(step, distance), true);
    const closer = Math.hypot(target.x - agent.x, target.z - agent.z) < distance - 1e-4;
    if (agent.role !== "player") agent.yaw = Math.atan2(dx, dz);
    // Meeting someone is standing against them, not stepping into their body.
    if (action.next.type === "talk") {
      const partnerId = action.next.partnerId;
      const partner = world.agents.find((item) => item.id === partnerId);
      if (partner && touchingBody(agent, partner)) {
        action.waypoints = [];
        startFollowup(world, agent, action.next, action);
        return;
      }
    }
    // A body already on the last step of a use keeps the spot. Shuffling closer does not reset the wait.
    if (occupied && action.waypoints.length === 1 && action.next.type === "use") {
      const blocker = world.agents.find((other) => bodiesOverlap(agent, other, target.x, target.z)) ?? null;
      if (action.stuck < MAKE_WAY_WAIT) {
        action.stuck += 1;
        if (blocker) makeWay(world, blocker, agent, target.x, target.z);
        return;
      }
      giveUp(world, agent, action, blocker);
      return;
    }
    if (!closer && occupied) {
      // Someone is standing on the spot this use starts from: they are asked to make way.
      // If they stay, the walk ends where it is and the piece is free. The use does not start in their place.
      const last = action.waypoints.length === 1 && action.next.type === "use";
      const blocker = world.agents.find((other) => bodiesOverlap(agent, other, target.x, target.z)) ?? null;
      if (last && action.stuck < MAKE_WAY_WAIT) {
        action.stuck += 1;
        if (blocker) makeWay(world, blocker, agent, target.x, target.z);
        return;
      }
      if (last) {
        giveUp(world, agent, action, blocker);
        return;
      }
      action.waypoints.shift();
      action.stuck = 0;
      if (action.waypoints.length === 0) startFollowup(world, agent, action.next, action);
      return;
    }
    if (!closer) {
      action.stuck += 1;
      const blocker = bodyAhead(world, agent, dx / Math.max(distance, 1e-6), dz / Math.max(distance, 1e-6));
      if (blocker) {
        // Someone in the way: an idle or ambling person steps aside, a walker coming the other
        // way gives way to whoever has the right of way; meanwhile this walk waits a moment, then
        // looks for a way round them.
        makeWay(world, blocker, agent, agent.x + dx * 0.5, agent.z + dz * 0.5);
        giveWay(blocker, agent);
        if (action.stuck % REPLAN_EVERY === 0 && (action.replans ?? 0) < MAX_REPLANS && replanAround(world, agent, action)) return;
        if (action.stuck > BODY_WAIT) giveUp(world, agent, action, blocker);
        return;
      }
      if (action.stuck === REPLAN_EVERY && (action.replans ?? 0) < MAX_REPLANS && replanAround(world, agent, action)) return;
      if (action.stuck > 2 * REPLAN_EVERY) {
        // A corner the grid cut too fine: let it go and carry on to the next one, unless it was
        // the last, in which case the walk ends where it can (and the player is told).
        // Dropping it must not cut a straight line through a wall or a piece.
        const upcoming = action.waypoints[1];
        const here = agent.story ?? 0;
        if (
          upcoming &&
          (upcoming.story ?? here) === here &&
          !segmentClear(agent.x, agent.z, upcoming.x, upcoming.z, here, 0.3)
        ) {
          if ((action.replans ?? 0) < MAX_REPLANS && replanAround(world, agent, action)) return;
          giveUp(world, agent, action, null);
          return;
        }
        action.waypoints.shift();
        action.stuck = 0;
        if (action.waypoints.length === 0) {
          if (action.next.type === "use" && Math.hypot(target.x - agent.x, target.z - agent.z) < 0.6) startFollowup(world, agent, action.next, action);
          else giveUp(world, agent, action, null);
        }
      }
    } else {
      action.stuck = 0;
    }
    return;
  }
  if (action.type === "ride") {
    const target = action.waypoints[0];
    if (!target) {
      const aim = action.aim;
      const goal = alightAt(agent, aim);
      commit(world, agent, action, null);
      if (goal) go(world, agent, goal.x, goal.z, { type: "arrive", aim, by: "ride" });
      return;
    }
    const dx = target.x - agent.x;
    const dz = target.z - agent.z;
    const distance = Math.hypot(dx, dz);
    const step = RIDE_SPEED * realSeconds;
    const arrive = distance <= Math.max(0.08, step);
    const nextX = arrive ? target.x : agent.x + (dx / Math.max(distance, 1e-6)) * step;
    const nextZ = arrive ? target.z : agent.z + (dz / Math.max(distance, 1e-6)) * step;
    // A carriage does not set a rider down inside someone walking the street. Blocked for long (someone
    // standing on the stop, another carriage stopped behind them), the rider gets down and walks on.
    if (blockedByBody(world, agent, nextX, nextZ)) {
      action.stuck = (action.stuck ?? 0) + realSeconds;
      if (action.stuck > RIDE_GIVE_UP) {
        const aim = action.aim;
        const goal = alightAt(agent, aim);
        commit(world, agent, action, null);
        if (goal) go(world, agent, goal.x, goal.z, { type: "arrive", aim, by: "ride" });
      }
      return;
    }
    action.stuck = 0;
    agent.x = nextX;
    agent.z = nextZ;
    if (arrive) action.waypoints.shift();
    if (distance > 1e-4) agent.yaw = Math.atan2(dx, dz);
    agent.story = 0;
    return;
  }
  if (action.type === "shift") {
    const site = workSiteById(action.workplaceId);
    const open = site ? careerWindowOpen(world.clock.minute, site.careerId) : false;
    if (!open && agent.role !== "player") {
      cancelAction(world, agent);
      return;
    }
    const paid = accrueShift(world, agent, simMinutes);
    if (paid > 0) {
      const site = workSiteById(action.workplaceId);
      remember(world, agent, `Earned ${paid} marks at the ${site?.name ?? "workplace"}`, {
        place: site?.id ?? agent.homeChunkId,
        weight: 22,
        slant: 0.2,
      });
    }
    return;
  }
  if (action.type === "use") {
    const clip = action.clip ?? clipFor(action.verb);
    const stage = action.stage ?? "hold";
    if (stage === "enter") {
      action.stage = "enter";
      action.stageTime = (action.stageTime ?? 0) + realSeconds;
      if (action.stageTime >= ENTER_SECONDS[clip]) {
        action.stage = "hold";
        action.stageTime = 0;
        if (clip === "call") beginAnswer(world, agent, action.objectId);
      }
      return;
    }
    if (stage === "exit") {
      action.stageTime = (action.stageTime ?? 0) + realSeconds;
      if (action.stageTime >= EXIT_SECONDS[clip]) finishUse(world, agent, action.verb, action.objectId, clip, action.label);
      return;
    }
    applyUseNeeds(agent, action.verb, clip, simMinutes, inPublic(world, action.objectId));
    action.remaining -= simMinutes;
    // A call someone is on their way over to answer rings on until they get there.
    if (clip === "call" && action.remaining < 1 && answererComing(world, action.objectId)) action.remaining = 1;
    const rested = action.verb === "sleep" && action.untilRested !== false && agent.needs.energy >= 96;
    const fed = action.verb === "eat" && agent.needs.hunger >= 96;
    if (action.remaining <= 0 || rested || fed) {
      action.stage = "exit";
      action.stageTime = 0;
      const piece = world.objects.find((item) => item.id === action.objectId);
      // Food from a fridge or a counter stays in the hands. Eating it is the next action.
      if (clip === "snack") {
        if (piece && piece.servings !== null && piece.servings > 0) piece.servings -= 1;
        agent.carried = { kind: "food", from: "fridge" };
        // Eat where they took it. A trip to the table is for a meal cooked at the counter.
        if (agent.needs.hunger < 96) {
          agent.queue = [
            { objectId: action.objectId, verb: "eat", clip: "eat", label: "Eat", hold: 4 },
            ...(agent.queue ?? []),
          ];
        }
      }
      if (clip === "cook" && action.remaining <= 0) {
        if (piece && fixtureOf(piece) === "counter") agent.carried = { kind: "food", from: "counter" };
        serveMeal(world, agent, action.objectId);
      }
      // A meal, or a dish just used, leaves that dish dirty until it is washed.
      if (clip === "eat" || clip === "dish") agent.carried = { kind: "dish", dirty: true };
      if (clip === "rinse" && agent.carried?.kind === "dish") delete agent.carried;
    }
    return;
  }
  agent.needs.social = Math.min(100, agent.needs.social + 1.6 * simMinutes);
  const partner = world.agents.find((item) => item.id === action.partnerId);
  if (partner) agent.yaw = Math.atan2(partner.x - agent.x, partner.z - agent.z);
  action.remaining -= simMinutes;
  if (action.remaining <= 0) {
    const partnerTalking = partner ? liveTalk(partner)?.partnerId === agent.id : false;
    if (!partnerTalking || agent.id < (partner?.id ?? agent.id)) finishTalk(world, agent, action.partnerId);
    else {
      commit(world, agent, action, null);
      promoteQueue(world, agent);
    }
  }
}

/**
 * How the player spends a workplace's day. Follow and assign step up to the station
 * (walking there first when they are not already at it). Alone and watch leave the
 * shift, and the place keeps the board.
 */
export function attendWork(world: World, agent: Agent, workplaceId: string, attendance: Attendance): void {
  markAttendance(world, workplaceId, attendance);
  const site = workSiteById(workplaceId);
  if (!site) return;
  const onThis = agent.action?.type === "shift" && agent.action.workplaceId === workplaceId;
  const walkingThere = agent.action?.type === "go" && agent.action.next.type === "shift" && agent.action.next.workplaceId === workplaceId;
  if (attendance === "watch" || attendance === "alone") {
    if (onThis || walkingThere) cancelAction(world, agent);
    return;
  }
  const near = Math.hypot(agent.x - site.useX, agent.z - site.useZ) <= WORK_REACH;
  if (near) {
    beginShift(agent, workplaceId, world);
    return;
  }
  if (walkingThere) return;
  cancelAction(world, agent);
  go(world, agent, site.useX, site.useZ, { type: "shift", workplaceId });
}

/** Attendance, a skipped routine, or a choice. Leaving the stall steps the player off it. */
export function performDuty(world: World, agent: Agent, order: DutyOrder): void {
  if (order.kind === "attend") {
    attendWork(world, agent, order.workplaceId, order.attendance);
    return;
  }
  applyDuty(world, order);
  if (order.kind === "choose" && order.choiceId === "leave" && agent.action?.type === "shift" && agent.action.workplaceId === order.workplaceId) {
    cancelAction(world, agent);
  }
}

export function startPlayerUse(world: World): void {
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) return;
  let bestDist = WORK_REACH;
  let best: { kind: "object"; id: string } | { kind: "agent"; id: string } | { kind: "shift"; id: string } | { kind: "visit"; id: string } | null = null;
  const ownJob = LANE_JOBS.find((job) => job.characterId === player.id);
  const door = nearestHostDoor(world, player, WORK_REACH);
  if (door) {
    bestDist = Math.hypot(door.x - player.x, door.z - player.z);
    best = { kind: "visit", id: door.householdId };
  }
  const site = nearestWorkSite(player.x, player.z, WORK_REACH);
  // A shut counter turns you away, including one that is not your own job.
  if (site && counterWorkplaceShut(world, site.id)) {
    cancelAction(world, player);
    turnFromCounter(world, player, null, site.doorX ?? player.x, 1.7, site.id);
    return;
  }
  if (site && ownJob && site.id === ownJob.workplaceId) {
    bestDist = Math.hypot(site.useX - player.x, site.useZ - player.z);
    best = { kind: "shift", id: site.id };
  }
  const story = player.story ?? 0;
  for (const object of world.objects) {
    if (object.id.includes("address-") || (object.story ?? 0) !== story || offersFor(object).length === 0) continue;
    const d = Math.hypot(object.useX - player.x, object.useZ - player.z);
    const dCenter = Math.hypot(object.x - player.x, object.z - player.z);
    const near = Math.min(d, dCenter);
    if (near < bestDist) {
      bestDist = near;
      best = { kind: "object", id: object.id };
    }
  }
  for (const other of world.agents) {
    if (other.id === player.id || (other.story ?? 0) !== story) continue;
    const d = Math.hypot(other.x - player.x, other.z - player.z);
    if (d < bestDist) {
      bestDist = d;
      best = { kind: "agent", id: other.id };
    }
  }
  // At something already: E gets up from it with its own get-up, as Stop does.
  if (player.action?.type === "use" && player.action.clip !== "answer") {
    stopAction(world, player);
    return;
  }
  if (!best) return;
  if (best.kind === "shift" && counterWorkplaceShut(world, best.id)) {
    const site = workSiteById(best.id);
    cancelAction(world, player);
    turnFromCounter(world, player, null, site?.doorX ?? player.x, 1.7, best.id);
    return;
  }
  cancelAction(world, player);
  if (best.kind === "shift") {
    markAttendance(world, best.id, "follow");
    beginShift(player, best.id, world);
    return;
  }
  if (best.kind === "visit") {
    beginIntent(world, player, { type: "visit", hostHouseholdId: best.id });
    return;
  }
  if (best.kind === "agent") {
    beginIntent(world, player, { type: "seek", partnerId: best.id });
    return;
  }
  const object = world.objects.find((item) => item.id === best.id);
  const offer = object ? offersFor(object)[0] : undefined;
  if (!object || !offer) return;
  queueUse(world, player, object.id, offer.id);
}

