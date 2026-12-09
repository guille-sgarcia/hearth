import * as THREE from "three";
import type { Appearance } from "../sim/appearance";
import { DEFAULT_RENDER, RENDER_KEYS, type RenderKey, type RenderLook } from "../sim/look/render";
import { readChannels } from "../sim/channels";
import type { Action, Agent, SimObject, World } from "../sim/types";
import { ENTER_SECONDS, EXIT_SECONDS, TABLE_SEAT_REACH, fixtureOf, seatBeside, seatFacing } from "../sim/object-actions";
import { clipAmount, resolveClip, sampleClip } from "./action-clip";
import { foundationAt, plateTopAt, stairVisual, terrainHeight } from "../building/occupy.ts";
import { FINISHED_FLOOR, finishedFloorY } from "../building/stories.ts";
import { insideClosedHouse, structureById } from "../sim/layout";
import { entryContact, frontContact, onFrontTread } from "../sim/steps";
import { moodLabel } from "../sim/needs";
import { isSpeaking } from "../sim/social/model";
import { cushionAboveFloor, foldSeat, namedCushion, soleProbes } from "./seat-contact";
import { BONE, HIP_REST_DROP, SIT_KNEES_SKIRT, type Landmarks } from "./figure/body";
import { FACE_MOVES, figureSteps, lastBuild, type FaceMove, type Figure } from "./figure/build";
import type { HandShape } from "./figure/human";
import { landmarkCentre, type WearContext } from "./figure/wear/pin";
import type { ContactProbe } from "./contact-probe";
import { SEATED_CLIPS, planContact, planLie, type ContactPlan, type HandGoal, type LiePlan } from "./clip-contact";
import { reachArm } from "./reach";
import { isSheltered } from "../sim/weather";
import { setLocalWind } from "./wind";

/**
 * A person on screen. The figure is built from the agent's appearance when
 * it first appears and again whenever the appearance changes.
 */
export type Rig = {
  wrapper: THREE.Group;
  /** Null until the first build is done (builds are spread over frames). */
  figure: Figure | null;
  /** A build in progress: the figure on screen stays until it is done. */
  pending: Generator<string, Figure, void> | null;
  /** Bones by name, for anything that wants to follow a joint. */
  nodes: Map<string, THREE.Object3D>;
  lookKey: string;
  phase: number;
  /** How this person stands when idle. */
  manner: number;
  /** Where the eyes are turned, where they are turning to, and when they next move. */
  look: { x: number; y: number };
  glance: { x: number; y: number };
  glanceAt: number;
  /** Where the face is now, eased toward what the moment calls for. */
  face: Record<FaceMove, number>;
  blink: number;
  blinkHold: number;
  prevX: number;
  prevZ: number;
  visualY: number;
  /** The way the body faces on screen, eased toward the sim's. */
  yaw: number;
  /** Where the body is drawn as it walks, tracked smoothly after the sim's steps, and its momentum. Made on first use. */
  motion?: Motion;
};

/**
 * The drawn body's motion. The simulation steps on its own clock, so its
 * positions arrive unevenly against the frames; drawn as they come, a walk
 * shudders and its pace flickers. The body follows them with a tracking filter
 * (position and velocity, no lag at a steady walk), and the change in its
 * velocity leans it: forward as it sets off, back as it stops, into a turn.
 */
export type Motion = {
  primed: boolean;
  /** The sim's position last frame, and how long (s) it has not moved. */
  tx: number;
  tz: number;
  still: number;
  x: number;
  z: number;
  vx: number;
  vz: number;
  /** Acceleration, eased (m/s²). */
  ax: number;
  az: number;
  /** The lean now (radians: forward, and toward the body's right) and how fast it is changing. */
  pitch: number;
  roll: number;
  pitchV: number;
  rollV: number;
};

export function freshMotion(x: number, z: number): Motion {
  return { primed: true, tx: x, tz: z, still: 0, x, z, vx: 0, vz: 0, ax: 0, az: 0, pitch: 0, roll: 0, pitchV: 0, rollV: 0 };
}

/** Farther than this (m) from the sim in one frame is a jump (stairs, a load), not a step: the body is put there. */
export const TRACK_SNAP = 0.75;
/** Seconds the sim's position must hold still before the body treats it as a stop (its 50 ms substeps can arrive up to ~100 ms apart). */
const STILL_AFTER = 0.11;
/** How quickly the drawn body closes on the sim's position (s). */
const TRACK_TIME = 0.07;
/** Radians of lean per m/s² of acceleration, and the most it leans. */
const LEAN_PER_ACCEL = 0.012;
const LEAN_MOST = 0.11;
/** The lean's spring: a little under critical damping, so a sharp stop rocks back once. */
const LEAN_STIFF = 70;
const LEAN_DAMP = 11;

/**
 * Move the drawn body toward the sim's position (`x`, `z`) over `dt` seconds.
 * Returns the motion, changed in place.
 */
export function trackMotion(motion: Motion, x: number, z: number, dt: number): Motion {
  const gap = Math.hypot(x - motion.x, z - motion.z);
  if (!motion.primed || gap > TRACK_SNAP || !(dt > 0)) {
    if (!motion.primed || gap > TRACK_SNAP) Object.assign(motion, freshMotion(x, z));
    return motion;
  }
  const h = Math.min(dt, 0.1);
  // Stopped: the sim's position has not moved for longer than its steps ever leave between them.
  // Then the body only eases onto the spot; carried on by its velocity, it went past and slid back.
  motion.still = Math.hypot(x - motion.tx, z - motion.tz) < 1e-6 ? motion.still + h : 0;
  motion.tx = x;
  motion.tz = z;
  if (motion.still > STILL_AFTER) {
    const ease = 1 - Math.exp(-h / TRACK_TIME);
    const fade = Math.exp(-h / 0.05);
    motion.ax += ((motion.vx * fade - motion.vx) / h - motion.ax) * (1 - Math.exp(-h / 0.12));
    motion.az += ((motion.vz * fade - motion.vz) / h - motion.az) * (1 - Math.exp(-h / 0.12));
    motion.vx *= fade;
    motion.vz *= fade;
    motion.x += (x - motion.x) * ease;
    motion.z += (z - motion.z) * ease;
    if (Math.hypot(x - motion.x, z - motion.z) < 0.002) {
      motion.x = x;
      motion.z = z;
    }
    return motion;
  }
  // An alpha-beta filter: predict on at the current velocity, then correct position and velocity
  // by part of the miss.
  const alpha = 1 - Math.exp(-h / TRACK_TIME);
  const beta = (alpha * alpha) / (2 - alpha);
  const px = motion.x + motion.vx * h;
  const pz = motion.z + motion.vz * h;
  const rx = x - px;
  const rz = z - pz;
  const vx = motion.vx + (beta / h) * rx;
  const vz = motion.vz + (beta / h) * rz;
  // The acceleration, eased: the sim's speed changes in steps.
  const ease = 1 - Math.exp(-h / 0.12);
  motion.ax += ((vx - motion.vx) / h - motion.ax) * ease;
  motion.az += ((vz - motion.vz) / h - motion.az) * ease;
  motion.vx = vx;
  motion.vz = vz;
  motion.x = px + alpha * rx;
  motion.z = pz + alpha * rz;
  // Arrived and still: settle exactly on the spot, so a standing body does not creep.
  if (Math.hypot(x - motion.x, z - motion.z) < 0.002 && Math.hypot(vx, vz) < 0.05) {
    motion.x = x;
    motion.z = z;
    motion.vx = 0;
    motion.vz = 0;
  }
  return motion;
}

/** Ease the body's lean toward what its acceleration calls for, facing `yaw`. `free` is false while a clip holds the body. */
export function leanMotion(motion: Motion, yaw: number, dt: number, free: boolean): Motion {
  const h = Math.min(Math.max(dt, 0), 0.1);
  if (h <= 0) return motion;
  const cos = Math.cos(yaw);
  const sin = Math.sin(yaw);
  // (In the body's own frame: forward is +z after the turn by `yaw`, its right is -x.)
  const forward = motion.ax * sin + motion.az * cos;
  const side = motion.ax * cos - motion.az * sin;
  const clamp = (v: number) => Math.max(-LEAN_MOST, Math.min(LEAN_MOST, v));
  const wantPitch = free ? clamp(forward * LEAN_PER_ACCEL) : 0;
  const wantRoll = free ? clamp(-side * LEAN_PER_ACCEL) : 0;
  const steps = Math.max(1, Math.ceil(h / 0.01));
  const k = h / steps;
  for (let i = 0; i < steps; i++) {
    motion.pitchV += ((wantPitch - motion.pitch) * LEAN_STIFF - motion.pitchV * LEAN_DAMP) * k;
    motion.rollV += ((wantRoll - motion.roll) * LEAN_STIFF - motion.rollV * LEAN_DAMP) * k;
    motion.pitch += motion.pitchV * k;
    motion.roll += motion.rollV * k;
  }
  return motion;
}

/**
 * Every key the figure is built from: today's flat look and the extra render keys. A key missing
 * from an agent's look (a plain `Appearance`) counts as its "off" value, so it keys as before.
 */
const LOOK_KEYS: readonly RenderKey[] = RENDER_KEYS;

/** A string that changes whenever any render key of the look changes. */
export function lookKeyOf(look: Appearance): string {
  const full = look as Partial<RenderLook>;
  return LOOK_KEYS.map((key) => {
    const value = full[key] ?? DEFAULT_RENDER[key];
    return typeof value === "number" ? value.toFixed(3) : value;
  }).join("|");
}

/** The lips meet at rest; the figure holds the jaw shut for anything at or below this. */
export const REST_JAW = -0.1;

/**
 * Arms rest 0.56 rad out from the sides (the MakeHuman body is re-posed to that
 * when baked); this turn lets them hang, 0.16 short of straight down, so the
 * hands clear the hips and the clothes over them.
 */
const ARM_DOWN = 0.4;
/** The hanging upper arm's angle out from straight down, and the forearm's further turn out at the elbow. */
const ARM_HANG = 0.05;
const CARRY = 0.13;
/** Standing ankles sit this many hip-joint half-widths from the centre line. */
const STANCE = 1.08;
/** Seated, the knees are this many hip joints' widths apart. */
const SIT_KNEES = 1.2;
/** How far a hanging forearm is turned palm-back about its length (radians). */
const HANG_TURN = 0.35;

/** Matches the curb slab in art/blender/build_assets.py (street lip, then the walk). */
const WALK_X0 = -42;
const WALK_X1 = 120;
const NORTH_WALK = { near: -3.18 + 0.32 + 0.045, far: -3.18 + 2.18 };
// The south walk is shorter (SOUTH_WALK_REACH): the south facades stand at z -12.
const SOUTH_WALK = { near: -9.5 - 0.32 - 0.045, far: -9.5 - 1.05 };
const WALK_TOP = 0.2;

function sidewalkTop(x: number, z: number): number {
  if (x < WALK_X0 || x > WALK_X1) return 0;
  if (z >= NORTH_WALK.near && z <= NORTH_WALK.far) return WALK_TOP;
  if (z <= SOUTH_WALK.near && z >= SOUTH_WALK.far) return WALK_TOP;
  return 0;
}

export function surfaceY(x: number, z: number, story = 0): number {
  const ground = terrainHeight(x, z) + foundationAt(x, z);
  const climb = stairVisual(x, z, story);
  if (climb !== undefined) return ground + climb;
  if (story > 0) return ground + (plateTopAt(x, z, story) ?? finishedFloorY(story));
  // A house's own entry (Ash's stoop, the seated pads), then the front treads and floor slab.
  const entry = entryContact(x, z);
  if (entry !== undefined) return ground + entry;
  const contact = frontContact(x, z);
  if (contact !== undefined) return ground + contact;
  const walk = ground + sidewalkTop(x, z);
  if (insideClosedHouse(x, z)) return walk + FINISHED_FLOOR;
  // A room built in build mode: its tiled floor, not the lot under it.
  const built = plateTopAt(x, z, 0);
  if (built !== undefined) return ground + built;
  const cafe = structureById("cinder-green");
  if (cafe && x > cafe.minX && x < cafe.maxX && z > cafe.minZ && z < cafe.maxZ) return walk + 0.2;
  return walk;
}

function attachFigure(rig: Pick<Rig, "wrapper" | "nodes">, figure: Figure): Figure {
  console.debug(`figure ${rig.wrapper.name} built in ${lastBuild.total} ms (${lastBuild.wall} ms from start to end)`, JSON.stringify(lastBuild));
  rig.wrapper.add(figure.group);
  rig.nodes.clear();
  for (const bone of figure.bones) rig.nodes.set(bone.name, bone);
  placeTag(rig.wrapper, figure);
  return figure;
}

/**
 * Builds run a stage at a time, one stage per frame across everyone (a stage takes a few tens to a
 * few hundred milliseconds), so neither the game's start nor a change in the look editor stops the
 * screen for the whole build. Who has waited longest goes first; at the start the player is first.
 */
const building: Rig[] = [];
let stepEnded = -Infinity;
/** Least time between the end of one build step and the start of the next (lets a frame through). */
const STEP_GAP = 12;

function queueBuild(rig: Rig, look: Appearance): void {
  rig.pending = figureSteps(look);
  if (!building.includes(rig)) building.push(rig);
}

function pumpBuilds(): void {
  const start = performance.now();
  if (start - stepEnded < STEP_GAP) return;
  // Steps until about 20 ms are used (a kept stage takes a few), at least one.
  // (A build waiting on its body's field from a worker lets the next in the queue step meanwhile,
  // keeping its place; when everyone is waiting, the frame goes on.)
  let at = 0;
  while (at < building.length && performance.now() - start < 20) {
    const rig = building[at];
    const step = rig.pending ? rig.pending.next() : null;
    stepEnded = performance.now();
    if (step && !step.done && step.value === "wait") {
      at++;
      continue;
    }
    if (step && !step.done) continue;
    building.splice(at, 1);
    rig.pending = null;
    if (!step) continue;
    // The old figure stays on screen until the new one is ready; they swap in one frame.
    if (rig.figure) {
      rig.wrapper.remove(rig.figure.group);
      rig.figure.dispose();
    }
    rig.figure = attachFigure(rig, step.value);
  }
}

const _top = new THREE.Box3();

/** Put the name tag a little above the top of the head (hair included), however tall the person. */
function placeTag(wrapper: THREE.Object3D, figure: Figure): void {
  const tag = wrapper.getObjectByName("tag");
  if (!tag) return;
  // Measured at rest in the figure's own frame (the wrapper may be turned or lying down).
  const group = figure.group;
  const parent = group.parent;
  parent?.remove(group);
  group.updateMatrixWorld(true);
  _top.setFromObject(group);
  parent?.add(group);
  tag.position.y = (Number.isFinite(_top.max.y) ? _top.max.y : 1.8) + 0.2;
  tag.visible = true;
}

export function bindCharacter(agent: Agent): Rig {
  const wrapper = new THREE.Group();
  wrapper.name = agent.id;
  const nodes = new Map<string, THREE.Object3D>();
  const tag = nameTag(agent.name.split(" ")[0]);
  tag.name = "tag";
  tag.position.y = 1.9;
  // (Hidden until the person is built: a tag hanging over nobody read as a ghost.)
  tag.visible = false;
  wrapper.add(tag);
  const rig: Rig = {
    wrapper,
    figure: null,
    pending: null,
    nodes,
    lookKey: lookKeyOf(agent.appearance),
    phase: agent.name.length,
    manner: agent.role === "player" ? 0 : agent.name.length % 4,
    look: { x: 0, y: 0 },
    glance: { x: 0, y: 0 },
    glanceAt: 0.5,
    face: { jaw: REST_JAW, smile: 0, frown: 0, browUp: 0, browDown: 0, pucker: 0 },
    blink: 1.5 + agent.name.length * 0.15,
    blinkHold: 0,
    prevX: agent.x,
    prevZ: agent.z,
    visualY: surfaceY(agent.x, agent.z, agent.story ?? 0),
    yaw: agent.yaw,
    motion: freshMotion(agent.x, agent.z),
  };
  queueBuild(rig, { ...agent.appearance });
  // (The player is drawn first.)
  if (agent.role === "player") building.unshift(building.splice(building.indexOf(rig), 1)[0]);
  return rig;
}

/** Take a rig out of the scene for good: its pending build, figure and name tag are released. */
export function unbindCharacter(rig: Rig): void {
  const at = building.indexOf(rig);
  if (at >= 0) building.splice(at, 1);
  rig.pending = null;
  rig.wrapper.parent?.remove(rig.wrapper);
  if (rig.figure) {
    rig.wrapper.remove(rig.figure.group);
    rig.figure.dispose();
    rig.figure = null;
  }
  const tag = rig.wrapper.getObjectByName("tag");
  if (tag instanceof THREE.Sprite) {
    tag.material.map?.dispose();
    tag.material.dispose();
  }
}

/** Sculpt the figure again if the look has changed since it was built. */
export function applyLook(rig: Rig, agent: Agent): void {
  const key = lookKeyOf(agent.appearance);
  if (key === rig.lookKey) return;
  rig.lookKey = key;
  // A change of clothes' colour only is repainted in place, and a change of jewellery or
  // piercings only puts those on again; anything else is built again (stages the last build
  // shares with this one are kept, see figureSteps).
  if (!rig.pending && rig.figure && (rig.figure.recolor(agent.appearance) || rig.figure.dress(agent.appearance))) return;
  queueBuild(rig, { ...agent.appearance });
}

function nameTag(label: string): THREE.Sprite {
  const canvas = document.createElement("canvas");
  canvas.width = 256;
  canvas.height = 64;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    ctx.clearRect(0, 0, 256, 64);
    ctx.fillStyle = "rgba(28, 22, 18, 0.58)";
    ctx.beginPath();
    ctx.roundRect(40, 8, 176, 48, 16);
    ctx.fill();
    ctx.fillStyle = "#f6efe4";
    ctx.font = "600 28px Georgia, serif";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(label, 128, 34);
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: texture, transparent: true, depthWrite: false }));
  sprite.scale.set(0.72, 0.18, 1);
  sprite.center.set(0.5, 0);
  return sprite;
}

const _place = new THREE.Vector3();
const _sole = new THREE.Vector3();

/**
 * A set of the figure's skinned vertices (body, clothes, shoes): for each, up to four (bone,
 * weight, point in that bone's frame), so a posed point is the weighted sum of the bones'
 * matrices on their points (linear blend skinning, as the GPU does it).
 */
type SkinSet = { bones: THREE.Bone[]; weights: Float32Array; points: Float32Array };
const SKIN_SETS = new WeakMap<Figure, Map<string, SkinSet | null>>();
const _bind = new THREE.Vector3();
const _skin = new THREE.Matrix4();

/**
 * The vertices moved most by one of `owners`, kept when `keep` accepts their rest
 * position (metres before scale, the plan's frame). Every `stride`th is taken. Cached by `key`.
 */
function skinSet(figure: Figure, key: string, owners: THREE.Bone[], keep: (rest: THREE.Vector3) => boolean, stride = 1): SkinSet | null {
  let sets = SKIN_SETS.get(figure);
  if (!sets) {
    sets = new Map();
    SKIN_SETS.set(figure, sets);
  }
  const known = sets.get(key);
  if (known !== undefined) return known;
  const bones: THREE.Bone[] = [];
  const weights: number[] = [];
  const points: number[] = [];
  const scale = figure.plan.marks.scale;
  const rest = new THREE.Vector3();
  let seen = 0;
  figure.group.traverse((obj) => {
    const mesh = obj as THREE.SkinnedMesh;
    if (!mesh.isSkinnedMesh || !mesh.skeleton) return;
    const skeleton = mesh.skeleton;
    const at = owners.map((bone) => skeleton.bones.indexOf(bone));
    if (at.every((index) => index < 0)) return;
    const pos = mesh.geometry.getAttribute("position");
    const ids = mesh.geometry.getAttribute("skinIndex");
    const wts = mesh.geometry.getAttribute("skinWeight");
    if (!pos || !ids || !wts) return;
    for (let i = 0; i < pos.count; i++) {
      // (Owned: the bone that moves it most is one of the owners.)
      let best = -1, major = -1;
      for (let k = 0; k < 4; k++) {
        const w = wts.getComponent(i, k);
        if (w > best) {
          best = w;
          major = ids.getComponent(i, k);
        }
      }
      if (!at.includes(major)) continue;
      // (The bind matrix carries the vertex into the figure's scaled frame as it was bound, at rest.)
      rest.fromBufferAttribute(pos, i).applyMatrix4(mesh.bindMatrix).divideScalar(scale);
      if (!keep(rest)) continue;
      if (seen++ % stride !== 0) continue;
      for (let k = 0; k < 4; k++) {
        const id = ids.getComponent(i, k);
        bones.push(skeleton.bones[id]);
        weights.push(wts.getComponent(i, k));
        _skin.multiplyMatrices(skeleton.boneInverses[id], mesh.bindMatrix);
        _bind.fromBufferAttribute(pos, i).applyMatrix4(_skin);
        points.push(_bind.x, _bind.y, _bind.z);
      }
    }
  });
  const out = bones.length > 0 ? { bones, weights: Float32Array.from(weights), points: Float32Array.from(points) } : null;
  sets.set(key, out);
  return out;
}

const _frame = new THREE.Matrix4();
const _each = new THREE.Matrix4();
const _low = new THREE.Vector3();

/**
 * The lowest posed point of a set, in world space, or in the frame `toFrame` takes world space to.
 * Bones' world matrices must be current.
 */
function lowestIn(set: SkinSet, toFrame?: THREE.Matrix4): THREE.Vector3 {
  const { bones, weights, points } = set;
  let lowY = Infinity, lowX = 0, lowZ = 0;
  for (let v = 0; v < bones.length; v += 4) {
    let x = 0, y = 0, z = 0;
    for (let k = v; k < v + 4; k++) {
      const w = weights[k];
      if (w === 0) continue;
      const e = toFrame ? _each.multiplyMatrices(toFrame, bones[k].matrixWorld).elements : bones[k].matrixWorld.elements;
      const px = points[k * 3], py = points[k * 3 + 1], pz = points[k * 3 + 2];
      x += w * (e[0] * px + e[4] * py + e[8] * pz + e[12]);
      y += w * (e[1] * px + e[5] * py + e[9] * pz + e[13]);
      z += w * (e[2] * px + e[6] * py + e[10] * pz + e[14]);
    }
    if (y < lowY) {
      lowY = y;
      lowX = x;
      lowZ = z;
    }
  }
  return _low.set(lowX, lowY, lowZ);
}

/** A vertex counts as sole when it stands this low at rest (metres before scale). */
const SOLE_BAND = 0.09;

/** The soles (and the feet's undersides) of one foot (1 left, -1 right) or of both (0). */
function soleSet(figure: Figure, side: 1 | -1 | 0 = 0): SkinSet | null {
  const feet = side === 0 ? [figure.bones[BONE.footL], figure.bones[BONE.footR]] : [figure.bones[side > 0 ? BONE.footL : BONE.footR]];
  return skinSet(figure, `sole${side}`, feet, (rest) => rest.y < SOLE_BAND);
}

/** The seat: the skin and cloth the hips' bone moves, from the waist down to the top of the thighs. */
function seatSet(figure: Figure): SkinSet | null {
  const hipY = figure.plan.marks.hipY;
  return skinSet(figure, "seat", [figure.bones[BONE.hips]], (rest) => rest.y > hipY - 0.3 && rest.y < hipY + 0.2);
}

/** The figure group's frame in metres (its scale kept): world space to it. */
function groupFrame(figure: Figure): THREE.Matrix4 {
  const scale = figure.group.scale.x || 1;
  return _frame.copy(figure.group.matrixWorld).invert().premultiply(new THREE.Matrix4().makeScale(scale, scale, scale));
}

/** The lowest sole point of a posed figure, in world space (feet only: the shoes' soles). */
function lowestSole(figure: Figure): number {
  const soles = soleSet(figure);
  if (soles) return lowestIn(soles).y;
  // (A figure without skinned feet, as in a bare skeleton: the sole's landmarks.)
  let min = Infinity;
  for (const side of [1, -1] as const) {
    const foot = figure.bones[side > 0 ? BONE.footL : BONE.footR];
    for (const probe of soleProbes(figure.plan, side)) {
      foot.localToWorld(_sole.set(probe[0], probe[1], probe[2]));
      if (_sole.y < min) min = _sole.y;
    }
  }
  return min;
}

/**
 * How far the lower shoe sits above the wrapper origin after the pose.
 * Idle and the walk move the shoes off the origin the body stands on.
 * Negative means a shoe is already through the floor.
 */
export function soleAboveOrigin(wrapper: THREE.Object3D, figure: Figure): number {
  wrapper.updateMatrixWorld(true);
  const min = lowestSole(figure);
  if (!Number.isFinite(min)) return 0;
  return min - wrapper.position.y;
}

/**
 * On a front tread, both soles sit on that tread. The walk and the idle cock
 * otherwise hold the shoes above the stone.
 */
function plantFeet(rig: Rig, figure: Figure, story: number): void {
  const x = rig.wrapper.position.x;
  const z = rig.wrapper.position.z;
  if (!onFrontTread(x, z)) return;
  const tread = surfaceY(x, z, story);
  for (const side of ["L", "R"]) {
    // (Only the swing forward and back is taken out: the stance turns keep the feet under the hips.)
    for (const name of [`leg${side}`, `shin${side}`, `foot${side}`]) {
      const bone = rig.nodes.get(name);
      if (bone) bone.rotation.x = 0;
    }
  }
  rig.wrapper.updateMatrixWorld(true);
  const bottom = lowestSole(figure);
  if (!Number.isFinite(bottom)) return;
  // Sit the sole on the stone; a hair of press keeps the shoe from reading as airborne.
  rig.wrapper.position.y -= bottom - tread + 0.004;
}

const _v =[new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3()];
const _m = [new THREE.Matrix4(), new THREE.Matrix4()];
const _q = [new THREE.Quaternion(), new THREE.Quaternion(), new THREE.Quaternion()];

/** The rotation taking the rest frame (direction `a0`, with `n0` across it) onto (`a1`, `n1`). */
function frameTurn(a0: THREE.Vector3, n0: THREE.Vector3, a1: THREE.Vector3, n1: THREE.Vector3, out: THREE.Quaternion): THREE.Quaternion {
  const basis = (a: THREE.Vector3, n: THREE.Vector3, m: THREE.Matrix4) => {
    const x = a.clone().normalize();
    const y = n.clone().addScaledVector(x, -n.dot(x)).normalize();
    m.makeBasis(x, y, x.clone().cross(y));
  };
  basis(a0, n0, _m[0]);
  basis(a1, n1, _m[1]);
  return out.setFromRotationMatrix(_m[1].multiply(_m[0].transpose()));
}

/**
 * Put the left hand flat on the side of the hip at `contact` (rest body space): the elbow
 * solved out to the side and a little back, the forearm turned so the palm faces the body,
 * and the wrist bent only as far as the fingers pointing forward and down need.
 * (The chest's own small turns in the idle are ignored: they move the hand by millimetres.)
 */
function handOnHip(figure: Figure, arm: THREE.Bone, fore: THREE.Bone, hand: THREE.Bone, contact: [number, number, number]): void {
  const fingers = _v[0].set(0.16, -0.42, 0.89).normalize();
  const palm = _v[1].set(-1, 0, 0.12).normalize();
  // The wrist: back along the hand from where the palm's middle touches, and out by the hand's half-thickness.
  const T = new THREE.Vector3(...contact).addScaledVector(fingers, -0.05).addScaledVector(palm, -0.014);
  // The elbow out to the side, barely back, so the upper arm hangs well below level.
  placeArm(figure, 1, arm, fore, hand, T, _v[2].set(1, -0.25, -0.12), fingers, palm);
}

/**
 * The left ear lobe's middle in rest body space (the arm solver mirrors it for the right hand), measured
 * once per built figure; a usual place if the figure carries no measured face.
 */
function callEar(figure: Figure): [number, number, number] {
  const data = figure.group.userData as { callEar?: [number, number, number]; wear?: WearContext };
  if (data.callEar) return data.callEar;
  const head = figure.plan.joints[BONE.head];
  let ear: [number, number, number] = [head[0] + 0.07, head[1] + 0.06, head[2] - 0.005];
  if (data.wear?.person?.human?.asset?.landmarks?.earLobeL) ear = landmarkCentre(data.wear.person, "earLobeL") as [number, number, number];
  data.callEar = ear;
  return ear;
}

/**
 * Hang a handset (its length along its own y, its face along z, in metres) on the head for a call, held
 * in the right hand: the earpiece on the right ear a little over the lobe, the mouthpiece toward the
 * corner of the mouth, its back just off the cheek. Placed by the head, not the hand, so it is at the ear
 * whatever the arm's solve leaves the wrist doing. Returns the head bone it was hung on.
 */
export function holdPhoneToEar(figure: Figure, handset: THREE.Object3D): THREE.Object3D {
  const head = figure.bones[BONE.head];
  const [lx, ly, lz] = callEar(figure);
  const joint = figure.plan.joints[BONE.head];
  // (Rest body space, from the head joint: the right ear, mirrored from the left.)
  const ear = new THREE.Vector3(-lx - joint[0], ly - joint[1] + 0.016, lz - joint[2] + 0.006);
  const down = new THREE.Vector3(0.42, -0.62, 0.66).normalize();
  const out = new THREE.Vector3(-1, 0, 0.12);
  out.addScaledVector(down, -out.dot(down)).normalize();
  const along = down.clone().negate();
  const across = new THREE.Vector3().crossVectors(along, out);
  handset.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(across, along, out));
  head.updateWorldMatrix(true, false);
  const scale = new THREE.Vector3().setFromMatrixScale(head.matrixWorld);
  const s = (scale.x + scale.y + scale.z) / 3 || 1;
  handset.scale.setScalar(1 / s);
  // (Its middle half its length down from the earpiece, and its back 1.4 cm out from the ear.)
  handset.position.copy(ear).addScaledVector(down, 0.055 / s).addScaledVector(out, 0.016 / s);
  head.add(handset);
  return head;
}

/**
 * Solve an arm (side 1 left, -1 right) so the wrist reaches `wrist` (rest body space, chest frame),
 * the elbow bending toward `pole`; the hand then points its fingers along `fingers` with its palm's
 * normal along `palm`. Directions are given for the left side and mirrored for the right.
 */
function placeArm(figure: Figure, side: 1 | -1, arm: THREE.Bone, fore: THREE.Bone, hand: THREE.Bone, wrist: THREE.Vector3, pole: THREE.Vector3, fingers: THREE.Vector3, palm: THREE.Vector3): void {
  const J = figure.plan.joints;
  const left = side > 0;
  const S = new THREE.Vector3(...J[left ? BONE.armL : BONE.armR]), E0 = new THREE.Vector3(...J[left ? BONE.foreL : BONE.foreR]), W0 = new THREE.Vector3(...J[left ? BONE.handL : BONE.handR]);
  const flip = (v: THREE.Vector3) => (left ? v.clone() : new THREE.Vector3(-v.x, v.y, v.z));
  const T = flip(wrist), F = flip(fingers).normalize(), Pm = flip(palm).normalize();
  const upper = E0.distanceTo(S), lower = W0.distanceTo(E0);
  const toT = T.clone().sub(S);
  const d = Math.min(toT.length(), (upper + lower) * 0.995);
  toT.normalize();
  const along = (upper * upper - lower * lower + d * d) / (2 * d);
  const h = Math.sqrt(Math.max(0, upper * upper - along * along));
  const bend = flip(pole).normalize();
  bend.addScaledVector(toT, -bend.dot(toT)).normalize();
  const E = S.clone().addScaledVector(toT, along).addScaledVector(bend, h);
  const W = S.clone().addScaledVector(toT, d);
  // Rest frames: each segment's direction, with the palm's normal (in to the thigh) across it.
  const restPalm = flip(new THREE.Vector3(-1, -0.17, 0.06));
  const qArm = _q[0].setFromUnitVectors(E0.clone().sub(S).normalize(), E.clone().sub(S).normalize());
  const qFore = frameTurn(W0.clone().sub(E0), restPalm, W.clone().sub(E), Pm, _q[1]);
  const qHand = frameTurn(W0.clone().sub(E0), restPalm, F, Pm, _q[2]);
  arm.quaternion.copy(qArm);
  fore.quaternion.copy(qArm).invert().multiply(qFore);
  hand.quaternion.copy(qFore).invert().multiply(qHand);
}
const _axis = new THREE.Vector3();
const _twist = new THREE.Quaternion();
const _euler = new THREE.Euler();

/**
 * Let the hair and hems swing. Call once a frame after the person has been
 * placed and posed; the pendulums take their motion from where the head and
 * hips actually are in the world, so a bob in the walk or a tilt of the head
 * reaches them.
 */
export function swingFigure(figure: Figure, wrapper: THREE.Object3D, yaw: number, dt: number, quality = 1): void {
  const { hair, cloth, headScale } = figure.swing;
  wrapper.updateMatrixWorld(true);
  const scale = figure.plan.marks.scale * wrapper.scale.x;
  if (hair) {
    // (The hair's rig reads the bones' world frames itself: gravity, the body's capsules, the pillow.)
    figure.bones[BONE.head].getWorldPosition(_place);
    hair.update(dt, _place, yaw, scale * headScale, quality);
  }
  if (cloth) {
    figure.bones[0].getWorldPosition(_place);
    cloth.update(dt, _place, yaw, scale);
  }
  figure.swing.tick(dt);
  figure.settle();
}

/**
 * Lower a figure posed with "sit" onto a seat `seat` metres above its floor,
 * and fold the legs so the soles land on the floor: the shins tip forward when
 * the legs are short for the seat, and the thighs slope down when they are long.
 */
export function seatFigure(figure: Figure, seat: number): void {
  const { joints, marks } = figure.plan;
  const bones = figure.bones;
  const hips = bones[0];
  hips.position.y = seat / marks.scale + marks.sitHeight;
  const hip = joints[0][1];
  for (const [leg, shin, foot] of [[BONE.legL, BONE.shinL, BONE.footL], [BONE.legR, BONE.shinR, BONE.footR]]) {
    // Each segment's length and its lean forward from straight down at rest (side view).
    const thigh = Math.hypot(joints[shin][1] - joints[leg][1], joints[shin][2] - joints[leg][2]);
    const thighLean = Math.atan2(joints[shin][2] - joints[leg][2], joints[leg][1] - joints[shin][1]);
    const shank = Math.hypot(joints[foot][1] - joints[shin][1], joints[foot][2] - joints[shin][2]);
    const shankLean = Math.atan2(joints[foot][2] - joints[shin][2], joints[shin][1] - joints[foot][1]);
    const ankle = joints[foot][1];
    const legY = hips.position.y + joints[leg][1] - hip;
    // The thigh nearly level, as the sit pose has it.
    let out = thighLean + 1.5;
    let drop = legY - thigh * Math.cos(out) - ankle;
    if (drop > shank) {
      // Long legs for the seat: slope the thighs down until the shins stand upright.
      out = Math.max(Math.PI / 2 - 0.6, Math.acos(Math.min(1, (legY - ankle - shank) / thigh)));
      drop = legY - thigh * Math.cos(out) - ankle;
    }
    // Short legs for it: the shins tip forward so the soles still reach the floor.
    const shinOut = Math.acos(Math.max(-1, Math.min(1, drop / shank)));
    bones[leg].rotation.x = thighLean - out;
    bones[shin].rotation.x = shankLean - bones[leg].rotation.x - shinOut;
  }
}

export type Pose = "idle" | "walk" | "sit" | "sleep" | "nap" | "lie" | "talk" | "work" | "curl" | "recline" | "sweep" | "chop" | "bite" | "reach" | "rinse" | "type" | "call" | "answer" | "read" | "listen";

/**
 * The made mattress under a sleeper's hips and feet, above the floor the bed
 * stands on. The linen tops out at half a metre and the cover over the middle
 * of the bed sits a little higher.
 */
export const MATTRESS_ABOVE_FLOOR = 0.53;

/**
 * Asleep, the person lies on the back: the wrapper is turned this far about its x axis (a
 * little short of flat, the head raised on a pillow), and set down so
 * the back, about 13 cm behind it, rests on the duvet. (The beds in the world model stand at
 * y 0 with the duvet's top at 0.53, sunk through a house's raised floor: the height is the
 * bed's own, not the floor's plus a bed's.)
 */
export const SLEEP_LIE = -Math.PI / 2 + 0.06;
/**
 * Asleep, the crown of the head is this far inside the bed's head end: past the headboard and
 * the pillow's top edge, so the head lies on the pillow, not on the headboard's rim above it.
 */
const SLEEP_HEAD = 0.24;

/**
 * Set every joint for a pose. `phase` advances with time and stride; `stride`
 * is 0 standing still and about 1 at a brisk walk.
 */
export function poseFigure(figure: Figure, pose: Pose, phase: number, stride = 0, manner = 0): void {
  const bone = (name: string): THREE.Bone => figure.bones.find((item) => item.name === name)!;
  for (const item of figure.bones) item.rotation.set(0, 0, 0);
  const hips = bone("hips");
  const rest = figure.plan.joints[0];
  hips.position.set(rest[0], rest[1], rest[2]);

  const armL = bone("armL"), armR = bone("armR");
  const foreL = bone("foreL"), foreR = bone("foreR");
  const legL = bone("legL"), legR = bone("legR");
  const shinL = bone("shinL"), shinR = bone("shinR");
  const footL = bone("footL"), footR = bone("footR");
  const spine = bone("spine"), chest = bone("chest"), neck = bone("neck"), head = bone("head");
  const handL = bone("handL"), handR = bone("handR");
  // (The standing pose turns a free leg out last; every other pose reads the legs' turns in the usual order.)
  legL.rotation.order = legR.rotation.order = "XYZ";
  const joints = figure.plan.joints;
  // The hands' shapes: relaxed unless the pose opens, lays flat or closes a hand.
  let shapeL: HandShape = "relaxed", shapeR: HandShape = "relaxed";
  /**
   * Bend a forearm forward at the elbow by `bend` (negative is up in front), swing it in
   * across the body by `inward`, and turn it about its own length by `turn` first: positive
   * turns the palm down (pronation), negative up.
   */
  const forearm = (fore: THREE.Bone, side: 1 | -1, bend: number, inward: number, turn: number): void => {
    const f = joints[side > 0 ? BONE.foreL : BONE.foreR], h = joints[side > 0 ? BONE.handL : BONE.handR];
    _axis.set(h[0] - f[0], h[1] - f[1], h[2] - f[2]).normalize();
    _twist.setFromAxisAngle(_axis, turn * side);
    _euler.set(bend, -inward * side, 0, "YXZ");
    fore.quaternion.setFromEuler(_euler).multiply(_twist);
  };

  // Arms hang: the upper arm nearly straight down by the waist, the elbow a little bent and the
  // forearm angled out (the carrying angle) so the hand clears the hip, the fingers toward the thigh.
  // (A masculine frame's narrower hips need less clearance: its arms hang closer in.)
  const fem = figure.plan.marks.feminine;
  const hang = figure.plan.marks.armAngle - (fem ? ARM_HANG : ARM_HANG * 0.4);
  const carry = fem ? CARRY : CARRY * 0.45;
  armL.rotation.z = -hang;
  armR.rotation.z = hang;
  foreL.rotation.set(-0.2, 0, carry);
  foreR.rotation.set(-0.2, 0, -carry);
  handL.rotation.set(-0.08, 0, -0.06);
  handR.rotation.set(-0.08, 0, 0.06);
  // (The forearms turned a little palm-back about their length, as arms hang: the palms face the
  // thighs and the fingers curl in toward them. In the rest turn the palms faced half forward and
  // the curled fingers read as a scoop from the front.)
  for (const [fore, side] of [[foreL, 1], [foreR, -1]] as const) {
    const f = joints[side > 0 ? BONE.foreL : BONE.foreR], h = joints[side > 0 ? BONE.handL : BONE.handR];
    _axis.set(h[0] - f[0], h[1] - f[1], h[2] - f[2]).normalize();
    fore.quaternion.multiply(_twist.setFromAxisAngle(_axis, HANG_TURN * side));
  }
  // Feet under the hips: the MakeHuman rest stands with the ankles well apart, so the legs come in
  // until the ankles are about a hip joint's width apart, and the feet turn back to stand flat.
  const stance = Math.max(0, Math.atan2(joints[BONE.footL][0] - joints[BONE.legL][0] * STANCE, joints[BONE.legL][1] - joints[BONE.footL][1]));
  const legsIn = (l: number, r: number) => {
    legL.rotation.z = -stance + l;
    legR.rotation.z = stance + r;
    footL.rotation.z = stance - l - hips.rotation.z;
    footR.rotation.z = -stance - r - hips.rotation.z;
  };
  legsIn(0, 0);
  const breath = Math.sin(phase * 0.55);
  chest.rotation.x = breath * 0.012;

  /** Seated legs: thighs level, knees together, shins down (seatFigure folds them to the floor). */
  const sitLegs = (): void => {
    legL.rotation.x = -1.5;
    legR.rotation.x = -1.5;
    // The knees together, as people sit: the thighs turned in from MakeHuman's wide rest until the
    // knees are about 1.2 hip joints' width apart, and the feet rolled back to stand flat.
    // (In a skirt or a dress the knees come closer still, so no gap opens between them to look into the skirt.)
    const hipX = joints[BONE.legL][0];
    const kx = joints[BONE.shinL][0] - hipX, ky = joints[BONE.legL][1] - joints[BONE.shinL][1];
    const together = figure.swing.cloth !== null ? SIT_KNEES_SKIRT : SIT_KNEES;
    const knees = Math.atan2(kx, ky) - Math.asin(Math.max(-0.5, Math.min(0.5, (hipX * together - hipX) / Math.hypot(kx, ky))));
    legL.rotation.z = -knees;
    legR.rotation.z = knees;
    // The shins keep MakeHuman's outward lean through the fold: tilt them in (about the thigh's
    // own length, after the knee bends) so the feet stand a little inside the knees.
    const ax = joints[BONE.footL][0] - joints[BONE.shinL][0], ay = joints[BONE.shinL][1] - joints[BONE.footL][1];
    const shins = Math.atan2(ax, ay) + 0.04;
    shinL.rotation.order = shinR.rotation.order = "YXZ";
    shinL.rotation.y = shins;
    shinR.rotation.y = -shins;
    footL.rotation.z = 0;
    footR.rotation.z = 0;
    shinL.rotation.x = 1.46;
    shinR.rotation.x = 1.46;
  };

  if (pose === "walk") {
    const swing = Math.sin(phase) * Math.min(0.5, 0.18 + stride * 0.34);
    const lift = Math.cos(phase);
    legL.rotation.x = -swing;
    legR.rotation.x = swing;
    // The knee folds as the leg comes through, then straightens to land.
    // (The left leg comes forward while cos(phase) > 0: folded the other half, the knee bent under
    // the planted foot and the swinging foot dragged along the ground, sliding at twice the walk.)
    shinL.rotation.x = Math.max(0, lift) * 0.85 * Math.min(1, stride + 0.4) + 0.05;
    shinR.rotation.x = Math.max(0, -lift) * 0.85 * Math.min(1, stride + 0.4) + 0.05;
    footL.rotation.x = swing * 0.3;
    footR.rotation.x = -swing * 0.3;
    // (The arms swing about as far as the legs, opposite them, the forearm following through forward.)
    armL.rotation.x = swing * 0.85;
    armR.rotation.x = -swing * 0.85;
    foreL.rotation.x = -0.26 - Math.max(0, -swing) * 0.62;
    foreR.rotation.x = -0.26 - Math.max(0, swing) * 0.62;
    hips.rotation.y = swing * 0.1;
    hips.rotation.z = Math.sin(phase) * 0.025;
    spine.rotation.y = -swing * 0.12;
    chest.rotation.y = -swing * 0.08;
    spine.rotation.x = 0.035;
    hips.position.y = rest[1] - 0.012 + Math.abs(Math.cos(phase)) * 0.022;
    legsIn(0, 0);
  } else if (pose === "sit") {
    sitLegs();
    // The hands rest on the thighs, palms down, the elbows by the sides.
    armL.rotation.z = -ARM_DOWN - 0.2;
    armR.rotation.z = ARM_DOWN + 0.2;
    armL.rotation.x = -0.3;
    armR.rotation.x = -0.3;
    forearm(foreL, 1, -0.9, 0.1, 1.1);
    forearm(foreR, -1, -0.9, 0.1, 1.1);
    handL.rotation.x = 0.12;
    handR.rotation.x = 0.12;
    shapeL = shapeR = "flat";
    spine.rotation.x = 0.05;
    head.rotation.y = Math.sin(phase * 0.4) * 0.1;
  } else if (pose === "sleep" || pose === "lie") {
    // On the back: one knee drawn well up and fallen a little out, the other leg long with the
    // foot turned out; one hand flat on the belly, the other arm loose on the mattress, palm
    // down; the head turned to one side on the pillow.
    // (In a skirt both legs lie nearly long: the skirt lies on the legs, from one thigh across to the
    // other, and even a knee eased up a little tore it open over that thigh.)
    const skirted = figure.swing.cloth !== null;
    // (The knee only a little up, and neither leg turned out at the hip: a knee drawn well up and
    // fallen out read from the game camera as the body lying across the bed on a slant.)
    legL.rotation.x = skirted ? -0.06 : -0.34;
    legL.rotation.y = 0.04;
    legR.rotation.x = -0.06;
    legR.rotation.y = -0.1;
    shinL.rotation.x = skirted ? 0.04 : 0.62;
    shinR.rotation.x = skirted ? 0.04 : 0.1;
    footL.rotation.x = skirted ? 0.3 : 0.05;
    footR.rotation.x = 0.4;
    footR.rotation.z = -stance;
    legR.rotation.z = stance;
    legL.rotation.z = -stance;
    if (skirted) legL.rotation.y = legR.rotation.y = 0.04;
    {
      const m = figure.plan.marks;
      // (The wrist just off the belly's front, the hand laid across it toward the other side.)
      const wrist = new THREE.Vector3(0.07, m.waistY + 0.02, m.chestFront - 0.005);
      placeArm(figure, 1, armL, foreL, handL, wrist, _v[3].set(1, -0.2, -0.5), _v[0].set(-0.9, -0.25, 0.05), _v[1].set(0, 0, -1));
      shapeL = "flat";
    }
    // (The loose arm lies along the side, not flung out.)
    armR.rotation.z = 0.3;
    armR.rotation.x = 0.05;
    forearm(foreR, -1, -0.15, -0.05, 0.9);
    shapeR = "relaxed";
    head.rotation.y = 0.4;
    head.rotation.x = 0.1;
    neck.rotation.x = 0.06;
    // "lie" is the upright frame a clip pitches back onto the bed; "sleep" lays the body down
    // itself, turned about the hips onto the back, for the mattress to carry.
    if (pose === "sleep") {
      hips.rotation.x = -Math.PI / 2;
      if (!skirted) {
        // Laid out for the night: the legs out along the bed, the knees eased up only as far as keeps
        // the feet within about two thirds of a metre of the hips (more for long legs), one knee
        // fallen out a little; the heels on the mattress with the seat (the knees settle to that).
        const sc = figure.plan.marks.scale;
        const thigh = Math.hypot(joints[BONE.shinL][1] - joints[BONE.legL][1], joints[BONE.shinL][2] - joints[BONE.legL][2]) * sc;
        const shank = Math.hypot(joints[BONE.footL][1] - joints[BONE.shinL][1], joints[BONE.footL][2] - joints[BONE.shinL][2]) * sc;
        let up = 0.15;
        for (; up < 1.0; up += 0.025) {
          const rise = thigh * Math.sin(up);
          if (thigh * Math.cos(up) + Math.sqrt(Math.max(0, shank * shank - rise * rise)) < 0.66) break;
        }
        legL.rotation.x = -up;
        legR.rotation.x = -up - 0.08;
        legL.rotation.y = 0;
        legR.rotation.y = -0.12;
        legR.rotation.z = stance + 0.12;
        shinL.rotation.x = up * 1.6;
        shinR.rotation.x = up * 1.6 + 0.15;
        footL.rotation.x = 0.55;
        footR.rotation.x = 0.5;
        footR.rotation.z = -0.1;
        settleLyingLegs(figure, pose, "knee");
      }
      settleLyingBack(figure);
      // A sleeper's slow, deep breath, in the chest and the belly. (Lying on the back, it eases the
      // chest back onto the mattress and up to where it lay, never forward off it.)
      const deep = Math.sin(phase * 0.9);
      chest.rotation.x += (deep - 1) * 0.011;
      spine.rotation.x += (deep - 1) * 0.005;
    }
  } else if (pose === "nap") {
    // Onto the side, knees drawn up, so the hip and both feet meet the mattress.
    hips.rotation.x = -Math.PI / 2;
    hips.rotation.y = 1.4;
    spine.rotation.x = 0.35;
    chest.rotation.x = 0.22;
    neck.rotation.x = 0.16;
    head.rotation.x = 0.12;
    head.rotation.z = 0.2;
    legL.rotation.x = -0.9;
    legR.rotation.x = -0.78;
    legL.rotation.z = -stance + 0.16;
    legR.rotation.z = stance + 0.06;
    shinL.rotation.x = 2.14;
    shinR.rotation.x = 2.04;
    footL.rotation.x = 0.25;
    footR.rotation.x = 0.2;
    // The upper arm lies along the side over the hip, the lower one forward on the mattress by the face.
    // (The lower arm is drawn in toward the chest, so its hand lies on the mattress rather than propping the body up.)
    armL.rotation.set(-0.55, 0.15, -hang - 0.12 + Math.sin(phase * 0.5) * 0.015);
    armR.rotation.set(-0.35, 0.1, hang + 0.3);
    foreL.rotation.x = -0.9;
    foreR.rotation.x = -1.1;
    shapeL = "flat";
    chest.rotation.x += Math.sin(phase * 0.9) * 0.02;
    settleLyingLegs(figure, pose, "hip");
    settleLyingArms(figure, pose);
  } else if (pose === "talk") {
    const beat = Math.sin(phase * 0.7);
    hips.rotation.z = 0.03;
    legsIn(0.01, -0.01);
    spine.rotation.z = -0.03;
    armL.rotation.x = -0.06;
    forearm(foreL, 1, -0.35, 0.1, 0.3);
    // The gesturing arm: the elbow by the hip, the forearm forward at the waist, the palm turned up and in.
    // The gesturing arm opens out toward the listener: the elbow clear of the side and a little
    // back, the hand forward and out at the waist, palm up and open.
    {
      const S = joints[BONE.armR];
      const m = figure.plan.marks;
      const wrist = new THREE.Vector3(Math.abs(S[0]) + 0.1, m.waistY - 0.03 + beat * 0.03, S[2] + 0.22 + beat * 0.02);
      placeArm(figure, -1, armR, foreR, handR, wrist, _v[3].set(0.55, -0.55, -0.6), _v[0].set(0.75, -0.2, 0.62), _v[1].set(-0.2, 0.9, 0.35));
      shapeR = "open";
    }
    head.rotation.y = Math.sin(phase * 0.45) * 0.18;
    head.rotation.x = Math.sin(phase * 0.9) * 0.04;
  } else if (pose === "work") {
    const tap = Math.sin(phase * 1.5);
    // Busy at a counter: leaning in a little, looking down at the hands, which work just in
    // front of the belly at its own height, the elbows bent near square and kept by the sides.
    // (The lean is taken at the hips, the legs kept upright under them, rather than as a hunch of the shoulders.)
    hips.rotation.x = 0.07;
    legL.rotation.x = legR.rotation.x = -0.07;
    spine.rotation.x = 0.03;
    chest.rotation.x = 0.01;
    neck.rotation.x = 0.1;
    head.rotation.x = 0.16;
    const S = joints[BONE.armL], E = joints[BONE.foreL], W = joints[BONE.handL];
    const upper = Math.hypot(E[0] - S[0], E[1] - S[1], E[2] - S[2]), lower = Math.hypot(W[0] - E[0], W[1] - E[1], W[2] - E[2]);
    // The elbow a little in front of the shoulder, the forearm forward and level: the hands out over
    // a counter at about the height of the belt.
    const y = S[1] - upper - 0.05;
    const z = S[2] + 0.1 + lower * 0.72;
    const fingers = _v[0].set(-0.3, 0.1, 0.95), palm = _v[1].set(-0.75, -0.62, 0.05);
    placeArm(figure, 1, armL, foreL, handL, _v[2].set(0.155, y, z), _v[3].set(0.35, -0.5, -0.8), fingers, palm);
    placeArm(figure, -1, armR, foreR, handR, new THREE.Vector3(0.145, y + 0.01 + tap * 0.012, z + 0.01), _v[3].set(0.35, -0.5, -0.8), fingers, palm);
    shapeL = shapeR = "grip";
  } else if (pose === "type") {
    // At the desk: seated, leaning in a little, both hands on the keys.
    const tap = Math.sin(phase * 1.6);
    sitLegs();
    spine.rotation.x = 0.12;
    neck.rotation.x = 0.16;
    head.rotation.x = 0.08;
    const S = joints[BONE.armL], E = joints[BONE.foreL], W = joints[BONE.handL];
    const upper = Math.hypot(E[0] - S[0], E[1] - S[1], E[2] - S[2]), lower = Math.hypot(W[0] - E[0], W[1] - E[1], W[2] - E[2]);
    const y = S[1] - upper * 0.8;
    const z = S[2] + 0.18 + lower * 0.8;
    const fingers = _v[0].set(-0.2, -0.15, 0.95), palm = _v[1].set(0, -1, 0.05);
    placeArm(figure, 1, armL, foreL, handL, _v[2].set(0.13, y, z), _v[3].set(0.35, -0.5, -0.8), fingers, palm);
    placeArm(figure, -1, armR, foreR, handR, new THREE.Vector3(0.12, y + tap * 0.01, z + 0.01), _v[3].set(0.35, -0.5, -0.8), fingers, palm);
    shapeL = shapeR = "flat";
  } else if (pose === "curl") {
    sitLegs();
    legL.rotation.x = -1.15;
    legR.rotation.x = -0.95;
    shinL.rotation.x = 1.4;
    shinR.rotation.x = 1.2;
    armL.rotation.x = -0.45;
    armR.rotation.x = -0.6;
    armL.rotation.z = -hang - 0.2;
    head.rotation.z = 0.28;
    head.rotation.x = 0.12;
    chest.rotation.x = Math.sin(phase * 0.7) * 0.03;
  } else if (pose === "recline") {
    sitLegs();
    legL.rotation.x = -1.15;
    legR.rotation.x = -1.05;
    shinL.rotation.x = 0.55;
    shinR.rotation.x = 0.4;
    spine.rotation.x = -0.55;
    chest.rotation.x = -0.16;
    head.rotation.x = -0.08;
    armL.rotation.x = -0.2;
    armR.rotation.x = -0.25;
    armL.rotation.z = -hang - 0.4;
    armR.rotation.z = hang + 0.4;
  } else if (pose === "sweep") {
    const sweep = Math.sin(phase * 1.4);
    spine.rotation.x = 0.22;
    chest.rotation.x = 0.06;
    neck.rotation.x = 0.16;
    head.rotation.x = 0.2;
    armL.rotation.x = -1.25;
    armR.rotation.x = -1.32;
    armL.rotation.z = -0.12 + sweep * 0.4;
    armR.rotation.z = 0.12 + sweep * 0.4;
    foreL.rotation.x = -0.55;
    foreR.rotation.x = -0.6;
    shapeL = shapeR = "grip";
  } else if (pose === "chop") {
    const chop = Math.sin(phase * 2.4);
    spine.rotation.x = 0.12;
    neck.rotation.x = 0.12;
    armL.rotation.x = -0.7;
    armR.rotation.x = -0.85 + chop * 0.18;
    foreL.rotation.x = -0.9;
    foreR.rotation.x = -1.05 - chop * 0.2;
    shapeL = "flat";
    shapeR = "grip";
  } else if (pose === "bite") {
    const chew = Math.sin(phase * 2.2);
    armR.rotation.x = -1.15;
    armR.rotation.z = 0.35;
    foreR.rotation.x = -1.35 + chew * 0.12;
    handR.rotation.x = -0.4;
    armL.rotation.x = -0.2;
    head.rotation.x = 0.06;
    shapeR = "grip";
  } else if (pose === "reach") {
    const pull = Math.sin(phase * 1.1);
    spine.rotation.x = 0.12;
    armR.rotation.x = -1.25 + pull * 0.15;
    armR.rotation.z = 0.15;
    foreR.rotation.x = -0.35;
    armL.rotation.x = -0.35;
    shapeR = "open";
  } else if (pose === "call") {
    const talk = Math.sin(phase * 1.4);
    // The handset at the right ear: the hand by the jaw under the ear, a little out and forward, fingers
    // up the side of the head, palm to the cheek, the elbow down and forward. (Swung up by fixed turns,
    // the fist stood out 15 to 20 cm beside the head and the handset never reached the ear.)
    const ear = callEar(figure);
    placeArm(figure, -1, armR, foreR, handR, _v[2].set(ear[0] + 0.035, ear[1] - 0.105, ear[2] + 0.035), _v[3].set(0.35, -1, 0.45), _v[0].set(-0.05, 1, 0.25), _v[1].set(-1, 0, 0.1));
    // (The head only a little turned and leaned toward the hand: turned away, the ear left the phone.)
    head.rotation.z = 0.06;
    head.rotation.y = -0.05;
    head.rotation.x = talk * 0.03;
    armL.rotation.x = -0.12;
    shapeR = "grip";
  } else if (pose === "answer") {
    const nod = Math.sin(phase * 1.8);
    armL.rotation.x = -0.35;
    armL.rotation.z = -1.15;
    foreL.rotation.x = -2.35;
    handL.rotation.x = -0.4;
    head.rotation.z = -0.18;
    head.rotation.y = 0.22;
    head.rotation.x = 0.04 + nod * 0.08;
    spine.rotation.y = 0.05;
    shapeL = "grip";
  } else if (pose === "read") {
    // The book open in both hands before the chest, a hand at each edge; the head bowed to it only
    // so far as keeps the face clear of the hair. A page is turned now and then, and the weight shifts.
    const turn = Math.max(0, Math.sin(phase * 0.35) - 0.85) / 0.15;
    spine.rotation.x = 0.06;
    hips.rotation.z = Math.sin(phase * 0.2) * 0.02;
    neck.rotation.x = 0.2;
    head.rotation.x = 0.26 + Math.sin(phase * 0.5) * 0.02;
    head.rotation.y = Math.sin(phase * 0.3) * 0.05;
    const at = bookAt(figure);
    const edge = BOOK_W / 2 / (figure.plan.marks.scale || 1);
    const fingers = _v[0].set(-0.35, 0.55, 0.55), palm = _v[1].set(-1, 0, 0.15);
    placeArm(figure, 1, armL, foreL, handL, _v[2].set(edge + 0.01 - turn * 0.06, at.y - 0.06 + turn * 0.03, at.z - 0.03), _v[3].set(0.5, -0.6, -0.4), fingers, palm);
    placeArm(figure, -1, armR, foreR, handR, new THREE.Vector3(edge + 0.01, at.y - 0.06, at.z - 0.03), _v[3].set(0.5, -0.6, -0.4), fingers, palm);
    shapeL = shapeR = "grip";
  } else if (pose === "listen") {
    const beat = Math.sin(phase * 2.2);
    hips.rotation.z = 0.04;
    spine.rotation.x = 0.08;
    neck.rotation.x = -0.06;
    head.rotation.z = 0.1 + beat * 0.05;
    head.rotation.y = 0.14;
    // Both arms easy at the sides, one hand keeping time against the thigh; the head nods along.
    head.rotation.x = 0.05 + Math.max(0, beat) * 0.09;
    armR.rotation.x = 0.02;
    foreR.rotation.x = -0.3 - Math.max(0, beat) * 0.12;
    armL.rotation.x = 0.03;
    foreL.rotation.x = -0.24;
  } else if (pose === "rinse") {
    // Lean over the basin and put both hands in it. The chest stays above the rim.
    const swish = Math.sin(phase * 1.4);
    spine.rotation.x = 0.26;
    neck.rotation.x = 0.18;
    armL.rotation.x = -0.95;
    armR.rotation.x = -1.05 + swish * 0.06;
    armL.rotation.z = -0.15;
    armR.rotation.z = 0.15;
    foreL.rotation.x = -0.85;
    foreR.rotation.x = -0.95;
    shapeL = shapeR = "open";
  } else {
    // Standing in contrapposto: the weight on one leg, its hip high and over the foot; the other
    // knee eased forward and its foot turned out; the chest tipped back the other way, the head
    // a little off level, and a slow sway through it all.
    const sway = Math.sin(phase * 0.5);
    /** Which leg bears the weight: 1 the left, -1 the right. */
    const w = manner === 3 ? -1 : 1;
    // (A skirt hangs from the pelvis: rolled as far as the bare hips are, its hem swung about 4 cm
    // toward the bearing side and the free leg showed through its other side as a slit.)
    const roll = (figure.swing.cloth !== null ? 0.035 : 0.085) + sway * 0.008;
    const hipHalf = Math.abs(joints[BONE.legL][0]);
    hips.rotation.z = w * roll;
    hips.position.x = rest[0] + w * 0.028;
    // (The standing hip rises with the roll: the body drops by as much so that foot stays down.)
    hips.position.y = rest[1] - hipHalf * Math.sin(roll);
    spine.rotation.z = -w * (0.06 + sway * 0.006);
    chest.rotation.z = -w * 0.045;
    const [free, bearing] = w > 0 ? [{ leg: legR, shin: shinR, foot: footR }, { leg: legL, shin: shinL, foot: footL }] : [{ leg: legL, shin: shinL, foot: footL }, { leg: legR, shin: shinR, foot: footR }];
    // (The bearing leg comes back to straight under its hip; the free foot stands a little out.)
    if (w > 0) legsIn(-roll - 0.008, -roll - 0.035);
    else legsIn(roll + 0.035, roll + 0.008);
    free.leg.rotation.x = -0.2;
    free.shin.rotation.x = 0.4;
    // (Foot flat, the toes a little more down than the heel: the weight is off it.)
    free.foot.rotation.x = -0.17;
    free.leg.rotation.order = "XZY";
    free.leg.rotation.y = -w * 0.16;
    bearing.leg.rotation.y = w * 0.04;
    // The arms hang loose; the one on the high hip's side swings out a little to clear it.
    armL.rotation.x = 0.03 + sway * 0.012;
    armR.rotation.x = 0.02 - sway * 0.012;
    if (w > 0) armL.rotation.z += 0.05;
    else armR.rotation.z -= 0.05;
    head.rotation.y = Math.sin(phase * 0.37) * 0.1;
    head.rotation.z = w * 0.06;
    neck.rotation.x = -0.02;
    if (manner === 1) {
      // A hand on the hip: the palm on the side of the hip over the cloth, the fingers
      // forward and down, the elbow out to the side and a little back.
      const m = figure.plan.marks;
      const y = m.waistY - HIP_REST_DROP;
      const side = (m.hipReach ?? m.waistHalf + (m.hipHalf - m.waistHalf) * 0.45 + 0.012) + 0.002;
      handOnHip(figure, armL, foreL, handL, [side, y, -0.005]);
      shapeL = "flat";
      head.rotation.z = -0.07;
      head.rotation.y += 0.12;
    } else if (manner === 2) {
      // One hand lifted, palm open, mid-remark.
      armR.rotation.x = -0.25;
      armR.rotation.z = ARM_DOWN + 0.05;
      foreR.rotation.x = -1.45;
      handR.rotation.x = -0.3;
      handR.rotation.y = -0.6;
      shapeR = "open";
      head.rotation.z = -0.09;
      chest.rotation.y = -0.08;
    } else if (manner === 3) {
      // Weight on the other leg (set above), one forearm a little lifted, head tipped.
      foreR.rotation.x = -0.35;
      head.rotation.z = -0.1;
      head.rotation.y -= 0.12;
    }
  }
  figure.hands(shapeL, shapeR);
}

/** The walking speed (m/s) at which the stride is 1 (`poseFigure`'s `stride`). */
export const WALK_STRIDE_SPEED = 2.2;
/**
 * How fast the walk's phase turns (radians a second) for a figure moving at `speed` m/s (`scale`:
 * any further scale on the figure). Each half turn is one step, in which the planted leg sweeps
 * back through twice its swing: the phase turns just fast enough that the foot on the ground keeps
 * pace with the ground. (Turned at a set rate for every person, a planted foot slid about 8 cm a
 * step at the game's walking speed, and more on short legs.)
 */
export function walkRate(figure: Figure, speed: number, scale = 1): number {
  const { joints, marks } = figure.plan;
  const leg = (joints[BONE.legL][1] - joints[BONE.footL][1]) * marks.scale * scale;
  const stride = Math.min(1.4, speed / WALK_STRIDE_SPEED);
  const swing = Math.min(0.5, 0.18 + stride * 0.34);
  // (The planted foot sweeps further than the thigh's swing alone carries it: the hips turn and roll
  // with the step and the foot rocks. 0.67 is that, measured: see test/walk.test.ts.)
  const pace = (0.67 * Math.PI * Math.min(speed, 4)) / (2 * Math.max(0.3, leg) * Math.sin(swing));
  // (Standing about, the phase still turns slowly for the idle sway.)
  const walking = Math.min(1, Math.max(0, (speed - 0.2) / 0.3));
  return 1.6 + (Math.max(1.6, pace) - 1.6) * walking;
}

/** An open book's size (metres): across both pages, and tall. */
const BOOK_W = 0.26;
const BOOK_H = 0.18;
/** Where an open book is held: below the sternum and out in front of it (figure metres before scale). */
function bookAt(figure: Figure): THREE.Vector3 {
  const m = figure.plan.marks;
  return new THREE.Vector3(0, m.ribY - 0.05, m.chestFront + 0.2);
}

function showBook(figure: Figure, open: boolean): void {
  // Held open in both hands before the chest (carried by the chest, so it stays between the hands
  // the read pose puts at its edges), its pages tipped up toward the face.
  const chest = figure.bones[BONE.chest];
  let book = chest.getObjectByName("held-book");
  if (!book && open) {
    const cover = new THREE.MeshStandardMaterial({ color: 0x8d2f2a, roughness: 0.62 });
    const paper = new THREE.MeshStandardMaterial({ color: 0xf4efe4, roughness: 0.85 });
    const group = new THREE.Group();
    // (Two halves, a little V at the spine, so it reads as an open book.)
    for (const side of [1, -1]) {
      const half = new THREE.Group();
      half.rotation.y = side * 0.14;
      const board = new THREE.Mesh(new THREE.BoxGeometry(BOOK_W / 2, BOOK_H, 0.012), cover);
      board.position.set((side * BOOK_W) / 4, 0, 0);
      board.castShadow = true;
      const pages = new THREE.Mesh(new THREE.BoxGeometry(BOOK_W / 2 - 0.012, BOOK_H - 0.012, 0.014), paper);
      pages.position.set((side * BOOK_W) / 4, 0, -0.012);
      half.add(board, pages);
      group.add(half);
    }
    group.name = "held-book";
    chest.add(group);
    book = group;
  }
  if (!book) return;
  book.visible = open;
  if (!open) return;
  const scale = figure.plan.marks.scale || 1;
  const at = bookAt(figure);
  const C = figure.plan.joints[BONE.chest];
  book.position.set(at.x - C[0], at.y - C[1], at.z - C[2]);
  // (The pages, on its near side, face up and back toward the eyes.)
  book.rotation.set(0.95, 0, 0);
  book.scale.setScalar(1 / scale);
}

/** A small thing held in a hand (made once, then shown or hidden). */
function holdInHand(figure: Figure, side: 1 | -1, name: string, show: boolean, make: () => THREE.Object3D): void {
  const hand = figure.bones[side > 0 ? BONE.handL : BONE.handR];
  let held = hand.getObjectByName(name);
  if (!held && show) {
    held = make();
    held.name = name;
    hand.add(held);
  }
  if (held) held.visible = show;
}

const PLATE_GEOMETRY = new THREE.CylinderGeometry(0.105, 0.085, 0.016, 20);
const PLATE_MATERIAL = new THREE.MeshStandardMaterial({ color: "#f3efe6", roughness: 0.45 });
const FOOD_MATERIAL = new THREE.MeshStandardMaterial({ color: "#c8873e", roughness: 0.8 });
const GREENS_MATERIAL = new THREE.MeshStandardMaterial({ color: "#6f9a4a", roughness: 0.8 });
const FORK_MATERIAL = new THREE.MeshStandardMaterial({ color: "#c9ccd1", roughness: 0.3, metalness: 0.8 });
const APPLE_MATERIAL = new THREE.MeshStandardMaterial({ color: "#b8312b", roughness: 0.5 });
const _plateAt = new THREE.Vector3();

function makeFork(): THREE.Object3D {
  const fork = new THREE.Mesh(new THREE.BoxGeometry(0.012, 0.16, 0.006), FORK_MATERIAL);
  fork.position.set(0, 0.09, 0.025);
  fork.rotation.set(0.5, 0, 0);
  return fork;
}

function makeApple(): THREE.Object3D {
  const apple = new THREE.Mesh(new THREE.SphereGeometry(0.038, 14, 10), APPLE_MATERIAL);
  apple.position.set(0, 0.08, 0.045);
  apple.castShadow = true;
  return apple;
}

/** Cooking tongs: two long arms from the grip out past the fingers, slightly open. */
function makeTongs(): THREE.Object3D {
  const group = new THREE.Group();
  for (const side of [1, -1]) {
    const arm = new THREE.Mesh(new THREE.BoxGeometry(0.008, 0.26, 0.012), FORK_MATERIAL);
    arm.position.set(side * 0.012, 0.13, 0);
    arm.rotation.z = -side * 0.05;
    group.add(arm);
  }
  group.position.set(0, 0.05, 0.03);
  group.rotation.set(0.9, 0, 0);
  return group;
}

/** A dish taken from the cupboard, held flat in the hand. */
function makeDish(): THREE.Object3D {
  const dish = new THREE.Mesh(PLATE_GEOMETRY, PLATE_MATERIAL);
  dish.castShadow = true;
  dish.position.set(0, 0.08, 0.06);
  dish.rotation.set(1.3, 0, 0);
  return dish;
}

const DIRTY_PLATE = new THREE.MeshStandardMaterial({ color: "#c4b49a", roughness: 0.78 });
const SCRAP = new THREE.MeshStandardMaterial({ color: "#8a5a32", roughness: 0.9 });

/** A meal carried from the counter: a plate with food still on it. */
function makeHeldMeal(): THREE.Object3D {
  const group = new THREE.Group();
  const dish = new THREE.Mesh(PLATE_GEOMETRY, PLATE_MATERIAL);
  dish.castShadow = true;
  group.add(dish);
  const food = new THREE.Mesh(new THREE.SphereGeometry(0.04, 10, 8), FOOD_MATERIAL);
  food.scale.set(1.2, 0.45, 1);
  food.position.set(0, 0.02, 0);
  group.add(food);
  group.position.set(0, 0.08, 0.06);
  group.rotation.set(1.3, 0, 0);
  return group;
}

/** A used dish. It stays in the hand, looking dirty, until it is washed. */
function makeDirtyDish(): THREE.Object3D {
  const group = new THREE.Group();
  const dish = new THREE.Mesh(PLATE_GEOMETRY, DIRTY_PLATE);
  dish.castShadow = true;
  group.add(dish);
  const scrap = new THREE.Mesh(new THREE.SphereGeometry(0.03, 8, 6), SCRAP);
  scrap.scale.set(1.2, 0.35, 0.9);
  scrap.position.set(0.02, 0.012, 0.01);
  group.add(scrap);
  group.position.set(0, 0.08, 0.06);
  group.rotation.set(1.3, 0, 0);
  return group;
}

function clearHeld(figure: Figure): void {
  holdInHand(figure, -1, "held-snack", false, makeApple);
  holdInHand(figure, -1, "held-meal", false, makeHeldMeal);
  holdInHand(figure, -1, "held-tongs", false, makeTongs);
  holdInHand(figure, -1, "held-fork", false, makeFork);
  holdInHand(figure, 1, "held-dish", false, makeDish);
  holdInHand(figure, 1, "held-dirty", false, makeDirtyDish);
}

/** Food taken from a fridge or counter, and a dirty dish, stay in the hands after the clip. */
function showHeld(figure: Figure, agent: Agent, clip: { clip: string; u: number; reach: number } | null): void {
  const carried = agent.carried;
  const eating = clip !== null && clip.clip === "eat" && clip.reach > 0.4;
  const tongs = clip !== null && clip.clip === "cook" && clip.reach > 0.3;
  const snackNow = clip !== null && clip.clip === "snack" && clip.u > 0.82;
  const dishNow = clip !== null && clip.clip === "dish" && clip.u > 0.7;
  const food = carried?.kind === "food" ? carried : null;
  holdInHand(figure, -1, "held-snack", (snackNow || food?.from === "fridge") && !eating, makeApple);
  holdInHand(figure, -1, "held-meal", food?.from === "counter" && !eating && !tongs, makeHeldMeal);
  holdInHand(figure, -1, "held-tongs", tongs, makeTongs);
  holdInHand(figure, 1, "held-dish", dishNow && carried?.kind !== "dish", makeDish);
  holdInHand(figure, 1, "held-dirty", carried?.kind === "dish", makeDirtyDish);
}

/** A plate set down where the meal is (world), with food on it; carried by the rig, never by a hand. */
function showPlate(rig: Rig, at: { x: number; y: number; z: number } | null): void {
  let plate = rig.wrapper.getObjectByName("meal-plate");
  if (!plate && at) {
    const group = new THREE.Group();
    const dish = new THREE.Mesh(PLATE_GEOMETRY, PLATE_MATERIAL);
    dish.castShadow = true;
    dish.receiveShadow = true;
    group.add(dish);
    const food = new THREE.Mesh(new THREE.SphereGeometry(0.045, 12, 8), FOOD_MATERIAL);
    food.scale.set(1.3, 0.45, 1);
    food.position.set(-0.02, 0.018, 0.01);
    group.add(food);
    const greens = new THREE.Mesh(new THREE.SphereGeometry(0.03, 10, 6), GREENS_MATERIAL);
    greens.scale.set(1.2, 0.5, 1);
    greens.position.set(0.04, 0.016, -0.03);
    group.add(greens);
    group.name = "meal-plate";
    rig.wrapper.add(group);
    plate = group;
  }
  if (!plate) return;
  plate.visible = at !== null;
  if (!at) return;
  rig.wrapper.updateMatrixWorld(true);
  plate.position.copy(rig.wrapper.worldToLocal(_plateAt.set(at.x, at.y, at.z)));
  plate.quaternion.copy(rig.wrapper.quaternion).invert();
  // (Undo the wrapper's scale, so the plate keeps its own size for any body.)
  const s = rig.wrapper.scale.x || 1;
  plate.scale.setScalar(1 / s);
}

/** Each figure's bones' rotations and positions, kept for a blend (reused every frame). */
const KEPT = new WeakMap<Figure, { q: THREE.Quaternion[]; p: THREE.Vector3[] }>();
const _blendQ = new THREE.Quaternion();

function keptPose(figure: Figure): { q: THREE.Quaternion[]; p: THREE.Vector3[] } {
  let kept = KEPT.get(figure);
  if (!kept) {
    kept = { q: figure.bones.map(() => new THREE.Quaternion()), p: figure.bones.map(() => new THREE.Vector3()) };
    KEPT.set(figure, kept);
  }
  figure.bones.forEach((bone, index) => {
    kept.q[index].copy(bone.quaternion);
    kept.p[index].copy(bone.position);
  });
  return kept;
}

function blendPose(figure: Figure, from: Pose, to: Pose, mix: number, phase: number, manner: number): void {
  const mannerOf = (pose: Pose) => (pose === "idle" ? manner : 0);
  if (mix >= 0.999) {
    poseFigure(figure, to, phase, 0, mannerOf(to));
    return;
  }
  if (mix <= 0.001) {
    poseFigure(figure, from, phase, 0, mannerOf(from));
    return;
  }
  poseFigure(figure, from, phase, 0, mannerOf(from));
  const start = keptPose(figure);
  poseFigure(figure, to, phase, 0, mannerOf(to));
  figure.bones.forEach((bone, index) => {
    _blendQ.copy(bone.quaternion);
    bone.quaternion.copy(start.q[index]).slerp(_blendQ, mix);
    bone.position.lerp(start.p[index], 1 - mix);
  });
}

/** The standing idle (at `phase`) blended by `mix` into the walk (at its own phase and stride). */
function blendWalk(figure: Figure, phase: number, walkPhase: number, stride: number, mix: number, manner: number): void {
  if (mix <= 0.001) {
    poseFigure(figure, "idle", phase, 0, manner);
    return;
  }
  poseFigure(figure, "idle", phase, 0, manner);
  const start = keptPose(figure);
  poseFigure(figure, "walk", walkPhase, stride, manner);
  if (mix >= 0.999) return;
  figure.bones.forEach((bone, index) => {
    _blendQ.copy(bone.quaternion);
    bone.quaternion.copy(start.q[index]).slerp(_blendQ, mix);
    bone.position.lerp(start.p[index], 1 - mix);
  });
}

/** How far from the object's center the hips stop, so a chair is sat on and a desk is sat at. */
function stopShort(clip: ReturnType<typeof resolveClip>, fixture: ReturnType<typeof fixtureOf>): number {
  if (clip === "sleep" || clip === "nap") return 0.22;
  if (clip === "tidy") return 0.95;
  if (clip === "recline") return 0.16;
  if (clip === "sit" || clip === "work") {
    if (fixture === "desk") return 0.62;
    if (fixture === "lounge") return 0.2;
    if (fixture === "bench") return 0.1;
    return 0.05;
  }
  if (clip === "eat") return 0.5;
  if (clip === "wash" || clip === "dry") return 0.58;
  // On the seat, a little toward the front rim, not down in the bowl.
  if (clip === "toilet") return 0.12;
  // In front of the basin. The rinse lean reaches the bowl; the chest does not.
  if (clip === "rinse") return 0.4;
  if (clip === "bathe") return 0.18;
  if (clip === "soak") return 0.02;
  if (clip === "call") return 0.55;
  if (clip === "read") return 0.62;
  if (clip === "listen") return 0.62;
  return 0.46;
}

/** Metres above the floor the body rests on. The floor itself is already in `surfaceY`. */
function contactHeight(clip: ReturnType<typeof resolveClip>, fixture: ReturnType<typeof fixtureOf>): number {
  if (clip === "sleep" || clip === "nap") return 0.5;
  if (clip === "soak" || fixture === "tub") return 0.3;
  // Seat rim is 0.46 above the floor. The hip mesh hangs below the joint, so the joint sits higher.
  if (clip === "toilet" || fixture === "toilet") return 0.53;
  if (clip === "recline" || fixture === "lounge") return 0.42;
  if (fixture === "bench") return 0.44;
  return 0.46;
}

/** The toilet seat's rim above the floor. */
const TOILET_RIM = 0.46;

/**
 * Metres above the floor the clothed seat meets when a clip sits on `object`: the measured pad
 * of the lounge and the chairs, the side of a bed, the toilet's rim, else the fixture's height.
 */
export function sitCushion(object: SimObject, clip: ReturnType<typeof resolveClip>): number {
  const named = namedCushion(object);
  if (named !== undefined) return named;
  if (object.kind === "bed") return cushionAboveFloor(object);
  const fixture = fixtureOf(object);
  if (fixture === "toilet" || clip === "toilet") return TOILET_RIM;
  return contactHeight(clip, fixture);
}

/** The shorter turn from angle `a` to angle `b` (a half turn goes one fixed way). */
function turnBetween(a: number, b: number): number {
  let d = (b - a) % (Math.PI * 2);
  if (d > Math.PI) d -= Math.PI * 2;
  if (d < -Math.PI) d += Math.PI * 2;
  return d;
}

function smooth(value: number): number {
  const x = Math.min(1, Math.max(0, value));
  return x * x * (3 - 2 * x);
}

export type ClipPlace = {
  u: number;
  clip: ReturnType<typeof resolveClip>;
  x: number;
  z: number;
  y: number;
  /** The wrapper's turn about its x axis: only a lie tips the whole body. */
  pitch: number;
  yaw: number;
  from: ClipPose;
  to: ClipPose;
  mix: number;
  drop: number;
  /** The seat's top above the floor the feet are on (metres). */
  cushion: number;
  /** Bend forward at the hips (radians; negative leans back), the legs kept where they are. */
  lean: number;
  /** Where the hands go at the hold (world), and how far toward them they are now. */
  hands: readonly HandGoal[];
  reach: number;
  /** The surface worked on (world y), when measured. */
  work: number | null;
  /** The piece sat on, when it is not the one used (a seat by the television). */
  seatId: string | null;
};
type ClipPose = ReturnType<typeof sampleClip>["to"];

/** The contact of a use, worked out once (per figure: the seat's depth is the body's own). */
const PLANS = new WeakMap<object, { figure: Figure | null; seatId: string | null; generation: number; plan: ContactPlan }>();

function planOf(
  action: object,
  clip: ReturnType<typeof resolveClip>,
  piece: SimObject,
  figure: Figure | null,
  probe: ContactProbe | null,
  floor: number,
  yaw: number,
  hold: { x: number; z: number },
  seated: boolean,
): ContactPlan {
  const known = PLANS.get(action);
  const generation = probe?.generation ?? 0;
  if (known && known.figure === figure && known.seatId === piece.id && known.generation === generation) return known.plan;
  const back = figure ? seatReach(figure.plan.marks) * figure.plan.marks.scale : 0.12;
  const plan = planContact(clip, piece, probe, floor, yaw, hold, back, seated);
  PLANS.set(action, { figure, seatId: piece.id, generation, plan });
  return plan;
}

const NO_HANDS: readonly HandGoal[] = [];

/** The side (+1 the person's left, -1 the right) each seat is gone round to, per plan. */
const ROUND_SIDE = new WeakMap<ContactPlan, 1 | -1 | 0>();
const _path = { x: 0, z: 0 };

/**
 * The hips' way from the use point onto the seat, `onto` of the way along. When the use point is
 * behind the seat's backrest (a chair drawn up to a desk or a table), the body goes round beside the
 * chair and sidesteps in at the end instead of passing through the back.
 */
function seatPath(
  plan: ContactPlan | null,
  useX: number,
  useZ: number,
  goalX: number,
  goalZ: number,
  yaw: number,
  onto: number,
  probe: ContactProbe | null,
  floor: number,
): { x: number; z: number } {
  _path.x = useX + (goalX - useX) * onto;
  _path.z = useZ + (goalZ - useZ) * onto;
  if (!plan || plan.back === undefined || plan.seat === null) return _path;
  const fx = Math.sin(yaw), fz = Math.cos(yaw);
  const lx = Math.cos(yaw), lz = -Math.sin(yaw);
  const behind = (goalX - useX) * fx + (goalZ - useZ) * fz;
  if (behind < plan.back + 0.04) return _path;
  let side = ROUND_SIDE.get(plan);
  if (side === undefined) {
    // The side with nothing standing there, else the nearer one.
    const clutter = (s: 1 | -1): number => {
      let count = 0;
      for (const ahead of [-0.15, 0.1]) {
        const x = goalX + lx * s * 0.46 + fx * ahead;
        const z = goalZ + lz * s * 0.46 + fz * ahead;
        if (probe && probe(null, x, z, floor + 1.4, floor + 0.12) !== null) count++;
      }
      return count;
    };
    const left = clutter(1), right = clutter(-1);
    const across = (useX - goalX) * lx + (useZ - goalZ) * lz;
    side = left < right ? 1 : right < left ? -1 : across >= 0 ? 1 : -1;
    if (left > 0 && right > 0) side = 0;
    ROUND_SIDE.set(plan, side);
  }
  if (side === 0) return _path;
  // Out to the side first (still behind the chair), forward beside it, then in over the seat.
  const wide = 0.48;
  const ax = useX + lx * side * wide;
  const az = useZ + lz * side * wide;
  const bx = goalX + lx * side * wide + fx * 0.02;
  const bz = goalZ + lz * side * wide + fz * 0.02;
  const legs = [Math.hypot(ax - useX, az - useZ), Math.hypot(bx - ax, bz - az), Math.hypot(goalX - bx, goalZ - bz)];

  // (The last leg, the sidestep in, takes the last 40% whatever its length: the drop is timed to it.)
  const first = (0.6 * legs[0]) / (legs[0] + legs[1] || 1);

  if (onto < first) {
    const k = onto / first;
    _path.x = useX + (ax - useX) * k;
    _path.z = useZ + (az - useZ) * k;
  } else if (onto < 0.6) {
    const k = (onto - first) / (0.6 - first);
    _path.x = ax + (bx - ax) * k;
    _path.z = az + (bz - az) * k;
  } else {
    const k = (onto - 0.6) / 0.4;
    _path.x = bx + (goalX - bx) * k;
    _path.z = bz + (goalZ - bz) * k;
  }
  return _path;
}

/**
 * How far the hands have reached their hold: from when the body arrives, all the way at the hold.
 * A larder's door and a stereo's knob are only touched on the way in (the door opened, the music
 * put on); the hand comes away again for the hold.
 */
function reachOf(u: number, clip?: ReturnType<typeof resolveClip>): number {
  if (clip === "snack" || clip === "listen") return smooth((u - 0.12) / 0.3) * (1 - smooth((u - 0.6) / 0.3));
  return smooth((u - 0.45) / 0.5);
}

const _rise = { x: 0, z: 0 };
/** The forward lean (radians at the hips) halfway between standing and sitting. */
const RISE_LEAN = 0.45;
/** How far ahead of the seated hips they may be while still most of the way down (metres). */
const RISE_OVER = 0.11;

/**
 * Sitting down and getting up, the hips are over the feet while the body is upright: standing, they
 * are ahead of the seat by most of a thigh, and they go back onto it only as they come down (and,
 * getting up, come forward over the feet as they rise), so the shins never stand in the seat. The
 * reach forward is the figure's own thigh, kept short of a table or desk edge ahead of the seat and of
 * the way back out to the use point.
 */
function riseForward(
  figure: Figure | null,
  plan: ContactPlan | null,
  sample: ReturnType<typeof sampleClip>,
  yaw: number,
  goalX: number,
  goalZ: number,
  useX: number,
  useZ: number,
  satOn: boolean,
): { x: number; z: number } {
  _rise.x = 0;
  _rise.z = 0;
  const marks = figure?.plan.marks;
  const thigh = marks ? Math.hypot(marks.knee[0] - marks.hip[0], marks.knee[1] - marks.hip[1], marks.knee[2] - marks.hip[2]) * marks.scale : 0.42;
  const gx = Math.sin(yaw);
  const gz = Math.cos(yaw);
  let reach = thigh * 0.85;
  // (A table's or desk's edge ahead: the body stands clear of it.)
  if (plan?.front !== undefined) reach = Math.min(reach, plan.front - 0.17);
  // (Sat on with the back to it: never further out than the use point the person came in from.)
  if (satOn) reach = Math.min(reach, (useX - goalX) * gx + (useZ - goalZ) * gz - 0.05);
  if (!(reach > 0)) return _rise;
  // (Most of the way down the hips are already over the seat's front, a hand's width ahead of where
  // they settle; the rest of the reach is the last of the rise, as the knees straighten.)
  const near = Math.min(reach, RISE_OVER);
  const drop = sample.drop;
  const ahead = drop >= 0.2 ? (near * (1 - drop)) / 0.8 : near + (reach - near) * smooth((0.2 - drop) / 0.2);
  const k = ahead * smooth(sample.onto);
  _rise.x = gx * k;
  _rise.z = gz * k;
  return _rise;
}

/**
 * The watch clip sits on a nearby chair when one is free, and stays standing in front of the
 * screen when the room has no seat close by. A meal at a table sits on the chair drawn up to it
 * (the sim walks the person to that chair), facing the table with the hands on it.
 */
function placeAtSeat(
  action: object,
  clip: "watch" | "eat",
  screen: SimObject,
  seat: SimObject | null,
  agent: Agent,
  u: number,
  sample: ReturnType<typeof sampleClip>,
  figure: Figure | null,
  probe: ContactProbe | null,
): ClipPlace {
  const anchor = seat ?? screen;
  const dx = anchor.x - anchor.useX;
  const dz = anchor.z - anchor.useZ;
  const len = Math.hypot(dx, dz) || 1;
  const fx = dx / len;
  const fz = dz / len;
  // With no seat, the watcher stays standing where the walk ended, a step back from the screen.
  const holdBack = seat ? stopShort("sit", fixtureOf(seat)) : len;
  const full = Math.max(0, len - holdBack);
  // Sat down, the body keeps the seat's own facing (the sim only picks a seat that faces the
  // screen, and a meal's chair faces its table), and the seat is measured along it.
  let yaw = Math.atan2(screen.x - anchor.x, screen.z - anchor.z);
  if (seat && clip === "watch") {
    const facing = seatFacing(seat);
    yaw = Math.atan2(facing.x, facing.z);
  }
  const story = screen.story ?? agent.story ?? 0;
  const hold = { x: anchor.useX + fx * full, z: anchor.useZ + fz * full };
  const plan = seat ? planOf(action, clip === "eat" ? "eat" : "sit", seat, figure, probe, surfaceY(hold.x, hold.z, story), yaw, hold, true) : null;
  const way = seatPath(plan, anchor.useX, anchor.useZ, plan?.hipX ?? hold.x, plan?.hipZ ?? hold.z, yaw, sample.onto, probe, surfaceY(hold.x, hold.z, story));
  const rise = seat ? riseForward(figure, plan, sample, yaw, plan?.hipX ?? hold.x, plan?.hipZ ?? hold.z, anchor.useX, anchor.useZ, false) : _rise;
  const hipX = way.x + (seat ? rise.x : 0);
  const hipZ = way.z + (seat ? rise.z : 0);
  const floor = surfaceY(hipX, hipZ, story);
  const support = seat ? (plan?.seat != null ? plan.seat - floor : sitCushion(seat, "sit")) : 0;
  const approach = Math.atan2(dx, dz);
  return {
    u,
    clip,
    x: hipX,
    z: hipZ,
    y: floor,
    pitch: 0,
    yaw: approach + turnBetween(approach, yaw) * smooth(u / 0.45),
    from: sample.from,
    to: seat ? sample.to : "idle",
    mix: sample.mix,
    drop: seat ? sample.drop : 0,
    cushion: support,
    lean: seat ? -sample.pitch + RISE_LEAN * 4 * sample.drop * (1 - sample.drop) : 0,
    hands: plan?.hands ?? NO_HANDS,
    reach: reachOf(u),
    work: plan?.work ?? null,
    seatId: seat?.id ?? null,
  };
}

/**
 * Root motion for a preset clip (exported for the facing tests). A lie keeps the back and the feet on the
 * mattress. Everything else keeps the feet on the floor, and a sit lowers the
 * hips onto the cushion instead of dropping the whole body through it. With a probe of the drawn
 * furniture, the hips go back against the backrest on the measured seat, a standing use keeps its
 * toes off the piece's front, and the hands are given what they work on.
 */
export function placeClip(
  action: Extract<Action, { type: "use" }>,
  object: SimObject,
  agent: Agent,
  figure: Figure | null,
  world: World,
  probe: ContactProbe | null = null,
): ClipPlace {
  const clip = resolveClip(action.clip, action.verb);
  const u = clipAmount(clip, action.stage, action.stageTime ?? 0);
  const sample = sampleClip(clip, u);
  if (clip === "watch") return placeAtSeat(action, clip, object, seatBeside(world, object, agent.id), agent, u, sample, figure, probe);
  if (clip === "eat" && fixtureOf(object) === "table") {
    const seat = seatBeside(world, object, agent.id, TABLE_SEAT_REACH);
    if (seat) return placeAtSeat(action, clip, object, seat, agent, u, sampleClip("sit", u), figure, probe);
  }
  if (clip === "answer") {
    const floor = surfaceY(agent.x, agent.z, agent.story ?? 0);
    return {
      u,
      clip,
      x: agent.x,
      z: agent.z,
      y: floor,
      pitch: 0,
      yaw: agent.yaw,
      from: sample.from,
      to: sample.to,
      mix: sample.mix,
      drop: 0,
      cushion: 0,
      lean: 0,
      hands: NO_HANDS,
      reach: 0,
      work: null,
      seatId: null,
    };
  }
  if (clip === "tidy") {
    // Made from beside the mattress where the person stopped (the sim's bed side), facing it, the
    // hands on the cover as measured from there.
    const floor = surfaceY(agent.x, agent.z, agent.story ?? 0);
    const yaw = Math.atan2(object.x - agent.x, object.z - agent.z);
    const plan = planOf(action, clip, object, figure, probe, floor, yaw, { x: agent.x, z: agent.z }, false);
    return {
      u,
      clip,
      x: agent.x,
      z: agent.z,
      y: floor,
      pitch: 0,
      yaw,
      from: sample.from,
      to: sample.to,
      mix: sample.mix,
      drop: 0,
      cushion: 0,
      lean: -sample.pitch,
      hands: plan.hands,
      reach: reachOf(u, clip),
      work: plan.work,
      seatId: null,
    };
  }
  const dx = object.x - object.useX;
  const dz = object.z - object.useZ;
  const len = Math.hypot(dx, dz) || 1;
  const fx = dx / len;
  const fz = dz / len;
  // (Not built yet: a typical hip height until it is.)
  const hipH = figure ? figure.plan.joints[0][1] * figure.plan.marks.scale : 0.95;
  const holdBack = stopShort(clip, fixtureOf(object));
  // A soak lies along the tub from its far end: the back against that end, the legs toward the
  // end the person climbed in at, so they stay in the tub rather than out through its side.
  const farEnd = object.block ? len + Math.abs(fx) * (object.block.sx / 2) + Math.abs(fz) * (object.block.sz / 2) - SOAK_BACK : 0;
  const full = clip === "soak" && object.block ? Math.max(0, farEnd) : Math.max(0, len - holdBack);
  const fixture = fixtureOf(object);
  const story = object.story ?? agent.story ?? 0;
  // Sat or lain on from its front (a bed from its foot, the lounge, a bench, the toilet, the
  // tub), the person turns their back to the piece and sits back onto it. A chair is drawn up to
  // a table from behind, so there (as at anything else) they face the way they came in. A placed
  // chair is walked up to from its front, like the lounge.
  // (The pieces' own yaws are not authored as facings, so the use point decides.)
  const satOn = SITS.has(clip) && (SAT_ON.has(fixture) || (fixture === "seat" && object.id.startsWith("raised-")));
  const approach = Math.atan2(dx, dz);
  const settled = satOn ? Math.atan2(-dx, -dz) : approach;
  // The turn comes first, at the use point, and is done before the body lowers onto the piece.
  const yaw = approach + turnBetween(approach, settled) * smooth(u / 0.42);
  const hold = { x: object.useX + fx * full, z: object.useZ + fz * full };
  const holdFloor = surfaceY(hold.x, hold.z, story);
  const plan = sample.lie ? null : planOf(action, clip, object, figure, probe, holdFloor, settled, hold, SEATED_CLIPS.has(clip));
  const goalX = plan?.hipX ?? hold.x;
  const goalZ = plan?.hipZ ?? hold.z;
  const way = seatPath(plan, object.useX, object.useZ, goalX, goalZ, settled, sample.onto, probe, holdFloor);
  let hipX = way.x;
  let hipZ = way.z;
  // (Halfway down or up, the chest comes forward over the knees, as it does getting out of a chair.)
  let riseLean = 0;
  if (!sample.lie && clip !== "soak" && !plan?.standing && sampleClip(clip, 1).drop > 0.5) {
    const rise = riseForward(figure, plan, sample, settled, goalX, goalZ, object.useX, object.useZ, satOn);
    hipX += rise.x;
    hipZ += rise.z;
    riseLean = RISE_LEAN * 4 * sample.drop * (1 - sample.drop);
  }
  const floor = surfaceY(hipX, hipZ, story);
  if (plan?.standing) {
    // At a desk with nothing to sit on: stood at it, the hands on its top, the legs straight.
    const floorHere = surfaceY(hipX, hipZ, story);
    return {
      u,
      clip,
      x: hipX,
      z: hipZ,
      y: floorHere,
      pitch: 0,
      yaw,
      from: "idle",
      to: "work",
      mix: smooth(u),
      drop: 0,
      cushion: 0,
      lean: 0,
      hands: plan.hands,
      reach: reachOf(u),
      work: plan.work,
      seatId: null,
    };
  }
  let support = contactHeight(clip, fixture);
  if (plan?.seat != null) support = plan.seat - holdFloor;
  else if (!sample.lie && clip !== "soak") support = sitCushion(object, clip);
  // In the tub the feet stand on its bottom, measured where the hips go.
  let basin = fixture === "tub" ? 0.12 : 0;
  if (fixture === "tub" && probe) {
    const bottom = probe(object.id, goalX, goalZ, holdFloor + 0.45, holdFloor + 0.02);
    if (bottom !== null) basin = bottom - holdFloor;
  }
  const gx = Math.sin(yaw);
  const gz = Math.cos(yaw);
  // A positive clip pitch tips the body back (head away from where it faces), a negative one
  // leans it forward over the piece. Lying, the wrapper turns the other way about its x axis;
  // anything else bends at the hips instead, the feet staying flat where they stand.
  const along = sample.lie ? hipH * Math.sin(sample.pitch) : 0;
  // (The feet stay on the room's floor until the body is over the tub: in from the use point, and
  // back out to it, the basin's height comes and goes with the way onto the hold.)
  let y = floor + basin * smooth(sample.onto);
  if (sample.lie) {
    // Feet on the mattress top, back a hand's width above it, never under the floor.
    const back = 0.12;
    y = floor + support + back - hipH * Math.cos(sample.pitch);
    if (y < floor + support) y = floor + support;
    if (y < floor) y = floor;
  }
  return {
    u,
    clip,
    // (Tipped back about the hips, the feet swing out ahead of them.)
    x: hipX + gx * along,
    z: hipZ + gz * along,
    y,
    pitch: sample.lie ? -sample.pitch : 0,
    yaw,
    from: sample.from,
    to: sample.to,
    mix: sample.mix,
    drop: sample.drop,
    cushion: clip === "soak" ? 0.02 : support,
    lean: sample.lie ? 0 : -sample.pitch + riseLean,
    hands: plan?.hands ?? NO_HANDS,
    reach: reachOf(u, clip),
    work: plan?.work ?? null,
    seatId: null,
  };
}

const LYING = new Set(["sleep", "nap", "recline"]);
/** Soaking, the hips are this far in from the tub's far end (the back against the end). */
const SOAK_BACK = 0.42;
/** Pieces a person sits or lies on from the front, with their back to the piece. */
const SAT_ON = new Set<string>(["bed", "lounge", "bench", "toilet", "tub"]);
/** Clips that sit or lie on the piece (a bed is also made standing at its foot, facing it). */
const SITS = new Set<string>(["sit", "sleep", "nap", "recline", "toilet", "soak"]);

/** Fold the seat onto `cushion`, then ease from the clip pose toward it by `drop`. */
function blendSeat(figure: Figure, cushion: number, drop: number): void {
  const fold = seatFold(figure, cushion);
  const bones = figure.bones;
  const hips = bones[BONE.hips];
  hips.position.y += (fold.hipY - hips.position.y) * drop;
  SEAT_LEGS.forEach((index, at) => {
    bones[index].quaternion.slerp(fold.legs[at], drop);
  });
}

const SEAT_LEGS = [BONE.legL, BONE.legR, BONE.shinL, BONE.shinR] as const;
/** The seated legs folded onto each cushion height (to the half centimetre), per figure: solved once. */
const FOLDS = new WeakMap<Figure, Map<number, { hipY: number; legs: THREE.Quaternion[] }>>();

function seatFold(figure: Figure, cushion: number): { hipY: number; legs: THREE.Quaternion[] } {
  let folds = FOLDS.get(figure);
  if (!folds) {
    folds = new Map();
    FOLDS.set(figure, folds);
  }
  const key = Math.round(cushion * 200);
  let fold = folds.get(key);
  if (!fold) {
    // (Solved on the plain sit, the pose every seated clip's legs share, then the pose is put back.)
    const kept = keptPose(figure);
    poseFigure(figure, "sit", 0, 0, 0);
    foldSeat(figure.bones, figure.plan, key / 200);
    fold = { hipY: figure.bones[BONE.hips].position.y, legs: SEAT_LEGS.map((index) => figure.bones[index].quaternion.clone()) };
    folds.set(key, fold);
    figure.bones.forEach((bone, index) => {
      bone.quaternion.copy(kept.q[index]);
      bone.position.copy(kept.p[index]);
    });
  }
  return fold;
}

/** The most a standing body bends at the hips to reach its work (radians, the clip's lean included). */
const STAND_HINGE = 0.72;
/** The same for work at about the waist's height or above. */
const STAND_HINGE_HIGH = 0.5;
/** The most the knees give to lower a standing body toward low work (radians at the hip). */
const STAND_KNEE = 0.55;

/**
 * Clips whose hands go to the body itself (the head) rather than to the piece. (Not the call: its pose
 * puts the hand by the jaw under the measured ear, where holdPhoneToEar hangs the handset.)
 */
const REACH_CLIPS = new Set<string>(["bathe"]);
const _xAxis = new THREE.Vector3(1, 0, 0);
const _hingeQ = new THREE.Quaternion();
const _hipWas = new THREE.Quaternion();
const _legFix = new THREE.Quaternion();
const _hipAt = new THREE.Vector3();
const _shoulder = new THREE.Vector3();
const _aim = new THREE.Vector3();
const _arm = new THREE.Vector3();
const _swing = new THREE.Vector3();
const _goal = new THREE.Vector3();
const _pole = new THREE.Vector3();
const _headAt = new THREE.Vector3();

/** Stand the lower sole on the floor the clip set the body on (a bend or a knee's give moves them). */
function groundSoles(rig: Rig, figure: Figure): void {
  rig.wrapper.position.y = rig.visualY;
  rig.wrapper.position.y = rig.visualY - soleAboveOrigin(rig.wrapper, figure);
}

/** Bend at the hips by `lean` (forward positive), the legs keeping their turn in the world. */
function hingeHips(figure: Figure, lean: number): void {
  if (Math.abs(lean) < 1e-4) return;
  const hips = figure.bones[BONE.hips];
  _hipWas.copy(hips.quaternion);
  hips.quaternion.premultiply(_hingeQ.setFromAxisAngle(_xAxis, lean));
  _legFix.copy(hips.quaternion).invert().multiply(_hipWas);
  figure.bones[BONE.legL].quaternion.premultiply(_legFix);
  figure.bones[BONE.legR].quaternion.premultiply(_legFix);
}

/**
 * A hand's goal now (world): the hold's point with the small working motion of the clip over it
 * (keys tapped, water swished, the cover smoothed, the pan stirred), or a point on the body.
 */
function handGoal(figure: Figure, clip: ClipPlace, goal: HandGoal | null, side: 1 | -1, phase: number, out: THREE.Vector3): THREE.Vector3 {
  const fx = Math.sin(clip.yaw), fz = Math.cos(clip.yaw);
  const lx = Math.cos(clip.yaw), lz = -Math.sin(clip.yaw);
  let ahead = 0, up = 0, across = 0;
  if (goal) out.set(goal.x, goal.y, goal.z);
  else {
    // At the head: both sides of it for a wash in the shower.
    figure.bones[BONE.head].getWorldPosition(_headAt);
    out.copy(_headAt);
    across = side * 0.1;
    up = 0.09;
    ahead = -0.01 + Math.sin(phase * 3 + side) * 0.02;
    up += Math.cos(phase * 3 + side) * 0.02;
  }
  if (clip.clip === "work") up += Math.max(0, Math.sin(phase * 7 + side * 1.7)) * 0.012;
  else if (clip.clip === "eat" && side < 0 && goal) {
    // A bite: from the plate up to the mouth, a pause, and down again.
    const lift = smooth((Math.sin(phase * 0.9) - 0.1) / 0.8);
    figure.bones[BONE.head].getWorldPosition(_headAt);
    out.lerp(_headAt.set(_headAt.x + fx * 0.1, _headAt.y - 0.035, _headAt.z + fz * 0.1), lift * 0.92);
  }
  else if (clip.clip === "rinse") {
    across += Math.sin(phase * 2.2) * 0.03 * side;
    up += Math.sin(phase * 4.4) * 0.012;
  } else if (clip.clip === "cook" && side < 0) {
    ahead += Math.cos(phase * 2.2) * 0.035;
    across += Math.sin(phase * 2.2) * 0.035;
  } else if (clip.clip === "tidy") {
    across += Math.sin(phase * 0.9) * 0.14;
    ahead += Math.cos(phase * 0.9) * 0.04;
  } else if (clip.clip === "wash" || clip.clip === "dry") {
    if (side < 0) ahead += Math.sin(phase * 1.3) * 0.05;
  }
  out.x += fx * ahead + lx * across;
  out.z += fz * ahead + lz * across;
  out.y += up;
  return out;
}

/**
 * Bring the hands to what they use: bend at the hips first, as far as the hands need to reach
 * their work at arm's length (or by the clip's own lean), then solve each arm onto its goal.
 */
function settleReach(rig: Rig, figure: Figure, clip: ClipPlace, standing: boolean): void {
  const bones = figure.bones;
  hingeHips(figure, clip.lean);
  if (standing) groundSoles(rig, figure);
  if (clip.hands.length === 0 && !REACH_CLIPS.has(clip.clip)) return;
  const weight = clip.reach;
  if (weight <= 0.001) return;
  rig.wrapper.updateMatrixWorld(true);
  const goals: [HandGoal | null, HandGoal | null] = [null, null];
  for (const goal of clip.hands) goals[goal.side > 0 ? 0 : 1] = goal;
  const sides: (1 | -1)[] = REACH_CLIPS.has(clip.clip) ? [1, -1] : clip.hands.map((goal) => goal.side);
  if (clip.hands.length > 0) {
    // The lean: the least bend that brings the shoulders within reach of the work.
    bones[BONE.hips].getWorldPosition(_hipAt);
    bones[BONE.armL].getWorldPosition(_shoulder);
    bones[BONE.armR].getWorldPosition(_arm);
    _shoulder.add(_arm).multiplyScalar(0.5);
    const J = figure.plan.joints;
    const scale = figure.plan.marks.scale * (rig.wrapper.scale.x || 1);
    const length = (Math.hypot(J[BONE.foreL][0] - J[BONE.armL][0], J[BONE.foreL][1] - J[BONE.armL][1], J[BONE.foreL][2] - J[BONE.armL][2]) +
      Math.hypot(J[BONE.handL][0] - J[BONE.foreL][0], J[BONE.handL][1] - J[BONE.foreL][1], J[BONE.handL][2] - J[BONE.foreL][2])) * scale;
    _aim.set(0, 0, 0);
    for (const side of sides) _aim.add(handGoal(figure, clip, goals[side > 0 ? 0 : 1], side, rig.phase, _goal));
    _aim.multiplyScalar(1 / sides.length);
    const kx = Math.cos(clip.yaw), kz = -Math.sin(clip.yaw);
    _arm.copy(_shoulder).sub(_hipAt);
    let best = 0;
    for (let step = 0; step <= 24; step++) {
      const lean = step * 0.045;
      // (The shoulder swung forward about the hips' left-right axis by `lean`.)
      const c = Math.cos(lean), s = Math.sin(lean), dot = _arm.x * kx + _arm.z * kz;
      _swing.set(
        _arm.x * c - kz * _arm.y * s + kx * dot * (1 - c),
        _arm.y * c + (kz * _arm.x - kx * _arm.z) * s,
        _arm.z * c + kx * _arm.y * s + kz * dot * (1 - c),
      ).add(_hipAt);
      best = lean;
      if (_swing.distanceTo(_aim) <= length * 0.92) break;
    }
    // Standing, the hips bend only so far (with the clip's own lean, about a third of a right angle
    // all told): what the hands still lack, the knees give, lowering the body with the back kept up,
    // as people stoop to a low drawer or a bed's cover rather than folding in two.
    // (Work at the waist or above, a grill or a counter, takes a lesser bend: the head stays up.)
    const low = clip.work !== null && clip.work < _hipAt.y - 0.3;
    const room = standing ? Math.max(0, (low ? STAND_HINGE : STAND_HINGE_HIGH) - Math.max(0, clip.lean)) : 0.45;
    const hip = Math.min(best, room);
    hingeHips(figure, hip * weight);
    if (standing) {
      rig.wrapper.updateMatrixWorld(true);
      bones[BONE.armL].getWorldPosition(_shoulder);
      bones[BONE.armR].getWorldPosition(_arm);
      _shoulder.add(_arm).multiplyScalar(0.5);
      // Lowering only helps when the work is below the reach: how far the shoulders must come down
      // for the hands, at the work's distance ahead, to get to it. (Work out of reach ahead is not
      // squatted toward: the arms reach as far as they go.)
      const ahead = Math.hypot(_aim.x - _shoulder.x, _aim.z - _shoulder.z);
      const arm = length * 0.9;
      const short = ahead < arm ? _shoulder.y - _aim.y - Math.sqrt(arm * arm - ahead * ahead) : 0;
      const thigh = Math.hypot(J[BONE.shinL][0] - J[BONE.legL][0], J[BONE.shinL][1] - J[BONE.legL][1], J[BONE.shinL][2] - J[BONE.legL][2]) * scale;
      // A knee bend of `a` (the thigh forward, the shin back twice as far, the foot level) lowers the
      // hips by about twice the thigh's (1 - cos a), the feet staying under them. Only a give: a
      // deeper stoop is the hips' hinge, never a squat with the back upright.
      const a = short > 0 ? Math.min(STAND_KNEE, Math.acos(Math.max(-1, 1 - short / (2 * thigh)))) * weight : 0;
      if (a > 0.005) {
        for (const [leg, shin, foot] of [[BONE.legL, BONE.shinL, BONE.footL], [BONE.legR, BONE.shinR, BONE.footR]]) {
          bones[leg].rotateX(-a);
          bones[shin].rotateX(a * 2);
          bones[foot].rotateX(-a);
        }
      }
      groundSoles(rig, figure);
    }
    rig.wrapper.updateMatrixWorld(true);
  }
  const fx = Math.sin(clip.yaw), fz = Math.cos(clip.yaw);
  for (const side of sides) {
    const left = side > 0;
    const goal = handGoal(figure, clip, goals[left ? 0 : 1], side, rig.phase, _goal);
    // The elbow down, out to its own side and a little back.
    _pole.set(Math.cos(clip.yaw) * side * 0.8 - fx * 0.35, -0.6, -Math.sin(clip.yaw) * side * 0.8 - fz * 0.35);
    reachArm(bones[left ? BONE.armL : BONE.armR], bones[left ? BONE.foreL : BONE.foreR], bones[left ? BONE.handL : BONE.handR], goal, _pole, weight);
  }
}

/** How far the seat reaches behind the hip joint, including a thin layer of cloth. */
function seatReach(marks: Landmarks): number {
  const fatUp = Math.max(marks.fat, 0);
  const muscle = Math.max(marks.muscle, 0);
  return 0.045 + 0.02 * fatUp + 0.075 * (1 + 0.4 * fatUp + 0.1 * muscle) - 0.004;
}

/** Points on a shoe, in the foot bone's rest frame, that can meet the mattress. */
function footProbes(marks: Landmarks, side: 1 | -1): [number, number, number][] {
  const ankleY = marks.ankle[1];
  const ankleZ = marks.ankle[2];
  const heelZ = marks.heel[2];
  const toeZ = marks.toe[2];
  const rel = (y: number, z: number, x = 0): [number, number, number] => [x, y - ankleY, z - ankleZ];
  return [
    rel(0.001, heelZ - 0.025),
    rel(marks.lift + 0.02, heelZ - 0.03),
    rel(0.015, toeZ - 0.07, side * 0.046),
    rel(0.015, toeZ - 0.07, -side * 0.032),
    rel(0.02, (heelZ + toeZ) * 0.5, side * 0.04),
  ];
}

function probeGroup(group: THREE.Object3D, bone: THREE.Object3D, x: number, y: number, z: number): THREE.Vector3 {
  const point = bone.localToWorld(new THREE.Vector3(x, y, z));
  group.worldToLocal(point);
  return point.multiplyScalar(group.scale.x || 1);
}

export type LieSupport = {
  /** Metres from the figure origin down to where the hips and feet meet the bed. */
  y: number;
  hipX: number;
  hipZ: number;
  hipY: number;
  footY: number;
  /** Along the body, toward the feet, of the foot that meets the bed. */
  footZ: number;
};

/**
 * Where a posed sleep or nap clip meets a flat mattress, in the figure's own
 * metres. Call after `poseFigure` and a matrix update.
 */
export function lieSupport(figure: Figure): LieSupport {
  const group = figure.group;
  const hips = figure.bones[BONE.hips];
  const joint = probeGroup(group, hips, 0, 0, 0);
  const seat = seatSet(figure);
  const soles = soleSet(figure);
  if (seat && soles) {
    // Measured on the skinned mesh itself.
    group.updateMatrixWorld(true);
    const frame = groupFrame(figure).clone();
    const hipY = lowestIn(seat, frame).y;
    const foot = lowestIn(soles, frame);
    return { y: (hipY + foot.y) / 2, hipX: joint.x, hipZ: joint.z, hipY, footY: foot.y, footZ: foot.z };
  }
  // (A bare skeleton: the plan's landmarks.)
  const marks = figure.plan.marks;
  const bone = (name: string): THREE.Object3D => figure.bones.find((item) => item.name === name)!;
  const reach = seatReach(marks);
  const side = marks.hipHalf + 0.012;
  const hipPts = [
    probeGroup(group, hips, 0, -0.01, -reach),
    probeGroup(group, hips, side, -0.02, -0.04),
    probeGroup(group, hips, -side, -0.02, -0.04),
  ];
  const feet = (["footL", "footR"] as const).flatMap((name, index) =>
    footProbes(marks, index === 0 ? 1 : -1).map((probe) => probeGroup(group, bone(name), probe[0], probe[1], probe[2])),
  );
  const hipY = Math.min(...hipPts.map((point) => point.y));
  let footY = Infinity;
  let footZ = 0;
  for (const point of feet) {
    if (point.y < footY) {
      footY = point.y;
      footZ = point.z;
    }
  }
  return { y: (hipY + footY) / 2, hipX: joint.x, hipZ: joint.z, hipY, footY, footZ };
}

/** Knee bends that put each foot on the seat's plane, solved once per figure and lying pose. */
const LIE_KNEES = new WeakMap<Figure, Map<string, [number, number]>>();

/**
 * Lying on the back or the side: turn one joint of each leg until that foot's lowest point meets
 * the plane the seat rests on, so the hips and both feet lie on the mattress. On the back that
 * is the knee (the shin about it); on the side, the leg's swing out from the hip, which there
 * moves the foot up and down.
 */
function settleLyingLegs(figure: Figure, pose: string, joint: "knee" | "hip"): void {
  const seat = seatSet(figure);
  if (!seat) return;
  const pick = (bone: THREE.Bone) => ({
    get: () => (joint === "knee" ? bone.rotation.x : bone.rotation.z),
    set: (value: number) => {
      if (joint === "knee") bone.rotation.x = value;
      else bone.rotation.z = value;
    },
  });
  const shins = joint === "knee" ? [pick(figure.bones[BONE.shinL]), pick(figure.bones[BONE.shinR])] : [pick(figure.bones[BONE.legL]), pick(figure.bones[BONE.legR])];
  let solved = LIE_KNEES.get(figure)?.get(pose);
  if (!solved) {
    const group = figure.group;
    const frame = (): THREE.Matrix4 => {
      group.updateMatrixWorld(true);
      return groupFrame(figure).clone();
    };
    const result: [number, number] = [shins[0].get(), shins[1].get()];
    for (const [index, side] of [[0, 1], [1, -1]] as const) {
      const sole = soleSet(figure, side);
      if (!sole) continue;
      const shin = shins[index];
      const start = shin.get();
      const footAt = (bend: number): number => {
        shin.set(bend);
        const f = frame();
        return lowestIn(sole, f).y - lowestIn(seat, f).y;
      };
      // More bend brings the foot down toward the mattress while the thigh is raised.
      let lo = joint === "knee" ? Math.max(0, start - 1.2) : start - 1.2;
      let hi = joint === "knee" ? Math.min(2.6, start + 1.2) : start + 1.2;
      if (footAt(lo) * footAt(hi) > 0) {
        result[index] = Math.abs(footAt(lo)) < Math.abs(footAt(hi)) ? lo : hi;
      } else {
        const rising = footAt(lo) < 0;
        for (let step = 0; step < 18; step++) {
          const mid = (lo + hi) / 2;
          const gap = footAt(mid);
          if ((gap < 0) === rising) lo = mid;
          else hi = mid;
        }
        result[index] = (lo + hi) / 2;
      }
      shin.set(start);
    }
    solved = result;
    let poses = LIE_KNEES.get(figure);
    if (!poses) {
      poses = new Map();
      LIE_KNEES.set(figure, poses);
    }
    poses.set(pose, solved);
  }
  shins[0].set(solved[0]);
  shins[1].set(solved[1]);
}

/** The backward bend of the spine and chest that lays each figure's shoulders on the mattress. */
const LIE_BACK = new WeakMap<Figure, number>();

/**
 * Lying on the back, the shoulder blades rest on the mattress with the seat: a figure whose back
 * curves forward off it (a round seat, a straight spine) is eased back at the spine and the chest,
 * as little as does, until its chest comes down to the seat's plane.
 */
function settleLyingBack(figure: Figure): void {
  const seat = seatSet(figure);
  const upper = skinSet(figure, "chestBack", [figure.bones[BONE.chest]], () => true, 3);
  if (!seat || !upper) return;
  const spine = figure.bones[BONE.spine];
  const chest = figure.bones[BONE.chest];
  let turn = LIE_BACK.get(figure);
  if (turn === undefined) {
    const s0 = spine.rotation.x, c0 = chest.rotation.x;
    const gap = (t: number): number => {
      spine.rotation.x = s0 + t / 2;
      chest.rotation.x = c0 + t / 2;
      figure.group.updateMatrixWorld(true);
      const frame = groupFrame(figure).clone();
      const value = lowestIn(upper, frame).y - lowestIn(seat, frame).y;
      spine.rotation.x = s0;
      chest.rotation.x = c0;
      return value;
    };
    turn = 0;
    // (Backward is toward the mattress for a body on its back: the chest's turn about x the less.)
    while (turn > -0.5 && gap(turn) > 0.012) turn -= 0.02;
    LIE_BACK.set(figure, turn);
  }
  spine.rotation.x += turn / 2;
  chest.rotation.x += turn / 2;
  // (The head keeps the lie the pose gave it: the pillow carries it, not the shoulders' settling. Tipped
  // back with the chest, the chin rose and the hair in front was lifted off the chest.)
  figure.bones[BONE.neck].rotation.x -= turn;
}

/** The turn each arm is given (about x and z at the shoulder, and the elbow's bend) to keep it off the mattress, per pose. */
const LIE_ARMS = new WeakMap<Figure, Map<string, number[]>>();
/** (Legs are turned at the hip in their own sideways swing, z; arms at the shoulder, x and z; both bend at the elbow or knee.) */

/**
 * Lying on the side, the lower arm lies on the mattress beside the body, never under it: an arm
 * that reaches lower than the seat (a broad shoulder, a long arm) would prop the whole body up off
 * the mattress. It is turned at the shoulder and the elbow, as little as does, until it rests no
 * lower than the seat.
 */
function settleLyingArms(figure: Figure, pose: string): void {
  const seat = seatSet(figure);
  if (!seat) return;
  const sides = [
    [BONE.armL, BONE.foreL, BONE.handL],
    [BONE.armR, BONE.foreR, BONE.handR],
    [BONE.legL, BONE.shinL, BONE.footL],
    [BONE.legR, BONE.shinR, BONE.footR],
  ] as const;
  const spine = figure.bones[BONE.spine];
  const chest = figure.bones[BONE.chest];
  let solved = LIE_ARMS.get(figure)?.get(pose);
  if (!solved) {
    const group = figure.group;
    const result = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    // First the trunk: broad shoulders on narrow hips put the under shoulder lower than the hip, and
    // the body would rest on the shoulder with the hips up in the air. The spine bends sideways
    // (whichever of its turns does it) until the chest rests on the seat's plane; narrow shoulders on
    // wide hips bend it the other way, so the shoulder comes down onto the mattress as well.
    // (The chest and the shoulders: an upper arm's top is the shoulder a side-lying body rests on.)
    const upper = skinSet(figure, "chestShoulders", [chest, figure.bones[BONE.armL], figure.bones[BONE.armR]], () => true, 3);
    if (upper) {
      const y0 = spine.rotation.y, z0 = spine.rotation.z, cy0 = chest.rotation.y, cz0 = chest.rotation.z;
      const gap = (axis: "y" | "z", turn: number): number => {
        spine.rotation[axis] = (axis === "y" ? y0 : z0) + turn / 2;
        chest.rotation[axis] = (axis === "y" ? cy0 : cz0) + turn / 2;
        group.updateMatrixWorld(true);
        const frame = groupFrame(figure).clone();
        const value = lowestIn(seat, frame).y - lowestIn(upper, frame).y;
        spine.rotation.set(spine.rotation.x, y0, z0);
        chest.rotation.set(chest.rotation.x, cy0, cz0);
        return value;
      };
      if (Math.abs(gap("z", 0)) > 0.012) {
        let best: [number, number] | null = null;
        for (let step = 1; step <= 20 && !best; step++) {
          for (const [axis, sign] of [[0, 1], [0, -1], [1, 1], [1, -1]] as const) {
            if (Math.abs(gap(axis ? "y" : "z", sign * step * 0.03)) <= 0.012) {
              best = [axis, sign * step * 0.03];
              break;
            }
          }
        }
        if (best) result[12 + best[0]] = best[1];
      }
      spine.rotation[result[12] !== 0 ? "z" : "y"] += (result[12] || result[13]) / 2;
      chest.rotation[result[12] !== 0 ? "z" : "y"] += (result[12] || result[13]) / 2;
    }
    sides.forEach((bones, index) => {
      const set = skinSet(figure, `limb${bones[0]}`, bones.map((bone) => figure.bones[bone]), () => true, 3);
      if (!set) return;
      const arm = figure.bones[bones[0]];
      const fore = figure.bones[bones[1]];
      const x0 = arm.rotation.x;
      const z0 = arm.rotation.z;
      const f0 = fore.rotation.x;
      // (A leg's shoe stays on the seat's plane, where the legs' own solve put it, when it can: only
      // the thigh and the knee are drawn up off the mattress. Else the shoe may come up with them.)
      const shoe = index < 2 ? null : skinSet(figure, `shoe${bones[2]}`, [figure.bones[bones[2]]], () => true, 3);
      let keepShoe = shoe !== null;
      const below = (dx: number, dz: number, df: number): number => {
        arm.rotation.x = x0 + dx;
        arm.rotation.z = z0 + dz;
        fore.rotation.x = f0 + df;
        group.updateMatrixWorld(true);
        const frame = groupFrame(figure).clone();
        const seatY = lowestIn(seat, frame).y;
        const under = seatY - lowestIn(set, frame).y;
        if (shoe && keepShoe && (dx !== 0 || dz !== 0 || df !== 0) && Math.abs(lowestIn(shoe, frame).y - seatY) > 0.015) return Infinity;
        return under;
      };
      if (below(0, 0, 0) > (index < 2 ? 0.004 : 0.01)) {
        let best: number[] | null = null;
        for (let pass = 0; pass < 2 && !best; pass++) {
          keepShoe = shoe !== null && pass === 0;
          let bestCost = Infinity;
          for (let i = -5; i <= 5; i++) {
            for (let j = -5; j <= 5; j++) {
              for (let k = -3; k <= 4; k++) {
                const dx = i * 0.2, dz = j * 0.2, df = k * 0.25;
                const cost = dx * dx + dz * dz + 0.5 * df * df;
                if (cost >= bestCost) continue;
                if (below(dx, dz, df) <= (index < 2 ? 0.004 : 0.01)) {
                  best = [dx, dz, df];
                  bestCost = cost;
                }
              }
            }
          }
        }
        if (best) result.splice(index * 3, 3, ...best);
      }
      arm.rotation.x = x0;
      arm.rotation.z = z0;
      fore.rotation.x = f0;
    });
    solved = result;
    let poses = LIE_ARMS.get(figure);
    if (!poses) {
      poses = new Map();
      LIE_ARMS.set(figure, poses);
    }
    poses.set(pose, solved);
    // (The trunk's bend was left in place for the arms' solve: it is taken off, and all put on below.)
    spine.rotation[solved[12] !== 0 ? "z" : "y"] -= (solved[12] || solved[13]) / 2;
    chest.rotation[solved[12] !== 0 ? "z" : "y"] -= (solved[12] || solved[13]) / 2;
  }
  spine.rotation.z += solved[12] / 2;
  chest.rotation.z += solved[12] / 2;
  spine.rotation.y += solved[13] / 2;
  chest.rotation.y += solved[13] / 2;
  sides.forEach((bones, index) => {
    figure.bones[bones[0]].rotation.x += solved[index * 3];
    figure.bones[bones[0]].rotation.z += solved[index * 3 + 1];
    figure.bones[bones[1]].rotation.x += solved[index * 3 + 2];
  });
}

/**
 * Beds and lounges measured for lying (by where they stand and how they are turned): a moved or
 * turned piece is measured anew, and every plan is let go on a build edit (a wall or a neighbour moved).
 */
const LIE_PLANS = new Map<string, LiePlan>();
let lieRevision = -1;

function liePlanOf(object: SimObject, probe: ContactProbe, floor: number, lounge: boolean): LiePlan | null {
  const key = `${object.id}|${object.x.toFixed(2)},${object.z.toFixed(2)},${object.yaw.toFixed(2)}|${lounge ? 1 : 0}|${floor.toFixed(2)}|${probe.generation ?? 0}`;
  const known = LIE_PLANS.get(key);
  if (known) return known;
  const plan = planLie(object, probe, floor, lounge);
  if (plan) {
    if (LIE_PLANS.size > 200) LIE_PLANS.clear();
    LIE_PLANS.set(key, plan);
  }
  return plan;
}

/**
 * A lying pose measured on the figure itself, at yaw 0 with the wrapper at the origin (world metres):
 * the lowest point of the seat (what rests on the mattress), where the head touches down, and the
 * bend of the chest and neck that lifts the head onto a pillow standing `lift` above the mattress.
 */
type LieFit = {
  seatY: number;
  seatX: number;
  seatZ: number;
  headX: number;
  headZ: number;
  axis: "x" | "z";
  bend: number;
  /** The whole body's reach at yaw 0 (the wrapper at the origin): across (x) and along (z). */
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
};
const LIE_FITS = new WeakMap<Figure, Map<string, LieFit>>();
const LIFT_BONES = [BONE.neck, BONE.head] as const;

function bendHead(figure: Figure, axis: "x" | "z", bend: number): void {
  if (bend === 0) return;
  for (const index of LIFT_BONES) figure.bones[index].rotation[axis] += bend / LIFT_BONES.length;
}

/**
 * Draw the legs further up (more bend at the hips and the knees) for a seat too short to lie out on,
 * or (negative) let them out longer, so the knees do not reach past a narrow seat's front.
 */
function curlLegs(figure: Figure, extra: number, settle = true): void {
  if (extra === 0) return;
  for (const [leg, shin] of [[BONE.legL, BONE.shinL], [BONE.legR, BONE.shinR]] as const) {
    figure.bones[leg].rotation.x -= extra;
    figure.bones[shin].rotation.x = Math.max(0.2, Math.min(2.5, figure.bones[shin].rotation.x + extra * (extra > 0 ? 0.4 : 1.2)));
  }
  // (The legs swung at the hip again so both feet still rest on the seat's plane.)
  if (settle) {
    settleLyingLegs(figure, `nap|${extra.toFixed(2)}`, "hip");
    settleLyingArms(figure, `nap|${extra.toFixed(2)}`);
  }
}

/** How the side-lying legs are let out (negative) or drawn up (positive), tried in turn. */
const CURLS = [-0.55, -0.4, -0.25, 0, 0.25, 0.5] as const;

/** Across (x) and along (z) the reach of a set's posed points (world space). */
function extentOf(set: SkinSet): { minX: number; maxX: number; minZ: number; maxZ: number } {
  const { bones, weights, points } = set;
  let minX = Infinity, maxX = -Infinity, minZ = Infinity, maxZ = -Infinity;
  for (let v = 0; v < bones.length; v += 4) {
    let x = 0, z = 0;
    for (let k = v; k < v + 4; k++) {
      const w = weights[k];
      if (w === 0) continue;
      const e = bones[k].matrixWorld.elements;
      const px = points[k * 3], py = points[k * 3 + 1], pz = points[k * 3 + 2];
      x += w * (e[0] * px + e[4] * py + e[8] * pz + e[12]);
      z += w * (e[2] * px + e[6] * py + e[10] * pz + e[14]);
    }
    if (x < minX) minX = x;
    if (x > maxX) maxX = x;
    if (z < minZ) minZ = z;
    if (z > maxZ) maxZ = z;
  }
  return { minX, maxX, minZ, maxZ };
}

function lieFit(rig: Rig, figure: Figure, pose: Pose, lift: number, curl = 0): LieFit | null {
  const key = `${pose}|${Math.round(lift * 100)}|${rig.wrapper.scale.x.toFixed(3)}|${curl.toFixed(2)}`;
  let fits = LIE_FITS.get(figure);
  const known = fits?.get(key);
  if (known) return known;
  const seat = seatSet(figure);
  const head = skinSet(figure, "headAll", [figure.bones[BONE.head]], () => true, 3);
  if (!seat || !head) return null;
  const wrapper = rig.wrapper;
  wrapper.position.set(0, 0, 0);
  wrapper.rotation.set(0, 0, 0);
  // The head above the seat with the chest, neck and head bent by `bend` about `axis`.
  const rise = (axis: "x" | "z", bend: number): number => {
    bendHead(figure, axis, bend);
    wrapper.updateMatrixWorld(true);
    const value = lowestIn(head).y - lowestIn(seat).y;
    bendHead(figure, axis, -bend);
    return value;
  };
  let axis: "x" | "z" = "x";
  let bend = 0;
  const base = rise("x", 0);
  if (lift > 0.01 && base < lift) {
    // Whichever way of bending lifts the head most (on the back, forward; on the side, sideways).
    let best = base;
    let sign = 1;
    for (const [a, s] of [["x", 1], ["x", -1], ["z", 1], ["z", -1]] as const) {
      const value = rise(a, 0.3 * s);
      if (value > best) {
        best = value;
        axis = a;
        sign = s;
      }
    }
    if (best > base + 0.005) {
      let lo = 0;
      let hi = 0.7;
      for (let step = 0; step < 14; step++) {
        const mid = (lo + hi) / 2;
        if (rise(axis, mid * sign) < lift) lo = mid;
        else hi = mid;
      }
      bend = ((lo + hi) / 2) * sign;
    }
  }
  bendHead(figure, axis, bend);
  wrapper.updateMatrixWorld(true);
  const low = lowestIn(seat);
  const all = skinSet(figure, "all", figure.bones, () => true, 7);
  const reach = all ? extentOf(all) : { minX: -0.25, maxX: 0.25, minZ: -0.9, maxZ: 0.9 };
  const fit: LieFit = { seatY: low.y, seatX: low.x, seatZ: low.z, headX: 0, headZ: 0, axis, bend, ...reach };
  // (Lying on the side, the under arm, shoulder or knee can reach lower than the hip: the body rests
  // on whatever is lowest, so nothing sinks into the mattress.)
  // (The head and its hair are left out: the head rests on the pillow by its own bend.)
  const body = skinSet(figure, "body", figure.bones.filter((bone) => bone !== figure.bones[BONE.head] && bone !== figure.bones[BONE.neck]), () => true, 5);
  if (body) fit.seatY = Math.min(fit.seatY, lowestIn(body).y);
  const touch = lowestIn(head);
  fit.headX = touch.x;
  fit.headZ = touch.z;
  bendHead(figure, axis, -bend);
  if (!fits) {
    fits = new Map();
    LIE_FITS.set(figure, fits);
  }
  fits.set(key, fit);
  return fit;
}

/** A walk's distance covered by `s` of its time (0..1): a quarter to get going, a quarter to stop. */
function strideOut(s: number): number {
  const x = Math.min(1, Math.max(0, s));
  const a = 0.25;
  const v = 1 / (1 - a);
  if (x < a) return (v * x * x) / (2 * a);
  if (x > 1 - a) return 1 - (v * (1 - x) * (1 - x)) / (2 * a);
  return v * (x - a / 2);
}

/** Walking pace round a bed to its side (metres a second). */
const BEDSIDE_PACE = 1.05;
const SIT_DOWN = 0.6;
const STAND_UP = 0.5;
const LIE_DOWN_LEAST = 0.8;
const LIE_UP = 1.1;
/** The heading each lying use began with (the walk in), so the first steps turn from it. */
const LIE_FROM = new WeakMap<object, number>();

type LieStep = {
  part: "walk" | "sit" | "lie";
  /** How far along the part: the walk from the use point (0) to the bedside (1); sat (1); lain (1). */
  k: number;
  /** Seconds into the part, and its length (the walk's). */
  t: number;
  span: number;
  /** The heading the use began with. */
  from: number;
  /** Walking back out to the use point. */
  leaving: boolean;
};

/**
 * Where a lying use is, in the sim's own seconds: in, a walk to the bedside at a walking pace, sitting
 * down on the edge, then lying back; out, sitting up, standing, and walking forward back to the use point.
 */
function lieStep(rig: Rig, agent: Agent, clip: ClipPlace, far: number): LieStep {
  const action = agent.action?.type === "use" ? agent.action : null;
  const stage = action?.stage ?? "hold";
  const time = action?.stageTime ?? 0;
  let from = rig.yaw;
  if (action) {
    const known = LIE_FROM.get(action);
    if (known === undefined) LIE_FROM.set(action, rig.yaw);
    else from = known;
  }
  const id = clip.clip;
  const walking = far > 0.05;
  if (stage === "enter") {
    const total = ENTER_SECONDS[id];
    const walkT = walking ? Math.max(0.35, Math.min(far / BEDSIDE_PACE, total - SIT_DOWN - LIE_DOWN_LEAST)) : 0;
    if (time < walkT) return { part: "walk", k: strideOut(time / walkT), t: time, span: walkT, from, leaving: false };
    if (time < walkT + SIT_DOWN) return { part: "sit", k: smooth((time - walkT) / SIT_DOWN), t: time - walkT, span: SIT_DOWN, from, leaving: false };
    const lie = Math.max(0.3, total - walkT - SIT_DOWN - 0.05);
    return { part: "lie", k: smooth((time - walkT - SIT_DOWN) / lie), t: 0, span: lie, from, leaving: false };
  }
  if (stage === "exit") {
    const total = EXIT_SECONDS[id];
    // (The walk back out gets the time its distance takes at a walking pace, with a turn first;
    // sitting up and standing share what is left, so the last steps never rush to the use point.)
    const walkT = walking ? Math.max(0.5, far / BEDSIDE_PACE + 0.15) : 0;
    const squeeze = Math.min(1, Math.max(0.5, (total - walkT) / (LIE_UP + STAND_UP)));
    const lieUp = LIE_UP * squeeze;
    const standUp = STAND_UP * squeeze;
    if (time < lieUp) return { part: "lie", k: 1 - smooth(time / lieUp), t: time, span: lieUp, from, leaving: true };
    if (time < lieUp + standUp) return { part: "sit", k: 1 - smooth((time - lieUp) / standUp), t: time - lieUp, span: standUp, from, leaving: true };
    const span = Math.max(0.3, total - lieUp - standUp);
    const t = time - lieUp - standUp;
    // (The first steps wait for the turn toward the way out to be under way.)
    return { part: walking ? "walk" : "sit", k: walking ? 1 - strideOut((t - 0.12) / Math.max(0.1, span - 0.12)) : 0, t, span, from, leaving: true };
  }
  return { part: "lie", k: 1, t: 0, span: 1, from, leaving: false };
}

/**
 * Getting into bed (or onto a lounge to nap) and lying there: walk round to the free side, sit on
 * its edge facing out, then lie back and swing the legs up, turning to lie along the bed with the
 * head on the pillow and the body on the mattress top. Getting up sits up, stands and walks forward back out.
 * Every placement comes from the measured piece and the figure's own measured pose, so a tall or
 * short body still lies on the mattress with its head on the pillow. False when the piece cannot
 * be measured (the older flat placement is used then). Otherwise `pillow` is the top of what the
 * head rests on once the person lies back (world y, for the hair to lie on), null while walking round or sitting.
 */
function placeLying(rig: Rig, figure: Figure, agent: Agent, using: SimObject, clip: ClipPlace, probe: ContactProbe): false | { pillow: number | null } {
  const lounge = using.kind !== "bed";
  const story = using.story ?? agent.story ?? 0;
  const floor = surfaceY(using.useX, using.useZ, story);
  const plan = liePlanOf(using, probe, floor, lounge);
  if (!plan) return false;
  const pose: Pose = clip.clip === "sleep" ? "sleep" : "nap";
  // (The pillow takes a little of the head's weight: it sinks in a few centimetres.)
  const lift = Math.max(0, plan.pillow - plan.bed - 0.03);
  // From the head end's inner face to the foot end: the body, head to toes, fits in that, the legs
  // drawn up further on a seat too short for the pose (a two-seat lounge).
  const room = plan.headRoom + plan.length - 0.06;
  let curl = 0;
  let fit: LieFit | null = null;
  // (Side-lying, the legs as long as the piece allows: a loose curl, drawn up further only as needed.)
  for (const extra of pose === "sleep" ? [0] : CURLS) {
    poseFigure(figure, pose, rig.phase, 0, 0);
    curlLegs(figure, extra);
    fit = lieFit(rig, figure, pose, lift, extra);
    curl = extra;
    if (!fit || fit.maxZ - fit.minZ <= room) break;
  }
  if (!fit) return false;
  // (Posed again as the fit was measured: the lieFit leaves the figure as it found it.)
  poseFigure(figure, pose, rig.phase, 0, 0);
  curlLegs(figure, curl);
  const yawHold = Math.atan2(plan.ax, plan.az);
  const cos = Math.cos(yawHold);
  const sin = Math.sin(yawHold);
  const rot = (x: number, z: number, out: { x: number; z: number }): void => {
    out.x = x * cos + z * sin;
    out.z = -x * sin + z * cos;
  };
  const head = { x: 0, z: 0 };
  const seat = { x: 0, z: 0 };
  rot(fit.headX, fit.headZ, head);
  rot(fit.seatX, fit.seatZ, seat);
  // The head where it rests; the body's middle on the lying line (a curled nap is centred).
  let px = plan.headX - head.x;
  let pz = plan.headZ - head.z;
  const off = (px + (head.x + seat.x) / 2 - plan.headX) * plan.sx + (pz + (head.z + seat.z) / 2 - plan.headZ) * plan.sz;
  px -= plan.sx * off;
  pz -= plan.sz * off;
  {
    // The whole body inside the piece: along, between the head end and the foot end; across,
    // between the two long edges (a curled nap's knees and feet stay on the mattress).
    const along = (px - plan.headX) * plan.ax + (pz - plan.headZ) * plan.az;
    const lo = along + fit.minZ;
    const hi = along + fit.maxZ;
    let shift = 0;
    if (hi > plan.length - 0.04) shift = plan.length - 0.04 - hi;
    if (lo + shift < -plan.headRoom + 0.02) shift = -plan.headRoom + 0.02 - lo;
    px += plan.ax * shift;
    pz += plan.az * shift;
    // (The fit's x runs across the body; turned to the hold it lies along +s or -s.)
    const turn = Math.cos(yawHold) * plan.sx - Math.sin(yawHold) * plan.sz;
    const side = (px - plan.headX) * plan.sx + (pz - plan.headZ) * plan.sz;
    const a = side + (turn >= 0 ? fit.minX : -fit.maxX);
    const b = side + (turn >= 0 ? fit.maxX : -fit.minX);
    // (Too wide for both, the front edge wins: the back may settle into a lounge's back cushion or
    // against a wall-side pillow, but nothing hangs off the front.)
    let slide = 0;
    if (a < -plan.far - (lounge ? 0.08 : -0.04)) slide = -plan.far - (lounge ? 0.08 : -0.04) - a;
    if (b + slide > plan.edge - 0.04) slide = plan.edge - 0.04 - b;
    px += plan.sx * slide;
    pz += plan.sz * slide;
  }
  const holdY = plan.bed - fit.seatY;
  // Where the hips come down on the edge, beside where they will lie, and where the person stands
  // to sit there (facing out from the bed).
  const hipX = px + seat.x;
  const hipZ = pz + seat.z;
  const outLine = (hipX - plan.headX) * plan.sx + (hipZ - plan.headZ) * plan.sz;
  const edge = plan.edge - 0.13 - outLine;
  // (A little toward the foot: clear of a night table at the head end, and the body lies back into place.)
  const sitX = hipX + plan.sx * edge + plan.ax * 0.22;
  const sitZ = hipZ + plan.sz * edge + plan.az * 0.22;
  const standX = sitX + plan.sx * 0.16;
  const standZ = sitZ + plan.sz * 0.16;
  const yawOut = Math.atan2(plan.sx, plan.sz);
  const ground = surfaceY(standX, standZ, story);
  // The edge sat on: measured there, but never a headboard or a pillow standing above the mattress.
  const edgeTop = probe(using.id, sitX, sitZ, ground + 1.2, ground + 0.12);
  const top = edgeTop !== null && edgeTop <= plan.bed + 0.04 && edgeTop >= plan.bed - 0.15 ? edgeTop : plan.bed;
  const cushion = Math.max(0.2, top - 0.02 - ground);
  let x: number;
  let z: number;
  let y: number;
  let yaw: number;
  const wrapper = rig.wrapper;
  wrapper.rotation.order = "YXZ";
  wrapper.rotation.x = 0;
  wrapper.rotation.z = 0;
  const step = lieStep(rig, agent, clip, Math.hypot(standX - using.useX, standZ - using.useZ));
  const wx = standX - using.useX;
  const wz = standZ - using.useZ;
  const far = Math.hypot(wx, wz);
  if (step.part === "walk") {
    // Round to the side at a walk, facing the way the feet go (forward both ways: in from the use
    // point, and out back to it), turning at the bedside to sit with the back to the bed.
    const k = step.k;
    x = using.useX + wx * k;
    z = using.useZ + wz * k;
    const away = step.leaving;
    const travel = far > 0.05 ? Math.atan2(away ? -wx : wx, away ? -wz : wz) : yawOut;
    if (!away) {
      // From the heading the walk in arrived with, onto the path, then round to face out at the side.
      const onto = travel + turnBetween(travel, step.from) * (1 - smooth(step.t / 0.3));
      yaw = onto + turnBetween(onto, yawOut) * smooth((step.t - (step.span - 0.4)) / 0.4);
    } else {
      yaw = yawOut + turnBetween(yawOut, travel) * smooth(step.t / 0.3);
    }
    const moving = far > 0.05 ? Math.min(1, (step.t - (away ? 0.12 : 0)) / 0.2, (step.span - step.t) / 0.25) : 0;
    const stride = Math.max(0, moving) * Math.min(1.4, 1 / WALK_STRIDE_SPEED);
    const covered = far * (away ? 1 - k : k);
    // (From the standing idle the sitting up ended in, into the walk as the stride grows, and back
    // into the idle at the use point: never a switch of pose, which jolts the hips.)
    blendWalk(figure, rig.phase, walkRate(figure, 1, wrapper.scale.x) * covered, stride, smooth(Math.max(0, moving) / 0.6), rig.manner);
    y = ground;
    rig.visualY = ground;
    wrapper.position.set(x, y, z);
    wrapper.rotation.y = yaw;
    groundSoles(rig, figure);
  } else if (step.part === "sit") {
    // Sit down on the edge (or, getting up, stand from it).
    const k = step.k;
    x = standX + (sitX - standX) * k;
    z = standZ + (sitZ - standZ) * k;
    yaw = yawOut;
    blendPose(figure, "idle", "sit", k, rig.phase, rig.manner);
    blendSeat(figure, cushion, smooth((k - 0.15) / 0.85));
    y = ground;
    rig.visualY = ground;
    wrapper.position.set(x, y, z);
    wrapper.rotation.y = yaw;
  } else {
    // Lie back, swing the legs up and turn along the bed; then lie there.
    const k = step.k;
    blendPose(figure, "sit", pose, k, rig.phase, rig.manner);
    // (The legs let out or drawn up as the fit was measured, coming into it as the body lies down.)
    curlLegs(figure, curl * k, k >= 1);
    blendSeat(figure, cushion, 1 - k);
    bendHead(figure, fit.axis, fit.bend * k);
    x = sitX + (px - sitX) * k;
    z = sitZ + (pz - sitZ) * k;
    // (The hips rise from the edge onto the mattress a little ahead of the legs coming up.)
    y = ground + (holdY - ground) * smooth(k * 1.4);
    yaw = yawOut + turnBetween(yawOut, yawHold) * k;
    rig.visualY = y;
    wrapper.position.set(x, y, z);
    wrapper.rotation.y = yaw;
    // (Swinging round, a hanging leg would pass through the mattress's edge: it is drawn up over it.)
    if (k < 1) liftFeetOver(rig, figure, plan);
  }
  rig.yaw = yaw;
  // (The head rests on the pillow sunk by its weight, as the fit was measured: see lift.)
  return { pillow: step.part === "walk" || step.part === "sit" ? null : plan.bed + lift };
}

/**
 * Draw up (at the hip and the knee) any leg whose shoe is in the piece (inside its measured top's
 * outline and under that top), as a person lifts the legs onto a bed rather than dragging them through it.
 */
function liftFeetOver(rig: Rig, figure: Figure, plan: LiePlan): void {
  for (const [side, leg, shin, foot] of [[1, BONE.legL, BONE.shinL, BONE.footL], [-1, BONE.legR, BONE.shinR, BONE.footR]] as const) {
    const shoe = skinSet(figure, `shoe${side}`, [figure.bones[foot]], () => true, 6);
    if (!shoe) continue;
    for (let step = 0; step < 16; step++) {
      rig.wrapper.updateMatrixWorld(true);
      if (deepestIn(shoe, plan) < 0.01) break;
      figure.bones[leg].rotation.x -= 0.1;
      figure.bones[shin].rotation.x = Math.min(2.5, figure.bones[shin].rotation.x + 0.14);
    }
  }
}

/** How far the deepest of a set's posed points is under a lying plan's top, inside its outline (2 cm round it). */
function deepestIn(set: SkinSet, plan: LiePlan): number {
  const { bones, weights, points } = set;
  let deepest = 0;
  for (let v = 0; v < bones.length; v += 4) {
    let x = 0, y = 0, z = 0;
    for (let k = v; k < v + 4; k++) {
      const w = weights[k];
      if (w === 0) continue;
      const e = bones[k].matrixWorld.elements;
      const px = points[k * 3], py = points[k * 3 + 1], pz = points[k * 3 + 2];
      x += w * (e[0] * px + e[4] * py + e[8] * pz + e[12]);
      y += w * (e[1] * px + e[5] * py + e[9] * pz + e[13]);
      z += w * (e[2] * px + e[6] * py + e[10] * pz + e[14]);
    }
    const under = plan.bed - y;
    if (under <= deepest) continue;
    const along = (x - plan.headX) * plan.ax + (z - plan.headZ) * plan.az;
    const across = (x - plan.headX) * plan.sx + (z - plan.headZ) * plan.sz;
    if (along < -plan.headRoom - 0.02 || along > plan.length + 0.02 || across < -plan.far - 0.02 || across > plan.edge + 0.02) continue;
    deepest = under;
  }
  return deepest;
}

/**
 * How far the top of a bed's pillow stands above its made mattress (MATTRESS_ABOVE_FLOOR): the hair
 * of a sleeper's head rests on it.
 */
export const PILLOW_ABOVE_MATTRESS = 0.04;

/** A hand on top of a posture: eating while sitting, or talking while walking. */
function gesture(figure: Figure, kind: "bite" | "talk", phase: number): void {
  const armR = figure.bones.find((bone) => bone.name === "armR");
  const foreR = figure.bones.find((bone) => bone.name === "foreR");
  if (!armR || !foreR) return;
  if (kind === "bite") {
    const chew = Math.sin(phase * 2.2);
    armR.rotation.x = -1.05;
    armR.rotation.z = 0.28;
    foreR.rotation.x = -1.2 + chew * 0.1;
    return;
  }
  const beat = Math.sin(phase * 0.7);
  armR.rotation.x = -0.35 + beat * 0.08;
  armR.rotation.z = 0.55;
  foreR.rotation.x = -0.7;
}

/**
 * `probe` measures the drawn furniture for the people's contact with it (the older flat placements
 * without one); `hairQuality`: how finely to step the person's hair (see HairRig.update), by role when not given.
 */
export function updateCharacter(rig: Rig, agent: Agent, world: World, dt: number, probe: ContactProbe | null = null, hairQuality?: number): void {
  if (world.buildRevision !== lieRevision) {
    lieRevision = world.buildRevision;
    LIE_PLANS.clear();
  }
  applyLook(rig, agent);
  pumpBuilds();
  // The drawn body tracks the sim smoothly; its pace is the tracked velocity, not one frame's jump.
  const motion = trackMotion((rig.motion ??= freshMotion(agent.x, agent.z)), agent.x, agent.z, dt);
  const speed = Math.hypot(motion.vx, motion.vz);
  rig.prevX = agent.x;
  rig.prevZ = agent.z;
  rig.phase += dt * (rig.figure ? walkRate(rig.figure, speed, rig.wrapper.scale.x) : 1.6 + Math.min(speed, 4) * 2.6);

  const body = readChannels(agent);
  // Posture drives the body. Hands and attention can run on top of it.
  const action = body.posture ?? body.hands ?? body.attention;
  const layeredEat = body.hands?.type === "use" && body.hands.verb === "eat" ? body.hands : null;
  const using = action?.type === "use" ? (action.from ?? world.objects.find((object) => object.id === action.objectId)) : undefined;
  const clip = action?.type === "use" && using ? placeClip(action, using, agent, rig.figure, world, probe) : null;
  const sleeping = Boolean(clip && (clip.clip === "sleep" || clip.clip === "nap" || clip.clip === "recline") && clip.u > 0.62);
  const talking = !sleeping && (body.attention?.type === "talk" || action?.type === "talk" || isSpeaking(agent));
  const eating = !sleeping && (layeredEat !== null || (action?.type === "use" && action.verb === "eat"));
  const working =
    action?.type === "shift" ||
    (clip != null && (clip.clip === "work" || clip.clip === "cook" || clip.clip === "tidy") && clip.u > 0.35);

  const riding = body.posture?.type === "ride" || action?.type === "ride";
  // (A rider sits where the cab is drawn, which is the sim's own position, not the smoothed walk's.)
  let x = riding ? agent.x : motion.x;
  let z = riding ? agent.z : motion.z;
  let y = surfaceY(agent.x, agent.z, agent.story ?? 0);
  let lie = 0;
  let yaw = agent.yaw;
  if (clip) {
    x = clip.x;
    z = clip.z;
    y = clip.y;
    lie = clip.pitch;
    yaw = clip.yaw;
  }
  // Turns are eased, never snapped: the clips' own turns are smooth, and this takes up the step
  // from where the walk left the body to where a clip starts, and back.
  rig.yaw += turnBetween(rig.yaw, yaw) * Math.min(1, dt * (clip ? 14 : 10));
  yaw = rig.yaw;
  rig.visualY += (y - rig.visualY) * Math.min(1, dt * (clip ? 14 : 8));
  rig.wrapper.position.set(x, rig.visualY, z);
  rig.wrapper.rotation.order = "YXZ";
  rig.wrapper.rotation.y = yaw;
  rig.wrapper.rotation.x = lie;
  rig.wrapper.rotation.z = 0;
  // Momentum leans a walking body (on the wrapper, about the feet); a clip or a ride holds it upright.
  leanMotion(motion, yaw, dt, !clip && !riding);
  if (!clip && !riding) {
    rig.wrapper.rotation.x = motion.pitch;
    rig.wrapper.rotation.z = motion.roll;
  }

  const figure = rig.figure;
  // (Not built yet: nothing to pose.)
  if (!figure) return;
  // Settled on a bed: the lying pose itself puts the hips and the feet on one
  // plane, and that plane is set down on the mattress instead of pitching the
  // whole body through the bed. Getting in and out stays the authored clip.
  const onMattress =
    clip != null &&
    using?.kind === "bed" &&
    (clip.clip === "sleep" || clip.clip === "nap") &&
    action?.type === "use" &&
    (action.stage ?? "hold") === "hold";
  // (The top of what a lying head rests on, for the hair to lie on: the measured pillow where the
  // lying is placed on the drawn piece, the made pillow's usual height otherwise.)
  let pillow: number | null = null;
  const lying =
    clip && using && probe && LYING.has(clip.clip) && (using.kind === "bed" || fixtureOf(using) === "lounge")
      ? placeLying(rig, figure, agent, using, clip, probe)
      : false;
  if (lying) {
    yaw = rig.yaw;
    pillow = lying.pillow;
    showBook(figure, false);
    clearHeld(figure);
  } else if (onMattress && using && clip) {
    poseFigure(figure, clip.clip === "nap" ? "nap" : "sleep", rig.phase, 0, 0);
    // Head toward the headboard, feet toward the side the person walked up to.
    const bedYaw = Math.atan2(using.useX - using.x, using.useZ - using.z);
    yaw = bedYaw;
    rig.yaw = bedYaw;
    rig.wrapper.rotation.y = bedYaw;
    rig.wrapper.rotation.x = 0;
    rig.wrapper.position.set(0, 0, 0);
    rig.wrapper.updateMatrixWorld(true);
    const support = lieSupport(figure);
    const floor = surfaceY(using.x, using.z, using.story ?? agent.story ?? 0);
    // The crown a little inside the head end, on the pillow; the feet wherever the person's height puts them.
    const toward = Math.hypot(using.x - using.useX, using.z - using.useZ) || 1;
    const hx = (using.x - using.useX) / toward;
    const hz = (using.z - using.useZ) / toward;
    const half = using.block ? Math.max(using.block.sx, using.block.sz) / 2 : 0.92;
    const scale = figure.plan.marks.scale * rig.wrapper.scale.x;
    const hipToCrown = (figure.plan.max[1] - 0.06 - figure.plan.joints[0][1]) * scale;
    const along = Math.max(-half * 0.5, half - SLEEP_HEAD - hipToCrown);
    const cos = Math.cos(bedYaw);
    const sin = Math.sin(bedYaw);
    rig.visualY = floor + MATTRESS_ABOVE_FLOOR - support.y;
    pillow = floor + MATTRESS_ABOVE_FLOOR + PILLOW_ABOVE_MATTRESS;
    rig.wrapper.position.set(
      using.x + hx * along - (support.hipX * cos + support.hipZ * sin),
      rig.visualY,
      using.z + hz * along - (-support.hipX * sin + support.hipZ * cos),
    );
    showBook(figure, false);
    clearHeld(figure);
  } else if (clip) {
    // The clip pitches the wrapper back, so its sleep key is the upright-frame lie.
    const frame = (pose: Pose): Pose => (pose === "sleep" ? "lie" : pose);
    blendPose(figure, frame(clip.from), frame(clip.to), clip.mix, rig.phase, rig.manner);
    if (clip.drop > 0.001 && !LYING.has(clip.clip)) {
      // The clothed seat meets the cushion and the knees fold so the soles stay on the floor,
      // eased in with the drop. (Measured pads for the lounge and the chairs; the fixture's
      // height for anything else.)
      blendSeat(figure, clip.cushion, clip.drop);
    } else if (clip.drop > 0.001) {
      const hips = figure.bones[0];
      const rest = figure.plan.joints[0][1];
      const seated = clip.cushion / figure.plan.marks.scale + figure.plan.marks.sitHeight;
      hips.position.y = rest + (seated - rest) * clip.drop;
    }
    const standing = clip.drop <= 0.001 && !LYING.has(clip.clip) && clip.pitch === 0;
    // Listening, a hand goes back to the set now and then (the volume, the next track), and away again.
    if (clip.clip === "listen" && clip.u >= 0.999 && clip.hands.length > 0) clip.reach = smooth((Math.sin(rig.phase * 0.22) - 0.45) / 0.4);
    if (Math.abs(clip.lean) > 0.001 || clip.hands.length > 0 || REACH_CLIPS.has(clip.clip)) settleReach(rig, figure, clip, standing);
    else if (standing) groundSoles(rig, figure);
    showBook(figure, clip.clip === "read" && clip.u > 0.55);
    // A meal has its plate (on the table, or in the lap) and a fork; a snack, something to bite.
    const eating = clip.clip === "eat" && clip.reach > 0.4;
    const plateGoal = eating ? clip.hands.find((goal) => goal.side < 0) ?? null : null;
    showPlate(rig, plateGoal ? { x: plateGoal.x, y: plateGoal.y - 0.035, z: plateGoal.z } : null);
    holdInHand(figure, -1, "held-fork", eating && plateGoal !== null, makeFork);
    // Food taken from a fridge or counter stays in the hand. A used dish stays until it is washed.
    showHeld(figure, agent, clip);
    // Sitting (or reclining) keeps the posture clip. Eating raises a hand to the mouth on top of it.
    if (layeredEat && (layeredEat.stage ?? "hold") !== "enter" && (clip.clip === "sit" || clip.clip === "recline" || clip.clip === "watch" || clip.clip === "listen")) {
      gesture(figure, "bite", rig.phase);
      holdInHand(figure, -1, "held-fork", true, makeFork);
    }
  } else {
    showBook(figure, false);
    showPlate(rig, null);
    holdInHand(figure, -1, "held-fork", false, makeFork);
    showHeld(figure, agent, null);
    const pose: Pose = riding ? "sit" : talking && body.posture?.type !== "go" ? "talk" : working ? "work" : speed < 0.35 ? "idle" : "walk";
    poseFigure(figure, pose, rig.phase, riding ? 0 : Math.min(1.4, speed / WALK_STRIDE_SPEED), rig.manner);
    if (talking && body.posture?.type === "go") gesture(figure, "talk", rig.phase);
    if (riding) {
      // Sit on the cab's bench instead of walking in place along the street.
      blendSeat(figure, 0.46, 1);
      rig.wrapper.position.y = rig.visualY + 0.42;
    } else {
      // The pose leaves the shoes a little above or below the surface. Shift the whole
      // body so the lower shoe rests on it.
      rig.wrapper.position.y = rig.visualY - soleAboveOrigin(rig.wrapper, figure);
      // On a front tread both soles stand on that tread.
      if (pose === "walk" || pose === "idle") plantFeet(rig, figure, agent.story ?? 0);
    }
  }

  rig.blink -= dt;
  let closed = sleeping ? 1 : 0;
  if (rig.blink <= 0) {
    rig.blinkHold -= dt;
    closed = 1;
    if (rig.blinkHold <= 0) {
      rig.blink = 2.2 + Math.random() * 3.2;
      rig.blinkHold = 0.11;
    }
  }
  figure.swing.hair?.setSupport(pillow);
  // (Leaning back on a lounge or in a tub, the hair behind lies on what the back rests on.)
  // (A recline placed lying along a lounge has its head on the seat, not against a back.)
  figure.swing.hair?.setBackrest(Boolean(!lying && clip && (clip.clip === "recline" || clip.clip === "soak") && clip.drop > 0.5));
  // The wind reaches someone out in the open; under a roof or upstairs, nobody feels it.
  setLocalWind((agent.story ?? 0) > 0 || isSheltered(agent.x, agent.z) ? 0 : 1);
  swingFigure(figure, rig.wrapper, yaw, dt, hairQuality ?? (agent.role === "player" ? 1 : 0.5));
  // (Reset after, so a figure swung elsewhere (the creator's stage) never feels this person's wind.)
  setLocalWind(0);

  // Eyes: glance about in small jumps, and hold a partner's gaze while talking.
  rig.glanceAt -= dt;
  if (rig.glanceAt <= 0) {
    rig.glanceAt = talking ? 0.9 + Math.random() * 1.6 : 0.6 + Math.random() * 2.4;
    const wide = talking ? 0.07 : 0.24;
    rig.glance.x = (Math.random() - 0.5) * 2 * wide;
    rig.glance.y = (Math.random() - 0.5) * wide * 0.7;
  }
  rig.look.x += (rig.glance.x - rig.look.x) * Math.min(1, dt * 22);
  rig.look.y += (rig.glance.y - rig.look.y) * Math.min(1, dt * 22);
  figure.gaze(rig.look.x, sleeping ? -0.3 : rig.look.y);

  // The face: mood sets the resting look, and talking, eating, and working play over it.
  const mood = moodLabel(agent);
  const want: Record<FaceMove, number> = { jaw: REST_JAW, smile: 0, frown: 0, browUp: 0, browDown: 0, pucker: 0 };
  if (mood === "Content") want.smile = 0.5;
  else if (mood === "Steady") want.smile = 0.12;
  else {
    want.frown = 0.55;
    want.browDown = 0.25;
  }
  if (talking) {
    // Syllables: the jaw opens in uneven beats, with the lips rounding now and then.
    const t = rig.phase * 3.1;
    const beat = Math.max(0, Math.sin(t) * 0.6 + Math.sin(t * 2.7 + 1.3) * 0.4);
    want.jaw = REST_JAW + 0.62 * beat;
    want.pucker = Math.max(0, Math.sin(t * 0.83 + 2)) * 0.45;
    want.smile = Math.max(want.smile, 0.3);
    want.browUp = Math.max(0, Math.sin(t * 0.31)) * 0.6;
    want.frown *= 0.3;
  } else if (eating) {
    want.jaw = REST_JAW + 0.22 * Math.max(0, Math.sin(rig.phase * 2.4));
    want.pucker = 0.2;
  } else if (working) {
    want.browDown = Math.max(want.browDown, 0.3);
  } else if (sleeping) {
    want.smile = 0;
    want.frown = 0;
    want.browDown = 0;
    want.jaw = REST_JAW + 0.08;
  } else {
    want.browUp = Math.max(0, Math.sin(rig.phase * 0.17 + agent.name.length)) ** 6 * 0.5;
  }
  const ease = Math.min(1, dt * 12);
  for (const move of FACE_MOVES) {
    rig.face[move] += (want[move] - rig.face[move]) * ease;
    figure.express(move, rig.face[move]);
  }

  figure.blink(closed);
}
