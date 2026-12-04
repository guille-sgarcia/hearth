/**
 * Face piercings: nose studs and rings on either wing, a septum ring, brow bars or rings, and a
 * lip stud, ring or side stud. Each is pinned to the skin near points worked out from the baked
 * landmarks (eyes, lips, nose tip), so it follows the face's sliders, and it rides the face's
 * moves (the jaw opening carries a lip ring with the lower lip).
 */
import * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { barbell, dome, ring } from "./mesh";
import { HOUSE_SILVER, kitMetal, type MetalKit } from "./metal";
import { BONE } from "../body";
import { lipRings } from "../headplan";
import { facing, landmarkCentre, pinFront, pinNear, pinToHead, throughSkin, type Pin, type V3, type WearContext } from "./pin";

type Kit = MetalKit & { added: THREE.Object3D[] };
type Spot = "noseL" | "noseR" | "septum" | "browL" | "browR" | "lip" | "lipSide" | "lipRing";

/** The face's reference points for one person (rest frame). */
export function facePoints(ctx: WearContext): { eye: V3; tip: V3; lipLow: V3; lipTop: V3; mouth: V3 } {
  const { person } = ctx;
  const P = person.human.positions;
  const eye = person.eyes.centre[0] as V3;
  const mouth = landmarkCentre(person, "lipLoop");
  // The nose tip: the most forward skin on the midline between the eyes and the mouth.
  let tip: V3 = [0, (eye[1] + mouth[1]) / 2, eye[2] + 0.03];
  for (let v = 0; v < person.major.length; v++) {
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    if (Math.abs(x) < 0.006 && y < eye[1] - 0.01 && y > mouth[1] + 0.012 && z > tip[2]) tip = [x, y, z];
  }
  // The lower lip's lowest point on the midline.
  const lips = person.human.asset.landmarks.lipLoop;
  let lipLow: V3 = mouth, lipTop: V3 = mouth;
  for (let i = 0; i < lips.length; i++) {
    const v = lips[i];
    if (Math.abs(P[v * 3]) < 0.008 && P[v * 3 + 1] < lipLow[1]) lipLow = [P[v * 3], P[v * 3 + 1], P[v * 3 + 2]];
    if (Math.abs(P[v * 3]) < 0.008 && P[v * 3 + 1] > lipTop[1]) lipTop = [P[v * 3], P[v * 3 + 1], P[v * 3 + 2]];
  }
  return { eye, tip, lipLow, lipTop, mouth };
}

/** How far out the mouth's corners are (the mean of both, rest frame). */
function lipCorner(ctx: WearContext): number {
  const P = ctx.person.human.positions;
  const corners = ctx.person.human.asset.landmarks.mouthCorners;
  let sum = 0;
  for (let i = 0; i < corners.length; i++) sum += Math.abs(P[corners[i] * 3]);
  return corners.length ? sum / corners.length : 0.022;
}

/**
 * The lower edge of the lips' red across from `x` (rest frame): the ring of the mesh round the
 * mouth where the red is painted to (headplan.ts draws the lips on the same rings), its lower half.
 * (The lip landmark is the line between the lips, inside the red: measured from it a side stud sat
 * on the red.)
 */
export function lipEdgeAt(ctx: WearContext, x: number): number {
  const { person } = ctx;
  const P = person.human.positions;
  const rings = lipRings(person.human.asset);
  const half = lipCorner(ctx);
  const mouth = landmarkCentre(person, "lipLoop");
  // The line between the lips: the ring whose middle stretch spans the least height.
  let seam = 6, spread = Infinity;
  for (let k = 3; k <= 12; k++) {
    let lo = Infinity, hi = -Infinity;
    for (let v = 0; v < rings.length; v++)
      if (rings[v] === k && Math.abs(P[v * 3]) < half * 0.25) {
        lo = Math.min(lo, P[v * 3 + 1]);
        hi = Math.max(hi, P[v * 3 + 1]);
      }
    if (hi > lo && hi - lo < spread) [spread, seam] = [hi - lo, k];
  }
  const red = seam + (person.look.frame === "feminine" ? 8 : 6);
  // Of that ring's lower half, the two vertices either side of x, read off between them.
  let l: [number, number] | null = null, r: [number, number] | null = null;
  for (let v = 0; v < rings.length; v++) {
    if (rings[v] !== red || P[v * 3 + 1] > mouth[1]) continue;
    const vx = P[v * 3], vy = P[v * 3 + 1];
    if (vx <= x && (!l || vx > l[0])) l = [vx, vy];
    if (vx >= x && (!r || vx < r[0])) r = [vx, vy];
  }
  if (!l && !r) return mouth[1] - 0.008;
  if (!l || !r) return (l ?? r)![1];
  return r[0] - l[0] < 1e-6 ? l[1] : l[1] + ((x - l[0]) / (r[0] - l[0])) * (r[1] - l[1]);
}

/**
 * A nose wing's piercing: on the wing at its widest, some 4 mm above the nostril's rim, and the
 * wing's outward normal there (kept mostly to the side: the wing's front faces forward, and a ring
 * stood in the plane of a forward normal lay flat on the wing like a sticker).
 */
export function wingSpot(ctx: WearContext, s: 1 | -1): Pin {
  const { person } = ctx;
  const P = person.human.positions, N = person.human.normals;
  const f = facePoints(ctx);
  // The wing's foot: the underside of the nose (skin facing down, under the tip and within 15 mm
  // of it), at its outermost. That is how wide the wings are, on every nose. (A fixed 12.5 mm out
  // put the stud on the crease against the cheek of a narrow nose.)
  let foot = -1;
  for (let v = 0; v < person.major.length; v++) {
    const x = P[v * 3] * s, y = P[v * 3 + 1], z = P[v * 3 + 2];
    if (person.major[v] !== BONE.head || x < 0.003 || x > 0.024 || z < f.tip[2] - 0.025 || y > f.tip[1] || y < f.tip[1] - 0.015 || N[v * 3 + 1] > -0.3) continue;
    if (foot < 0 || x > P[foot * 3] * s) foot = v;
  }
  const footX = foot < 0 ? 0.012 : P[foot * 3] * s, footY = foot < 0 ? f.tip[1] - 0.004 : P[foot * 3 + 1];
  // On the wing's side a little in from its widest, 4 mm above its foot.
  const widest = pinFront(person, s * Math.max(0.006, footX - 0.0012), footY + 0.004, (v) => N[v * 3] * s > 0.3, 0.001);
  const pin = widest;
  const n = new THREE.Vector3(pin.normal[0], 0, pin.normal[2]);
  if (n.lengthSq() < 1e-8) n.set(s, 0, 0);
  n.normalize();
  if (n.x * s < 0.75) n.set(s * 0.75, 0, Math.sign(n.z || 1) * Math.sqrt(1 - 0.5625));
  return { ...pin, normal: [n.x, n.y, n.z] };
}

/** Where each spot is pinned. */
export function piercingPin(ctx: WearContext, spot: Spot, side: 1 | -1 = 1): Pin {
  const { person } = ctx;
  const N = person.human.normals;
  const f = facePoints(ctx);
  switch (spot) {
    case "noseL":
    case "noseR":
      return wingSpot(ctx, spot === "noseL" ? 1 : -1);
    case "septum": {
      // The base of the columella, on the midline: the underside's skin nearest the middle, under
      // the tip. (Taken as the nearest such vertex alone it sat under one nostril.)
      const near: V3 = [0, f.tip[1] - 0.011, f.tip[2] - 0.007];
      const P = person.human.positions;
      const pin = pinNear(person, near, (v) => N[v * 3 + 1] < -0.2 && Math.abs(P[v * 3]) < 0.0025);
      return { ...pin, at: [0, pin.at[1], pin.at[2]] };
    }
    case "browL":
    case "browR": {
      // The outer third of the brow.
      const s = spot === "browL" ? 1 : -1;
      // (Its height from the brow landmark, a broad patch whose middle stands about 29 mm over the
      // brow's outer third, so the bar rises and falls with the brow's own slider.)
      const brow = landmarkCentre(person, spot === "browL" ? "browL" : "browR");
      // (At 29 mm under it the bar stood on the forehead over the brow; 33 mm puts it through the brow's hair.)
      return pinFront(person, s * (Math.abs(f.eye[0]) + 0.012), brow[1] - 0.033);
    }
    case "lip":
      // Just under the middle of the lower lip, 4.5 mm below its lowest edge. (Measured from the
      // mouth's middle it sat on the chin's crease, a centimetre under a full lip.)
      return pinFront(person, 0, f.lipLow[1] - 0.0045);
    case "lipSide": {
      // Below the lower lip toward its corner, 2.5 mm under the lip's red there (its lower
      // vertex near that line), on the skin.
      const x = side * lipCorner(ctx) * 0.72;
      return pinFront(person, x, lipEdgeAt(ctx, x) - 0.0025, (v) => N[v * 3 + 2] > 0.6, 0.0015);
    }
    case "lipRing":
      // Just under the lower lip's red, a little off the middle: the ring goes in there and round
      // over the lip. (Taken from the mouth's middle it sat on the chin under a full lip.)
    {
      // (Only on the face's front there: under a full lip, tucked back, the frontmost vertex
      // facing forward within reach was one inside the mouth, 8 cm back, and the ring vanished.)
      const x = side * 0.008, y = lipEdgeAt(ctx, x) - 0.002;
      const P = person.human.positions;
      let front = -Infinity;
      for (let v = 0; v < person.major.length; v++)
        if (person.major[v] === BONE.head && Math.hypot(P[v * 3] - x, P[v * 3 + 1] - y) < 0.004) front = Math.max(front, P[v * 3 + 2]);
      const onFront = (v: number) => P[v * 3 + 2] > front - 0.006;
      return pinFront(person, x, y, (v) => N[v * 3 + 2] > 0.45 && onFront(v), 0.0015);
    }
  }
}

function piece(kit: Kit, geometry: THREE.BufferGeometry, material: THREE.Material): THREE.Mesh {
  kit.owned.push(geometry);
  const m = new THREE.Mesh(geometry, material);
  m.name = "piercing";
  return m;
}

/** A stud sitting on the skin at a pin: a low polished dome, not a ball standing on the skin. */
function studAt(kit: Kit, material: THREE.Material, pin: Pin, r = 0.0016): THREE.Group {
  const g = new THREE.Group();
  const s = piece(kit, dome(r, r * 0.75), material);
  s.quaternion.copy(facing(pin.normal));
  s.position.set(pin.normal[0] * 0.0002, pin.normal[1] * 0.0002, pin.normal[2] * 0.0002);
  g.add(s);
  return g;
}

/**
 * A ring through the skin at a pin, round the edge beyond it (`along` points from the hole toward
 * the edge it wraps: down for a nostril or a brow, up over the lip). Part of the ring is in the
 * flesh, so what shows is an arc from the hole round the edge, hugging it as a snug ring does:
 * `sink` is how far the ring's middle lies in under the skin, as a share of its radius.
 */
function ringAt(kit: Kit, material: THREE.Material, pin: Pin, r: number, along: V3 = [0, -1, 0], normal: V3 = pin.normal, sink = 0.45): THREE.Group {
  const g = new THREE.Group();
  const q = throughSkin(normal, along);
  const m = piece(kit, ring(r, 0.0006), material);
  m.quaternion.copy(q);
  // (Centred on the hang a radius out from the hole, the ring stood out of the face as a hook.)
  const a = new THREE.Vector3(0, 1, 0).applyQuaternion(q);
  const n = new THREE.Vector3(...normal).normalize();
  m.position.copy(a).multiplyScalar(r * Math.sqrt(1 - sink * sink)).addScaledVector(n, -r * sink);
  g.add(m);
  return g;
}

/** How far back from straight down a septum ring's lower arc leans, under the columella toward the lip. */
export const SEPTUM_LEAN = (25 * Math.PI) / 180;
/**
 * How far over the skin under the columella a septum ring's top passes through the wall, as a share of
 * its radius. (At about half, the ring's shoulders hung out under the nostrils and from the front it
 * read as a whole circle hung from the nose, not a horseshoe coming out of it; at 0.8, under a big
 * masculine nose whose nostrils open higher than the columella's foot, about 300 degrees still showed.
 * Its middle at the skin's height, only the lower half comes out of the nose.)
 */
export const SEPTUM_IN = 1.0;

/**
 * The septum ring: through the wall between the nostrils from side to side, so its plane faces
 * forward (leaning back at its foot), a horseshoe under the columella from the front and nearly
 * edge-on in profile. Its top passes through the wall well up (SEPTUM_IN of its radius) above the skin under
 * it, so the top of the ring is hidden in the nose and the nostrils.
 */
export function septumRingFrame(pin: Pin, r: number): { centre: THREE.Vector3; quaternion: THREE.Quaternion } {
  const up = new THREE.Vector3(0, Math.cos(SEPTUM_LEAN), Math.sin(SEPTUM_LEAN));
  const x = new THREE.Vector3(1, 0, 0);
  const quaternion = new THREE.Quaternion().setFromRotationMatrix(new THREE.Matrix4().makeBasis(x, up, new THREE.Vector3().crossVectors(x, up)));
  const hole = new THREE.Vector3(...pin.at).add(new THREE.Vector3(0, SEPTUM_IN * r, -0.0015));
  return { centre: hole.addScaledVector(up, -r), quaternion };
}

function septumRing(kit: Kit, material: THREE.Material, pin: Pin, r: number): THREE.Group {
  const g = new THREE.Group();
  const m = piece(kit, ring(r, 0.0006), material);
  const { centre, quaternion } = septumRingFrame(pin, r);
  m.quaternion.copy(quaternion);
  m.position.copy(centre).sub(new THREE.Vector3(...pin.at));
  g.add(m);
  return g;
}

/** A lip ring's size and place: its radius and its middle (rest frame). */
export type LipRingFit = { r: number; centre: V3; yaw: number; follow: number };

/**
 * The lip ring goes in under the lower lip's red and round over the lip's front to its free edge:
 * its middle straight over the hole, and its radius enough to clear the lip's front there (the
 * lip stands out past the skin under it) and to reach about to the lips' meeting line.
 */
export function lipRingFit(ctx: WearContext, pin: Pin, side: 1 | -1): LipRingFit {
  const { person } = ctx;
  const P = person.human.positions, N = person.human.normals;
  const [hx, hy, hz] = pin.at;
  // The lips' meeting line across from the hole (the lip landmark is that line): its height, and
  // the front of it, where the ring goes in over the lip into the mouth.
  const lips = person.human.asset.landmarks.lipLoop;
  let fy = 0, fz = -Infinity, n = 0;
  for (let i = 0; i < lips.length; i++) {
    const v = lips[i];
    if (Math.abs(P[v * 3] - hx) > 0.004) continue;
    fy += P[v * 3 + 1];
    fz = Math.max(fz, P[v * 3 + 2]);
    n++;
  }
  const mouth = landmarkCentre(person, "lipLoop");
  if (!n) [fy, fz] = [mouth[1], mouth[2]];
  else fy /= n;
  // The lower lip's front between the two, with the wire's clearance.
  let ly = (hy + fy) / 2, lz = hz, follow = pin.v;
  for (let v = 0; v < person.major.length; v++) {
    if (person.major[v] !== BONE.head || N[v * 3 + 2] < 0.2) continue;
    const y = P[v * 3 + 1];
    if (Math.abs(P[v * 3] - hx) < 0.003 && y > hy && y < fy && P[v * 3 + 2] > lz) [ly, lz, follow] = [y, P[v * 3 + 2], v];
  }
  lz += 0.0012;
  // The circle through the hole, the lip's front and the meeting line (in the plane up and forward):
  // round the lower lip, its back half in the lip.
  const ax = hz, ay = hy, bx = lz, by = ly, cx = fz - 0.001, cy = fy;
  const d = 2 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
  let cz: number, cyy: number, r: number;
  if (Math.abs(d) < 1e-12) [cz, cyy, r] = [hz, hy + 0.004, 0.004];
  else {
    const a2 = ax * ax + ay * ay, b2 = bx * bx + by * by, c2 = cx * cx + cy * cy;
    cz = (a2 * (by - cy) + b2 * (cy - ay) + c2 * (ay - by)) / d;
    cyy = (a2 * (cx - bx) + b2 * (ax - cx) + c2 * (bx - ax)) / d;
    r = Math.hypot(ax - cz, ay - cyy);
  }
  // (Kept to a ring's sizes: 6 to 14 mm across. Too large, the smallest that still goes through
  // the hole and round the lip's front: shrunk toward the hole alone, a full lip stood out of it.)
  const chord = Math.hypot(bx - ax, by - ay);
  if (r > 0.007 && chord < 0.014) {
    r = 0.007;
    const mz = (ax + bx) / 2, my = (ay + by) / 2, h = Math.sqrt(r * r - (chord / 2) ** 2);
    // Off the chord's middle, on the side up and back (into the lip).
    let pz = -(by - ay) / chord, py = (bx - ax) / chord;
    if (py < 0) [pz, py] = [-pz, -py];
    [cz, cyy] = [mz + pz * h, my + py * h];
  } else if (r > 0.007 || r < 0.003) {
    const k = Math.min(0.007, Math.max(0.003, r)) / r;
    cz = hz + (cz - hz) * k;
    cyy = hy + (cyy - hy) * k;
    r *= k;
  }
  return { r, centre: [hx, cyy, cz], yaw: side * 0.2, follow };
}

function lipRing(kit: Kit, material: THREE.Material, pin: Pin, fit: LipRingFit): THREE.Group {
  const g = new THREE.Group();
  const m = piece(kit, ring(fit.r, 0.0006), material);
  // In the plane up and forward (made in XY: its X forward, its Y up), turned a little to the side.
  const fwd = new THREE.Vector3(Math.sin(fit.yaw), 0, Math.cos(fit.yaw));
  const up = new THREE.Vector3(0, 1, 0);
  m.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(fwd, up, new THREE.Vector3().crossVectors(fwd, up)));
  m.position.set(fit.centre[0] - pin.at[0], fit.centre[1] - pin.at[1], fit.centre[2] - pin.at[2]);
  g.add(m);
  return g;
}

/** A short bar under the skin of the brow, its two balls showing above and below, leaning out a little. */
function browBar(kit: Kit, material: THREE.Material, pin: Pin, side: 1 | -1): THREE.Group {
  const g = new THREE.Group();
  const bar = piece(kit, barbell(0.0085, 0.00045, 0.0014), material);
  const n = new THREE.Vector3(...pin.normal).normalize();
  // Up the skin, leaning outward at the top.
  const up = new THREE.Vector3(side * 0.28, 1, 0);
  up.addScaledVector(n, -up.dot(n)).normalize();
  bar.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), up);
  // (Its shaft just under the skin: the balls stand out of it at each end.)
  bar.position.copy(n).multiplyScalar(-0.0003);
  g.add(bar);
  return g;
}

function lipSpot(look: RenderLook): Spot {
  return look.lipPierce === "side" ? "lipSide" : look.lipPierce === "ring" ? "lipRing" : "lip";
}

export function buildPiercings(look: RenderLook, ctx: WearContext, kit: Kit): void {
  const worn: [Spot, string, 1 | -1][] = [];
  if (look.noseL !== "none") worn.push(["noseL", look.noseL, 1]);
  if (look.noseR !== "none") worn.push(["noseR", look.noseR, -1]);
  if (look.septum !== "none") worn.push(["septum", look.septum, 1]);
  if (look.browPierceL !== "none") worn.push(["browL", look.browPierceL, 1]);
  if (look.browPierceR !== "none") worn.push(["browR", look.browPierceR, -1]);
  if (look.lipPierce !== "none") worn.push([lipSpot(look), look.lipPierce, 1]);
  if (!worn.length) return;
  const silver = kitMetal(kit, look.facePierceColor, HOUSE_SILVER);
  for (const [spot, kind, side] of worn) {
    const pin = piercingPin(ctx, spot, side);
    let g: THREE.Group;
    if (spot === "septum") g = kind === "ring" ? septumRing(kit, silver, pin, septumRadius(ctx)) : studAt(kit, silver, pin, 0.0013);
    else if (spot === "browL" || spot === "browR") g = kind === "ring" ? ringAt(kit, silver, pin, 0.0038, [side * 0.3, -1, 0]) : browBar(kit, silver, pin, side);
    else if (spot === "lipRing") {
      const fit = lipRingFit(ctx, pin, side);
      g = lipRing(kit, silver, pin, fit);
      g.name = "piercing";
      // (It goes with the lip's front as the face moves: the jaw opening rolls the lower lip out
      // and down, and a ring carried by the skin under the lip was left inside it.)
      pinToHead(ctx, g, { ...pin, v: fit.follow });
      kit.added.push(g);
      continue;
    }
    // (A nostril's ring: through the wing's wall along its outward normal, round the rim below and
    // up inside the nostril, the ring's middle a little in from the wall.)
    else if (kind === "ring") g = ringAt(kit, silver, pin, 0.0034, [0, -1, 0], pin.normal, 0.15);
    else g = studAt(kit, silver, pin);
    g.name = "piercing";
    pinToHead(ctx, g, pin);
    kit.added.push(g);
  }
}

/**
 * The septum ring's radius: what fits between the wall it hangs from and the top of the upper lip
 * (a ring of one size hung into a full lip's red under a long nose).
 */
export function septumRadius(ctx: WearContext): number {
  const f = facePoints(ctx);
  const pin = piercingPin(ctx, "septum");
  const gap = pin.at[1] - f.lipTop[1];
  // (Smaller than the gap allows: a big ring under a long nose hung well down toward the lip, a hoop, not
  // a septum ring hugging the columella.)
  return Math.min(0.0032, Math.max(0.002, gap * 0.28));
}

/** Every worn piercing's pin (tests). */
export function piercingPins(look: RenderLook, ctx: WearContext): Pin[] {
  const out: Pin[] = [];
  if (look.noseL !== "none") out.push(piercingPin(ctx, "noseL"));
  if (look.noseR !== "none") out.push(piercingPin(ctx, "noseR"));
  if (look.septum !== "none") out.push(piercingPin(ctx, "septum"));
  if (look.browPierceL !== "none") out.push(piercingPin(ctx, "browL"));
  if (look.browPierceR !== "none") out.push(piercingPin(ctx, "browR"));
  if (look.lipPierce !== "none") out.push(piercingPin(ctx, lipSpot(look)));
  return out;
}
