/**
 * Sculpt regions: the parts of the figure a drag can reshape, the two shape keys each drag axis
 * moves (front and profile views), and the drag math. Pure: no three.js, no DOM.
 *
 * A region also names where it sits on the figure (`at`): a segment between two bones, or a point
 * offset from a bone in metres before the figure's scale (figure space: +x the person's left,
 * +y up, +z forward). The stage projects these to find the region under the cursor until the
 * figure can say which region a hit vertex belongs to (WP5 `regionOfHit`).
 */
import type { BoneName } from "../view/figure/body";
import type { Frame } from "../sim/appearance";
import { shapeLive } from "../sim/look/support";
import type { ShapeKey } from "../sim/look/shape-keys";
import type { HotRegion, RegionId } from "./contracts";

export type Axes = { h?: ShapeKey; v?: ShapeKey };

export type RegionPlace =
  | { kind: "segment"; from: BoneName; to: BoneName; radius: number }
  | { kind: "point"; bone: BoneName; offset: readonly [number, number, number]; radius: number };

export type Region = {
  id: RegionId;
  label: string;
  scope: "body" | "face";
  /** Drag axes seen from the front (h = outward from the centre line, v = up). */
  front: Axes;
  /** Drag axes seen from the side (h = forward, the way the person faces; v = up). */
  profile: Axes;
  /** Left and right are one region: both sides change together. */
  symmetric: boolean;
  /** Shown only on this frame (bust). */
  frames?: readonly Frame[];
  /** The hotspot this region belongs to when sculpt is off. */
  hot: HotRegion;
  /** Where it is on the figure; sided regions list the left side (the stage mirrors it). */
  at: RegionPlace;
};

const seg = (from: BoneName, to: BoneName, radius: number): RegionPlace => ({ kind: "segment", from, to, radius });
const pt = (bone: BoneName, x: number, y: number, z: number, radius: number): RegionPlace => ({ kind: "point", bone, offset: [x, y, z], radius });

export const REGIONS: readonly Region[] = [
  // ── body ──
  { id: "neck", label: "Neck", scope: "body", front: { h: "neckWidth", v: "neckLength" }, profile: { h: "doubleChin", v: "neckLength" }, symmetric: true, hot: "torso", at: seg("neck", "head", 0.06) },
  { id: "shoulders", label: "Shoulders", scope: "body", front: { h: "shoulders", v: "vShape" }, profile: { h: "vShape" }, symmetric: true, hot: "torso", at: pt("chest", 0.17, 0.12, 0, 0.07) },
  { id: "chest", label: "Chest", scope: "body", front: { h: "chest", v: "ribcage" }, profile: { h: "chest", v: "breastLift" }, symmetric: true, hot: "torso", at: pt("chest", 0.07, 0.02, 0.08, 0.08) },
  { id: "waist", label: "Waist", scope: "body", front: { h: "waist", v: "waistHeight" }, profile: { h: "belly", v: "torsoLength" }, symmetric: true, hot: "torso", at: seg("spine", "chest", 0.11) },
  { id: "hips", label: "Hips", scope: "body", front: { h: "hips", v: "legs" }, profile: { h: "buttocks", v: "legs" }, symmetric: true, hot: "legs", at: pt("hips", 0.12, -0.04, 0, 0.09) },
  { id: "upperArm", label: "Upper arm", scope: "body", front: { h: "upperArmFat", v: "upperArmMuscle" }, profile: { h: "upperArmFat", v: "upperArmMuscle" }, symmetric: true, hot: "torso", at: seg("armL", "foreL", 0.05) },
  { id: "forearm", label: "Forearm", scope: "body", front: { h: "forearmFat", v: "forearmMuscle" }, profile: { h: "forearmFat", v: "forearmMuscle" }, symmetric: true, hot: "wrist", at: seg("foreL", "handL", 0.045) },
  { id: "hand", label: "Hand", scope: "body", front: { h: "handSize" }, profile: { h: "handSize" }, symmetric: true, hot: "hand", at: pt("handL", 0.02, -0.07, 0, 0.05) },
  { id: "thigh", label: "Thigh", scope: "body", front: { h: "thighFat", v: "thighMuscle" }, profile: { h: "thighFat", v: "thighMuscle" }, symmetric: true, hot: "legs", at: seg("legL", "shinL", 0.08) },
  { id: "calf", label: "Calf", scope: "body", front: { h: "calfFat", v: "calfMuscle" }, profile: { h: "calfFat", v: "calfMuscle" }, symmetric: true, hot: "legs", at: seg("shinL", "footL", 0.06) },
  { id: "foot", label: "Foot", scope: "body", front: { h: "footSize" }, profile: { h: "footSize" }, symmetric: true, hot: "feet", at: pt("footL", 0, -0.04, 0.07, 0.06) },
  // ── face (points relative to the head bone, which sits at the top of the neck) ──
  { id: "forehead", label: "Forehead", scope: "face", front: { v: "foreheadHeight" }, profile: { h: "foreheadSlope", v: "foreheadHeight" }, symmetric: true, hot: "head", at: pt("head", 0, 0.16, 0.085, 0.035) },
  { id: "brow", label: "Brow", scope: "face", front: { h: "browWeight", v: "browHeight" }, profile: { h: "browDepth", v: "browArch" }, symmetric: true, hot: "face", at: pt("head", 0.035, 0.125, 0.095, 0.022) },
  { id: "eyes", label: "Eyes", scope: "face", front: { h: "eyeSpacing", v: "eyeSize" }, profile: { h: "eyeDepth", v: "eyeHeight" }, symmetric: true, hot: "face", at: pt("head", 0.032, 0.1, 0.09, 0.02) },
  { id: "nose", label: "Nose", scope: "face", front: { h: "noseWidth", v: "noseSize" }, profile: { h: "noseProjection", v: "tipLift" }, symmetric: true, hot: "face", at: pt("head", 0, 0.07, 0.11, 0.02) },
  { id: "cheeks", label: "Cheeks", scope: "face", front: { h: "cheeks", v: "cheekHeight" }, profile: { h: "cheekHollow", v: "cheekHeight" }, symmetric: true, hot: "face", at: pt("head", 0.05, 0.065, 0.075, 0.025) },
  { id: "mouth", label: "Mouth", scope: "face", front: { h: "mouthWidth", v: "lips" }, profile: { h: "mouthDepth", v: "mouthHeight" }, symmetric: true, hot: "face", at: pt("head", 0, 0.035, 0.1, 0.022) },
  { id: "jaw", label: "Jaw", scope: "face", front: { h: "jaw", v: "jawAngle" }, profile: { h: "jawLine", v: "jawAngle" }, symmetric: true, hot: "face", at: pt("head", 0.055, 0.02, 0.05, 0.025) },
  { id: "chin", label: "Chin", scope: "face", front: { h: "chinWidth", v: "chinLength" }, profile: { h: "chin", v: "chinLength" }, symmetric: true, hot: "face", at: pt("head", 0, 0.0, 0.09, 0.02) },
  { id: "ears", label: "Ears", scope: "face", front: { h: "ears", v: "earHeight" }, profile: { h: "earAngle", v: "earHeight" }, symmetric: true, hot: "ear", at: pt("head", 0.075, 0.09, 0.0, 0.025) },
  { id: "skull", label: "Head", scope: "face", front: { h: "headSize", v: "faceFat" }, profile: { h: "skullBack", v: "headSize" }, symmetric: true, hot: "head", at: pt("head", 0, 0.2, -0.01, 0.06) },
];

export const REGION: ReadonlyMap<RegionId, Region> = new Map(REGIONS.map((r) => [r.id, r]));

/**
 * The live axes of a region in a view (non-live keys are dropped); null when nothing is left to
 * drag, or the region does not apply to this frame.
 */
export function regionAxes(id: RegionId, profile: boolean, frame?: Frame, live: (key: ShapeKey) => boolean = shapeLive): Axes | null {
  const region = REGION.get(id);
  if (!region) return null;
  if (frame && region.frames && !region.frames.includes(frame)) return null;
  const want = profile ? region.profile : region.front;
  const out: Axes = {};
  if (want.h && live(want.h)) out.h = want.h;
  if (want.v && live(want.v)) out.v = want.v;
  return out.h || out.v ? out : null;
}

/** The regions that can be sculpted now in a scope (at least one live axis in either view). */
export function liveRegions(scope: "body" | "face", frame?: Frame, live: (key: ShapeKey) => boolean = shapeLive): Region[] {
  return REGIONS.filter((r) => r.scope === scope && (regionAxes(r.id, false, frame, live) || regionAxes(r.id, true, frame, live)));
}

/** Pixels of drag for the full 0..1 range. */
export const DRAG_SPAN = 320;

/**
 * Screen drag (pixels, y down) → change in the two axes. `side` mirrors h: +1 when "outward"
 * (front view) or "forward" (profile) is to screen right, -1 when it is to screen left; dragging
 * up raises v. `span` is the drag for a full 0..1 change.
 */
export function dragToDelta(dx: number, dy: number, side: 1 | -1, span = DRAG_SPAN): { h: number; v: number } {
  return { h: (dx * side) / span, v: -dy / span };
}

export type DragAxis = "h" | "v" | "both";
/** Below this angle from horizontal a drag is horizontal. */
export const AXIS_FLAT = 35;
/** Above this angle a drag is vertical. */
export const AXIS_STEEP = 60;

/**
 * Which axis a drag moves, with hysteresis: a drag locked horizontal stays so until it passes
 * 60°, one locked vertical stays so until it falls below 35°; in between, with no lock, both.
 */
export function axisFor(dx: number, dy: number, prev: DragAxis | null = null): DragAxis {
  if (dx === 0 && dy === 0) return prev ?? "both";
  const angle = (Math.atan2(Math.abs(dy), Math.abs(dx)) * 180) / Math.PI;
  if (prev === "h") return angle > AXIS_STEEP ? "v" : "h";
  if (prev === "v") return angle < AXIS_FLAT ? "h" : "v";
  if (angle < AXIS_FLAT) return "h";
  if (angle > AXIS_STEEP) return "v";
  return "both";
}

/** New values for a region's keys from where they started and the drag so far. */
export function sculptPatch(
  start: Readonly<Partial<Record<ShapeKey, number>>>,
  axes: Axes,
  delta: { h: number; v: number },
  axis: DragAxis = "both",
): Partial<Record<ShapeKey, number>> {
  const out: Partial<Record<ShapeKey, number>> = {};
  const set = (key: ShapeKey | undefined, d: number) => {
    if (!key) return;
    out[key] = Math.min(1, Math.max(0, (out[key] ?? start[key] ?? 0.5) + d));
  };
  if (axis !== "v") set(axes.h, delta.h);
  if (axis !== "h") set(axes.v, delta.v);
  return out;
}

// ── hotspots ────────────────────────────────────────────────────────────────

/** What the drawer should open: a zone and its tab. */
export type HotChip = { label: string; zone: "hair" | "face" | "clothes" | "extras"; tab: string };

/** Chips shown on hover with sculpt off (our own words); clicking one opens that drawer. */
export const HOTSPOT_CHIPS: Readonly<Record<HotRegion, readonly HotChip[]>> = {
  head: [{ label: "Hair", zone: "hair", tab: "hair" }, { label: "Hat", zone: "extras", tab: "hat" }, { label: "Face", zone: "face", tab: "head" }],
  ear: [{ label: "Earrings", zone: "extras", tab: "earL" }, { label: "Ear piercing", zone: "extras", tab: "earUpL" }],
  face: [{ label: "Face", zone: "face", tab: "head" }, { label: "Glasses", zone: "extras", tab: "glasses" }],
  torso: [{ label: "Top", zone: "clothes", tab: "top" }, { label: "Necklace", zone: "extras", tab: "neck" }],
  wrist: [{ label: "Wrist", zone: "extras", tab: "wristL" }, { label: "Rings", zone: "extras", tab: "ringL" }],
  hand: [{ label: "Rings", zone: "extras", tab: "ringL" }, { label: "Wrist", zone: "extras", tab: "wristL" }],
  legs: [{ label: "Bottom", zone: "clothes", tab: "bottom" }, { label: "Legwear", zone: "clothes", tab: "socks" }],
  feet: [{ label: "Shoes", zone: "clothes", tab: "shoes" }],
};

/** Places for hotspots when sculpt is off, coarser than the sculpt regions. */
export const HOT_PLACES: readonly { hot: HotRegion; at: RegionPlace }[] = [
  { hot: "head", at: pt("head", 0, 0.19, 0, 0.09) },
  { hot: "ear", at: pt("head", 0.078, 0.09, 0, 0.025) },
  { hot: "face", at: pt("head", 0, 0.08, 0.08, 0.06) },
  { hot: "torso", at: seg("hips", "neck", 0.15) },
  { hot: "torso", at: seg("armL", "foreL", 0.05) },
  { hot: "wrist", at: pt("handL", 0, 0, 0, 0.035) },
  { hot: "hand", at: pt("handL", 0.02, -0.08, 0, 0.045) },
  { hot: "legs", at: seg("legL", "shinL", 0.08) },
  { hot: "legs", at: seg("shinL", "footL", 0.06) },
  { hot: "feet", at: pt("footL", 0, -0.04, 0.07, 0.07) },
];
