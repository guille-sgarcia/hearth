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
import { HOUSE_SILVER, kitMetal, type MetalKit } from "./metal";
import type { V3, WearContext } from "./pin";

type Kit = MetalKit & { added: THREE.Object3D[] };

/**
 * How much of an arm shows: its points from the hinge back, up to where it first goes under the
 * hair (`covers`), which ends it there. Past that the hair hides it; drawn on, it ran over the
 * hair's surface to the ear, glasses pasted over a bob.
 */
export function visibleArm(points: THREE.Vector3[], covers: ((x: number, y: number, z: number) => boolean) | undefined): THREE.Vector3[] {
  if (!covers) return points;
  // (Never cut right at the hinge: a stub there reads as a broken frame.)
  for (let i = 3; i < points.length; i++) if (covers(points[i].x, points[i].y, points[i].z)) return points.slice(0, i + 1);
  return points;
}

/**
 * Where loose hair (a bob, long hair) lies over an arm's point: hair in the point itself, or out
 * beyond it across the side of the head, or under it toward the head (the arm would lie on the
 * hair's surface: a bob lies close at the temples, closer to the skin than the arm stands, and an
 * arm run on over it read from three-quarters as a stick poking out of the hair; a real one goes
 * under it there). Short and tied-back hair covers nothing: the arms run over it to the ears, as
 * real ones do.
 */
export function hairCovers(ctx: WearContext): ((x: number, y: number, z: number) => boolean) | undefined {
  const inside = ctx.hairInside;
  if (!inside || !ctx.hairLies) return undefined;
  return (x, y, z) => {
    const s = x < 0 ? -1 : 1;
    for (let t = -0.012; t <= 0.045; t += 0.0015) if (inside(x + s * t, y, z)) return true;
    return false;
  };
}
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
      // Aviator: a teardrop, its top nearly straight, deepest low and toward the nose. (A milder
      // sag read as the round frame with a bar over it.)
      u = w * c;
      // (Deeper below, its fullest low and a little out: a shallower sag read as a rounded
      // rectangle.)
      if (s < 0) {
        v = h * s * 1.55 * (1 - 0.12 * c * c);
        u -= w * 0.28 * -s * (1 - c) * 0.5;
      } else v = h * 0.92 * s ** 0.55;
    }
    out.push([u, v]);
  }
  return out;
}

/**
 * The lenses' size, place and depth for a person, and the arms' path; all in the body frame.
 *
 * The frame rests on the nose: the bridge lies on its skin, and the lenses stand just clear of the
 * skin behind their middle and lower part (the brow may come forward over the top rim, as it does
 * over real frames). `tilt` leans the lenses' lower edge in toward the cheeks (depth per metre up).
 * The arms run back along the side of the head, just off the skin, to the root of each ear where it
 * meets the head, and bend down behind it.
 */
export function glassesFit(person: Person, style: Style): { centre: [V3, V3]; w: number; h: number; z: number; bridgeZ: number; tilt: number; arms: [V3[], V3[]] } {
  const P = person.human.positions;
  const head = (v: number) => person.major[v] === BONE.head;
  const [eyeL] = person.eyes.centre;
  const ex = Math.abs(eyeL[0]), ey = eyeL[1] + 0.002, ez = eyeL[2];
  const w = Math.min(0.027, Math.max(0.018, ex - 0.0075)) * (style === "aviator" ? 1.06 : 1);
  const h = w * (style === "rect" ? 0.72 : 0.78);
  const tilt = 0.1;
  // In front of the lashes, and of the skin under the lenses' middle and lower part (cheeks, the
  // brow's underside, the nose's sides), the lens leaning in toward its foot.
  let z = ez + person.eyes.radius + 0.009;
  let nose = -Infinity;
  for (let v = 0; v < person.major.length; v++) {
    if (!head(v) || person.ear[v] > 0.3) continue;
    const x = Math.abs(P[v * 3]), y = P[v * 3 + 1], zz = P[v * 3 + 2];
    const dy = y - ey;
    // (Not the nose: the lenses sit either side of it, the bridge over it.)
    if (Math.abs(x - ex) < w * 0.85 && dy > -h * 0.9 && dy < h * 0.55 && x > 0.016) z = Math.max(z, zz + 0.0025 - tilt * dy);
    if (x < 0.006 && Math.abs(y - (ey + h * 0.3)) < 0.004) nose = Math.max(nose, zz);
  }
  // The bridge on the nose's skin. (Held to the lenses' depth, or 2.5 mm off the nose, it floated
  // a centimetre in front of a face with a strong brow.)
  const bridgeZ = Number.isFinite(nose) ? nose + 0.0016 : z;
  z = Math.max(z, bridgeZ - 0.002);
  // The head's side at a height and depth: the outermost skin within 6 mm (the ears left out).
  const sideAt = (s: number, y: number, zz: number): number => {
    // (Wider where a large ear's root covers the head's skin round the point.)
    for (const r of [0.006, 0.01, 0.016]) {
      let side = 0;
      for (let v = 0; v < person.major.length; v++) {
        if (!head(v) || person.ear[v] > 0.3 || P[v * 3] * s <= 0) continue;
        if (Math.abs(P[v * 3 + 1] - y) < r && Math.abs(P[v * 3 + 2] - zz) < r) side = Math.max(side, Math.abs(P[v * 3]));
      }
      if (side > 0) return side;
    }
    return 0;
  };
  const arms: V3[][] = [];
  for (const s of [1, -1]) {
    // The top of the ear, toward its front: the arm rests on the ear's root just under it, close to
    // the head. (Taken to the ear's top itself, it ended out on the rim, 2 cm off the head.)
    let top: V3 = [s * (ex + 0.05), ey + 0.005, ez - 0.07];
    let topY = -Infinity;
    for (let v = 0; v < person.major.length; v++) {
      if (person.ear[v] < 0.5 || P[v * 3] * s <= 0) continue;
      const score = P[v * 3 + 1] + 0.3 * P[v * 3 + 2];
      if (score > topY) {
        topY = score;
        top = [P[v * 3], P[v * 3 + 1], P[v * 3 + 2]];
      }
    }
    // (Out at least as far as the arm runs past the side of the head: set in from it, the arm
    // stepped out behind the hinge and read from the front as a curl beside the frame.)
    const hingeY = ey + h * 0.45, hingeZ = z - 0.004 - tilt * h * 0.45;
    const hinge: V3 = [s * Math.max(ex + w * 1.02, sideAt(s, hingeY, hingeZ - 0.006) + 0.0025), hingeY, hingeZ];
    const restY = top[1] - 0.003, restZ = top[2] - 0.003;
    const end: V3 = [s * (sideAt(s, restY, restZ) + 0.0022), restY, restZ];
    const path: V3[] = [];
    const steps = 8;
    for (let i = 0; i <= steps; i++) {
      const t = i / steps;
      const p: V3 = [hinge[0] + (end[0] - hinge[0]) * t, hinge[1] + (end[1] - hinge[1]) * t, hinge[2] + (end[2] - hinge[2]) * t];
      // The head's side at this height and depth, and a little clear of it.
      p[0] = s * Math.max(Math.abs(p[0]), sideAt(s, p[1], p[2]) + 0.0025);
      path.push(p);
    }
    // Behind the ear the arm bends down along the head, close to it and within what the ear
    // hides from the side: in front of the ear's back rim and not below its middle. (Bent a fixed
    // 16 mm back and 13 mm down, its tip stood out behind a small ear.)
    let back = Infinity, low = Infinity, high = -Infinity;
    for (let v = 0; v < person.major.length; v++) {
      if (person.ear[v] < 0.5 || P[v * 3] * s <= 0) continue;
      low = Math.min(low, P[v * 3 + 1]);
      high = Math.max(high, P[v * 3 + 1]);
    }
    for (let v = 0; v < person.major.length; v++)
      if (person.ear[v] >= 0.5 && P[v * 3] * s > 0 && P[v * 3 + 1] > (low + high) / 2) back = Math.min(back, P[v * 3 + 2]);
    const downY = Math.max(end[1] - 0.013, Number.isFinite(low) ? (low + high) / 2 + 0.004 : -Infinity);
    const downZ = Math.max(end[2] - 0.016, Number.isFinite(back) ? back + 0.004 : -Infinity);
    path.push([s * (sideAt(s, downY, downZ) + 0.0015), downY, downZ]);
    arms.push(path);
  }
  return { centre: [[ex, ey, z], [-ex, ey, z]], w, h, z, bridgeZ, tilt, arms: arms as [V3[], V3[]] };
}

export function buildGlasses(look: RenderLook, ctx: WearContext, kit: Kit): void {
  if (look.glasses === "none") return;
  const style = look.glasses;
  const fit = glassesFit(ctx.person, style);
  const wireFrame = style === "round" || style === "aviator";
  const frameMat: THREE.Material = wireFrame
    ? kitMetal(kit, look.glassesColor, HOUSE_SILVER)
    : new THREE.MeshPhysicalMaterial({ color: look.glassesColor || "#1f1d22", roughness: 0.38, metalness: 0, clearcoat: 0.9, clearcoatRoughness: 0.12 });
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
  if (!wireFrame) kit.owned.push(frameMat);
  kit.owned.push(lensMat);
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
    // The lens wraps back a little toward its outer edge, and leans in at its foot.
    const at = (u: number, v: number): THREE.Vector3 => new THREE.Vector3(c[0] + s * u, c[1] + v, c[2] - 0.004 * Math.max(0, u / w) ** 2 + fit.tilt * v);
    const points = ring.map(([u, v]) => at(u, v));
    add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(points, true), 120, thick, 8, true), frameMat);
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
    const along = visibleArm(new THREE.CatmullRomCurve3([rimOut, ...arm]).getSpacedPoints(48), hairCovers(ctx));
    add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(along), Math.max(8, along.length * 2), thick * 0.9, 8, false), frameMat);
  });
  // The bridge, from rim to rim over the nose, lying on it.
  const innerL = new THREE.Vector3(fit.centre[0][0] - w * 0.92, fit.centre[0][1] + h * 0.3, fit.z + fit.tilt * h * 0.3);
  const innerR = new THREE.Vector3(fit.centre[1][0] + w * 0.92, fit.centre[1][1] + h * 0.3, innerL.z);
  const top = new THREE.Vector3(0, fit.centre[0][1] + h * 0.42, fit.bridgeZ + thick * 0.5);
  add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([innerL, top, innerR]), 24, thick, 8, false), frameMat);
  if (style === "aviator") {
    // A second, straight bar over the bridge.
    const a = new THREE.Vector3(innerL.x, fit.centre[0][1] + h * 0.72, fit.z + fit.tilt * h * 0.72), b = new THREE.Vector3(innerR.x, a.y, a.z);
    add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([a, new THREE.Vector3(0, a.y + 0.0005, Math.max(a.z, fit.bridgeZ + 0.003)), b]), 24, thick * 0.9, 8, false), frameMat);
  }
  // Carried by the head bone: the pieces were made in the body frame, about the head joint.
  const joint = jointOf(ctx.person.human, "head");
  group.position.set(-joint[0], -joint[1], -joint[2]);
  ctx.bones[BONE.head].add(group);
  kit.added.push(group);
}
