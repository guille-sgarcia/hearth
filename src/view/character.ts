import * as THREE from "three";
import { appearanceKey, type Appearance } from "../sim/appearance";
import type { Agent, World } from "../sim/types";
import { FLOOR_FINISH, foundationAt, stairVisual, STORY_HEIGHT, terrainHeight } from "../building/occupy.ts";
import { structureById } from "../sim/layout";
import { frontContact, onFrontTread } from "../sim/steps";
import { moodLabel } from "../sim/needs";
import { FACE_MOVES, type FaceMove } from "./figure/head";
import { buildFigure, type Figure } from "./figure/build";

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
  let ground = terrainHeight(x, z) + foundationAt(x, z);
  if (climb !== undefined) return ground + climb;
  if (story === 0) {
    const contact = frontContact(x, z);
    if (contact !== undefined) return ground + contact;
    const cafe = structureById("cinder-green");
    if (cafe && x > cafe.minX && x < cafe.maxX && z > cafe.minZ && z < cafe.maxZ) ground += 0.2;
    return ground;
  }
  return ground + story * STORY_HEIGHT + FLOOR_FINISH;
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
const _parentQ = new THREE.Quaternion();
const _flat = new THREE.Quaternion();
const _flatEuler = new THREE.Euler(0, 0, 0, "YXZ");

/** Turn the foot so its sole is level, keeping the person's facing. */
function levelFoot(foot: THREE.Bone, shin: THREE.Bone, yaw: number): void {
  shin.updateMatrixWorld(true);
  shin.getWorldQuaternion(_parentQ);
  _flatEuler.set(0, yaw, 0);
  _flat.setFromEuler(_flatEuler);
  foot.quaternion.copy(_parentQ.invert()).multiply(_flat);
  foot.rotation.setFromQuaternion(foot.quaternion, "XYZ");
}

/** World position of the sole directly under the ankle. */
function soleAt(foot: THREE.Bone, ankleY: number, out: THREE.Vector3): THREE.Vector3 {
  out.set(0, -ankleY, 0);
  return foot.localToWorld(out);
}

/** Bend that puts the sole on `target`, searching the direction that lifts the foot. */
function liftSole(shin: THREE.Bone, foot: THREE.Bone, ankleY: number, yaw: number, target: number): void {
  const heightAt = (bend: number): number => {
    shin.rotation.x = bend;
    levelFoot(foot, shin, yaw);
    shin.updateMatrixWorld(true);
    return soleAt(foot, ankleY, _sole).y;
  };
  const start = shin.rotation.x;
  const step = heightAt(start + 0.35) >= heightAt(start) ? 0.35 : -0.35;
  let low = start;
  let high = start;
  for (let guard = 0; guard < 6 && heightAt(high) < target; guard += 1) {
    low = high;
    high += step;
  }
  if (heightAt(high) < target) return;
  for (let guard = 0; guard < 10; guard += 1) {
    const mid = (low + high) / 2;
    if (heightAt(mid) < target) low = mid;
    else high = mid;
  }
  shin.rotation.x = high;
  levelFoot(foot, shin, yaw);
}

/**
 * The supporting foot meets the tread under it. A foot that would pass through
 * the next tread is lifted onto that tread. The swinging foot stays in the air.
 */
function plantFeet(rig: Rig, yaw: number, story: number): void {
  const footL = rig.nodes.get("footL");
  const footR = rig.nodes.get("footR");
  const shinL = rig.nodes.get("shinL");
  const shinR = rig.nodes.get("shinR");
  if (!footL || !footR || !shinL || !shinR) return;
  const feet = [footL as THREE.Bone, footR as THREE.Bone];
  const shins = [shinL as THREE.Bone, shinR as THREE.Bone];
  const ankleY = rig.figure.plan.marks.ankle[1];
  rig.wrapper.updateMatrixWorld(true);

  const grounded = feet.map((foot, index) => {
    const at = soleAt(foot, ankleY, new THREE.Vector3());
    return { foot, shin: shins[index], at };
  });
  const here = (x: number, z: number): boolean => onFrontTread(x, z) || stairVisual(x, z, story) !== undefined;
  if (!here(rig.wrapper.position.x, rig.wrapper.position.z) && !grounded.some((item) => here(item.at.x, item.at.z))) return;

  const stance = grounded[0].at.y <= grounded[1].at.y ? grounded[0] : grounded[1];
  const swing = stance === grounded[0] ? grounded[1] : grounded[0];
  levelFoot(stance.foot, stance.shin, yaw);
  stance.shin.updateMatrixWorld(true);
  const planted = soleAt(stance.foot, ankleY, _sole);
  const ground = surfaceY(planted.x, planted.z, story);
  const float = planted.y - ground;
  if (Math.abs(float) > 0.004) rig.wrapper.position.y -= float;
  rig.wrapper.updateMatrixWorld(true);

  swing.shin.updateMatrixWorld(true);
  const other = soleAt(swing.foot, ankleY, _sole);
  const tread = surfaceY(other.x, other.z, story);
  if (other.y < tread - 0.004) liftSole(swing.shin, swing.foot, ankleY, yaw, tread);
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
  let y = surfaceY(agent.x, agent.z, agent.story ?? 0);
  let lie = 0;
  const bedSit = Boolean(sitting && using?.kind === "bed");
  if (bedSit && using) {
    const footX = using.useX - using.x;
    const footZ = using.useZ - using.z;
    const footLen = Math.hypot(footX, footZ) || 1;
    x = using.x + (footX / footLen) * 0.5;
    z = using.z + (footZ / footLen) * 0.5;
    y = surfaceY(using.x, using.z, agent.story ?? 0);
  } else if ((sleeping || sitting) && using) {
    const blend = sleeping ? 0.82 : 0.4;
    x = agent.x + (using.x - agent.x) * blend;
    z = agent.z + (using.z - agent.z) * blend;
    y = surfaceY(using.x, using.z, using.story ?? agent.story ?? 0) + (sleeping ? 0.5 : 0);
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
  if (pose === "walk") plantFeet(rig, agent.yaw, agent.story ?? 0);
  if (sitting) {
    // Lower the hips to the seat.
    const seat = bedSit ? 0.41 : 0.46;
    const hips = figure.bones[0];
    hips.position.y = seat / figure.plan.marks.scale + figure.plan.marks.thighRadius * 0.6;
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
