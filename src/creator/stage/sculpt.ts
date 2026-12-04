/**
 * Sculpt on the stage: which region is under the cursor, which way is "outward" or "forward" for
 * it on screen, and a drag turned into region deltas (with the axis lock from regions.ts).
 *
 * Regions are found by projecting each region's place (a bone segment or a point by a bone,
 * regions.ts) to the screen and taking the nearest within its radius. When the figure learns to
 * name the region of a hit vertex (WP5 `regionOfHit`), it can replace `pickRegion`; the drag math
 * stays. Only regions with a live axis (support.ts `shapeLive`) can be picked, so sculpt degrades
 * to the keys the figure draws today.
 */
import * as THREE from "three";
import type { Figure } from "../../view/figure/build";
import { BONE, type BoneName } from "../../view/figure/body";
import type { Frame } from "../../sim/appearance";
import type { RegionId } from "../contracts";
import { axisFor, dragToDelta, liveRegions, regionAxes, type Axes, type DragAxis, type RegionPlace } from "../regions";

const _a = new THREE.Vector3();
const _b = new THREE.Vector3();
const _p = new THREE.Vector3();

/** The right-hand twin of a left bone ("armL" → "armR"); others unchanged. */
function mirrorBone(name: BoneName, side: 1 | -1): BoneName {
  if (side > 0) return name;
  return (name.endsWith("L") ? `${name.slice(0, -1)}R` : name) as BoneName;
}

/** A place's world points (one for a point, two for a segment) on side +1 (left) or -1 (right). */
export function placeWorld(figure: Figure, place: RegionPlace, side: 1 | -1, out: THREE.Vector3[] = [new THREE.Vector3(), new THREE.Vector3()]): THREE.Vector3[] {
  const bones = figure.bones;
  if (place.kind === "segment") {
    bones[BONE[mirrorBone(place.from, side)]].getWorldPosition(out[0]);
    bones[BONE[mirrorBone(place.to, side)]].getWorldPosition(out[1]);
    return out.slice(0, 2);
  }
  const bone = bones[BONE[mirrorBone(place.bone, side)]];
  // (Offsets are in metres before the figure's scale; the bone's world matrix carries the scale.)
  out[0].set(place.offset[0] * side, place.offset[1], place.offset[2]);
  bone.localToWorld(out[0]);
  return out.slice(0, 1);
}

/** World length of `metres` (before the figure's scale). */
export function worldLength(figure: Figure, metres: number): number {
  return metres * figure.group.getWorldScale(_p).x;
}

export type Screen = { width: number; height: number };

export function toScreen(v: THREE.Vector3, camera: THREE.Camera, screen: Screen, out = new THREE.Vector2()): THREE.Vector2 {
  _p.copy(v).project(camera);
  return out.set((_p.x * 0.5 + 0.5) * screen.width, (-_p.y * 0.5 + 0.5) * screen.height);
}

/** Pixels per world metre at a point (perspective). */
export function pixelsPerMetre(v: THREE.Vector3, camera: THREE.PerspectiveCamera, screen: Screen): number {
  const d = Math.max(0.05, v.distanceTo(camera.position));
  return screen.height / (2 * Math.tan((camera.fov * Math.PI) / 360) * d);
}

const _s0 = new THREE.Vector2();
const _s1 = new THREE.Vector2();
const _pts = [new THREE.Vector3(), new THREE.Vector3()];

/** Distance in pixels from (x, y) to a place, and the place's radius in pixels. */
export function placeDistance(figure: Figure, place: RegionPlace, side: 1 | -1, camera: THREE.PerspectiveCamera, screen: Screen, x: number, y: number): { d: number; r: number; at: THREE.Vector2 } {
  const pts = placeWorld(figure, place, side, _pts);
  const r = worldLength(figure, place.radius) * pixelsPerMetre(pts[0], camera, screen);
  toScreen(pts[0], camera, screen, _s0);
  if (pts.length === 1) return { d: Math.hypot(x - _s0.x, y - _s0.y), r, at: _s0.clone() };
  toScreen(pts[1], camera, screen, _s1);
  const dx = _s1.x - _s0.x, dy = _s1.y - _s0.y;
  const len2 = dx * dx + dy * dy || 1;
  const t = Math.max(0, Math.min(1, ((x - _s0.x) * dx + (y - _s0.y) * dy) / len2));
  const cx = _s0.x + dx * t, cy = _s0.y + dy * t;
  return { d: Math.hypot(x - cx, y - cy), r, at: new THREE.Vector2(cx, cy) };
}

/** Is the figure seen side-on now (its forward more across the screen than toward the camera)? */
export function seenInProfile(figure: Figure, camera: THREE.Camera): boolean {
  figure.group.getWorldDirection(_a); // the figure's +z, its forward
  camera.getWorldDirection(_b);
  return Math.abs(_a.dot(_b)) < Math.SQRT1_2;
}

/** +1 when the figure's forward points to screen right, else -1. */
export function forwardSide(figure: Figure, camera: THREE.Camera, screen: Screen): 1 | -1 {
  figure.bones[BONE.head].getWorldPosition(_a);
  figure.group.getWorldDirection(_b);
  const ahead = _b.multiplyScalar(0.2).add(_a);
  const s0 = toScreen(_a, camera, screen, new THREE.Vector2());
  const s1 = toScreen(ahead, camera, screen, new THREE.Vector2());
  return s1.x >= s0.x ? 1 : -1;
}

export type Pick = { region: RegionId; axes: Axes; side: 1 | -1; profile: boolean };

/** The sculptable region under (x, y), with its live axes in the current view. */
export function pickRegion(
  figure: Figure, camera: THREE.PerspectiveCamera, screen: Screen, x: number, y: number,
  scope: "body" | "face", frame: Frame,
): Pick | null {
  const profile = seenInProfile(figure, camera);
  let best: { id: RegionId; side: 1 | -1; score: number } | null = null;
  for (const region of liveRegions(scope, frame)) {
    for (const side of region.symmetric && hasSides(region.at) ? ([1, -1] as const) : ([1] as const)) {
      const { d, r } = placeDistance(figure, region.at, side, camera, screen, x, y);
      const score = d / Math.max(6, r * 1.25);
      if (score < 1 && (!best || score < best.score)) best = { id: region.id, side, score };
    }
  }
  if (!best) return null;
  const axes = regionAxes(best.id, profile, frame);
  if (!axes) return null;
  let side: 1 | -1;
  if (profile) {
    side = forwardSide(figure, camera, screen);
  } else {
    // Outward: away from the figure's centre line on screen, toward the cursor's side of it.
    figure.bones[BONE.spine].getWorldPosition(_a);
    const centre = toScreen(_a, camera, screen, new THREE.Vector2());
    side = x >= centre.x ? 1 : -1;
  }
  return { region: best.id, axes, side, profile };
}

function hasSides(place: RegionPlace): boolean {
  if (place.kind === "segment") return place.from.endsWith("L") || place.to.endsWith("L");
  return place.bone.endsWith("L") || place.offset[0] !== 0;
}

/** One sculpt drag: the pointer's travel turned into region deltas, with the axis lock. */
export type SculptDrag = {
  pick: Pick;
  move(x: number, y: number): { h: number; v: number };
};

export function startDrag(pick: Pick, x0: number, y0: number): SculptDrag {
  let lock: DragAxis | null = null;
  return {
    pick,
    move(x, y) {
      const dx = x - x0, dy = y - y0;
      // (The lock is decided once the drag has gone a few pixels.)
      if (Math.hypot(dx, dy) > 6) lock = axisFor(dx, dy, lock);
      const d = dragToDelta(dx, dy, pick.side);
      const axis = lock ?? "both";
      return {
        h: axis === "v" || !pick.axes.h ? 0 : d.h,
        v: axis === "h" || !pick.axes.v ? 0 : d.v,
      };
    },
  };
}

/** The cursor for a region's axes. */
export function cursorFor(axes: Axes | null): string {
  if (!axes) return "grab";
  if (axes.h && axes.v) return "move";
  return axes.h ? "ew-resize" : "ns-resize";
}
