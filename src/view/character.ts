import * as THREE from "three";
import type { Appearance } from "../sim/appearance";
import { DEFAULT_RENDER, RENDER_KEYS, type RenderKey, type RenderLook } from "../sim/look/render";
import type { Agent, World } from "../sim/types";
import { insideClosedHouse, structureById } from "../sim/layout";
import { moodLabel } from "../sim/needs";
import { BONE, HIP_REST_DROP, SIT_KNEES_SKIRT } from "./figure/body";
import { FACE_MOVES, figureSteps, lastBuild, type FaceMove, type Figure } from "./figure/build";
import type { HandShape } from "./figure/human";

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
};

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

export function surfaceY(x: number, z: number): number {
  if (insideClosedHouse(x, z)) return 0.34;
  const cafe = structureById("cinder-green");
  if (cafe && x > cafe.minX && x < cafe.maxX && z > cafe.minZ && z < cafe.maxZ) return 0.2;
  return 0;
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
    visualY: surfaceY(agent.x, agent.z),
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
const _v = [new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3()];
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
export function swingFigure(figure: Figure, wrapper: THREE.Object3D, yaw: number, dt: number): void {
  const { hair, cloth, headScale } = figure.swing;
  wrapper.updateMatrixWorld(true);
  const scale = figure.plan.marks.scale * wrapper.scale.x;
  if (hair) {
    figure.bones[4].getWorldPosition(_place);
    hair.update(dt, _place, yaw, scale * headScale);
  }
  if (cloth) {
    figure.bones[0].getWorldPosition(_place);
    cloth.update(dt, _place, yaw, scale);
  }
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

export type Pose = "idle" | "walk" | "sit" | "sleep" | "talk" | "work";

/**
 * Asleep, the person lies on the back: the wrapper is turned this far about its x axis (a
 * little short of flat, the head raised on a pillow), and its origin raised to SLEEP_RISE so
 * the back, about 13 cm behind it, rests on the duvet. (The beds in the world model stand at
 * y 0 with the duvet's top at 0.53, sunk through a house's raised floor: the height is the
 * bed's own, not the floor's plus a bed's.)
 */
export const SLEEP_LIE = -Math.PI / 2 + 0.06;
const SLEEP_RISE = 0.53 + 0.12;
/** Asleep, the crown of the head is this far inside the bed's head end (the head on the pillow, not pressed to the headboard). */
const SLEEP_HEAD = 0.09;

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
  } else if (pose === "sleep") {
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

export function updateCharacter(rig: Rig, agent: Agent, world: World, dt: number): void {
  applyLook(rig, agent);
  pumpBuilds();
  const speed = Math.hypot(agent.x - rig.prevX, agent.z - rig.prevZ) / Math.max(dt, 0.001);
  rig.prevX = agent.x;
  rig.prevZ = agent.z;
  rig.phase += dt * (rig.figure ? walkRate(rig.figure, speed, rig.wrapper.scale.x) : 1.6 + Math.min(speed, 4) * 2.6);

  const action = agent.action;
  const using = action?.type === "use" ? world.objects.find((object) => object.id === action.objectId) : undefined;
  const sleeping = action?.type === "use" && action.verb === "sleep";
  const sitting = action?.type === "use" && action.verb === "sit";
  const talking = action?.type === "talk";
  const working = action?.type === "shift" || (action?.type === "use" && (action.verb === "work" || action.verb === "eat"));

  let x = agent.x;
  let z = agent.z;
  let y = surfaceY(agent.x, agent.z);
  let lie = 0;
  let headYaw: number | null = null;
  const bedSit = Boolean(sitting && using?.kind === "bed");
  if (bedSit && using) {
    const footX = using.useX - using.x;
    const footZ = using.useZ - using.z;
    const footLen = Math.hypot(footX, footZ) || 1;
    x = using.x + (footX / footLen) * 0.5;
    z = using.z + (footZ / footLen) * 0.5;
    y = surfaceY(using.x, using.z);
  } else if (sleeping && using) {
    // Laid along the bed, the head toward the end away from where the sleeper got in (the pillow),
    // the feet a little inside the foot end.
    const along = using.block && using.block.sx > using.block.sz ? [Math.cos(using.yaw), -Math.sin(using.yaw)] : [Math.sin(using.yaw), Math.cos(using.yaw)];
    const sign = along[0] * (using.x - agent.x) + along[1] * (using.z - agent.z) >= 0 ? 1 : -1;
    const half = using.block ? Math.max(using.block.sx, using.block.sz) / 2 : 0.92;
    const dx = along[0] * sign, dz = along[1] * sign;
    // (The crown a little inside the head end, on the pillow; the feet wherever the person's height puts them.)
    // (The plan's box stands 6 cm clear of the crown.)
    const tall = rig.figure ? (rig.figure.plan.max[1] - 0.06) * rig.figure.plan.marks.scale * rig.wrapper.scale.x : 1.75;
    const feet = half - SLEEP_HEAD - tall;
    x = using.x + dx * feet;
    z = using.z + dz * feet;
    y = SLEEP_RISE;
    lie = SLEEP_LIE;
    // (Lying, the body's up runs along the wrapper's -z: turned so it points at the pillow.)
    headYaw = Math.atan2(-dx, -dz);
  } else if (sitting && using) {
    const blend = 0.4;
    x = agent.x + (using.x - agent.x) * blend;
    z = agent.z + (using.z - agent.z) * blend;
    y = surfaceY(using.x, using.z);
  }
  rig.visualY += (y - rig.visualY) * Math.min(1, dt * 8);
  rig.wrapper.position.set(x, rig.visualY, z);
  rig.wrapper.rotation.order = "YXZ";
  rig.wrapper.rotation.y = headYaw ?? agent.yaw;
  rig.wrapper.rotation.x = lie;

  const figure = rig.figure;
  // (Not built yet: nothing to pose.)
  if (!figure) return;
  const pose: Pose = sleeping ? "sleep" : sitting ? "sit" : talking ? "talk" : working ? "work" : speed < 0.35 ? "idle" : "walk";
  poseFigure(figure, pose, rig.phase, Math.min(1.4, speed / WALK_STRIDE_SPEED), rig.manner);
  if (sitting) {
    // Lower the hips to the seat.
    seatFigure(figure, bedSit ? 0.41 : 0.46);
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
  swingFigure(figure, rig.wrapper, headYaw ?? agent.yaw, dt);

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
  } else if (action?.type === "use" && action.verb === "eat") {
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
