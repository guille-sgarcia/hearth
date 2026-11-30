import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import { BONE, type BodyPlan } from "./body";
import { buildField, dropCrumbs, mapField, meshField, occlusion, sample, type Field, type Surface } from "./field";
import { clothMaterial, hairMaterial, metalMaterial, pearlMaterial, skinMaterial, skinTone, type ClothDetail, type Scalp, type Sway, type Weave } from "./materials";
import { Swing, makeChain } from "./swing";
import { faceUv, paintFace, paintIris, paintLashes } from "./facepaint";
import { buildFoot } from "./foot";
import { HAIR_CELL, combDepth, hairline, planHair, strandRidge } from "./hair";
import { meshLocks, planLocks, stampMantle, type Obstacle } from "./locks";
import { buildOutfit, shoeLift, type Weigh } from "./outfit";
import { HUMAN_MOVES, humanBones, humanGeometry, jointOf, moveDeltas, type HumanMove } from "./human";
import { bodyField, shapePerson, skinWeigher, smoothField, type Person } from "./person";
import { fitHeadSpace, headField, planHeadFor, type HeadPlan, type HeadSpace } from "./headplan";

/** The face's moves, in the order `express` takes them. */
export const FACE_MOVES = ["jaw", "smile", "frown", "browUp", "browDown", "pucker"] as const;
export type FaceMove = (typeof FACE_MOVES)[number];

export type Figure = {
  group: THREE.Group;
  bones: THREE.Bone[];
  plan: BodyPlan;
  /** Close the eyes: 0 open, 1 shut. */
  blink: (amount: number) => void;
  /** Turn the eyes: `across` to the person's left, `up` toward the brow, in radians. */
  gaze: (across: number, up: number) => void;
  /** Set how far the face has moved into an expression. 0 is at rest; 1 is the full move. Jaw below 0 is held shut. */
  express: (move: FaceMove, amount: number) => void;
  /** Call after the pendulums move, to pass their positions to the surfaces. */
  settle: () => void;
  /** Pendulums for the hair and for a skirt's hem, or null where there is nothing to swing. */
  swing: { hair: Swing | null; cloth: Swing | null; headScale: number };
  dispose: () => void;
};

const BODY_CELL = 0.008;
/** Hearth's resting jaw is a little shut (-0.1); the mesh's rest mouth is already closed, so the jaw opens only past it. */
const JAW_REST = -0.1;

const WEAVES: Record<string, Weave> = {
  sweater: "knit", croptop: "knit", cardigan: "knit", hoodie: "knit",
  tee: "fine", tank: "fine", under: "fine", shirt: "fine", dress: "fine", mini: "fine", skirt: "fine", trousers: "fine", leggings: "plain",
  jeans: "denim", shorts: "denim",
};

/** What a crease does to colour: skin warms and darkens, cloth and hair just darken. */
type Shade = { fields: Field[]; reach: number; into: THREE.Color; depth: number };

export function toGeometry(
  surface: Surface,
  color: (x: number, y: number, z: number, out: THREE.Color) => void,
  weigh?: Weigh,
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
  if (weigh) {
    const index = new Uint16Array(count * 4);
    const weight = new Float32Array(count * 4);
    const bones = [0, 0, 0, 0];
    const weights = [0, 0, 0, 0];
    for (let i = 0; i < count; i++) {
      weigh(surface.positions[i * 3], surface.positions[i * 3 + 1], surface.positions[i * 3 + 2], bones, weights);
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

type Disposable = { dispose: () => void };

/**
 * One eye, riding the head bone: the white, the iris set a little into it, a
 * clear cornea over the iris, a soft shade under the upper lid, and a catch-light.
 * The ball turns to look about; the lids are the skin's own (they close by the blink morph).
 */
function buildEye(look: Appearance, r: number, feminine: boolean, owned: Disposable[]): { eye: THREE.Group; ball: THREE.Group; glint: THREE.Mesh } {
  const eye = new THREE.Group();
  const ball = new THREE.Group();
  eye.add(ball);
  // A large iris, in the house style: it fills most of the opening's height.
  const reach = feminine ? 0.5 : 0.47;
  const whiteGeometry = new THREE.SphereGeometry(r, 40, 24, 0, Math.PI * 2, reach - 0.01, Math.PI - reach + 0.01);
  whiteGeometry.rotateX(Math.PI / 2);
  const at = whiteGeometry.getAttribute("position");
  const tones = new Float32Array(at.count * 3);
  const clear = new THREE.Color("#f1ece6"), corner = new THREE.Color("#dcb3ac"), rim = new THREE.Color("#b9aeb0"), tone = new THREE.Color();
  for (let i = 0; i < at.count; i++) {
    const out = Math.abs(at.getX(i)) / r, front = at.getZ(i) / r;
    tone.copy(clear).lerp(corner, Math.max(0, out - 0.5) * 1.1).lerp(rim, Math.max(0, 0.75 - front) * 0.5);
    tones.set([tone.r, tone.g, tone.b], i * 3);
  }
  whiteGeometry.setAttribute("color", new THREE.BufferAttribute(tones, 3));
  const white = new THREE.Mesh(whiteGeometry, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.3, emissive: "#efe8e2", emissiveIntensity: 0.06 }));
  ball.add(white);

  const irisGeometry = new THREE.SphereGeometry(r, 48, 12, 0, Math.PI * 2, 0, reach);
  irisGeometry.rotateX(Math.PI / 2);
  {
    const iris = irisGeometry.getAttribute("position");
    const rimZ = r * Math.cos(reach);
    for (let i = 0; i < iris.count; i++) iris.setZ(i, rimZ + (iris.getZ(i) - rimZ) * 0.4 - r * 0.004);
  }
  const drawn = paintIris(look.eye);
  let irisMaterial: THREE.MeshStandardMaterial;
  if (drawn) {
    const map = new THREE.CanvasTexture(drawn);
    map.colorSpace = THREE.SRGBColorSpace;
    map.wrapS = THREE.RepeatWrapping;
    owned.push(map);
    irisMaterial = new THREE.MeshStandardMaterial({ map, roughness: 0.25 });
  } else irisMaterial = new THREE.MeshStandardMaterial({ color: look.eye, roughness: 0.25 });
  const iris = new THREE.Mesh(irisGeometry, irisMaterial);
  ball.add(iris);

  const corneaGeometry = new THREE.SphereGeometry(r * 1.035, 32, 12, 0, Math.PI * 2, 0, reach + 0.14);
  corneaGeometry.rotateX(Math.PI / 2);
  const cornea = new THREE.Mesh(
    corneaGeometry,
    new THREE.MeshPhysicalMaterial({ color: "#ffffff", transparent: true, opacity: 0.08, roughness: 0.03, metalness: 0, clearcoat: 1, clearcoatRoughness: 0.03, depthWrite: false }),
  );
  ball.add(cornea);

  // The upper lid's shadow across the top of the ball and the iris, and the corners in shade.
  const shadowGeometry = new THREE.SphereGeometry(r * 1.03, 40, 20, 0, Math.PI * 2, 0, Math.PI * 0.62);
  shadowGeometry.rotateX(Math.PI / 2);
  {
    const shadeAt = shadowGeometry.getAttribute("position");
    const shades = new Float32Array(shadeAt.count * 4);
    for (let i = 0; i < shadeAt.count; i++) {
      const up = shadeAt.getY(i) / r, out = Math.abs(shadeAt.getX(i)) / r;
      const fromLid = Math.min(1, Math.max(0, (up + 0.05) / 0.45));
      const alpha = Math.min(0.8, fromLid * fromLid * 0.6 + Math.max(0, out - 0.6) * 0.5);
      shades.set([0.16, 0.1, 0.09, alpha], i * 4);
    }
    shadowGeometry.setAttribute("color", new THREE.BufferAttribute(shades, 4));
  }
  const shadowMaterial = new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false });
  const shadow = new THREE.Mesh(shadowGeometry, shadowMaterial);
  shadow.renderOrder = 1;
  eye.add(shadow);

  const glintMaterial = new THREE.MeshBasicMaterial({ color: "#ffffff", transparent: true, opacity: 0.8 });
  const glint = new THREE.Mesh(new THREE.SphereGeometry(r * (feminine ? 0.075 : 0.06), 10, 8), glintMaterial);
  glint.position.set(-r * 0.18, r * 0.12, r * 1.0);
  glint.scale.set(1.2, 0.95, 0.5);
  glint.renderOrder = 2;
  eye.add(glint);
  for (const mesh of [white, iris, cornea, shadow, glint]) owned.push(mesh.geometry);
  owned.push(white.material as THREE.Material, irisMaterial, cornea.material as THREE.Material, shadowMaterial, glintMaterial);
  return { eye, ball, glint };
}

/**
 * The upper lashes: a thin strip standing out from the upper lid's margin, in the
 * head bone's space, carried down with the lid by its own copy of the blink.
 */
function buildLashes(look: Appearance, person: Person, side: 1 | -1, headAt: readonly number[], blinkDelta: Float32Array, owned: Disposable[]): THREE.Mesh | null {
  const fem = look.frame === "feminine";
  const drawn = paintLashes(side === 1 ? 17 : 29, fem ? 1.3 : 0.35, !fem);
  if (!drawn) return null;
  const { human } = person;
  const P = human.positions, N = human.normals;
  const loop = Array.from(human.asset.landmarks[side === 1 ? "eyeLidL" : "eyeLidR"]);
  const centre = person.eyes.centre[side === 1 ? 0 : 1];
  // The upper half of the margin, from the inner corner out.
  let inner = loop[0], outer = loop[0];
  for (const v of loop) {
    if (side * P[v * 3] < side * P[inner * 3]) inner = v;
    if (side * P[v * 3] > side * P[outer * 3]) outer = v;
  }
  const ax = P[inner * 3], ay = P[inner * 3 + 1], bx = P[outer * 3], by = P[outer * 3 + 1];
  const lineY = (x: number) => ay + ((x - ax) / (bx - ax)) * (by - ay);
  const upper = loop.filter((v) => P[v * 3 + 1] >= lineY(P[v * 3]) - 1e-5).sort((a, b) => side * (P[a * 3] - P[b * 3]));
  if (upper.length < 3) return null;
  const length = fem ? 0.0035 + 0.0009 * look.liner : 0.0007;
  const rows = 4;
  const positions: number[] = [];
  const deltas: number[] = [];
  const uvs: number[] = [];
  const root = new THREE.Vector3(), out = new THREE.Vector3(), c = new THREE.Vector3(centre[0], centre[1], centre[2]);
  const steps = upper.length - 1;
  upper.forEach((v, i) => {
    const u = i / steps;
    root.set(P[v * 3] + N[v * 3] * 0.0004, P[v * 3 + 1] + N[v * 3 + 1] * 0.0004, P[v * 3 + 2] + N[v * 3 + 2] * 0.0004);
    const line = root.clone().add(new THREE.Vector3(0, fem ? -0.0012 : -0.0004, -0.0006));
    out.copy(root).sub(c).normalize().multiplyScalar(0.7);
    out.z += 0.55;
    out.y += 0.45;
    out.x += side * ((u - 0.45) * 0.05 + (fem ? 0.15 * Math.max(0, u - 0.6) ** 2 : 0));
    out.normalize();
    const end = Math.min(1, Math.max(0, (u - 0.82) / 0.18));
    const grow = (0.3 + 0.7 * Math.sin(Math.min(1, u * 1.05) * Math.PI * 0.62)) * length * (1 - (fem ? 0.25 : 0.45) * end * end);
    const pts = [line, root.clone(), root.clone().addScaledVector(out, grow * 0.45), root.clone().addScaledVector(out, grow)];
    pts[2].y += grow * 0.08;
    pts[3].y += grow * (0.4 + (fem ? 0.35 * end : 0));
    pts[3].z -= grow * 0.05;
    const vs = [0, 0.2, 0.55, 1];
    for (let k = 0; k < rows; k++) {
      positions.push(pts[k].x - headAt[0], pts[k].y - headAt[1], pts[k].z - headAt[2]);
      deltas.push(blinkDelta[v * 3], blinkDelta[v * 3 + 1], blinkDelta[v * 3 + 2]);
      uvs.push(u, 1 - vs[k]);
    }
  });
  // (A margin too short or folded to grow along gives no strip, rather than a broken one.)
  if (!positions.every(Number.isFinite)) return null;
  const index: number[] = [];
  for (let i = 0; i < steps; i++)
    for (let k = 0; k < rows - 1; k++) {
      const a = i * rows + k, b = a + rows;
      index.push(a, b, a + 1, b, b + 1, a + 1);
    }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute("position", new THREE.Float32BufferAttribute(positions, 3));
  geometry.setAttribute("uv", new THREE.Float32BufferAttribute(uvs, 2));
  geometry.setIndex(index);
  geometry.computeVertexNormals();
  geometry.morphAttributes.position = [new THREE.Float32BufferAttribute(deltas, 3)];
  geometry.morphTargetsRelative = true;
  const map = new THREE.CanvasTexture(drawn);
  map.colorSpace = THREE.SRGBColorSpace;
  map.flipY = false;
  map.anisotropy = 4;
  const material = new THREE.MeshBasicMaterial({ map, transparent: true, alphaTest: 0.04, side: THREE.DoubleSide, depthWrite: false });
  owned.push(geometry, map, material);
  const lashes = new THREE.Mesh(geometry, material);
  lashes.renderOrder = 3;
  lashes.name = "lashes";
  lashes.updateMorphTargets();
  return lashes;
}

/** The hair, in head space: the layer over the scalp and the locks over it, and their pendulums. */
type HairBuild = { meshes: THREE.Mesh[]; field: Field | null; scalp?: Scalp; swing: Swing | null; bends: { bend: THREE.Vector3; mid: THREE.Vector3; tip: THREE.Vector3 }[] };

function buildHair(look: Appearance, headPlan: HeadPlan, skin: THREE.Color, obstacle: Obstacle, skullDist: Obstacle, owned: Disposable[]): HairBuild {
  const dark = new THREE.Color(0, 0, 0);
  const hairPlan = planHair(look, headPlan);
  if (!hairPlan) return { meshes: [], field: null, swing: null, bends: [] };
  const meshes: THREE.Mesh[] = [];
  const field = buildField(hairPlan.min, hairPlan.max, HAIR_CELL, hairPlan.ops);
  if (hairPlan.strands > 0 || hairPlan.wave > 0) mapField(field, (d, x, y, z) => d - combDepth(hairPlan, x, y, z), 0.03);
  if (look.hair === "crop" || look.hair === "sidepart" || look.hair === "buzz") {
    // A short cut ends at a clean adult hairline: the temple and the cheek below it are bare skin.
    const masc = look.frame !== "feminine";
    const ease = (v: number): number => {
      const t = Math.min(1, Math.max(0, v));
      return t * t * (3 - 2 * t);
    };
    mapField(field, (d, x, y, z) => {
      const ax = Math.abs(x);
      const side = masc
        ? ease((ax - 0.02) / 0.02) * ease((z - (0.002 + (y - 0.1) * 1.1)) / 0.008)
        : ease((ax - 0.024) / 0.016) * ease((z - (0.006 + (y - 0.098) * 1.25)) / 0.007);
      return d + 0.01 * side;
    }, 0.03);
  }
  const tone = new THREE.Color(look.hairColor);
  {
    // Very dark hair is never quite black, so its form shades.
    const lum = tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11;
    if (lum < 0.012) tone.lerp(new THREE.Color(0.012, 0.0105, 0.0105), 1 - lum / 0.012);
  }
  const lum = tone.getHSL({ h: 0, s: 0, l: 0 }).l;
  const buzz = look.hair === "buzz";
  const shortCut = buzz || look.hair === "crop" || look.hair === "sidepart";
  const tied = look.hair === "pony" || look.hair === "tie";
  const root = tone.clone().multiplyScalar(shortCut ? (buzz ? 0.2 : 1.12) - (buzz ? 0 : 0.15) * Math.min(1, Math.max(0, (lum - 0.1) / 0.4)) : 2.1 - 1.5 * Math.min(1, Math.max(0, (lum - 0.04) / 0.4)));
  const scalp: Scalp = { color: root, cover: buzz ? 0.97 : 1, soft: buzz ? 0.016 : shortCut ? 0.0055 : tied ? 0.0055 : 0.008, reach: buzz ? 0.0065 : shortCut ? 0.0032 : tied ? 0.0026 : 0.0032, glow: shortCut && !buzz ? 2.2 : 1 };

  const lockSet = planLocks(look, headPlan, obstacle, skullDist);
  if (lockSet && (look.hair === "long" || look.hair === "waves" || look.hair === "bob")) {
    stampMantle(field, lockSet, (p) => p[2] < 0.012 || Math.abs(p[0]) > 0.085 || p[1] < -0.05);
  }
  const fair = Math.min(1, Math.max(0, (lum - 0.35) / 0.4));
  const hangs = look.hair === "long" || look.hair === "waves" || look.hair === "bob";
  const short = look.hair === "crop" || look.hair === "sidepart";
  const close = short || tied;
  const deep = tone.clone().multiplyScalar(lockSet ? (hangs ? 0.68 : short ? 1.3 : close ? 1.0 : 0.32) + 0.2 * fair : 0.5);
  const light = tone.clone().lerp(new THREE.Color("#fff4e0"), 0.3);
  const capColor = (x: number, y: number, z: number, out: THREE.Color): void => {
    if (lockSet && !buzz) {
      if (short) out.copy(tone).multiplyScalar(1.14 + 0.4 * fair + 0.5 * Math.min(1, Math.max(0, (lum - 0.08) / 0.15)));
      else out.copy(scalp.color);
      if (hangs && y > 0.12) out.copy(tone).multiplyScalar(0.62 - 0.22 * fair);
      else if (hangs && skullDist(x, y, z) > 0.006) out.copy(tone).multiplyScalar(0.7 - 0.12 * fair);
      if (look.hair === "sidepart" && y > 0.16 && z > -0.04) {
        const t = Math.max(0, 1 - Math.abs(x - hairPlan.part) / 0.0035);
        out.lerp(skin, 0.55 * t * t);
      }
      return;
    }
    if (buzz) {
      out.copy(scalp.color).lerp(skin, 1 - scalp.cover);
      return;
    }
    const ridge = strandRidge(hairPlan, x, y, z);
    out.copy(tone);
    if (ridge > 0) out.lerp(light, ridge * 0.45);
    else out.lerp(deep, -ridge * 0.7);
  };
  const hairGeometry = toGeometry(meshField(field), capColor, undefined, { fields: [field], reach: 0.03, into: dark, depth: lockSet ? 0.3 : 0.75 });
  let lockGeometry: THREE.BufferGeometry | null = null;
  let lowest = hairPlan.min[1];
  if (lockSet) {
    const mesh = meshLocks(lockSet);
    lockGeometry = new THREE.BufferGeometry();
    lockGeometry.setAttribute("position", new THREE.BufferAttribute(mesh.positions, 3));
    lockGeometry.setAttribute("normal", new THREE.BufferAttribute(mesh.normals, 3));
    const tangents = new Float32Array((mesh.tangents.length / 4) * 3);
    for (let i = 0; i < tangents.length / 3; i++) tangents.set(mesh.tangents.subarray(i * 4, i * 4 + 3), i * 3);
    lockGeometry.setAttribute("hairTangent", new THREE.BufferAttribute(tangents, 3));
    lockGeometry.setAttribute("hairStrand", new THREE.BufferAttribute(mesh.strand, 4));
    lockGeometry.setAttribute("hairLock", new THREE.BufferAttribute(mesh.lock, 4));
    const count = mesh.positions.length / 3;
    const colors = new Float32Array(count * 3);
    const tint = new THREE.Color();
    const warm = tone.clone().lerp(new THREE.Color("#ffe2b0"), 0.25);
    const under = fair > 0 ? tone.clone().multiply(new THREE.Color(0.8, 0.66, 0.56)).lerp(deep, 1 - fair) : deep;
    for (let i = 0; i < count; i++) {
      const seed = mesh.lock[i * 4], layer = mesh.lock[i * 4 + 1];
      const x = mesh.positions[i * 3], y = mesh.positions[i * 3 + 1], z = mesh.positions[i * 3 + 2];
      lowest = Math.min(lowest, y);
      tint.copy(tone).lerp(seed > 0.5 ? warm : under, Math.abs(seed - 0.5) * (0.06 + 0.3 * fair) * (short ? 0.4 : 1));
      const near = skullDist(x, y, z);
      const shut = (1 - Math.min(1, Math.max(0, near / 0.014))) * (hangs ? 0.35 : short ? 0.35 : 1);
      const along = mesh.strand[i * 4 + 1];
      if (!buzz) tint.lerp(under, fair * Math.min(1, 0.18 + 0.5 * Math.max(shut, 1 - layer) + 0.35 * Math.max(0, 1 - along / 0.25)));
      tint.multiplyScalar(buzz ? 0.95 + 0.15 * layer : (0.95 + 0.05 * layer) * (1 - (0.18 + 0.42 * fair) * shut) * (1 - 0.32 * fair));
      tint.multiplyScalar(1 - (hangs ? 0.2 : 0.42) * fair * (1 - layer));
      if (hangs) tint.multiplyScalar(0.92 + 0.08 * layer);
      colors.set([tint.r, tint.g, tint.b], i * 3);
    }
    lockGeometry.setAttribute("color", new THREE.BufferAttribute(colors, 3));
    lockGeometry.setIndex(new THREE.BufferAttribute(mesh.indices, 1));
    lockGeometry.computeBoundingSphere();
  }
  // Eight locks round the head, each a chain of two weights, no two quite alike.
  const from = 0.105;
  const length = Math.max(0.05, from - lowest - 0.012);
  const keepOut = (dx: number, dz: number) => (offset: THREE.Vector3) => {
    const into = -(offset.x * dx + offset.z * dz);
    if (into > 0.008) offset.addScaledVector(new THREE.Vector3(dx, 0, dz), into - 0.008);
    offset.y = Math.max(-0.004, Math.min(length * 0.5, offset.y));
  };
  const around: [number, number][] = Array.from({ length: 8 }, (_, i) => [Math.sin((i * Math.PI) / 4), Math.cos((i * Math.PI) / 4)]);
  const chains = around.map(([dx, dz], i) =>
    makeChain(
      new THREE.Vector3(dx * 0.07, from, dz * 0.08 - 0.01),
      [new THREE.Vector3(dx * 0.08, from - length * 0.5, dz * 0.09 - 0.01), new THREE.Vector3(dx * 0.08, from - length, dz * 0.09 - 0.01)],
      keepOut(dx, dz),
      0.78 + 0.5 * Math.abs(Math.sin(i * 2.4 + 0.7)),
    ),
  );
  const swing = new Swing(chains);
  const bends = chains.map(() => new THREE.Vector3());
  const offsets = chains.flatMap((chain, i) => [bends[i], chain.offsets[1]]);
  const sway: Sway = { kind: "hair", offsets, from, length };
  const hair = new THREE.Mesh(hairGeometry, hairMaterial(sway));
  if (short && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.5);
  else if (hangs && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.12).add(tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25).multiplyScalar(0.05 * (1 - fair)));
  owned.push(hairGeometry, hair.material as THREE.Material);
  hair.name = "hair";
  hair.castShadow = true;
  hair.receiveShadow = !short;
  meshes.push(hair);
  if (lockGeometry) {
    const strands = new THREE.Mesh(lockGeometry, hairMaterial(sway, true, false, hangs));
    owned.push(lockGeometry, strands.material as THREE.Material);
    strands.name = "hair-locks";
    strands.castShadow = !short;
    strands.receiveShadow = !short;
    const glow = tone.clone().multiplyScalar(short ? 0.38 : 0.14 * (1 - 0.7 * fair));
    const blackish = 1 - Math.min(1, Math.max(0, (tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11 - 0.012) / 0.05));
    if (hangs) glow.add(tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25).multiplyScalar((0.05 - 0.03 * blackish) * (1 - fair)));
    (strands.material as THREE.MeshPhysicalMaterial).emissive.copy(glow);
    const sheenTone = tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25);
    (strands.material as THREE.MeshPhysicalMaterial).sheenColor.copy(sheenTone);
    meshes.push(strands);
    const fringe = new THREE.Mesh(lockGeometry, hairMaterial(sway, true, true, hangs));
    owned.push(fringe.material as THREE.Material);
    fringe.name = "hair-fringe";
    fringe.receiveShadow = !short;
    (fringe.material as THREE.MeshPhysicalMaterial).sheenColor.copy(sheenTone);
    (fringe.material as THREE.MeshPhysicalMaterial).emissive.copy(glow);
    meshes.push(fringe);
  }
  return { meshes, field, scalp, swing, bends: chains.map((chain, i) => ({ bend: bends[i], mid: chain.offsets[0], tip: chain.offsets[1] })) };
}

/** The upper lid's margin as a curve in head space: its height at a point `lx` out from the opening's centre. */
function lidEdgeOf(person: Person, space: HeadSpace, plan: HeadPlan): (lx: number) => number {
  const P = person.human.positions;
  const pts = Array.from(person.human.asset.landmarks.eyeLidL, (v) => space.toHead(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]));
  const o = plan.opening, sn = Math.sin(plan.eye.tilt);
  const upper = pts.filter((p) => p[1] >= o.y + (p[0] - plan.eye.x) * sn).map((p) => [p[0] - plan.eye.x, p[1]] as [number, number]).sort((a, b) => a[0] - b[0]);
  return (lx) => {
    if (upper.length < 2) return o.y;
    if (lx <= upper[0][0]) return upper[0][1];
    for (let i = 1; i < upper.length; i++) {
      if (lx <= upper[i][0]) {
        const t = (lx - upper[i - 1][0]) / (upper[i][0] - upper[i - 1][0] || 1);
        return upper[i - 1][1] + (upper[i][1] - upper[i - 1][1]) * t;
      }
    }
    return upper[upper.length - 1][1];
  };
}

/** Milliseconds each stage of the last buildFigure took, and the total. */
export const lastBuild: Record<string, number> = {};

export function buildFigure(look: Appearance): Figure {
  const started = performance.now();
  let lap = started;
  for (const key of Object.keys(lastBuild)) delete lastBuild[key];
  const mark = (stage: string) => {
    const now = performance.now();
    lastBuild[stage] = Math.round(now - lap);
    lap = now;
  };
  const lift = shoeLift(look.shoeStyle);
  const person = shapePerson(look, lift);
  const { human } = person;
  const { asset } = human;
  const plan = person.plan;
  const group = new THREE.Group();
  group.scale.setScalar(plan.marks.scale);
  const bones = humanBones(human);
  group.add(bones[0]);
  group.updateMatrixWorld(true);
  const skeleton = new THREE.Skeleton(bones);
  // (Disposed with the rest: it owns the bone texture on the GPU.)
  const owned: Disposable[] = [skeleton];
  const skin = skinTone(look.skin);
  const skinDeep = skin.clone().multiply(new THREE.Color(0.5, 0.3, 0.27));
  const dark = new THREE.Color(0, 0, 0);
  const swing: Figure["swing"] = { hair: null, cloth: null, headScale: 1 };
  const hems: THREE.Vector3[] = [];

  // ------------------------------------------------------------- the body's field, and clothes cut from it
  mark("shape");
  const field = bodyField(person, BODY_CELL);
  const weigh = skinWeigher(person);
  // Cloth bridges the body's small forms, so it is cut from a softened copy of the body.
  mark("body field");
  const outfit = buildOutfit(look, plan, smoothField(field, 3), weigh);

  // ------------------------------------------------------------- head space: the hair and the face painting
  mark("outfit");
  const space = fitHeadSpace(person);
  const skull = headField(person, space);
  const headPlan = planHeadFor(look, person, space, skull);
  const hs = (space.scale[0] + space.scale[1] + space.scale[2]) / 3;
  const headAt = jointOf(human, "head");
  const solids = [field, ...outfit.garments.filter((garment) => garment.name !== "shaft").map((garment) => garment.field)];
  const obstacle: Obstacle = (x, y, z) => {
    const [bx, by, bz] = space.toBody(x, y, z);
    let d = 1;
    for (const solid of solids) {
      const inside = bx > solid.ox && by > solid.oy && bz > solid.oz && bx < solid.ox + (solid.nx - 1) * solid.cell && by < solid.oy + (solid.ny - 1) * solid.cell && bz < solid.oz + (solid.nz - 1) * solid.cell;
      if (inside) d = Math.min(d, sample(solid, bx, by, bz));
    }
    return d / hs;
  };
  const skullDist: Obstacle = (x, y, z) => {
    const inside = x > skull.ox && y > skull.oy && z > skull.oz && x < skull.ox + (skull.nx - 1) * skull.cell && y < skull.oy + (skull.ny - 1) * skull.cell && z < skull.oz + (skull.nz - 1) * skull.cell;
    if (inside) return sample(skull, x, y, z);
    const [bx, by, bz] = space.toBody(x, y, z);
    return sample(field, bx, by, bz) / hs;
  };
  mark("head space");
  const hair = buildHair(look, headPlan, skin, obstacle, skullDist, owned);
  const headSpaceGroup = new THREE.Group();
  headSpaceGroup.name = "head-shape";
  headSpaceGroup.position.set(space.origin[0] - headAt[0], space.origin[1] - headAt[1], space.origin[2] - headAt[2]);
  headSpaceGroup.scale.set(space.scale[0], space.scale[1], space.scale[2]);
  for (const mesh of hair.meshes) headSpaceGroup.add(mesh);
  bones[BONE.head].add(headSpaceGroup);
  if (hair.swing) {
    swing.hair = hair.swing;
    swing.headScale = hs;
  }

  // ------------------------------------------------------------- the skin
  mark("hair");
  const geometry = humanGeometry(human, person.gain);
  owned.push(geometry);
  const n = asset.remap.length;
  const P = human.positions, N = human.normals;
  const regions = asset.header.regions;
  const regionOf = (r: number) => regions[asset.region[r]];
  // Skin well under cloth, and feet in shoes, are not drawn.
  const covered = new Uint8Array(asset.header.welded);
  const shod = look.shoeStyle !== "barefoot";
  const ankleTop = plan.marks.ankle[1] + 0.03;
  for (let v = 0; v < covered.length; v++) {
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    covered[v] = outfit.covered(x, y, z) || (shod && y < ankleTop) ? 1 : 0;
  }
  {
    const kept: number[] = [];
    const idx = asset.index;
    for (let t = 0; t < idx.length; t += 3) {
      const a = asset.remap[idx[t]], b = asset.remap[idx[t + 1]], c = asset.remap[idx[t + 2]];
      if (covered[a] && covered[b] && covered[c]) continue;
      if (shod && (regionOf(idx[t]) === "footL" || regionOf(idx[t]) === "footR")) continue;
      kept.push(idx[t], idx[t + 1], idx[t + 2]);
    }
    geometry.setIndex(kept);
  }
  // Per render vertex: colour (with the shade of creases), head-space rest position, and the face painting's place and strength.
  const colors = new Float32Array(n * 3);
  const headRest = new Float32Array(n * 3);
  const paintUv = new Float32Array(n * 2);
  const paintMask = new Float32Array(n);
  const mouthShut = new Float32Array(n);
  // How far a blink moves each welded vertex (the lid), for the face painting.
  const lidMove = moveDeltas("blink", asset);
  const scalpLine = new Float32Array(n).fill(-0.03);
  const line = hair.scalp ? hairline(look.hair, headPlan.feminine) : null;
  const tint = new THREE.Color();
  const lipInside = new THREE.Color(look.lipColor).lerp(skin, 0.5).multiplyScalar(0.8);
  const o = headPlan.opening, e = headPlan.eye;
  const sn = Math.sin(e.tilt);
  const s = space.scale;
  for (let r = 0; r < n; r++) {
    const v = asset.remap[r];
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    const [hx, hy, hz] = space.toHead(x, y, z);
    headRest.set([hx, hy, hz], r * 3);
    const region = regionOf(r);
    const onHead = person.major[v] === BONE.head || region === "head";
    // Normal in head space.
    let nx = N[v * 3] * s[0], ny = N[v * 3 + 1] * s[1], nz = N[v * 3 + 2] * s[2];
    const nl = Math.hypot(nx, ny, nz) || 1;
    nx /= nl;
    ny /= nl;
    nz /= nl;
    tint.copy(skin);
    let shut = 0;
    if (onHead) {
      shut = Math.max(occlusion(skull, hx, hy, hz, nx, ny, nz, 0.024), hair.field ? occlusion(hair.field, hx, hy, hz, nx, ny, nz, 0.024) : 0) * 0.65;
    } else shut = occlusion(field, x, y, z, N[v * 3], N[v * 3 + 1], N[v * 3 + 2], 0.05);
    tint.lerp(skinDeep, shut * 0.85);
    // The inner walls of the lids, behind the eyes, lie in shade.
    if (region === "socketL" || region === "socketR") tint.multiplyScalar(0.55);
    // The lips' own inner faces, tucked behind the line between them at rest, and the inside of
    // the mouth turn dark with depth, so an open mouth reads as a dark opening, not as skin.
    const innerLip = onHead && region === "head" && Math.abs(hx) < headPlan.mouth.half * 0.95 && Math.abs(hy - headPlan.mouth.y) < 0.006 && Math.abs(ny) > 0.4;
    const inside = region === "mouth" || innerLip ? Math.min(1, Math.max(0, (headPlan.mouth.z - hz - 0.003) / 0.005)) : 0;
    if (inside > 0) tint.lerp(lipInside, Math.min(1, inside * 2));
    mouthShut[r] = inside;
    colors.set([tint.r, tint.g, tint.b], r * 3);
    // The painted face: front-projected in head space, on skin that faces forward.
    const [u, w] = faceUv(hx, hy);
    paintUv[r * 2] = u;
    paintUv[r * 2 + 1] = w;
    if (onHead && inside < 0.5 && region !== "mouth" && region !== "socketL" && region !== "socketR") {
      let turned = Math.min(1, Math.max(0, (nz - 0.1) / 0.32));
      // The upper lid above its margin rolls up under the brow when open. Front-projected, that
      // hidden skin takes the paint of the fold, the socket and even the brow, and a blink unrolls
      // it as a dark band over the closed lid. So paint fades off skin a blink moves, above the margin.
      let lidFade = 0;
      const moves = Math.hypot(lidMove[v * 3], lidMove[v * 3 + 1], lidMove[v * 3 + 2]);
      if (moves > 0.0005) {
        const lx = Math.abs(hx) - e.x;
        const arc = Math.sqrt(Math.max(0, 1 - (lx / (o.a * 1.18)) ** 2));
        const over = hy - (o.y + lx * sn - o.upOff + o.upR * arc);
        lidFade = Math.min(1, (moves - 0.0005) / 0.001) * Math.min(1, Math.max(0, (over + 0.004) / 0.002));
      }
      const px = Math.abs(hx);
      // The nostrils face down but carry their paint from the front.
      if (px < 0.017 && hy > headPlan.nose.y - 0.006 && hy < headPlan.nose.y + 0.004 && hz > e.z + 0.02) turned = Math.max(turned, 0.9);
      // The roll of the upper lid up to the brow, and the ledge of the lower lid, carry the lash lines.
      const lx = px - e.x;
      if (Math.abs(lx) < o.a * 1.25 && hz > e.z) {
        const reachA = o.a * 1.18;
        const arc = Math.sqrt(Math.max(0, 1 - (lx / reachA) ** 2));
        const lidTop = o.y + lx * sn - o.upOff + o.upR * arc;
        const over = hy - lidTop;
        if (over > -0.0015 && over < 0.017) turned = Math.max(turned, 0.95 * Math.min(1, (0.017 - over) / 0.004));
        const lowTop = o.y + lx * sn + o.lowOff - o.lowR * arc;
        const under = lowTop - hy;
        if (under > -0.0004 && under < 0.003) turned = Math.max(turned, 0.9 * Math.min(1, (0.003 - under) / 0.001));
      }
      // The lips' line carries the paint of the mouth, but not the lips' inner faces behind it.
      if (px < headPlan.mouth.half * 1.1 && Math.abs(hy - headPlan.mouth.y) < 0.004 && hz > headPlan.mouth.z - 0.004) turned = Math.max(turned, 0.6);
      let mask = Math.min(1, Math.max(0, (hz - 0.014) / 0.02)) * turned * turned * (3 - 2 * turned) * (1 - lidFade);
      mask *= Math.min(1, Math.max(0, (hy - headPlan.chinY + 0.004) / 0.01));
      paintMask[r] = mask;
    }
    // Hair painted on the scalp, never on the ears.
    if (line && (onHead || person.major[v] === BONE.neck) && hy > -0.06) {
      const d = Math.max(-0.03, Math.min(0.03, line(hx, hy, hz)));
      scalpLine[r] = d + (-0.03 - d) * person.ear[v];
    }
  }
  geometry.setAttribute("color", new THREE.BufferAttribute(colors, 3));
  geometry.setAttribute("headRest", new THREE.BufferAttribute(headRest, 3));
  geometry.setAttribute("faceUv", new THREE.BufferAttribute(paintUv, 2));
  geometry.setAttribute("faceMask", new THREE.BufferAttribute(paintMask, 1));
  geometry.setAttribute("mouthShut", new THREE.BufferAttribute(mouthShut, 1));
  if (hair.scalp) geometry.setAttribute("scalpLine", new THREE.BufferAttribute(scalpLine, 1));
  const painted = paintFace(look, headPlan, lidEdgeOf(person, space, headPlan));
  let faceMap: THREE.CanvasTexture | null = null;
  if (painted) {
    faceMap = new THREE.CanvasTexture(painted);
    faceMap.colorSpace = THREE.NoColorSpace;
    faceMap.anisotropy = 8;
    owned.push(faceMap);
  }
  const material = skinMaterial(look.freckles, faceMap, hair.scalp, true);
  owned.push(material);
  const body = new THREE.SkinnedMesh(geometry, material);
  body.name = "body";
  body.castShadow = true;
  body.receiveShadow = true;
  body.frustumCulled = false;
  group.add(body);
  // Bound at the mesh's world matrix (the group's height scale), so the skin keeps that scale.
  body.bind(skeleton);
  const influences = body.morphTargetInfluences!;
  const moveAt = (move: HumanMove) => HUMAN_MOVES.indexOf(move);

  mark("skin");
  // ------------------------------------------------------------- clothes
  for (const garment of outfit.garments) {
    const clothGeometry = toGeometry(dropCrumbs(garment.surface), (x, y, z, out) => garment.color(x, y, z, out), garment.weights ?? weigh, { fields: [garment.field], reach: 0.05, into: dark, depth: 0.6 });
    const spec = garment.detail;
    const detail: ClothDetail | undefined = spec && {
      rows: spec.rows,
      seam: spec.seam,
      thread: spec.goldThread ? new THREE.Color("#c99a3a") : undefined,
      print: spec.print && look.print !== "none" ? { kind: look.print, color: new THREE.Color(look.topAccent), ...spec.print } : undefined,
    };
    let hemSway: Sway | undefined;
    if (garment.sway) {
      const hips = plan.joints[BONE.hips];
      const { from, length } = garment.sway;
      const top = from - hips[1], drop = top - length;
      const reach = plan.marks.seatHalf;
      const inward = (dx: number, dz: number) => (offset: THREE.Vector3) => {
        const into = -(offset.x * dx + offset.z * dz);
        if (into > 0.012) offset.addScaledVector(new THREE.Vector3(dx, 0, dz), into - 0.012);
        offset.y = Math.max(-0.01, Math.min(0.05, offset.y));
      };
      const sides: [number, number][] = [[0, 1], [0, -1], [1, 0], [-1, 0]];
      const chains = sides.map(([dx, dz]) => makeChain(new THREE.Vector3(dx * reach * 0.8, top, dz * reach * 0.7), [new THREE.Vector3(dx * reach, drop, dz * reach * 0.8)], inward(dx, dz)));
      swing.cloth = new Swing(chains);
      const legs = new THREE.Vector3(0, 0, plan.joints[BONE.legL][1]);
      hems.push(legs);
      const hip = plan.joints[BONE.legL], knee = plan.joints[BONE.shinL];
      const thigh = new THREE.Vector3(hip[2], Math.hypot(knee[1] - hip[1], knee[2] - hip[2]), plan.marks.sitHeight - (hips[1] - hip[1]) - 0.01);
      const seat = new THREE.Vector3(plan.marks.seatHalf + 0.025, 0, 0);
      hemSway = { kind: "cloth", offsets: [...chains.map((chain) => chain.offsets[0]), legs, thigh, seat], from, length };
    }
    const cloth = new THREE.SkinnedMesh(clothGeometry, clothMaterial(WEAVES[garment.name] ?? "plain", garment.roughness, detail, hemSway));
    owned.push(clothGeometry, cloth.material as THREE.Material);
    cloth.name = garment.name;
    cloth.castShadow = true;
    cloth.receiveShadow = true;
    cloth.frustumCulled = false;
    group.add(cloth);
    cloth.bind(skeleton);
  }

  mark("clothes");
  // ------------------------------------------------------------- feet in shoes
  if (shod) {
    const footSkin = skinMaterial();
    owned.push(footSkin);
    for (const side of [1, -1] as const) {
      const bone = side === 1 ? BONE.footL : BONE.footR;
      const joint = plan.joints[bone];
      for (const piece of buildFoot(look, plan, side)) {
        const isSkin = piece.kind === "skin";
        const footGeometry = toGeometry(
          piece.surface,
          (x, y, z, out) => piece.color(x, y, z, out),
          undefined,
          isSkin ? { fields: [piece.field], reach: 0.014, into: skinDeep, depth: 0.85 } : { fields: [piece.field], reach: 0.014, into: dark, depth: 0.6 },
        );
        const footMaterial = isSkin ? footSkin : clothMaterial("plain", piece.roughness);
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
  }

  // ------------------------------------------------------------- jewellery
  if (look.necklace !== "none") {
    const chest = plan.joints[BONE.chest];
    const layers = solids;
    const front = (x: number, y: number): number => {
      let z = 0.3;
      const inside = (): boolean => layers.some((layer) => y > layer.oy + layer.cell && y < layer.oy + (layer.ny - 2) * layer.cell && sample(layer, x, y, z) < 0);
      while (z > -0.05 && !inside()) z -= 0.002;
      return z;
    };
    const drop = look.necklace === "pendant" ? 0.085 : look.necklace === "chain" ? 0.06 : 0.05;
    const r = plan.marks.neckRadius;
    const base = plan.marks.neckBase;
    const top = base[1] + 0.012;
    const points: THREE.Vector3[] = [];
    const count = 44;
    for (let i = 0; i < count; i++) {
      const turn = (i / count) * Math.PI * 2;
      const fall = (1 - Math.cos(turn)) / 2;
      const x = Math.sin(turn) * r * (1.25 + 0.5 * fall);
      const y = top - drop * fall ** 1.4;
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
      owned.push(strand);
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

  // ------------------------------------------------------------- eyes, lashes, teeth, earrings: rigid on the head bone
  const headBone = bones[BONE.head];
  const balls: THREE.Group[] = [];
  const glints: THREE.Mesh[] = [];
  const lashes: THREE.Mesh[] = [];
  const blinkDelta = moveDeltas("blink", asset);
  for (let v = 0; v < person.gain.length; v++) for (let a = 0; a < 3; a++) blinkDelta[v * 3 + a] *= person.gain[v];
  person.eyes.centre.forEach((c, i) => {
    const { eye, ball, glint } = buildEye(look, person.eyes.radius, plan.marks.feminine, owned);
    eye.position.set(c[0] - headAt[0], c[1] - headAt[1], c[2] - headAt[2]);
    eye.name = "eye";
    headBone.add(eye);
    balls.push(ball);
    glints.push(glint);
    const strip = buildLashes(look, person, i === 0 ? 1 : -1, headAt, blinkDelta, owned);
    if (strip) {
      headBone.add(strip);
      lashes.push(strip);
    }
  });
  // Upper teeth, seen when the jaw drops.
  const teethAt = jointOf(human, "teethUpper"), teethFront = jointOf(human, "teethUpperFront");
  const arch = Math.max(0.012, teethFront[2] - teethAt[2]) * 1.0;
  const teethGeometry = new THREE.CylinderGeometry(arch, arch, 0.0085, 24, 1, true, -0.95, 1.9);
  const teethMaterial = new THREE.MeshStandardMaterial({ color: "#f4efe6", roughness: 0.35, side: THREE.DoubleSide });
  owned.push(teethGeometry, teethMaterial);
  const teeth = new THREE.Mesh(teethGeometry, teethMaterial);
  teeth.name = "teeth";
  {
    // Just behind the lips, their edges a little below the line between them.
    const lips = asset.landmarks.lipLoop;
    let seam = 0, front = -Infinity;
    for (const v of lips) {
      seam += P[v * 3 + 1];
      front = Math.max(front, P[v * 3 + 2]);
    }
    seam /= lips.length;
    teeth.position.set(teethAt[0] - headAt[0], seam + 0.0008 - headAt[1], Math.min(teethFront[2] + 0.004, front - 0.0035) - arch - headAt[2]);
  }
  const jawAt = moveAt("jaw");
  Object.defineProperty(teeth, "visible", { get: () => (influences[jawAt] ?? 0) > 0.06, set: () => {} });
  headBone.add(teeth);
  if (look.earrings !== "none") {
    const gold = metalMaterial("#e2b64e");
    const hoop = look.earrings === "hoops";
    const earGeometry = hoop ? new THREE.TorusGeometry(0.0095, 0.0011, 8, 24) : new THREE.SphereGeometry(0.0034, 12, 8);
    owned.push(gold, earGeometry);
    for (const [side, name] of [[1, "earLobeL"], [-1, "earLobeR"]] as const) {
      const lobe = asset.landmarks[name];
      let x = 0, y = 0, z = 0;
      for (const v of lobe) {
        x += P[v * 3];
        y += P[v * 3 + 1];
        z += P[v * 3 + 2];
      }
      const k = 1 / lobe.length;
      const ring = new THREE.Mesh(earGeometry, gold);
      ring.position.set(x * k - headAt[0] + side * 0.001, y * k - headAt[1] - (hoop ? 0.009 : 0.001), z * k - headAt[2]);
      if (hoop) ring.rotation.y = Math.PI / 2 - side * 0.25;
      headBone.add(ring);
    }
  }

  const blinkAt = moveAt("blink");
  mark("feet, jewellery, eyes");
  lastBuild.total = Math.round(performance.now() - started);
  return {
    group,
    bones,
    plan,
    blink: (amount) => {
      const k = Math.min(1, Math.max(0, amount));
      influences[blinkAt] = k;
      for (const strip of lashes) strip.morphTargetInfluences![0] = k;
      // The catch-light is on the wet ball: a shut lid hides it.
      for (const glint of glints) glint.visible = k < 0.6;
    },
    gaze: (across, up) => {
      for (const ball of balls) ball.rotation.set(-up, across, 0);
    },
    swing,
    settle: () => {
      for (const { bend, mid, tip } of hair.bends) bend.copy(mid).multiplyScalar(2).addScaledVector(tip, -0.5);
      const left = bones[BONE.legL].rotation.x, right = bones[BONE.legR].rotation.x;
      for (const legs of hems) {
        // The front goes with the leg further forward, the back with the one further back.
        legs.x = Math.min(left, right, 0);
        legs.y = Math.max(left, right);
      }
    },
    express: (move, amount) => {
      influences[moveAt(move)] = move === "jaw" ? Math.max(0, amount - JAW_REST) : amount;
    },
    dispose: () => {
      for (const item of owned) item.dispose();
    },
  };
}
