import type { Appearance, ShoeStyle } from "../../sim/appearance";
import { BONE, type BodyPlan } from "./body";
import {
  applyOp, box, ellipsoid, loft, mapField, meshField, sample, sliceField, smax,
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
  detail?: { rows?: number[]; seam?: number; goldThread?: boolean; print?: { y: number; size: number; half: number } };
  /** Cloth below `from` swings; it is free by `length` further down. */
  sway?: { from: number; length: number };
};

export type Outfit = {
  garments: GarmentMesh[];
  /** True where skin is well under cloth and need not be drawn. */
  covered: (x: number, y: number, z: number) => boolean;
};

const LIFT: Record<ShoeStyle, number> = { sneakers: 0.02, flats: 0.008, heels: 0.07, boots: 0.024, barefoot: 0 };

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

function shade(c: RGB, by: number): RGB {
  return { r: c.r * by, g: c.g * by, b: c.b * by };
}

function blend(a: RGB, b: RGB, t: number): RGB {
  return { r: a.r + (b.r - a.r) * t, g: a.g + (b.g - a.g) * t, b: a.b + (b.b - a.b) * t };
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
  const tube = 0.066 + 0.02 * Math.max(m.fat, 0);
  const armZone = (x: number, y: number, z: number): number => {
    const [along, radial] = arm(x, y, z);
    return Math.max(radial - tube, -(along + 0.004));
  };

  const garments: GarmentMesh[] = [];
  const covers: ((x: number, y: number, z: number) => number)[] = [];

  /** Push the body out by `thick`, then keep what lies inside `outline`. */
  const cutCloth = (
    thick: (x: number, y: number, z: number) => number,
    outline: (x: number, y: number, z: number) => number,
    extras: { shape: Shape; k: number; inside?: boolean }[] = [],
    span: [low: number, high: number] = [-1, 9],
    hem = 0.004,
  ): Field => {
    // Only the slab of the body the garment covers is worked on.
    const f = sliceField(body, span[0] - 0.04, span[1] + 0.04);
    mapField(f, (d, x, y, z) => d - thick(x, y, z), 0.08);
    for (const extra of extras) if (extra.inside) applyOp(f, { shape: extra.shape, mode: "add", k: extra.k });
    mapField(f, (d, x, y, z) => smax(d, outline(x, y, z), hem), 0.05);
    for (const extra of extras) if (!extra.inside) applyOp(f, { shape: extra.shape, mode: "add", k: extra.k });
    return f;
  };

  const top = hex(look.top);
  const accent = hex(look.topAccent);
  const bottom = hex(look.bottom);
  const shoes = hex(look.shoes);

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
    paint?: (x: number, y: number, z: number, out: RGB) => void;
  };

  const makeTop = (spec: TopSpec): void => {
    const sleeveless = spec.sleeve <= 0;
    const outline = (x: number, y: number, z: number): number => {
      const zone = armZone(x, y, z);
      let d = Math.max(spec.hem - y, -zone);
      if (sleeveless) d = Math.max(d, -armhole(x, y, z));
      else d = Math.min(d, Math.max(zone, arm(x, y, z)[0] - spec.sleeve));
      d = Math.max(d, y - collarTop);
      // Nothing in front of the throat above the neckline: on a heavy jaw the underside of the
      // chin comes down past the crew opening's front, and cloth would follow it there.
      d = Math.max(d, Math.min(y - (sy + 0.035), z - (nz + m.neckRadius * 0.8)));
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
      let t = spec.thick * (armZone(x, y, z) < 0 ? 0.8 : 1);
      // Cloth hangs off the chest and shoulders instead of clinging to the waist.
      if (loose > 0) t += loose * step(m.ribY + 0.04, m.waistY - 0.02, y) * (armZone(x, y, z) > 0 ? 1 : 0);
      // Folds: rings gathered at the elbow, and soft creases where the cloth settles at the hem.
      const inArm = armZone(x, y, z) < 0;
      if (inArm && !sleeveless && spec.sleeve > 0.2) {
        const along = arm(x, y, z)[0];
        const bend = Math.exp(-((along - armLength * 0.52) ** 2) / (2 * 0.05 * 0.05));
        const cuff = Math.exp(-((along - spec.sleeve + 0.05) ** 2) / (2 * 0.035 * 0.035));
        // (A thick knit folds in softer, shallower rings.)
        t += spec.thick * (spec.thick > 0.012 ? 0.23 : 0.38) * Math.sin(along * 110 + z * 30) * (bend + cuff * 0.8);
      } else if (!inArm && spec.thick > 0.008) {
        const settle = Math.exp(-((y - spec.hem - 0.07) ** 2) / (2 * 0.045 * 0.045));
        t += spec.thick * 0.3 * Math.sin(y * 120 + Math.sin(x * 26) * 2.2 + z * 14) * settle;
      }
      if (spec.band > 0) {
        t += spec.band * step(spec.hem + 0.034, spec.hem + 0.02, y) * (armZone(x, y, z) > 0 ? 1 : 0);
        if (!sleeveless) t += spec.band * step(spec.sleeve - 0.034, spec.sleeve - 0.02, arm(x, y, z)[0]) * (armZone(x, y, z) < 0 ? 1 : 0);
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
    const field = cutCloth(thick, outline, extras, [sleeveless ? spec.hem : Math.min(spec.hem, m.wrist[1] - 0.05), sy + 0.14]);
    const ribbed = shade(spec.color, 0.86);
    garments.push({
      name: spec.name,
      surface: meshField(field), field: field,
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
      },
    });
    covers.push(outline);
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
    makeTop({ name: "under", thick: 0.006, hem: sy - 0.13, sleeve: 0, neck: [ellipsoid([0, sy + 0.07, nz + 0.044], [m.neckRadius + 0.012, 0.07, 0.06])], band: 0, color: accent, trim: accent });
    makeTop({ name: "croptop", thick: 0.009, hem: hemAt.crop, sleeve: longSleeve, neck: [neck.crew, neck.vee], band: 0.003, color: top, trim: shade(top, 0.86), loose: 0.003, drape: 0.9, roughness: 0.95 });
  } else if (style === "cardigan") {
    makeTop({ name: "under", thick: 0.0065, hem: hemAt.hip, sleeve: 0, neck: [neck.scoop], band: 0, color: accent, trim: shade(accent, 0.9) });
    makeTop({ name: "cardigan", thick: 0.0115, hem: hemAt.low, sleeve: longSleeve, neck: [neck.crew, neck.vee], band: 0.003, color: top, trim: shade(top, 0.84), openFront: true, loose: 0.004, drape: 0.9, roughness: 0.95 });
  } else if (style === "collar") {
    // The collar's points lie on the chest either side of the neckline, set from the
    // neckline itself (not the neck base, which is higher), tipped forward and down.
    const flap = (s: 1 | -1): Shape => {
      const x = s * (m.neckRadius * 0.55 + 0.012), y = sy + 0.022;
      let front = 0.25;
      while (front > -0.1 && sample(body, x, y, front) > 0) front -= 0.002;
      return ellipsoid([x, y - 0.004, front + 0.011], [0.03, 0.026, 0.005], [-0.35, 0, s * 0.65]);
    };
    makeTop({
      name: "shirt", thick: 0.0085, hem: hemAt.low, sleeve: longSleeve, neck: [neck.crew, box([0, sy + 0.06, nz + 0.114], [0.03, 0.03, 0.1], 0, [0, 0, Math.PI / 4])], band: 0, color: top, trim: top, loose: 0.004, drape: 0.7, roughness: 0.7,
      extras: [{ shape: flap(1), k: 0.004 }, { shape: flap(-1), k: 0.004 }],
      paint: (x, y, z, out) => {
        // Placket and buttons down the front.
        if (z > 0 && Math.abs(x) < 0.011 && y < sy + 0.02) put(out, shade(top, 0.9));
        if (z > 0 && Math.abs(x) < 0.0055 && y < sy + 0.01 && (y - hemAt.low) % 0.07 < 0.012) put(out, accent);
      },
    });
  } else if (style === "hoodie") {
    // The hood lies folded down the back of the neck. Cut flat in front of the nape, so
    // nothing of it (or of its blend into the hoodie) reaches round under the chin.
    const shell = ellipsoid([0, ny + 0.03, nz - 0.085], [0.1, 0.052, 0.05], [0.35, 0, 0]);
    const behind = nz - m.neckRadius * 0.6;
    const hood: Shape = { min: shell.min, max: [shell.max[0], shell.max[1], Math.min(shell.max[2], behind)], dist: (x, y, z) => Math.max(shell.dist(x, y, z), z - behind) };
    makeTop({
      name: "hoodie", thick: 0.014, hem: hemAt.low, sleeve: longSleeve, neck: [neck.crew], band: 0.005, color: top, trim: accent, loose: 0.006, drape: 1, roughness: 0.96,
      extras: [{ shape: hood, k: 0.012 }],
      paint: (x, y, z, out) => {
        // Drawstrings.
        if (z > 0 && Math.abs(Math.abs(x) - 0.022) < 0.0045 && y > sy - 0.1 && y < sy + 0.01) put(out, accent);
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
    const bell = loft([
      { y: hem - 0.02, rx: (m.seatHalf + 0.014) * flare, rz: deep * flare * 1.04, cz: -0.006 },
      { y: hem + 0.05, rx: (m.seatHalf + 0.014) * (1 + (flare - 1) * 0.8), rz: deep * (1 + (flare - 1) * 0.8), cz: -0.006 },
      { y: m.hipY - 0.05, rx: m.seatHalf + 0.014, rz: deep, cz: -0.008 },
      { y: m.hipY + 0.03, rx: m.hipHalf + 0.001, rz: m.hipHalf * 0.58, cz: -0.006 },
      { y: top + 0.03, rx: m.waistHalf, rz: m.waistHalf * 0.6, cz: 0 },
    ]);
    // (Clear of the arms hanging beside it, whatever they reach.)
    const outline = (x: number, y: number, z: number): number => Math.max(y - top, hem - y, noHands(x), -armZone(x, y, z));
    // Only the trunk is pushed out; the legs stay bare under the skirt.
    const f = sliceField(body, hem - 0.06, top + 0.06);
    mapField(f, (d, _x, y) => (y > m.crotchY + 0.02 ? d - 0.003 : d + 0.5 * step(m.crotchY + 0.02, m.crotchY - 0.02, y) + 0.004), 0.08);
    applyOp(f, { shape: bell, mode: "add", k: 0.012 });
    mapField(f, (d, x, y, z) => smax(d, outline(x, y, z), 0.004), 0.06);
    garments.push({ name, surface: meshField(f), field: f, roughness: 0.85, detail: { rows: [hem, top - 0.02] }, sway: { from: m.hipY - 0.04, length: Math.max(0.08, m.hipY - 0.04 - hem) }, weights: skirtWeights, color: paint ?? ((_x, _y, _z, out) => put(out, color)) });
    covers.push((x, y, z) => Math.max(y - top, m.crotchY + 0.03 - y, noHands(x), -armZone(x, y, z)));
  };

  const makeLegs = (name: string, hem: number, thick: (y: number) => number, color: GarmentMesh["color"], roughness: number): void => {
    const outline = (x: number, y: number, z: number): number => Math.max(y - waistTop, hem - y, noHands(x), -armZone(x, y, z));
    const knee = m.knee[1];
    const folds = (x: number, y: number, z: number): number => {
      const base = thick(y);
      if (base < 0.005) return base;
      // Creases behind the knee and where the leg stacks on the shoe.
      const atKnee = Math.exp(-((y - knee) ** 2) / (2 * 0.05 * 0.05));
      const atHem = Math.exp(-((y - hem - 0.05) ** 2) / (2 * 0.04 * 0.04));
      return base + 0.0026 * Math.sin(y * 115 + x * 30 + z * 22) * atKnee + 0.003 * Math.sin(y * 130 + z * 18) * atHem;
    };
    const belted = look.belt !== "none" && name !== "leggings";
    const beltTop = waistTop - 0.004, beltLow = waistTop - 0.032;
    const beltMid = (beltTop + beltLow) / 2;
    const withBelt = (x: number, y: number, z: number): number => folds(x, y, z) + (belted ? 0.0035 * step(beltLow - 0.003, beltLow + 0.002, y) * step(beltTop + 0.003, beltTop - 0.002, y) : 0);
    const field = cutCloth(withBelt, outline, [], [hem, waistTop]);
    let buckleZ = 0;
    if (belted) {
      // The buckle sits on the cloth at the front.
      buckleZ = 0.3;
      while (buckleZ > 0 && sample(field, 0, beltMid, buckleZ) > 0) buckleZ -= 0.002;
      applyOp(field, { shape: box([0, beltMid, buckleZ + 0.001], [0.017, 0.0135, 0.0045], 0.003), mode: "add", k: 0.001 });
    }
    const leather = hex(look.belt === "brown" ? "#6b4226" : look.belt === "black" ? "#1c1a1c" : look.belt === "white" ? "#f1eee8" : "#e889a8");
    const brass = { r: 0.72, g: 0.55, b: 0.2 };
    const paint: GarmentMesh["color"] = (x, y, z, out) => {
      color(x, y, z, out);
      if (!belted || y < beltLow || y > beltTop) return;
      put(out, leather);
      if (z > buckleZ - 0.004 && Math.abs(x) < 0.0185 && Math.abs(y - beltMid) < 0.015) {
        // A frame with the strap showing through it.
        const inside = Math.abs(x) < 0.011 && Math.abs(y - beltMid) < 0.0075;
        put(out, inside ? shade(leather, 0.8) : brass);
      }
    };
    garments.push({
      name, surface: meshField(field), field: field, roughness, color: paint,
      detail: { rows: [hem, belted ? beltLow - 0.006 : waistTop - 0.026], seam: m.hip[0], goldThread: name === "jeans" || name === "shorts" },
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
      let d = Math.max(hem - y, -armZone(x, y, z), -armhole(x, y, z), y - collarTop, -neck.scoop.dist(x, y, z));
      if (y < m.hipY + 0.05) d = Math.max(d, noHands(x));
      return d;
    };
    const f = sliceField(body, hem - 0.06, sy + 0.12);
    mapField(f, (d, _x, y) => (y > m.crotchY + 0.02 ? d - 0.0075 : d + 0.5 * step(m.crotchY + 0.02, m.crotchY - 0.02, y) + 0.004), 0.08);
    applyOp(f, { shape: bell, mode: "add", k: 0.012 });
    mapField(f, (d, x, y, z) => smax(d, outline(x, y, z), 0.004), 0.06);
    const belt = shade(accent, 1);
    garments.push({
      name: "dress",
      surface: meshField(f), field: f,
      roughness: 0.78,
      detail: { rows: [hem] },
      sway: { from: m.hipY - 0.04, length: m.hipY - 0.04 - hem },
      weights: (x, y, z, bones, weights) => {
        if (y > m.hipY) weigh(x, y, z, bones, weights);
        else skirtWeights(x, y, z, bones, weights);
      },
      color: (x, y, z, out) => {
        put(out, top);
        if (Math.abs(y - (m.waistY - 0.005)) < 0.017) put(out, belt);
        if (neck.scoop.dist(x, y, z) < 0.01 && y > sy - 0.12) put(out, shade(top, 0.86));
      },
    });
    covers.push((x, y, z) => Math.max(m.crotchY + 0.03 - y, -armZone(x, y, z), -armhole(x, y, z), y - collarTop, -neck.scoop.dist(x, y, z)));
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
    const seamed = (base: RGB, fade: number): GarmentMesh["color"] => (x, y, z, out) => {
      put(out, base);
      // Wear on the thighs, a waistband, and a turned hem.
      const thigh = Math.exp(-((y - (m.hipY - 0.2)) ** 2) / 0.02) * (z > 0.01 ? 1 : 0.4);
      if (fade > 0) put(out, blend(base, { r: 1, g: 1, b: 1 }, fade * thigh));
      if (y > waistTop - 0.026) put(out, shade(base, 0.72));
      if (kind === "jeans" && Math.abs(Math.abs(x) - m.hip[0] * 1.02) > m.thighRadius * 0.93 && y < m.hipY - 0.05 && z > -0.03 && z < 0.03) put(out, shade(base, 0.8));
    };
    if (kind === "jeans") {
      // Close on the thigh, opening below the knee.
      makeLegs("jeans", ankle - 0.012, (y) => 0.0065 + 0.02 * step(knee - 0.04, ankle + 0.02, y), seamed(bottom, 0.16), 0.9);
    } else if (kind === "trousers") {
      makeLegs("trousers", ankle + 0.004, (y) => 0.0075 + 0.013 * step(m.hipY, knee, y), seamed(bottom, 0), 0.8);
    } else if (kind === "leggings") {
      makeLegs("leggings", ankle + 0.04, () => 0.0035, (_x, _y, _z, out) => put(out, bottom), 0.6);
    } else {
      makeLegs("shorts", m.hipY - 0.19, (y) => 0.008 + 0.01 * step(m.hipY - 0.04, m.hipY - 0.2, y), seamed(bottom, 0.08), 0.88);
    }
  }

  // The foot of a shoe is sculpted with the foot itself. A boot's shaft is cloth-like and is cut here.
  if (look.shoeStyle === "boots") {
    // Under long trousers the shaft is short and slim, so its top never shows through the legs.
    const under = look.bottomStyle === "jeans" || look.bottomStyle === "trousers" || look.bottomStyle === "leggings";
    const cuff = under ? m.ankle[1] + 0.085 : m.knee[1] - 0.16;
    const foot = m.ankle[1] + 0.035;
    const outline = (x: number, y: number): number => Math.max(y - cuff, foot - y, Math.abs(Math.abs(x) - m.ankle[0]) - 0.085);
    const field = cutCloth((_x, y) => (under ? 0.005 : 0.0075 + 0.006 * step(m.ankle[1] + 0.05, cuff, y)), outline, [], [foot, cuff]);
    garments.push({ name: "shaft", surface: meshField(field), field: field, roughness: 0.42, color: (_x, y, _z, out) => put(out, y > cuff - 0.012 ? shade(shoes, 0.7) : shoes) });
    covers.push(outline);
  }

  const margin = 0.016;
  return {
    garments,
    covered: (x, y, z) => {
      for (const cover of covers) if (cover(x, y, z) < -margin) return true;
      return false;
    },
  };
}
