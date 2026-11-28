import * as THREE from "three";
import type { Agent, World } from "../sim/types";
import { insideClosedHouse, structureById } from "../sim/layout";

/**
 * Drives a person authored in art/blender/characters/person.blend.
 * The mesh is not built here. Material colors are the create-a-sim hook
 * on the Blender material slots.
 */
export type Rig = {
  wrapper: THREE.Group;
  nodes: Map<string, THREE.Object3D>;
  phase: number;
  blink: number;
  blinkHold: number;
  prevX: number;
  prevZ: number;
  visualY: number;
};

const HAIR = ["crop", "bob", "waves", "tie"] as const;

/** Shoe soles in person.glb sit this far above the person root. */
const SOLE = 0.035;

export function surfaceY(x: number, z: number): number {
  if (insideClosedHouse(x, z)) return 0.34;
  const cafe = structureById("cinder-green");
  if (cafe && x > cafe.minX && x < cafe.maxX && z > cafe.minZ && z < cafe.maxZ) return 0.2;
  return 0;
}

function plant(surface: number): number {
  return surface - SOLE;
}

export function bindCharacter(template: THREE.Object3D, agent: Agent): Rig {
  const model = template.clone(true);
  const wrapper = new THREE.Group();
  wrapper.name = agent.id;
  wrapper.add(model);
  const nodes = new Map<string, THREE.Object3D>();
  model.traverse((obj) => {
    nodes.set(obj.name, obj);
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh) return;
    const source = mesh.material as THREE.MeshStandardMaterial;
    const mat = source.clone();
    if (mat.name === "Skin") {
      mat.color.set(agent.appearance.skin);
      mat.emissive.set(agent.appearance.skin);
      mat.emissiveIntensity = 0.045;
    } else if (mat.name === "Hair" || mat.name === "HairBob") {
      mat.color.set(agent.appearance.hairColor);
      if (mat.name === "HairBob") mat.roughness = 0.92;
    }
    else if (mat.name === "Top" || mat.name === "Collar" || mat.name === "Cuff") {
      mat.color.set(agent.appearance.top);
      mat.map = fabricMap(agent.appearance.top);
      mat.roughness = 0.62;
      if (mat.name !== "Top") mat.color.multiplyScalar(0.72);
    }
    else if (mat.name === "Bottom") {
      mat.color.set(agent.appearance.bottom);
      mat.map = fabricMap(agent.appearance.bottom);
      mat.roughness = 0.7;
    }
    else if (mat.name === "Shoes") mat.color.set(agent.appearance.shoes);
    else if (mat.name === "Eye") mat.color.set(agent.appearance.eye);
    mesh.material = mat;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    mesh.frustumCulled = true;
  });
  for (const style of HAIR) {
    const hair = nodes.get(`hair_${style}`);
    if (hair) hair.visible = agent.appearance.hair === style;
  }
  for (const obj of nodes.values()) {
    if (obj.name.startsWith("clothes_")) obj.visible = obj.name.split("_")[1] === agent.appearance.clothes;
    if (obj.name.startsWith("face_")) obj.visible = obj.name.split("_")[1] === agent.appearance.face;
    const mesh = obj as THREE.Mesh;
    const matName = mesh.isMesh ? (mesh.material as THREE.Material).name : "";
    if (obj.name === "plumbob" || matName === "Plumbob") obj.visible = agent.role === "player";
  }
  const tag = nameTag(agent.name.split(" ")[0]);
  tag.position.y = 2.58;
  wrapper.add(tag);
  return {
    wrapper,
    nodes,
    phase: agent.name.length,
    blink: 1.5 + agent.name.length * 0.15,
    blinkHold: 0,
    prevX: agent.x,
    prevZ: agent.z,
    visualY: plant(surfaceY(agent.x, agent.z)),
  };
}

const fabricCache = new Map<string, THREE.CanvasTexture>();

function fabricMap(color: string): THREE.CanvasTexture {
  const cached = fabricCache.get(color);
  if (cached) return cached;
  const canvas = document.createElement("canvas");
  canvas.width = 64;
  canvas.height = 64;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    ctx.fillStyle = "#f4f1ec";
    ctx.fillRect(0, 0, 64, 64);
    ctx.strokeStyle = "rgba(40, 28, 18, 0.22)";
    ctx.lineWidth = 1;
    for (let i = -64; i < 128; i += 5) {
      ctx.beginPath();
      ctx.moveTo(i, 0);
      ctx.lineTo(i + 48, 64);
      ctx.stroke();
    }
    ctx.strokeStyle = "rgba(255, 255, 255, 0.28)";
    for (let y = 2; y < 64; y += 4) {
      ctx.beginPath();
      ctx.moveTo(0, y);
      ctx.lineTo(64, y);
      ctx.stroke();
    }
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.wrapS = THREE.RepeatWrapping;
  texture.wrapT = THREE.RepeatWrapping;
  texture.repeat.set(4, 4);
  fabricCache.set(color, texture);
  return texture;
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

function node(rig: Rig, name: string): THREE.Object3D | undefined {
  return rig.nodes.get(name);
}

function setX(rig: Rig, name: string, value: number): void {
  const part = node(rig, name);
  if (part) part.rotation.x = value;
}

const HEIGHT = { short: 0.88, average: 1, tall: 1.12 } as const;
const FAT = { lean: 0.84, average: 1, heavy: 1.26 } as const;
const MUSCLE = { soft: 0.9, fit: 1, muscular: 1.22 } as const;
const WIDTH = { narrow: 0.84, average: 1, wide: 1.22 } as const;
const FULL = { flat: 0.72, average: 1, full: 1.38 } as const;

function applyBody(rig: Rig, look: Agent["appearance"]): void {
  const male = look.sex === "male";
  const sex = male
    ? { shoulder: 1.16, hip: 0.9, chest: 0.82, waist: 1.04, arm: 1.14, leg: 1.02, neck: 1.2 }
    : { shoulder: 1.02, hip: 1.16, chest: 1.22, waist: 0.86, arm: 0.92, leg: 1, neck: 0.96 };
  const fat = FAT[look.fat] ?? 1;
  const muscle = MUSCLE[look.muscle] ?? 1;
  const legacy = look.build === "broad" ? 1.05 : look.build === "slight" ? 0.95 : 1;
  const shoulder = (WIDTH[look.shoulders] ?? 1) * sex.shoulder * legacy;
  const chest = (FULL[look.chest] ?? 1) * sex.chest;
  const waist = (WIDTH[look.waist] ?? 1) * sex.waist;
  const hip = (WIDTH[look.hips] ?? 1) * sex.hip * (0.9 + 0.1 * fat);
  const armGirth = fat * muscle * sex.arm;
  const legGirth = (0.92 + 0.08 * muscle) * fat * sex.leg;

  const torso = rig.nodes.get("torso");
  if (torso) torso.scale.set(shoulder, 1, 1);
  const waistNode = rig.nodes.get("body_waist");
  if (waistNode) waistNode.scale.set(waist / Math.max(0.65, shoulder), 1, 0.88 + 0.18 * fat);
  const chestNode = rig.nodes.get("chest");
  if (chestNode) chestNode.scale.set(0.9 + 0.2 * chest, 1, 0.75 + 0.4 * chest);
  const hips = rig.nodes.get("hips");
  if (hips) hips.scale.set(hip, 1, 0.9 + 0.16 * fat);
  const neck = rig.nodes.get("neck");
  if (neck) neck.scale.set(sex.neck * (0.95 + 0.08 * fat), 1, sex.neck * 0.85);
  for (const name of ["arm_l_mesh", "arm_r_mesh"]) {
    const mesh = rig.nodes.get(name);
    if (mesh) mesh.scale.set(armGirth, 1, armGirth);
  }
  for (const name of ["leg_l_mesh", "leg_r_mesh", "shin_l_mesh", "shin_r_mesh"]) {
    const mesh = rig.nodes.get(name);
    if (mesh) mesh.scale.set(legGirth, 1, legGirth);
  }
}

export function applyLook(rig: Rig, agent: Agent): void {
  const look = agent.appearance;
  rig.wrapper.scale.setScalar(HEIGHT[look.height] ?? 1);
  applyBody(rig, look);
  for (const obj of rig.nodes.values()) {
    const mesh = obj as THREE.Mesh;
    if (mesh.isMesh) {
      const mat = mesh.material as THREE.MeshStandardMaterial;
      if (mat.name === "Skin") {
        mat.color.set(look.skin);
        mat.emissive.set(look.skin);
      } else if (mat.name === "Hair" || mat.name === "HairBob") {
        mat.color.set(look.hairColor);
        if (mat.name === "HairBob") mat.roughness = 0.92;
      } else if (mat.name === "Top" || mat.name === "Collar" || mat.name === "Cuff") {
        mat.color.set(look.top);
        mat.map = fabricMap(look.top);
        if (mat.name !== "Top") mat.color.multiplyScalar(0.72);
      } else if (mat.name === "Bottom") {
        mat.color.set(look.bottom);
        mat.map = fabricMap(look.bottom);
      } else if (mat.name === "Shoes") mat.color.set(look.shoes);
      else if (mat.name === "Eye") mat.color.set(look.eye);
    }
    if (obj.name.startsWith("hair_")) obj.visible = obj.name === `hair_${look.hair}`;
    if (obj.name.startsWith("clothes_")) obj.visible = false;
    if (obj.name.startsWith("face_")) obj.visible = obj.name.split("_")[1] === look.face;
    const matName = mesh.isMesh ? (mesh.material as THREE.Material).name : "";
    if (obj.name === "plumbob" || matName === "Plumbob") obj.visible = agent.role === "player";
    if (obj.name.endsWith("_nose")) {
      const scale = look.nose === "button" ? [1.3, 0.8, 0.75] : look.nose === "strong" ? [0.7, 1.22, 1.38] : [1, 1, 1];
      obj.scale.set(scale[0], scale[1], scale[2]);
    }
    if (obj.name.endsWith("_mouth") || obj.name.endsWith("_line")) {
      const scale = look.mouth === "small" ? [0.7, 1, 0.78] : look.mouth === "full" ? [1.32, 1, 1.28] : [1, 1, 1];
      obj.scale.set(scale[0], scale[1], scale[2]);
    }
  }
}

export function updateCharacter(rig: Rig, agent: Agent, world: World, dt: number): void {
  applyLook(rig, agent);
  const speed = Math.hypot(agent.x - rig.prevX, agent.z - rig.prevZ) / Math.max(dt, 0.001);
  rig.prevX = agent.x;
  rig.prevZ = agent.z;
  rig.phase += dt * (1.6 + Math.min(speed, 4) * 2.6);
  rig.blink -= dt;
  let eye = 1;
  if (rig.blink <= 0) {
    rig.blinkHold -= dt;
    eye = 0.08;
    if (rig.blinkHold <= 0) {
      rig.blink = 2.2 + Math.random() * 3.2;
      rig.blinkHold = 0.1;
    }
  }

  const action = agent.action;
  const using = action?.type === "use" ? world.objects.find((object) => object.id === action.objectId) : undefined;
  const sleeping = action?.type === "use" && action.verb === "sleep";
  const sitting = action?.type === "use" && action.verb === "sit";
  const talking = action?.type === "talk";
  const working = action?.type === "use" && (action.verb === "work" || action.verb === "eat");

  let x = agent.x;
  let z = agent.z;
  let y = plant(surfaceY(agent.x, agent.z));
  let lie = 0;
  const bedSit = Boolean(sitting && using?.kind === "bed");
  if (bedSit && using) {
    const footX = using.useX - using.x;
    const footZ = using.useZ - using.z;
    const footLen = Math.hypot(footX, footZ) || 1;
    x = using.x + (footX / footLen) * 0.5;
    z = using.z + (footZ / footLen) * 0.5;
    y = plant(surfaceY(using.x, using.z));
  } else if ((sleeping || sitting) && using) {
    const blend = sleeping ? 0.82 : 0.4;
    x = agent.x + (using.x - agent.x) * blend;
    z = agent.z + (using.z - agent.z) * blend;
    y = plant(surfaceY(using.x, using.z)) + (sleeping ? 0.46 : 0.02);
    if (sleeping) lie = -1.15;
  }
  rig.visualY += (y - rig.visualY) * Math.min(1, dt * 8);
  rig.wrapper.position.set(x, rig.visualY, z);
  rig.wrapper.rotation.order = "YXZ";
  rig.wrapper.rotation.y = -agent.yaw;
  rig.wrapper.rotation.x = lie;

  const swing = Math.sin(rig.phase) * Math.min(0.7, speed * 0.22);
  const hipsRest = node(rig, "hips");
  if (hipsRest && !bedSit) hipsRest.position.y = 1.02;
  if (sleeping) {
    setX(rig, "leg_l", 0.4);
    setX(rig, "leg_r", 0.25);
    setX(rig, "shin_l", -0.5);
    setX(rig, "shin_r", -0.3);
    setX(rig, "arm_l", 0.2);
    setX(rig, "arm_r", 0.35);
    eye = 0.05;
  } else if (sitting) {
    const hips = node(rig, "hips");
    if (bedSit) {
      if (hips) hips.position.y = 0.38;
      setX(rig, "leg_l", -1.48);
      setX(rig, "leg_r", -1.48);
      setX(rig, "shin_l", 1.08);
      setX(rig, "shin_r", 1.08);
    } else {
      setX(rig, "leg_l", -1.15);
      setX(rig, "leg_r", -1.15);
      setX(rig, "shin_l", 1.3);
      setX(rig, "shin_r", 1.3);
    }
    setX(rig, "arm_l", 0.04);
    setX(rig, "arm_r", 0.04);
    setX(rig, "fore_l", -0.08);
    setX(rig, "fore_r", -0.08);
    const armL = node(rig, "arm_l");
    const armR = node(rig, "arm_r");
    if (armL) armL.rotation.z = 0.08;
    if (armR) armR.rotation.z = -0.08;
    if (hips && !bedSit) {
      hips.rotation.z = 0;
      hips.position.x = 0;
    }
  } else if (talking) {
    const beat = Math.sin(rig.phase * 0.7);
    setX(rig, "leg_l", 0.04);
    setX(rig, "leg_r", -0.06);
    setX(rig, "shin_l", 0.08);
    setX(rig, "shin_r", 0.12);
    setX(rig, "arm_l", -0.25);
    setX(rig, "arm_r", -0.7 + beat * 0.28);
    setX(rig, "fore_l", -0.35);
    setX(rig, "fore_r", -0.55);
    const armL = node(rig, "arm_l");
    const armR = node(rig, "arm_r");
    if (armL) armL.rotation.z = 0.2;
    if (armR) armR.rotation.z = -0.65;
    const hips = node(rig, "hips");
    if (hips) {
      hips.rotation.z = 0;
      hips.position.x = 0;
    }
  } else if (working) {
    setX(rig, "leg_l", 0.06);
    setX(rig, "leg_r", -0.04);
    setX(rig, "shin_l", 0.04);
    setX(rig, "shin_r", 0.04);
    setX(rig, "arm_l", -0.6);
    setX(rig, "arm_r", -0.95 + Math.sin(rig.phase * 1.5) * 0.12);
  } else if (speed < 0.35) {
    const sway = Math.sin(rig.phase * 0.55);
    setX(rig, "leg_l", 0.02);
    setX(rig, "leg_r", -0.05);
    setX(rig, "shin_l", 0.04);
    setX(rig, "shin_r", 0.1);
    setX(rig, "arm_l", 0.02);
    setX(rig, "arm_r", 0.02);
    setX(rig, "fore_l", -0.1);
    setX(rig, "fore_r", -0.1);
    const armL = node(rig, "arm_l");
    const armR = node(rig, "arm_r");
    if (armL) armL.rotation.z = 0.02;
    if (armR) armR.rotation.z = -0.02;
    const hips = node(rig, "hips");
    if (hips) {
      hips.rotation.z = 0.04;
      hips.position.x = 0.01;
    }
    const torso = node(rig, "torso");
    if (torso) {
      torso.rotation.z = -0.03 + sway * 0.01;
      torso.rotation.x = 0.06;
      torso.position.y = 0.06;
    }
  } else {
    setX(rig, "leg_l", -swing);
    setX(rig, "leg_r", swing);
    setX(rig, "shin_l", Math.max(0, -swing) * 0.8);
    setX(rig, "shin_r", Math.max(0, swing) * 0.8);
    setX(rig, "arm_l", swing * 0.7);
    setX(rig, "arm_r", -swing * 0.7);
    const armL = node(rig, "arm_l");
    const armR = node(rig, "arm_r");
    if (armL) armL.rotation.z = 0;
    if (armR) armR.rotation.z = 0;
    setX(rig, "fore_l", -0.25);
    setX(rig, "fore_r", -0.25);
    const hips = node(rig, "hips");
    if (hips) {
      hips.rotation.z = 0;
      hips.position.x = 0;
    }
    const torso = node(rig, "torso");
    if (torso) {
      torso.rotation.z = 0;
      torso.rotation.x = 0;
      torso.position.y = 0.06 + Math.abs(Math.sin(rig.phase * 2)) * 0.02;
    }
  }
  const head = node(rig, "head");
  if (head) {
    head.rotation.y = talking ? Math.sin(rig.phase * 0.45) * 0.2 : Math.sin(rig.phase * 0.4) * 0.1;
    head.rotation.z = speed < 0.35 && !sleeping && !sitting ? -0.12 : 0;
  }
  const gem = node(rig, "plumbob");
  if (gem && gem.visible) gem.rotation.y += dt * 0.9;
  const eyeScale = agent.appearance.eyes === "wide" ? 1.18 : agent.appearance.eyes === "narrow" ? 0.82 : 1;
  for (const side of ["l", "r"]) {
    const pivot = node(rig, `eye_${side}`);
    if (pivot) pivot.scale.set(eyeScale, eye * eyeScale, eyeScale);
  }
}
