import * as THREE from "three";
import { appearanceKey, type Appearance } from "../sim/appearance";
import type { Agent, World } from "../sim/types";
import { insideClosedHouse, structureById } from "../sim/layout";
import { moodLabel } from "../sim/needs";
import { BONE, HIP_REST_DROP } from "./figure/body";
import { FACE_MOVES, buildFigure, lastBuild, type FaceMove, type Figure } from "./figure/build";

/**
 * A person on screen. The figure is built from the agent's appearance when
 * it first appears and again whenever the appearance changes.
 */
export type Rig = {
  wrapper: THREE.Group;
  figure: Figure;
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

const LOOK_KEYS = Object.keys({
  frame: 0, height: 0, weight: 0, muscle: 0, shoulders: 0, chest: 0, waist: 0, hips: 0, legs: 0,
  headSize: 0, jaw: 0, chin: 0, cheeks: 0, eyeSize: 0, eyeSpacing: 0, eyeTilt: 0, browWeight: 0, browArch: 0,
  noseSize: 0, noseWidth: 0, lips: 0, mouthWidth: 0, smile: 0, ears: 0, blush: 0, lipTint: 0, liner: 0, freckles: 0, print: 0, belt: 0, necklace: 0, earrings: 0,
  skin: 0, eye: 0, lipColor: 0, hair: 0, hairColor: 0, topStyle: 0, top: 0, topAccent: 0,
  bottomStyle: 0, bottom: 0, shoeStyle: 0, shoes: 0,
} satisfies Record<keyof Appearance, 0>) as (keyof Appearance)[];

/** The lips meet at rest; the figure holds the jaw shut for anything at or below this. */
export const REST_JAW = -0.1;

/**
 * Arms rest 0.56 rad out from the sides (the MakeHuman body is re-posed to that
 * when baked); this turn lets them hang, 0.16 short of straight down, so the
 * hands clear the hips and the clothes over them.
 */
const ARM_DOWN = 0.4;

export function surfaceY(x: number, z: number): number {
  if (insideClosedHouse(x, z)) return 0.34;
  const cafe = structureById("cinder-green");
  if (cafe && x > cafe.minX && x < cafe.maxX && z > cafe.minZ && z < cafe.maxZ) return 0.2;
  return 0;
}

function attachFigure(rig: Pick<Rig, "wrapper" | "nodes">, look: Appearance): Figure {
  const figure = buildFigure(look);
  console.debug(`figure ${rig.wrapper.name} built in ${lastBuild.total} ms`, lastBuild);
  rig.wrapper.add(figure.group);
  rig.nodes.clear();
  for (const bone of figure.bones) rig.nodes.set(bone.name, bone);
  placeTag(rig.wrapper, figure);
  return figure;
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
}

export function bindCharacter(agent: Agent): Rig {
  const wrapper = new THREE.Group();
  wrapper.name = agent.id;
  const nodes = new Map<string, THREE.Object3D>();
  const figure = attachFigure({ wrapper, nodes }, agent.appearance);
  const tag = nameTag(agent.name.split(" ")[0]);
  tag.name = "tag";
  wrapper.add(tag);
  placeTag(wrapper, figure);
  return {
    wrapper,
    figure,
    nodes,
    lookKey: appearanceKey(agent.appearance, LOOK_KEYS),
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
}

/** Sculpt the figure again if the look has changed since it was built. */
export function applyLook(rig: Rig, agent: Agent): void {
  const key = appearanceKey(agent.appearance, LOOK_KEYS);
  if (key === rig.lookKey) return;
  rig.lookKey = key;
  // A change of clothes' colour only is repainted in place; anything else is built again.
  if (rig.figure.recolor(agent.appearance)) return;
  rig.wrapper.remove(rig.figure.group);
  rig.figure.dispose();
  rig.figure = attachFigure(rig, agent.appearance);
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
  const joints = figure.plan.joints;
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

  armL.rotation.z = -ARM_DOWN;
  armR.rotation.z = ARM_DOWN;
  foreL.rotation.x = -0.16;
  foreR.rotation.x = -0.16;
  handL.rotation.x = -0.06;
  handR.rotation.x = -0.06;
  const breath = Math.sin(phase * 0.55);
  chest.rotation.x = breath * 0.012;

  if (pose === "walk") {
    const swing = Math.sin(phase) * Math.min(0.5, 0.18 + stride * 0.34);
    const lift = Math.cos(phase);
    legL.rotation.x = -swing;
    legR.rotation.x = swing;
    // The knee folds as the leg comes through, then straightens to land.
    shinL.rotation.x = Math.max(0, -lift) * 0.85 * Math.min(1, stride + 0.4) + 0.05;
    shinR.rotation.x = Math.max(0, lift) * 0.85 * Math.min(1, stride + 0.4) + 0.05;
    footL.rotation.x = swing * 0.3;
    footR.rotation.x = -swing * 0.3;
    armL.rotation.x = swing * 0.62;
    armR.rotation.x = -swing * 0.62;
    foreL.rotation.x = -0.28 - Math.max(0, -swing) * 0.5;
    foreR.rotation.x = -0.28 - Math.max(0, swing) * 0.5;
    hips.rotation.y = swing * 0.1;
    hips.rotation.z = Math.sin(phase) * 0.025;
    spine.rotation.y = -swing * 0.12;
    chest.rotation.y = -swing * 0.08;
    spine.rotation.x = 0.035;
    hips.position.y = rest[1] - 0.012 + Math.abs(Math.cos(phase)) * 0.022;
  } else if (pose === "sit") {
    legL.rotation.x = -1.5;
    legR.rotation.x = -1.5;
    legL.rotation.z = 0.05;
    legR.rotation.z = -0.05;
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
    spine.rotation.x = 0.05;
    head.rotation.y = Math.sin(phase * 0.4) * 0.1;
  } else if (pose === "sleep") {
    legL.rotation.x = -0.3;
    legR.rotation.x = -0.14;
    shinL.rotation.x = 0.5;
    shinR.rotation.x = 0.24;
    armL.rotation.x = -0.2;
    armR.rotation.x = -0.35;
    head.rotation.z = 0.2;
  } else if (pose === "talk") {
    const beat = Math.sin(phase * 0.7);
    legL.rotation.z = 0.03;
    legR.rotation.z = -0.03;
    hips.rotation.z = 0.03;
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
      placeArm(figure, -1, armR, foreR, handR, wrist, _v[3].set(0.55, -0.55, -0.6), _v[0].set(0.45, 0.05, 0.9), _v[1].set(-0.25, 0.95, 0.1));
    }
    head.rotation.y = Math.sin(phase * 0.45) * 0.18;
    head.rotation.x = Math.sin(phase * 0.9) * 0.04;
  } else if (pose === "work") {
    const tap = Math.sin(phase * 1.5);
    // Busy at a counter: leaning in a little, looking down at the hands, which work just in
    // front of the belly at its own height, the elbows bent near square and kept by the sides.
    spine.rotation.x = 0.07;
    chest.rotation.x = 0.04;
    neck.rotation.x = 0.12;
    head.rotation.x = 0.16;
    const S = joints[BONE.armL], E = joints[BONE.foreL], W = joints[BONE.handL];
    const upper = Math.hypot(E[0] - S[0], E[1] - S[1], E[2] - S[2]), lower = Math.hypot(W[0] - E[0], W[1] - E[1], W[2] - E[2]);
    // The elbow under the shoulder, the forearm forward and sloping down, the hands at the belt.
    const y = S[1] - upper - 0.075;
    const z = S[2] + 0.04 + lower * 0.7;
    const fingers = _v[0].set(-0.3, 0.1, 0.95), palm = _v[1].set(-0.75, -0.62, 0.05);
    placeArm(figure, 1, armL, foreL, handL, _v[2].set(0.155, y, z), _v[3].set(0.35, -0.5, -0.8), fingers, palm);
    placeArm(figure, -1, armR, foreR, handR, new THREE.Vector3(0.145, y + 0.01 + tap * 0.012, z + 0.01), _v[3].set(0.35, -0.5, -0.8), fingers, palm);
  } else {
    // Standing: weight on one leg, a slow sway, the head a little off level.
    const sway = Math.sin(phase * 0.5);
    hips.rotation.z = 0.05 + sway * 0.008;
    hips.position.x = rest[0] + 0.016;
    spine.rotation.z = -0.045 - sway * 0.006;
    chest.rotation.z = -0.02;
    legL.rotation.z = -0.045;
    legR.rotation.z = -0.07;
    legR.rotation.x = -0.14;
    shinR.rotation.x = 0.26;
    footR.rotation.x = -0.1;
    armL.rotation.x = 0.03 + sway * 0.012;
    armR.rotation.x = 0.02 - sway * 0.012;
    head.rotation.y = Math.sin(phase * 0.37) * 0.1;
    head.rotation.z = 0.04;
    neck.rotation.x = -0.02;
    if (manner === 1) {
      // A hand on the hip: the palm on the side of the hip over the cloth, the fingers
      // forward and down, the elbow out to the side and a little back.
      const m = figure.plan.marks;
      const y = m.waistY - HIP_REST_DROP;
      const side = (m.hipReach ?? m.waistHalf + (m.hipHalf - m.waistHalf) * 0.45 + 0.012) + 0.002;
      handOnHip(figure, armL, foreL, handL, [side, y, -0.005]);
      head.rotation.z = -0.07;
      head.rotation.y += 0.12;
    } else if (manner === 2) {
      // One hand lifted, palm open, mid-remark.
      armR.rotation.x = -0.25;
      armR.rotation.z = ARM_DOWN + 0.05;
      foreR.rotation.x = -1.45;
      handR.rotation.x = -0.3;
      handR.rotation.y = -0.6;
      head.rotation.z = -0.09;
      chest.rotation.y = -0.08;
    } else if (manner === 3) {
      // Weight on the other leg, hands loose, head tipped.
      hips.rotation.z = -0.05;
      hips.position.x = rest[0] - 0.016;
      spine.rotation.z = 0.045;
      legR.rotation.x = 0;
      legR.rotation.z = 0.045;
      shinR.rotation.x = 0.04;
      footR.rotation.x = 0;
      legL.rotation.z = 0.07;
      legL.rotation.x = -0.14;
      shinL.rotation.x = 0.26;
      foreR.rotation.x = -0.35;
      head.rotation.z = 0.1;
      head.rotation.y -= 0.12;
    }
  }
}

export function updateCharacter(rig: Rig, agent: Agent, world: World, dt: number): void {
  applyLook(rig, agent);
  const speed = Math.hypot(agent.x - rig.prevX, agent.z - rig.prevZ) / Math.max(dt, 0.001);
  rig.prevX = agent.x;
  rig.prevZ = agent.z;
  rig.phase += dt * (1.6 + Math.min(speed, 4) * 2.6);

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
  const bedSit = Boolean(sitting && using?.kind === "bed");
  if (bedSit && using) {
    const footX = using.useX - using.x;
    const footZ = using.useZ - using.z;
    const footLen = Math.hypot(footX, footZ) || 1;
    x = using.x + (footX / footLen) * 0.5;
    z = using.z + (footZ / footLen) * 0.5;
    y = surfaceY(using.x, using.z);
  } else if ((sleeping || sitting) && using) {
    const blend = sleeping ? 0.82 : 0.4;
    x = agent.x + (using.x - agent.x) * blend;
    z = agent.z + (using.z - agent.z) * blend;
    y = surfaceY(using.x, using.z) + (sleeping ? 0.5 : 0);
    if (sleeping) lie = -1.2;
  }
  rig.visualY += (y - rig.visualY) * Math.min(1, dt * 8);
  rig.wrapper.position.set(x, rig.visualY, z);
  rig.wrapper.rotation.order = "YXZ";
  rig.wrapper.rotation.y = agent.yaw;
  rig.wrapper.rotation.x = lie;

  const figure = rig.figure;
  const pose: Pose = sleeping ? "sleep" : sitting ? "sit" : talking ? "talk" : working ? "work" : speed < 0.35 ? "idle" : "walk";
  poseFigure(figure, pose, rig.phase, Math.min(1.4, speed / 2.2), rig.manner);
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
  swingFigure(figure, rig.wrapper, agent.yaw, dt);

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
