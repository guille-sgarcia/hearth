import { atHome } from "./commute";
import type { NeighborhoodRecord, World } from "./types";
import { WORK_SITES } from "./workplaces";

/** How far bustle may walk toward the street in one sim hour. */
export const BUSTLE_PER_HOUR = 0.06;

/** How far a new day may nudge bustle, past that hourly walk. */
export const DAY_SHIFT = 0.02;

/** At or above this, the block reads as busy. At or below `QUIET_AT`, it reads as quiet. */
export const BUSY_AT = 0.62;
export const QUIET_AT = 0.3;

const DRIFT_CAP = 8;

type Span = { from: number; to: number };

/**
 * Opening hours for the workplaces on the lane.
 * Sunday is shut. Saturday keeps the shops that take weekend trade.
 * This is only how full the block feels. It does not choose what anyone does next.
 * Day 1 of the clock is Monday.
 */
const HOURS: Record<string, { day: Span; saturday?: Span }> = {
  harbor: { day: { from: 8, to: 17 } },
  bakery: { day: { from: 5, to: 13 }, saturday: { from: 9, to: 13 } },
  ferry: { day: { from: 8, to: 17 } },
  "dye-works": { day: { from: 8, to: 17 } },
  "orchard-rows": { day: { from: 8, to: 17 } },
  "kiln-market": { day: { from: 8, to: 17 }, saturday: { from: 9, to: 16 } },
  "ellison-stall": { day: { from: 8, to: 17 }, saturday: { from: 9, to: 16 } },
  press: { day: { from: 8, to: 17 } },
  clinic: { day: { from: 8, to: 17 } },
  "reading-room": { day: { from: 8, to: 17 } },
};

function weekday(day: number): number {
  return ((Math.floor(day) - 1) % 7 + 7) % 7;
}

function hourOfDay(minute: number): number {
  const wrapped = ((minute % 1440) + 1440) % 1440;
  return wrapped / 60;
}

/** Posted hours that day, in hours after midnight. Null when the door stays shut. */
export function shopSpan(id: string, day: number): { from: number; to: number } | null {
  const hours = HOURS[id];
  if (!hours) return null;
  const week = weekday(day);
  if (week === 6) return null;
  const span = week === 5 ? hours.saturday : hours.day;
  return span ?? null;
}

/** True when that shop's door is open at this clock reading. */
export function shopOpen(id: string, day: number, minute: number): boolean {
  const span = shopSpan(id, day);
  if (!span) return false;
  const hour = hourOfDay(minute);
  return hour >= span.from && hour < span.to;
}

export function streetPull(residents: number, shopsOpen: number, shops: number): number {
  const people = residents <= 0 ? 0 : residents / (residents + 4);
  const doors = shops <= 0 ? 0 : Math.min(1, Math.max(0, shopsOpen) / shops);
  return clamp01(people * 0.45 + doors * 0.55);
}

/**
 * Where a new day leans. Who is inside their own house, and which shop doors are open.
 * The lean only nudges bustle. It does not add a person or a lot.
 */
export function dayLine(home: number, residents: number, doorsOpen: number, doors: number): number {
  const housed = residents <= 0 ? 0 : clamp01(home / residents);
  const open = doors <= 0 ? 0 : clamp01(doorsOpen / doors);
  return clamp01(housed * 0.45 + open * 0.55);
}

export type BlockTone = "busy" | "steady" | "quiet";

export function bustleTone(bustle: number): BlockTone {
  if (bustle >= BUSY_AT) return "busy";
  if (bustle <= QUIET_AT) return "quiet";
  return "steady";
}

export function blockToneLabel(bustle: number): string {
  const tone = bustleTone(bustle);
  if (tone === "busy") return "busy block";
  if (tone === "quiet") return "quiet block";
  return "steady block";
}

function clamp01(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(1, value));
}

function sameIds(a: readonly string[], b: readonly string[]): boolean {
  if (a.length !== b.length) return false;
  const left = [...a].sort();
  const right = [...b].sort();
  for (let i = 0; i < left.length; i++) if (left[i] !== right[i]) return false;
  return true;
}

function pushDrift(record: NeighborhoodRecord, line: string): void {
  if (record.drift[record.drift.length - 1] === line) return;
  record.drift.push(line);
  while (record.drift.length > DRIFT_CAP) record.drift.shift();
}

type Street = { residentIds: string[]; openShopIds: string[]; pull: number };

function readStreet(world: World): Street {
  const residentIds = world.agents.map((agent) => agent.id).sort();
  const openShopIds = WORK_SITES.filter((site) => shopOpen(site.id, world.clock.day, world.clock.minute)).map((site) => site.id);
  return {
    residentIds,
    openShopIds,
    pull: streetPull(residentIds.length, openShopIds.length, WORK_SITES.length),
  };
}

/** A record that already matches who is here and which doors are open, so the first hour does not pretend the block just changed. */
export function freshNeighborhood(world: World): NeighborhoodRecord {
  const street = readStreet(world);
  return {
    bustle: street.pull,
    pull: street.pull,
    residentIds: street.residentIds,
    openShopIds: street.openShopIds,
    drift: [],
  };
}

export function cleanNeighborhood(world: World, raw: unknown): NeighborhoodRecord {
  if (!raw || typeof raw !== "object") return freshNeighborhood(world);
  const item = raw as Record<string, unknown>;
  if (typeof item.bustle !== "number" || !Number.isFinite(item.bustle)) return freshNeighborhood(world);
  const residentIds = Array.isArray(item.residentIds) ? item.residentIds.filter((id): id is string => typeof id === "string" && id.length > 0) : [];
  const openShopIds = Array.isArray(item.openShopIds) ? item.openShopIds.filter((id): id is string => typeof id === "string" && id.length > 0) : [];
  const drift = Array.isArray(item.drift) ? item.drift.filter((line): line is string => typeof line === "string").slice(-DRIFT_CAP) : [];
  const pull = typeof item.pull === "number" && Number.isFinite(item.pull) ? clamp01(item.pull) : clamp01(item.bustle);
  return {
    bustle: clamp01(item.bustle),
    pull,
    residentIds,
    openShopIds,
    drift,
  };
}

/**
 * Walk the block's bustle toward who lives here and which shops are open.
 * A door opening does not jump the record. An hour moves it a short step,
 * so a shut evening can leave the block quieter and a full morning can leave it busier.
 * A new day adds one shorter step, from who is home and which doors are open.
 * Positions, routes, and held objects are left alone.
 */
export function driftNeighborhood(world: World, simMinutes: number, newDay = false): void {
  if (!world.neighborhood) world.neighborhood = freshNeighborhood(world);
  const record = world.neighborhood;
  const street = readStreet(world);
  if (!sameIds(record.residentIds, street.residentIds)) {
    if (street.residentIds.length > record.residentIds.length) pushDrift(record, "Someone moved onto the block");
    else if (street.residentIds.length < record.residentIds.length) pushDrift(record, "Someone left the block");
    else pushDrift(record, "Who lives on the block changed");
  }
  const before = bustleTone(record.bustle);
  const minutes = Number.isFinite(simMinutes) && simMinutes > 0 ? simMinutes : 0;
  const room = BUSTLE_PER_HOUR * (minutes / 60);
  const delta = street.pull - record.bustle;
  const step = Math.sign(delta) * Math.min(Math.abs(delta), room);
  record.bustle = clamp01(record.bustle + step);
  if (newDay) {
    const home = world.agents.filter((agent) => atHome(agent)).length;
    const target = dayLine(home, street.residentIds.length, street.openShopIds.length, WORK_SITES.length);
    const lean = target - record.bustle;
    const nudge = Math.sign(lean) * Math.min(Math.abs(lean), DAY_SHIFT);
    if (Math.abs(nudge) > 1e-6) {
      record.bustle = clamp01(record.bustle + nudge);
      pushDrift(record, "A new day shifted the block");
    }
  }
  record.pull = street.pull;
  record.residentIds = street.residentIds;
  record.openShopIds = street.openShopIds;
  const after = bustleTone(record.bustle);
  if (after === before) return;
  if (after === "busy") pushDrift(record, "The block grew busier");
  else if (after === "quiet") pushDrift(record, "The block grew quieter");
}
