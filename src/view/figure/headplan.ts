/**
 * Head space: the frame the hair, the face painting and the freckles are made
 * in. It is the space Hearth's sculpted heads were made in (origin at the top
 * of the neck, y up, the face along +z, eyes 0.1 up), so the hairstyles and the
 * painting keep their measurements. Each person's MakeHuman head is mapped
 * into it by a per-axis scale and an offset fitted to the skull (crown, width,
 * back) and anchored at the eyes, and the face's features (eye openings, brows,
 * nose, mouth) are measured off the mesh into it.
 */
import type { Appearance } from "../../sim/appearance";
import { tri } from "./body";
import { sample, type Field, type Shape, type V3 } from "./field";
import { jointOf, type HumanAsset } from "./human";
import { meshDistanceField, skinTriangles, type Person } from "./person";

export type HeadPlan = {
  /** Mean of the per-axis scale from head space to body metres. */
  scale: number;
  eye: { x: number; y: number; z: number; radius: number; tilt: number };
  /** The skull and face as a distance field in head space, for hair to lie on. */
  scalp: Shape;
  /** Where the mouth is: `half` is the distance from the middle to a corner. */
  mouth: {
    y: number; z: number; half: number; rise: number; full: number; wide: number;
    /**
     * The lips as sculpted, from the front: `half` is the half-width of their red; `top`,
     * `bottom` and `seam` are heights sampled at OUTLINE_STEPS points evenly from -half to half.
     */
    outline: { half: number; top: number[]; bottom: number[]; seam: number[] };
  };
  browPath: { inner: V3; peak: V3; tail: V3; radius: number };
  /** The eye opening: half-width, its centre line's height, and the two arcs that bound it. */
  opening: { a: number; b: number; y: number; upOff: number; upR: number; lowOff: number; lowR: number };
  nose: { y: number; wide: number };
  /** The height of the bottom of the chin, below which the face painting stops. */
  chinY: number;
  /**
   * How far the face reaches to each side, seen from the front: at the cheekbones (`cheek`, a
   * little under the eyes) and at the jaw (`jaw`, just under the mouth). The painted shading of
   * the face's sides is placed by these, so it stays on the outline whatever its shape.
   */
  sides: { cheek: number; jaw: number };
  feminine: boolean;
  /** The left ear (the pinna) measured off the mesh, as the box round it: centre and half-sizes. */
  ear?: { c: V3; r: V3 };
};

/** Head space -> body metres: body = origin + scale * head. */
export type HeadSpace = { origin: V3; scale: V3; toHead: (x: number, y: number, z: number) => V3; toBody: (x: number, y: number, z: number) => V3 };

/** The sculpted heads' skull, measured once: eye centre, crown, width above the ears, back of the skull. */
const REFERENCE = {
  feminine: { eyeY: 0.1, eyeZ: 0.0467, crown: 0.2062, width: 0.0645, back: -0.1065 },
  masculine: { eyeY: 0.1, eyeZ: 0.0448, crown: 0.2027, width: 0.0727, back: -0.1064 },
};

export const HEAD_FIELD_CELL = 0.003;
/** How many points along the mouth the lip outline is sampled at. */
export const OUTLINE_STEPS = 41;

const ringCache = new WeakMap<object, Int16Array>();
/**
 * How many edges each welded vertex is from the line between the lips (the seam with
 * the inside of the mouth), walking over the skin and never through the mouth: the
 * lips' inner faces, then their fronts, then the skin round the mouth are rings round it.
 * -1 far away. The same for everyone (it is topology), so it is worked out once.
 */
export function lipRings(asset: HumanAsset): Int16Array {
  const cached = ringCache.get(asset);
  if (cached) return cached;
  const n = asset.header.welded;
  const ring = new Int16Array(n).fill(-1);
  const near: number[][] = Array.from({ length: n }, () => []);
  const { index, remap } = asset;
  for (let t = 0; t < index.length; t += 3) {
    const a = remap[index[t]], b = remap[index[t + 1]], c = remap[index[t + 2]];
    near[a].push(b, c);
    near[b].push(a, c);
    near[c].push(a, b);
  }
  const mouth = new Set(asset.landmarks.mouthInterior);
  let front = Array.from(asset.landmarks.lipLoop);
  for (const v of front) ring[v] = 0;
  for (let d = 1; d < 40 && front.length; d++) {
    const next: number[] = [];
    for (const v of front) for (const u of near[v]) if (ring[u] < 0 && !mouth.has(u)) {
      ring[u] = d;
      next.push(u);
    }
    front = next;
  }
  ringCache.set(asset, ring);
  return ring;
}

export function fitHeadSpace(person: Person): HeadSpace {
  const { human, major } = person;
  const P = human.positions;
  const ref = REFERENCE[person.look.frame];
  const eye = jointOf(human, "eyeL");
  // The crown is the top of the skull itself (MakeHuman's head-bone tail can sit above it).
  let crown = -Infinity;
  let width = 0, back = Infinity;
  for (let v = 0; v < major.length; v++) {
    if (major[v] !== 4) continue;
    const y = P[v * 3 + 1];
    crown = Math.max(crown, y);
    if (Math.abs(y - (eye[1] + 0.045)) < 0.006) width = Math.max(width, Math.abs(P[v * 3]));
    if (Math.abs(y - (eye[1] + 0.03)) < 0.006) back = Math.min(back, P[v * 3 + 2]);
  }
  const s: V3 = [width / ref.width, (crown - eye[1]) / (ref.crown - ref.eyeY), (eye[2] - back) / (ref.eyeZ - ref.back)];
  const origin: V3 = [0, eye[1] - s[1] * ref.eyeY, eye[2] - s[2] * ref.eyeZ];
  return {
    origin,
    scale: s,
    toHead: (x, y, z) => [(x - origin[0]) / s[0], (y - origin[1]) / s[1], (z - origin[2]) / s[2]],
    toBody: (x, y, z) => [origin[0] + x * s[0], origin[1] + y * s[1], origin[2] + z * s[2]],
  };
}

/** The head (and neck above the shoulders) as a distance field in head space. */
export function headField(person: Person, space: HeadSpace): Field {
  const { human } = person;
  const { asset } = human;
  const n = asset.header.welded;
  const positions = new Float32Array(n * 3);
  const normals = new Float32Array(n * 3);
  const s = space.scale;
  for (let v = 0; v < n; v++) {
    const [x, y, z] = space.toHead(human.positions[v * 3], human.positions[v * 3 + 1], human.positions[v * 3 + 2]);
    positions.set([x, y, z], v * 3);
    const nx = human.normals[v * 3] * s[0], ny = human.normals[v * 3 + 1] * s[1], nz = human.normals[v * 3 + 2] * s[2];
    const l = Math.hypot(nx, ny, nz) || 1;
    normals.set([nx / l, ny / l, nz / l], v * 3);
  }
  const all = skinTriangles(asset, ["socketL", "socketR", "mouth"]);
  const keep: number[] = [];
  for (let t = 0; t < all.length; t += 3) {
    if (positions[all[t] * 3 + 1] > -0.05 || positions[all[t + 1] * 3 + 1] > -0.05 || positions[all[t + 2] * 3 + 1] > -0.05) keep.push(all[t], all[t + 1], all[t + 2]);
  }
  const closers: Shape[] = [];
  for (const c of person.eyes.centre) {
    const [x, y, z] = space.toHead(c[0], c[1], c[2]);
    const r = (person.eyes.radius * 1.12) / Math.min(s[0], s[1], s[2]);
    closers.push({ min: [x - r, y - r, z - r], max: [x + r, y + r, z + r], dist: (px, py, pz) => Math.hypot(px - x, py - y, pz - z) - r });
  }
  return meshDistanceField({ positions, normals, triangles: new Uint32Array(keep) }, [-0.115, -0.03, -0.14], [0.115, 0.235, 0.14], HEAD_FIELD_CELL, closers, 3, true);
}

export function planHeadFor(look: Appearance, person: Person, space: HeadSpace, field: Field): HeadPlan {
  const { human, major } = person;
  const { asset } = human;
  const P = human.positions;
  const fem = look.frame === "feminine";
  const at = (v: number): V3 => space.toHead(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
  const eyeBody = person.eyes.centre[0];
  const eyeC = space.toHead(eyeBody[0], eyeBody[1], eyeBody[2]);

  // The eye opening: the left lid margin, fitted with the two arcs the painting draws.
  const lid = Array.from(asset.landmarks.eyeLidL, at);
  let inner = lid[0], outer = lid[0];
  for (const p of lid) {
    if (p[0] < inner[0]) inner = p;
    if (p[0] > outer[0]) outer = p;
  }
  const cx = (inner[0] + outer[0]) / 2, cy = (inner[1] + outer[1]) / 2;
  const tilt = Math.atan2(outer[1] - inner[1], outer[0] - inner[0]);
  const halfSpan = (outer[0] - inner[0]) / 2;
  const A = halfSpan * 1.06;
  const a = A / 1.18;
  const S = (lx: number) => Math.sqrt(Math.max(0, 1 - (lx / A) ** 2));
  // Least squares of y = c0 + c1 * S(lx) over each half.
  const fit = (pts: V3[]): [number, number] => {
    let s1 = 0, s2 = 0, sy = 0, sxy = 0;
    for (const p of pts) {
      const lx = p[0] - cx;
      const f = S(lx), y = p[1] - (cy + lx * Math.sin(tilt));
      s1 += f;
      s2 += f * f;
      sy += y;
      sxy += f * y;
    }
    const n = pts.length;
    const k = (n * sxy - s1 * sy) / (n * s2 - s1 * s1 || 1);
    return [(sy - k * s1) / n, k];
  };
  const above = lid.filter((p) => p[1] >= cy + (p[0] - cx) * Math.sin(tilt));
  const below = lid.filter((p) => p[1] < cy + (p[0] - cx) * Math.sin(tilt));
  const [u0, u1] = fit(above);
  const [l0, l1] = fit(below);
  const opening = { a, b: u0 + u1, y: cy, upOff: -u0, upR: Math.max(0.002, u1), lowOff: l0, lowR: Math.max(0.002, -l1) };

  // Brows: on the ridge over the eye, where the sculpted heads drew them, measured from this eye.
  // (The mesh's brow vertices, those the brow targets move, spread far up the forehead; they only
  // say how far the brow reaches out.)
  const brow = Array.from(asset.landmarks.browL, at);
  const browOut = Math.max(...brow.map((p) => p[0]));
  const arch = tri(look.browArch, -0.003, 0.0015, 0.006);
  const browWeight = tri(look.browWeight, 0.6, 1, 1.5) * (fem ? 1.12 : 1.18);
  const ex = cx, ey = eyeC[1];
  const tailX = Math.min(browOut - 0.002, ex + (fem ? 0.0225 : 0.0215));
  // A feminine brow sits a set height over the top of the open lid, so it follows the eye
  // (larger in the house face): high enough to leave an open lid under it, its arch peaking about
  // two thirds of the way out.
  const lidTop = opening.y - opening.upOff + opening.upR;
  const browPath = {
    // (A feminine brow 1.5-2 mm higher than it was: with the larger eye it sat on the lashes.)
    // (A masculine brow back low, flat and full, as it was: lifted, arched and slimmed it read as a
    // thin surprised arc on the masculine face.)
    inner: [ex - (fem ? 0.0185 : 0.0198), fem ? lidTop + 0.0123 : ey + 0.0128, 0] as V3,
    peak: [ex + (fem ? 0.008 : 0.002), (fem ? lidTop + 0.0178 : ey + 0.0155) + arch * 0.7, 0] as V3,
    tail: [tailX, (fem ? lidTop + 0.0122 : ey + 0.0132) + arch * 0.3, 0] as V3,
    radius: (fem ? 0.003 : 0.0038) * browWeight,
  };

  // Mouth: the corners and the front of the lips.
  const corners = Array.from(asset.landmarks.mouthCorners, at);
  const lips = Array.from(asset.landmarks.lipLoop, at);
  const mouthY = corners.reduce((s, p) => s + p[1], 0) / corners.length;
  const half = Math.max(...corners.map((p) => Math.abs(p[0])));
  const lipZ = Math.max(...lips.map((p) => p[2]));
  const lipMid = lips.filter((p) => Math.abs(p[0]) < half * 0.3);
  const midY = lipMid.length ? lipMid.reduce((s, p) => s + p[1], 0) / lipMid.length : mouthY;
  const smile = tri(look.smile, -0.04, 0.16, 0.38);
  // The lips as sculpted, seen from the front: the rings of the mesh round the mouth (lipRings)
  // follow the lips, so the line where they meet is the ring whose two halves come closest, and
  // the edge of the red of the lips is a ring further out. The painting is drawn on these.
  const rings = lipRings(asset);
  const ringAt = (k: number): V3[] => {
    const out: V3[] = [];
    for (let v = 0; v < rings.length; v++) if (rings[v] === k) out.push(at(v));
    return out;
  };
  /** One ring as two curves, upper and lower, sampled at OUTLINE_STEPS x from corner to corner. */
  const halves = (pts: V3[]): { half: number; cy: number; top: number[]; bottom: number[] } => {
    let l = pts[0], r = pts[0];
    for (const p of pts) {
      if (p[0] < l[0]) l = p;
      if (p[0] > r[0]) r = p;
    }
    const h = (r[0] - l[0]) / 2, cy = (l[1] + r[1]) / 2;
    const line = (x: number) => l[1] + ((x - l[0]) / (r[0] - l[0] || 1)) * (r[1] - l[1]);
    const curve = (side: number): number[] => {
      const list = pts.filter((p) => side * (p[1] - line(p[0])) >= 0).map((p) => [p[0], p[1]] as [number, number]);
      list.push([l[0], l[1]], [r[0], r[1]]);
      list.sort((a, b) => a[0] - b[0]);
      return Array.from({ length: OUTLINE_STEPS }, (_, i) => {
        const x = -h + (2 * h * i) / (OUTLINE_STEPS - 1);
        // (Symmetric: the mean of the two sides.)
        const y = (x2: number) => {
          let j = 1;
          while (j < list.length - 1 && list[j][0] < x2) j++;
          const [x0, y0] = list[j - 1], [x1, y1] = list[j];
          return y0 + ((x2 - x0) / (x1 - x0 || 1)) * (y1 - y0);
        };
        return (y(x) + y(-x)) / 2;
      });
    };
    return { half: h, cy, top: curve(1), bottom: curve(-1) };
  };
  let seamRing = 6, gap = Infinity;
  for (let k = 3; k <= 12; k++) {
    const pts = ringAt(k).filter((p) => Math.abs(p[0]) < half * 0.25);
    if (pts.length < 2) continue;
    const g = Math.max(...pts.map((p) => p[1])) - Math.min(...pts.map((p) => p[1]));
    if (g < gap) [gap, seamRing] = [g, k];
  }
  const seamHalves = halves(ringAt(seamRing));
  // The red of the lips ends this many rings past the line between them.
  const red = halves(ringAt(seamRing + (fem ? 8 : 6)));
  // The rings zig-zag a little from vertex to vertex; a painted line drawn through them would
  // wobble, so each curve is smoothed (the corners stay where they are).
  const smooth = (arr: number[], passes: number): number[] => {
    let cur = arr;
    for (let p = 0; p < passes; p++) cur = cur.map((y, i) => (i === 0 || i === cur.length - 1 ? y : (cur[i - 1] + 2 * y + cur[i + 1]) / 4));
    return cur;
  };
  const outline = {
    half: red.half,
    top: smooth(red.top, 3),
    bottom: smooth(red.bottom, 3),
    seam: smooth(seamHalves.top.map((_, i) => {
      // The seam ring is narrower than the red: sample it at the same fraction of its own width.
      const t = i / (OUTLINE_STEPS - 1);
      const x = -red.half + 2 * red.half * t;
      const u = Math.min(1, Math.max(0, (x + seamHalves.half) / (2 * seamHalves.half))) * (OUTLINE_STEPS - 1);
      const i0 = Math.floor(Math.min(u, OUTLINE_STEPS - 2));
      const f = u - i0;
      const at2 = (arr: number[]) => arr[i0] + (arr[i0 + 1] - arr[i0]) * f;
      return (at2(seamHalves.top) + at2(seamHalves.bottom)) / 2;
    }), 6),
  };
  const mouth = {
    y: midY,
    z: lipZ,
    half,
    // The painted corners turn up a little less than the sculpt's did: the mesh's own corners carry the smile.
    rise: Math.tan(smile) * 0.6,
    full: tri(look.lips, 0.62, 1, 1.42) * (fem ? 1.08 : 1.0),
    wide: half / 0.0222,
    outline,
  };

  // Nose: the base of the columella, the lowest point of the profile between the tip and the lip.
  let tip: V3 = [0, mouthY, 0];
  const midline: V3[] = [];
  for (let v = 0; v < major.length; v++) {
    if (major[v] !== 4) continue;
    const p = at(v);
    if (Math.abs(p[0]) > 0.004 || p[1] < mouthY || p[1] > eyeC[1] - 0.01) continue;
    midline.push(p);
    if (p[2] > tip[2]) tip = p;
  }
  let base = tip;
  // (Only just under the tip: lower down, the hollow of the upper lip can lie deeper still.)
  for (const p of midline) if (p[1] < tip[1] && p[1] > Math.max(mouthY + 0.008, tip[1] - 0.02) && p[2] < base[2]) base = p;
  // The wings of the nose: the widest the nose reaches just above its base.
  let wing = 0.012;
  for (let v = 0; v < major.length; v++) {
    if (major[v] !== 4) continue;
    const p = at(v);
    if (Math.abs(p[1] - (base[1] + 0.004)) < 0.003 && p[2] > tip[2] - 0.02 && Math.abs(p[0]) < 0.03) wing = Math.max(wing, Math.abs(p[0]));
  }
  const nose = { y: base[1] + 0.005, wide: Math.min(1.2, Math.max(0.85, wing / 0.017)) };

  let chinY = mouthY - 0.03;
  for (let v = 0; v < major.length; v++) {
    if (major[v] !== 4) continue;
    const p = at(v);
    if (Math.abs(p[0]) < 0.02 && p[2] > lipZ - 0.04 && p[1] < chinY) chinY = p[1];
  }

  // The face's half-width at the cheekbones and at the jaw: the widest skin in front of the ears.
  let cheekSide = 0, jawSide = 0;
  for (let v = 0; v < major.length; v++) {
    if (major[v] !== 4) continue;
    const p = at(v);
    if (p[2] < eyeC[2] - 0.032) continue;
    if (Math.abs(p[1] - (eyeC[1] - 0.03)) < 0.003) cheekSide = Math.max(cheekSide, Math.abs(p[0]));
    if (Math.abs(p[1] - (mouthY - 0.012)) < 0.003) jawSide = Math.max(jawSide, Math.abs(p[0]));
  }
  const sides = { cheek: cheekSide || 0.062, jaw: jawSide || 0.05 };

  const inside = (x: number, y: number, z: number) =>
    x > field.ox && y > field.oy && z > field.oz && x < field.ox + (field.nx - 1) * field.cell && y < field.oy + (field.ny - 1) * field.cell && z < field.oz + (field.nz - 1) * field.cell;
  const scalp: Shape = {
    min: [field.ox, field.oy, field.oz],
    max: [field.ox + (field.nx - 1) * field.cell, field.oy + (field.ny - 1) * field.cell, field.oz + (field.nz - 1) * field.cell],
    dist: (x, y, z) => (inside(x, y, z) ? sample(field, x, y, z) : 0.05 + Math.max(field.oy - y, 0)),
  };
  // The ear: the box round the pinna (the vertices the ear mask covers), on the left.
  const e0 = [Infinity, Infinity, Infinity], e1 = [-Infinity, -Infinity, -Infinity];
  for (let v = 0; v < person.ear.length; v++) {
    if (person.ear[v] < 0.5 || P[v * 3] <= 0) continue;
    const p = at(v);
    for (let k = 0; k < 3; k++) {
      e0[k] = Math.min(e0[k], p[k]);
      e1[k] = Math.max(e1[k], p[k]);
    }
  }
  const ear = e1[0] > e0[0] ? { c: [(e0[0] + e1[0]) / 2, (e0[1] + e1[1]) / 2, (e0[2] + e1[2]) / 2] as V3, r: [(e1[0] - e0[0]) / 2, (e1[1] - e0[1]) / 2, (e1[2] - e0[2]) / 2] as V3 } : undefined;
  const s = space.scale;
  return {
    ear,
    scale: (s[0] + s[1] + s[2]) / 3,
    eye: { x: cx, y: eyeC[1], z: eyeC[2], radius: person.eyes.radius / s[0], tilt },
    scalp,
    mouth,
    browPath,
    opening,
    nose,
    chinY,
    sides,
    feminine: fem,
  };
}
