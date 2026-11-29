import { createField, smax, smin, type Field, type Op, type V3 } from "./field";

/**
 * The same sculpting as buildField, for fine grids: each shape is first measured
 * once per small block of cells, and blocks it cannot change are passed over.
 *
 * A block far outside a shape only needs the shape's distance as a lower bound
 * (values well away from any surface never reach the mesh or the shading), and a
 * block deep inside what is already solid needs no more added to it.
 */
const BLOCK = 4;
/** Distances beyond this from a surface are kept only roughly. */
const BAND = 0.05;
/** Depth inside a solid past which an added shape is not worth measuring. */
const DEEP = 0.02;

function applyBlocked(f: Field, op: Op): void {
  const { nx, ny, nz, cell, ox, oy, oz, data } = f;
  const { shape, mode, k } = op;
  const pad = k + cell * 2;
  const lo = (v: number, o: number, n: number): number => Math.max(0, Math.min(n - 1, Math.floor((v - o) / cell)));
  const hi = (v: number, o: number, n: number): number => Math.max(0, Math.min(n - 1, Math.ceil((v - o) / cell)));
  const i0 = lo(shape.min[0] - pad, ox, nx), i1 = hi(shape.max[0] + pad, ox, nx);
  const j0 = lo(shape.min[1] - pad, oy, ny), j1 = hi(shape.max[1] + pad, oy, ny);
  const k0 = lo(shape.min[2] - pad, oz, nz), k1 = hi(shape.max[2] + pad, oz, nz);
  const reach = k + cell * 3;
  const plane = nx * ny;
  for (let bk = k0; bk <= k1; bk += BLOCK) {
    const ek = Math.min(k1, bk + BLOCK - 1);
    for (let bj = j0; bj <= j1; bj += BLOCK) {
      const ej = Math.min(j1, bj + BLOCK - 1);
      for (let bi = i0; bi <= i1; bi += BLOCK) {
        const ei = Math.min(i1, bi + BLOCK - 1);
        // The shape measured at the block's middle bounds it everywhere in the block.
        const cx = ox + ((bi + ei) / 2) * cell, cy = oy + ((bj + ej) / 2) * cell, cz = oz + ((bk + ek) / 2) * cell;
        const half = 0.5 * cell * Math.hypot(ei - bi, ej - bj, ek - bk);
        const near = shape.dist(cx, cy, cz) - half;
        if (mode === "add") {
          if (near > BAND) {
            // Far outside the shape: it can only matter where nothing nearer is yet.
            for (let kk = bk; kk <= ek; kk++)
              for (let j = bj; j <= ej; j++) {
                let at = bi + j * nx + kk * plane;
                for (let i = bi; i <= ei; i++, at++) if (data[at] > near - k) data[at] = smin(data[at], near, k);
              }
            continue;
          }
          for (let kk = bk; kk <= ek; kk++) {
            const z = oz + kk * cell;
            for (let j = bj; j <= ej; j++) {
              const y = oy + j * cell;
              let at = bi + j * nx + kk * plane;
              for (let i = bi; i <= ei; i++, at++) {
                const d = data[at];
                if (d < -k - DEEP || d < near - k) continue;
                data[at] = smin(d, shape.dist(ox + i * cell, y, z), k);
              }
            }
          }
        } else {
          for (let kk = bk; kk <= ek; kk++) {
            const z = oz + kk * cell;
            for (let j = bj; j <= ej; j++) {
              const y = oy + j * cell;
              let at = bi + j * nx + kk * plane;
              for (let i = bi; i <= ei; i++, at++) {
                const d = data[at];
                // Cutting only matters at or under the surface, and only where the cut reaches.
                if (d >= reach) continue;
                if (mode === "sub" && -near < d - k) continue;
                const s = shape.dist(ox + i * cell, y, z);
                data[at] = mode === "sub" ? smax(d, -s, k) : smax(d, s, k);
              }
            }
          }
        }
      }
    }
  }
}

export function buildFieldBlocked(min: V3, max: V3, cell: number, ops: readonly Op[]): Field {
  const f = createField(min, max, cell);
  for (const op of ops) applyBlocked(f, op);
  return f;
}
