import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import { BONE, BONE_NAMES, BONE_PARENT, REST_ARM_ANGLE, planBody, skinWeights, type BodyPlan } from "./body";
import { buildField, mapField, meshField, occlusion, sample, trimSurface, type Field, type Surface } from "./field";
import { clothMaterial, hairMaterial, metalMaterial, pearlMaterial, skinMaterial, type ClothDetail, type Weave } from "./materials";
import { buildFoot } from "./foot";
import { HAND_CELL, planHand } from "./hand";
import { HAIR_CELL, combDepth, planHair, strandRidge } from "./hair";
import { buildOutfit, shoeLift } from "./outfit";
import { FACE_MOVES, faceMoves, paintHead, planHead, sculptHead, type FaceMove, type HeadPlan } from "./head";

export type Figure = {
  group: THREE.Group;
  bones: THREE.Bone[];
  plan: BodyPlan;
  /** Upper lids, turned down to blink. */
  lids: THREE.Object3D[];
  /** Set how far the face has moved into an expression. 0 is the sculpt; 1 is the full move. */
  express: (move: FaceMove, amount: number) => void;
  /** Offsets of the free ends of hair and loose cloth, set by the animation. */
  sway: { hair: THREE.Vector3; cloth: THREE.Vector3 };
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

  const irisGeo = new THREE.SphereGeometry(r * 1.012, 32, 8, 0, Math.PI * 2, 0, 0.68);
  const tint = new THREE.Color(look.eye);
  const dark = tint.clone().multiplyScalar(0.28);
  const bright = tint.clone().lerp(new THREE.Color("#ffffff"), 0.22);
  const position = irisGeo.getAttribute("position");
  const colors = new Float32Array(position.count * 3);
  const c = new THREE.Color();
  for (let i = 0; i < position.count; i++) {
    const t = Math.acos(Math.min(1, position.getY(i) / (r * 1.012))) / 0.68;
    c.copy(bright).lerp(tint, Math.min(1, t * 1.4));
    if (t > 0.78) c.lerp(dark, (t - 0.78) / 0.22);
    colors.set([c.r, c.g, c.b], i * 3);
  }
  irisGeo.setAttribute("color", new THREE.BufferAttribute(colors, 3));
  irisGeo.rotateX(Math.PI / 2);
  const iris = new THREE.Mesh(irisGeo, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.18 }));
  eye.add(iris);

  const pupilGeo = new THREE.SphereGeometry(r * 1.02, 20, 4, 0, Math.PI * 2, 0, 0.26);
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
  const faceMaterial = skinMaterial(look.freckles);
  owned.push(material, faceMaterial);
  const sway = { hair: new THREE.Vector3(), cloth: new THREE.Vector3() };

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
    const spec = garment.detail;
    const detail: ClothDetail | undefined = spec && {
      rows: spec.rows,
      seam: spec.seam,
      thread: spec.goldThread ? new THREE.Color("#c99a3a") : undefined,
      print: spec.print && look.print !== "none" ? { kind: look.print, color: new THREE.Color(look.topAccent), ...spec.print } : undefined,
    };
    const swing = garment.sway && { offset: sway.cloth, from: garment.sway.from, length: garment.sway.length };
    const cloth = new THREE.SkinnedMesh(clothGeometry, clothMaterial(WEAVES[garment.name] ?? "plain", garment.roughness, detail, swing));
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

  // Feet and shoes ride the foot bones.
  for (const side of [1, -1] as const) {
    const bone = side === 1 ? BONE.footL : BONE.footR;
    const joint = plan.joints[bone];
    for (const piece of buildFoot(look, plan, side)) {
      const isSkin = piece.kind === "skin";
      const footGeometry = toGeometry(
        piece.surface,
        (x, y, z, out) => piece.color(x, y, z, out),
        undefined,
        undefined,
        isSkin ? skinShade([piece.field], 0.014) : { fields: [piece.field], reach: 0.014, into: dark, depth: 0.6 },
      );
      const footMaterial = isSkin ? material : clothMaterial("plain", piece.roughness);
      owned.push(footGeometry);
      if (!isSkin) owned.push(footMaterial);
      const foot = new THREE.Mesh(footGeometry, footMaterial);
      foot.name = piece.name;
      foot.position.set(-joint[0], -joint[1], -joint[2]);
      foot.castShadow = true;
      foot.receiveShadow = true;
      bones[bone].add(foot);
    }
  }

  // Jewellery.
  if (look.necklace !== "none") {
    const chest = plan.joints[BONE.chest];
    const layers = [field, ...outfit.garments.filter((garment) => garment.name !== "shaft").map((garment) => garment.field)];
    // The outermost surface in front of the chest, whatever is worn there.
    const front = (x: number, y: number): number => {
      let z = 0.26;
      const inside = (): boolean => layers.some((layer) => y > layer.oy + layer.cell && y < layer.oy + (layer.ny - 2) * layer.cell && sample(layer, x, y, z) < 0);
      while (z > 0 && !inside()) z -= 0.002;
      return z;
    };
    const drop = look.necklace === "pendant" ? 0.085 : look.necklace === "chain" ? 0.06 : 0.05;
    const r = plan.marks.neckRadius;
    const base = plan.marks.neckBase;
    const top = base[1] + 0.03;
    const points: THREE.Vector3[] = [];
    const count = 44;
    for (let i = 0; i < count; i++) {
      const turn = (i / count) * Math.PI * 2;
      const fall = (1 - Math.cos(turn)) / 2;
      const x = Math.sin(turn) * r * (1.25 + 0.5 * fall);
      const y = top - drop * fall ** 1.4;
      // Rest on the highest of the nearby cloth, so a fold or a neckline edge does not swallow it.
      const rest = Math.max(front(x, y), front(x, y - 0.01), front(x, y + 0.008), front(x + 0.008, y), front(x - 0.008, y));
      const z = Math.max(base[2] - Math.cos(turn) * r * 1.3, fall > 0.15 ? rest + 0.011 : -1);
      points.push(new THREE.Vector3(x - chest[0], y - chest[1], z - chest[2]));
    }
    const loop = new THREE.CatmullRomCurve3(points, true);
    const gold = metalMaterial("#e2b64e");
    owned.push(gold);
    const chestBone = bones[BONE.chest];
    if (look.necklace === "pearls") {
      const pearl = pearlMaterial();
      const bead = new THREE.SphereGeometry(0.0054, 12, 8);
      owned.push(pearl, bead);
      const strand = new THREE.InstancedMesh(bead, pearl, 46);
      const place = new THREE.Matrix4();
      for (let i = 0; i < 46; i++) {
        const at = loop.getPointAt(i / 46);
        strand.setMatrixAt(i, place.makeTranslation(at.x, at.y, at.z));
      }
      strand.castShadow = true;
      chestBone.add(strand);
    } else {
      const chainGeometry = new THREE.TubeGeometry(loop, 96, 0.0019, 6, true);
      owned.push(chainGeometry);
      chestBone.add(new THREE.Mesh(chainGeometry, gold));
      if (look.necklace === "pendant") {
        const low = points[count / 2];
        const charmGeometry = new THREE.OctahedronGeometry(0.0075);
        owned.push(charmGeometry);
        const charm = new THREE.Mesh(charmGeometry, gold);
        charm.position.set(low.x, low.y - 0.008, low.z + 0.003);
        charm.scale.set(0.8, 1.2, 0.5);
        chestBone.add(charm);
      }
    }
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
    const hair = new THREE.Mesh(hairGeometry, hairMaterial({ offset: sway.hair, from: 0.1, length: 0.28 }));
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
    lip: new THREE.Color(look.lipColor).multiplyScalar(0.82),
    hair: new THREE.Color(look.hairColor).lerp(new THREE.Color("#24160f"), 0.55).multiplyScalar(0.7),
    blush: new THREE.Color("#e2606a").lerp(skin, 0.35),
    shade: skin.clone().multiplyScalar(0.36),
    lash: new THREE.Color("#1a100c"),
  };
  const headGeometry = toGeometry(
    headSurface,
    (x, y, z, out) => paintHead(headPlan, sculpt.brows, look, palette, x, y, z, out),
    undefined,
    undefined,
    { ...skinShade(hairField ? [sculpt.field, hairField] : [sculpt.field], 0.016), depth: 0.55 },
  );
  owned.push(headGeometry);
  const moves = faceMoves(headPlan, headSurface.positions);
  headGeometry.morphAttributes.position = FACE_MOVES.map((name) => new THREE.BufferAttribute(moves[name], 3));
  headGeometry.morphTargetsRelative = true;
  const face = new THREE.Mesh(headGeometry, faceMaterial);
  face.updateMorphTargets();
  // Upper teeth, seen when the jaw drops.
  const { y: mouthY, z: lipZ, half: mouthHalf } = headPlan.mouth;
  const teethGeometry = new THREE.CylinderGeometry(mouthHalf * 0.86, mouthHalf * 0.86, 0.0075, 20, 1, true, -0.95, 1.9);
  const teethMaterial = new THREE.MeshStandardMaterial({ color: "#f4efe6", roughness: 0.35, side: THREE.DoubleSide });
  owned.push(teethGeometry, teethMaterial);
  const teeth = new THREE.Mesh(teethGeometry, teethMaterial);
  teeth.position.set(0, mouthY + 0.0022, lipZ - mouthHalf * 0.86 - 0.0004);
  head.add(teeth);
  face.castShadow = true;
  face.receiveShadow = true;
  head.add(face);
  const lashMaterial = new THREE.MeshStandardMaterial({ color: "#140c0a", roughness: 0.6 });
  owned.push(lashMaterial);
  const lashWeight = 0.0007 + 0.0008 * look.liner + (plan.marks.feminine ? 0.0004 : 0);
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
  if (look.earrings !== "none") {
    const gold = metalMaterial("#e2b64e");
    const hoop = look.earrings === "hoops";
    const earGeometry = hoop ? new THREE.TorusGeometry(0.0095, 0.0011, 8, 24) : new THREE.SphereGeometry(0.0034, 12, 8);
    owned.push(gold, earGeometry);
    for (const side of [1, -1] as const) {
      const ring = new THREE.Mesh(earGeometry, gold);
      ring.position.set(side * (plan.marks.feminine ? 0.0752 : 0.08), hoop ? 0.058 : 0.068, 0.001);
      if (hoop) ring.rotation.y = Math.PI / 2 - side * 0.25;
      head.add(ring);
    }
  }
  bones[4].add(head);

  return {
    group,
    bones,
    plan,
    lids,
    sway,
    express: (move, amount) => {
      face.morphTargetInfluences![FACE_MOVES.indexOf(move)] = amount;
    },
    dispose: () => {
      for (const item of owned) item.dispose();
    },
  };
}
