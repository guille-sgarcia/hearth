import type { Appearance, ShoeStyle } from "../../sim/appearance";
import type { BodyPlan } from "./body";
import { applyOp, buildField, cloneField, cone, ellipsoid, mapField, meshField, smax, sphere, stretch, type Field, type Op, type Shape, type Surface, type V3 } from "./field";
import { skinTone } from "./materials";

/**
 * Feet and shoes are sculpted on a finer grid than the body, one foot at a
 * time, and ride the foot bone rigidly. A raised heel tips the rear of the
 * foot up while the toes stay flat on the ground.
 */
export const FOOT_CELL = 0.003;

type RGB = { r: number; g: number; b: number };

export type FootPiece = {
  name: string;
  surface: Surface;
  field: Field;
  color: (x: number, y: number, z: number, out: RGB) => void;
  roughness: number;
  /** "skin" uses the figure's skin surface. */
  kind: "skin" | "shoe" | "metal";
};

type Frame = {
  s: 1 | -1;
  /** A point given as: outward from the ankle's centre line, height, forward. */
  at: (out: number, y: number, z: number) => V3;
  ax: number;
  ankleY: number;
  ankleZ: number;
  heelY: number;
  heelZ: number;
  ballZ: number;
  toeZ: number;
  /** Height of the underside of the foot at a point along it. */
  underside: (z: number) => number;
};

function frameOf(plan: BodyPlan, s: 1 | -1): Frame {
  const m = plan.marks;
  const ax = m.ankle[0];
  const toeZ = m.toe[2] + 0.012;
  const ballZ = toeZ - 0.058;
  const heelZ = m.heel[2] - 0.004;
  const heelY = m.lift;
  return {
    s,
    at: (out, y, z) => [s * (ax + out), y, z],
    ax,
    ankleY: m.ankle[1],
    ankleZ: m.ankle[2],
    heelY,
    heelZ,
    ballZ,
    toeZ,
    underside: (z) => (z >= ballZ ? 0 : heelY * Math.min(1, (ballZ - z) / (ballZ - heelZ))),
  };
}

function footOps(plan: BodyPlan, f: Frame): Op[] {
  const m = plan.marks;
  const big = m.feminine ? 1 : 1.1;
  const ops: Op[] = [];
  const add = (shape: Shape, k: number) => ops.push({ shape, mode: "add", k });
  const { at, heelY, heelZ, ballZ, ankleY, ankleZ } = f;

  // Lower shin and the two ankle bones.
  add(cone(at(0, ankleY + 0.085, ankleZ + 0.004), at(0, ankleY, ankleZ), m.ankleRadius * 1.12, m.ankleRadius * 0.98), 0);
  add(sphere(at(0.021 * big, ankleY + 0.004, ankleZ - 0.002), 0.0125 * big), 0.012);
  add(sphere(at(-0.02 * big, ankleY + 0.01, ankleZ + 0.002), 0.012 * big), 0.012);
  // Heel and the cord above it.
  add(stretch(sphere(at(0, heelY + 0.027, heelZ), 0.027 * big), at(0, heelY + 0.027, heelZ), [0.92, 1, 1.05]), 0.016);
  add(cone(at(0, heelY + 0.04, heelZ - 0.004), at(0, ankleY + 0.05, ankleZ - 0.016), 0.012, 0.01), 0.014);
  // The body of the foot, from heel to ball, with the instep on top.
  add(cone(at(0, heelY + 0.026, heelZ + 0.004), at(0.002, 0.021, ballZ), 0.026 * big, 0.021 * big), 0.016);
  add(cone(at(0, ankleY - 0.004, ankleZ + 0.012), at(0, 0.03, ballZ - 0.004), 0.027 * big, 0.016 * big), 0.016);
  // The ball: broad, a little toward the big toe.
  add(ellipsoid(at(-0.002, 0.019, ballZ + 0.002), [0.041 * big, 0.018, 0.027]), 0.014);
  // Five toes, the big one inside.
  const toes: [out: number, length: number, radius: number][] = [
    [-0.025, 0.046, 0.0108],
    [-0.0095, 0.045, 0.0082],
    [0.0035, 0.04, 0.0076],
    [0.0155, 0.034, 0.0072],
    [0.0265, 0.027, 0.0068],
  ];
  toes.forEach(([out, length, radius], i) => {
    const start = ballZ + 0.012 - i * 0.004;
    const root = at(out * big, 0.0135, start);
    const knuckle = at(out * big * 1.02, 0.0125, start + length * big * 0.55);
    const tip = at(out * big * 1.03, 0.0098, start + length * big);
    add(cone(root, knuckle, radius * big, radius * big * 0.92), 0.0045);
    add(cone(knuckle, tip, radius * big * 0.92, radius * big * 0.86), 0.003);
  });
  // The arch lifts the inner edge between heel and ball.
  ops.push({ shape: ellipsoid(at(-0.03, heelY * 0.5 - 0.004, (heelZ + ballZ) / 2 + 0.006), [0.024, 0.02 + heelY * 0.35, 0.04]), mode: "sub", k: 0.012 });
  return ops;
}

function hexToLinear(color: string): RGB {
  const n = parseInt(color.slice(1), 16);
  const lin = (v: number): number => {
    const c = v / 255;
    return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
  };
  return { r: lin((n >> 16) & 255), g: lin((n >> 8) & 255), b: lin(n & 255) };
}

const tone = (c: RGB, by: number): RGB => ({ r: c.r * by, g: c.g * by, b: c.b * by });
const put = (out: RGB, c: RGB): void => {
  out.r = c.r;
  out.g = c.g;
  out.b = c.b;
};

/** Sculpt one foot and whatever is worn on it. Positions are in the body's space. */
export function buildFoot(look: Appearance, plan: BodyPlan, s: 1 | -1): FootPiece[] {
  const f = frameOf(plan, s);
  const style: ShoeStyle = look.shoeStyle;
  const { at, heelY, heelZ, ballZ, toeZ, ankleY, ankleZ, underside } = f;
  const centre = s * f.ax;
  const min: V3 = [centre - 0.072, -0.004, heelZ - 0.06];
  const max: V3 = [centre + 0.072, ankleY + 0.09, toeZ + 0.04];
  const skinField = buildField(min, max, FOOT_CELL, footOps(plan, f));
  const pieces: FootPiece[] = [];
  const skinColor = skinTone(look.skin);
  const skin = { r: skinColor.r, g: skinColor.g, b: skinColor.b };
  const nail = { r: skin.r * 0.9 + 0.1, g: skin.g * 0.82 + 0.1, b: skin.b * 0.82 + 0.1 };

  const covered = style === "sneakers" || style === "boots";
  if (!covered) {
    // The bare foot stops just above the ankle, tucked under the body's own shin (kept down to
    // 3 cm over the ankle), so there is no second, thicker sleeve of skin on the leg.
    const footOnly = cloneField(skinField);
    mapField(footOnly, (d, _x, y) => Math.max(d, y - (ankleY + 0.036)), 0.05);
    pieces.push({
      name: "foot",
      surface: meshField(footOnly),
      field: footOnly,
      roughness: 0.52,
      kind: "skin",
      color: (_x, y, z, out) => {
        put(out, skin);
        // Toenails: a paler patch on top of each toe tip.
        if (z > ballZ + 0.03 && y > 0.016) put(out, nail);
      },
    });
  }
  if (style === "barefoot") return pieces;

  const shoe = hexToLinear(look.shoes);
  const white = hexToLinear("#f3f0ea");
  const rubber = tone(shoe, 0.4);

  /** The foot pushed out by `thick`, kept where `outline` is negative, plus solid extras. */
  const cut = (thick: number, outline: (x: number, y: number, z: number) => number, extras: { shape: Shape; k: number }[], hem = 0.0025): Field => {
    const field = cloneField(skinField);
    mapField(field, (d) => d - thick, 0.06);
    mapField(field, (d, x, y, z) => smax(d, outline(x, y, z), hem), 0.05);
    for (const extra of extras) applyOp(field, { shape: extra.shape, mode: "add", k: extra.k });
    // Nothing goes below the ground.
    mapField(field, (d, _x, y) => Math.max(d, -y), 0.05);
    return field;
  };
  const out = (x: number): number => s * x - f.ax;
  // A closed shoe is smooth over the toes.
  const toeBox = { shape: ellipsoid(at(0, 0.02, ballZ + 0.02), [0.04, 0.019, 0.042]), k: 0.008 };

  if (style === "sneakers") {
    const cuff = ankleY + 0.012;
    const soleTop = heelY + 0.014;
    const sole = stretch(cone(at(0, 0.004, heelZ + 0.004), at(0, 0.004, toeZ - 0.018), 0.031, 0.036), at(0, 0.004, heelZ), [1.08, 0.62, 1]);
    const field = cut(0.0085, (_x, y) => y - cuff, [{ shape: sole, k: 0.006 }, { ...toeBox, shape: ellipsoid(at(0, 0.024, ballZ + 0.02), [0.042, 0.023, 0.044]) }], 0.006);
    // A padded collar and a tongue standing up from the laces.
    applyOp(field, { shape: stretch(sphere(at(0, cuff - 0.004, ankleZ - 0.002), 0.034), at(0, cuff - 0.004, ankleZ), [1, 0.34, 1.12]), mode: "add", k: 0.006 });
    applyOp(field, { shape: cone(at(0, cuff + 0.006, ankleZ + 0.026), at(0, 0.05, ballZ - 0.03), 0.014, 0.012), mode: "add", k: 0.005 });
    applyOp(field, { shape: cone(at(0, cuff + 0.03, ankleZ), at(0, cuff - 0.01, ankleZ), 0.024, 0.024), mode: "sub", k: 0.004 });
    pieces.push({
      name: "sneakers",
      surface: meshField(field),
      field,
      roughness: 0.62,
      kind: "shoe",
      color: (x, y, z, o) => {
        put(o, shoe);
        const across = out(x);
        const alongLace = (z - (ankleZ + 0.03)) / (ballZ - 0.012 - (ankleZ + 0.03));
        if (y < soleTop - 0.003) put(o, white);
        else if (y < soleTop + 0.0015) put(o, tone(shoe, 0.7));
        else if (z > ballZ + 0.018 && y < 0.04) put(o, white);
        else if (Math.abs(across) < 0.017 && alongLace > 0 && alongLace < 1 && y > 0.04) {
          // Laces: bars across a paler tongue.
          put(o, tone(white, 0.86));
          if ((alongLace * 5.5) % 1 < 0.42) put(o, white);
        } else if (z < heelZ + 0.012 && y > soleTop + 0.02) put(o, white);
        else if (y > cuff - 0.007) put(o, tone(shoe, 0.72));
        // A stripe down the outer side.
        else if (across > 0.02 && Math.abs(z - (ankleZ + 0.035) - (y - 0.03) * 0.9) < 0.006) put(o, white);
      },
    });
  } else if (style === "boots") {
    const sole = stretch(cone(at(0, 0.004, heelZ + 0.002), at(0, 0.004, toeZ - 0.016), 0.031, 0.034), at(0, 0.004, heelZ), [1.06, 0.5, 1]);
    const block = stretch(sphere(at(0, heelY * 0.5, heelZ + 0.004), 0.03), at(0, heelY * 0.5, heelZ + 0.004), [0.95, Math.max(0.3, heelY / 0.05), 1]);
    // (It stops low on the ankle: the shaft, cut from the leg itself, comes down over it,
    // so the two meet at the leg's own width instead of the foot's wider column.)
    const field = cut(0.0075, (_x, y) => y - (ankleY + 0.055), [{ shape: sole, k: 0.005 }, { shape: block, k: 0.004 }, { ...toeBox, shape: ellipsoid(at(0, 0.023, ballZ + 0.02), [0.041, 0.022, 0.044]) }]);
    pieces.push({
      name: "boots",
      surface: meshField(field),
      field,
      roughness: 0.42,
      kind: "shoe",
      color: (x, y, z, o) => {
        put(o, shoe);
        if (y < 0.011 || (z < heelZ + 0.03 && y < heelY - 0.002)) put(o, rubber);
        // A welt line and a seam up the back.
        else if (y < 0.0155) put(o, tone(shoe, 0.62));
        else if (Math.abs(out(x)) < 0.003 && z < heelZ - 0.01) put(o, tone(shoe, 0.7));
      },
    });
  } else if (style === "flats") {
    // Open over the instep; closed at the toe and round the heel.
    const open = (x: number, y: number, z: number): number => {
      const dx = out(x) / 0.027, dz = (z - (ankleZ + 0.036)) / 0.058, dy = (y - (underside(z) + 0.05)) / 0.04;
      return (Math.hypot(dx, dy, dz) - 1) * 0.027;
    };
    const sole = stretch(cone(at(0, 0.003, heelZ + 0.004), at(0, 0.003, toeZ - 0.02), 0.027, 0.033), at(0, 0.003, heelZ), [1.02, 0.3, 1]);
    const field = cut(0.0042, (x, y, z) => Math.max(y - (underside(z) + 0.047), -open(x, y, z)), [{ shape: sole, k: 0.003 }, toeBox]);
    pieces.push({
      name: "flats",
      surface: meshField(field),
      field,
      roughness: 0.36,
      kind: "shoe",
      color: (x, y, z, o) => {
        put(o, shoe);
        if (y < 0.006) put(o, rubber);
        // A small bow on the toe.
        const bx = out(x), bz = z - (ballZ + 0.022);
        if (y > 0.02 && Math.abs(bz) < 0.005 && Math.abs(bx) < 0.013 && Math.abs(bx) > 0.002) put(o, tone(shoe, 0.6));
      },
    });
  } else {
    // Heels: a sole under the foot, a thin heel, and straps over the toes and round the ankle.
    const band = (v: number, half: number): number => Math.abs(v) - half;
    const strapY = ankleY + 0.016;
    const outline = (x: number, y: number, z: number): number => {
      const sole = y - (underside(z) + 0.0065);
      const toeStrap = Math.max(band(z - (ballZ + 0.004), 0.0085), -(y - underside(z) - 0.004));
      const ankleStrap = Math.max(band(y - strapY, 0.0045), z - (ankleZ + 0.05));
      const backStay = Math.max(band(out(x), 0.0065), z - (heelZ - 0.012), y - strapY);
      const cup = Math.max(z - (heelZ + 0.006), y - (heelY + 0.03));
      return Math.min(sole, toeStrap, ankleStrap, backStay, cup);
    };
    const spike = cone(at(0, heelY + 0.004, heelZ - 0.002), at(0, 0.003, heelZ - 0.01), 0.011, 0.0042);
    const field = cut(0.0048, outline, [{ shape: spike, k: 0.004 }], 0.0018);
    pieces.push({
      name: "heels",
      surface: meshField(field),
      field,
      roughness: 0.3,
      kind: "shoe",
      color: (x, y, z, o) => {
        put(o, shoe);
        if (y < underside(z) + 0.002 && z > heelZ + 0.02) put(o, rubber);
        // A buckle on the outer ankle.
        if (Math.abs(y - strapY) < 0.006 && out(x) > 0.012 && Math.abs(z - ankleZ) < 0.006) put(o, { r: 0.75, g: 0.6, b: 0.25 });
      },
    });
  }
  return pieces;
}
