import type { Clock } from "./types";

export const SUBSTEP = 0.05;
export const DEFAULT_TIMESCALE = 1.5;

/** Hold, then the normal day, then two faster paces. The normal day is the slice default. */
export const PACE_SCALE = [0, DEFAULT_TIMESCALE, DEFAULT_TIMESCALE * 3, DEFAULT_TIMESCALE * 6] as const;

export function matchingPace(timeScale: number): number {
  return PACE_SCALE.findIndex((scale) => Math.abs(scale - timeScale) < 1e-6);
}

export type Phase = "night" | "dawn" | "morning" | "afternoon" | "dusk";

export function advanceClock(clock: Clock, realSeconds: number): void {
  const simMinutes = realSeconds * clock.timeScale;
  clock.minute += simMinutes;
  while (clock.minute >= 1440) {
    clock.minute -= 1440;
    clock.day += 1;
  }
  while (clock.minute < 0) {
    clock.minute += 1440;
    clock.day = Math.max(1, clock.day - 1);
  }
}

export function hourOf(minute: number): number {
  return Math.floor(minute / 60) % 24;
}

export function formatClock(minute: number): string {
  const m = ((minute % 1440) + 1440) % 1440;
  const h = Math.floor(m / 60);
  const min = Math.floor(m % 60);
  return `${String(h).padStart(2, "0")}:${String(min).padStart(2, "0")}`;
}

export function phaseOf(minute: number): Phase {
  const h = hourOf(minute) + (minute % 60) / 60;
  if (h >= 5 && h < 7) return "dawn";
  if (h >= 7 && h < 12) return "morning";
  if (h >= 12 && h < 17) return "afternoon";
  if (h >= 17 && h < 20) return "dusk";
  return "night";
}

export function phaseLabel(phase: Phase): string {
  switch (phase) {
    case "dawn":
      return "Dawn";
    case "morning":
      return "Morning";
    case "afternoon":
      return "Afternoon";
    case "dusk":
      return "Dusk";
    default:
      return "Night";
  }
}

/** -1 at midnight, 0 at 06:00 and 18:00, +1 at noon. */
export function sunAltitude(minute: number): number {
  const m = ((minute % 1440) + 1440) % 1440;
  const turns = (m / 1440) * Math.PI * 2;
  return Math.sin(turns - Math.PI / 2);
}

export function sunDirection(minute: number): { x: number; y: number; z: number } {
  const m = ((minute % 1440) + 1440) % 1440;
  const alt = Math.asin(Math.max(-1, Math.min(1, sunAltitude(m))));
  const az = (m / 1440 - 0.25) * Math.PI * 2;
  const y = Math.sin(alt);
  const r = Math.cos(alt);
  return { x: Math.cos(az) * r, y, z: Math.sin(az) * r };
}

export function isNight(minute: number): boolean {
  const phase = phaseOf(minute);
  return phase === "night" || phase === "dusk";
}

export function isDayWork(minute: number): boolean {
  const phase = phaseOf(minute);
  return phase === "morning" || phase === "afternoon";
}

/** Interior and street lamps, 0 at noon and 1 in full night. */
export function darkness(minute: number): number {
  const alt = sunAltitude(minute);
  return 1 - Math.min(1, Math.max(0, (alt + 0.08) / 0.55));
}

export function lampIntensity(minute: number): number {
  return 0.35 + darkness(minute) * 7.5;
}
