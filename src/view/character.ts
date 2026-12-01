import * as THREE from "three";
import { appearanceKey, type Appearance } from "../sim/appearance";
import type { Agent, World } from "../sim/types";
import { foundationAt, stairVisual, STORY_HEIGHT, terrainHeight } from "../building/occupy.ts";
import { insideClosedHouse, structureById } from "../sim/layout";
import { moodLabel } from "../sim/needs";
import { FACE_MOVES, type FaceMove } from "./figure/head";
import { buildFigure, type Figure } from "./figure/build";
import type { Landmarks } from "./figure/body";

/**
 * A person on screen. The figure is sculpted from the agent's appearance when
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

/** The lips are sculpted meeting; at rest the jaw only settles them a touch firmer together. */
export const REST_JAW = -0.1;

/** Arms are sculpted held out from the sides; this turn lets them hang. */
const ARM_DOWN = 0.47;

export function surfaceY(x: number, z: number, story = 0): number {
  const climb = stairVisual(x, z, story);
  const raised = climb ?? story * STORY_HEIGHT;
  let ground = terrainHeight(x, z) + foundationAt(x, z);
  if (story === 0 && climb === undefined) {
    if (insideClosedHouse(x, z)) ground += 0.34;
    else {
      const cafe = structureById("cinder-green");
      if (cafe && x > cafe.minX && x < cafe.maxX && z > cafe.minZ && z < cafe.maxZ) ground += 0.2;
    }
  }
  return ground + raised;
}

function attachFigure(rig: Pick<Rig, "wrapper" | "nodes">, look: Appearance): Figure {
  const figure = buildFigure(look);
  rig.wrapper.add(figure.group);
  rig.nodes.clear();
  for (const bone of figure.bones) rig.nodes.set(bone.name, bone);
  return figure;
}

export function bindCharacter(agent: Agent): Rig {
  const wrapper = new THREE.Group();
  wrapper.name = agent.id;
  const nodes = new Map<string, THREE.Object3D>();
  const figure = attachFigure({ wrapper, nodes }, agent.appearance);
  const tag = nameTag(agent.name.split(" ")[0]);
  tag.position.y = 2.02;
  wrapper.add(tag);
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

export type Pose = "idle" | "walk" | "sit" | "sleep" | "nap" | "talk" | "work";

/**
 * The made mattress under a sleeper's hips and feet, above the floor the bed
 * stands on. The linen tops out at half a metre and the cover over the middle
 * of the bed sits a little higher.
 */
export const MATTRESS_ABOVE_FLOOR = 0.53;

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
    armL.rotation.x = -0.42;
    armR.rotation.x = -0.42;
    foreL.rotation.x = -0.62;
    foreR.rotation.x = -0.62;
    spine.rotation.x = 0.05;
    head.rotation.y = Math.sin(phase * 0.4) * 0.1;
  } else if (pose === "sleep" || pose === "nap") {
    // The clip lays the body down. Sleep is on the back. Nap is a shorter curl
    // on the side. Turns are around the joints; the mesh is not moved.
    hips.rotation.x = -Math.PI / 2;
    if (pose === "nap") {
      // Onto the side, knees drawn up, so the hip and both feet meet the mattress.
      hips.rotation.y = 1.4;
      spine.rotation.x = 0.35;
      chest.rotation.x = 0.22;
      neck.rotation.x = 0.16;
      head.rotation.x = 0.12;
      head.rotation.z = 0.2;
      legL.rotation.x = -0.9;
      legR.rotation.x = -0.78;
      legL.rotation.z = 0.16;
      legR.rotation.z = 0.06;
      shinL.rotation.x = 2.14;
      shinR.rotation.x = 2.04;
      footL.rotation.x = 0.25;
      footR.rotation.x = 0.2;
      armL.rotation.set(-0.4, 0.15, -0.85);
      armR.rotation.set(-0.2, 0.1, 0.25);
      foreL.rotation.x = -1.2;
      foreR.rotation.x = -0.85;
    } else {
      // On the back, knees a little up so the heels stay on the mattress.
      legL.rotation.x = -0.9;
      legR.rotation.x = -0.765;
      shinL.rotation.x = 1.62;
      shinR.rotation.x = 1.46;
      footL.rotation.x = 0.2;
      footR.rotation.x = 0.15;
      armL.rotation.set(0.15, 0.25, -0.55);
      armR.rotation.set(0.05, -0.2, 0.62);
      foreL.rotation.x = -0.7;
      foreR.rotation.x = -0.85;
      head.rotation.x = 0.06;
      head.rotation.z = 0.14;
    }
  } else if (pose === "talk") {
    const beat = Math.sin(phase * 0.7);
    legL.rotation.z = 0.03;
    legR.rotation.z = -0.03;
    hips.rotation.z = 0.03;
    spine.rotation.z = -0.03;
    armL.rotation.x = -0.18;
    foreL.rotation.x = -0.5;
    armR.rotation.x = -0.52 + beat * 0.2;
    armR.rotation.z = ARM_DOWN - 0.3;
    foreR.rotation.x = -1.15 - beat * 0.25;
    handR.rotation.x = -0.25 + beat * 0.2;
    head.rotation.y = Math.sin(phase * 0.45) * 0.18;
    head.rotation.x = Math.sin(phase * 0.9) * 0.04;
  } else if (pose === "work") {
    const tap = Math.sin(phase * 1.5);
    armL.rotation.x = -0.62;
    armR.rotation.x = -0.72 + tap * 0.08;
    foreL.rotation.x = -0.82;
    foreR.rotation.x = -0.86 - tap * 0.1;
    spine.rotation.x = 0.08;
    neck.rotation.x = 0.14;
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
      // A hand on the hip, elbow out.
      armL.rotation.z = -ARM_DOWN + 0.5;
      armL.rotation.x = 0.12;
      foreL.rotation.z = -1.45;
      handL.rotation.z = -0.35;
      head.rotation.z = -0.07;
      head.rotation.y += 0.12;
    } else if (manner === 2) {
      // One hand lifted, palm open, mid-remark.
      armR.rotation.x = -0.3;
      armR.rotation.z = ARM_DOWN - 0.2;
      foreR.rotation.x = -1.45;
      foreR.rotation.z = -0.3;
      handR.rotation.x = -0.3;
      handR.rotation.y = 0.5;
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
  const marks = figure.plan.marks;
  const group = figure.group;
  const bone = (name: string): THREE.Object3D => figure.bones.find((item) => item.name === name)!;
  const hips = bone("hips");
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
  const joint = probeGroup(group, hips, 0, 0, 0);
  return { y: (hipY + footY) / 2, hipX: joint.x, hipZ: joint.z, hipY, footY, footZ };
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
  const napping = action?.type === "use" && action.verb === "nap";
  const sitting = action?.type === "use" && action.verb === "sit";
  const talking = action?.type === "talk";
  const working = action?.type === "shift" || (action?.type === "use" && (action.verb === "work" || action.verb === "eat"));
  const lying = Boolean((sleeping || napping) && using?.kind === "bed");

  const figure = rig.figure;
  const pose: Pose = lying ? (napping ? "nap" : "sleep") : sitting ? "sit" : talking ? "talk" : working ? "work" : speed < 0.35 ? "idle" : "walk";
  poseFigure(figure, pose, rig.phase, Math.min(1.4, speed / 2.2), rig.manner);
  const bedSit = Boolean(sitting && using?.kind === "bed");
  if (sitting) {
    // Lower the hips to the seat.
    const seat = bedSit ? 0.41 : 0.46;
    const hips = figure.bones[0];
    hips.position.y = seat / figure.plan.marks.scale + figure.plan.marks.thighRadius * 0.6;
  }

  let x = agent.x;
  let z = agent.z;
  let y = surfaceY(agent.x, agent.z, agent.story ?? 0);
  let yaw = agent.yaw;
  if (lying && using) {
    // Head toward the headboard, feet toward the side the person walked up to.
    yaw = Math.atan2(using.useX - using.x, using.useZ - using.z);
    rig.wrapper.rotation.order = "YXZ";
    rig.wrapper.rotation.y = yaw;
    rig.wrapper.rotation.x = 0;
    rig.wrapper.updateMatrixWorld(true);
    const support = lieSupport(figure);
    const floor = surfaceY(using.x, using.z, using.story ?? agent.story ?? 0);
    y = floor + MATTRESS_ABOVE_FLOOR - support.y;
    const cos = Math.cos(yaw);
    const sin = Math.sin(yaw);
    x = using.x - (support.hipX * cos + support.hipZ * sin);
    z = using.z - (-support.hipX * sin + support.hipZ * cos);
    rig.visualY = y;
  } else if (bedSit && using) {
    const footX = using.useX - using.x;
    const footZ = using.useZ - using.z;
    const footLen = Math.hypot(footX, footZ) || 1;
    x = using.x + (footX / footLen) * 0.5;
    z = using.z + (footZ / footLen) * 0.5;
    y = surfaceY(using.x, using.z, agent.story ?? 0);
  } else if (sitting && using) {
    const blend = 0.4;
    x = agent.x + (using.x - agent.x) * blend;
    z = agent.z + (using.z - agent.z) * blend;
    y = surfaceY(using.x, using.z, using.story ?? agent.story ?? 0);
  }
  if (!lying) rig.visualY += (y - rig.visualY) * Math.min(1, dt * 8);
  rig.wrapper.position.set(x, rig.visualY, z);
  rig.wrapper.rotation.order = "YXZ";
  rig.wrapper.rotation.y = yaw;
  rig.wrapper.rotation.x = 0;

  rig.blink -= dt;
  let closed = sleeping || napping ? 1 : 0;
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
  figure.gaze(rig.look.x, sleeping || napping ? -0.3 : rig.look.y);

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
  } else if (sleeping || napping) {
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

  for (const lid of figure.lids) {
    lid.visible = closed > 0;
    lid.rotation.x = closed ? 1.02 : -0.35;
  }
}
