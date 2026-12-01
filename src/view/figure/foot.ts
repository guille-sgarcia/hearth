import type { Appearance, ShoeStyle } from "../../sim/appearance";
import type { BodyPlan } from "./body";
import { applyOp, cloneField, cone, crispEdges, ellipsoid, mapField, meshField, smax, sphere, stretch, type Field, type Shape, type Surface, type V3 } from "./field";
import { meshDistanceField, smoothField, type MeshInput } from "./person";

/**
 * Shoes are cut round the person's own foot on a finer grid than the body, one
 * foot at a time, and ride the foot bone rigidly. In heels the foot itself is
 * tipped (person.ts): the rear lifts while the toes stay flat on the ground.
 */
export const FOOT_CELL = 0.003;

type RGB = { r: number; g: number; b: number };

export type FootPiece = {
  name: string;
  surface: Surface;
  field: Field;
  color: (x: number, y: number, z: number, out: RGB) => void;
  roughness: number;
  kind: "shoe" | "metal";
  /** The sole, drawn crisp by the material up to `hi` (vertex colour is too coarse for its line). */
  band?: { lo: number; hi: number; color: RGB };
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
  // How high the heel's underside stands: on the ground, or raised in heels.
  const heelY = m.heel[1] - 0.034;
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

function hexToLinear(color: string): RGB {
  const n = parseInt(color.slice(1), 16);
  const lin = (v: number): number => {
    const c = v / 255;
    return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
  };
  return { r: lin((n >> 16) & 255), g: lin((n >> 8) & 255), b: lin(n & 255) };
}

// (A live view, so a recoloured shoe carries its darker parts with it.)
const tone = (c: RGB, by: number): RGB => ({ get r() { return c.r * by; }, get g() { return c.g * by; }, get b() { return c.b * by; } });
const put = (out: RGB, c: RGB): void => {
  out.r = c.r;
  out.g = c.g;
  out.b = c.b;
};

/** Sculpt one foot and whatever is worn on it. Positions are in the body's space. */
export function buildFoot(look: Appearance, plan: BodyPlan, s: 1 | -1, skin: MeshInput & { top: number }, shoeColor: RGB = hexToLinear(look.shoes)): FootPiece[] {
  const f = frameOf(plan, s);
  const style: ShoeStyle = look.shoeStyle;
  const { at, heelY, heelZ, ballZ, toeZ, ankleY, ankleZ, underside } = f;
  const centre = s * f.ax;
  const min: V3 = [centre - 0.072, -0.004, heelZ - 0.06];
  const max: V3 = [centre + 0.072, ankleY + 0.09, toeZ + 0.04];
  const pieces: FootPiece[] = [];
  if (style === "barefoot") return pieces;
  // The shoe is cut round the person's own foot (the MakeHuman foot, tipped for a heel). The
  // shin is cut off at the box's top, so a core down its middle keeps the flood out of it.
  const ar = plan.marks.ankleRadius;
  const core = cone(at(0, skin.top + 0.05, ankleZ - 0.004), at(0, ankleY + 0.01, ankleZ), ar * 0.75, ar * 0.6);
  const skinField = meshDistanceField(skin, min, max, FOOT_CELL, [core], 4);
  const shoe = shoeColor;
  const white = hexToLinear("#f3f0ea");
  const rubber = tone(shoe, 0.4);

  /** The foot pushed out by `thick`, kept where `outline` is negative, plus solid extras. */
  const cut = (thick: number, outline: (x: number, y: number, z: number) => number, extras: { shape: Shape; k: number }[], hem = 0.0025, sole?: { welt: number; top: number }, taper?: (y: number) => number): Field => {
    // A closed shoe bridges the toes and the small forms of the foot; a strap hugs them.
    // (Heels' straps bridge the toes too, so the vamp is one clean band, not a row of knuckles.)
    const field = smoothField(skinField, 5);
    const print = sole ? footprint(field) : null;
    // (`taper` draws the upper in toward the skin by that much at a height.)
    mapField(field, taper ? (d, _x, y) => d - thick + taper(y) : (d) => d - thick, 0.06);
    // (Extras go on before the cut, so a toe box is trimmed by the same clean edge as the upper.)
    for (const extra of extras) applyOp(field, { shape: extra.shape, mode: "add", k: extra.k });
    edges.set(field, { shell: cloneField(field), outline });
    mapField(field, (d, x, y, z) => smax(d, outline(x, y, z), hem), 0.05);
    if (sole && print) addSole(field, print, thick + sole.welt, sole.top);
    // Nothing goes below the ground (a sneaker's toe springs up off it).
    mapField(field, (d, _x, y, z) => Math.max(d, spring(z) - y), 0.05);
    return field;
  };
  /**
   * A sole: the foot's own footprint (the skin seen from below, over its lowest 2 cm),
   * pushed out by `thick` and stood straight up from the ground to `top`, so it meets
   * the upper flush all round instead of being a separate plate.
   */
  const lift = plan.marks.lift;
  const footprint = (base: Field): Float32Array => {
    const { nx, ny, nz, cell, oy, data } = base;
    const print = new Float32Array(nx * nz).fill(1);
    const j0 = Math.max(0, Math.floor((lift - 0.004 - oy) / cell)), j1 = Math.min(ny - 1, Math.ceil((lift + 0.02 - oy) / cell));
    for (let k = 0; k < nz; k++)
      for (let j = j0; j <= j1; j++)
        for (let i = 0; i < nx; i++) {
          const d = data[i + j * nx + k * nx * ny];
          if (d < print[i + k * nx]) print[i + k * nx] = d;
        }
    return print;
  };
  const addSole = (field: Field, print: Float32Array, thick: number, top: number): void => {
    const { nx, cell, ox, oz } = field;
    mapField(field, (d, x, y, z) => {
      const at = Math.round((x - ox) / cell) + Math.round((z - oz) / cell) * nx;
      return Math.min(d, Math.max(print[at] - thick, y - top, -y));
    });
  };
  /** The cut edges (a collar, a strap) made crisp; see `crispEdges`. */
  const edges = new Map<Field, { shell: Field; outline: (x: number, y: number, z: number) => number }>();
  const meshShoe = (field: Field): Surface => {
    const e = edges.get(field)!;
    return crispEdges(meshField(field), e.shell, e.outline, field);
  };
  const out = (x: number): number => s * x - f.ax;
  // A trainer's sole curves up off the ground in front of the ball of the foot.
  const spring = (z: number): number => {
    if (style !== "sneakers" || z < ballZ + 0.005) return 0;
    const t = Math.min(1, (z - ballZ - 0.005) / (toeZ + 0.012 - ballZ));
    return 0.014 * t * t;
  };
  // A closed shoe is smooth over the toes.
  const toeBox = { shape: ellipsoid(at(0, 0.02, ballZ + 0.02), [0.04, 0.019, 0.042]), k: 0.008 };

  if (style === "sneakers") {
    const cuff = ankleY + 0.012;
    const soleTop = lift + 0.004;
    // (A wide, soft toe box hides the toes' knuckles; the upper sits close over the foot, so it reads as a shoe, not a blob.)
    const field = cut(0.004, (_x, y) => y - cuff, [{ shape: ellipsoid(at(0, lift + 0.009, ballZ + 0.018), [0.034, 0.0135, 0.042]), k: 0.012 }], 0.005, { welt: 0.0018, top: soleTop });
    // A padded collar and a tongue standing up from the laces.
    applyOp(field, { shape: stretch(sphere(at(0, cuff - 0.004, ankleZ - 0.002), 0.031), at(0, cuff - 0.004, ankleZ), [1, 0.3, 1.1]), mode: "add", k: 0.006 });
    applyOp(field, { shape: cone(at(0, cuff + 0.006, ankleZ + 0.026), at(0, 0.05, ballZ - 0.03), 0.014, 0.012), mode: "add", k: 0.005 });
    applyOp(field, { shape: cone(at(0, cuff + 0.03, ankleZ), at(0, cuff - 0.01, ankleZ), 0.024, 0.024), mode: "sub", k: 0.004 });
    pieces.push({
      name: "sneakers",
      surface: meshShoe(field),
      field,
      roughness: 0.62,
      kind: "shoe",
      band: { lo: -1, hi: soleTop - 0.002, color: tone(white, 0.9) },
      color: (x, y, z, o) => {
        put(o, shoe);
        // On a pale shoe the laces and stitching show grey; on a dark one, white.
        const pale = shoe.r + shoe.g + shoe.b > 1.5;
        const lace = pale ? tone(white, 0.42) : white;
        const across = out(x);
        const alongLace = (z - (ankleZ + 0.03)) / (ballZ - 0.012 - (ankleZ + 0.03));
        // A pale sole with a darker line where it meets the upper.
        if (y < soleTop + 0.001) put(o, tone(shoe, 0.55));
        else if (Math.abs(across) < 0.017 && alongLace > 0 && alongLace < 1 && y > 0.04) {
          // Laces: bars across the tongue, which is a shade off the shoe.
          put(o, pale ? tone(white, 0.8) : tone(shoe, 0.75));
          if ((alongLace * 5.5) % 1 < 0.42) put(o, lace);
        } else if (z < heelZ + 0.012 && y > soleTop + 0.02) put(o, white);
        else if (y > cuff - 0.007) put(o, tone(shoe, 0.72));
        // A stripe down the outer side.
        else if (across > 0.02 && Math.abs(z - (ankleZ + 0.035) - (y - 0.03) * 0.9) < 0.006) put(o, white);
      },
    });
  } else if (style === "boots") {
    // (It stops low on the ankle: the shaft, cut from the leg itself, comes down over it,
    // so the two meet at the leg's own width instead of the foot's wider column.)
    // Its top is drawn in close to the skin, under the shaft, so the shaft runs down into the
    // boot's foot without a step; the toe is a slimmer, lower almond.
    // (The foot's collar laps over the shaft's lower end with a fine, crisp edge: where the two
    // surfaces crossed each other the coarse shaft drew a torn line.)
    const field = cut(0.0065, (_x, y) => y - (ankleY + 0.058), [{ ...toeBox, shape: ellipsoid(at(0, lift + 0.009, ballZ + 0.02), [0.03, 0.013, 0.042]) }], 0.0025, { welt: 0.0015, top: lift + 0.003 }, (y) => 0.0012 * Math.min(1, Math.max(0, (y - ankleY - 0.02) / 0.03)));
    pieces.push({
      name: "boots",
      surface: meshShoe(field),
      field,
      // (The same finish as the shaft, so where the two meet reads as one piece of leather.)
      roughness: 0.6,
      kind: "shoe",
      band: { lo: -1, hi: lift + 0.0025, color: tone(shoe, 0.45) },
      color: (x, y, z, o) => {
        put(o, shoe);
        if (y < lift - 0.004 || (z < heelZ + 0.03 && y < lift + 0.002)) put(o, rubber);
        // A welt line and a seam up the back.
        else if (y < lift + 0.0045) put(o, tone(shoe, 0.5));
        else if (Math.abs(out(x)) < 0.003 && z < heelZ - 0.01) put(o, tone(shoe, 0.7));
      },
    });
  } else if (style === "flats") {
    // Open over the instep; closed at the toe and round the heel.
    const open = (x: number, y: number, z: number): number => {
      const dx = out(x) / 0.027, dz = (z - (ankleZ + 0.036)) / 0.058, dy = (y - (underside(z) + 0.05)) / 0.04;
      return (Math.hypot(dx, dy, dz) - 1) * 0.027;
    };
    const field = cut(0.0042, (x, y, z) => Math.max(y - (underside(z) + 0.047), -open(x, y, z)), [toeBox], 0.0025, { welt: 0.001, top: lift + 0.003 });
    pieces.push({
      name: "flats",
      surface: meshShoe(field),
      field,
      roughness: 0.46,
      kind: "shoe",
      color: (x, y, z, o) => {
        put(o, shoe);
        if (y < lift) put(o, rubber);
        // A small bow on the toe.
        const bx = out(x), bz = z - (ballZ + 0.022);
        if (y > 0.02 && Math.abs(bz) < 0.005 && Math.abs(bx) < 0.013 && Math.abs(bx) > 0.002) put(o, tone(shoe, 0.6));
      },
    });
  } else {
    // Heels: a pump on a thin heel, with a strap round the ankle.
    const band = (v: number, half: number): number => Math.abs(v) - half;
    const strapY = ankleY + 0.016;
    const outline = (x: number, y: number, z: number): number => {
      // A pump: closed over the toes and round the sides, its topline low over the arch so the instep shows.
      const toward = (a: number, b: number): number => {
        const t = Math.min(1, Math.max(0, (z - a) / (b - a)));
        return t * t * (3 - 2 * t);
      };
      const rise = 0.021 + 0.012 * toward(ballZ - 0.04, ballZ) + 0.019 * toward(heelZ + 0.035, heelZ + 0.005);
      const sole = y - (underside(z) + rise);
      const ankleStrap = Math.max(band(y - strapY, 0.0045), z - (ankleZ + 0.05));
      const backStay = Math.max(band(out(x), 0.0065), z - (heelZ - 0.012), y - strapY);
      return Math.min(sole, ankleStrap, backStay);
    };
    const spike = cone(at(0, heelY + 0.004, heelZ - 0.002), at(0, 0.003, heelZ - 0.01), 0.011, 0.0042);
    // A rounded toe box over the toes, so their knuckles and tips never show through.
    const toeCap = { shape: ellipsoid(at(0, 0.016, toeZ - 0.032), [0.035, 0.0185, 0.042]), k: 0.008 };
    const field = cut(0.0045, outline, [{ shape: spike, k: 0.004 }, toeCap], 0.0018);
    pieces.push({
      name: "heels",
      surface: meshShoe(field),
      field,
      roughness: 0.3,
      kind: "shoe",
      color: (_x, y, z, o) => {
        put(o, shoe);
        if (y < underside(z) + 0.002 && z > heelZ + 0.02) put(o, rubber);
      },
    });
  }
  return pieces;
}
