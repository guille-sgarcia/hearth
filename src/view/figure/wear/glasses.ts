/**
 * Glasses: two lenses in a frame before the eyes, a bridge over the nose, and arms back over the
 * ears. Measured off the person as built (the eyes, the skin under the lenses, the width of the
 * head along the arms, the top of each ear), so they sit on any face, and carried rigidly by the
 * head bone.
 */
import * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { BONE } from "../body";
import { jointOf } from "../human";
import type { Person } from "../person";
import { metal } from "./metal";
import type { V3, WearContext } from "./pin";

type Kit = { owned: { dispose: () => void }[]; added: THREE.Object3D[] };
export type GlassesStyle = Exclude<RenderLook["glasses"], "none">;
type Style = GlassesStyle;

/** A lens's outline, as points round it: u outward (away from the nose), v up, in half-sizes. */
function outline(style: Style, w: number, h: number, n = 48): [number, number][] {
  const out: [number, number][] = [];
  for (let i = 0; i < n; i++) {
    const t = (i / n) * Math.PI * 2;
    const c = Math.cos(t), s = Math.sin(t);
    let u: number, v: number;
    if (style === "round") {
      const r = Math.min(w, h * 1.1);
      u = r * c;
      v = r * s;
    } else if (style === "rect") {
      // A superellipse: a rectangle with soft corners.
      const p = 2 / 5;
      u = w * Math.sign(c) * Math.abs(c) ** p;
      v = h * 0.82 * Math.sign(s) * Math.abs(s) ** p;
    } else if (style === "cat") {
      // Swept up at the outer top corner.
      u = w * c;
      v = h * 0.85 * s;
      const corner = Math.max(0, Math.cos(t - Math.PI / 4)) ** 4;
      u += w * 0.12 * corner;
      v += h * 0.42 * corner;
    } else {
      // Aviator: a teardrop, deepest low and toward the nose.
      u = w * c;
      v = h * s;
      if (s < 0) {
        v *= 1.18;
        u -= w * 0.22 * -s * (1 - c) * 0.5;
      }
    }
    out.push([u, v]);
  }
  return out;
}

/** The lenses' size, place and depth for a person, and the arms' path; all in the body frame. */
export function glassesFit(person: Person, style: Style): { centre: [V3, V3]; w: number; h: number; z: number; bridgeZ: number; arms: [V3[], V3[]] } {
  const P = person.human.positions;
  const head = (v: number) => person.major[v] === BONE.head;
  const [eyeL] = person.eyes.centre;
  const ex = Math.abs(eyeL[0]), ey = eyeL[1] + 0.002, ez = eyeL[2];
  const w = Math.min(0.027, Math.max(0.018, ex - 0.0075)) * (style === "aviator" ? 1.06 : 1);
  const h = w * (style === "rect" ? 0.72 : 0.78);
  // In front of the lashes, and of any skin under the lenses (cheeks, brow, the nose's sides).
  let z = ez + person.eyes.radius + 0.011;
  let bridgeZ = -Infinity;
  for (let v = 0; v < person.major.length; v++) {
    if (!head(v) || person.ear[v] > 0.3) continue;
    const x = Math.abs(P[v * 3]), y = P[v * 3 + 1], zz = P[v * 3 + 2];
    // (Not the nose: the lenses sit either side of it, the bridge over it.)
    if (Math.abs(x - ex) < w * 0.95 && Math.abs(y - ey) < h * 0.95 && x > 0.016) z = Math.max(z, zz + 0.004);
    if (x < 0.008 && Math.abs(y - (ey + h * 0.35)) < 0.005) bridgeZ = Math.max(bridgeZ, zz + 0.0025);
  }
  // The arms: from the hinge at the frame's outer edge back to the top of the ear, kept clear of
  // the head's side all the way, then down a little behind the ear.
  const arms: V3[][] = [];
  for (const s of [1, -1]) {
    let top: V3 = [s * (ex + 0.05), ey + 0.005, ez - 0.07];
    let topY = -Infinity;
    for (let v = 0; v < person.major.length; v++) {
      if (person.ear[v] < 0.5 || P[v * 3] * s <= 0) continue;
      // The ear's root: high on the ear and toward its front.
      const score = P[v * 3 + 1] + 0.3 * P[v * 3 + 2];
      if (score > topY) {
        topY = score;
        top = [P[v * 3], P[v * 3 + 1], P[v * 3 + 2]];
      }
    }
    const hinge: V3 = [s * (ex + w * 1.02), ey + h * 0.45, z - 0.004];
    const end: V3 = [top[0], top[1] + 0.003, top[2] - 0.004];
    const path: V3[] = [];
    const steps = 8;
    for (let i = 0; i <= steps; i++) {
      const t = i / steps;
      const p: V3 = [hinge[0] + (end[0] - hinge[0]) * t, hinge[1] + (end[1] - hinge[1]) * t, hinge[2] + (end[2] - hinge[2]) * t];
      // The head's side at this height and depth, and a little clear of it.
      let side = 0;
      for (let v = 0; v < person.major.length; v++) {
        if (!head(v) || person.ear[v] > 0.3 || P[v * 3] * s <= 0) continue;
        if (Math.abs(P[v * 3 + 1] - p[1]) < 0.006 && Math.abs(P[v * 3 + 2] - p[2]) < 0.006) side = Math.max(side, Math.abs(P[v * 3]));
      }
      p[0] = s * Math.max(Math.abs(p[0]), side + 0.003);
      path.push(p);
    }
    // Behind the ear the arm bends down along it.
    path.push([end[0] - s * 0.002, end[1] - 0.012, end[2] - 0.014]);
    arms.push(path);
  }
  return { centre: [[ex, ey, z], [-ex, ey, z]], w, h, z, bridgeZ, arms: arms as [V3[], V3[]] };
}

export function buildGlasses(look: RenderLook, ctx: WearContext, kit: Kit): void {
  if (look.glasses === "none") return;
  const style = look.glasses;
  const fit = glassesFit(ctx.person, style);
  const wireFrame = style === "round" || style === "aviator";
  const frameMat: THREE.Material = wireFrame
    ? metal(look.glassesColor, "#c9ccd2")
    : new THREE.MeshStandardMaterial({ color: look.glassesColor || "#1f1d22", roughness: 0.32, metalness: 0 });
  const lensMat = new THREE.MeshPhysicalMaterial({
    color: look.lensTint || "#a8b8c8",
    transparent: true,
    opacity: 0.1 + 0.78 * Math.min(1, Math.max(0, look.lensShade)),
    roughness: 0.05,
    metalness: 0,
    clearcoat: 1,
    depthWrite: false,
    // (Both faces: the right lens is the left one mirrored, so its triangles wind the other way.)
    side: THREE.DoubleSide,
  });
  kit.owned.push(frameMat, lensMat);
  const thick = wireFrame ? 0.0009 : 0.0017;
  const group = new THREE.Group();
  group.name = "glasses";
  const add = (geometry: THREE.BufferGeometry, material: THREE.Material): void => {
    kit.owned.push(geometry);
    const m = new THREE.Mesh(geometry, material);
    m.name = "glasses";
    m.castShadow = material === frameMat;
    group.add(m);
  };
  const { w, h } = fit;
  fit.centre.forEach((c, i) => {
    const s = i === 0 ? 1 : -1;
    const ring = outline(style, w, h);
    // The lens wraps back a little toward its outer edge.
    const at = (u: number, v: number): THREE.Vector3 => new THREE.Vector3(c[0] + s * u, c[1] + v, c[2] - 0.004 * Math.max(0, u / w) ** 2);
    const points = ring.map(([u, v]) => at(u, v));
    add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(points, true), 96, thick, 6, true), frameMat);
    // The lens: a fan from its middle to its rim.
    const pos: number[] = [];
    const mid = at(0, 0);
    for (let k = 0; k < points.length; k++) {
      const a = points[k], b = points[(k + 1) % points.length];
      pos.push(mid.x, mid.y, mid.z, a.x, a.y, a.z, b.x, b.y, b.z);
    }
    const lens = new THREE.BufferGeometry();
    lens.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
    lens.computeVertexNormals();
    add(lens, lensMat);
    // The end piece from the rim out to the hinge, and the arm.
    const arm = fit.arms[i].map((p) => new THREE.Vector3(...p));
    const rimOut = at(w * 0.98, h * 0.45);
    add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([rimOut, ...arm]), 48, thick * 0.9, 6, false), frameMat);
  });
  // The bridge, over the nose.
  const innerL = new THREE.Vector3(fit.centre[0][0] - w * 0.92, fit.centre[0][1] + h * 0.3, fit.z);
  const innerR = new THREE.Vector3(fit.centre[1][0] + w * 0.92, fit.centre[1][1] + h * 0.3, fit.z);
  const top = new THREE.Vector3(0, fit.centre[0][1] + h * 0.42, Math.max(fit.z + 0.001, fit.bridgeZ));
  add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([innerL, top, innerR]), 16, thick, 6, false), frameMat);
  if (style === "aviator") {
    // A second, straight bar over the bridge.
    const a = new THREE.Vector3(innerL.x, fit.centre[0][1] + h * 0.72, fit.z), b = new THREE.Vector3(innerR.x, a.y, fit.z);
    add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([a, new THREE.Vector3(0, a.y + 0.0005, Math.max(fit.z + 0.001, fit.bridgeZ + 0.002)), b]), 16, thick * 0.9, 6, false), frameMat);
  }
  // Carried by the head bone: the pieces were made in the body frame, about the head joint.
  const joint = jointOf(ctx.person.human, "head");
  group.position.set(-joint[0], -joint[1], -joint[2]);
  ctx.bones[BONE.head].add(group);
  kit.added.push(group);
}
