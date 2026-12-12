import type { CityAnchor, Vec2 } from './model.ts';

export function dist(a: Vec2, b: Vec2): number {
  return Math.hypot(b.x - a.x, b.z - a.z);
}

export function finite(value: number): boolean {
  return Number.isFinite(value);
}

export function finitePoint(point: Vec2): boolean {
  return finite(point.x) && finite(point.z);
}

export function projectT(a: Vec2, b: Vec2, point: Vec2): number {
  const abx = b.x - a.x;
  const abz = b.z - a.z;
  const len2 = abx * abx + abz * abz;
  if (len2 < 1e-12) return 0;
  return ((point.x - a.x) * abx + (point.z - a.z) * abz) / len2;
}

export function distToSegment(a: Vec2, b: Vec2, point: Vec2): number {
  const t = Math.min(1, Math.max(0, projectT(a, b, point)));
  const x = a.x + (b.x - a.x) * t;
  const z = a.z + (b.z - a.z) * t;
  return Math.hypot(point.x - x, point.z - z);
}

export function lerp(a: Vec2, b: Vec2, t: number): Vec2 {
  return { x: a.x + (b.x - a.x) * t, z: a.z + (b.z - a.z) * t };
}

/** Proper crossing. Shared endpoints and T-junctions are not crossings. */
export function segmentsCross(a: Vec2, b: Vec2, c: Vec2, d: Vec2): boolean {
  const abx = b.x - a.x;
  const abz = b.z - a.z;
  const c1 = abx * (c.z - a.z) - abz * (c.x - a.x);
  const c2 = abx * (d.z - a.z) - abz * (d.x - a.x);
  const cdx = d.x - c.x;
  const cdz = d.z - c.z;
  const d1 = cdx * (a.z - c.z) - cdz * (a.x - c.x);
  const d2 = cdx * (b.z - c.z) - cdz * (b.x - c.x);
  const eps = 1e-8;
  if (Math.abs(c1) <= eps || Math.abs(c2) <= eps || Math.abs(d1) <= eps || Math.abs(d2) <= eps) return false;
  return c1 * c2 < 0 && d1 * d2 < 0;
}

export function collinearOverlap(a: Vec2, b: Vec2, c: Vec2, d: Vec2, clearance: number): boolean {
  const abx = b.x - a.x;
  const abz = b.z - a.z;
  const len = Math.hypot(abx, abz);
  if (len < 1e-8) return false;
  const ux = abx / len;
  const uz = abz / len;
  const px = -uz;
  const pz = ux;
  const distC = Math.abs((c.x - a.x) * px + (c.z - a.z) * pz);
  const distD = Math.abs((d.x - a.x) * px + (d.z - a.z) * pz);
  if (distC > clearance || distD > clearance) return false;
  const proj = (point: Vec2) => (point.x - a.x) * ux + (point.z - a.z) * uz;
  const c0 = proj(c);
  const c1 = proj(d);
  const lo = Math.max(0, Math.min(c0, c1));
  const hi = Math.min(len, Math.max(c0, c1));
  return hi - lo > 0.05;
}

export function polygonArea(poly: readonly Vec2[]): number {
  let sum = 0;
  for (let i = 0; i < poly.length; i += 1) {
    const a = poly[i];
    const b = poly[(i + 1) % poly.length];
    if (!a || !b) continue;
    sum += a.x * b.z - b.x * a.z;
  }
  return sum / 2;
}

export function centroid(poly: readonly Vec2[]): Vec2 {
  if (poly.length === 0) return { x: 0, z: 0 };
  let x = 0;
  let z = 0;
  for (const point of poly) {
    x += point.x;
    z += point.z;
  }
  return { x: x / poly.length, z: z / poly.length };
}

export function pointInPolygon(point: Vec2, poly: readonly Vec2[]): boolean {
  let inside = false;
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i, i += 1) {
    const a = poly[j];
    const b = poly[i];
    if (!a || !b) continue;
    if (distToSegment(a, b, point) <= 1e-6) return true;
    const crosses = a.z > point.z !== b.z > point.z;
    if (!crosses) continue;
    const x = ((b.x - a.x) * (point.z - a.z)) / (b.z - a.z) + a.x;
    if (point.x < x) inside = !inside;
  }
  return inside;
}

/** Local household point to the city plane. This TypeScript module uses Three.js rotation.y. The Godot project does not. */
export function localToCity(anchor: CityAnchor, point: Vec2): Vec2 {
  const c = Math.cos(anchor.yaw);
  const s = Math.sin(anchor.yaw);
  return {
    x: anchor.x + point.x * c + point.z * s,
    z: anchor.z - point.x * s + point.z * c,
  };
}

export function cityToLocal(anchor: CityAnchor, point: Vec2): Vec2 {
  const dx = point.x - anchor.x;
  const dz = point.z - anchor.z;
  const c = Math.cos(anchor.yaw);
  const s = Math.sin(anchor.yaw);
  return { x: dx * c - dz * s, z: dx * s + dz * c };
}

export function wallFrame(a: Vec2, b: Vec2): { length: number; ux: number; uz: number; yaw: number } | undefined {
  const length = dist(a, b);
  if (length < 1e-8) return undefined;
  return {
    length,
    ux: (b.x - a.x) / length,
    uz: (b.z - a.z) / length,
    yaw: Math.atan2(b.x - a.x, b.z - a.z),
  };
}

export function pointAlong(a: Vec2, b: Vec2, along: number): Vec2 | undefined {
  const frame = wallFrame(a, b);
  if (!frame) return undefined;
  return { x: a.x + frame.ux * along, z: a.z + frame.uz * along };
}
