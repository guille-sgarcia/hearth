import { CAREERS } from "../economy/catalog.ts";
import { STRUCTURES } from "./layout";
import { LANE_Z, routeTo, type Point } from "./street-map";
import type { Agent, CommuteAim, World } from "./types";
import { insideWorkplace, WORK_SITES, type WorkSite } from "./workplaces";

/** A hop this short is a walk, in the rain and when they are late. */
export const WALK_ALWAYS = 8;
/** Rain, a storm, or running late: walk only while the trip stays this close. */
export const WALK_WHEN_PRESSED = 16;
/** Clear street and still on time: walk up to this far, then ride. */
export const WALK_WHEN_FAIR = 42;

/** How early someone may leave so a long trip can still meet the bell. */
export const COMMUTE_LEAD_MINUTES = 20;
/** Minutes past the start of the shift before the trip counts as late. */
export const LATE_AFTER_MINUTES = 6;

export type CommuteMode = "walk" | "ride";

export type CommuteChoice = {
  meters: number;
  /** Rain or storm on the street. */
  wet: boolean;
  /** The shift has started and they are not there yet. */
  late: boolean;
};

/**
 * Walk or ride between home and a Cinder Lane workplace.
 * A short hop is always walked. A long clear trip is a ride.
 * Rain, a storm, or being late turns a middle distance into a ride too.
 */
export function chooseCommute(choice: CommuteChoice): CommuteMode {
  const meters = Math.max(0, choice.meters);
  if (!(meters > WALK_ALWAYS)) return "walk";
  if (choice.wet || choice.late) return meters > WALK_WHEN_PRESSED ? "ride" : "walk";
  return meters > WALK_WHEN_FAIR ? "ride" : "walk";
}

function mix(n: number): number {
  let x = n >>> 0;
  x = Math.imul(x ^ (x >>> 16), 0x7feb352d);
  x = Math.imul(x ^ (x >>> 15), 0x846ca68b);
  return (x ^ (x >>> 16)) >>> 0;
}

/**
 * True when the street is rain or storm for this seed, day, and three-hour block.
 * The bands are the neighborhood weather roll (clear, cloudy, rain, storm, fog).
 * This only answers the commute. It does not draw the sky or replace that weather.
 */
export function laneIsWet(seed: number, day: number, minute: number): boolean {
  const clock = ((minute % 1440) + 1440) % 1440;
  const band = Math.floor(clock / 60 / 3);
  const roll = mix((Math.floor(seed) * 1315423911) ^ (Math.floor(day) * 2654435761) ^ (band * 97531)) % 100;
  return (roll >= 64 && roll < 82) || roll >= 92;
}

export type LaneJob = {
  site: WorkSite;
  /** Minute of the day the shift opens. */
  start: number;
  /** Minute of the day the shift closes. */
  end: number;
};

/** The resident's Cinder Lane workplace, from the job they already hold. */
export function laneJob(world: World, agent: Agent): LaneJob | null {
  if (agent.role === "player") return null;
  const households = world.economy?.households ?? [];
  for (const household of households) {
    const job = household.employments.find((item) => item.characterId === agent.id);
    if (!job) continue;
    const site = WORK_SITES.find((item) => item.careerId === job.careerId);
    const career = CAREERS.find((item) => item.id === job.careerId);
    if (!site || !career) return null;
    return { site, start: career.shiftStartSeconds / 60, end: career.shiftEndSeconds / 60 };
  }
  return null;
}

function houseOf(agent: Agent) {
  return STRUCTURES.find((item) => item.id === agent.homeChunkId && item.kind === "house" && item.doorX !== null);
}

/** Just inside the front door. */
export function homeDoor(agent: Agent): Point {
  const home = houseOf(agent);
  if (!home || home.doorX === null) return { x: agent.x, z: agent.z };
  const south = home.minZ >= 0;
  return { x: home.doorX, z: south ? home.minZ + 0.75 : home.maxZ - 0.75 };
}

export function atHome(agent: Agent): boolean {
  const home = houseOf(agent);
  if (!home) return false;
  return agent.x > home.minX && agent.x < home.maxX && agent.z > home.minZ && agent.z < home.maxZ;
}

export function atWorkplace(agent: Agent, site: WorkSite): boolean {
  if (insideWorkplace(agent.x, agent.z)?.id === site.id) return true;
  return Math.hypot(agent.x - site.useX, agent.z - site.useZ) < 1.6;
}

/** Where the walk ends: the station, or the front door. */
export function alightAt(agent: Agent, aim: CommuteAim): Point | null {
  if (aim.place === "home") return homeDoor(agent);
  const site = WORK_SITES.find((item) => item.id === aim.workplaceId);
  if (!site) return null;
  return { x: site.useX, z: site.useZ };
}

/** The carriageway in front of the door the ride is heading for. */
export function streetStop(agent: Agent, aim: CommuteAim): Point | null {
  if (aim.place === "home") return { x: homeDoor(agent).x, z: LANE_Z };
  const site = WORK_SITES.find((item) => item.id === aim.workplaceId);
  if (!site) return null;
  return { x: site.doorX, z: LANE_Z };
}

/** Meters along the street route, or the straight line when the graph has nothing to add. */
export function commuteMeters(from: Point, to: Point): number {
  const route = routeTo(from, to, null);
  if (!route || route.length === 0) return Math.hypot(to.x - from.x, to.z - from.z);
  let meters = Math.hypot(route[0].x - from.x, route[0].z - from.z);
  for (let i = 1; i < route.length; i += 1) {
    const prev = route[i - 1];
    const next = route[i];
    if (!prev || !next) continue;
    meters += Math.hypot(next.x - prev.x, next.z - prev.z);
  }
  return meters;
}

/**
 * Stops for a cab already on the carriageway.
 * Uses the street route, then stays on the lane out to the door.
 * Does not search a new path through rooms.
 */
export function rideStops(fromX: number, toX: number): Point[] {
  const from = { x: fromX, z: LANE_Z };
  const to = { x: toX, z: LANE_Z };
  const routed = routeTo(from, to, null) ?? [];
  const stops = routed.filter((point) => point.z < 2.2 && point.z > -12);
  const last = stops[stops.length - 1];
  if (!last || Math.hypot(last.x - to.x, last.z - to.z) > 0.8) stops.push(to);
  while (stops.length > 0) {
    const first = stops[0];
    if (!first || Math.hypot(first.x - from.x, first.z - from.z) >= 0.45) break;
    stops.shift();
  }
  if (stops.length === 0) stops.push(to);
  return stops;
}

export function minuteOfDay(minute: number): number {
  return ((minute % 1440) + 1440) % 1440;
}

export type ShiftPhase = "soon" | "open" | "closed";

export function shiftPhase(minute: number, start: number, end: number): ShiftPhase {
  const now = minuteOfDay(minute);
  if (now >= start && now < end) return "open";
  if (now >= start - COMMUTE_LEAD_MINUTES && now < start) return "soon";
  return "closed";
}

export function runningLate(minute: number, start: number, atWork: boolean): boolean {
  return !atWork && minuteOfDay(minute) > start + LATE_AFTER_MINUTES;
}
