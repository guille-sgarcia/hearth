import type { Shape } from "./field";

/** Math.hypot, without its slow handling of many arguments: a hot path. */
function hyp(a: number, b: number, c = 0): number {
  return Math.sqrt(a * a + b * b + c * c);
}

/**
 * One station of the head's column: half-width, depth in front of and behind
 * the centre line, where that centre sits, and how square the section is
 * (2 is an oval; more flattens the front of the face and the sides of the jaw).
 * `taper` narrows the front of the section toward its tip, so a low section is a
 * U seen from above: wide at the angles of the jaw and narrow at the chin.
 */
export type HeadStation = { y: number; rx: number; front: number; back: number; cz: number; square: number; taper?: number };

/**
 * The column of the face: a section set at each height and passed through
 * smoothly between them. Each section is wider than deep or deeper than wide,
 * can reach further forward than back, and can be squarer than an oval, so a
 * single shape carries the chin, the jaw back to its angle, the cheeks and brow.
 */
export function headColumn(stations: readonly HeadStation[], topEnd = 0.03): Shape {
  const n = stations.length;
  const at = (i: number): HeadStation => stations[Math.min(n - 1, Math.max(0, i))];
  const y0 = stations[0].y, y1 = stations[n - 1].y;
  let wide = 0, fore = -1, aft = 1;
  for (const s of stations) {
    wide = Math.max(wide, s.rx * 1.05);
    fore = Math.max(fore, s.cz + s.front * 1.05);
    aft = Math.min(aft, s.cz - s.back * 1.05);
  }
  // A cubic through the stations whose slopes are taken per metre of height, not
  // per segment, so stations unevenly spaced still meet with no crease between them.
  const slope = (key: keyof HeadStation, i: number): number => {
    const a = at(i - 1), b = at(i + 1);
    const dy = b.y - a.y;
    return dy > 1e-9 ? ((b[key] ?? 0) - (a[key] ?? 0)) / dy : 0;
  };
  const lerp = (key: keyof HeadStation, i: number, t: number): number => {
    const a = at(i), b = at(i + 1);
    const h = b.y - a.y;
    const t2 = t * t, t3 = t2 * t;
    return (2 * t3 - 3 * t2 + 1) * (a[key] ?? 0) + (t3 - 2 * t2 + t) * h * slope(key, i) + (-2 * t3 + 3 * t2) * (b[key] ?? 0) + (t3 - t2) * h * slope(key, i + 1);
  };
  // The bottom closes round; the top stops short, under the dome of the skull.
  const ends = [Math.min(stations[0].rx, stations[0].front, 0.011), topEnd];
  const cache = { y: NaN, rx: 0, cz: 0, front: 0, back: 0, p: 2, taper: 0 };
  return {
    // Room round the column, so shapes melted into it later still see its distance.
    min: [-wide - 0.03, y0 - ends[0] - 0.03, aft - 0.03],
    max: [wide + 0.03, y1 + ends[1] + 0.03, fore + 0.03],
    dist: (x, y, z) => {
      const yc = Math.min(y1, Math.max(y0, y));
      // The grid visits a whole row at one height, so keep the last section.
      if (yc !== cache.y) {
        let i = 0;
        while (i < n - 2 && yc > stations[i + 1].y) i++;
        const t = Math.min(1, Math.max(0, (yc - stations[i].y) / (stations[i + 1].y - stations[i].y)));
        cache.y = yc;
        cache.rx = Math.max(0.003, lerp("rx", i, t));
        cache.cz = lerp("cz", i, t);
        cache.front = Math.max(0.003, lerp("front", i, t));
        cache.back = Math.max(0.003, lerp("back", i, t));
        cache.p = lerp("square", i, t);
        cache.taper = Math.max(0, lerp("taper", i, t));
      }
      const { cz, p } = cache;
      const dz = z - cz;
      const rz = dz > 0 ? cache.front : cache.back;
      // The taper eases in from the widest point and eases off toward the very
      // tip, smoothly at both ends, so the front stays round and leaves no crease.
      const u = dz > 0 ? Math.min(1, dz / rz) : 0;
      const rx = cache.rx * (1 - cache.taper * 0.85 * u * u * (3 - 2 * u));
      // A blend of the round (2) and the squarer (4) norm stands in for the power p;
      // each is turned into a distance by dividing by its slope.
      const lx = Math.abs(x) / rx, lz = Math.abs(dz) / rz;
      const lx2 = lx * lx, lz2 = lz * lz;
      const k2 = Math.sqrt(lx2 + lz2);
      let flat: number;
      if (k2 < 1e-6) flat = -Math.min(rx, rz);
      else {
        const round = (k2 - 1) / Math.max(1e-9, hyp(lx / rx, lz / rz) / k2);
        const k4 = Math.sqrt(Math.sqrt(lx2 * lx2 + lz2 * lz2));
        const c = 1 / (k4 * k4 * k4);
        const square = (k4 - 1) / Math.max(1e-9, hyp((lx2 * lx * c) / rx, (lz2 * lz * c) / rz));
        const w = (p - 2) / 2;
        flat = round + (square - round) * w;
      }
      if (y === yc) return flat;
      const end = y < y0 ? ends[0] : ends[1];
      const inner = flat + end;
      return hyp(Math.max(inner, 0), Math.abs(y - yc)) - end;
    },
  };
}
