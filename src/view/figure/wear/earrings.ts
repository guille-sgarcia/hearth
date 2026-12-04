/**
 * Earrings, each ear on its own: at the lobe a stud, a hoop, a drop, a huggie or a fine chain;
 * higher up the ear a helix ring, a cuff or a tragus stud. Each is placed on the ear as sculpted:
 * the lobe's piercing is found some 5 mm above the lobe's lowest point, halfway through its
 * thickness, and the upper pieces on the ear's own rim and tragus, so they follow the ear's size,
 * height, angle and lobe sliders.
 *
 * A hoop, a drop and a chain hang from the piercing on a pendulum (hang.ts): down along the
 * world's gravity whatever the head does, swinging a little as it moves, and never in through the
 * jaw or the neck. Studs, huggies and the upper pieces sit tight and go with the ear.
 */
import * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { makeHanger, type Hanger } from "./hang";
import { chainLinks, dome, mergeGeometries, ring, stud, teardrop } from "./mesh";
import { HOUSE_GOLD, HOUSE_SILVER, kitMetal, kitStone, type MetalKit } from "./metal";
import { landmarkCentre, pinToHead, pinVertex, type Pin, type V3, type WearContext } from "./pin";

type EarItem = RenderLook["earL"];
type UpperItem = RenderLook["earUpL"];

/**
 * What each ear wears at the lobe, and in what metal. The v1 `earrings` key (both ears the same,
 * in the house gold) still draws when neither side is set, so a look from before sides existed
 * looks as it did.
 */
export function lobeItems(look: RenderLook): { item: EarItem; color: string }[] {
  const v1: EarItem = look.earrings === "studs" ? "stud" : look.earrings === "hoops" ? "hoop" : "none";
  if (look.earL === "none" && look.earR === "none") return [{ item: v1, color: HOUSE_GOLD }, { item: v1, color: HOUSE_GOLD }];
  return [{ item: look.earL, color: look.earLColor }, { item: look.earR, color: look.earRColor }];
}

type Kit = MetalKit & { added: THREE.Object3D[]; hangers: Hanger[] };

function mesh(kit: Kit, geometry: THREE.BufferGeometry, material: THREE.Material | THREE.Material[]): THREE.Mesh {
  kit.owned.push(geometry);
  const m = new THREE.Mesh(geometry, material);
  m.name = "earring";
  // (Millimetre pieces cast no shadow worth a draw in the shadow pass.)
  m.castShadow = false;
  return m;
}

const v3 = (a: V3): THREE.Vector3 => new THREE.Vector3(a[0], a[1], a[2]);

/** Lay a mesh made in its XY plane so its +X runs along `x` and its +Y along `y` (made square to x). */
function lay(m: THREE.Object3D, x: THREE.Vector3, y: THREE.Vector3): void {
  const u = x.clone().normalize();
  const w = y.clone().addScaledVector(u, -y.dot(u)).normalize();
  m.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(u, w, new THREE.Vector3().crossVectors(u, w)));
}

/** The ear's vertices on one side (rest frame), as much ear as `least`. */
function earVerts(ctx: WearContext, side: 1 | -1, least: number): number[] {
  const { person } = ctx;
  const P = person.human.positions;
  const out: number[] = [];
  for (let v = 0; v < person.ear.length; v++) if (person.ear[v] >= least && Math.sign(P[v * 3]) === side) out.push(v);
  return out;
}

/** How far above the lobe's lowest point it is pierced, on an ear of average height (5.5 cm). */
export const LOBE_HOLE = 0.0065;

/** Where a lobe is pierced: the hole's middle, the outer face's point and normal, and the lobe's lowest point. */
export type LobeSpot = {
  hole: V3;
  face: V3;
  normal: V3;
  bottom: number;
  v: number;
  /** The lobe's edge straight under the hole (its height): the lowest point near the landmark can lie further back or forward. */
  edge: number;
  /** How thick the lobe is through, at the hole. */
  thick: number;
};

export function lobeSpot(ctx: WearContext, side: 1 | -1): LobeSpot {
  const { person } = ctx;
  const P = person.human.positions, N = person.human.normals;
  const c = landmarkCentre(person, side === 1 ? "earLobeL" : "earLobeR");
  const ear = earVerts(ctx, side, 0.5);
  // The lobe's lowest point, near the landmark, and the ear's top.
  let bottom = c[1], top = c[1];
  for (const v of ear) {
    top = Math.max(top, P[v * 3 + 1]);
    if (Math.abs(P[v * 3 + 2] - c[2]) < 0.012 && Math.abs(Math.abs(P[v * 3]) - Math.abs(c[0])) < 0.012 && P[v * 3 + 1] < bottom) bottom = P[v * 3 + 1];
  }
  // (Pierced about an eighth of the ear's height above the lobe's edge, some 6.5 mm, as a lobe is.
  // Held to the landmark's middle, which sits low in the lobe, the hole came out 2 mm above the
  // edge, and a stud sat on the lobe's rim while a hoop or a drop's wire read as hooked under it.)
  // Scales with the ear, but a piercer keeps the hole within reach of the edge on a big lobe too.
  const y = bottom + LOBE_HOLE * Math.min(1.15, Math.max(0.8, (top - bottom) / 0.055));
  let outer = -Infinity, inner = Infinity, z = 0, n = 0, best = -1;
  const normal: V3 = [0, 0, 0];
  for (const v of ear) {
    if (Math.abs(P[v * 3 + 1] - y) > 0.0025 || Math.abs(P[v * 3 + 2] - c[2]) > 0.006) continue;
    const ax = Math.abs(P[v * 3]);
    if (ax > outer) {
      outer = ax;
      best = v;
    }
    inner = Math.min(inner, ax);
    z += P[v * 3 + 2];
    n++;
  }
  if (n === 0 || best < 0) {
    const v = person.human.asset.landmarks[side === 1 ? "earLobeL" : "earLobeR"][0];
    return { hole: c, face: c, normal: [side, 0, 0], bottom, v, edge: bottom, thick: 0.003 };
  }
  // (Toward the landmark's own depth: the band's mean alone leaned to the lobe's back edge.)
  z = (z / n + c[2]) / 2;
  // The outer face's normal: the outermost few vertices' normals, kept facing out.
  for (const v of ear) {
    if (Math.abs(P[v * 3 + 1] - y) > 0.003 || Math.abs(P[v * 3 + 2] - z) > 0.005 || Math.abs(P[v * 3]) < outer - 0.0015) continue;
    for (let a = 0; a < 3; a++) normal[a] += N[v * 3 + a];
  }
  // (Across the lobe only: the outermost vertices near the hole are partly on the lobe's lower
  // curve, and their normal pointed down enough to lay a stud flat under the lobe.)
  const nn = v3(normal).setY(0);
  if (nn.lengthSq() < 1e-8) nn.set(side, 0, 0);
  nn.normalize();
  if (nn.x * side < 0.6) nn.lerp(new THREE.Vector3(side, 0, 0), 0.6).normalize();
  // (A lobe is thin: the hole is halfway through it, a little in from its outer face.)
  const mid = Math.max(inner, outer - 0.003);
  const hole: V3 = [side * (outer + mid) / 2, y, z];
  // The edge under the hole: the lowest of the lobe within a couple of millimetres of it, front to back and through.
  let edge = y;
  for (const v of ear) {
    if (Math.abs(P[v * 3 + 2] - z) > 0.0025 || Math.abs(P[v * 3]) < inner - 0.002 || Math.abs(P[v * 3]) > outer + 0.002) continue;
    if (P[v * 3 + 1] < edge && P[v * 3 + 1] > bottom - 0.004) edge = P[v * 3 + 1];
  }
  return { hole, face: [side * outer, y, z], normal: [nn.x, nn.y, nn.z], bottom, v: best, edge, thick: Math.max(0.0015, Math.min(0.006, outer - inner)) };
}

/** One lobe piece, made about the hole; `hanging` is the part that swings, if any. */
function lobePiece(kit: Kit, item: EarItem, color: string, side: 1 | -1, spot: LobeSpot): { still: THREE.Group; hanging: THREE.Group | null; length: number } | null {
  if (item === "none") return null;
  const gold = kitMetal(kit, color);
  const still = new THREE.Group();
  still.name = "earring";
  const normal = v3(spot.normal);
  // Where the outer face is, from the hole.
  const face = v3(spot.face).sub(v3(spot.hole));
  const onFace = (m: THREE.Object3D, lift = 0): void => {
    m.position.copy(face).addScaledVector(normal, lift);
    m.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, 1), normal);
  };
  if (item === "stud") {
    // A polished dome on the lobe's face, a little stone set in it (one mesh in two materials).
    const gem = kitStone(kit, color);
    const setting = dome(0.0026, 0.0011), top = dome(0.0017, 0.0011).translate(0, 0, 0.0007);
    const s = mesh(kit, mergeGeometries([setting, top], true), [gold, gem]);
    setting.dispose();
    top.dispose();
    onFace(s, 0.0002);
    still.add(s);
    return { still, hanging: null, length: 0 };
  }
  if (item === "huggie") {
    // A slim ring through the hole, hugging the lobe's lower edge: the lobe fills the top of the
    // ring and its foot lies just under the edge. Rigid against the lobe: it does not swing.
    // (Hung from the hole a radius down it sat under the lobe as a loose C, neck inside it.)
    // (Measured to the lowest point near the landmark, which lies off to the back of the lobe, the
    // ring's foot hung a few millimetres under the edge below the hole: a C floating under the lobe.)
    // (Sized to the lobe: a little wider than the lobe is thick, so it wraps the lobe's rounded edge
    // closely, the band showing on the outer face, round under the edge and up the back. Sized to the
    // hole's height over the edge instead, it was twice as wide as the lobe, and the half of it standing
    // out from the lobe's face read as a loose C hung under the ear.)
    const wire = 0.0008;
    const r = Math.min(0.0032, Math.max(0.0019, 0.5 * spot.thick + wire + 0.0003));
    const h = mesh(kit, ring(r, wire), gold);
    // Its middle in the middle of the lobe's thickness (the hole lies a little out from it), its top arc
    // inside the lobe, its foot round the edge, close under it.
    const middle = Math.min(0, -(spot.thick / 2 - Math.abs(spot.face[0] - spot.hole[0])));
    h.position.set(side * middle, spot.edge - spot.hole[1] + r - wire, 0);
    // (Its plane through the lobe, as the wire goes through the hole: turned off it, the side of the
    // ring stood out of the lobe's face as an open loop.)
    h.quaternion.setFromUnitVectors(new THREE.Vector3(1, 0, 0), new THREE.Vector3(normal.x * side, 0, normal.z * side).normalize());
    still.add(h);
    return { still, hanging: null, length: 0 };
  }
  const hanging = new THREE.Group();
  hanging.name = "earring";
  let length = 0;
  if (item === "hoop") {
    // A round hoop through the hole, turned a little from the face so it reads as a ring from the
    // front and from the side.
    const r = 0.0088;
    const h = mesh(kit, ring(r, 0.00085), gold);
    // (Its top through the hole, inside the lobe.)
    h.position.set(0, -r + 0.0007, 0);
    h.rotation.y = side * 0.55;
    hanging.add(h);
    length = 2 * r;
  } else if (item === "drop") {
    // A closed wire through the lobe (its top arc in the hole, in at the front and out behind), a
    // bead, and a smooth stone below. (A hook turned front to back under the hole showed no wire
    // going into the ear: the stone floated before the jaw.)
    const r = 0.0021;
    const hook = mesh(kit, ring(r, 0.00036), gold);
    hook.rotation.y = side * 0.3;
    hook.position.set(0, -r + 0.0006, 0);
    const bead = mesh(kit, stud(0.0011), gold);
    bead.position.set(0, -2 * r - 0.0002, 0);
    const gem = kitStone(kit, color);
    const d = mesh(kit, teardrop(0.0092), gem);
    d.position.set(0, -2 * r - 0.0009, 0);
    // A thin setting round the stone's shoulder.
    const cap = mesh(kit, ring(0.0016, 0.00035), gold);
    cap.rotation.x = Math.PI / 2;
    cap.position.set(0, -2 * r - 0.0022, 0);
    hanging.add(hook, bead, d, cap);
    length = 0.016;
  } else if (item === "chain") {
    // A fine chain from a small stud, a bar of metal at its end.
    const s = mesh(kit, dome(0.0016, 0.0009), gold);
    onFace(s, 0.0001);
    still.add(s);
    const c = mesh(kit, chainLinks(0.024), gold);
    const bar = mesh(kit, new THREE.CylinderGeometry(0.0006, 0.0006, 0.007, 8), gold);
    bar.position.set(0, -0.0275, 0);
    const end = mesh(kit, stud(0.0009), gold);
    end.position.set(0, -0.0312, 0);
    hanging.add(c, bar, end);
    length = 0.031;
  }
  return { still, hanging, length };
}

/** A point on the ear's rim: the rim's middle at its edge, which way is out over the edge (in the ear's plane), and how thick the rim is there. */
export type RimSpot = { at: V3; out: V3; thick: number; v: number };

/** The ear's rim points and tragus on one side, from the ear's own vertices. */
export function earPoints(ctx: WearContext, side: 1 | -1): { helix: RimSpot; cuff: RimSpot; tragus: Pin } | null {
  const { person } = ctx;
  const P = person.human.positions;
  const lobe = landmarkCentre(person, side === 1 ? "earLobeL" : "earLobeR");
  const ear = earVerts(ctx, side, 0.95);
  if (ear.length < 10) return null;
  let top = -Infinity, front = -Infinity;
  const mid = [0, 0];
  for (const v of ear) {
    top = Math.max(top, P[v * 3 + 1]);
    front = Math.max(front, P[v * 3 + 2]);
    mid[0] += P[v * 3 + 1] / ear.length;
    mid[1] += P[v * 3 + 2] / ear.length;
  }
  const tall = top - lobe[1];
  // The rim stands out from the head: its edge is among the ear's outermost skin there. (The skin
  // furthest back was the back of the ear where it meets the head, and a cuff put there stood out
  // behind the rim in the air.)
  const upper = ear.filter((v) => P[v * 3 + 1] > lobe[1] + tall * 0.72);
  const band = ear.filter((v) => Math.abs(P[v * 3 + 1] - (lobe[1] + tall * 0.5)) < 0.004);
  const outermost = (list: number[]) => list.reduce((m, v) => Math.max(m, Math.abs(P[v * 3])), 0);
  const upperOut = outermost(upper), bandOut = outermost(band);
  let helix = -1, cuff = -1, helixScore = -Infinity;
  for (const v of upper) {
    const y = P[v * 3 + 1], z = P[v * 3 + 2];
    // The helix: the rim's edge at the ear's upper back, furthest from its middle that way.
    const score = (y - mid[0]) * 0.6 + (mid[1] - z) * 0.8;
    if (Math.abs(P[v * 3]) > upperOut - 0.006 && score > helixScore) {
      helixScore = score;
      helix = v;
    }
  }
  // The cuff: the back edge of the rim, halfway up.
  for (const v of band) if (Math.abs(P[v * 3]) > bandOut - 0.0035 && (cuff < 0 || P[v * 3 + 2] < P[cuff * 3 + 2])) cuff = v;
  // The tragus: the small flap in front of the ear's hollow (the concha), level with it. The hollow
  // is the deepest skin of the ear's front half at about a third of its height; the flap is the
  // skin standing out most just in front of it, behind the ear's front junction with the cheek.
  // (Taken lower, at a fifth of the ear's height, the stud sat at the notch under the flap, or on
  // the cheek in front of it.)
  let concha = -1;
  for (const v of ear) {
    const y = P[v * 3 + 1], z = P[v * 3 + 2];
    if (y < lobe[1] + tall * 0.25 || y > lobe[1] + tall * 0.55 || z < mid[1]) continue;
    if (concha < 0 || Math.abs(P[v * 3]) < Math.abs(P[concha * 3])) concha = v;
  }
  let tragus = -1;
  if (concha >= 0) {
    // In front of the hollow the skin rises steeply (the flap's back) to a plateau running on to
    // the cheek; the flap is at the top of the rise, not out on the plateau (there it sat on the
    // skin in front of the ear).
    const cy = P[concha * 3 + 1], cz = P[concha * 3 + 2], cx = Math.abs(P[concha * 3]);
    const near = ear.filter((v) => Math.abs(P[v * 3 + 1] - cy) < 0.004 && P[v * 3 + 2] > cz + 0.001 && P[v * 3 + 2] < Math.min(cz + 0.012, front - 0.001));
    let plateau = cx;
    for (const v of near) plateau = Math.max(plateau, Math.abs(P[v * 3]));
    const rise = cx + 0.75 * (plateau - cx);
    for (const v of near) if (Math.abs(P[v * 3]) >= rise && (tragus < 0 || P[v * 3 + 2] < P[tragus * 3 + 2])) tragus = v;
  }
  if (helix < 0 || cuff < 0 || tragus < 0) return null;
  const rim = (v: number): RimSpot => {
    const y = P[v * 3 + 1], z = P[v * 3 + 2];
    // Out over the edge: from the ear's middle to the edge, in the ear's plane.
    const out = new THREE.Vector3(0, y - mid[0], z - mid[1]).normalize();
    // The rim's thickness there: the ear's skin within 1.5 mm of the edge, front face to back face.
    // (Only the rim's own skin, within 4 mm of the edge's vertex across: on some ears the root of
    // the ear against the head lies just behind the edge, and counting it put the cuff in the air.)
    let lo = Infinity, hi = -Infinity;
    const x = Math.abs(P[v * 3]);
    for (const u of ear) {
      if (Math.hypot(P[u * 3 + 1] - y, P[u * 3 + 2] - z) > 0.0015 || Math.abs(Math.abs(P[u * 3]) - x) > 0.004) continue;
      lo = Math.min(lo, Math.abs(P[u * 3]));
      hi = Math.max(hi, Math.abs(P[u * 3]));
    }
    const thick = Math.min(0.0034, Math.max(0.0015, hi - lo));
    return { at: [(side * (lo + hi)) / 2, y, z], out: [out.x, out.y, out.z], thick, v };
  };
  // (Facing out of the ear and a little forward, as the flap does.)
  const t = pinVertex(person, tragus);
  const n = v3(t.normal).add(new THREE.Vector3(side * 0.8, 0, 0.35)).normalize();
  return { helix: rim(helix), cuff: rim(cuff), tragus: { ...t, normal: [n.x, n.y, n.z] } };
}

/**
 * A cuff's band about the rim's middle at `spot` (its frame: the pin's place is the origin): a
 * path from 3.5 mm in on the rim's outer face, round its edge, to 2 mm in on its inner face, each
 * point lying 0.5 mm off the ear's skin there, swept with a flat section.
 */
export function cuffBand(ctx: WearContext, side: 1 | -1, spot: RimSpot): THREE.BufferGeometry {
  const P = ctx.person.human.positions;
  const ear = earVerts(ctx, side, 0.9);
  const at = v3(spot.at);
  // The ear's own frame there: its outer face's normal (the ear stands off the head at an angle,
  // so this is not straight out to the side), the way out over the rim's edge in the ear's plane,
  // and the way along the rim.
  const centre = new THREE.Vector3();
  for (const v of ear) centre.add(new THREE.Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]));
  centre.divideScalar(Math.max(1, ear.length));
  // (The plane the ear's skin lies nearest, x = a y + b z + c, by least squares: the normals at
  // the rim's edge turn round its curl and averaged pointed backward.)
  let syy = 0, syz = 0, szz = 0, sxy = 0, sxz = 0;
  for (const v of ear) {
    const x = P[v * 3] - centre.x, y = P[v * 3 + 1] - centre.y, z = P[v * 3 + 2] - centre.z;
    syy += y * y;
    syz += y * z;
    szz += z * z;
    sxy += x * y;
    sxz += x * z;
  }
  const det = syy * szz - syz * syz;
  const fa = det > 1e-12 ? (sxy * szz - sxz * syz) / det : 0, fb = det > 1e-12 ? (sxz * syy - sxy * syz) / det : 0;
  const face = new THREE.Vector3(1, -fa, -fb).normalize().multiplyScalar(side);
  const out = at.clone().sub(centre);
  out.addScaledVector(face, -out.dot(face)).normalize();
  const along = new THREE.Vector3().crossVectors(face, out).normalize();
  // The ear's skin in a thin slice across the rim, by how far out over the edge and how far off the face.
  const slice: [number, number][] = [];
  for (const v of ear) {
    const p = new THREE.Vector3(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]).sub(at);
    if (Math.abs(p.dot(along)) < 0.0014) slice.push([p.dot(out), p.dot(face)]);
  }
  let edge = 0;
  for (const [o] of slice) edge = Math.max(edge, o);
  /** The outer (1) or inner (-1) face's offset `depth` in from the edge, or null. */
  const faceAt = (depth: number, side2: 1 | -1): number | null => {
    let best: number | null = null;
    for (const [o, f] of slice) if (Math.abs(o - (edge - depth)) < 0.0009 && (best === null || (side2 === 1 ? f > best : f < best))) best = f;
    return best;
  };
  const lift = 0.0005 + 0.0004;
  const point = (o: number, f: number): THREE.Vector3 => at.clone().addScaledVector(out, o).addScaledVector(face, f);
  const path: THREE.Vector3[] = [];
  const outer0 = faceAt(0.0012, 1) ?? spot.thick / 2, inner0 = faceAt(0.0012, -1) ?? -spot.thick / 2;
  // (About the middle of the rim's rounded edge, half its thickness in from the edge: about a
  // point nearer the edge the band stood a couple of millimetres out past the rim.)
  const half = Math.max(0.0007, (outer0 - inner0) / 2);
  let lastOuter = outer0;
  const legOut: THREE.Vector3[] = [];
  for (let d = half + 0.0006; d <= 0.004; d += 0.0006) {
    // (Following the face, but never far off the rim's own: past the rim's fold the skin falls
    // away into the ear's hollow, or round behind it to the head.)
    lastOuter = Math.min(outer0 + 0.0015, Math.max(outer0 - 0.0015, faceAt(d, 1) ?? lastOuter));
    legOut.push(point(edge - d, lastOuter + lift));
  }
  path.push(...legOut.reverse());
  // Round the edge: a half circle from the outer face to the inner, about their middle.
  const mid = (outer0 + inner0) / 2, r = half + lift;
  const base = edge - half;
  for (let k = 1; k < 8; k++) {
    const a = (Math.PI * k) / 8;
    path.push(point(base + Math.sin(a) * r, mid + Math.cos(a) * r));
  }
  let lastInner = inner0;
  for (let d = half + 0.0006; d <= half + 0.0018; d += 0.0006) {
    lastInner = Math.min(inner0 + 0.0015, Math.max(inner0 - 0.0015, faceAt(d, -1) ?? lastInner));
    path.push(point(edge - d, lastInner - lift));
  }
  const curve = new THREE.CatmullRomCurve3(path, false, "centripetal");
  const segs = 40, around = 12, wide = 0.00075, thin = 0.0004;
  const pos: number[] = [], nor: number[] = [], idx: number[] = [];
  const t = new THREE.Vector3(), n = new THREE.Vector3(), p = new THREE.Vector3();
  for (let i = 0; i <= segs; i++) {
    curve.getPointAt(i / segs, p);
    curve.getTangentAt(i / segs, t);
    n.crossVectors(along, t).normalize();
    for (let j = 0; j < around; j++) {
      const a = (2 * Math.PI * j) / around;
      const c = Math.cos(a), sn = Math.sin(a);
      pos.push(p.x - at.x + along.x * c * wide + n.x * sn * thin, p.y - at.y + along.y * c * wide + n.y * sn * thin, p.z - at.z + along.z * c * wide + n.z * sn * thin);
      const nn = new THREE.Vector3().addScaledVector(along, c / wide).addScaledVector(n, sn / thin).normalize();
      nor.push(nn.x, nn.y, nn.z);
    }
  }
  for (let i = 0; i < segs; i++)
    for (let j = 0; j < around; j++) {
      const a = i * around + j, b = i * around + ((j + 1) % around), c = a + around, d = b + around;
      idx.push(a, c, b, b, c, d);
    }
  // (The two ends closed with a cap each.)
  for (const [ring0, flip] of [[0, true], [segs, false]] as const) {
    const centre = pos.length / 3;
    curve.getPointAt(ring0 / segs, p);
    curve.getTangentAt(ring0 / segs, t);
    pos.push(p.x - at.x, p.y - at.y, p.z - at.z);
    nor.push(flip ? -t.x : t.x, flip ? -t.y : t.y, flip ? -t.z : t.z);
    for (let j = 0; j < around; j++) {
      const a = ring0 * around + j, b = ring0 * around + ((j + 1) % around);
      if (flip) idx.push(centre, b, a);
      else idx.push(centre, a, b);
    }
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
  g.setAttribute("normal", new THREE.Float32BufferAttribute(nor, 3));
  g.setIndex(idx);
  return g;
}

function upperPiece(kit: Kit, ctx: WearContext, item: UpperItem, color: string, side: 1 | -1, rim: NonNullable<ReturnType<typeof earPoints>>): { piece: THREE.Group; pin: Pin } | null {
  if (item === "none") return null;
  const silver = kitMetal(kit, color, HOUSE_SILVER);
  const g = new THREE.Group();
  g.name = "earring";
  const across = new THREE.Vector3(side, 0, 0);
  if (item === "helix" || item === "cuff") {
    const spot = item === "helix" ? rim.helix : rim.cuff;
    const out = v3(spot.out);
    // Both stand in the plane across the rim (out over its edge, and through its thickness), so
    // half of each is in front of the rim and half behind it.
    const wire = 0.0006;
    let m: THREE.Mesh;
    if (item === "helix") {
      // A small ring through the rim a couple of millimetres in from its edge, round the edge and back.
      const r = 0.0029;
      m = mesh(kit, ring(r, wire), silver);
      lay(m, out, across);
      m.position.copy(out).multiplyScalar(r - 0.0024);
    } else {
      // A band clasping the rim: over its edge and down both its faces, further down the outer
      // face (what is seen from the side) than the inner. Flat, as a cuff is (1.5 mm wide, 0.8 mm
      // thick), each point on the ear's own skin there. (A C round the rim's thickness alone showed
      // from the side as a grey stub past the rim's edge, and from behind as a bar.)
      m = mesh(kit, cuffBand(ctx, side, spot), silver);
    }
    g.add(m);
    // (Pinned at the edge's vertex, placed at the rim's middle there.)
    return { piece: g, pin: { ...pinVertex(ctx.person, spot.v), at: spot.at } };
  }
  // The tragus: a small stud on the flap, facing out.
  const pin = rim.tragus;
  const s = mesh(kit, dome(0.0016, 0.0009), silver);
  s.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, 1), v3(pin.normal).normalize());
  s.position.copy(v3(pin.normal)).multiplyScalar(0.0002);
  g.add(s);
  return { piece: g, pin };
}

export function buildEarrings(look: RenderLook, ctx: WearContext, kit: Kit): void {
  const lobes = lobeItems(look);
  for (const [k, side] of [[0, 1], [1, -1]] as const) {
    if (lobes[k].item === "none") continue;
    const spot = lobeSpot(ctx, side);
    const piece = lobePiece(kit, lobes[k].item, lobes[k].color, side, spot);
    if (!piece) continue;
    const pin: Pin = { ...pinVertex(ctx.person, spot.v), at: spot.hole };
    pinToHead(ctx, piece.still, pin);
    kit.added.push(piece.still);
    if (piece.hanging) {
      const pivot = new THREE.Group();
      pivot.name = "earring";
      pivot.add(piece.hanging);
      pinToHead(ctx, pivot, pin);
      kit.added.push(pivot);
      // (Kept from swinging in through the jaw or the neck: never far past straight down toward the head.)
      kit.hangers.push(makeHanger(pivot, piece.length, new THREE.Vector3(side, 0, 0), -0.2));
    }
  }
  for (const [item, side] of [[look.earUpL, 1], [look.earUpR, -1]] as const) {
    if (item === "none") continue;
    const rim = earPoints(ctx, side);
    if (!rim) continue;
    const made = upperPiece(kit, ctx, item, look.earUpColor, side, rim);
    if (!made) continue;
    pinToHead(ctx, made.piece, made.pin);
    kit.added.push(made.piece);
  }
}

/** Where each ear piece sits, rest frame (for tests): the lobes' holes, then the upper-ear pins worn. */
export function earAnchors(look: RenderLook, ctx: WearContext): V3[] {
  const out: V3[] = [];
  const lobes = lobeItems(look);
  if (lobes[0].item !== "none") out.push(lobeSpot(ctx, 1).hole);
  if (lobes[1].item !== "none") out.push(lobeSpot(ctx, -1).hole);
  for (const [item, side] of [[look.earUpL, 1], [look.earUpR, -1]] as const) {
    const rim = item === "none" ? null : earPoints(ctx, side);
    if (rim) out.push(item === "helix" ? rim.helix.at : item === "cuff" ? rim.cuff.at : rim.tragus.at);
  }
  return out;
}
