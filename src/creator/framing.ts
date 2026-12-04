/**
 * Camera framings for the creator's stage, and which framing each zone, tab, slot and shape group
 * asks for. Pure data and math (no three.js): the stage turns a framing into a camera.
 */
import { BODY_GROUPS, FACE_GROUPS, type ShapeGroup } from "../sim/look/shape-keys";
import { SLOTS, SLOT_RULES, type Framing, type Slot } from "../sim/look/types";
import type { Zone } from "./contracts";

/** What a framing aims at on the figure (the stage measures these on the built figure). */
export type Aim = "hips" | "chest" | "head" | "knee" | "foot" | "hand";

export type FramingSpec = {
  aim: Aim;
  /** Fixed aim height in metres instead of the joint's (full: the hips at 0.92 m). */
  height?: number;
  /** Camera distance from the aim, metres. */
  distance: number;
  /** Camera pitch, radians: positive looks down on the aim. */
  pitch: number;
  /** Turn of the figure for this framing, radians (back: half a turn). */
  yaw: number;
};

export const FRAMINGS: Readonly<Record<Framing, FramingSpec>> = {
  full: { aim: "hips", height: 0.92, distance: 4.6, pitch: 0.06, yaw: 0 },
  // (2.4 m cut off the top of a tall person's head inside the shell's stage frame.)
  upper: { aim: "chest", distance: 2.9, pitch: 0.05, yaw: 0 },
  // (0.9 m cropped the crown and long hair; 1.1 keeps a whole head of hair in view.)
  head: { aim: "head", distance: 1.1, pitch: 0.02, yaw: 0 },
  // A three-quarter turn so the ear (and what is in it) faces the camera.
  ear: { aim: "head", distance: 0.95, pitch: 0.02, yaw: -0.62 },
  legs: { aim: "knee", distance: 2.2, pitch: 0.08, yaw: 0 },
  feet: { aim: "foot", distance: 1.3, pitch: 0.42, yaw: 0 },
  hands: { aim: "hand", distance: 0.8, pitch: 0.12, yaw: 0.5 },
  back: { aim: "hips", height: 0.92, distance: 4.6, pitch: 0.06, yaw: Math.PI },
};

/** The framing a shape group's sliders are best seen in. */
export const GROUP_FRAMING: Readonly<Record<ShapeGroup, Framing>> = {
  build: "full", neck: "upper", torso: "upper", bust: "upper", arms: "upper", legs: "legs", "hands-feet": "full",
  head: "head", forehead: "head", brow: "head", eyes: "head", nose: "head", mouth: "head", cheeks: "head",
  jaw: "head", chin: "head", ears: "head",
};

/** A zone's framing when its tab names neither a slot nor a shape group. */
export const ZONE_FRAMING: Readonly<Record<Zone, Framing>> = {
  body: "full", face: "head", hair: "head", skin: "full", makeup: "head", clothes: "full", extras: "upper", looks: "full",
};

/** Tab words the drawer uses that are neither slots nor groups. */
const TAB_FRAMING: Readonly<Record<string, Framing>> = {
  shape: "full", presets: "full", detail: "full", overview: "full", tops: "upper", bottoms: "legs", legwear: "legs",
  ears: "ear", "face-piercings": "head", wrists: "hands", rings: "hands", eyes: "head", tone: "full", details: "full",
  tattoos: "full", cheeks: "head", "face-art": "head", styled: "full", library: "full", genetics: "head",
};

const SLOT_SET: ReadonlySet<string> = new Set<string>(SLOTS);
const GROUP_SET: ReadonlySet<string> = new Set<string>([...BODY_GROUPS, ...FACE_GROUPS]);

export function framingForSlot(slot: Slot): Framing {
  return SLOT_RULES[slot].framing;
}

export function framingForGroup(group: ShapeGroup): Framing {
  return GROUP_FRAMING[group];
}

/** Choosing a zone or tab moves the camera here: the slot's framing, else the group's, else the zone's. */
export function framingFor(zone: Zone, tab: string): Framing {
  // (In the Face zone a tab may share a slot's name, "brows" or "ears": the face is what is edited.)
  if (zone === "face" || zone === "makeup") return GROUP_SET.has(tab) ? GROUP_FRAMING[tab as ShapeGroup] : tab === "nails" ? "hands" : "head";
  if (zone === "body" && GROUP_SET.has(tab)) return GROUP_FRAMING[tab as ShapeGroup];
  // (Hairstyles are judged by how they fall: the head framing cut long styles off.)
  if (zone === "hair" && tab === "hair") return "upper";
  if (SLOT_SET.has(tab)) return SLOT_RULES[tab as Slot].framing;
  if (GROUP_SET.has(tab)) return GROUP_FRAMING[tab as ShapeGroup];
  return TAB_FRAMING[tab] ?? ZONE_FRAMING[zone];
}

/** Ease 0..1 over 0.35 s (smoothstep). */
export const FRAME_EASE_SECONDS = 0.35;
export function ease(t: number): number {
  const k = Math.min(1, Math.max(0, t));
  return k * k * (3 - 2 * k);
}

/** Wheel zoom: a factor on the framing's distance, within limits. */
export const ZOOM_MIN = 0.55;
export const ZOOM_MAX = 1.6;
export function zoomBy(zoom: number, wheelDelta: number): number {
  const next = zoom * Math.exp(Math.sign(wheelDelta) * Math.min(1, Math.abs(wheelDelta) / 100) * 0.12);
  return Math.min(ZOOM_MAX, Math.max(ZOOM_MIN, next));
}
