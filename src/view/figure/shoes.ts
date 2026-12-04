/**
 * Shoes made as meshes, not cut from a field: each is lofted over a "last" fitted to the
 * person's own foot (the MakeHuman foot, tipped for a heel). The last is a run of rounded
 * cross-sections from the back of the heel to the toe; an upper is that surface cut along a
 * smooth topline (the collar, a pump's low sides), so every edge is a clean curve. Soles are the
 * upper's footprint stood up as a wall; toe caps, tongues and eyestays are patches laid a
 * millimetre or two over the upper, and laces, collars and straps are tubes. Positions are in
 * the body's space, for the left foot (`s` = 1) or the right.
 */
import type { BottomStyle, ShoeStyle } from "../../sim/appearance";
import type { Surface } from "./field";
import type { MeshInput } from "./person";

type RGB = { r: number; g: number; b: number };
export type ShoePart = {
  name: string;
  surface: Surface;
  color: (x: number, y: number, z: number, out: RGB) => void;
  roughness: number;
  /** Seen from inside too (an open shoe's lining). */
  twoSided?: boolean;
};
export type Shoe = {
  parts: ShoePart[];
  /** Whether a point of the foot's skin lies inside the shoe, under its topline (it is not drawn). */
  inside: (x: number, y: number, z: number) => boolean;
};

type Ring = { cx: number; w: number; lo: number; hi: number };
const smooth = (lo: number, hi: number, v: number): number => {
  const t = Math.min(1, Math.max(0, (v - lo) / (hi - lo)));
  return t * t * (3 - 2 * t);
};
const spow = (v: number, p: number): number => Math.sign(v) * Math.pow(Math.abs(v), p);
/** A quarter superellipse: 1 at t = 0 falling to 0 at t = 1. */
const round = (t: number, p: number): number => (t <= 0 ? 1 : t >= 1 ? 0 : Math.pow(1 - Math.pow(t, p), 1 / p));

/**
 * Exponents of a cross-section: its sides over the top half and the bottom half, its top, and its
 * flat bottom. (Below the middle the sides stand straight down to the sole with only a small
 * rounded corner: rounded off there, the upper's lower edge rose clear of the sole.)
 */
const NX = 2.6, NXB = 12, NTOP = 2.3, NBOT = 12;

/**
 * The last: cross-sections of the foot, `clear` metres out from the skin, from the back of the
 * heel (u = 0) to the tip of the toe (u = 1). Only skin below `top` is measured.
 */
function fitLast(skin: MeshInput, s: 1 | -1, top: number, clear: number, toeRoom: number): { z0: number; z1: number; ring: (u: number) => Ring } {
  const P = skin.positions;
  const used = new Set<number>();
  for (const v of skin.triangles) used.add(v);
  const verts = [...used].filter((v) => P[v * 3] * s > 0.015 && P[v * 3 + 1] < top);
  let zMin = Infinity, zMax = -Infinity;
  for (const v of verts) {
    zMin = Math.min(zMin, P[v * 3 + 2]);
    zMax = Math.max(zMax, P[v * 3 + 2]);
  }
  const bins = 44;
  const span = zMax - zMin;
  const minX = new Float64Array(bins).fill(Infinity), maxX = new Float64Array(bins).fill(-Infinity);
  const minY = new Float64Array(bins).fill(Infinity), maxY = new Float64Array(bins).fill(-Infinity);
  for (const v of verts) {
    const b = Math.min(bins - 1, Math.max(0, Math.floor(((P[v * 3 + 2] - zMin) / span) * bins)));
    minX[b] = Math.min(minX[b], P[v * 3]);
    maxX[b] = Math.max(maxX[b], P[v * 3]);
    minY[b] = Math.min(minY[b], P[v * 3 + 1]);
    maxY[b] = Math.max(maxY[b], P[v * 3 + 1]);
  }
  for (let b = 0; b < bins; b++) {
    if (Number.isFinite(minX[b])) continue;
    // (An empty slice takes its nearest neighbour's.)
    for (let d = 1; d < bins; d++) {
      const o = b - d >= 0 && Number.isFinite(minX[b - d]) ? b - d : b + d < bins && Number.isFinite(minX[b + d]) ? b + d : -1;
      if (o < 0) continue;
      minX[b] = minX[o];
      maxX[b] = maxX[o];
      minY[b] = minY[o];
      maxY[b] = maxY[o];
      break;
    }
  }
  const cx = Array.from({ length: bins }, (_, b) => (minX[b] + maxX[b]) / 2);
  const w = Array.from({ length: bins }, (_, b) => (maxX[b] - minX[b]) / 2);
  const lo = Array.from(minY);
  const hi = Array.from(maxY);
  // (Smoothed along the foot, the toes' knuckles and the ankle's bones go into one clean form;
  // the widths and heights keep the largest of their neighbours first, so the form still holds the foot.)
  const soften = (a: number[], passes: number, hold: boolean): void => {
    for (let p = 0; p < passes; p++) {
      const c = a.slice();
      for (let b = 0; b < bins; b++) {
        const l = c[Math.max(0, b - 1)], r = c[Math.min(bins - 1, b + 1)];
        a[b] = hold ? Math.max(c[b], (l + 2 * c[b] + r) / 4, (l + r) / 2) : (l + 2 * c[b] + r) / 4;
      }
    }
  };
  soften(w, 2, true);
  soften(hi, 2, true);
  soften(w, 7, false);
  soften(hi, 5, false);
  soften(cx, 8, false);
  soften(lo, 3, false);
  // (The heel's underside rounds up at its back; the shoe's does not, it stands flat on its sole.)
  let heelLow = 0;
  for (let b = 1; b < bins / 3; b++) if (lo[b] < lo[heelLow]) heelLow = b;
  for (let b = 0; b < heelLow; b++) lo[b] = lo[heelLow];
  const z0 = zMin - clear * 0.8, z1 = zMax + toeRoom;
  const at = (a: number[], z: number): number => {
    const f = Math.min(bins - 1, Math.max(0, ((z - zMin) / span) * bins - 0.5));
    const i = Math.min(bins - 2, Math.floor(f));
    return a[i] + (a[i + 1] - a[i]) * (f - i);
  };
  const ring = (u: number): Ring => {
    const z = z0 + u * (z1 - z0);
    const loU = at(lo, z) - 0.0005;
    let hiU = at(hi, z) + clear;
    let wU = at(w, z) + clear;
    // Rounded in plan at the toe (over the toes and the room in front of them) and the heel; at
    // the toe the top comes down to a rounded nose.
    wU *= round((z - (zMax - 0.03)) / (z1 - (zMax - 0.03)), 2.5) * round((0.16 - u) / 0.16, 2.4);
    const tip = loU + 0.4 * (hiU - loU);
    const fh = round((z - (zMax - 0.012)) / (z1 - (zMax - 0.012)), 2);
    const loT = tip + (loU - tip) * fh;
    hiU = tip + (hiU - tip) * fh;
    return { cx: at(cx, z), w: Math.max(0, wU), lo: loT, hi: hiU };
  };
  return { z0, z1, ring };
}

/** A point of a cross-section at angle θ (0 the top, π/2 the outside of the foot, ±π the bottom). */
function onRing(r: Ring, s: number, theta: number, out: number[]): void {
  const mid = (r.lo + r.hi) / 2, hh = (r.hi - r.lo) / 2;
  const c = Math.cos(theta);
  out[0] = r.cx + s * r.w * spow(Math.sin(theta), 2 / (c >= 0 ? NX : NXB));
  out[1] = c >= 0 ? mid + hh * Math.pow(c, 2 / NTOP) : mid - hh * Math.pow(-c, 2 / NBOT);
}
/** The angle from the top at which a cross-section reaches height `y` (0 if it never does). */
function thetaAt(r: Ring, y: number): number {
  const mid = (r.lo + r.hi) / 2, hh = (r.hi - r.lo) / 2;
  if (hh <= 1e-6 || y >= r.hi) return 0;
  if (y >= mid) return Math.acos(Math.pow((y - mid) / hh, NTOP / 2));
  if (y <= r.lo) return Math.PI;
  return Math.PI - Math.acos(Math.pow((mid - y) / hh, NBOT / 2));
}

/** A grid of points (rows × columns, row-major) meshed as a surface; normals from its own quads, made to face away from `centre`. */
function gridSurface(points: number[][][], closedRows = false, closedCols = false, centre?: (i: number) => number[]): Surface {
  const rows = points.length, cols = points[0].length;
  const positions = new Float32Array(rows * cols * 3);
  for (let i = 0; i < rows; i++) for (let j = 0; j < cols; j++) positions.set(points[i][j], (i * cols + j) * 3);
  const indices: number[] = [];
  const ri = closedRows ? rows : rows - 1, cj = closedCols ? cols : cols - 1;
  for (let i = 0; i < ri; i++)
    for (let j = 0; j < cj; j++) {
      const a = i * cols + j, b = ((i + 1) % rows) * cols + j, c = ((i + 1) % rows) * cols + ((j + 1) % cols), d = i * cols + ((j + 1) % cols);
      indices.push(a, b, c, a, c, d);
    }
  const normals = new Float32Array(positions.length);
  const add = (a: number, b: number, c: number): void => {
    const ax = positions[a * 3], ay = positions[a * 3 + 1], az = positions[a * 3 + 2];
    const ux = positions[b * 3] - ax, uy = positions[b * 3 + 1] - ay, uz = positions[b * 3 + 2] - az;
    const vx = positions[c * 3] - ax, vy = positions[c * 3 + 1] - ay, vz = positions[c * 3 + 2] - az;
    const nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
    for (const v of [a, b, c]) {
      normals[v * 3] += nx;
      normals[v * 3 + 1] += ny;
      normals[v * 3 + 2] += nz;
    }
  };
  for (let t = 0; t < indices.length; t += 3) add(indices[t], indices[t + 1], indices[t + 2]);
  // (Points that coincide, as at a closed seam or a collapsed end, share one normal.)
  const shared = new Map<string, number[]>();
  const keyOf = (v: number) => `${Math.round(positions[v * 3] * 1e5)},${Math.round(positions[v * 3 + 1] * 1e5)},${Math.round(positions[v * 3 + 2] * 1e5)}`;
  for (let v = 0; v < rows * cols; v++) {
    const k = keyOf(v);
    const sum = shared.get(k);
    if (sum) for (let a = 0; a < 3; a++) sum[a] += normals[v * 3 + a];
    else shared.set(k, [normals[v * 3], normals[v * 3 + 1], normals[v * 3 + 2]]);
  }
  let outward = 0;
  for (let v = 0; v < rows * cols; v++) {
    const n = shared.get(keyOf(v))!;
    const l = Math.hypot(n[0], n[1], n[2]) || 1;
    for (let a = 0; a < 3; a++) normals[v * 3 + a] = n[a] / l;
    if (centre) {
      const c = centre(Math.floor(v / cols));
      outward += (positions[v * 3] - c[0]) * normals[v * 3] + (positions[v * 3 + 1] - c[1]) * normals[v * 3 + 1] + (positions[v * 3 + 2] - c[2]) * normals[v * 3 + 2];
    }
  }
  // Wound so the front faces away from the centre.
  if (centre && outward < 0) {
    for (let t = 0; t < indices.length; t += 3) [indices[t + 1], indices[t + 2]] = [indices[t + 2], indices[t + 1]];
    for (let v = 0; v < normals.length; v++) normals[v] = -normals[v];
  }
  return { positions, normals, indices: Uint32Array.from(indices) };
}

/** A tube of radius `r` (or a flat band `r` × `rh`) along a path, closed into a loop or capped at its ends. */
function tube(path: number[][], r: number, loop: boolean, around = 8, rh = r, up: number[] = [0, 1, 0]): Surface {
  const n = path.length;
  const rows: number[][][] = [];
  for (let i = 0; i < n; i++) {
    const a = path[loop ? (i - 1 + n) % n : Math.max(0, i - 1)], b = path[loop ? (i + 1) % n : Math.min(n - 1, i + 1)];
    let tx = b[0] - a[0], ty = b[1] - a[1], tz = b[2] - a[2];
    const tl = Math.hypot(tx, ty, tz) || 1;
    tx /= tl;
    ty /= tl;
    tz /= tl;
    // A frame: `side` across the path in the plane of `up`, `nrm` along `up` as far as it can.
    let sx = ty * up[2] - tz * up[1], sy = tz * up[0] - tx * up[2], sz = tx * up[1] - ty * up[0];
    const sl = Math.hypot(sx, sy, sz) || 1;
    sx /= sl;
    sy /= sl;
    sz /= sl;
    const nx = sy * tz - sz * ty, ny = sz * tx - sx * tz, nz = sx * ty - sy * tx;
    const row: number[][] = [];
    for (let k = 0; k < around; k++) {
      const q = (k / around) * Math.PI * 2;
      const c = Math.cos(q) * r, d = Math.sin(q) * rh;
      row.push([path[i][0] + sx * c + nx * d, path[i][1] + sy * c + ny * d, path[i][2] + sz * c + nz * d]);
    }
    rows.push(row);
  }
  if (!loop) {
    // Caps: each end drawn in to its middle.
    rows.unshift(rows[0].map(() => path[0].slice()));
    rows.push(rows[0].map(() => path[n - 1].slice()));
  }
  return gridSurface(rows, loop, true, (i) => path[Math.min(n - 1, Math.max(0, loop ? i : i - 1))]);
}

/** Several surfaces as one. */
function merge(surfaces: Surface[]): Surface {
  let count = 0, tris = 0;
  for (const s of surfaces) {
    count += s.positions.length;
    tris += s.indices.length;
  }
  const positions = new Float32Array(count), normals = new Float32Array(count), indices = new Uint32Array(tris);
  let at = 0, ti = 0;
  for (const s of surfaces) {
    positions.set(s.positions, at);
    normals.set(s.normals, at);
    for (let t = 0; t < s.indices.length; t++) indices[ti + t] = s.indices[t] + at / 3;
    at += s.positions.length;
    ti += s.indices.length;
  }
  return { positions, normals, indices };
}

/** The leg's outline at height `y`, out from its middle at each of `n` angles (round the y axis from +x toward +z), plus `pad`. */
function legRing(skin: MeshInput, s: 1 | -1, y: number, n: number, pad: number): { c: number[]; r: number[] } {
  // The skin's own outline at that height: where its triangles' edges cross the level.
  const P = skin.positions, T = skin.triangles;
  const xs: number[] = [], zs: number[] = [];
  for (let t = 0; t < T.length; t += 3)
    for (let e = 0; e < 3; e++) {
      const a = T[t + e], b = T[t + ((e + 1) % 3)];
      const ya = P[a * 3 + 1], yb = P[b * 3 + 1];
      if ((ya - y) * (yb - y) > 0 || ya === yb) continue;
      const k = (y - ya) / (yb - ya);
      const x = P[a * 3] + (P[b * 3] - P[a * 3]) * k;
      if (x * s < 0.02) continue;
      xs.push(x);
      zs.push(P[a * 3 + 2] + (P[b * 3 + 2] - P[a * 3 + 2]) * k);
    }
  let cx = 0, cz = 0;
  for (let i = 0; i < xs.length; i++) {
    cx += xs[i];
    cz += zs[i];
  }
  cx /= xs.length || 1;
  cz /= xs.length || 1;
  const r = new Array<number>(n).fill(0);
  for (let i = 0; i < xs.length; i++) {
    const dx = xs[i] - cx, dz = zs[i] - cz;
    const b = Math.round((((Math.atan2(dz, dx) / (Math.PI * 2)) % 1) + 1) * n) % n;
    r[b] = Math.max(r[b], Math.hypot(dx, dz));
  }
  for (let b = 0; b < n; b++) if (!r[b]) r[b] = Math.max(r[(b + n - 1) % n], r[(b + 1) % n]);
  for (let pass = 0; pass < 2; pass++) {
    const c = r.slice();
    for (let b = 0; b < n; b++) r[b] = Math.max(c[b], (c[(b + n - 1) % n] + c[(b + 1) % n]) / 2);
  }
  for (let pass = 0; pass < 3; pass++) {
    const c = r.slice();
    for (let b = 0; b < n; b++) r[b] = (c[(b + n - 1) % n] + 2 * c[b] + c[(b + 1) % n]) / 4;
  }
  return { c: [cx, y, cz], r: r.map((v) => v + pad) };
}

export type ShoeInput = {
  style: ShoeStyle;
  bottom: BottomStyle;
  s: 1 | -1;
  skin: MeshInput;
  ankle: readonly number[];
  knee: readonly number[];
  lift: number;
  /** The shoe's colour and its tones (live views, so a recolour carries through). */
  shoe: RGB;
  tone: (by: number) => RGB;
  white: RGB;
};

export function makeShoe(input: ShoeInput): Shoe {
  const { style, s, skin, ankle, lift, shoe, tone, white } = input;
  const ankleY = ankle[1];
  const put = (o: RGB, c: RGB): void => {
    o.r = c.r;
    o.g = c.g;
    o.b = c.b;
  };
  const paint = (c: RGB) => (_x: number, _y: number, _z: number, o: RGB) => put(o, c);
  const open = style === "heels" || style === "flats";
  const clear = style === "boots" ? 0.0045 : open ? 0.003 : 0.0035;
  // (Room in front of the toes: a pump's toe is longer and finer.)
  const toeRoom = style === "heels" ? 0.024 : style === "boots" ? 0.016 : style === "sneakers" ? 0.015 : 0.013;
  const last = fitLast(skin, s, ankleY + (style === "boots" ? 0.075 : 0.035), clear, toeRoom);
  const { z0, z1, ring } = last;
  const zAt = (u: number): number => z0 + u * (z1 - z0);

  // The topline: above it the upper is cut away (the collar, a pump's low sides).
  const topline = (u: number): number => {
    const r = ring(u);
    if (style === "sneakers") return ankleY + 0.014 - 0.009 * smooth(0.1, 0.24, u) * (1 - smooth(0.26, 0.36, u)) + 0.2 * smooth(0.36, 0.5, u);
    if (style === "boots") return ankleY + 0.045 + 0.2 * smooth(0.44, 0.56, u);
    if (style === "flats") return r.lo + 0.017 + 0.014 * (1 - smooth(0.02, 0.24, u)) + 0.08 * smooth(0.6, 0.74, u);
    // A pump: a high counter round the heel, low over the arch, closed over the toes.
    return r.lo + 0.02 + 0.024 * (1 - smooth(0.04, 0.3, u)) + 0.08 * smooth(0.58, 0.72, u);
  };

  const NU = 76, NT = 44;
  const rings: Ring[] = Array.from({ length: NU + 1 }, (_, i) => ring(i / NU));
  const point = (i: number, theta: number): number[] => {
    const p = [0, 0, zAt(i / NU)];
    onRing(rings[i], s, theta, p);
    return p;
  };
  const centreOf = (i: number): number[] => [rings[i].cx, (rings[i].lo + rings[i].hi) / 2, zAt(i / NU)];
  /** A point of the last at (u, θ), pushed out along the last's own normal by `off`. */
  const lastAt = (u: number, theta: number, off: number): number[] => {
    const e = 1e-3;
    const p = [0, 0, zAt(u)];
    onRing(ring(u), s, theta, p);
    if (!off) return p;
    const pu = [0, 0, zAt(Math.min(1, u + e))], pm = [0, 0, zAt(Math.max(0, u - e))];
    onRing(ring(Math.min(1, u + e)), s, theta, pu);
    onRing(ring(Math.max(0, u - e)), s, theta, pm);
    const pt = [0, 0, p[2]], pn = [0, 0, p[2]];
    onRing(ring(u), s, theta + e, pt);
    onRing(ring(u), s, theta - e, pn);
    const a = [pu[0] - pm[0], pu[1] - pm[1], pu[2] - pm[2]], b = [pt[0] - pn[0], pt[1] - pn[1], 0];
    let n = [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
    const r = ring(u);
    const c = [r.cx, (r.lo + r.hi) / 2, p[2]];
    const l = Math.hypot(n[0], n[1], n[2]);
    if (l < 1e-12) n = [p[0] - c[0], p[1] - c[1], 0];
    if ((p[0] - c[0]) * n[0] + (p[1] - c[1]) * n[1] + (p[2] - c[2]) * n[2] < 0) n = n.map((v) => -v);
    const nl = Math.hypot(n[0], n[1], n[2]) || 1;
    return [p[0] + (n[0] / nl) * off, p[1] + (n[1] / nl) * off, p[2] + (n[2] / nl) * off];
  };

  // ---------------------------------------------------------------- the upper
  const cut = rings.map((_, i) => thetaAt(rings[i], topline(i / NU)));
  // (Smoothed along the shoe: near where the topline meets the top of the last a small change in
  // its height turns the cut a long way, and the edge would zigzag from row to row.)
  // (Not a boot's: its cut is level, and its shaft starts from the cut edge as it is.)
  if (open) {
    // (Along an open shoe's sides, wherever the last is shallow the topline passed over its top and
    // the row closed, standing up from the edge as a prong: such rows take their open neighbours' cut.)
    const iEnd = Math.round(NU * (style === "heels" ? 0.56 : 0.58));
    let a = 0;
    while (a < iEnd && cut[a] <= 1e-4) a++;
    for (let i = a + 1; i < iEnd; i++) {
      if (cut[i] > 1e-4) continue;
      let b = i;
      while (b < iEnd && cut[b] <= 1e-4) b++;
      const left = cut[i - 1], right = b < iEnd ? cut[b] : left;
      for (let k = i; k < b; k++) cut[k] = left + ((right - left) * (k - i + 1)) / (b - i + 1);
      i = b;
    }
    // (And a running median along the sides takes out rows that stood up alone.)
    const c = cut.slice();
    for (let i = a; i < iEnd; i++) {
      const win = c.slice(Math.max(a, i - 5), Math.min(iEnd, i + 6)).sort((p, q) => p - q);
      cut[i] = win[win.length >> 1];
    }
  }
  for (let pass = 0; pass < (style === "boots" ? 0 : 6); pass++) {
    const c = cut.slice();
    for (let i = 1; i < NU; i++) cut[i] = c[i] > 0 || c[i - 1] > 0 || c[i + 1] > 0 ? (c[i - 1] + 2 * c[i] + c[i + 1]) / 4 : 0;
  }
  if (open) {
    // A pump's or a flat's vamp is one round curve across the foot. (Cut at a height, the line
    // followed the toes' knuckles and dipped in the middle, a heart.) From where the sides start to
    // rise toward the toes, the opening closes on a quarter ellipse.
    // (From a set point to a set point: started where the cut happened to turn, the side's own
    // edge met the curve in a tooth.)
    const i0 = Math.round(NU * (style === "heels" ? 0.54 : 0.56)), iv = Math.round(NU * (style === "heels" ? 0.71 : 0.73));
    const c0 = cut[i0];
    for (let i = i0 + 1; i <= NU; i++) {
      const t = (i - i0) / (iv - i0);
      cut[i] = t >= 1 ? 0 : c0 * Math.sqrt(Math.max(0, 1 - t * t));
    }
  }
  const upperRows: number[][][] = rings.map((_, i) => Array.from({ length: NT + 1 }, (_, j) => point(i, cut[i] + ((Math.PI * 2 - 2 * cut[i]) * j) / NT)));
  if (open) {
    // The opening's edge, made one smooth line in space: the last's rings differ a little from row
    // to row with the foot under them, so even a smooth cut angle left the topline torn into small
    // tabs and steps along the sides and at the corner of the vamp. Each side's edge is smoothed
    // along the shoe (its two ends held), and the rows next to it follow, fading over a few columns.
    const rows = rings.map((_, i) => i).filter((i) => cut[i] > 1e-4);
    if (rows.length > 4) {
      for (const side of [0, NT]) {
        const pts = rows.map((i) => upperRows[i][side].slice());
        const sm = pts.map((p) => p.slice());
        // (Its height smoothed over a longer run than its line across: smoothed only over about a
        // centimetre, a flat's low side still waved up and down along the foot.)
        for (let pass = 0; pass < 60; pass++) {
          const c = sm.map((p) => p.slice());
          for (let k = 1; k < sm.length - 1; k++) for (let a = 0; a < 3; a++) if (a === 1 || pass < 14) sm[k][a] = (c[k - 1][a] + 2 * c[k][a] + c[k + 1][a]) / 4;
        }
        rows.forEach((i, k) => {
          const d = [sm[k][0] - pts[k][0], sm[k][1] - pts[k][1], sm[k][2] - pts[k][2]];
          for (let jj = 0; jj < 6; jj++) {
            const j = side === 0 ? jj : NT - jj;
            const w = 1 - jj / 6;
            for (let a = 0; a < 3; a++) upperRows[i][j][a] += d[a] * w;
          }
        });
      }
    }
  }
  const upper = gridSurface(upperRows, false, false, centreOf);
  if (style === "boots") {
    // (Up to the shaft the boot's foot curls in over the top of the last, so it caught the light
    // from above while the shaft did not: it read lighter than the shaft, with a line where they
    // meet. Its shading is stood up toward the shaft's over the instep, up to the cut.)
    const cutY = ankleY + 0.045;
    const N = upper.normals, Pp = upper.positions;
    // (The top two centimetres drawn in a little under where the shaft laps over them, so the two
    // never lie in the same place and flicker through each other.)
    {
      let mx = 0, mz = 0, k = 0;
      for (let v = 0; v < Pp.length / 3; v++) {
        if (Math.abs(Pp[v * 3 + 1] - cutY) > 0.004) continue;
        mx += Pp[v * 3];
        mz += Pp[v * 3 + 2];
        k++;
      }
      if (k) {
        mx /= k;
        mz /= k;
        for (let v = 0; v < Pp.length / 3; v++) {
          const t = smooth(cutY - 0.03, cutY - 0.008, Pp[v * 3 + 1]);
          if (t <= 0) continue;
          const dx = Pp[v * 3] - mx, dz = Pp[v * 3 + 2] - mz;
          const l = Math.hypot(dx, dz) || 1;
          Pp[v * 3] -= (dx / l) * 0.005 * t;
          Pp[v * 3 + 2] -= (dz / l) * 0.005 * t;
        }
      }
    }
    for (let v = 0; v < Pp.length / 3; v++) {
      const k = smooth(cutY - 0.05, cutY - 0.004, Pp[v * 3 + 1]);
      if (k <= 0) continue;
      N[v * 3 + 1] *= 1 - 0.85 * k;
      const l = Math.hypot(N[v * 3], N[v * 3 + 1], N[v * 3 + 2]) || 1;
      for (let a = 0; a < 3; a++) N[v * 3 + a] /= l;
    }
  }
  // The opening's edge: down the outside from the heel to the throat, back up the inside.
  const openRows = rings.map((_, i) => i).filter((i) => cut[i] > 1e-4);
  const edge = [...openRows.map((i) => upperRows[i][0]), ...openRows.slice().reverse().map((i) => upperRows[i][NT])];
  const parts: ShoePart[] = [];
  const soleParts: { name: string; color: RGB; from: number; to: number; roughness: number }[] = [];

  // ---------------------------------------------------------------- the sole
  // The upper's footprint, stood up as a wall `welt` outside it, from `bottom(u)` to `top(u)`.
  const welt = style === "sneakers" ? 0.0035 : style === "boots" ? 0.003 : 0.0012;
  // (Each side's line smoothed along the shoe: taken ring by ring it followed every bulge of the
  // foot, and the sole's top edge waved along a sneaker's side.)
  const sideLine = (k: 1 | -1): number[] => {
    const line = rings.map((r) => r.cx + k * s * r.w);
    for (let pass = 0; pass < 12; pass++) {
      const c = line.slice();
      for (let i = 2; i < NU - 1; i++) line[i] = (c[i - 1] + 2 * c[i] + c[i + 1]) / 4;
    }
    return line;
  };
  const outer = sideLine(1), inner = sideLine(-1);
  const footprint: { x: number; z: number; u: number }[] = [];
  for (let i = 0; i <= NU; i++) footprint.push({ x: outer[i], z: zAt(i / NU), u: i / NU });
  for (let i = NU - 1; i >= 1; i--) footprint.push({ x: inner[i], z: zAt(i / NU), u: i / NU });
  const outline = footprint.map((p, k) => {
    const a = footprint[(k - 1 + footprint.length) % footprint.length], b = footprint[(k + 1) % footprint.length];
    // (Outward: the outline runs round the foot one way on the left, the other on the right.)
    let nx = (b.z - a.z) * s, nz = -(b.x - a.x) * s;
    const l = Math.hypot(nx, nz) || 1;
    nx /= l;
    nz /= l;
    return { ...p, nx, nz };
  });
  // (Kept round where the two sides meet at the heel and the toe.)
  for (let pass = 0; pass < 3; pass++) {
    const c = outline.map((o) => ({ ...o }));
    for (let k = 0; k < c.length; k++) {
      const a = c[(k - 1 + c.length) % c.length], b = c[(k + 1) % c.length];
      const nx = a.nx + 2 * c[k].nx + b.nx, nz = a.nz + 2 * c[k].nz + b.nz;
      const l = Math.hypot(nx, nz) || 1;
      outline[k].nx = nx / l;
      outline[k].nz = nz / l;
    }
  }
  const spring = (u: number): number => (style === "sneakers" ? 0.012 * smooth(0.72, 1.02, u) ** 1.5 : style === "flats" ? 0.003 * smooth(0.8, 1, u) : 0);
  // The foot's underside, as an even line: the most it rises near each point, smoothed. (Taken
  // as it is, the knuckles and the arch made the sole's top line wave.)
  const loLine = (() => {
    const raw = rings.map((r) => r.lo);
    // (A sneaker's or a boot's deep sole shows its top line along the whole shoe: taken over a
    // wider reach and smoothed longer, so the line is one gentle curve, not a wave.)
    const deep = style === "sneakers" || style === "boots";
    const reach = deep ? 12 : 5;
    const env = raw.map((_, i) => Math.max(...raw.slice(Math.max(0, i - reach), i + reach + 1)));
    for (let pass = 0; pass < (deep ? 40 : 8); pass++) {
      const c = env.slice();
      for (let i = 0; i <= NU; i++) env[i] = Math.max(raw[i], (c[Math.max(0, i - 1)] + 2 * c[i] + c[Math.min(NU, i + 1)]) / 4);
    }
    return env;
  })();
  const loAt = (u: number): number => {
    const f = Math.min(NU, Math.max(0, u * NU));
    const i = Math.min(NU - 1, Math.floor(f));
    return loLine[i] + (loLine[i + 1] - loLine[i]) * (f - i);
  };
  /** The highest the foot's underside comes, from the heel to the ball (or the ground, if higher). */
  const flat = Math.max(lift, ...loLine.slice(Math.round(NU * 0.05), Math.round(NU * 0.82)));
  const soleTop = (u: number): number => {
    const lo = loAt(Math.min(1, Math.max(0, u)));
    // (Never under the upper's lower edge, wherever the foot's underside rises off the ground.)
    // (A sneaker's midsole top is level from the heel to the ball, rising only into the toe's
    // bumper: following the foot's underside it dipped and rose along the side like a wave.)
    // (Rising only a little round the toe, over a longer run: the 11 mm rise over the last fifth
    // kicked the midsole's line up at the toe.)
    if (style === "sneakers") return flat + 0.007 + 0.005 * smooth(0.7, 1.0, u);
    if (style === "boots") return Math.max(lift, lo) + 0.006 + 0.003 * (1 - smooth(0.25, 0.32, u));
    // (Up over the upper's rounded lower edge, so no gap shows between the two.)
    return lo + 0.0045;
  };
  const soleBottom = (u: number): number => {
    if (style === "heels") return Math.max(0, loAt(Math.min(1, Math.max(0, u))) - 0.0045);
    return spring(u);
  };
  /** The sole wall between two fractions of its height; `cap` closes the bottom. */
  const soleBand = (from: number, to: number, cap: boolean, top: boolean): Surface => {
    const profile: [inset: number, at: number][] = [];
    const bev = 0.0018;
    if (from === 0) profile.push([bev * 0.8, 0], [0, 0.12]);
    else profile.push([0, from]);
    if (to === 1) profile.push([0, 0.88], [bev * 0.6, 1]);
    else profile.push([0, to]);
    if (top) profile.push([welt + 0.008, 1]);
    const rows = profile.map(([inset, at]) =>
      outline.map((o) => {
        const b = soleBottom(o.u), t = soleTop(o.u);
        const span = Math.max(0.002, t - b);
        // (A bevel never more than a quarter of a thin sole.)
        const ins = Math.min(inset, span * 0.25 + (inset > welt ? inset : 0));
        const y = b + Math.min(at, 1) * span;
        return [o.x + o.nx * (welt - ins), y, o.z + o.nz * (welt - ins)];
      }),
    );
    // Rows round the outline (closed); the bottom drawn in to the middle of the footprint.
    let cx = 0, cz = 0;
    for (const o of outline) {
      cx += o.x;
      cz += o.z;
    }
    cx /= outline.length;
    cz /= outline.length;
    if (cap) rows.unshift(outline.map((o) => [cx, soleBottom(o.u), cz]));
    const grid = rows.map((row) => row);
    const surface = gridSurface(grid, false, true, () => [cx, 0.5 * (soleBottom(0.5) + soleTop(0.5)), cz]);
    return surface;
  };

  if (style === "sneakers") {
    // A dark outsole under a deep white midsole that wraps up round the toe as a bumper.
    soleParts.push({ name: "outsole", color: tone(0.3), from: 0, to: 0.18, roughness: 0.9 }, { name: "midsole", color: white, from: 0.18, to: 1, roughness: 0.7 });
  } else if (style === "boots") {
    soleParts.push({ name: "sole", color: tone(0.32), from: 0, to: 1, roughness: 0.85 });
  } else {
    soleParts.push({ name: "sole", color: style === "heels" ? tone(0.45) : tone(0.55), from: 0, to: 1, roughness: 0.6 });
  }
  for (const part of soleParts) parts.push({ name: part.name, surface: soleBand(part.from, part.to, part.from === 0, part.to === 1), color: paint(part.color), roughness: part.roughness });

  // ---------------------------------------------------------------- the boot's shaft
  let shaft: { y0: number; cuff: number; rings: { c: number[]; r: number[]; y: number }[] } | null = null;
  const surfaces: Surface[] = [upper];
  if (style === "boots") {
    const under = input.bottom === "jeans" || input.bottom === "trousers" || input.bottom === "leggings";
    const cuff = under ? ankleY + 0.085 : input.knee[1] - 0.15;
    const y0 = ankleY + 0.045;
    // The opening's edge, as a radius round its middle at each angle: the shaft's first ring.
    const N = 48;
    let mx = 0, mz = 0;
    for (const p of edge) {
      mx += p[0];
      mz += p[2];
    }
    mx /= edge.length;
    mz /= edge.length;
    const radiusOf = (phi: number): number => {
      // The edge seen from its middle: the far end of the ray at `phi` that crosses it.
      const dx = Math.cos(phi), dz = Math.sin(phi);
      let best = 0;
      for (let k = 0; k < edge.length; k++) {
        const a = edge[k], b = edge[(k + 1) % edge.length];
        const ax = a[0] - mx, az = a[2] - mz, bx = b[0] - mx, bz = b[2] - mz;
        const ex = bx - ax, ez = bz - az;
        const den = dx * ez - dz * ex;
        if (Math.abs(den) < 1e-12) continue;
        const t = (ax * ez - az * ex) / den, v = (ax * dz - az * dx) / den;
        if (t > 0 && v >= 0 && v <= 1) best = Math.max(best, t);
      }
      return best;
    };
    const base = Array.from({ length: N }, (_, j) => radiusOf((j / N) * Math.PI * 2));
    const heights: number[] = [];
    for (let y = y0; y < cuff; y += 0.008) heights.push(y);
    heights.push(cuff);
    const leg = heights.map((y) => legRing(skin, s, y, N, 0.0045 + 0.002 * smooth(y0, cuff, y)));
    const ringsUp = heights.map((y, k) => {
      const t = smooth(y0, y0 + 0.06, y);
      const c = [mx + (leg[k].c[0] - mx) * t, y, mz + (leg[k].c[2] - mz) * t];
      // (Never inside the leg: the larger of the two as it rises.)
      const r = base.map((b, j) => {
        const want = b + (leg[k].r[j] - b) * t;
        return Math.max(want, leg[k].r[j] + (c[0] - leg[k].c[0]) * 0);
      });
      return { c, r, y };
    });
    // Smoothed up the shaft, so the calf's own small forms do not show.
    for (let pass = 0; pass < 3; pass++)
      for (let k = 1; k < ringsUp.length - 1; k++)
        for (let j = 0; j < N; j++) ringsUp[k].r[j] = Math.max(ringsUp[k].r[j], (ringsUp[k - 1].r[j] + ringsUp[k + 1].r[j]) / 2);
    // (The rings' middles too: taken from each level's own outline they jittered from one level to
    // the next, and the shaft read as stacked bands.)
    for (let pass = 0; pass < 8; pass++) {
      const before = ringsUp.map((ring) => ring.c.slice());
      for (let k = 1; k < ringsUp.length; k++) {
        const up = before[Math.min(ringsUp.length - 1, k + 1)], down = before[k - 1];
        for (const a of [0, 2]) ringsUp[k].c[a] = (down[a] + 2 * before[k][a] + up[a]) / 4;
      }
    }
    // (Then evened out, round and up, so the leather runs in one clean line.)
    for (let pass = 0; pass < 6; pass++) {
      const before = ringsUp.map((ring) => ring.r.slice());
      for (let k = 1; k < ringsUp.length; k++)
        for (let j = 0; j < N; j++) {
          const up = before[Math.min(ringsUp.length - 1, k + 1)][j], down = before[k - 1][j];
          const round = (before[k][(j + N - 1) % N] + before[k][(j + 1) % N]) / 2;
          ringsUp[k].r[j] = (2 * before[k][j] + up + down) / 4 * 0.6 + round * 0.4;
        }
    }
    const rows = ringsUp.map(({ c, r }) => r.map((rad, j) => [c[0] + Math.cos((j / N) * Math.PI * 2) * rad, c[1], c[2] + Math.sin((j / N) * Math.PI * 2) * rad]));
    // A rolled top: out and down over the cuff.
    const topRing = ringsUp[ringsUp.length - 1];
    for (const [out, down] of [[0.0018, 0.0012], [0.003, 0.004], [0.0024, 0.0075], [0.0006, 0.009]] as const)
      rows.push(topRing.r.map((rad, j) => [topRing.c[0] + Math.cos((j / N) * Math.PI * 2) * (rad + out), cuff + 0.002 - down + 0.004, topRing.c[2] + Math.sin((j / N) * Math.PI * 2) * (rad + out)]));
    // (The lining inside the cuff, a little way down.)
    rows.push(topRing.r.map((rad, j) => [topRing.c[0] + Math.cos((j / N) * Math.PI * 2) * (rad - 0.002), cuff - 0.01, topRing.c[2] + Math.sin((j / N) * Math.PI * 2) * (rad - 0.002)]));
    // The first ring sits on the foot's opening, lapping just over its edge.
    // (Well over it, and lower: the foot's leather curls in over the last's top to the opening, and a
    // shaft standing just on the edge left that curl as a ledge, a line round the ankle.)
    rows[0] = rows[0].map((p) => [mx + (p[0] - mx) * 1.07, p[1] - 0.011, mz + (p[2] - mz) * 1.07]);
    if (rows.length > 3) rows[1] = rows[1].map((p) => [mx + (p[0] - mx) * 1.03, p[1] - 0.002, mz + (p[2] - mz) * 1.03]);
    const shaftSurface = gridSurface(rows, false, true, (i) => (i < ringsUp.length ? ringsUp[i].c : topRing.c));
    {
      // (Its lowest few centimetres tilted up a little, as the foot's leather is where they meet:
      // the shaft, square to the light from above, read darker than the foot with a line between.)
      const Nn = shaftSurface.normals, Pp = shaftSurface.positions;
      for (let v = 0; v < Pp.length / 3; v++) {
        const k = 1 - smooth(y0, y0 + 0.09, Pp[v * 3 + 1]);
        if (k <= 0 || Pp[v * 3 + 1] > cuff - 0.012) continue;
        Nn[v * 3 + 1] += 0.4 * k;
        const l = Math.hypot(Nn[v * 3], Nn[v * 3 + 1], Nn[v * 3 + 2]) || 1;
        for (let a = 0; a < 3; a++) Nn[v * 3 + a] /= l;
      }
    }
    surfaces.push(shaftSurface);
    shaft = { y0, cuff, rings: ringsUp };
    // A seam up the back of the shaft.
    const back = ringsUp.map(({ c, r }) => {
      const j = Math.round(N * 0.75) % N;
      const phi = (j / N) * Math.PI * 2;
      return [c[0] + Math.cos(phi) * (r[j] + 0.0006), c[1], c[2] + Math.sin(phi) * (r[j] + 0.0006)];
    });
    // (Three points to each ring, so the cord bends smoothly with the calf.)
    const seam = back.flatMap((p, k) => (k + 1 < back.length ? [0, 1, 2].map((q) => p.map((v, a) => v + ((back[k + 1][a] - v) * q) / 3)) : [p]));
    parts.push({ name: "seam", surface: tube(seam, 0.0011, false, 8, 0.0011, [0, 0, 1]), color: paint(tone(0.7)), roughness: 0.6 });
  }
  parts.push({ name: style, surface: merge(surfaces), color: paint(shoe), roughness: style === "heels" ? 0.32 : style === "flats" ? 0.45 : style === "boots" ? 0.6 : 0.62, twoSided: true });

  // ---------------------------------------------------------------- details
  /** A patch over the upper between `from(θ)` and `to(θ)` along it, across θ0..θ1, `off` out from it. */
  const patch = (from: (theta: number) => number, to: (theta: number) => number, theta0: number, theta1: number, off: number, nu = 24, nt = 20): Surface => {
    const rows: number[][][] = [];
    for (let i = 0; i <= nu; i++) {
      const row: number[][] = [];
      for (let j = 0; j <= nt; j++) {
        const theta = theta0 + ((theta1 - theta0) * j) / nt;
        const u = from(theta) + ((to(theta) - from(theta)) * i) / nu;
        // (The patch's edges come down onto the upper, so they show as a lip, never a gap.)
        const edgeIn = Math.min(i, nu - i, j, nt - j) === 0 ? 0.35 : 1;
        row.push(lastAt(Math.min(0.999, Math.max(0.001, u)), theta, off * edgeIn));
      }
      rows.push(row);
    }
    return gridSurface(rows, false, false, (i) => {
      const u = Math.min(0.999, Math.max(0.001, (from(0) + to(0)) / 2 + (i / nu - 0.5) * 0.01));
      const r = ring(u);
      return [r.cx, (r.lo + r.hi) / 2, zAt(u)];
    });
  };
  const edgeTube = (r: number, rh = r) => tube(edge.map((p) => p.slice()), r, true, 8, rh);

  if (style === "sneakers") {
    // A toe cap, a tongue up the throat, eyestays either side of it, laces across, a padded collar.
    const capBack = (theta: number) => 0.76 + 0.035 * (1 - Math.cos(theta * 0.55));
    parts.push({ name: "toecap", surface: patch(capBack, () => 1.002, -2.55, 2.55, 0.0008, 22, 40), color: paint(tone(0.86)), roughness: 0.6 });
    parts.push({ name: "tongue", surface: patch(() => 0.26, () => 0.72, -0.42, 0.42, 0.0016, 26, 10), color: paint(tone(0.9)), roughness: 0.75 });
    for (const side of [1, -1]) {
      const a = side > 0 ? 0.36 : -0.8, b = side > 0 ? 0.8 : -0.36;
      parts.push({ name: "eyestay", surface: patch((t) => 0.37 + 0.02 * Math.abs(t), () => 0.72, a, b, 0.0011, 20, 8), color: paint(tone(0.7)), roughness: 0.6 });
    }
    const lace = shoe.r + shoe.g + shoe.b > 1.5 ? tone(0.45) : white;
    const cords: Surface[] = [];
    for (let k = 0; k < 5; k++) {
      const u = 0.44 + (0.69 - 0.44) * (k / 4);
      const path: number[][] = [];
      for (let q = 0; q <= 12; q++) {
        const theta = -0.62 + (1.24 * q) / 12;
        path.push(lastAt(u + 0.006 * Math.cos(theta * 2.5), theta, 0.0026 + 0.0008 * Math.cos((theta / 0.62) * (Math.PI / 2))));
      }
      cords.push(tube(path, 0.0012, false, 6, 0.0012));
    }
    parts.push({ name: "laces", surface: merge(cords), color: paint(lace), roughness: 0.85 });
    parts.push({ name: "collar", surface: edgeTube(0.0035, 0.0045), color: paint(tone(0.62)), roughness: 0.7 });
  } else if (style === "flats" || style === "heels") {
    parts.push({ name: "edge", surface: edgeTube(0.0012), color: paint(tone(0.8)), roughness: 0.45 });
  } else if (style === "boots") {
    // A welt where the shaft is sewn onto the foot, so the join reads as made, not as a step.
    // (Thin and in the boot's own tone: darker, it drew the join as a line round the ankle.)
    parts.push({ name: "welt", surface: tube(edge.map((p) => [p[0], p[1] - 0.0025, p[2]]), 0.0009, true, 8, 0.0009), color: paint(tone(0.97)), roughness: 0.6 });
  }
  if (style === "flats") {
    // A small bow on the vamp.
    const at = lastAt(0.72, 0, 0.002);
    const bow: Surface[] = [];
    for (const side of [1, -1]) {
      const path: number[][] = [];
      for (let q = 0; q < 24; q++) {
        const a = (q / 24) * Math.PI * 2;
        path.push([at[0] + side * (0.006 + 0.0045 * Math.cos(a)), at[1] + 0.0012 + 0.0008 * Math.sin(a), at[2] + 0.0035 * Math.sin(a)]);
      }
      bow.push(tube(path, 0.0014, true, 8));
    }
    bow.push(tube([[at[0] - 0.002, at[1] + 0.0015, at[2]], [at[0] + 0.002, at[1] + 0.0015, at[2]]], 0.002, false, 8));
    parts.push({ name: "bow", surface: merge(bow), color: paint(tone(0.62)), roughness: 0.4 });
  }
  if (style === "heels") {
    // A slim heel under the back of the heel, tapering to a small top-piece on the ground.
    const uHeel = 0.085;
    const r = ring(uHeel);
    const topY = soleBottom(uHeel) + 0.001;
    const backZ = zAt(0.02);
    const post: number[][][] = [];
    const rows = 10;
    for (let i = 0; i <= rows; i++) {
      const t = i / rows;
      const y = topY + (0.0005 - topY) * t;
      // (Wide where it meets the shoe, flaring along the heel's underside; a thin stem below.)
      const half = 0.0042 + (r.w * 0.55 - 0.0042) * Math.pow(1 - t, 3);
      const depth = 0.0045 + 0.012 * Math.pow(1 - t, 3);
      const cz = backZ + 0.008 + 0.004 * t + depth * 0.6;
      const ring2: number[][] = [];
      for (let k = 0; k < 12; k++) {
        const a = (k / 12) * Math.PI * 2;
        ring2.push([r.cx + spow(Math.cos(a), 0.7) * half, y, cz + spow(Math.sin(a), 0.7) * depth]);
      }
      post.push(ring2);
    }
    post.push(post[post.length - 1].map(() => [r.cx, 0.0005, backZ + 0.012 + 0.0045 * 0.6]));
    parts.push({ name: "heel", surface: gridSurface(post, false, true, (i) => [r.cx, post[Math.min(i, rows)][0][1], backZ + 0.014]), color: paint(tone(0.85)), roughness: 0.32 });
    // An ankle strap, and a strip up the back joining it to the counter.
    const strapY = ankleY + 0.018;
    const N = 40;
    const legAt = legRing(skin, s, strapY, N, 0.0018);
    const strapPath = legAt.r.map((rad, j) => [legAt.c[0] + Math.cos((j / N) * Math.PI * 2) * rad, strapY, legAt.c[2] + Math.sin((j / N) * Math.PI * 2) * rad]);
    parts.push({ name: "strap", surface: tube(strapPath, 0.0016, true, 8, 0.0042), color: paint(shoe), roughness: 0.32 });
    const backTop = upperRows[0][0];
    const jBack = Math.round(N * 0.75) % N;
    const stay: number[][] = [];
    for (let q = 0; q <= 14; q++) {
      const y = backTop[1] - 0.003 + (strapY - backTop[1] + 0.003) * (q / 14);
      const ringAt = legRing(skin, s, Math.min(y, strapY), N, 0.0016);
      stay.push([ringAt.c[0] + Math.cos((jBack / N) * Math.PI * 2) * ringAt.r[jBack], y, ringAt.c[2] + Math.sin((jBack / N) * Math.PI * 2) * ringAt.r[jBack]]);
    }
    // (Each level's outline jitters: smoothed, the strip runs straight up the heel, not in kinks.)
    for (let pass = 0; pass < 6; pass++) {
      const c = stay.map((p) => p.slice());
      for (let q = 1; q < stay.length - 1; q++) for (const a of [0, 2]) stay[q][a] = (c[q - 1][a] + 2 * c[q][a] + c[q + 1][a]) / 4;
    }
    parts.push({ name: "stay", surface: tube(stay, 0.0055, false, 12, 0.0014, [0, 0, 1]), color: paint(shoe), roughness: 0.32 });
  }

  const inside = (x: number, y: number, z: number): boolean => {
    if (shaft && y >= shaft.y0 - 0.004) {
      if (y > shaft.cuff - 0.012) return false;
      const k = Math.min(shaft.rings.length - 1, Math.max(0, Math.round((y - shaft.y0) / 0.008)));
      const { c, r } = shaft.rings[k];
      const phi = Math.atan2(z - c[2], x - c[0]);
      const j = Math.round((((phi / (Math.PI * 2)) % 1) + 1) * r.length) % r.length;
      return Math.hypot(x - c[0], z - c[2]) < r[j] - 0.0015;
    }
    // (A little behind the last's end too, taken as its first ring: the back of the heel stood just
    // out of the fitted last and showed through a flat's heel in patches.)
    // (Up to about a centimetre behind it: the heel's skin came out past a flat's counter.)
    const u = Math.max(1e-4, (z - z0) / (z1 - z0));
    if ((z - z0) / (z1 - z0) <= -0.1 || u >= 1) return false;
    if (y > topline(u) - 0.002) return false;
    const rr = ring(u);
    if (rr.w <= 0 || rr.hi <= rr.lo) return false;
    const mid = (rr.lo + rr.hi) / 2, hh = (rr.hi - rr.lo) / 2;
    const dy = (y - mid) / hh;
    if (open) {
      // (Under the opening, wherever the cut was rounded off: not hidden, or the lining showed through.)
      const f = Math.min(NU, Math.max(0, u * NU));
      const i = Math.min(NU - 1, Math.floor(f));
      const c = cut[i] + (cut[i + 1] - cut[i]) * (f - i);
      if (c > 1e-4 && Math.atan2(Math.abs(x - rr.cx) / rr.w, dy) < c + 0.15) return false;
    }
    const v = Math.pow(Math.abs(x - rr.cx) / rr.w, dy > 0 ? NX : NXB) + Math.pow(Math.abs(dy), dy > 0 ? NTOP : NBOT);
    // (Somewhat past the last too: where the foot stood out of the fitted last, at the heel and the
    // sides of a flat, its skin broke through the shoe in ragged patches.)
    // (Further still low down, where the shoe's wall is: the heel and the outer side of the foot
    // stand wider than the fitted last there, and broke through a flat's or a pump's counter.)
    return v < (dy < 0.25 ? 8 : 1.3);
  };
  return { parts, inside };
}
