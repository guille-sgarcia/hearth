import * as THREE from "three";
import { appearanceKey, type Appearance } from "../sim/appearance";
import type { Action, Agent, SimObject, World } from "../sim/types";
import { fixtureOf, seatBeside } from "../sim/object-actions";
import { clipAmount, resolveClip, sampleClip } from "./action-clip";
import { BONE } from "./figure/body";
import { foundationAt, plateTopAt, stairVisual, terrainHeight } from "../building/occupy.ts";
import { FINISHED_FLOOR, finishedFloorY } from "../building/stories.ts";
import { insideClosedHouse, structureById } from "../sim/layout";
import { entryContact, frontContact, onFrontTread } from "../sim/steps";
import { moodLabel } from "../sim/needs";
import { foldSeat, namedCushion } from "./seat-contact";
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
  const cafe = structureById("cinder-green");
  if (cafe && x > cafe.minX && x < cafe.maxX && z > cafe.minZ && z < cafe.maxZ) return walk + 0.2;
  return walk;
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
const _sole = new THREE.Vector3();

/**
 * How far the lower shoe sits above the wrapper origin after the pose.
 * Idle and the walk move the shoes off the origin the body stands on.
 * Negative means a shoe is already through the floor.
 */
export function soleAboveOrigin(wrapper: THREE.Object3D, bones: readonly THREE.Object3D[]): number {
  wrapper.updateMatrixWorld(true);
  let min = Infinity;
  for (const bone of bones) {
    if (bone.name !== "footL" && bone.name !== "footR") continue;
    for (const child of bone.children) {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) continue;
      const pos = mesh.geometry.getAttribute("position") as THREE.BufferAttribute | undefined;
      if (!pos) continue;
      for (let i = 0; i < pos.count; i++) {
        // The sole is the bottom of the shoe. A vertex up the ankle cannot be the contact.
        if (pos.getY(i) > 0.03) continue;
        _sole.fromBufferAttribute(pos, i).applyMatrix4(mesh.matrixWorld);
        if (_sole.y < min) min = _sole.y;
      }
    }
  }
  if (!Number.isFinite(min)) return 0;
  return min - wrapper.position.y;
}

const _shoeBox = new THREE.Box3();

/** Lowest point of a foot mesh, in world space. */
function shoeBottom(bone: THREE.Object3D): number | null {
  let bottom: number | null = null;
  bone.updateMatrixWorld(true);
  bone.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh || !mesh.geometry) return;
    if (!mesh.geometry.boundingBox) mesh.geometry.computeBoundingBox();
    const bounds = mesh.geometry.boundingBox;
    if (!bounds) return;
    _shoeBox.copy(bounds).applyMatrix4(mesh.matrixWorld);
    bottom = bottom === null ? _shoeBox.min.y : Math.min(bottom, _shoeBox.min.y);
  });
  return bottom;
}

/**
 * On a front tread, both soles sit on that tread. The walk and the idle cock
 * otherwise hold the shoes above the stone.
 */
function plantFeet(rig: Rig, story: number): void {
  const x = rig.wrapper.position.x;
  const z = rig.wrapper.position.z;
  if (!onFrontTread(x, z)) return;
  const tread = surfaceY(x, z, story);
  for (const side of ["L", "R"]) {
    const leg = rig.nodes.get(`leg${side}`);
    const shin = rig.nodes.get(`shin${side}`);
    const foot = rig.nodes.get(`foot${side}`);
    if (leg) leg.rotation.set(0, 0, 0);
    if (shin) shin.rotation.set(0, 0, 0);
    if (foot) foot.rotation.set(0, 0, 0);
  }
  rig.wrapper.updateMatrixWorld(true);
  let bottom: number | null = null;
  for (const side of ["L", "R"]) {
    const foot = rig.nodes.get(`foot${side}`);
    if (!foot) continue;
    const shoe = shoeBottom(foot);
    if (shoe === null) continue;
    bottom = bottom === null ? shoe : Math.min(bottom, shoe);
  }
  if (bottom === null) return;
  // Sit the sole on the stone. The mesh bound is the lowest vertex; a hair of press keeps the shoe from reading as airborne.
  rig.wrapper.position.y -= bottom - tread + 0.012;
}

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

export type Pose = "idle" | "walk" | "sit" | "sleep" | "nap" | "lie" | "talk" | "work" | "curl" | "recline" | "sweep" | "chop" | "bite" | "reach" | "rinse" | "type" | "call" | "answer" | "read" | "listen";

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
  } else if (pose === "lie") {
    // Upright frame of a lie: the sleep clip pitches the whole body back onto the bed.
    legL.rotation.x = -0.22;
    legR.rotation.x = -0.08;
    shinL.rotation.x = 0.35;
    shinR.rotation.x = 0.16;
    armL.rotation.x = -0.15;
    armL.rotation.z = -0.15;
    armR.rotation.x = -0.28;
    armR.rotation.z = 0.2;
    head.rotation.z = 0.18;
    head.rotation.x = 0.08;
    chest.rotation.x = Math.sin(phase * 0.55) * 0.04;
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
  } else if (pose === "type") {
    const tap = Math.sin(phase * 1.6);
    legL.rotation.x = -1.45;
    legR.rotation.x = -1.45;
    shinL.rotation.x = 1.4;
    shinR.rotation.x = 1.4;
    spine.rotation.x = 0.12;
    neck.rotation.x = 0.16;
    armL.rotation.x = -0.72;
    armR.rotation.x = -0.78 + tap * 0.08;
    foreL.rotation.x = -0.9;
    foreR.rotation.x = -0.95 - tap * 0.1;
    head.rotation.x = 0.08;
  } else if (pose === "curl") {
    legL.rotation.x = -1.15;
    legR.rotation.x = -0.95;
    shinL.rotation.x = 1.4;
    shinR.rotation.x = 1.2;
    armL.rotation.x = -0.45;
    armR.rotation.x = -0.6;
    armL.rotation.z = -0.2;
    head.rotation.z = 0.28;
    head.rotation.x = 0.12;
    chest.rotation.x = Math.sin(phase * 0.7) * 0.03;
  } else if (pose === "recline") {
    legL.rotation.x = -1.15;
    legR.rotation.x = -1.05;
    shinL.rotation.x = 0.55;
    shinR.rotation.x = 0.4;
    spine.rotation.x = -0.55;
    chest.rotation.x = -0.16;
    head.rotation.x = -0.08;
    armL.rotation.x = -0.2;
    armR.rotation.x = -0.25;
    armL.rotation.z = -0.4;
    armR.rotation.z = 0.4;
  } else if (pose === "sweep") {
    const sweep = Math.sin(phase * 1.4);
    spine.rotation.x = 0.62;
    neck.rotation.x = 0.22;
    armL.rotation.x = -1.25;
    armR.rotation.x = -1.32;
    armL.rotation.z = -0.12 + sweep * 0.4;
    armR.rotation.z = 0.12 + sweep * 0.4;
    foreL.rotation.x = -0.55;
    foreR.rotation.x = -0.6;
  } else if (pose === "chop") {
    const chop = Math.sin(phase * 2.4);
    spine.rotation.x = 0.28;
    neck.rotation.x = 0.12;
    armL.rotation.x = -0.7;
    armR.rotation.x = -0.85 + chop * 0.18;
    foreL.rotation.x = -0.9;
    foreR.rotation.x = -1.05 - chop * 0.2;
  } else if (pose === "bite") {
    const chew = Math.sin(phase * 2.2);
    armR.rotation.x = -1.15;
    armR.rotation.z = 0.35;
    foreR.rotation.x = -1.35 + chew * 0.12;
    handR.rotation.x = -0.4;
    armL.rotation.x = -0.2;
    head.rotation.x = 0.06;
  } else if (pose === "reach") {
    const pull = Math.sin(phase * 1.1);
    spine.rotation.x = 0.12;
    armR.rotation.x = -1.25 + pull * 0.15;
    armR.rotation.z = 0.15;
    foreR.rotation.x = -0.35;
    armL.rotation.x = -0.35;
  } else if (pose === "call") {
    const talk = Math.sin(phase * 1.4);
    armR.rotation.x = -0.35;
    armR.rotation.z = -0.55;
    foreR.rotation.x = -2.35;
    handR.rotation.x = -0.4;
    head.rotation.z = 0.22;
    head.rotation.y = -0.28;
    head.rotation.x = talk * 0.04;
    armL.rotation.x = -0.12;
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
  } else if (pose === "read") {
    spine.rotation.x = 0.12;
    neck.rotation.x = 0.28;
    head.rotation.x = 0.55;
    armL.rotation.x = -0.55;
    armL.rotation.z = -0.35;
    armR.rotation.x = -0.62;
    armR.rotation.z = 0.28;
    foreL.rotation.x = -1.45;
    foreR.rotation.x = -1.4;
    handL.rotation.x = -0.2;
    handR.rotation.x = -0.25;
  } else if (pose === "listen") {
    const beat = Math.sin(phase * 2.2);
    hips.rotation.z = 0.04;
    spine.rotation.x = 0.08;
    neck.rotation.x = -0.06;
    head.rotation.z = 0.1 + beat * 0.05;
    head.rotation.y = 0.14;
    armR.rotation.x = -0.85;
    armR.rotation.z = ARM_DOWN - 0.22;
    foreR.rotation.x = -1.55;
    handR.rotation.x = -0.2;
    armL.rotation.x = 0.04 + beat * 0.1;
    armL.rotation.z = -ARM_DOWN + beat * 0.04;
  } else if (pose === "rinse") {
    // Lean over the basin and put both hands in it. The chest stays above the rim.
    const swish = Math.sin(phase * 1.4);
    spine.rotation.x = 0.42;
    neck.rotation.x = 0.18;
    armL.rotation.x = -0.95;
    armR.rotation.x = -1.05 + swish * 0.06;
    armL.rotation.z = -0.15;
    armR.rotation.z = 0.15;
    foreL.rotation.x = -0.85;
    foreR.rotation.x = -0.95;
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

function showBook(figure: Figure, open: boolean): void {
  const hand = figure.bones[BONE.handR];
  let book = hand.getObjectByName("held-book");
  if (!book && open) {
    book = new THREE.Mesh(
      new THREE.BoxGeometry(0.12, 0.17, 0.028),
      new THREE.MeshStandardMaterial({ color: "#8d2f2a", roughness: 0.62 }),
    );
    book.name = "held-book";
    book.castShadow = true;
    book.position.set(0.06, 0.14, 0.02);
    book.rotation.set(1.15, 0.2, -0.2);
    const page = new THREE.Mesh(
      new THREE.BoxGeometry(0.1, 0.15, 0.008),
      new THREE.MeshStandardMaterial({ color: "#f4efe4", roughness: 0.85 }),
    );
    page.position.set(0, 0, 0.012);
    book.add(page);
    hand.add(book);
  }
  if (book) book.visible = open;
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
  const start = figure.bones.map((bone) => ({ q: bone.quaternion.clone(), p: bone.position.clone() }));
  poseFigure(figure, to, phase, 0, mannerOf(to));
  figure.bones.forEach((bone, index) => {
    const posed = start[index];
    if (!posed) return;
    const targetQ = bone.quaternion.clone();
    const targetP = bone.position.clone();
    bone.quaternion.copy(posed.q).slerp(targetQ, mix);
    bone.position.copy(posed.p).lerp(targetP, mix);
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

/**
 * The watch clip sits on a nearby chair when one is free, and stays standing
 * in front of the screen when the room has no seat close by.
 */
function placeWatch(
  screen: SimObject,
  agent: Agent,
  world: World,
  u: number,
  sample: ReturnType<typeof sampleClip>,
) {
  const seat = seatBeside(world, screen, agent.id);
  const anchor = seat ?? screen;
  const dx = anchor.x - anchor.useX;
  const dz = anchor.z - anchor.useZ;
  const len = Math.hypot(dx, dz) || 1;
  const fx = dx / len;
  const fz = dz / len;
  const holdBack = seat ? stopShort("sit", fixtureOf(seat)) : 0.42;
  const travel = Math.max(0, len - holdBack) * sample.onto;
  const hipX = anchor.useX + fx * travel;
  const hipZ = anchor.useZ + fz * travel;
  const floor = surfaceY(hipX, hipZ, screen.story ?? agent.story ?? 0);
  const support = seat ? contactHeight("sit", fixtureOf(seat)) : 0;
  return {
    u,
    clip: "watch" as const,
    x: hipX,
    z: hipZ,
    y: floor,
    pitch: seat ? sample.pitch : 0,
    yaw: Math.atan2(screen.x - anchor.x, screen.z - anchor.z),
    from: sample.from,
    to: seat ? sample.to : "idle",
    mix: sample.mix,
    drop: seat ? sample.drop : 0,
    cushion: support,
  };
}

/**
 * Root motion for a preset clip. A lie keeps the back and the feet on the
 * mattress. Everything else keeps the feet on the floor, and a sit lowers the
 * hips onto the cushion instead of dropping the whole body through it.
 */
function placeClip(action: Extract<Action, { type: "use" }>, object: SimObject, agent: Agent, figure: Figure, world: World) {
  const clip = resolveClip(action.clip, action.verb);
  const u = clipAmount(clip, action.stage, action.stageTime ?? 0);
  const sample = sampleClip(clip, u);
  if (clip === "watch") return placeWatch(object, agent, world, u, sample);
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
    };
  }
  const dx = object.x - object.useX;
  const dz = object.z - object.useZ;
  const len = Math.hypot(dx, dz) || 1;
  const fx = dx / len;
  const fz = dz / len;
  const hipH = figure.plan.joints[0][1] * figure.plan.marks.scale;
  const gap = len;
  const holdBack = stopShort(clip, fixtureOf(object));
  const travel = Math.max(0, gap - holdBack) * sample.onto;
  const hipX = object.useX + fx * travel;
  const hipZ = object.useZ + fz * travel;
  const floor = surfaceY(hipX, hipZ, object.story ?? agent.story ?? 0);
  const fixture = fixtureOf(object);
  const support = contactHeight(clip, fixture);
  const basin = fixture === "tub" ? 0.12 : 0;
  const along = sample.lie ? hipH * Math.sin(sample.pitch) : 0;
  let y = floor + basin;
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
    x: hipX - fx * along,
    z: hipZ - fz * along,
    y,
    pitch: sample.pitch,
    yaw: Math.atan2(dx, dz),
    from: sample.from,
    to: sample.to,
    mix: sample.mix,
    drop: sample.drop,
    cushion: support,
  };
}

const LYING = new Set(["sleep", "nap", "recline"]);
const SEAT_BONES = ["hips", "legL", "legR", "shinL", "shinR"] as const;

/** Fold the seat onto `cushion`, then ease from the clip pose toward it by `drop`. */
function blendSeat(figure: Figure, cushion: number, drop: number): void {
  const bones = figure.bones as THREE.Bone[];
  const pick = (name: string) => bones.find((item) => item.name === name);
  const before = SEAT_BONES.map((name) => {
    const bone = pick(name);
    return bone ? { bone, y: bone.position.y, rot: bone.rotation.clone() } : null;
  });
  foldSeat(bones, figure.plan, cushion);
  if (drop >= 0.999) return;
  for (const entry of before) {
    if (!entry) continue;
    const { bone, y, rot } = entry;
    bone.position.y = y + (bone.position.y - y) * drop;
    bone.rotation.set(
      rot.x + (bone.rotation.x - rot.x) * drop,
      rot.y + (bone.rotation.y - rot.y) * drop,
      rot.z + (bone.rotation.z - rot.z) * drop,
    );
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
  const clip = action?.type === "use" && using ? placeClip(action, using, agent, rig.figure, world) : null;
  const sleeping = Boolean(clip && (clip.clip === "sleep" || clip.clip === "nap" || clip.clip === "recline") && clip.u > 0.62);
  const talking = action?.type === "talk";
  const working =
    action?.type === "shift" ||
    (clip != null && (clip.clip === "work" || clip.clip === "cook" || clip.clip === "tidy") && clip.u > 0.35);

  let x = agent.x;
  let z = agent.z;
  let y = surfaceY(agent.x, agent.z, agent.story ?? 0);
  let lie = 0;
  let yaw = agent.yaw;
  if (clip) {
    x = clip.x;
    z = clip.z;
    y = clip.y;
    lie = clip.pitch;
    yaw = clip.yaw;
    if (clip.clip === "sleep" && (action?.type !== "use" || (action.stage ?? "hold") === "hold")) {
      lie += Math.sin(rig.phase * 0.55) * 0.012;
    }
  }
  rig.visualY += (y - rig.visualY) * Math.min(1, dt * (clip ? 14 : 8));
  rig.wrapper.position.set(x, rig.visualY, z);
  rig.wrapper.rotation.order = "YXZ";
  rig.wrapper.rotation.y = yaw;
  rig.wrapper.rotation.x = lie;
  rig.wrapper.rotation.z = 0;

  const figure = rig.figure;
  // Settled on a bed: the lying pose itself puts the hips and the feet on one
  // plane, and that plane is set down on the mattress instead of pitching the
  // whole body through the bed. Getting in and out stays the authored clip.
  const onMattress =
    clip != null &&
    using?.kind === "bed" &&
    (clip.clip === "sleep" || clip.clip === "nap") &&
    action?.type === "use" &&
    (action.stage ?? "hold") === "hold";
  if (onMattress && using && clip) {
    poseFigure(figure, clip.clip === "nap" ? "nap" : "sleep", rig.phase, 0, 0);
    // Head toward the headboard, feet toward the side the person walked up to.
    const bedYaw = Math.atan2(using.useX - using.x, using.useZ - using.z);
    rig.wrapper.rotation.y = bedYaw;
    rig.wrapper.rotation.x = 0;
    rig.wrapper.updateMatrixWorld(true);
    const support = lieSupport(figure);
    const floor = surfaceY(using.x, using.z, using.story ?? agent.story ?? 0);
    const cos = Math.cos(bedYaw);
    const sin = Math.sin(bedYaw);
    rig.visualY = floor + MATTRESS_ABOVE_FLOOR - support.y;
    rig.wrapper.position.set(
      using.x - (support.hipX * cos + support.hipZ * sin),
      rig.visualY,
      using.z - (-support.hipX * sin + support.hipZ * cos),
    );
    showBook(figure, false);
  } else if (clip) {
    // The clip pitches the wrapper back, so its sleep key is the upright-frame lie.
    const frame = (pose: Pose): Pose => (pose === "sleep" ? "lie" : pose);
    blendPose(figure, frame(clip.from), frame(clip.to), clip.mix, rig.phase, rig.manner);
    const named = using && !LYING.has(clip.clip) ? namedCushion(using) : undefined;
    if (clip.drop > 0.001 && named !== undefined) {
      // The lounge and the chairs: the clothed seat meets the measured pad and the
      // knee folds so the sole stays on the floor, eased in with the drop.
      rig.wrapper.updateMatrixWorld(true);
      blendSeat(figure, named, clip.drop);
    } else if (clip.drop > 0.001) {
      const hips = figure.bones[0];
      const rest = figure.plan.joints[0][1];
      const seated = clip.cushion / figure.plan.marks.scale + figure.plan.marks.thighRadius * 0.55;
      hips.position.y = rest + (seated - rest) * clip.drop;
    }
    showBook(figure, clip.clip === "read" && clip.u > 0.55);
  } else {
    showBook(figure, false);
    const pose: Pose = talking ? "talk" : working ? "work" : speed < 0.35 ? "idle" : "walk";
    poseFigure(figure, pose, rig.phase, Math.min(1.4, speed / 2.2), rig.manner);
    // The pose leaves the shoes above or below the surface. Shift the whole
    // body so the lower shoe rests on it: interior floor 0.34, ground and sidewalk 0.
    rig.wrapper.position.y = rig.visualY - soleAboveOrigin(rig.wrapper, figure.bones);
    // On a front tread both soles stand on that tread.
    if (pose === "walk" || pose === "idle") plantFeet(rig, agent.story ?? 0);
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

  for (const lid of figure.lids) {
    lid.visible = closed > 0;
    lid.rotation.x = closed ? 1.02 : -0.35;
  }
}
