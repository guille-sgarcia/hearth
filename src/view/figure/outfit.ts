import type { Appearance, ShoeStyle } from "../../sim/appearance";
import type { RenderLook } from "../../sim/look/render";
import { BONE, type BodyPlan } from "./body";
import {
  applyOp, box, cloneField, cone, crispEdges, ellipsoid, loft, mapField, meshField, sample, sliceField, smax, smin, unionOf,
  type Field, type Shape, type Surface,
} from "./field";

/**
 * Clothes are cut from the body they are worn on: the body's own surface is
 * pushed out by the cloth's thickness and kept only inside the garment's
 * outline. A sweater therefore fits a heavy and a slight person alike.
 */

type RGB = { r: number; g: number; b: number };

export type GarmentMesh = {
  name: string;
  surface: Surface;
  /** The field the surface was meshed from, for shading its creases. */
  field: Field;
  color: (x: number, y: number, z: number, out: RGB) => void;
  /** Overrides the body's bone weights, for cloth that hangs free. */
  weights?: (x: number, y: number, z: number, bones: number[], weights: number[]) => void;
  roughness: number;
  /** Fine drawing on the cloth: stitched rows, side seams, a print. */
  detail?: { rows?: number[]; seam?: number; goldThread?: boolean; print?: { y: number; size: number; half: number }; jeans?: JeansCut; band?: Band };
  /** A single sheet (a collar), drawn from both sides. */
  twoSided?: boolean;
  /** Cloth below `from` swings; it is free by `length` further down. */
  sway?: { from: number; length: number };
};

/** Where a pair of jeans draws its fly, pockets and yoke (rest body space): see `ClothDetail.jeans`. */
export type JeansCut = { band: number; crotch: number; front: number; back: number; side: number };

/** A belt or sash round the cloth between two heights, drawn crisp by the material (vertex colour is too coarse); clear of a buckle `skip` wide at the front. */
export type Band = { lo: number; hi: number; color: RGB; skip?: number };

export type Outfit = {
  garments: GarmentMesh[];
  /** True where skin is well under cloth and need not be drawn. */
  covered: (x: number, y: number, z: number) => boolean;
  /** The colours the garments are painted from (changed in place to recolour). */
  palette: Palette;
  /** Each belt's buckle: its middle on the strap at the front (body frame), and the belt's leather. */
  buckles: Buckle[];
};

/** A belt's buckle, made in metal over the strap (wear/buckle.ts). */
export type Buckle = { at: [number, number, number]; width: number; height: number; belt: string };

const LIFT: Record<ShoeStyle, number> = { sneakers: 0.015, flats: 0.008, heels: 0.055, boots: 0.016, barefoot: 0 };

/** How far the shoe raises the heel off the ground. */
export function shoeLift(style: ShoeStyle): number {
  return LIFT[style];
}

function hex(color: string): RGB {
  const n = parseInt(color.slice(1), 16);
  const lin = (v: number): number => {
    const c = v / 255;
    return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
  };
  return { r: lin((n >> 16) & 255), g: lin((n >> 8) & 255), b: lin(n & 255) };
}

// Shades and blends are live views of the colours they are made from, read when the
// cloth is painted, so a recolour (the palette's colours changed in place) carries through.
export function shade(c: RGB, by: number): RGB {
  return { get r() { return c.r * by; }, get g() { return c.g * by; }, get b() { return c.b * by; } };
}

function blend(a: RGB, b: RGB, t: number): RGB {
  return { get r() { return a.r + (b.r - a.r) * t; }, get g() { return a.g + (b.g - a.g) * t; }, get b() { return a.b + (b.b - a.b) * t; } };
}

/** The look's cloth colours, linear. A figure recolours by changing these in place and repainting. */
export type Palette = { top: RGB; accent: RGB; bottom: RGB; shoes: RGB };

export function paletteOf(look: Appearance): Palette {
  return { top: hex(look.top), accent: hex(look.topAccent), bottom: hex(look.bottom), shoes: hex(look.shoes) };
}

function put(out: RGB, c: RGB): void {
  out.r = c.r;
  out.g = c.g;
  out.b = c.b;
}

const step = (lo: number, hi: number, v: number): number => {
  const t = Math.min(1, Math.max(0, (v - lo) / (hi - lo)));
  return t * t * (3 - 2 * t);
};

export type Weigh = (x: number, y: number, z: number, bones: number[], weights: number[]) => void;

/** `weigh` gives the body's own bone weights near a point, for cloth that follows the skin. */
export function buildOutfit(look: Appearance, plan: BodyPlan, body: Field, weigh: Weigh): Outfit {
  const m = plan.marks;
  const sin = Math.sin(m.armAngle);
  const cos = Math.cos(m.armAngle);
  // The arm's axis runs from the shoulder joint; necklines and armholes are set from the top of the shoulder.
  const [sx, shoulderJointY, sz] = m.shoulder;
  const sy = m.shoulderY;
  const armLength = Math.hypot(m.elbow[0] - sx, m.elbow[1] - shoulderJointY) + Math.hypot(m.wrist[0] - m.elbow[0], m.wrist[1] - m.elbow[1]);

  /** Distance along the arm from the shoulder, and from the arm's axis. */
  const arm = (x: number, y: number, z: number): [along: number, radial: number] => {
    const dx = Math.abs(x) - sx, dy = y - shoulderJointY, dz = z - sz;
    const along = dx * sin - dy * cos;
    return [along, Math.sqrt(Math.max(0, dx * dx + dy * dy + dz * dz - along * along))];
  };
  // (The upper arm's own soft and muscle keys thicken it past what the weight slider allows for:
  // about 11 and 8 mm of radius at full reach. Without the room the sleeve's hem was cut as torso.)
  const regional = look as Partial<RenderLook>;
  const armGrow = Math.max(0, 0.022 * ((regional.upperArmFat ?? 0.5) - 0.5) + 0.017 * ((regional.upperArmMuscle ?? 0.5) - 0.5));
  const tube = 0.066 + 0.02 * Math.max(m.fat, 0) + armGrow * 1.2;
  const armZone = (x: number, y: number, z: number): number => {
    const [along, radial] = arm(x, y, z);
    return Math.max(radial - tube, -(along + 0.004));
  };

  const garments: GarmentMesh[] = [];
  const buckles: Buckle[] = [];
  /** Set by a collar: how much light reaches cloth under and just outside its edge. */
  let collarShade: ((x: number, y: number, z: number) => number) | null = null;
  const covers: ((x: number, y: number, z: number) => number)[] = [];

  /** Push the body out by `thick`, then keep what lies inside `outline`. */
  const cutCloth = (
    thick: (x: number, y: number, z: number) => number,
    outline: (x: number, y: number, z: number) => number,
    extras: { shape: Shape; k: number; inside?: boolean }[] = [],
    span: [low: number, high: number] = [-1, 9],
    hem = 0.004,
    bridge = 0,
  ): Field => {
    // Only the slab of the body the garment covers is worked on.
    const f = sliceField(body, span[0] - 0.04, span[1] + 0.04);
    mapField(f, (d, x, y, z) => d - thick(x, y, z), 0.08);
    for (const extra of extras) if (extra.inside) applyOp(f, { shape: extra.shape, mode: "add", k: extra.k });
    if (bridge > 0) bridgeChest(f, bridge);
    const shell = cloneField(f);
    mapField(f, (d, x, y, z) => smax(d, outline(x, y, z), hem), 0.05);
    for (const extra of extras) if (!extra.inside) applyOp(f, { shape: extra.shape, mode: "add", k: extra.k });
    // (Pieces added over the cut, like a hood's roll, are not snapped onto it: that drew points where they cross it.)
    const over = extras.filter((extra) => !extra.inside);
    const near = (shape: Shape, x: number, y: number, z: number, r: number): boolean =>
      x > shape.min[0] - r && x < shape.max[0] + r && y > shape.min[1] - r && y < shape.max[1] + r && z > shape.min[2] - r && z < shape.max[2] + r && shape.dist(x, y, z) < r;
    const snap = over.length ? (x: number, y: number, z: number): number => (over.some((extra) => near(extra.shape, x, y, z, extra.k + 0.006)) ? -1 : outline(x, y, z)) : outline;
    cuts.set(f, { shell, outline: snap });
    return f;
  };
  /**
   * Cloth over the chest is stretched across it, not painted on: it bridges the hollow between
   * the breasts, falls from the fullest point instead of tucking under it, and is smoothed so
   * no small form of the skin shows through.
   */
  const bridgeChest = (f: Field, fall: number, passes = 3): void => {
    const { nx, ny, nz, cell, ox, oy, oz, data } = f;
    const sxy = nx * ny;
    const yLo = Math.max(m.waistY - 0.03, m.ribY - 0.16), yHi = sy - 0.06, zLo = -0.01, xHi = m.chestHalf * 0.92;
    const j0 = Math.max(1, Math.ceil((yLo - oy) / cell)), j1 = Math.min(ny - 2, Math.floor((yHi - oy) / cell));
    const k0 = Math.max(1, Math.ceil((zLo - oz) / cell)), k1 = nz - 2;
    const i0 = Math.max(1, Math.ceil((-xHi - ox) / cell)), i1 = Math.min(nx - 2, Math.floor((xHi - ox) / cell));
    if (j0 >= j1 || i0 >= i1) return;
    // Smoothed, a few passes over the front of the chest, fading out toward the region's edges.
    const tmp = new Float32Array(data.length);
    const smooth = (passes: number): void => {
      for (let pass = 0; pass < passes; pass++) {
        tmp.set(data);
        for (let k = k0; k <= k1; k++)
          for (let j = j0; j <= j1; j++)
            for (let i = i0; i <= i1; i++) {
              const at = i + j * nx + k * sxy;
              const d = tmp[at];
              if (d > 0.03) continue;
              const avg = (tmp[at - 1] + tmp[at + 1] + tmp[at - nx] + tmp[at + nx] + tmp[at - sxy] + tmp[at + sxy] + 2 * d) / 8;
              const x = ox + i * cell, y = oy + j * cell;
              const w = step(xHi, xHi - 0.03, Math.abs(x)) * step(yLo, yLo + 0.04, y) * step(yHi, yHi - 0.04, y);
              data[at] = d + (avg - d) * w;
            }
      }
    };
    smooth(passes);
    // Across the cleavage: toward the centre line the cloth comes in no faster than this slope.
    const across = 0.4 * cell;
    // (Below the waist the cloth comes back to the body by the hips, so a long hem is not held off the lap.)
    const downAt = Array.from({ length: ny }, (_, j) => cell * (fall + (1.4 - fall) * step(m.waistY, m.hipY + 0.02, oy + j * cell)));
    for (let k = k0; k <= k1; k++)
      for (let j = j0; j <= j1; j++) {
        const row = j * nx + k * sxy;
        const mid = Math.round(-ox / cell);
        for (let i = i0 + 1; i <= mid; i++) data[row + i] = Math.min(data[row + i], data[row + i - 1] + across);
        for (let i = i1 - 1; i >= mid; i--) data[row + i] = Math.min(data[row + i], data[row + i + 1] + across);
      }
    // Down from the fullest point: the cloth falls nearly straight instead of following the underside.
    for (let k = k0; k <= k1; k++)
      for (let i = i0; i <= i1; i++)
        for (let j = j1 - 1; j >= 1; j--) {
          const at = i + j * nx + k * sxy;
          data[at] = Math.min(data[at], data[at + nx] + downAt[j]);
        }
    // And again after: the fall meets the upper slope of the bust in a corner, which read as a
    // point at the apex; a few passes round it into one soft plane.
    smooth(4);
  };
  /** The cloth's surface, its cut edges made crisp (see `crispEdges`). */
  const cuts = new Map<Field, { shell: Field; outline: (x: number, y: number, z: number) => number }>();
  const meshCloth = (f: Field): Surface => {
    const cut = cuts.get(f);
    const surface = meshField(f);
    return cut ? crispEdges(surface, cut.shell, cut.outline, f) : surface;
  };

  const palette = paletteOf(look);
  const { top, accent, bottom } = palette;

  // ---------------------------------------------------------------- tops
  const style = look.topStyle;
  const fem = m.feminine;
  // Nothing worn on the body climbs past the root of the neck (on a short neck the jaw is close above).
  const collarTop = Math.min(sy + 0.07, m.headPivot[1] - 0.075);
  // Collar flaps and the hood are set from the base of the neck (Hearth's sculpt had it just over the shoulders).
  const ny = m.neckBase[1] - 0.012;
  // Necklines are placed from the base of the neck, front to back.
  const nz = m.neckBase[2];
  const neck = {
    crew: ellipsoid([0, sy + 0.058, nz + 0.018], [m.neckRadius + 0.026, 0.058, m.neckRadius + 0.03]),
    scoop: ellipsoid([0, sy + 0.04, nz + 0.064], [m.neckRadius + 0.036, 0.085, 0.085]),
    vee: box([0, sy + 0.05, nz + 0.114], [0.062, 0.062, 0.1], 0, [0, 0, Math.PI / 4]),
  };
  const hemAt = {
    hip: m.hipY + 0.012,
    // Over a skirt a long top stops above the flare instead of being pushed out by it.
    low: look.bottomStyle === "mini" || look.bottomStyle === "skirt" ? m.hipY + 0.022 : m.hipY - 0.03,
    crop: m.waistY + 0.035,
  };
  const armhole = (x: number, y: number, z: number): number => {
    const dx = (Math.abs(x) - (sx + 0.012)) / 0.058, dy = (y - (sy - 0.035)) / 0.09, dz = (z - sz) / 0.1;
    return (Math.hypot(dx, dy, dz) - 1) * 0.058;
  };

  type TopSpec = {
    name: string;
    thick: number;
    hem: number;
    /** Sleeve length along the arm. Zero or less is sleeveless. */
    sleeve: number;
    neck: Shape[];
    band: number;
    color: RGB;
    trim: RGB;
    openFront?: boolean;
    loose?: number;
    /** 0 clings to the waist; 1 hangs straight from the chest to the hem. */
    drape?: number;
    extras?: { shape: Shape; k: number; inside?: boolean }[];
    roughness?: number;
    /** Overrides the cloth's bone weights. */
    weights?: Weigh;
    paint?: (x: number, y: number, z: number, out: RGB) => void;
  };

  const makeTop = (spec: TopSpec): void => {
    const sleeveless = spec.sleeve <= 0;
    const outline = (x: number, y: number, z: number): number => {
      const zone = armZone(x, y, z);
      let d = Math.max(spec.hem - y, -zone);
      if (sleeveless) d = Math.max(d, -armhole(x, y, z));
      else d = Math.min(d, Math.max(zone, arm(x, y, z)[0] - spec.sleeve));
      // (Joined smoothly to the neckline, so the two never meet in a notch.)
      d = smax(d, y - collarTop, 0.012);
      // Nothing in front of the throat above the neckline: on a heavy jaw the underside of the
      // chin comes down past the crew opening's front, and cloth would follow it there.
      d = smax(d, smin(y - (sy + 0.035), z - (nz + m.neckRadius * 0.8), 0.012), 0.012);
      for (const hole of spec.neck) d = Math.max(d, -hole.dist(x, y, z));
      if (spec.openFront && z > 0) {
        // The front edges fall apart toward the hem.
        const gap = 0.02 + 0.045 * step(sy - 0.1, sy + 0.06, y) + 0.012 * step(spec.hem + 0.2, spec.hem, y);
        d = Math.max(d, gap - Math.abs(x));
      }
      return d;
    };
    const loose = spec.loose ?? 0;
    const thick = (x: number, y: number, z: number): number => {
      // (The arm's zone, worked out once per cell: it was the dearest part of cutting a top.)
      const zone = armZone(x, y, z);
      let t = spec.thick * (zone < 0 ? 0.8 : 1);
      if (y > sy - 0.16) {
        // A neckline lies close on the neck: the cloth thins to a turned edge over its last 2 cm,
        // so the cut's face is a fine line on the skin, not a raw rim.
        let edge = 1;
        for (const hole of spec.neck) edge = Math.min(edge, hole.dist(x, y, z));
        t *= 0.45 + 0.55 * step(0, 0.022, edge);
        // A ribbed band round it: a soft rise of 1.5 mm over its last 1.2 cm.
        t += 0.0015 * step(0.0005, 0.003, edge) * step(0.0135, 0.0105, edge);
      }
      // Cloth hangs off the chest and shoulders instead of clinging to the waist.
      if (loose > 0) t += loose * step(m.ribY + 0.04, m.waistY - 0.02, y) * (zone > 0 ? 1 : 0);
      // Folds: rings gathered at the elbow, and soft creases where the cloth settles at the hem.
      const inArm = zone < 0;
      if (inArm && !sleeveless && spec.sleeve > 0.2) {
        const along = arm(x, y, z)[0];
        const bend = Math.exp(-((along - armLength * 0.52) ** 2) / (2 * 0.05 * 0.05));
        const cuff = Math.exp(-((along - spec.sleeve + 0.05) ** 2) / (2 * 0.035 * 0.035));
        // (A thick knit folds in softer, shallower rings.)
        t += spec.thick * (spec.thick > 0.012 ? 0.23 : 0.38) * Math.sin(along * 110 + z * 30) * (bend + cuff * 0.8);
      } else if (inArm && !sleeveless && spec.sleeve > 0) {
        // A short sleeve stands a little off the arm toward its hem, a flat flared edge: following
        // the arm's taper to the end it gripped it like an elastic band.
        const along = arm(x, y, z)[0];
        t += 0.0045 * step(spec.sleeve - 0.07, spec.sleeve, along);
      } else if (!inArm && spec.thick > 0.008) {
        const settle = Math.exp(-((y - spec.hem - 0.07) ** 2) / (2 * 0.045 * 0.045));
        t += spec.thick * 0.3 * Math.sin(y * 120 + Math.sin(x * 26) * 2.2 + z * 14) * settle;
      }
      if (spec.band > 0) {
        t += spec.band * step(spec.hem + 0.034, spec.hem + 0.02, y) * (zone > 0 ? 1 : 0);
        if (!sleeveless && zone < 0) t += spec.band * step(spec.sleeve - 0.034, spec.sleeve - 0.02, arm(x, y, z)[0]);
      }
      return t;
    };
    const extras = [...(spec.extras ?? [])];
    const drape = spec.drape ?? 0;
    if (drape > 0) {
      // A column from the chest to the hem, so loose cloth falls instead of following the waist.
      const half = (m.chestFront + m.chestBack) / 2 + spec.thick;
      const centre = (m.chestFront - m.chestBack) / 2;
      const wide = m.chestHalf + spec.thick;
      const waistWide = m.waistHalf + spec.thick;
      const at = (t: number, rx: number): { y: number; rx: number; rz: number; cz: number } => ({ y: spec.hem + (m.ribY - spec.hem) * t, rx, rz: half * (0.86 + 0.1 * t), cz: centre * (0.7 + 0.3 * t) });
      const fall = (rx: number): number => waistWide + (rx - waistWide) * drape;
      extras.push({
        inside: true,
        k: 0.02,
        shape: loft([
          at(-0.1, fall(wide * 0.98)),
          at(0.3, fall(wide * 0.98)),
          at(0.7, fall(wide)),
          at(1.0, wide * 0.96),
          { y: m.ribY + 0.05, rx: wide * 0.8, rz: half * 0.7, cz: centre * 0.6 },
        ]),
      });
    }
    // Sleeves hang below a cropped hem, so the slab reaches down to the cuffs.
    // (Thin, close tops and the layer under another follow the body more closely.)
    // (The looser the top hangs, the straighter it falls from the chest: slope in per unit of drop.)
    const bridge = spec.name !== "under" && spec.name !== "tank" ? 0.34 - 0.22 * drape : 0;
    const field = cutCloth(thick, outline, extras, [sleeveless ? spec.hem : Math.min(spec.hem, m.wrist[1] - 0.05), sy + 0.14], 0.004, bridge);
    const ribbed = shade(spec.color, 0.86);
    garments.push({
      name: spec.name,
      weights: spec.weights,
      surface: meshCloth(field), field: field,
      roughness: spec.roughness ?? 0.82,
      detail: { rows: [spec.hem], print: spec.name === "under" || look.print === "none" ? undefined : { y: m.ribY + 0.035, size: 0.062, half: m.chestHalf * 0.82 } },
      color: (x, y, z, out) => {
        put(out, spec.color);
        const zone = armZone(x, y, z);
        if (spec.band > 0) {
          const onHem = zone > 0 && y < spec.hem + 0.03;
          const onCuff = !sleeveless && zone < 0 && arm(x, y, z)[0] > spec.sleeve - 0.03;
          if (onHem || onCuff) put(out, ribbed);
        }
        let edge = 1;
        for (const hole of spec.neck) edge = Math.min(edge, hole.dist(x, y, z));
        if (edge < 0.011 && y > sy - 0.12) put(out, spec.trim);
        spec.paint?.(x, y, z, out);
        // In the shade of a collar lying over it.
        if (collarShade && y > sy - 0.09) {
          const k = collarShade(x, y, z);
          out.r *= k;
          out.g *= k;
          out.b *= k;
        }
      },
    });
    covers.push(outline);
  };

  /**
   * A shirt collar: a stand round the neck and a fall turned down over it, ending in two
   * points on the chest either side of the opening. Built as sheets laid round the neck's
   * axis on the body and the cloth under it (a field at the body's cell is too coarse for
   * cloth this thin). `size` scales the fall's depth and the points.
   */
  const addCollar = (color: RGB, under: Field[], size: number, standHeight = 1, clear = 0, button?: RGB): void => {
    const base = m.neckBase, pivot = m.headPivot;
    const ax = pivot[0] - base[0], ay = pivot[1] - base[1], az = pivot[2] - base[2];
    const centre = (y: number): [number, number] => [base[0] + (ax * (y - base[1])) / ay, base[2] + (az * (y - base[1])) / ay];
    /** How far out from the neck's axis, at angle `a` (0 at the back, ±π at the front), the body and the cloth end. */
    const reach = (a: number, y: number, skin: number, cloth: number): number => {
      const [cx, cz] = centre(y);
      const dx = Math.sin(a), dz = -Math.cos(a);
      let r = 0.01;
      const outside = (rr: number): boolean => {
        const x = cx + dx * rr, z = cz + dz * rr;
        if (sample(body, x, y, z) < skin) return false;
        for (const f of under) if (y > f.oy + f.cell && y < f.oy + (f.ny - 2) * f.cell && sample(f, x, y, z) < cloth) return false;
        return true;
      };
      while (r < 0.2 && !outside(r)) r += 0.002;
      // Back to the surface within a fraction of a millimetre.
      let lo = r - 0.002, hi = r;
      for (let i = 0; i < 6; i++) {
        const mid = (lo + hi) / 2;
        if (outside(mid)) hi = mid;
        else lo = mid;
      }
      return hi;
    };
    // (The stand's ends nearly meet at the throat, buttoned; only a collar's points spread.)
    const gap = standHeight < 1 ? 0.1 : 0.035;
    const cols = 61;
    const front = (a: number): number => step(Math.PI * 0.5, Math.PI, Math.abs(a));
    const yBase = (a: number): number => sy + 0.012 + 0.04 * (1 - front(a)) ** 1.5;
    const stand = (a: number): number => (0.026 - 0.006 * front(a)) * standHeight;
    // (Deepest at the very front, so the fall ends in points rather than round lobes.)
    const drop = (a: number): number => (0.012 + 0.016 * front(a) ** 2 + 0.045 * front(a) ** 12) * size;
    // Rows of points, each row a ring round the neck; smoothed round each ring.
    type Row = number[][];
    const ring = (n: number, at: (i: number) => [a: number, y: number, r: number]): Row => {
      const pts = Array.from({ length: n }, (_, i) => at(i));
      for (let pass = 0; pass < 3; pass++)
        for (let i = 1; i < n - 1; i++) pts[i][2] = (pts[i - 1][2] + 2 * pts[i][2] + pts[i + 1][2]) / 4;
      return pts.map(([a, y, r]) => {
        const [cx, cz] = centre(y);
        return [cx + Math.sin(a) * r, y, cz - Math.cos(a) * r, a];
      });
    };
    const angle = (i: number, end: number): number => -end + (2 * end * i) / (cols - 1);
    const rows: Row[] = [];
    // The stand, from the neckline up, leaning a little in toward the neck.
    const standEnd = Math.PI - gap;
    // Where the stand is sewn on: down to where the cloth under it is, a few millimetres into it. (Begun
    // at a set height over the shoulders, on a heavy body, whose cloth is cut lower round the back of the
    // thick neck, it left a band of bare neck between the shirt and the collar, seen under the fall.)
    // (Only a full stand: a collar laid flat over a neckline, its points alone showing, has none.)
    const sewn = (a: number): number => {
      const from = yBase(a);
      if (standHeight < 1) return from;
      for (let y = from; y > from - 0.07; y -= 0.003) {
        if (reach(a, y, 0.0035, 0.0012) > reach(a, y, 0.0035, -1) + 0.0015) return Math.min(from, y - 0.004);
      }
      return from;
    };
    const sewnAt = Array.from({ length: cols }, (_, i) => sewn(angle(i, standEnd)));
    for (let v = 0; v <= 4; v++)
      rows.push(ring(cols, (i) => {
        const a = angle(i, standEnd), y0 = sewnAt[i], y = y0 + ((yBase(a) + stand(a) - y0) * v) / 4;
        return [a, y, reach(a, y, 0.0035, 0.0012) + 0.0012 * (1 - v / 4)];
      }));
    // Over the fold and down: the fall, its front edge running out to the points.
    const top = rows[rows.length - 1];
    for (let w = 1; w <= 10; w++) {
      const t = w / 10;
      const end = standEnd - (0.16 * size) * t;
      rows.push(ring(cols, (i) => {
        const a = angle(i, end);
        const y0 = yBase(a) + stand(a);
        const y = y0 - (stand(a) + drop(a)) * (t < 0.15 ? t / 0.15 * 0.15 : t);
        const lift = t < 0.15 ? 0.006 * Math.sin((t / 0.15) * Math.PI * 0.5) : 0.006;
        return [a, y, Math.max(reach(a, y, 0.0075, (standHeight < 1 ? 0.0028 : 0.0036) + clear), Math.hypot(top[i][0] - centre(top[i][1])[0], top[i][2] - centre(top[i][1])[1]) + lift) + 0.006 * t * front(a)];
      }));
    }
    // Two-sided sheet: each quad faces out from the neck's axis.
    const positions: number[] = [];
    for (const row of rows) for (const p of row) positions.push(p[0], p[1], p[2]);
    const index: number[] = [];
    const P = positions;
    for (let r = 0; r < rows.length - 1; r++) {
      for (let i = 0; i < cols - 1; i++) {
        const a = r * cols + i, b = a + 1, c = a + cols, d = c + 1;
        const ex = P[b * 3] - P[a * 3], ey = P[b * 3 + 1] - P[a * 3 + 1], ez = P[b * 3 + 2] - P[a * 3 + 2];
        const fx = P[c * 3] - P[a * 3], fy = P[c * 3 + 1] - P[a * 3 + 1], fz = P[c * 3 + 2] - P[a * 3 + 2];
        const nx = ey * fz - ez * fy, nz = ex * fy - ey * fx;
        const [cx, cz] = centre(P[a * 3 + 1]);
        const outward = nx * (P[a * 3] - cx) + nz * (P[a * 3 + 2] - cz) > 0;
        if (outward) index.push(a, b, c, b, d, c);
        else index.push(a, c, b, b, c, d);
      }
    }
    const pos = new Float32Array(positions);
    const nor = new Float32Array(pos.length);
    for (let t = 0; t < index.length; t += 3) {
      const a = index[t] * 3, b = index[t + 1] * 3, c = index[t + 2] * 3;
      const ex = pos[b] - pos[a], ey = pos[b + 1] - pos[a + 1], ez = pos[b + 2] - pos[a + 2];
      const fx = pos[c] - pos[a], fy = pos[c + 1] - pos[a + 1], fz = pos[c + 2] - pos[a + 2];
      const n = [ey * fz - ez * fy, ez * fx - ex * fz, ex * fy - ey * fx];
      for (const v of [a, b, c]) for (let k = 0; k < 3; k++) nor[v + k] += n[k];
    }
    for (let v = 0; v < nor.length; v += 3) {
      const l = Math.hypot(nor[v], nor[v + 1], nor[v + 2]) || 1;
      nor[v] /= l;
      nor[v + 1] /= l;
      nor[v + 2] /= l;
    }
    // A contact shadow on the cloth round the fall's edge.
    const fallFrom = 5 * cols;
    collarShade = (x, y, z) => {
      let best = 1;
      for (let v = fallFrom * 3; v < pos.length; v += 3) {
        const d2 = (pos[v] - x) ** 2 + (pos[v + 1] - y) ** 2 + (pos[v + 2] - z) ** 2;
        if (d2 < best) best = d2;
      }
      return 0.62 + 0.38 * step(0.003, 0.013, Math.sqrt(best));
    };
    const edgeRow = (rows.length - 1) * cols;
    garments.push({
      name: "collar",
      surface: { positions: pos, normals: nor, indices: new Uint32Array(index) },
      field: under[under.length - 1],
      roughness: 0.7,
      twoSided: true,
      color: (x, y, z, out) => {
        put(out, color);
        // A stitched line just in from the fall's edge.
        let best = 1;
        for (let i = 0; i < cols; i++) {
          const v = (edgeRow + i) * 3;
          best = Math.min(best, (pos[v] - x) ** 2 + (pos[v + 1] - y) ** 2 + (pos[v + 2] - z) ** 2);
        }
        if (Math.abs(Math.sqrt(best) - 0.004) < 0.0012) put(out, shade(color, 0.88));
        // The top button, on the stand at the throat.
        if (button && z > 0 && Math.abs(x) < 0.0055 && Math.abs(y - (sy + 0.012 + stand(Math.PI) * 0.45)) < 0.005) put(out, button);
      },
    });
  };

  // (Stopping short of the wrist joint, so no cuff is carried off by the hand.)
  const longSleeve = armLength - 0.03;
  if (style === "tee") {
    makeTop({ name: "tee", thick: 0.0085, hem: hemAt.hip, sleeve: 0.125, neck: [neck.crew], band: 0, color: top, trim: shade(top, 0.86), loose: 0.003, drape: fem ? 0.35 : 0.7 });
  } else if (style === "tank") {
    makeTop({ name: "tank", thick: 0.007, hem: hemAt.hip, sleeve: 0, neck: [neck.scoop], band: 0, color: top, trim: accent });
  } else if (style === "sweater") {
    makeTop({ name: "sweater", thick: 0.0095, hem: hemAt.low, sleeve: longSleeve, neck: [neck.crew], band: 0.003, color: top, trim: shade(top, 0.86), loose: 0.004, drape: 0.85, roughness: 0.95 });
  } else if (style === "croptop") {
    // A cropped V-neck over a collared layer.
    // (Its neckline wider than the sweater's, so its edge lies hidden under the red cloth and the collar.)
    makeTop({ name: "under", thick: 0.0022, hem: sy - 0.13, sleeve: 0, neck: [ellipsoid([0, sy + 0.058, nz + 0.018], [m.neckRadius + 0.04, 0.066, m.neckRadius + 0.044])], band: 0, color: accent, trim: accent });
    makeTop({ name: "croptop", thick: 0.009, hem: hemAt.crop, sleeve: longSleeve, neck: [neck.crew, neck.vee], band: 0.003, color: top, trim: shade(top, 0.86), loose: 0.003, drape: 0.9, roughness: 0.95 });
    // Only the collar's points show, lying flat over the V: no stand round the neck.
    addCollar(accent, garments.slice(-2).map((g) => g.field), 0.75, 0.3, 0.003);
  } else if (style === "cardigan") {
    makeTop({ name: "under", thick: 0.0065, hem: hemAt.hip, sleeve: 0, neck: [neck.scoop], band: 0, color: accent, trim: shade(accent, 0.9) });
    makeTop({ name: "cardigan", thick: 0.0115, hem: hemAt.low, sleeve: longSleeve, neck: [neck.crew, neck.vee], band: 0.003, color: top, trim: shade(top, 0.84), openFront: true, loose: 0.004, drape: 0.9, roughness: 0.95 });
  } else if (style === "collar") {
    makeTop({
      name: "shirt", thick: 0.0085, hem: hemAt.low, sleeve: longSleeve, neck: [neck.crew], band: 0, color: top, trim: top, loose: 0.004, drape: 0.7, roughness: 0.7,
      paint: (x, y, z, out) => {
        // Placket and buttons down the front.
        if (z > 0 && Math.abs(x) < 0.011 && y < sy + 0.02) put(out, shade(top, 0.9));
        if (z > 0 && Math.abs(x) < 0.0055 && y < sy + 0.01 && (y - hemAt.low) % 0.07 < 0.012) put(out, accent);
      },
    });
    addCollar(top, [garments[garments.length - 1].field], 1, 1, 0, accent);
  } else if (style === "hoodie") {
    // The hood lies folded down round the back of the neck: a soft roll that sits on both
    // shoulders, deepest at the back and thinning toward the front either side of the throat.
    const ring = m.neckRadius + 0.03;
    // One roll all the way round: thick behind the neck, thinning over the collarbones, its two
    // ends crossing low in a V on the breastbone.
    const forward = (t: number): number => ((1 - Math.cos(t)) / 2) ** 3;
    const arcAt = (t: number): [number, number, number] => [Math.sin(t) * ring * (1.2 - 0.5 * forward(t)), ny + 0.004 + 0.012 * Math.cos(t) - 0.075 * forward(t), nz - Math.cos(t) * ring * 0.95 + 0.035 * forward(t)];
    const roll: Shape[] = [];
    for (let i = 0; i < 20; i++) {
      const t0 = -Math.PI + (2 * Math.PI * i) / 20, t1 = -Math.PI + (2 * Math.PI * (i + 1)) / 20;
      const r = (t: number): number => 0.007 + 0.015 * (0.5 + 0.5 * Math.cos(t));
      roll.push(cone(arcAt(t0), arcAt(t1), r(t0), r(t1)));
    }
    // Below the roll at the back, the rest of the hood lies flat down between the shoulder blades.
    roll.push(ellipsoid([0, ny - 0.045, nz - ring * 0.95 - 0.006], [0.07, 0.055, 0.014], [0.3, 0, 0]));
    const hood = unionOf(roll, 0.006);
    makeTop({
      name: "hoodie", thick: 0.014, hem: hemAt.low, sleeve: longSleeve, neck: [neck.crew], band: 0.005, color: top, trim: shade(top, 0.84), loose: 0.006, drape: 1, roughness: 0.96,
      extras: [{ shape: hood, k: 0.008 }],
      // The hood lies on the shoulders: it rides the chest, not the head turning above it.
      weights: (x, y, z, bones, weights) => {
        weigh(x, y, z, bones, weights);
        for (let i = 0; i < 4; i++) if (bones[i] === BONE.head || bones[i] === BONE.neck) bones[i] = BONE.chest;
      },
    });
    // Drawstrings: two round cords hanging from the hood's front edge down the chest.
    const hoodie = garments[garments.length - 1].field;
    const surfaceZ = (x: number, y: number): number => {
      let z = 0.3;
      while (z > 0 && sample(hoodie, x, y, z) > 0) z -= 0.002;
      return z;
    };
    const positions: number[] = [], normals: number[] = [], indices: number[] = [];
    const sides = 10, segs = 16, r = 0.0032;
    for (const side of [-1, 1]) {
      const start = positions.length / 3;
      const path: [number, number, number][] = [];
      for (let j = 0; j <= segs; j++) {
        const t = j / segs;
        const x = side * (0.02 + 0.006 * t), y = ny - 0.07 - 0.085 * t;
        path.push([x, y, surfaceZ(x, y) + r * 0.9]);
      }
      // (Hanging free, a cord bridges the small dips of the cloth under it.)
      for (let pass = 0; pass < 4; pass++)
        for (let j = 1; j < segs; j++) path[j][2] = Math.max(path[j][2], (path[j - 1][2] + path[j + 1][2]) / 2);
      for (let j = 0; j <= segs; j++) {
        const p = path[j], q = path[Math.min(segs, j + 1)], o = path[Math.max(0, j - 1)];
        const tx = q[0] - o[0], ty = q[1] - o[1], tz = q[2] - o[2];
        // A frame round the cord: one axis across (x), the other out of the chest.
        const ux = 1, uy = 0, uz = 0;
        let vx = ty * uz - tz * uy, vy = tz * ux - tx * uz, vz = tx * uy - ty * ux;
        const vl = Math.hypot(vx, vy, vz) || 1;
        vx /= vl; vy /= vl; vz /= vl;
        // (The tip is rounded off.)
        const rr = r * (j === segs ? 0.35 : j === segs - 1 ? 0.85 : 1);
        for (let k = 0; k < sides; k++) {
          const a = (2 * Math.PI * k) / sides;
          const nx = ux * Math.cos(a) + vx * Math.sin(a), ny2 = uy * Math.cos(a) + vy * Math.sin(a), nz2 = uz * Math.cos(a) + vz * Math.sin(a);
          positions.push(p[0] + nx * rr, p[1] + ny2 * rr, p[2] + nz2 * rr);
          normals.push(nx, ny2, nz2);
        }
      }
      for (let j = 0; j < segs; j++)
        for (let k = 0; k < sides; k++) {
          const a = start + j * sides + k, b = start + j * sides + ((k + 1) % sides), c = a + sides, d = b + sides;
          indices.push(a, c, b, b, c, d);
        }
    }
    garments.push({
      name: "cords",
      surface: { positions: new Float32Array(positions), normals: new Float32Array(normals), indices: new Uint32Array(indices) },
      field: hoodie,
      roughness: 0.8,
      twoSided: true,
      color: (_x, _y, _z, out) => put(out, accent),
      weights: (x, y, z, bones, weights) => {
        weigh(x, y, z, bones, weights);
        for (let i = 0; i < 4; i++) if (bones[i] === BONE.head || bones[i] === BONE.neck) bones[i] = BONE.chest;
      },
    });
  }

  // ------------------------------------------------------------- bottoms
  const waistTop = m.hipY + (look.bottomStyle === "trousers" || look.bottomStyle === "skirt" ? 0.14 : 0.105);
  const noHands = (x: number): number => Math.abs(x) - (m.hipHalf + 0.13);

  const skirtWeights = (_x: number, _y: number, _z: number, bones: number[], weights: number[]): void => {
    // The skirt hangs from the hips. The legs move it by turning the hem (in the cloth
    // shader), not by dragging the cloth: a thigh weight would turn it a second time.
    bones[0] = BONE.hips;
    weights[0] = 1;
    bones[1] = BONE.legL;
    weights[1] = 0;
    bones[2] = BONE.legR;
    weights[2] = 0;
    bones[3] = 0;
    weights[3] = 0;
  };

  const makeSkirt = (name: string, top: number, hem: number, flare: number, color: RGB, paint?: GarmentMesh["color"]): void => {
    const deep = Math.max(m.hipHalf * 0.66 + 0.02 * Math.max(m.fat, 0) + 0.012, m.thighRadius * 1.06 + 0.05) + 0.018;
    // (A little wider at the sides below the seat: the bearing leg of the standing pose, rolled out
    // with the pelvis, otherwise showed through the side of a straight skirt.)
    const side = m.seatHalf + 0.022;
    const bell = loft([
      { y: hem - 0.02, rx: side * flare, rz: deep * flare * 1.04, cz: -0.006 },
      { y: hem + 0.05, rx: side * (1 + (flare - 1) * 0.8), rz: deep * (1 + (flare - 1) * 0.8), cz: -0.006 },
      { y: m.hipY - 0.05, rx: m.seatHalf + 0.017, rz: deep, cz: -0.008 },
      { y: m.hipY + 0.03, rx: m.hipHalf + 0.001, rz: m.hipHalf * 0.58, cz: -0.006 },
      { y: top + 0.03, rx: m.waistHalf, rz: m.waistHalf * 0.6, cz: 0 },
    ]);
    // (Clear of the arms hanging beside it, whatever they reach.)
    const outline = (x: number, y: number, z: number): number => Math.max(y - top, hem - y, noHands(x), -armZone(x, y, z));
    // Only the trunk is pushed out; the legs stay bare under the skirt.
    const f = sliceField(body, hem - 0.06, top + 0.06);
    mapField(f, (d, _x, y) => (y > m.crotchY + 0.02 ? d - 0.003 : d + 0.5 * step(m.crotchY + 0.02, m.crotchY - 0.02, y) + 0.004), 0.08);
    applyOp(f, { shape: bell, mode: "add", k: 0.012 });
    cuts.set(f, { shell: cloneField(f), outline });
    mapField(f, (d, x, y, z) => smax(d, outline(x, y, z), 0.0018), 0.06);
    garments.push({ name, surface: meshCloth(f), field: f, roughness: 0.85, detail: { rows: [hem, top - 0.02] }, sway: { from: m.hipY - 0.04, length: Math.max(0.08, m.hipY - 0.04 - hem) }, weights: skirtWeights, color: paint ?? ((_x, _y, _z, out) => put(out, color)) });
    covers.push((x, y, z) => Math.max(y - top, m.crotchY + 0.03 - y, noHands(x), -armZone(x, y, z)));
  };

  const makeLegs = (name: string, hem: number, thick: (y: number) => number, color: GarmentMesh["color"], roughness: number, extras: { shape: Shape; k: number; inside?: boolean }[] = []): void => {
    const outline = (x: number, y: number, z: number): number => Math.max(y - waistTop, hem - y, noHands(x), -armZone(x, y, z));
    const knee = m.knee[1];
    // A short leg closes onto the thigh at its hem (seated, the opening faces the eye).
    // A long leg turns under at its hem, so its edge is a fine line on the shoe, not a raw rim.
    // (Shorts keep their ease to the hem and end square, the opening shaded: closed onto the thigh
    // they read as boxer briefs, and drawn in over the last centimetre as a rolled, bulging rim.)
    const closeIn = hem > knee ? () => 1 : (y: number) => 0.6 + 0.4 * step(hem, hem + 0.012, y);
    const kneeZ = m.knee[2];
    const folds = (x: number, y: number, z: number): number => {
      const base = thick(y) * closeIn(y);
      if (base < 0.005) return base;
      // Soft creases behind the knee and where the leg breaks on the shoe.
      // (Only behind the knee, and shallow: rings all round the leg read as a tube.)
      const atKnee = Math.exp(-((y - knee) ** 2) / (2 * 0.045 * 0.045)) * step(kneeZ + 0.01, kneeZ - 0.04, z);
      // (Only a long leg breaks: on shorts these read as puffed rings. A deep stack bunched at the ankle.)
      const atHem = hem > knee ? 0 : Math.exp(-((y - hem - 0.04) ** 2) / (2 * 0.03 * 0.03));
      return base + 0.0014 * Math.sin(y * 115 + x * 30 + z * 22) * atKnee + 0.0013 * Math.sin(y * 130 + z * 18) * atHem;
    };
    const belted = look.belt !== "none" && name !== "leggings";
    const beltTop = waistTop - 0.004, beltLow = waistTop - 0.032;
    const beltMid = (beltTop + beltLow) / 2;
    // (Under a top that hangs past the belt the buckle is hidden: drawn, it pushed through the cloth.)
    const topHem = style === "croptop" ? hemAt.crop : style === "tee" || style === "tank" ? hemAt.hip : hemAt.low;
    const buckled = belted && topHem > beltLow;
    // (The strap stands out from the cloth only where it shows: under a top that hangs past it, on a
    // heavy body or a full belly, its thickness pushed through the top as a dark band.)
    const withBelt = (x: number, y: number, z: number): number => folds(x, y, z) + (buckled ? 0.0035 * step(beltLow - 0.003, beltLow + 0.002, y) * step(beltTop + 0.003, beltTop - 0.002, y) : 0);
    const field = cutCloth(withBelt, outline, extras, [hem, waistTop]);
    let buckleZ = 0;
    if (buckled) {
      // The buckle sits on the cloth at the front: the strap's end doubled under it here, a thin
      // pad of leather, and the buckle's metal frame on that (made as metal, not painted on).
      buckleZ = 0.3;
      while (buckleZ > 0 && sample(field, 0, beltMid, buckleZ) > 0) buckleZ -= 0.002;
      applyOp(field, { shape: box([0, beltMid, buckleZ + 0.0005], [0.017, 0.0125, 0.0025], 0.002), mode: "add", k: 0.001 });
      buckles.push({ at: [0, beltMid, buckleZ + 0.003], width: 0.031, height: 0.024, belt: look.belt });
    }
    const leather = hex(look.belt === "brown" ? "#6b4226" : look.belt === "black" ? "#1c1a1c" : look.belt === "white" ? "#f1eee8" : "#e889a8");
    const paint: GarmentMesh["color"] = (x, y, z, out) => {
      color(x, y, z, out);
      if (!buckled || y < beltLow || y > beltTop) return;
      // (The strap itself is drawn by the cloth material, crisp at its edges: see `band`. Under the
      // buckle's frame the strap's doubled end, a shade darker. Painted as a brass frame on the
      // cloth it read as a blurred sticker.)
      if (z > buckleZ - 0.004 && Math.abs(x) < 0.0185 && Math.abs(y - beltMid) < 0.015) put(out, shade(leather, 0.85));
    };
    garments.push({
      name, surface: meshCloth(field), field: field, roughness, color: paint,
      detail: {
        rows: [hem > m.knee[1] ? hem : -99, belted ? beltLow - 0.006 : waistTop - 0.026], seam: m.hip[0], goldThread: name === "jeans" || name === "shorts",
        // (The fly and pockets are cut from the waistband down; the front and back split at the hip joints.)
        band: belted ? { lo: beltLow, hi: beltTop, color: leather, skip: buckled ? 0.0185 : 0 } : undefined,
        jeans: name === "jeans" || name === "shorts" ? { band: belted ? beltLow - 0.004 : waistTop - 0.028, crotch: m.crotchY, front: m.hip[2] + 0.03, back: m.hip[2] - 0.06, side: m.hipHalf } : undefined,
      },
    });
    covers.push(outline);
  };

  if (style === "dress") {
    const hem = m.knee[1] + 0.07;
    const deep = Math.max(m.hipHalf * 0.66 + 0.02 * Math.max(m.fat, 0) + 0.01, m.thighRadius * 1.06 + 0.034) + 0.02;
    const bell = loft([
      { y: hem - 0.02, rx: (m.seatHalf + 0.012) * 0.98, rz: deep * 0.98, cz: -0.006 },
      { y: m.hipY - 0.1, rx: m.seatHalf + 0.014, rz: deep * 1.02, cz: -0.008 },
      { y: m.hipY - 0.04, rx: m.seatHalf + 0.012, rz: deep, cz: -0.006 },
      { y: m.hipY + 0.04, rx: m.hipHalf + 0.004, rz: m.hipHalf * 0.6, cz: -0.006 },
    ]);
    const outline = (x: number, y: number, z: number): number => {
      // (The straps end on the top of the shoulder: cut at the collar's height they ran on up the
      // side of the neck and stood there as two points.)
      // (Its corners with the neckline and the armhole rounded, so a strap ends square, not in a tip.)
      let d = Math.max(hem - y, -armZone(x, y, z), smax(smax(y - strapTop, -neck.scoop.dist(x, y, z), 0.012), -armhole(x, y, z), 0.012));
      if (y < m.hipY + 0.05) d = Math.max(d, noHands(x));
      return d;
    };
    const strapTop = Math.min(collarTop, sy + 0.022);
    const f = sliceField(body, hem - 0.06, sy + 0.12);
    mapField(f, (d, _x, y) => (y > m.crotchY + 0.02 ? d - 0.0075 : d + 0.5 * step(m.crotchY + 0.02, m.crotchY - 0.02, y) + 0.004), 0.08);
    // (Fitted, but still stretched across the bust rather than tucked under it.)
    // (Smoothed longer: a fitted dress showed the point of the bust through it.)
    bridgeChest(f, 0.3, 8);
    applyOp(f, { shape: bell, mode: "add", k: 0.012 });
    cuts.set(f, { shell: cloneField(f), outline });
    mapField(f, (d, x, y, z) => smax(d, outline(x, y, z), 0.004), 0.06);
    const belt = accent;
    garments.push({
      name: "dress",
      surface: meshCloth(f), field: f,
      roughness: 0.78,
      detail: { rows: [hem], band: { lo: m.waistY - 0.022, hi: m.waistY + 0.012, color: belt } },
      sway: { from: m.hipY - 0.04, length: m.hipY - 0.04 - hem },
      weights: (x, y, z, bones, weights) => {
        if (y > m.hipY) weigh(x, y, z, bones, weights);
        else skirtWeights(x, y, z, bones, weights);
      },
      color: (x, y, z, out) => {
        put(out, top);
        if (neck.scoop.dist(x, y, z) < 0.01 && y > sy - 0.12) put(out, shade(top, 0.86));
      },
    });
    covers.push((x, y, z) => Math.max(m.crotchY + 0.03 - y, -armZone(x, y, z), -armhole(x, y, z), y - strapTop, -neck.scoop.dist(x, y, z)));
  } else if (look.bottomStyle === "mini") {
    makeSkirt("mini", waistTop, m.hipY - 0.235, 1.06, bottom);
  } else if (look.bottomStyle === "skirt") {
    const dark = shade(bottom, 0.62);
    const pale = blend(bottom, { r: 1, g: 1, b: 1 }, 0.35);
    makeSkirt("skirt", waistTop, m.knee[1] + 0.05, 1.3, bottom, (x, y, z, out) => {
      // A check: bands around and pleats down.
      put(out, bottom);
      const around = Math.atan2(x, z) * 9;
      const down = y * 26;
      const a = Math.abs(around - Math.round(around)), b = Math.abs(down - Math.round(down));
      if (a < 0.16 || b < 0.16) put(out, dark);
      if (a < 0.16 && b < 0.16) put(out, pale);
    });
  } else {
    const kind = look.bottomStyle;
    const ankle = m.ankle[1];
    const knee = m.knee[1];
    const seamed = (base: RGB, fade: number): GarmentMesh["color"] => (_x, y, z, out) => {
      put(out, base);
      // Wear on the thighs, a waistband, and a turned hem.
      // (Faded on the fronts of the thighs, blending round to the backs: a hard edge here read as a stain.)
      const thigh = Math.exp(-((y - (m.hipY - 0.2)) ** 2) / 0.02) * (0.4 + 0.6 * step(-0.03, 0.06, z));
      if (fade > 0) put(out, blend(base, { r: 1, g: 1, b: 1 }, fade * thigh));
      if (y > waistTop - 0.026) put(out, shade(base, 0.72));
    };
    if (kind === "jeans") {
      // Close on the thigh, opening below the knee.
      // (The hem breaks over the shoe, down onto the instep in front.)
      // (A straight leg: flared wide to the ankle, the leg read as an inflated tube.)
      makeLegs("jeans", ankle - 0.016, (y) => 0.007 + 0.015 * step(knee + 0.02, ankle + 0.05, y), seamed(bottom, 0.16), 0.9);
    } else if (kind === "trousers") {
      makeLegs("trousers", ankle + 0.004, (y) => 0.0075 + 0.013 * step(m.hipY, knee, y), seamed(bottom, 0), 0.8);
    } else if (kind === "leggings") {
      makeLegs("leggings", ankle + 0.04, () => 0.0035, (_x, _y, _z, out) => put(out, bottom), 0.6);
    } else {
      // (Only a little looser down the leg: a wide flare closed at the hem read as a balloon.)
      // (The hem a set share of the way down the thigh, from the crotch to the knee: a fixed drop
      // from the hip joints left them at the top of the thigh once the legs were lengthened.)
      // (Near the hem the cloth comes back in to a close, even fit: a looser hem bulged out at the sides.)
      // (Some ease down the leg, more toward the hem, as cut shorts have: an even close fit read as
      // boxer briefs.)
      const hem = m.crotchY - 0.36 * (m.crotchY - m.knee[1]);
      const plain = seamed(bottom, 0.08);
      // (The turned edge inside the opening is in the shade of the leg.)
      // (Only the inside of the opening, and not so dark: drawn up 2 mm on the outside, the hem read
      // as a thick dark band round each leg.)
      const opening = shade(bottom, 0.7);
      // Each leg of the shorts falls nearly straight from the seat to the hem, standing off the thigh
      // as it tapers (a tube on the skin read as boxer briefs), clear of the other leg at the crotch.
      const legs = ([1, -1] as const).map((side) => {
        const t = (m.crotchY - hem) / Math.max(0.05, m.hip[1] - m.knee[1]);
        const x0 = Math.abs(m.hip[0]) + 0.006, x1 = Math.abs(m.hip[0]) + (Math.abs(m.knee[0]) - Math.abs(m.hip[0])) * t + 0.008;
        const ra = Math.min(m.thighRadius + 0.012, x0 - 0.012), rb = Math.min(m.thighRadius * 0.9 + 0.016, ra + 0.004);
        const z0 = m.hip[2] - 0.006, z1 = m.hip[2] + (m.knee[2] - m.hip[2]) * t;
        return { shape: cone([side * x0, m.crotchY + 0.015, z0], [side * x1, hem - 0.01, z1], ra, rb), k: 0.02, inside: true };
      });
      makeLegs("shorts", hem, (y) => 0.0075 + 0.0035 * step(m.hipY - 0.04, m.crotchY - 0.04, y) + 0.006 * step(m.crotchY, hem, y), (x, y, z, out) => {
        plain(x, y, z, out);
        if (y < hem + 0.0006) put(out, opening);
      }, 0.88, legs);
    }
  }

  // (Shoes, a boot's shaft too, are made round the foot and the leg: see shoes.ts.)

  const margin = 0.016;
  return {
    garments,
    palette,
    buckles,
    covered: (x, y, z) => {
      for (const cover of covers) if (cover(x, y, z) < -margin) return true;
      return false;
    },
  };
}
