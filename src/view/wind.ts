import * as THREE from "three";
import type { WeatherKind } from "../sim/weather";

/**
 * The lane's wind.
 *
 * One breeze over the whole street: a direction that wanders slowly, a steady
 * strength set by the weather (still in fog, a breeze on a clear day, a gale in
 * a storm), and gusts on top that rise and die away over a few seconds. The
 * view stirs it once a frame; the hair, the hems, the rain, and the clouds read
 * it. Indoors nobody feels it: `setLocalWind` is told, person by person, how
 * much of it reaches them.
 */

/** Steady wind (m/s) for each kind of weather. */
export const WIND_BASE: Record<WeatherKind, number> = {
  clear: 1.4,
  cloudy: 2.4,
  fog: 0.5,
  rain: 3.4,
  storm: 7,
};

/** How much a gust adds on top of the steady wind, as a share of it. */
const GUST = 0.85;

const state = {
  time: 0,
  /** Eased toward the weather's base, so a change of sky does not snap the trees still. */
  base: WIND_BASE.clear,
  /** World-space wind now (m/s), gusts included. */
  now: new THREE.Vector3(WIND_BASE.clear, 0, 0),
};

/** What reaches the person being updated (m/s, world space). Zero under a roof. */
const local = new THREE.Vector3();

/** Smooth noise in [-1, 1]: a few unrelated sines, so it never repeats on a beat anyone notices. */
export function gustNoise(t: number): number {
  return (Math.sin(t * 0.61) * 0.5 + Math.sin(t * 1.73 + 1.1) * 0.3 + Math.sin(t * 3.97 + 2.3) * 0.2);
}

/** Which way the wind blows (radians about up) at time `t`: a slow wander round a prevailing westerly. */
export function windHeading(t: number): number {
  return 0.35 + Math.sin(t * 0.021) * 0.6 + Math.sin(t * 0.057 + 0.7) * 0.25;
}

/** The wind (m/s) for a steady strength `base` at time `t`, written into `out`. */
export function windAt(t: number, base: number, out: THREE.Vector3): THREE.Vector3 {
  // Gusts come in bursts: the noise is squared on its positive side, so most of the time the air
  // is near the steady strength and now and then it pushes hard.
  const n = gustNoise(t);
  const gust = n > 0 ? n * n * GUST * 2 : n * 0.25;
  const speed = Math.max(0, base * (1 + gust));
  const heading = windHeading(t) + gustNoise(t * 0.7 + 11) * 0.18;
  return out.set(Math.cos(heading) * speed, 0, Math.sin(heading) * speed);
}

/** Advance the wind by `dt` seconds under this weather. Call once a frame. */
export function stirWind(dt: number, kind: WeatherKind): void {
  const step = Math.min(Math.max(dt, 0), 0.25);
  state.time += step;
  state.base += (WIND_BASE[kind] - state.base) * Math.min(1, step * 0.25);
  windAt(state.time, state.base, state.now);
}

/** The wind out in the open right now (m/s, world space). Do not change it. */
export function windNow(): THREE.Vector3 {
  return state.now;
}

/** The wind's own clock (s): for flutter that should keep time with the gusts. */
export function windTime(): number {
  return state.time;
}

/** Set how much of the open wind reaches the person about to be updated (0 indoors, 1 outside). */
export function setLocalWind(share: number): void {
  local.copy(state.now).multiplyScalar(Math.max(0, Math.min(1, share)));
}

/** The wind on the person being updated (m/s, world space). Read by the hair and the hems. */
export function localWind(): THREE.Vector3 {
  return local;
}
