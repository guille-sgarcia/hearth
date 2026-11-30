import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import { BONE, BONE_NAMES, BONE_PARENT, REST_ARM_ANGLE, planBody, skinWeights, type BodyPlan } from "./body";
import { buildField, mapField, meshField, occlusion, sample, trimSurface, type Field, type Surface } from "./field";
import { clothMaterial, hairMaterial, metalMaterial, pearlMaterial, skinMaterial, type ClothDetail, type Scalp, type Sway, type Weave } from "./materials";
import { Swing, makeChain } from "./swing";
import { faceUv, paintFace, paintIris, paintLashes } from "./facepaint";
import { buildFoot } from "./foot";
import { HAND_CELL, planHand } from "./hand";
import { HAIR_CELL, combDepth, hairline, planHair, strandRidge } from "./hair";
import { meshLocks, planLocks, stampMantle, type Obstacle } from "./locks";
import { buildOutfit, shoeLift } from "./outfit";
import { FACE_MOVES, LID, faceMoves, paintHead, planHead, sculptHead, type FaceMove, type HeadPlan } from "./head";

export type Figure = {
  group: THREE.Group;
  bones: THREE.Bone[];
  plan: BodyPlan;
  /** Upper lids, turned down to blink. */
  lids: THREE.Object3D[];
  /** Turn the eyes: `across` to the person's left, `up` toward the brow, in radians. */
  gaze: (across: number, up: number) => void;
  /** Set how far the face has moved into an expression. 0 is the sculpt; 1 is the full move. */
  express: (move: FaceMove, amount: number) => void;
  /** Call after the pendulums move, to pass their positions to the surfaces. */
  settle: () => void;
  /** Pendulums for the hair and for a skirt's hem, or null where there is nothing to swing. */
  swing: { hair: Swing | null; cloth: Swing | null; headScale: number };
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

function buildEye(look: Appearance, head: HeadPlan, side: 1 | -1, skin: THREE.Color, owned: Disposable[], lidEdge?: (lx: number) => number, field?: Field): { eye: THREE.Group; ball: THREE.Group; lid: THREE.Mesh } {
  const r = head.eye.radius;
  const eye = new THREE.Group();
  eye.position.set(side * head.eye.x, head.eye.y, head.eye.z);

  // The ball turns to look around: the white, the iris set a little into it, and
  // the clear cornea bulging over the iris.
  const ball = new THREE.Group();
  eye.add(ball);
  // A large iris: it fills most of the opening's height, under the lid.
  const reach = head.feminine ? 0.39 : 0.365;
  // The white, open at the front where the iris sits; faintly pink and grey toward the corners.
  const whiteGeometry = new THREE.SphereGeometry(r, 40, 24, 0, Math.PI * 2, reach - 0.01, Math.PI - reach + 0.01);
  whiteGeometry.rotateX(Math.PI / 2);
  const at = whiteGeometry.getAttribute("position");
  const tones = new Float32Array(at.count * 3);
  const clear = new THREE.Color("#f1ece6");
  const corner = new THREE.Color("#dcb3ac");
  const rim = new THREE.Color("#b9aeb0");
  const tone = new THREE.Color();
  for (let i = 0; i < at.count; i++) {
    const out = Math.abs(at.getX(i)) / r, front = at.getZ(i) / r;
    tone.copy(clear).lerp(corner, Math.max(0, out - 0.5) * 1.1).lerp(rim, Math.max(0, 0.75 - front) * 0.5);
    tones.set([tone.r, tone.g, tone.b], i * 3);
  }
  whiteGeometry.setAttribute("color", new THREE.BufferAttribute(tones, 3));
  const white = new THREE.Mesh(whiteGeometry, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.3, emissive: "#efe8e2", emissiveIntensity: 0.06 }));
  ball.add(white);

  // The iris is nearly flat, a little behind the surface of the ball, so the cornea stands proud of it.
  const irisGeometry = new THREE.SphereGeometry(r * 1.0, 48, 12, 0, Math.PI * 2, 0, reach);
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
  } else {
    irisMaterial = new THREE.MeshStandardMaterial({ color: look.eye, roughness: 0.25 });
  }
  const iris = new THREE.Mesh(irisGeometry, irisMaterial);
  ball.add(iris);

  // A clear dome over the iris, so the eye is wet and catches the light.
  const corneaGeometry = new THREE.SphereGeometry(r * 1.035, 32, 12, 0, Math.PI * 2, 0, reach + 0.14);
  corneaGeometry.rotateX(Math.PI / 2);
  const cornea = new THREE.Mesh(
    corneaGeometry,
    new THREE.MeshPhysicalMaterial({ color: "#ffffff", transparent: true, opacity: 0.08, roughness: 0.03, metalness: 0, clearcoat: 1, clearcoatRoughness: 0.03, depthWrite: false }),
  );
  ball.add(cornea);

  // The upper lid's shadow lies across the top of the ball and the iris, and the
  // corners sit in shade. It stays with the lids, not the turning ball.
  // Fine enough on a man's eye for the band under the lid to keep its edge.
  const shadowGeometry = new THREE.SphereGeometry(r * 1.045, head.feminine ? 40 : 64, head.feminine ? 20 : 72, 0, Math.PI * 2, 0, Math.PI * 0.62);
  shadowGeometry.rotateX(Math.PI / 2);
  {
    const shadeAt = shadowGeometry.getAttribute("position");
    const shades = new Float32Array(shadeAt.count * 4);
    for (let i = 0; i < shadeAt.count; i++) {
      const up = shadeAt.getY(i) / r, out = Math.abs(shadeAt.getX(i)) / r;
      const fromLid = Math.min(1, Math.max(0, (up + 0.02) / 0.42));
      let alpha = Math.min(0.8, fromLid * fromLid * 0.55 + Math.max(0, out - 0.6) * 0.5);
      if (!head.feminine) {
        // A man's upper lid casts a firm band of shade across the top of the ball and the iris,
        // just under its edge, so the lash line reads as one soft dark line with depth under it.
        // The lid's edge as sculpted (lidLine), outward from the eye's centre.
        const o = head.opening;
        const lx = side * shadeAt.getX(i);
        const lidTop = lidEdge ? lidEdge(lx) - head.eye.y : o.y - head.eye.y + lx * Math.sin(head.eye.tilt) - o.upOff + o.upR * Math.sqrt(Math.max(0, 1 - (lx / (o.a * 1.18)) ** 2)) - 0.003;
        const below = lidTop - shadeAt.getY(i);
        const band = 1 - Math.min(1, Math.max(0, (below - 0.0028) / 0.0018));
        alpha = Math.max(alpha, 0.7 * band);
      }
      shades.set([0.16, 0.1, 0.09, alpha], i * 4);
    }
    shadowGeometry.setAttribute("color", new THREE.BufferAttribute(shades, 4));
  }
  const shadowMaterial = new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false });
  const shadow = new THREE.Mesh(shadowGeometry, shadowMaterial);
  shadow.renderOrder = 1;
  eye.add(shadow);

  const glintMaterial = new THREE.MeshBasicMaterial({ color: "#ffffff", transparent: true, opacity: 0.8 });
  const glint = new THREE.Mesh(new THREE.SphereGeometry(r * (head.feminine ? 0.075 : 0.055), 10, 8), glintMaterial);
  glint.position.set(-r * (head.feminine ? 0.2 : 0.12), r * (head.feminine ? 0.1 : 0.12), r * 1.0);
  glint.scale.set(1.2, 0.95, 0.5);
  // One catch-light; it stays put as the eye turns, being a reflection, not part of the iris.
  glint.renderOrder = 2;
  eye.add(glint);

  // The upper lid is a dome over the ball, shown only mid-blink.
  // It stands a little proud of the ball, so shut it bulges forward over the eye and
  // lies level with the skin round it, never sunk in a hollow.
  // Over the lid skin's own stand-off from the ball (LID), so shut it meets the sculpted lids round it.
  // It stands clear of the skin of the open lid (the ball, LID, and the soft melt of the lid into
  // the socket), so shut it covers the lid's rim and the liner painted there, with no dark crescent above it.
  // A man's larger opening sits in fuller skin, so his shut lid stands further out to cover its rim.
  const lidR = r + LID + (head.feminine ? 0.0034 : 0.0045);
  const lidCols = head.feminine ? 32 : 96, lidRows = head.feminine ? 28 : 72;
  const lidGeometry = new THREE.SphereGeometry(lidR, lidCols, lidRows, 0, Math.PI * 2, 0, Math.PI * 0.5);
  // Wide enough to close the whole almond, out into its corners.
  lidGeometry.scale(Math.min(1.0, Math.max(0.94, (head.opening.a * 0.98) / lidR)), 1, 0.94);
  // The closed lid carries the lash line along its edge.
  const lidAt = lidGeometry.getAttribute("position");
  const lidTones = new Float32Array(lidAt.count * 3);
  for (let i = 0; i < lidAt.count; i++) {
    // The shut lid is a little darker and warmer than the face, deepening toward its lashes.
    const wide = Math.abs(lidAt.getX(i)) / lidR;
    const front = lidAt.getZ(i) > 0;
    // The lash edge sits where the shut lid meets the lower lid, so the closed eye is a dark curved line.
    // Shut, the lower part of the lid tucks behind the lower lid, so the lash edge must reach well up to show.
    // Only a slim band is lash: below it the lid is skin in shadow, so wherever the
    // shut lid shows past the lower lid it reads as skin, never as a dark rim.
    // Where this point lies when the lid is shut (turned down by about a radian), against
    // the edge of the lower lid there: the lashes are a slim dark curve just above that edge.
    const shutY = lidAt.getY(i) * Math.cos(1.02) - lidAt.getZ(i) * Math.sin(1.02);
    const o = head.opening;
    const lowEdge = o.y - head.eye.y + o.lowOff - o.lowR * Math.sqrt(Math.max(0, 1 - (lidAt.getX(i) / (o.a * 1.18)) ** 2));
    const over = shutY - lowEdge;
    const lash = front && over > (head.feminine ? -0.0014 : -0.0009) && over < (head.feminine ? 0.0012 : 0.0004) && wide < 0.95;
    const near = Math.max(0, 1 - (over - 0.0011) / 0.003);
    const tuck = over < -0.0008 ? 0.85 : 1;
    // The skin of the lid is the face's own, a shade warmer, darkening only just above the lashes.
    // A man's shut lid is closer to the face's own tone, so it never reads as a patch laid over the eye.
    const tone = head.feminine ? [0.8, 0.68, 0.65] : [0.95, 0.84, 0.82];
    // On a man the top of the shut lid, under the brow, turns into a soft warm crease shadow.
    const crease = head.feminine ? 0 : Math.min(1, Math.max(0, (over - 0.006) / 0.005)) * 0.16;
    lidTones.set(
      lash ? (head.feminine ? [0.05, 0.032, 0.026] : [0.07, 0.045, 0.034]) : [skin.r * (tone[0] - 0.12 * near - crease) * tuck, skin.g * (tone[1] - 0.13 * near - crease * 1.2) * tuck, skin.b * (tone[2] - 0.13 * near - crease * 1.2) * tuck],
      i * 3,
    );
  }
  lidGeometry.setAttribute("color", new THREE.BufferAttribute(lidTones, 3));
  if (field && !head.feminine) {
    // A man's shut lid is laid on the sculpt: seen along each line out from the eye's centre in the
    // shut pose, it lies just over the walls of the opening and just under the skin round it, so it
    // closes the whole opening, rim and corners, as one convex lid with no gap and no lump.
    const shut = 1.02, c = Math.cos(shut), sn = Math.sin(shut);
    const [ex, ey, ez] = [side * head.eye.x, head.eye.y, head.eye.z];
    const shell = r + LID;
    const worldY = new Float32Array(lidAt.count);
    const open = new Uint8Array(lidAt.count);
    const radii = new Float32Array(lidAt.count);
    const dirs = new Float32Array(lidAt.count * 4);
    for (let i = 0; i < lidAt.count; i++) {
      const vx = lidAt.getX(i), vy = lidAt.getY(i), vz = lidAt.getZ(i);
      const len = Math.hypot(vx, vy, vz) || 1;
      const ux = vx / len, uy = (vy * c - vz * sn) / len, uz = (vy * sn + vz * c) / len;
      const outside = (t: number): boolean => sample(field, ex + ux * t, ey + uy * t, ez + uz * t) > 0;
      let exit = -1;
      for (let t = r * 0.8; t < r + 0.02; t += 0.0004) {
        if (outside(t)) {
          // Narrowed down, so the lid's edge follows the rim smoothly and not in steps.
          let lo = t - 0.0004, hi = t;
          for (let k = 0; k < 5; k++) {
            const mid = (lo + hi) / 2;
            if (outside(mid)) hi = mid;
            else lo = mid;
          }
          exit = hi;
          break;
        }
      }
      // In the opening when the line passes through the cut of the almond near the skin.
      const almond = side === 1 ? head.paint.almondL : head.paint.almondR;
      // The line leaves the sculpt through the cut of the opening (its walls or floor), or through skin.
      const inside = exit >= 0 && uz > 0 && almond.dist(ex + ux * exit, ey + uy * exit, ez + uz * exit) < 0.0005;
      // In the opening, the lid lies just over the outermost wall the line meets while still in the
      // cut, so it covers the walls under the lids and the pockets at the corners too.
      let last = exit;
      if (inside)
        for (let t = exit; t < r + 0.02; t += 0.0002) {
          const x = ex + ux * t, y = ey + uy * t, z = ez + uz * t;
          if (almond.dist(x, y, z) > 0.0005) break;
          if (sample(field, x, y, z) < 0) last = t;
        }
      const rad = inside ? Math.max(last + 0.0004, shell + 0.0004) : exit < 0 ? shell : Math.min(exit - 0.0003, shell + 0.006);
      radii[i] = rad;
      dirs.set([vx / len, vy / len, vz / len, uy], i * 4);
      open[i] = inside ? 1 : 0;
    }
    // Smoothed over the opening, only ever outward, so the lid is one even curve over the walls
    // it covers and not a relief of them.
    const cols = lidCols + 1;
    for (let pass = 0; pass < 8; pass++) {
      const next = radii.slice();
      for (let k = 1; k < lidRows; k++)
        for (let j = 0; j < cols; j++) {
          const i = k * cols + j;
          if (!open[i]) continue;
          let sum = 0, n = 0;
          for (const [dk, dj] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
            const jj = (j + dj + lidCols) % lidCols, kk = k + dk;
            const at = kk * cols + jj;
            if (open[at]) {
              sum += radii[at];
              n++;
            }
          }
          if (n) next[i] = Math.max(radii[i], sum / n);
        }
      radii.set(next);
    }
    for (let i = 0; i < lidAt.count; i++) {
      const rad = radii[i];
      lidAt.setXYZ(i, dirs[i * 4] * rad, dirs[i * 4 + 1] * rad, dirs[i * 4 + 2] * rad);
      worldY[i] = dirs[i * 4 + 3] * rad;
    }
    // Colour by where each point lies in the opening it closes: the lashes along the seam at the
    // bottom of the opening, a soft crease shadow along the top under the brow, skin between.
    for (let j = 0; j < cols; j++) {
      let top = -Infinity, seam = Infinity;
      for (let k = 0; k <= lidRows; k++) {
        const i = k * cols + j;
        if (!open[i]) continue;
        top = Math.max(top, worldY[i]);
        seam = Math.min(seam, worldY[i]);
      }
      if (seam === Infinity) continue;
      for (let k = 0; k <= lidRows; k++) {
        const i = k * cols + j;
        const y = worldY[i];
        const fromSeam = y - seam, fromTop = top - y;
        const tone = [0.95, 0.84, 0.82];
        const crease = Math.max(0, 1 - fromTop / 0.0025) * 0.14;
        const near = Math.max(0, 1 - (fromSeam - 0.0008) / 0.0025) * 0.12;
        const lash = fromSeam < 0.0009 && fromSeam > -0.002;
        lidTones.set(lash ? [0.07, 0.045, 0.034] : [skin.r * (tone[0] - crease - near), skin.g * (tone[1] - crease * 1.2 - near * 1.1), skin.b * (tone[2] - crease * 1.2 - near * 1.1)], i * 3);
      }
    }
    (lidGeometry.getAttribute("color") as THREE.BufferAttribute).needsUpdate = true;
    lidGeometry.computeVertexNormals();
  }
  const lid = new THREE.Mesh(lidGeometry, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.72, envMapIntensity: 0.5 }));
  lid.position.copy(eye.position);
  lid.rotation.x = -0.35;
  lid.visible = false;
  // The catch-light is on the wet ball: a shut lid hides it.
  Object.defineProperty(glint, "visible", { get: () => !lid.visible, set: () => {} });

  for (const mesh of [white, iris, cornea, shadow, glint, lid]) owned.push(mesh.geometry);
  owned.push(white.material as THREE.Material, irisMaterial, cornea.material as THREE.Material, shadowMaterial, glintMaterial, lid.material as THREE.Material);
  return { eye, ball, lid };
}

type Disposable = { dispose: () => void };

/**
 * How deep the jaw's soft shadow lies on the neck at a point in the head's space,
 * 0 to 0.26: deepest just under the jaw, gone at the top of the chest. Both
 * the head's neck and the body's are shaded by it, so they meet in one tone.
 */
function underJaw(head: HeadPlan, x: number, y: number, z: number): number {
  const ease = (v: number): number => {
    const t = Math.min(1, Math.max(0, v));
    return t * t * (3 - 2 * t);
  };
  const below = head.jawFloor(x, z) - y;
  // It fades out slowly, over the whole neck and onto the top of the chest, so where the neck
  // flares into the chest and turns up to the light the shade has already gone, with no edge.
  return 0.26 * (1 - ease(below / 0.08)) * ease((below + 0.006) / 0.014);
}

/**
 * The upper lashes as a thin strip standing out from the edge of the lid, so they
 * keep their place on the lid from every side and read as a dark fringe in
 * profile. Its lower band lies over the top of the ball as the lash line.
 */
/**
 * The edge of the upper lid as the sculpt has it: for a point `lx` along the
 * opening (outward from the eye's centre), the height where the lid meets the
 * ball. The lashes grow from it and the liner is painted along it.
 */
export function lidLine(head: HeadPlan, field: Field): (lx: number) => number {
  const { x: ex, y: ey, z: ez, tilt } = head.eye;
  const o = head.opening;
  // The front of the sculpt at (x, y): march in from the front until inside.
  const front = (x: number, y: number): number => {
    for (let z = ez + 0.03; z > ez - 0.01; z -= 0.0003) if (sample(field, x, y, z) < 0) return z;
    return ez - 0.01;
  };
  const steps = 32;
  const sn = Math.sin(tilt);
  const r = head.eye.radius;
  const reachA = o.a * 1.18;
  const arcY = (lx: number): number => o.y + lx * sn - o.upOff + o.upR * Math.sqrt(Math.max(0, 1 - (lx / reachA) ** 2));
  // From the inner corner to the outer, along the opening.
  // The inner end stops where the ball does: past it the lid closes on the corner of the eye.
  const lo = -r * 0.78, hi = o.a;
  const along = (i: number): number => lo + (hi - lo) * (i / steps);
  // Where the ball shows, the edge of the lid is where the sculpt first falls behind the ball.
  const edges: (number | null)[] = [];
  for (let i = 0; i <= steps; i++) {
    const lx = along(i);
    const x = ex + lx;
    let found: number | null = null;
    if (Math.abs(lx) < r * 0.8) {
      for (let y = arcY(lx) + 0.003; y > o.y - o.b * 0.5; y -= 0.0002) {
        const dy = y - ey;
        const ball = ez + Math.sqrt(Math.max(0, r * r - lx * lx - dy * dy));
        if (front(x, y) < ball + 0.0004) {
          found = y - arcY(lx);
          break;
        }
      }
    }
    edges.push(found);
  }
  // Past the ball, toward the corners, the edge keeps the arc's course at the nearest measured offset.
  const edgeAt = (i: number): number => {
    let best = 0, gap = Infinity;
    for (let j = 0; j <= steps; j++) {
      const e = edges[j];
      if (e !== null && Math.abs(j - i) < gap) {
        gap = Math.abs(j - i);
        best = e;
      }
    }
    return best;
  };
  // Smoothed, so the steps of the search do not show as kinks in the line.
  const offsets = Array.from({ length: steps + 1 }, (_, i) => edgeAt(i));
  const smooth = offsets.map((_, i) => {
    let sum = 0, n = 0;
    for (let j = Math.max(0, i - 2); j <= Math.min(steps, i + 2); j++) {
      sum += offsets[j];
      n++;
    }
    return sum / n;
  });
  // Toward the corners the arc falls away fast; the lid line there runs on more gently.
  const course = (lx: number): number => {
    const edgeX = r * 0.8;
    if (Math.abs(lx) <= edgeX) return arcY(lx);
    const sgn = Math.sign(lx);
    const slope = (arcY(sgn * edgeX) - arcY(sgn * (edgeX - 0.0005))) / 0.0005;
    const past = Math.abs(lx) - edgeX;
    return arcY(sgn * edgeX) + slope * past * 0.8 + (sgn > 0 ? 0.25 : -0.1) * past;
  };
  return (lx) => {
    const f = Math.min(steps, Math.max(0, ((lx - lo) / (hi - lo)) * steps));
    const i = Math.min(steps - 1, Math.floor(f));
    const t = f - i;
    return course(lx) + smooth[i] * (1 - t) + smooth[i + 1] * t;
  };
}

function buildLashes(look: Appearance, head: HeadPlan, field: Field, side: 1 | -1, lidY: (lx: number) => number, owned: Disposable[]): THREE.Mesh | null {
  const drawn = paintLashes(side === 1 ? 17 : 29, head.feminine ? 1.3 : 0.35, !head.feminine);
  if (!drawn) return null;
  const { x: ex, y: ey, z: ez } = head.eye;
  const o = head.opening;
  const front = (x: number, y: number): number => {
    for (let z = ez + 0.03; z > ez - 0.01; z -= 0.0003) if (sample(field, x, y, z) < 0) return z;
    return ez - 0.01;
  };
  const fem = head.feminine;
  const length = fem ? 0.0031 + 0.0008 * look.liner : 0.0005;
  const steps = 32;
  const rows = 4;
  const positions: number[] = [];
  const uvs: number[] = [];
  const centre = new THREE.Vector3(side * ex, ey, ez);
  const out = new THREE.Vector3();
  // It ends at the outer corner, where the two arcs of the opening meet.
  const meet = (o.lowOff + o.upOff) / (o.upR + o.lowR);
  const corner = o.a * 1.18 * Math.sqrt(Math.max(0, 1 - meet * meet));
  const along = (i: number): number => -head.eye.radius * (fem ? 0.78 : 0.66) + (head.eye.radius * (fem ? 0.78 : 0.66) + (fem ? corner * 0.9 : corner * 0.86)) * (i / steps);
  for (let i = 0; i <= steps; i++) {
    const u = i / steps;
    const lx = along(i);
    const x = side * (ex + lx);
    const y = lidY(lx) + 0.0003;
    const root = new THREE.Vector3(x, y, front(x, y + 0.0004) + 0.0005);
    // The lash line hangs a little over the opening, back toward the ball.
    const line = root.clone().add(new THREE.Vector3(0, fem ? -0.0016 : -0.0005, -0.0008));
    // Out from the ball and forward first, clear of the lid's roll, then curling up.
    out.copy(root).sub(centre).normalize().multiplyScalar(0.7);
    out.z += 0.55;
    out.y += 0.45;
    out.x += side * ((u - 0.45) * 0.05 + (fem ? 0.15 * Math.max(0, u - 0.6) ** 2 : 0));
    out.normalize();
    // Longest over the outer third, then shorter again right at the corner, so the
    // fringe lifts and fades there instead of ending in one long hair sticking out.
    const end = Math.min(1, Math.max(0, (u - 0.82) / 0.18));
    const grow = (0.3 + 0.7 * Math.sin(Math.min(1, u * 1.05) * Math.PI * 0.62)) * length * (1 - (fem ? 0.25 : 0.45) * end * end);
    const pts = [line, root, root.clone().addScaledVector(out, grow * 0.45), root.clone().addScaledVector(out, grow)];
    // A little curl: the tips turn up and back more than the roots.
    pts[2].y += grow * 0.08;
    pts[3].y += grow * (0.4 + (fem ? 0.35 * end : 0));
    pts[3].z -= grow * 0.05;
    const vs = [0, 0.2, 0.55, 1];
    for (let k = 0; k < rows; k++) {
      positions.push(pts[k].x, pts[k].y, pts[k].z);
      // Mirrored on the right eye, so the outer corner is always at u = 1.
      uvs.push(u, 1 - vs[k]);
    }
  }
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
  const map = new THREE.CanvasTexture(drawn);
  map.colorSpace = THREE.SRGBColorSpace;
  map.flipY = false;
  map.anisotropy = 4;
  const material = new THREE.MeshBasicMaterial({ map, transparent: true, alphaTest: 0.04, side: THREE.DoubleSide, depthWrite: false });
  owned.push(geometry, map, material);
  const lashes = new THREE.Mesh(geometry, material);
  lashes.renderOrder = 3;
  lashes.name = "lashes";
  return lashes;
}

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
  const swing: Figure["swing"] = { hair: null, cloth: null, headScale: 1 };
  const hairBends: { bend: THREE.Vector3; mid: THREE.Vector3; tip: THREE.Vector3 }[] = [];
  const hems: THREE.Vector3[] = [];

  const skinDeep = skin.clone().multiply(new THREE.Color(0.5, 0.3, 0.27));
  const skinShade = (fields: Field[], reach: number): Shade => ({ fields, reach, into: skinDeep, depth: 0.85 });
  const dark = new THREE.Color(0, 0, 0);

  const field = buildField(plan.min, plan.max, BODY_CELL, plan.ops);
  const outfit = buildOutfit(look, plan, field);
  const surface = trimSurface(meshField(field), (x, y, z) => !outfit.covered(x, y, z));
  // The head is planned first: the body's neck takes the same shadow under the jaw as the head's.
  const pivot = plan.marks.headPivot;
  const base = plan.marks.neckBase;
  const headPlan = planHead(look, {
    from: [base[0] - pivot[0], base[1] - pivot[1], base[2] - pivot[2]],
    to: [0, 0.03, 0.002],
    r0: plan.marks.neckRadius * 1.08,
    r1: plan.marks.neckRadius,
  });
  const geometry = toGeometry(surface, (_x, _y, _z, out) => out.copy(skin), plan, undefined, skinShade([field], 0.05));
  owned.push(geometry);
  {
    // The soft shadow the jaw throws down the neck, laid on the body's skin exactly as on
    // the head's (see underJaw), so where the two meshes cross the skin is one tone.
    const colors = geometry.getAttribute("color") as THREE.BufferAttribute;
    const P = surface.positions, hs = headPlan.scale;
    for (let i = 0; i < P.length / 3; i++) {
      const y = (P[i * 3 + 1] - pivot[1]) / hs;
      if (y < -0.12 || y > 0.08) continue;
      const k = underJaw(headPlan, (P[i * 3] - pivot[0]) / hs, y, (P[i * 3 + 2] - pivot[2]) / hs);
      if (k > 0) colors.setXYZ(i, colors.getX(i) * (1 + (skinDeep.r / skin.r - 1) * k), colors.getY(i) * (1 + (skinDeep.g / skin.g - 1) * k), colors.getZ(i) * (1 + (skinDeep.b / skin.b - 1) * k));
    }
  }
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
    let hemSway: Sway | undefined;
    if (garment.sway) {
      // One weight at the hem on each side, hung from the hips.
      const hips = plan.joints[BONE.hips];
      const { from, length } = garment.sway;
      const top = from - hips[1], drop = top - length;
      const reach = plan.marks.seatHalf;
      const inward = (dx: number, dz: number) => (offset: THREE.Vector3) => {
        // Cloth swings out freely but only a little way in, where the legs are.
        const into = -(offset.x * dx + offset.z * dz);
        if (into > 0.012) offset.addScaledVector(new THREE.Vector3(dx, 0, dz), into - 0.012);
        offset.y = Math.max(-0.01, Math.min(0.05, offset.y));
      };
      const sides: [number, number][] = [[0, 1], [0, -1], [1, 0], [-1, 0]];
      const chains = sides.map(([dx, dz]) =>
        makeChain(new THREE.Vector3(dx * reach * 0.8, top, dz * reach * 0.7), [new THREE.Vector3(dx * reach, drop, dz * reach * 0.8)], inward(dx, dz)),
      );
      swing.cloth = new Swing(chains);
      const legs = new THREE.Vector3(0, 0, plan.joints[BONE.legL][1]);
      hems.push(legs);
      hemSway = { kind: "cloth", offsets: [...chains.map((chain) => chain.offsets[0]), legs], from, length };
    }
    const cloth = new THREE.SkinnedMesh(clothGeometry, clothMaterial(WEAVES[garment.name] ?? "plain", garment.roughness, detail, hemSway));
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
  const head = new THREE.Group();
  head.name = "head-shape";
  head.scale.setScalar(headPlan.scale);

  const sculpt = sculptHead(headPlan);
  const headField = sculpt.field;
  const hairPlan = planHair(look, headPlan);
  let hairField: Field | null = null;
  // Under every style the scalp itself is painted with short hair, which makes the hairline.
  let scalp: Scalp | undefined;
  if (hairPlan) {
    hairField = buildField(hairPlan.min, hairPlan.max, HAIR_CELL, hairPlan.ops);
    const field = hairField;
    if (hairPlan.strands > 0 || hairPlan.wave > 0) {
      mapField(field, (d, x, y, z) => d - combDepth(hairPlan, x, y, z), 0.03);
    }
    if (look.hair === "crop" || look.hair === "sidepart" || look.hair === "buzz") {
      // A short cut ends at a clean adult hairline: from the corners of the forehead it
      // runs down and back across the temple to a short sideburn in front of the ear, so
      // the temple and the cheek below it are bare skin. A man's hairline also draws back
      // a little at the temple corners. The layer sinks under the skin past that line.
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
      // Very dark hair is never quite black: it keeps enough colour that its form shades,
      // a soft brown-grey in the shadows rather than a flat hole.
      const lum = tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11;
      if (lum < 0.012) tone.lerp(new THREE.Color(0.012, 0.0105, 0.0105), 1 - lum / 0.012);
    }
    {
      // The roots are a little deeper than the hair, fair hair most of all, so light hair has form.
      const lum = tone.getHSL({ h: 0, s: 0, l: 0 }).l;
      // (Dark hair is painted a little lighter than its tone: the locks over it catch a sheen the matte paint does not.)
      const buzz = look.hair === "buzz";
      const shortCut = buzz || look.hair === "crop" || look.hair === "sidepart";
      // (Hair drawn back tight meets the skin in a close, narrow soft edge too.)
      const tied = look.hair === "pony" || look.hair === "tie";
      // (Short cuts and stubble less so: the paint there is the hair itself, close-cropped, and
      // lifted far it reads as bare skin with a few hairs on it.)
      // (Under a short cut the paint is the same colour as the body of the cut it runs into, so the
      // hairline is a soft fade of short hairs into the skin, never a dark rim round the cut.)
      const root = tone.clone().multiplyScalar(shortCut ? (buzz ? 0.2 : 1.12) - (buzz ? 0 : 0.15) * Math.min(1, Math.max(0, (lum - 0.1) / 0.4)) : 2.1 - 1.5 * Math.min(1, Math.max(0, (lum - 0.04) / 0.4)));
      scalp = { color: root, cover: buzz ? 0.97 : 1, soft: buzz ? 0.016 : shortCut ? 0.0055 : tied ? 0.0055 : 0.008, reach: buzz ? 0.0065 : shortCut ? 0.0032 : tied ? 0.0026 : 0.0032, glow: shortCut && !buzz ? 2.2 : 1 };
    }
    // Hair grows over the head and falls over the neck and shoulders, under clothes' collars.
    const hs = headPlan.scale;
    const solids = [field, ...outfit.garments.filter((garment) => garment.name !== "shaft").map((garment) => garment.field)];
    const obstacle: Obstacle = (x, y, z) => {
      const bx = pivot[0] + x * hs, by = pivot[1] + y * hs, bz = pivot[2] + z * hs;
      let d = 1;
      for (const solid of solids) {
        const inside = bx > solid.ox && by > solid.oy && bz > solid.oz && bx < solid.ox + (solid.nx - 1) * solid.cell && by < solid.oy + (solid.ny - 1) * solid.cell && bz < solid.oz + (solid.nz - 1) * solid.cell;
        if (inside) d = Math.min(d, sample(solid, bx, by, bz));
      }
      return d / hs;
    };
    const skull = headField;
    const skullDist: Obstacle = (x, y, z) => {
      const inside = x > skull.ox && y > skull.oy && z > skull.oz && x < skull.ox + (skull.nx - 1) * skull.cell && y < skull.oy + (skull.ny - 1) * skull.cell && z < skull.oz + (skull.nz - 1) * skull.cell;
      return inside ? sample(skull, x, y, z) : headPlan.scalp.dist(x, y, z);
    };
    const lockSet = planLocks(look, headPlan, obstacle, skullDist);
    // Hanging hair has a solid body under its locks, so no gap between them ever shows through.
    // (Not beside the face, where it would stand out over the cheek.)
    if (lockSet && (look.hair === "long" || look.hair === "waves" || look.hair === "bob")) {
      stampMantle(field, lockSet, (p) => p[2] < 0.012 || Math.abs(p[0]) > 0.085 || p[1] < -0.05);
    }
    // Light hair keeps more of its colour in the shadows underneath, or the roots read as a dark stripe.
    const fair = Math.min(1, Math.max(0, (tone.getHSL({ h: 0, s: 0, l: 0 }).l - 0.35) / 0.4));
    const hangs = look.hair === "long" || look.hair === "waves" || look.hair === "bob";
    // Under short cuts the layer shows between tufts, so it is only a little darker than the hair.
    const short = look.hair === "crop" || look.hair === "sidepart";
    // Hair drawn back tight, or cut short, meets the skin in a close soft edge.
    const close = short || look.hair === "pony" || look.hair === "tie";
    const deep = tone.clone().multiplyScalar(lockSet ? (hangs ? 0.68 : short ? 1.3 : close ? 1.0 : 0.32) + 0.2 * fair : 0.5);
    const light = tone.clone().lerp(new THREE.Color("#fff4e0"), 0.3);
    // The colour of the layer under the hair, at a point. The skin takes it too
    // wherever that layer runs thin, so the two meet with no edge between them.
    const capColor = (x: number, y: number, z: number, out: THREE.Color): void => {
      if (lockSet && look.hair !== "buzz") {
        // Under the locks: the roots, the same colour as the short hair painted on the
        // scalp round them, so the layer's edge never shows.
        // (Under a short cut it is the body of the cut itself, a shade deeper than the tufts on it.)
        if (short) {
          // (Lit as the tufts are, which are a shade greyer in their sheen than the hair's own colour.)
          // (Dark hair only a little: lifted further, near-black hair would turn grey.)
          const lift = 1.14 + 0.4 * fair + 0.5 * Math.min(1, Math.max(0, (tone.getHSL({ h: 0, s: 0, l: 0 }).l - 0.08) / 0.15));
          out.copy(tone).multiplyScalar(lift);
        }
        else out.copy(scalp!.color);
        // Under hanging hair, along the part, the roots show as a fine line a shade deeper than the hair.
        if (hangs && y > 0.12) out.copy(tone).multiplyScalar(0.62 - 0.22 * fair);
        // The solid body under hanging locks is the hair deep in the mass, a little deeper than the locks over it.
        // (Only a shade deeper: where locks part over it, it reads as hair in shadow, not as dark holes.)
        else if (hangs && skullDist(x, y, z) > 0.006) out.copy(tone).multiplyScalar(0.7 - 0.12 * fair);
        // The part is a fine line of scalp, not a dark groove.
        if (look.hair === "sidepart" && y > 0.16 && z > -0.04) {
          const t = Math.max(0, 1 - Math.abs(x - hairPlan.part) / 0.0035);
          out.lerp(skin, 0.55 * t * t);
        }
        return;
      }
      if (look.hair === "buzz") {
        out.copy(scalp!.color).lerp(skin, 1 - scalp!.cover);
        return;
      }
      const ridge = strandRidge(hairPlan, x, y, z);
      out.copy(tone);
      if (ridge > 0) out.lerp(light, ridge * 0.45);
      else out.lerp(deep, -ridge * 0.7);
    };
    const hairGeometry = toGeometry(meshField(field), capColor, undefined, undefined, { fields: [field], reach: 0.03, into: dark, depth: lockSet ? 0.3 : 0.75 });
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
        // Each lock a little lighter or darker than the next; deeper hair darker still.
        // (Fair hair varies more from lock to lock, so its form reads in the light.)
        tint.copy(tone).lerp(seed > 0.5 ? warm : under, Math.abs(seed - 0.5) * (0.06 + 0.3 * fair) * (short ? 0.4 : 1));
        const near = skullDist(x, y, z);
        // (Hanging hair only a little: lying close over the temple, a clump would otherwise turn to a dark patch beside the one over it.)
        // (A short cut's tufts only a little: shaded by depth they show as darker and lighter scales.)
        const shut = (1 - Math.min(1, Math.max(0, near / 0.014))) * (hangs ? 0.35 : short ? 0.35 : 1);
        // Stubble is all close to the skin: it is shaded by its own layer only.
        // (Only gently on dark hair, which is one mass; fair hair needs the depth to show its form.)
        // Fair hair is deeper and warmer underneath and at the roots, like real light hair, so it has form and is never one flat pale.
        const along = mesh.strand[i * 4 + 1];
        if (look.hair !== "buzz") tint.lerp(under, fair * Math.min(1, 0.18 + 0.5 * Math.max(shut, 1 - layer) + 0.35 * Math.max(0, 1 - along / 0.25)));
        tint.multiplyScalar(look.hair === "buzz" ? 0.95 + 0.15 * layer : (0.95 + 0.05 * layer) * (1 - (0.18 + 0.42 * fair) * shut) * (1 - 0.32 * fair));
        // Fair hair is a good deal deeper in its under layers, so the outer locks stand out over them in the light.
        tint.multiplyScalar(1 - (hangs ? 0.2 : 0.42) * fair * (1 - layer));
        // Hanging hair is deeper in its under layers and near the head, so the clumps over them stand out.
        // (Only a little by layer: where two clumps pass through each other a step in their colour
        // would show as a torn patch; the depth of the mass is shaded by where a point lies instead.)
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
      // Hair cannot swing into the neck and shoulders, only along and away from them.
      const into = -(offset.x * dx + offset.z * dz);
      if (into > 0.008) offset.addScaledVector(new THREE.Vector3(dx, 0, dz), into - 0.008);
      offset.y = Math.max(-0.004, Math.min(length * 0.5, offset.y));
    };
    const locks: [number, number][] = Array.from({ length: 8 }, (_, i) => [Math.sin((i * Math.PI) / 4), Math.cos((i * Math.PI) / 4)]);
    const chains = locks.map(([dx, dz], i) =>
      makeChain(
        new THREE.Vector3(dx * 0.07, from, dz * 0.08 - 0.01),
        [new THREE.Vector3(dx * 0.08, from - length * 0.5, dz * 0.09 - 0.01), new THREE.Vector3(dx * 0.08, from - length, dz * 0.09 - 0.01)],
        keepOut(dx, dz),
        0.78 + 0.5 * Math.abs(Math.sin(i * 2.4 + 0.7)),
      ),
    );
    swing.hair = new Swing(chains);
    swing.headScale = headPlan.scale;
    // The surface bends through both weights: the first sets the curve, the second the tip.
    const bends = chains.map(() => new THREE.Vector3());
    const offsets = chains.flatMap((chain, i) => [bends[i], chain.offsets[1]]);
    hairBends.push(...chains.map((chain, i) => ({ bend: bends[i], mid: chain.offsets[0], tip: chain.offsets[1] })));
    const sway: Sway = { kind: "hair", offsets, from, length };
    const hair = new THREE.Mesh(hairGeometry, hairMaterial(sway));
    // Under a short cut the layer is the body of the cut: light scatters in it as in the tufts, so it never falls to black where it turns from the light.
    if (short && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.5);
    // (Under hanging hair, the solid body seen where locks part keeps the same soft glow as the locks, so it never shows as black.)
    else if (hangs && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.12).add(tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25).multiplyScalar(0.05 * (1 - fair)));
    owned.push(hairGeometry, hair.material);
    hair.name = "hair";
    hair.castShadow = true;
    // (A short cut's layer lies so close over the skull that the skull's own shadow would fall on it as dark streaks.)
    hair.receiveShadow = !short;
    head.add(hair);
    if (lockGeometry) {
      const strands = new THREE.Mesh(lockGeometry, hairMaterial(sway, true, false, hangs));
      owned.push(lockGeometry, strands.material);
      strands.name = "hair-locks";
      // (A short cut's tufts lie too close to shadow the hair under them: that would only show as dark seams.)
      strands.castShadow = !short;
      // (Nor do they take the shadow of the layer they lie on, which would fall on them in dark patches.)
      strands.receiveShadow = !short;
      // Light scatters in hair and comes back out in its own colour, so its shadow side never falls to
      // black (on a short cut as the body under the tufts does, so the back of the cut is never a dark hood).
      // (Dark hair that hangs keeps a soft brown-grey in its shade, a little of its own sheen, so its underside is hair, not a black hole.)
      const glow = tone.clone().multiplyScalar(short ? 0.38 : 0.14 * (1 - 0.7 * fair));
      // (Near-black hair a little more, so its underside reads as hair in shade, close to the lit top, not as a black hole.)
      const blackish = 1 - Math.min(1, Math.max(0, (tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11 - 0.012) / 0.05));
      if (hangs) glow.add(tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25).multiplyScalar((0.05 + 0.045 * blackish) * (1 - fair)));
      (strands.material as THREE.MeshPhysicalMaterial).emissive.copy(glow);
      // (Its soft sheen at the edges is the hair's own colour: a grey one would turn dark hair grey.)
      const sheenTone = tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25);
      (strands.material as THREE.MeshPhysicalMaterial).sheenColor.copy(sheenTone);
      head.add(strands);
      // The soft fringe of every lock, blended over the solid hair after it.
      const fringe = new THREE.Mesh(lockGeometry, hairMaterial(sway, true, true, hangs));
      owned.push(fringe.material);
      fringe.name = "hair-fringe";
      fringe.receiveShadow = !short;
      (fringe.material as THREE.MeshPhysicalMaterial).sheenColor.copy(sheenTone);
      (fringe.material as THREE.MeshPhysicalMaterial).emissive.copy(glow);
      head.add(fringe);
    }
  }

  const headSurface = meshField(sculpt.field);
  // Down the neck the head's skin lies over the body's root of the neck and crosses into
  // it toward the collar and the shoulders. Where the two lie close, the head takes the
  // body's own normal and (below) its colour, so the two take the light alike where they
  // cross and jaw, neck and collarbone read as one skin.
  const handOver: number[] = [];
  {
    const hs = headPlan.scale;
    const P = headSurface.positions, N = headSurface.normals;
    const inside = (x: number, y: number, z: number): boolean =>
      x > field.ox + 0.01 && y > field.oy + 0.01 && z > field.oz + 0.01 && x < field.ox + (field.nx - 1) * field.cell - 0.01 && y < field.oy + (field.ny - 1) * field.cell - 0.01 && z < field.oz + (field.nz - 1) * field.cell - 0.01;
    const e = BODY_CELL * 0.6;
    for (let i = 0; i < P.length / 3; i++) {
      const y = P[i * 3 + 1];
      // Up to the highest the jaw's lower border climbs (toward the angle under the ear), so the
      // whole underside of the jaw is handed over, with no level line where the hand-over stops.
      if (y > 0.02 && y > headPlan.jawFloor(P[i * 3], P[i * 3 + 2]) + 0.002) continue;
      const bx = pivot[0] + P[i * 3] * hs, by = pivot[1] + y * hs, bz = pivot[2] + P[i * 3 + 2] * hs;
      if (!inside(bx, by, bz)) continue;
      const d = sample(field, bx, by, bz);
      // Only on the neck, fading out under the jaw, so the head keeps its own form above.
      const t = Math.min(1, Math.max(0, (d - 0.007) / 0.016));
      const h = Math.min(1, Math.max(0, y / 0.02));
      const w = (1 - t * t * (3 - 2 * t)) * (1 - h * h * (3 - 2 * h));
      // The whole neck below the jaw takes the body's colouring, shaded as the body is,
      // so the head's neck and the body's skin around it are the same skin wherever they meet.
      const under = Math.min(1, Math.max(0, (headPlan.jawFloor(P[i * 3], P[i * 3 + 2]) - y + 0.004) / 0.006));
      const c = Math.max(w, under * under * (3 - 2 * under));
      if (c <= 0) continue;
      let gx = sample(field, bx + e, by, bz) - sample(field, bx - e, by, bz);
      let gy = sample(field, bx, by + e, bz) - sample(field, bx, by - e, bz);
      let gz = sample(field, bx, by, bz + e) - sample(field, bx, by, bz - e);
      const gl = Math.hypot(gx, gy, gz) || 1;
      gx /= gl;
      gy /= gl;
      gz /= gl;
      // Not over the rounded top of the body's root, whose slope faces up toward the jaw:
      // there the head's own neck, which runs on the same axis, keeps its own normal.
      const wn = w * (1 - 0.72 * Math.min(1, Math.max(0, gy * 1.2)));
      const nx = N[i * 3] * (1 - wn) + gx * wn, ny = N[i * 3 + 1] * (1 - wn) + gy * wn, nz = N[i * 3 + 2] * (1 - wn) + gz * wn;
      const nl = Math.hypot(nx, ny, nz) || 1;
      N[i * 3] = nx / nl;
      N[i * 3 + 1] = ny / nl;
      N[i * 3 + 2] = nz / nl;
      // The body's own skin point nearest, for its colour, close to the body; further out, the point itself.
      const near = Math.min(1, Math.max(0, d / 0.006));
      handOver.push(i, c, bx - gx * d * (1 - near), by - gy * d * (1 - near), bz - gz * d * (1 - near), N[i * 3], N[i * 3 + 1], N[i * 3 + 2]);
    }
  }
  const headGeometry = toGeometry(
    headSurface,
    (x, y, z, out) => {
      paintHead(headPlan, { skin }, x, y, z, out);
    },
    undefined,
    undefined,
    { ...skinShade(hairField ? [sculpt.field, hairField] : [sculpt.field], 0.024), depth: 0.55 },
  );
  owned.push(headGeometry);
  {
    // Under the jaw the neck is the body's even skin, in one soft warm shadow from the
    // jaw that fades out a third of the way down, so it meets the body's skin with no
    // edge wherever the two meshes cross, and the head never looks set on the neck.
    const colors = headGeometry.getAttribute("color") as THREE.BufferAttribute;
    const P = headSurface.positions;
    const tint = new THREE.Color();
    const ease = (v: number): number => {
      const t = Math.min(1, Math.max(0, v));
      return t * t * (3 - 2 * t);
    };
    // Down the neck and where it meets the body, the body's colour, shaded as the body's skin is.
    for (let k = 0; k < handOver.length; k += 8) {
      const i = handOver[k], w = handOver[k + 1];
      tint.copy(skin).lerp(skinDeep, occlusion(field, handOver[k + 2], handOver[k + 3], handOver[k + 4], handOver[k + 5], handOver[k + 6], handOver[k + 7], 0.05) * 0.85);
      colors.setXYZ(i, colors.getX(i) + (tint.r - colors.getX(i)) * w, colors.getY(i) + (tint.g - colors.getY(i)) * w, colors.getZ(i) + (tint.b - colors.getZ(i)) * w);
    }
    for (let i = 0; i < P.length / 3; i++) {
      // A shadow laid over the body's colouring already there, not a colour of its own.
      const s = underJaw(headPlan, P[i * 3], P[i * 3 + 1], P[i * 3 + 2]);
      if (s <= 0) continue;
      colors.setXYZ(i, colors.getX(i) * (1 + (skinDeep.r / skin.r - 1) * s), colors.getY(i) * (1 + (skinDeep.g / skin.g - 1) * s), colors.getZ(i) * (1 + (skinDeep.b / skin.b - 1) * s));
    }
    // The walls of the line between the lips are the wet inside of the lips: a deep red,
    // not the brown of skin in a crease, so as the jaw drops and they open out the mouth
    // reads as lips round a dark opening and not a muddy smear.
    const { y: mY, z: mZ, half: mHalf } = headPlan.mouth;
    const wet = new THREE.Color(skin.r * 0.5, skin.g * 0.2, skin.b * 0.2);
    for (let i = 0; i < P.length / 3; i++) {
      const x = Math.abs(P[i * 3]), y = P[i * 3 + 1], z = P[i * 3 + 2];
      const dy = Math.abs(y - mY);
      // The lips bend back round the teeth (head.ts, the curl of the dental arch), so depth
      // is measured from that bent front: out at the corners the cheek skin is far behind
      // the middle of the lips but on the front, and must keep its own colour.
      const front = mZ - 27 * x * x;
      if (dy > 0.0045 || x > mHalf * 1.05 || z > front || z < front - 0.016) continue;
      const w = (1 - ease(dy / 0.0045)) * (1 - ease((x - mHalf * 0.75) / (mHalf * 0.25))) * ease((front - 0.0008 - z) / 0.0018);
      if (w <= 0) continue;
      colors.setXYZ(i, colors.getX(i) + (wet.r - colors.getX(i)) * w, colors.getY(i) + (wet.g - colors.getY(i)) * w, colors.getZ(i) + (wet.b - colors.getZ(i)) * w);
    }
  }
  // Where each point falls on the painted face, and how much of the paint it takes.
  const headCount = headSurface.positions.length / 3;
  const paintUv = new Float32Array(headCount * 2);
  const paintMask = new Float32Array(headCount);
  for (let i = 0; i < headCount; i++) {
    const [u, v] = faceUv(headSurface.positions[i * 3], headSurface.positions[i * 3 + 1]);
    paintUv[i * 2] = u;
    paintUv[i * 2 + 1] = v;
    const z = headSurface.positions[i * 3 + 2];
    const facing = headSurface.normals[i * 3 + 2];
    // Only skin that faces forward is painted; the ears and the back of the head are not.
    // The paint is laid on looking straight at the face, so on skin turned away it
    // would stretch: it fades out as the skin turns past about sixty degrees.
    let turned = Math.min(1, Math.max(0, (facing - 0.1) / 0.32));
    // Under the nose the skin faces down, but the nostrils painted there must still show from the front.
    const px = Math.abs(headSurface.positions[i * 3]), py = headSurface.positions[i * 3 + 1];
    if (px < 0.017 && py > headPlan.nose.y - 0.005 && py < headPlan.nose.y + 0.004 && z > 0.07) turned = Math.max(turned, 0.9);
    // The walls of the line between the lips face up and down, but they carry the
    // painted mouth line, so it reads dark from the front and not as a pale seam.
    // Deeper in, the walls take none: as the jaw drops they open out into the mouth, and
    // there they show the dark inside of the mouth, not the lips' paint pulled out in streaks.
    if (px < headPlan.mouth.half * 1.1 && Math.abs(py - headPlan.mouth.y) < 0.0022) {
      if (z > headPlan.mouth.z - 0.003) turned = Math.max(turned, 0.6);
      else if (z > headPlan.mouth.z - 0.012) turned *= Math.min(1, Math.max(0, (z - headPlan.mouth.z + 0.0045) / 0.0015));
    }
    // The roll of the upper lid faces up as much as forward, but it carries the lash line, which must read solid from the front.
    {
      const o = headPlan.opening, e = headPlan.eye;
      const lx = px - e.x;
      if (Math.abs(lx) < o.a * 1.15 && z > e.z) {
        const lidTop = o.y + lx * Math.sin(e.tilt) - o.upOff + o.upR * Math.sqrt(Math.max(0, 1 - (lx / (o.a * 1.18)) ** 2));
        const over = py - lidTop;
        // The same up to the brow: the socket under it turns up or down in small facets, which unpainted would show as pale chips.
        if (over > -0.0015 && over < 0.017) turned = Math.max(turned, 0.95 * Math.min(1, (0.017 - over) / 0.004));
        // So does the ledge of the lower lid, which carries the soft lower lash line.
        const lowTop = o.y + lx * Math.sin(e.tilt) + o.lowOff - o.lowR * Math.sqrt(Math.max(0, 1 - (lx / (o.a * 1.18)) ** 2));
        const under = lowTop - py;
        if (under > -0.0004 && under < 0.003) turned = Math.max(turned, 0.9 * Math.min(1, (0.003 - under) / 0.001));
      }
    }
    let mask = Math.min(1, Math.max(0, (z - 0.014) / 0.02)) * turned * turned * (3 - 2 * turned);
    // The paint stops under the chin: the throat below it is plain skin, so the edge
    // of the painting never shows as a band across the neck.
    mask *= Math.min(1, Math.max(0, (py - headPlan.jawFloor(headSurface.positions[i * 3], z) + 0.004) / 0.01));
    // The walls of the eye opening, behind the lids, take none of the paint: a lash
    // line painted from the front would land on them too and show as a second line.
    const { x: ex, y: ey, z: ez, radius: er } = headPlan.eye;
    const dx = Math.abs(headSurface.positions[i * 3]) - ex, dy = headSurface.positions[i * 3 + 1] - ey;
    if (Math.abs(dx) < headPlan.opening.a * 1.3 && Math.abs(dy) < er) {
      // Only inside the cut of the opening, fading in over a millimetre, so the fold
      // and the socket round the eye keep their paint and show no edge.
      const x0 = headSurface.positions[i * 3], y0 = headSurface.positions[i * 3 + 1];
      const cut = Math.min(headPlan.paint.almondL.dist(x0, y0, z), headPlan.paint.almondR.dist(x0, y0, z));
      // Only below the upper lid's edge: the fold above it always keeps its paint.
      const o = headPlan.opening;
      const lx = Math.abs(dx) < o.a * 1.18 ? dx : Math.sign(dx) * o.a * 1.18;
      const lidTop = o.y + lx * Math.sin(headPlan.eye.tilt) - o.upOff + o.upR * Math.sqrt(Math.max(0, 1 - (lx / (o.a * 1.18)) ** 2));
      const below = Math.min(1, Math.max(0, (lidTop + 0.0012 - y0) / 0.0008));
      const within = Math.min(1, Math.max(0, (0.0008 - cut) / 0.001)) * below;
      if (within > 0) {
        const lidR = er + LID;
        const lidZ = ez + Math.sqrt(Math.max(0, lidR * lidR - dx * dx - dy * dy));
        mask *= 1 - within * (1 - Math.min(1, Math.max(0, 1 - (lidZ - 0.0008 - z) / 0.0012)));
      }
    }
    paintMask[i] = mask;
  }
  headGeometry.setAttribute("faceUv", new THREE.BufferAttribute(paintUv, 2));
  if (scalp) {
    // How far inside the hairline each point lies, for the hair painted on the scalp.
    const line = hairline(look.hair, headPlan.feminine);
    const inside = new Float32Array(headCount);
    for (let i = 0; i < headCount; i++) {
      inside[i] = Math.max(-0.03, Math.min(0.03, line(headSurface.positions[i * 3], headSurface.positions[i * 3 + 1], headSurface.positions[i * 3 + 2])));
    }
    headGeometry.setAttribute("scalpLine", new THREE.BufferAttribute(inside, 1));
  }
  headGeometry.setAttribute("faceMask", new THREE.BufferAttribute(paintMask, 1));
  const lidEdge = lidLine(headPlan, sculpt.field);
  const painted = paintFace(look, headPlan, lidEdge);
  let faceMaterial = material;
  if (painted) {
    const faceMap = new THREE.CanvasTexture(painted);
    faceMap.colorSpace = THREE.NoColorSpace;
    faceMap.anisotropy = 8;
    faceMaterial = skinMaterial(look.freckles, faceMap, scalp);
    owned.push(faceMap, faceMaterial);
  } else if (scalp) {
    faceMaterial = skinMaterial(0, null, scalp);
    owned.push(faceMaterial);
  }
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
  teeth.position.set(0, mouthY + 0.0026, lipZ - mouthHalf * 0.86 - 0.0028);
  // With the lips together the teeth would glint through the line between them; they show only once the jaw drops.
  const jawAt = FACE_MOVES.indexOf("jaw");
  Object.defineProperty(teeth, "visible", { get: () => (face.morphTargetInfluences?.[jawAt] ?? 0) > 0.06, set: () => {} });
  head.add(teeth);
  face.castShadow = true;
  face.receiveShadow = true;
  head.add(face);
  const lids: THREE.Object3D[] = [];
  const eyes: THREE.Object3D[] = [];
  for (const side of [1, -1] as const) {
    const { eye, ball, lid } = buildEye(look, headPlan, side, skin, owned, lidEdge, sculpt.field);
    head.add(eye, lid);
    lids.push(lid);
    const lashes = buildLashes(look, headPlan, sculpt.field, side, lidEdge, owned);
    if (lashes) {
      // The open lashes stand aside while the lid is shut; the shut lid carries its own.
      Object.defineProperty(lashes, "visible", { get: () => !lid.visible, set: () => {} });
      head.add(lashes);
    }
    eyes.push(ball);
  }
  if (look.earrings !== "none") {
    const gold = metalMaterial("#e2b64e");
    const hoop = look.earrings === "hoops";
    const earGeometry = hoop ? new THREE.TorusGeometry(0.0095, 0.0011, 8, 24) : new THREE.SphereGeometry(0.0034, 12, 8);
    owned.push(gold, earGeometry);
    for (const side of [1, -1] as const) {
      const ring = new THREE.Mesh(earGeometry, gold);
      ring.position.set(side * (plan.marks.feminine ? 0.0608 : 0.0722), hoop ? 0.0565 : 0.0655, 0.0005);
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
    gaze: (across, up) => {
      for (const ball of eyes) ball.rotation.set(-up, across, 0);
    },
    swing,
    settle: () => {
      // A curve through the middle weight and the tip: solve for the control point.
      for (const { bend, mid, tip } of hairBends) bend.copy(mid).multiplyScalar(2).addScaledVector(tip, -0.5);
      // A skirt turns with the legs under it: the front with the thigh further forward
      // (the more negative turn), the back with the one further back.
      const left = bones[BONE.legL].rotation.x, right = bones[BONE.legR].rotation.x;
      for (const legs of hems) {
        legs.x = Math.min(left, right, 0);
        legs.y = Math.max(left, right);
      }
    },
    express: (move, amount) => {
      face.morphTargetInfluences![FACE_MOVES.indexOf(move)] = amount;
    },
    dispose: () => {
      for (const item of owned) item.dispose();
    },
  };
}
