/**
 * The stage's turntable: the figure turns about its own upright axis (drag, arrow keys, the
 * framing's own turn and the profile quarter turn) while the camera stays in front of it, aimed
 * at the framing's point at the framing's distance times the wheel zoom. Every value eases toward
 * its goal (exponential, ~0.35 s to settle). Pure numbers: no three.js.
 */
import { FRAMINGS, ZOOM_MAX, ZOOM_MIN, zoomBy, type FramingSpec } from "../framing";
import type { Framing } from "../../sim/look/types";

/** Radians of turn per pixel of drag. */
export const DRAG_TURN = 0.0105;
/** Seconds for an eased value to close ~63% of its gap (≈ 0.35 s to settle within 3%). */
const LAG = 0.1;

export type CameraPose = {
  /** The figure's turn about y, radians. */
  yaw: number;
  /** Where the camera looks, world metres. */
  target: [number, number, number];
  /** Camera position, world metres. */
  position: [number, number, number];
};

export type Turntable = {
  framing(): Framing;
  profile(): boolean;
  setFraming(f: Framing, profile?: boolean): void;
  /** Turn by a drag of `dx` pixels. */
  drag(dx: number): void;
  turn(delta: number): void;
  /** Face the camera again (keeps the framing's own turn). */
  front(): void;
  zoom(wheelDelta: number): void;
  zoomLevel(): number;
  /** Turn the figure has now (eased), radians. */
  yaw(): number;
  /** Advance by `dt` seconds toward the goals; `aim` is the framing's point on the figure now. */
  step(dt: number, aim: readonly [number, number, number]): CameraPose;
  /** Jump to the goals at once (the first frame, or reduced motion). */
  snap(aim: readonly [number, number, number]): CameraPose;
};

const approach = (from: number, to: number, dt: number): number => to + (from - to) * Math.exp(-Math.max(0, dt) / LAG);

export function createTurntable(start: Framing = "full"): Turntable {
  let framing: Framing = start;
  let profile = false;
  let spin = 0; // the player's own turn (drag, keys)
  let zoom = 1;
  // Eased state.
  let yaw = 0;
  let distance = FRAMINGS[start].distance;
  let pitch = FRAMINGS[start].pitch;
  let target: [number, number, number] | null = null;

  const spec = (): FramingSpec => FRAMINGS[framing];
  const goalYaw = (): number => spin + spec().yaw + (profile ? Math.PI / 2 : 0);

  function pose(aim: readonly [number, number, number]): CameraPose {
    const t = target ?? [aim[0], aim[1], aim[2]];
    const d = distance;
    return {
      yaw,
      target: [t[0], t[1], t[2]],
      position: [t[0], t[1] + Math.sin(pitch) * d, t[2] + Math.cos(pitch) * d],
    };
  }

  return {
    framing: () => framing,
    profile: () => profile,
    setFraming(f, p = false) {
      framing = f;
      profile = p;
      // (A new framing starts at the person's own zoom.)
      zoom = 1;
    },
    drag(dx) {
      spin += dx * DRAG_TURN;
    },
    turn(delta) {
      spin += delta;
    },
    front() {
      // The nearest whole turn, so the figure turns back the short way.
      spin = Math.round(spin / (2 * Math.PI)) * 2 * Math.PI;
      profile = false;
    },
    zoom(wheelDelta) {
      zoom = zoomBy(zoom, wheelDelta);
    },
    zoomLevel: () => zoom,
    yaw: () => yaw,
    step(dt, aim) {
      yaw = approach(yaw, goalYaw(), dt);
      distance = approach(distance, spec().distance * Math.min(ZOOM_MAX, Math.max(ZOOM_MIN, zoom)), dt);
      pitch = approach(pitch, spec().pitch, dt);
      const t = target ?? [aim[0], aim[1], aim[2]];
      target = [approach(t[0], aim[0], dt), approach(t[1], aim[1], dt), approach(t[2], aim[2], dt)];
      return pose(aim);
    },
    snap(aim) {
      yaw = goalYaw();
      distance = spec().distance * zoom;
      pitch = spec().pitch;
      target = [aim[0], aim[1], aim[2]];
      return pose(aim);
    },
  };
}
