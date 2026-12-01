/**
 * Sculpting by distance field.
 *
 * A figure is described as rounded volumes that melt into one another. The
 * volumes are sampled on a grid and the zero surface is meshed, so a body is
 * one continuous skin instead of parts pushed together.
 */

/** Math.hypot, without its slow handling of many arguments: a hot path. */
function hyp(a: number, b: number, c = 0): number {
  return Math.sqrt(a * a + b * b + c * c);
}

export type V3 = readonly [number, number, number];

export type Shape = {
  min: V3;
  max: V3;
  dist: (x: number, y: number, z: number) => number;
};

export type OpMode = "add" | "sub" | "and";

export type Op = {
  shape: Shape;
  mode: OpMode;
  /** Blend width in metres. Zero is a hard edge. */
  k: number;
};

export type Field = {
  nx: number;
  ny: number;
  nz: number;
  cell: number;
  ox: number;
  oy: number;
  oz: number;
  data: Float32Array;
};

export type Surface = {
  positions: Float32Array;
  normals: Float32Array;
  indices: Uint32Array;
};

const FAR = 1e3;
const UNBOUNDED_MIN: V3 = [-FAR, -FAR, -FAR];
const UNBOUNDED_MAX: V3 = [FAR, FAR, FAR];

export function smin(a: number, b: number, k: number): number {
  if (k <= 0) return a < b ? a : b;
  const h = Math.max(k - Math.abs(a - b), 0) / k;
  return (a < b ? a : b) - h * h * k * 0.25;
}

export function smax(a: number, b: number, k: number): number {
  return -smin(-a, -b, k);
}

export function sphere(c: V3, r: number): Shape {
  const [cx, cy, cz] = c;
  return {
    min: [cx - r, cy - r, cz - r],
    max: [cx + r, cy + r, cz + r],
    dist: (x, y, z) => hyp(x - cx, y - cy, z - cz) - r,
  };
}

/** Rows of a rotation applied X, then Y, then Z. */
function rotation(rot: V3): number[] {
  const [ax, ay, az] = rot;
  const cx = Math.cos(ax), sx = Math.sin(ax);
  const cy = Math.cos(ay), sy = Math.sin(ay);
  const cz = Math.cos(az), sz = Math.sin(az);
  return [
    cz * cy, cz * sy * sx - sz * cx, cz * sy * cx + sz * sx,
    sz * cy, sz * sy * sx + cz * cx, sz * sy * cx - cz * sx,
    -sy, cy * sx, cy * cx,
  ];
}

export function ellipsoid(c: V3, r: V3, rot?: V3): Shape {
  const [cx, cy, cz] = c;
  const [rx, ry, rz] = r;
  const m = rot ? rotation(rot) : [1, 0, 0, 0, 1, 0, 0, 0, 1];
  const ex = Math.hypot(m[0] * rx, m[1] * ry, m[2] * rz);
  const ey = Math.hypot(m[3] * rx, m[4] * ry, m[5] * rz);
  const ez = Math.hypot(m[6] * rx, m[7] * ry, m[8] * rz);
  const small = Math.min(rx, ry, rz);
  const ix = 1 / rx, iy = 1 / ry, iz = 1 / rz;
  return {
    min: [cx - ex, cy - ey, cz - ez],
    max: [cx + ex, cy + ey, cz + ez],
    dist: (x, y, z) => {
      const dx = x - cx, dy = y - cy, dz = z - cz;
      // Into the ellipsoid's own axes: multiply by the transpose.
      const lx = (m[0] * dx + m[3] * dy + m[6] * dz) * ix;
      const ly = (m[1] * dx + m[4] * dy + m[7] * dz) * iy;
      const lz = (m[2] * dx + m[5] * dy + m[8] * dz) * iz;
      const k0 = hyp(lx, ly, lz);
      const k1 = hyp(lx * ix, ly * iy, lz * iz);
      if (k1 < 1e-9) return -small;
      return (k0 * (k0 - 1)) / k1;
    },
  };
}

/** A capsule whose two ends may have different radii. */
export function cone(a: V3, b: V3, ra: number, rb: number): Shape {
  const [ax, ay, az] = a;
  const bax = b[0] - ax, bay = b[1] - ay, baz = b[2] - az;
  const l2 = bax * bax + bay * bay + baz * baz;
  const rr = ra - rb;
  const a2 = l2 - rr * rr;
  const il2 = 1 / Math.max(l2, 1e-12);
  const r = Math.max(ra, rb);
  return {
    min: [Math.min(ax, b[0]) - r, Math.min(ay, b[1]) - r, Math.min(az, b[2]) - r],
    max: [Math.max(ax, b[0]) + r, Math.max(ay, b[1]) + r, Math.max(az, b[2]) + r],
    dist: (x, y, z) => {
      const px = x - ax, py = y - ay, pz = z - az;
      const yy = px * bax + py * bay + pz * baz;
      const zz = yy - l2;
      const qx = px * l2 - bax * yy, qy = py * l2 - bay * yy, qz = pz * l2 - baz * yy;
      const x2 = qx * qx + qy * qy + qz * qz;
      const y2 = yy * yy * l2;
      const z2 = zz * zz * l2;
      const k = Math.sign(rr) * rr * rr * x2;
      if (Math.sign(zz) * a2 * z2 > k) return Math.sqrt(x2 + z2) * il2 - rb;
      if (Math.sign(yy) * a2 * y2 < k) return Math.sqrt(x2 + y2) * il2 - ra;
      return (Math.sqrt(x2 * a2 * il2) + yy * rr) * il2 - ra;
    },
  };
}

/** Scale a shape about a point. The distance stays a safe underestimate. */
export function stretch(shape: Shape, c: V3, s: V3): Shape {
  const [cx, cy, cz] = c;
  const [sx, sy, sz] = s;
  const least = Math.min(sx, sy, sz);
  return {
    min: [cx + (shape.min[0] - cx) * sx, cy + (shape.min[1] - cy) * sy, cz + (shape.min[2] - cz) * sz],
    max: [cx + (shape.max[0] - cx) * sx, cy + (shape.max[1] - cy) * sy, cz + (shape.max[2] - cz) * sz],
    dist: (x, y, z) => shape.dist(cx + (x - cx) / sx, cy + (y - cy) / sy, cz + (z - cz) / sz) * least,
  };
}

/** A rounded box, optionally turned. */
export function box(c: V3, half: V3, round = 0, rot?: V3): Shape {
  const [cx, cy, cz] = c;
  const hx = half[0] - round, hy = half[1] - round, hz = half[2] - round;
  const m = rot ? rotation(rot) : [1, 0, 0, 0, 1, 0, 0, 0, 1];
  const reach = Math.hypot(half[0], half[1], half[2]);
  return {
    min: [cx - reach, cy - reach, cz - reach],
    max: [cx + reach, cy + reach, cz + reach],
    dist: (x, y, z) => {
      const dx = x - cx, dy = y - cy, dz = z - cz;
      const qx = Math.abs(m[0] * dx + m[3] * dy + m[6] * dz) - hx;
      const qy = Math.abs(m[1] * dx + m[4] * dy + m[7] * dz) - hy;
      const qz = Math.abs(m[2] * dx + m[5] * dy + m[8] * dz) - hz;
      const outside = hyp(Math.max(qx, 0), Math.max(qy, 0), Math.max(qz, 0));
      return outside + Math.min(Math.max(qx, qy, qz), 0) - round;
    },
  };
}

export type Station = { y: number; rx: number; rz: number; cx?: number; cz?: number };

function catmull(p0: number, p1: number, p2: number, p3: number, t: number): number {
  const t2 = t * t, t3 = t2 * t;
  return 0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (3 * p1 - p0 - 3 * p2 + p3) * t3);
}

/**
 * A column whose oval cross-section changes smoothly with height, for a torso
 * or a skirt. Stations are listed from the bottom up; the ends are rounded.
 */
export function loft(stations: readonly Station[]): Shape {
  const n = stations.length;
  const at = (i: number): Station => stations[Math.min(n - 1, Math.max(0, i))];
  const y0 = stations[0].y, y1 = stations[n - 1].y;
  let wide = 0, deep = 0, left = 0, back = 0;
  for (const s of stations) {
    wide = Math.max(wide, s.rx * 1.08);
    deep = Math.max(deep, s.rz * 1.08);
    left = Math.max(left, Math.abs(s.cx ?? 0));
    back = Math.max(back, Math.abs(s.cz ?? 0));
  }
  const section = (y: number): [number, number, number, number] => {
    let i = 0;
    while (i < n - 2 && y > stations[i + 1].y) i++;
    const a = stations[i], b = stations[i + 1];
    const t = Math.min(1, Math.max(0, (y - a.y) / (b.y - a.y)));
    const p = at(i - 1), q = at(i + 2);
    return [
      Math.max(0.004, catmull(p.rx, a.rx, b.rx, q.rx, t)),
      Math.max(0.004, catmull(p.rz, a.rz, b.rz, q.rz, t)),
      catmull(p.cx ?? 0, a.cx ?? 0, b.cx ?? 0, q.cx ?? 0, t),
      catmull(p.cz ?? 0, a.cz ?? 0, b.cz ?? 0, q.cz ?? 0, t),
    ];
  };
  return {
    min: [-wide - left, y0 - at(0).rz, -deep - back],
    max: [wide + left, y1 + at(n - 1).rz, deep + back],
    dist: (x, y, z) => {
      const yc = Math.min(y1, Math.max(y0, y));
      const [rx, rz, cx, cz] = section(yc);
      const lx = (x - cx) / rx, lz = (z - cz) / rz;
      const k0 = hyp(lx, lz);
      const k1 = hyp(lx / rx, lz / rz);
      const flat = k1 < 1e-9 ? -Math.min(rx, rz) : (k0 * (k0 - 1)) / k1;
      if (y === yc) return flat;
      // Past an end the column closes like a dome.
      const dy = Math.abs(y - yc);
      const inner = flat + Math.min(rx, rz);
      return hyp(Math.max(inner, 0), dy) - Math.min(rx, rz);
    },
  };
}

/** A shape with no useful bounds, such as a cutting plane. */
export function region(dist: (x: number, y: number, z: number) => number): Shape {
  return { min: UNBOUNDED_MIN, max: UNBOUNDED_MAX, dist };
}

/** Everything behind a plane. `normal` points out of the kept side. */
export function halfSpace(point: V3, normal: V3): Shape {
  const len = Math.hypot(normal[0], normal[1], normal[2]) || 1;
  const nx = normal[0] / len, ny = normal[1] / len, nz = normal[2] / len;
  const d = point[0] * nx + point[1] * ny + point[2] * nz;
  return region((x, y, z) => x * nx + y * ny + z * nz - d);
}

export function unionOf(shapes: readonly Shape[], k = 0): Shape {
  const min: [number, number, number] = [FAR, FAR, FAR];
  const max: [number, number, number] = [-FAR, -FAR, -FAR];
  for (const shape of shapes) {
    for (let a = 0; a < 3; a++) {
      min[a] = Math.min(min[a], shape.min[a] - k);
      max[a] = Math.max(max[a], shape.max[a] + k);
    }
  }
  return {
    min,
    max,
    dist: (x, y, z) => {
      let d = FAR;
      for (const shape of shapes) d = smin(d, shape.dist(x, y, z), k);
      return d;
    },
  };
}

export function createField(min: V3, max: V3, cell: number): Field {
  const nx = Math.ceil((max[0] - min[0]) / cell) + 1;
  const ny = Math.ceil((max[1] - min[1]) / cell) + 1;
  const nz = Math.ceil((max[2] - min[2]) / cell) + 1;
  const data = new Float32Array(nx * ny * nz).fill(FAR);
  return { nx, ny, nz, cell, ox: min[0], oy: min[1], oz: min[2], data };
}

function span(lo: number, hi: number, origin: number, cell: number, count: number): [number, number] {
  const a = Math.max(0, Math.floor((lo - origin) / cell));
  const b = Math.min(count - 1, Math.ceil((hi - origin) / cell));
  return [a, b];
}

export function applyOp(f: Field, op: Op): void {
  const { nx, ny, cell, ox, oy, oz, data } = f;
  const { shape, mode, k } = op;
  const pad = k + cell * 2;
  const [i0, i1] = span(shape.min[0] - pad, shape.max[0] + pad, ox, cell, nx);
  const [j0, j1] = span(shape.min[1] - pad, shape.max[1] + pad, oy, cell, ny);
  const [k0, k1] = span(shape.min[2] - pad, shape.max[2] + pad, oz, cell, f.nz);
  const reach = k + cell * 3;
  for (let kk = k0; kk <= k1; kk++) {
    const z = oz + kk * cell;
    for (let j = j0; j <= j1; j++) {
      const y = oy + j * cell;
      let at = i0 + j * nx + kk * nx * ny;
      for (let i = i0; i <= i1; i++, at++) {
        const d = data[at];
        if (mode === "add") {
          data[at] = smin(d, shape.dist(ox + i * cell, y, z), k);
        } else if (d < reach) {
          // Cutting only matters at or under the surface.
          const s = shape.dist(ox + i * cell, y, z);
          data[at] = mode === "sub" ? smax(d, -s, k) : smax(d, s, k);
        }
      }
    }
  }
}

export function buildField(min: V3, max: V3, cell: number, ops: readonly Op[]): Field {
  const f = createField(min, max, cell);
  for (const op of ops) applyOp(f, op);
  return f;
}

export function mapField(f: Field, fn: (d: number, x: number, y: number, z: number) => number, reach = FAR): void {
  const { nx, ny, nz, cell, ox, oy, oz, data } = f;
  let at = 0;
  for (let k = 0; k < nz; k++) {
    const z = oz + k * cell;
    for (let j = 0; j < ny; j++) {
      const y = oy + j * cell;
      for (let i = 0; i < nx; i++, at++) {
        const d = data[at];
        if (d < reach) data[at] = fn(d, ox + i * cell, y, z);
      }
    }
  }
}

export function cloneField(f: Field): Field {
  return { ...f, data: new Float32Array(f.data) };
}

/** Copy the slab of a field between two heights. Cells outside it are dropped. */
export function sliceField(f: Field, yMin: number, yMax: number): Field {
  const j0 = Math.max(0, Math.floor((yMin - f.oy) / f.cell));
  const j1 = Math.min(f.ny - 1, Math.ceil((yMax - f.oy) / f.cell));
  const ny = j1 - j0 + 1;
  const data = new Float32Array(f.nx * ny * f.nz);
  const row = f.nx;
  for (let k = 0; k < f.nz; k++) {
    for (let j = 0; j < ny; j++) {
      const from = (j + j0) * row + k * row * f.ny;
      data.set(f.data.subarray(from, from + row), j * row + k * row * ny);
    }
  }
  return { ...f, ny, oy: f.oy + j0 * f.cell, data };
}

export function sample(f: Field, x: number, y: number, z: number): number {
  const { nx, ny, nz, cell, data } = f;
  const gx = Math.min(Math.max((x - f.ox) / cell, 0), nx - 1.001);
  const gy = Math.min(Math.max((y - f.oy) / cell, 0), ny - 1.001);
  const gz = Math.min(Math.max((z - f.oz) / cell, 0), nz - 1.001);
  const i = Math.floor(gx), j = Math.floor(gy), k = Math.floor(gz);
  const tx = gx - i, ty = gy - j, tz = gz - k;
  const at = i + j * nx + k * nx * ny;
  const sy = nx, sz = nx * ny;
  const a = data[at] + (data[at + 1] - data[at]) * tx;
  const b = data[at + sy] + (data[at + sy + 1] - data[at + sy]) * tx;
  const c = data[at + sz] + (data[at + sz + 1] - data[at + sz]) * tx;
  const d = data[at + sz + sy] + (data[at + sz + sy + 1] - data[at + sz + sy]) * tx;
  const ab = a + (b - a) * ty;
  const cd = c + (d - c) * ty;
  return ab + (cd - ab) * tz;
}

/**
 * How shut-in a surface point is, from 0 in the open to 1 deep in a crease.
 * Steps out along the normal and counts how soon the field closes in again.
 */
export function occlusion(f: Field, x: number, y: number, z: number, nx: number, ny: number, nz: number, reach: number): number {
  let shut = 0;
  for (let i = 1; i <= 4; i++) {
    const d = (reach * i) / 4;
    const open = sample(f, x + nx * d, y + ny * d, z + nz * d);
    shut += Math.max(0, d - open) / d / (i + 1);
  }
  return Math.min(1, shut * 1.15);
}

const CORNER = [
  [0, 0, 0], [1, 0, 0], [0, 1, 0], [1, 1, 0],
  [0, 0, 1], [1, 0, 1], [0, 1, 1], [1, 1, 1],
] as const;

const EDGES = [
  [0, 1], [2, 3], [4, 5], [6, 7],
  [0, 2], [1, 3], [4, 6], [5, 7],
  [0, 4], [1, 5], [2, 6], [3, 7],
] as const;

/**
 * Surface nets: one vertex in every cell the surface passes through, placed
 * at the mean of the crossings on that cell's edges.
 */
export function meshField(f: Field): Surface {
  const { nx, ny, nz, cell, ox, oy, oz, data } = f;
  const sy = nx, sz = nx * ny;
  const offsets = CORNER.map(([a, b, c]) => a + b * sy + c * sz);
  const cellVertex = new Int32Array(nx * ny * nz).fill(-1);
  const pos: number[] = [];
  const v = new Float64Array(8);

  for (let k = 0; k < nz - 1; k++) {
    for (let j = 0; j < ny - 1; j++) {
      let base = j * sy + k * sz;
      for (let i = 0; i < nx - 1; i++, base++) {
        let mask = 0;
        for (let c = 0; c < 8; c++) {
          const value = data[base + offsets[c]];
          v[c] = value;
          if (value < 0) mask |= 1 << c;
        }
        if (mask === 0 || mask === 255) continue;
        let px = 0, py = 0, pz = 0, count = 0;
        for (const [a, b] of EDGES) {
          const va = v[a], vb = v[b];
          if (va < 0 === vb < 0) continue;
          const t = va / (va - vb);
          const ca = CORNER[a], cb = CORNER[b];
          px += ca[0] + (cb[0] - ca[0]) * t;
          py += ca[1] + (cb[1] - ca[1]) * t;
          pz += ca[2] + (cb[2] - ca[2]) * t;
          count++;
        }
        cellVertex[base] = pos.length / 3;
        pos.push(ox + (i + px / count) * cell, oy + (j + py / count) * cell, oz + (k + pz / count) * cell);
      }
    }
  }

  const positions = new Float32Array(pos);
  const normals = new Float32Array(pos.length);
  const h = cell;
  for (let n = 0; n < positions.length; n += 3) {
    const x = positions[n], y = positions[n + 1], z = positions[n + 2];
    const gx = sample(f, x + h, y, z) - sample(f, x - h, y, z);
    const gy = sample(f, x, y + h, z) - sample(f, x, y - h, z);
    const gz = sample(f, x, y, z + h) - sample(f, x, y, z - h);
    const len = Math.hypot(gx, gy, gz) || 1;
    normals[n] = gx / len;
    normals[n + 1] = gy / len;
    normals[n + 2] = gz / len;
  }

  const idx: number[] = [];
  const quad = (a: number, b: number, c: number, d: number, flip: boolean) => {
    if (a < 0 || b < 0 || c < 0 || d < 0) return;
    if (flip) idx.push(a, c, b, a, d, c);
    else idx.push(a, b, c, a, c, d);
  };
  for (let k = 1; k < nz - 1; k++) {
    for (let j = 1; j < ny - 1; j++) {
      let at = 1 + j * sy + k * sz;
      for (let i = 1; i < nx - 1; i++, at++) {
        const inside = data[at] < 0;
        if (inside !== data[at + 1] < 0) {
          quad(cellVertex[at - sy - sz], cellVertex[at - sz], cellVertex[at], cellVertex[at - sy], !inside);
        }
        if (inside !== data[at + sy] < 0) {
          quad(cellVertex[at - 1 - sz], cellVertex[at - 1], cellVertex[at], cellVertex[at - sz], !inside);
        }
        if (inside !== data[at + sz] < 0) {
          quad(cellVertex[at - 1 - sy], cellVertex[at - sy], cellVertex[at], cellVertex[at - 1], !inside);
        }
      }
    }
  }
  return { positions, normals, indices: new Uint32Array(idx) };
}

/**
 * Sharpen the cut edges of a surface meshed from `final` = smax(`shell`, `cut`).
 * Surface nets round a cut to the grid, so a neckline or hem comes out ragged at the
 * cell's scale. Vertices near the cut are moved onto it, and those on both the cut
 * and the shell onto their crease, by alternating Newton steps; normals are then
 * taken from the shell on the outside and from the cut on the edge's face.
 */
export function crispEdges(surface: Surface, shell: Field, cut: (x: number, y: number, z: number) => number, final: Field): Surface {
  const { positions, normals } = surface;
  const cell = final.cell;
  const h = cell * 0.25;
  const near = cell * 1.6;
  const grad = (fn: (x: number, y: number, z: number) => number, x: number, y: number, z: number, out: number[]): void => {
    out[0] = (fn(x + h, y, z) - fn(x - h, y, z)) / (2 * h);
    out[1] = (fn(x, y + h, z) - fn(x, y - h, z)) / (2 * h);
    out[2] = (fn(x, y, z + h) - fn(x, y, z - h)) / (2 * h);
  };
  const shellAt = (x: number, y: number, z: number): number => sample(shell, x, y, z);
  const g = [0, 0, 0];
  const out = new Float32Array(positions);
  const nor = new Float32Array(normals);
  for (let n = 0; n < positions.length; n += 3) {
    let x = positions[n], y = positions[n + 1], z = positions[n + 2];
    const c0 = cut(x, y, z);
    if (c0 < -near || c0 > near) continue;
    // Not where something was added over the cut (a hood, a collar): that surface is not the cut's.
    if (Math.abs(sample(final, x, y, z) - Math.max(shellAt(x, y, z), c0)) > cell * 0.5) continue;
    {
      // Only a real edge: past it the cut is open. (A cut made as a union of pieces is
      // zero along the seams between them too, with cloth on both sides.)
      grad(cut, x, y, z, g);
      const l = Math.hypot(g[0], g[1], g[2]);
      // (Measured a cell past the cut's own zero, not past the vertex: a vertex up to a cell and
      // a half inside the cut would otherwise land on the zero and read as no edge at all.)
      const past = cell - c0 / l;
      if (l < 1e-6 || cut(x + (g[0] / l) * past, y + (g[1] / l) * past, z + (g[2] / l) * past) < cell * 0.3) continue;
    }
    const ox = x, oy = y, oz = z;
    let onShell = false;
    for (let it = 0; it < 4; it++) {
      const c = cut(x, y, z);
      grad(cut, x, y, z, g);
      let l2 = g[0] * g[0] + g[1] * g[1] + g[2] * g[2];
      if (l2 > 1e-8) {
        x -= (c * g[0]) / l2;
        y -= (c * g[1]) / l2;
        z -= (c * g[2]) / l2;
      }
      const s = shellAt(x, y, z);
      if (s > -near * 0.5 && s < near) {
        onShell = true;
        grad(shellAt, x, y, z, g);
        l2 = g[0] * g[0] + g[1] * g[1] + g[2] * g[2];
        if (l2 > 1e-8) {
          x -= (s * g[0]) / l2;
          y -= (s * g[1]) / l2;
          z -= (s * g[2]) / l2;
        }
      }
    }
    // A step that runs off (a corner of the cut, a thin piece) leaves the vertex where it was.
    if (!Number.isFinite(x + y + z) || Math.hypot(x - ox, y - oy, z - oz) > cell * 1.5) continue;
    out[n] = x;
    out[n + 1] = y;
    out[n + 2] = z;
    // The outer face keeps the shell's normal right up to the edge; the edge's own face takes the cut's.
    const s = shellAt(x, y, z), c = cut(x, y, z);
    grad(onShell && s > -cell * 0.3 && c < -cell * 0.05 ? shellAt : (fx, fy, fz) => sample(final, fx, fy, fz), x, y, z, g);
    const l = Math.hypot(g[0], g[1], g[2]) || 1;
    nor[n] = g[0] / l;
    nor[n + 1] = g[1] / l;
    nor[n + 2] = g[2] / l;
  }
  return { positions: out, normals: nor, indices: surface.indices };
}

/** Drop triangles whose corners all fail `keep`, then drop the orphaned vertices. */
export function trimSurface(surface: Surface, keep: (x: number, y: number, z: number) => boolean): Surface {
  const { positions, normals, indices } = surface;
  const count = positions.length / 3;
  const kept = new Uint8Array(count);
  for (let i = 0; i < count; i++) kept[i] = keep(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]) ? 1 : 0;
  const remap = new Int32Array(count).fill(-1);
  const outPos: number[] = [];
  const outNor: number[] = [];
  const outIdx: number[] = [];
  const use = (i: number): number => {
    if (remap[i] < 0) {
      remap[i] = outPos.length / 3;
      outPos.push(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
      outNor.push(normals[i * 3], normals[i * 3 + 1], normals[i * 3 + 2]);
    }
    return remap[i];
  };
  for (let t = 0; t < indices.length; t += 3) {
    const a = indices[t], b = indices[t + 1], c = indices[t + 2];
    if (!kept[a] && !kept[b] && !kept[c]) continue;
    outIdx.push(use(a), use(b), use(c));
  }
  return { positions: new Float32Array(outPos), normals: new Float32Array(outNor), indices: new Uint32Array(outIdx) };
}

/**
 * Drop the small loose pieces of a surface: islands with fewer than `fraction`
 * of its triangles (and fewer than `most`). Cutting cloth from a field can leave
 * crumbs, such as a ring of cuff carried past the wrist.
 */
export function dropCrumbs(surface: Surface, fraction = 0.015, most = 400): Surface {
  const { positions, normals, indices } = surface;
  const count = positions.length / 3;
  const parent = new Int32Array(count);
  for (let i = 0; i < count; i++) parent[i] = i;
  const find = (i: number): number => {
    while (parent[i] !== i) {
      parent[i] = parent[parent[i]];
      i = parent[i];
    }
    return i;
  };
  for (let t = 0; t < indices.length; t += 3) {
    const a = find(indices[t]), b = find(indices[t + 1]), c = find(indices[t + 2]);
    parent[b] = a;
    parent[find(c)] = a;
  }
  const size = new Map<number, number>();
  for (let t = 0; t < indices.length; t += 3) {
    const r = find(indices[t]);
    size.set(r, (size.get(r) ?? 0) + 1);
  }
  const limit = Math.min(most, (indices.length / 3) * fraction);
  if (![...size.values()].some((n) => n < limit)) return surface;
  const kept: number[] = [];
  for (let t = 0; t < indices.length; t += 3) if ((size.get(find(indices[t])) ?? 0) >= limit) kept.push(indices[t], indices[t + 1], indices[t + 2]);
  return { positions, normals, indices: new Uint32Array(kept) };
}
