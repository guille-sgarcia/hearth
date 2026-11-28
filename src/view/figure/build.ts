import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import { BONE, BONE_NAMES, BONE_PARENT, REST_ARM_ANGLE, planBody, skinWeights, type BodyPlan } from "./body";
import { buildField, mapField, meshField, occlusion, trimSurface, type Field, type Surface } from "./field";
import { clothMaterial, hairMaterial, skinMaterial, type Weave } from "./materials";
import { HAND_CELL, planHand } from "./hand";
import { HAIR_CELL, combDepth, planHair, strandRidge } from "./hair";
import { buildOutfit, shoeLift } from "./outfit";
import { paintHead, planHead, sculptHead, type HeadPlan } from "./head";

export type Figure = {
  group: THREE.Group;
  bones: THREE.Bone[];
  plan: BodyPlan;
  /** Upper lids, turned down to blink. */
  lids: THREE.Object3D[];
  dispose: () => void;
};

const BODY_CELL = 0.008;

const WEAVES: Record<string, Weave> = {
  sweater: "knit", croptop: "knit", cardigan: "knit", hoodie: "knit",
  tee: "fine", tank: "fine", under: "fine", shirt: "fine", dress: "fine", mini: "fine", skirt: "fine", trousers: "fine", leggings: "plain",
  jeans: "denim", shorts: "denim",
};

/** What a crease does to colour: skin warms and darkens, cloth and hair just darken. */
type Shade = { fields: Field[]; reach: number; into: THREE.Color; depth: number };

type WeightFn = (x: number, y: number, z: number, bones: number[], weights: number[]) => void;

export function toGeometry(
  surface: Surface,
  color: (x: number, y: number, z: number, out: THREE.Color) => void,
  plan?: BodyPlan,
  weigh?: WeightFn,
  shade?: Shade,
): THREE.BufferGeometry {
  const geometry = new THREE.BufferGeometry();
  const count = surface.positions.length / 3;
  geometry.setAttribute("position", new THREE.BufferAttribute(surface.positions, 3));
  geometry.setAttribute("normal", new THREE.BufferAttribute(surface.normals, 3));
  const colors = new Float32Array(count * 3);
  const tint = new THREE.Color();
  for (let i = 0; i < count; i++) {
    const x = surface.positions[i * 3], y = surface.positions[i * 3 + 1], z = surface.positions[i * 3 + 2];
    color(x, y, z, tint);
    if (shade) {
      const nx = surface.normals[i * 3], ny = surface.normals[i * 3 + 1], nz = surface.normals[i * 3 + 2];
      let shut = 0;
      for (const field of shade.fields) shut = Math.max(shut, occlusion(field, x, y, z, nx, ny, nz, shade.reach));
      tint.lerp(shade.into, shut * shade.depth);
    }
    colors[i * 3] = tint.r;
    colors[i * 3 + 1] = tint.g;
    colors[i * 3 + 2] = tint.b;
  }
  geometry.setAttribute("color", new THREE.BufferAttribute(colors, 3));
  if (plan) {
    const index = new Uint16Array(count * 4);
    const weight = new Float32Array(count * 4);
    const bones = [0, 0, 0, 0];
    const weights = [0, 0, 0, 0];
    for (let i = 0; i < count; i++) {
      const x = surface.positions[i * 3], y = surface.positions[i * 3 + 1], z = surface.positions[i * 3 + 2];
      if (weigh) weigh(x, y, z, bones, weights);
      else skinWeights(plan, x, y, z, bones, weights);
      index.set(bones, i * 4);
      weight.set(weights, i * 4);
    }
    geometry.setAttribute("skinIndex", new THREE.BufferAttribute(index, 4));
    geometry.setAttribute("skinWeight", new THREE.BufferAttribute(weight, 4));
  }
  geometry.setIndex(new THREE.BufferAttribute(surface.indices, 1));
  geometry.computeBoundingSphere();
  return geometry;
}

function makeBones(plan: BodyPlan): THREE.Bone[] {
  const bones = BONE_NAMES.map((name) => {
    const bone = new THREE.Bone();
    bone.name = name;
    return bone;
  });
  bones.forEach((bone, i) => {
    const parent = BONE_PARENT[i];
    const at = plan.joints[i];
    if (parent < 0) bone.position.set(at[0], at[1], at[2]);
    else {
      const from = plan.joints[parent];
      bone.position.set(at[0] - from[0], at[1] - from[1], at[2] - from[2]);
      bones[parent].add(bone);
    }
  });
  return bones;
}

function buildEye(look: Appearance, head: HeadPlan, side: 1 | -1, skin: THREE.Color, owned: Disposable[]): { eye: THREE.Group; lid: THREE.Mesh } {
  const r = head.eye.radius;
  const eye = new THREE.Group();
  eye.position.set(side * head.eye.x, head.eye.y, head.eye.z);
  eye.rotation.y = side * 0.05;

  const white = new THREE.Mesh(new THREE.SphereGeometry(r, 28, 18), new THREE.MeshStandardMaterial({ color: "#f3efe9", roughness: 0.22, emissive: "#f3efe9", emissiveIntensity: 0.12 }));
  eye.add(white);

  const irisGeo = new THREE.SphereGeometry(r * 1.012, 32, 8, 0, Math.PI * 2, 0, 0.76);
  const tint = new THREE.Color(look.eye);
  const dark = tint.clone().multiplyScalar(0.28);
  const bright = tint.clone().lerp(new THREE.Color("#ffffff"), 0.22);
  const position = irisGeo.getAttribute("position");
  const colors = new Float32Array(position.count * 3);
  const c = new THREE.Color();
  for (let i = 0; i < position.count; i++) {
    const t = Math.acos(Math.min(1, position.getY(i) / (r * 1.012))) / 0.76;
    c.copy(bright).lerp(tint, Math.min(1, t * 1.4));
    if (t > 0.78) c.lerp(dark, (t - 0.78) / 0.22);
    colors.set([c.r, c.g, c.b], i * 3);
  }
  irisGeo.setAttribute("color", new THREE.BufferAttribute(colors, 3));
  irisGeo.rotateX(Math.PI / 2);
  const iris = new THREE.Mesh(irisGeo, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.18 }));
  eye.add(iris);

  const pupilGeo = new THREE.SphereGeometry(r * 1.02, 20, 4, 0, Math.PI * 2, 0, 0.3);
  pupilGeo.rotateX(Math.PI / 2);
  const pupil = new THREE.Mesh(pupilGeo, new THREE.MeshStandardMaterial({ color: "#0b0909", roughness: 0.15 }));
  eye.add(pupil);

  const glint = new THREE.Mesh(new THREE.SphereGeometry(r * 0.11, 10, 8), new THREE.MeshBasicMaterial({ color: "#ffffff" }));
  glint.position.set(-r * 0.3, r * 0.34, r * 0.92);
  eye.add(glint);
  const spark = new THREE.Mesh(new THREE.SphereGeometry(r * 0.055, 8, 6), glint.material);
  spark.position.set(r * 0.26, -r * 0.22, r * 0.97);
  eye.add(spark);

  // The upper lid is a dome over the ball. It rests tucked under the brow.
  const lidGeo = new THREE.SphereGeometry(r * 1.1, 20, 10, 0, Math.PI * 2, 0, Math.PI * 0.5);
  const lid = new THREE.Mesh(lidGeo, new THREE.MeshStandardMaterial({ color: skin, roughness: 0.58 }));
  lid.position.copy(eye.position);
  lid.rotation.x = -0.35;
  // Only shown mid-blink; open, the sculpted lid is all there is to see.
  lid.visible = false;

  for (const mesh of [white, iris, pupil, glint, lid]) owned.push(mesh.geometry, mesh.material as THREE.Material);
  return { eye, lid };
}

type Disposable = { dispose: () => void };

export function buildFigure(look: Appearance): Figure {
  const plan = planBody(look, shoeLift(look.shoeStyle));
  const group = new THREE.Group();
  group.scale.setScalar(plan.marks.scale);
  const bones = makeBones(plan);
  group.add(bones[0]);
  group.updateMatrixWorld(true);
  const skeleton = new THREE.Skeleton(bones);

  const owned: Disposable[] = [];
  const skin = new THREE.Color(look.skin);
  const material = skinMaterial();
  owned.push(material);

  const skinDeep = skin.clone().multiply(new THREE.Color(0.5, 0.3, 0.27));
  const skinShade = (fields: Field[], reach: number): Shade => ({ fields, reach, into: skinDeep, depth: 0.85 });
  const dark = new THREE.Color(0, 0, 0);

  const field = buildField(plan.min, plan.max, BODY_CELL, plan.ops);
  const outfit = buildOutfit(look, plan, field);
  const surface = trimSurface(meshField(field), (x, y, z) => !outfit.covered(x, y, z));
  const geometry = toGeometry(surface, (_x, _y, _z, out) => out.copy(skin), plan, undefined, skinShade([field], 0.05));
  owned.push(geometry);
  const body = new THREE.SkinnedMesh(geometry, material);
  body.name = "body";
  body.castShadow = true;
  body.receiveShadow = true;
  body.frustumCulled = false;
  group.add(body);
  body.bind(skeleton, new THREE.Matrix4());

  for (const garment of outfit.garments) {
    const clothGeometry = toGeometry(garment.surface, (x, y, z, out) => garment.color(x, y, z, out), plan, garment.weights, { fields: [garment.field], reach: 0.05, into: dark, depth: 0.6 });
    const cloth = new THREE.SkinnedMesh(clothGeometry, clothMaterial(WEAVES[garment.name] ?? "plain", garment.roughness));
    owned.push(clothGeometry, cloth.material);
    cloth.name = garment.name;
    cloth.castShadow = true;
    cloth.receiveShadow = true;
    cloth.frustumCulled = false;
    group.add(cloth);
    cloth.bind(skeleton, new THREE.Matrix4());
  }

  // Hands hang from the wrists, turned to lie along the arm.
  for (const side of [1, -1] as const) {
    const handPlan = planHand(side, plan.marks.wristRadius * 1.02, plan.marks.feminine ? 0.86 : 1.0);
    const handField = buildField(handPlan.min, handPlan.max, HAND_CELL, handPlan.ops);
    const handGeometry = toGeometry(meshField(handField), (_x, _y, _z, out) => out.copy(skin), undefined, undefined, skinShade([handField], 0.012));
    owned.push(handGeometry);
    const hand = new THREE.Mesh(handGeometry, material);
    hand.name = side === 1 ? "hand-l" : "hand-r";
    hand.rotation.z = side * REST_ARM_ANGLE;
    hand.castShadow = true;
    hand.receiveShadow = true;
    bones[side === 1 ? BONE.handL : BONE.handR].add(hand);
  }

  // Head and hair share the head bone's space. Hair is sculpted first so it can shade the face.
  const pivot = plan.marks.headPivot;
  const base = plan.marks.neckBase;
  const headPlan = planHead(look, {
    from: [base[0] - pivot[0], base[1] - pivot[1], base[2] - pivot[2]],
    to: [0, 0.03, 0.002],
    r0: plan.marks.neckRadius * 1.08,
    r1: plan.marks.neckRadius,
  });
  const head = new THREE.Group();
  head.name = "head-shape";
  head.scale.setScalar(headPlan.scale);

  const hairPlan = planHair(look, headPlan);
  let hairField: Field | null = null;
  if (hairPlan) {
    hairField = buildField(hairPlan.min, hairPlan.max, HAIR_CELL, hairPlan.ops);
    const field = hairField;
    if (hairPlan.strands > 0 || hairPlan.wave > 0) {
      mapField(field, (d, x, y, z) => d - combDepth(hairPlan, x, y, z), 0.03);
    }
    const tone = new THREE.Color(look.hairColor);
    const deep = tone.clone().multiplyScalar(0.5);
    const light = tone.clone().lerp(new THREE.Color("#fff4e0"), 0.3);
    const hairGeometry = toGeometry(meshField(field), (x, y, z, out) => {
      const ridge = strandRidge(hairPlan, x, y, z);
      out.copy(tone);
      if (ridge > 0) out.lerp(light, ridge * 0.45);
      else out.lerp(deep, -ridge * 0.7);
      // A band of shine around the crown.
      const band = Math.exp(-((y - 0.178) ** 2) / (2 * 0.016 * 0.016));
      out.lerp(light, band * (0.35 + 0.3 * ridge));
    }, undefined, undefined, { fields: [field], reach: 0.03, into: dark, depth: 0.75 });
    const hair = new THREE.Mesh(hairGeometry, hairMaterial());
    owned.push(hairGeometry, hair.material);
    hair.name = "hair";
    hair.castShadow = true;
    hair.receiveShadow = true;
    head.add(hair);
  }

  const sculpt = sculptHead(headPlan);
  const headSurface = meshField(sculpt.field);
  const palette = {
    skin,
    lip: new THREE.Color(look.lipColor).lerp(skin, 0.12 * (1 - look.lipTint)),
    hair: new THREE.Color(look.hairColor).lerp(new THREE.Color("#2a1a12"), 0.45).multiplyScalar(0.75),
    blush: new THREE.Color("#e2606a").lerp(skin, 0.35),
    shade: skin.clone().multiplyScalar(0.36),
    lash: new THREE.Color("#1a100c"),
  };
  const headGeometry = toGeometry(
    headSurface,
    (x, y, z, out) => paintHead(headPlan, sculpt.brows, look, palette, x, y, z, out),
    undefined,
    undefined,
    skinShade(hairField ? [sculpt.field, hairField] : [sculpt.field], 0.022),
  );
  owned.push(headGeometry);
  const face = new THREE.Mesh(headGeometry, material);
  face.castShadow = true;
  face.receiveShadow = true;
  head.add(face);
  const lashMaterial = new THREE.MeshStandardMaterial({ color: "#140c0a", roughness: 0.6 });
  owned.push(lashMaterial);
  const lashWeight = 0.00055 + 0.0007 * look.liner + (plan.marks.feminine ? 0.00025 : 0);
  for (const line of sculpt.lashes) {
    const curve = new THREE.CatmullRomCurve3(line.map((p) => new THREE.Vector3(p[0], p[1], p[2])));
    const lashGeometry = new THREE.TubeGeometry(curve, 28, lashWeight, 5, false);
    owned.push(lashGeometry);
    head.add(new THREE.Mesh(lashGeometry, lashMaterial));
  }
  const lids: THREE.Object3D[] = [];
  for (const side of [1, -1] as const) {
    const { eye, lid } = buildEye(look, headPlan, side, skin, owned);
    head.add(eye, lid);
    lids.push(lid);
  }
  bones[4].add(head);

  return {
    group,
    bones,
    plan,
    lids,
    dispose: () => {
      for (const item of owned) item.dispose();
    },
  };
}
