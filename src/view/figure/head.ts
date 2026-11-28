import type { Appearance } from "../../sim/appearance";
import { tri } from "./body";
import { buildField, cone, ellipsoid, loft, sphere, unionOf, type Field, type Op, type Shape, type V3 } from "./field";

/**
 * The head is sculpted in its own space: the origin is the top of the neck,
 * y is up, and the face looks along +z. Measurements are metres on an adult.
 */
export type HeadPlan = {
  ops: Op[];
  min: V3;
  max: V3;
  /** Uniform scale of the head on the body. */
  scale: number;
  eye: { x: number; y: number; z: number; radius: number; tilt: number };
  /** The skull without features, for fitting hair. */
  scalp: Shape;
  cranium: Shape;
  /** Painted areas, each a shape that is negative inside. */
  paint: { lips: Shape; lipZ: number; almondL: Shape; almondR: Shape; nostrils: Shape; cheeks: V3; mouthY: number; rise: number; cavity: Shape };
  /** Where the mouth is, for moving it. `half` is the distance from the middle to a corner. */
  mouth: { y: number; z: number; half: number; rise: number; full: number; wide: number };
  browPath: { inner: V3; peak: V3; tail: V3; radius: number };
  /** The eye opening: half-width, height above its centre line, and the two arcs that bound it. */
  opening: { a: number; b: number; y: number; upOff: number; upR: number; lowOff: number; lowR: number };
  nose: { y: number; wide: number };
  feminine: boolean;
};

export const HEAD_CELL = 0.002;


export function planHead(look: Appearance, neck: { from: V3; to: V3; r0: number; r1: number }): HeadPlan {
  const fem = look.frame === "feminine";
  const scale = (fem ? 1.12 : 1.09) * tri(look.headSize, 0.93, 1, 1.07);
  const jaw = tri(look.jaw, 0.9, 1, 1.12) * (fem ? 1 : 1.06);
  const chin = tri(look.chin, -0.006, 0, 0.008) + (fem ? 0 : 0.003);
  const cheeks = tri(look.cheeks, 0.72, 1, 1.28);
  const eyeSize = tri(look.eyeSize, 0.84, 1, 1.17) * (fem ? 1.09 : 0.96);
  const spacing = tri(look.eyeSpacing, 0.9, 1, 1.1);
  const tilt = tri(look.eyeTilt, -0.12, 0.1, 0.3);
  const noseLen = tri(look.noseSize, -0.005, 0, 0.007) + (fem ? 0 : 0.002);
  const noseWide = tri(look.noseWidth, 0.8, 1, 1.3) * (fem ? 1 : 1.1);
  const full = tri(look.lips, 0.62, 1, 1.42) * (fem ? 1.2 : 0.9);
  const mouthWide = tri(look.mouthWidth, 0.86, 1, 1.16) * (fem ? 0.98 : 1.0);
  const ears = tri(look.ears, 0.82, 1, 1.22);
  const brow = tri(look.browWeight, 0.6, 1, 1.5) * (fem ? 0.9 : 1.2);
  const arch = tri(look.browArch, -0.003, 0.0015, 0.006);

  const smile = tri(look.smile, -0.1, 0.12, 0.36);

  const eyeX = 0.0302 * spacing;
  const eyeY = 0.102;
  const eyeZ = 0.0545;
  const eyeR = 0.0138;

  const ops: Op[] = [];
  const add = (shape: Shape, k: number) => ops.push({ shape, mode: "add", k });
  const sub = (shape: Shape, k: number) => ops.push({ shape, mode: "sub", k });
  const pair = (make: (s: 1 | -1) => Shape, k: number, mode: "add" | "sub" = "add") => {
    ops.push({ shape: make(1), mode, k }, { shape: make(-1), mode, k });
  };

  // The head is one column whose outline is set at each height: a small chin, a
  // jaw that widens to the cheekbones, a full brow, and a rounded crown.
  const jawWide = (fem ? 1 : 1.2) * jaw;
  const chinDrop = chin * 0.8;
  const cranium = ellipsoid([0, 0.13, -0.014], [fem ? 0.0685 : 0.0745, 0.092, 0.093]);
  const column = loft([
    // Chin: small, and set forward of the neck so there is a jawline under it.
    { y: 0.021 - chinDrop, rx: (fem ? 0.0195 : 0.024) * jawWide, rz: 0.02, cz: 0.0505 + chin * 0.5 },
    { y: 0.03 - chinDrop * 0.5, rx: (fem ? 0.0295 : 0.035) * jawWide, rz: 0.033, cz: 0.035 + chin * 0.3 },
    { y: 0.043, rx: (fem ? 0.039 : 0.045) * jawWide, rz: 0.05, cz: 0.02 },
    { y: 0.06, rx: (fem ? 0.0465 : 0.054) * (0.6 + 0.4 * jawWide), rz: 0.064, cz: 0.007 },
    { y: 0.088, rx: fem ? 0.0575 : 0.064, rz: 0.076, cz: -0.006 },
    { y: 0.125, rx: fem ? 0.0655 : 0.071, rz: 0.087, cz: -0.013 },
    { y: 0.165, rx: fem ? 0.0655 : 0.069, rz: 0.086, cz: -0.014 },
    { y: 0.198, rx: 0.052, rz: 0.068, cz: -0.014 },
    { y: 0.216, rx: 0.026, rz: 0.034, cz: -0.014 },
  ]);
  add(column, 0);
  add(cranium, 0.02);
  // Cheekbones, and a little softness beside the mouth.
  pair((s) => ellipsoid([s * 0.035, 0.082, 0.046], [0.017 * cheeks, 0.013 * cheeks, 0.016 * cheeks]), 0.024);
  pair((s) => ellipsoid([s * 0.025, 0.062, 0.05], [0.011 * cheeks, 0.014 * cheeks, 0.01 * cheeks]), 0.03);
  // Mouth mound.
  add(ellipsoid([0, 0.051, 0.056], [0.024, 0.022, 0.023]), 0.022);
  // Brow ridge.
  pair((s) => cone([s * 0.014, eyeY + 0.0185, 0.0705], [s * 0.05, eyeY + 0.0165, 0.053], fem ? 0.005 : 0.0095, fem ? 0.0045 : 0.007), 0.016);

  const scalp = unionOf([cranium, column], 0.02);

  // The neck: the same cone the body's collar is cut around.
  const inv = 1 / scale;
  add(cone([neck.from[0] * inv, neck.from[1] * inv, neck.from[2] * inv], [neck.to[0] * inv, neck.to[1] * inv, neck.to[2] * inv], neck.r0 * inv, neck.r1 * inv), 0.022);

  // Eyes: hollow the socket, lay a lid over the ball, then open the lid.
  pair((s) => sphere([s * eyeX, eyeY - 0.001, eyeZ + eyeR + 0.0115], 0.0128), 0.008, "sub");
  pair((s) => sphere([s * eyeX, eyeY, eyeZ], eyeR + 0.0022), 0.006);
  // The opening is a lens: two arcs meeting in a point at each corner, with the
  // upper lid lying across the top of the iris.
  const openA = 0.0178 * eyeSize;
  const openB = 0.0078 * eyeSize;
  const openY = eyeY - 0.003;
  // The upper lid arches high; the lower lid is nearly flat.
  const arcs = { upOff: openB * 0.8, upR: openB * 1.7, lowOff: openB * 1.25, lowR: openB * 1.95 };
  const almond = (s: 1 | -1): Shape => {
    const z = eyeZ + eyeR + 0.001;
    const upper = ellipsoid([s * eyeX, openY - arcs.upOff, z], [openA * 1.18, arcs.upR, 0.0115], [0, 0, s * tilt]);
    const lower = ellipsoid([s * eyeX, openY + arcs.lowOff, z], [openA * 1.18, arcs.lowR, 0.0115], [0, 0, s * tilt]);
    return {
      min: [s * eyeX - openA * 1.3, openY - openB * 3.5, z - 0.0115],
      max: [s * eyeX + openA * 1.3, openY + openB * 3.5, z + 0.0115],
      dist: (x, y, zz) => Math.max(upper.dist(x, y, zz), lower.dist(x, y, zz)),
    };
  };
  const almondL = almond(1);
  const almondR = almond(-1);
  sub(almondL, 0.001);
  sub(almondR, 0.001);
  // Nose: barely a bridge, a small soft tip, and nostrils tucked underneath.
  const tipZ = 0.091 + noseLen;
  const noseY = 0.0715 - noseLen * 0.3;
  add(cone([0, eyeY - 0.002, 0.0665], [0, noseY + 0.008, tipZ - 0.0065], fem ? 0.0026 : 0.0036, (fem ? 0.0042 : 0.0056) * (0.7 + 0.3 * noseWide)), 0.01);
  add(sphere([0, noseY + 0.0015, tipZ], (fem ? 0.0056 : 0.0072) * (0.75 + 0.25 * noseWide)), 0.006);
  pair((s) => sphere([s * 0.0078 * noseWide, noseY - 0.002, tipZ - 0.009], fem ? 0.004 : 0.0052), 0.0055);
  const nostril = (s: 1 | -1): Shape => ellipsoid([s * 0.0036 * noseWide, noseY - 0.0058, tipZ - 0.0082], [0.0019, 0.0013, 0.0021]);
  sub(nostril(1), 0.001);
  sub(nostril(-1), 0.001);

  // Mouth. The upper lip is two lobes meeting in a bow; the lower is one fuller pad.
  // `smile` turns the outer ends up or down.
  const mouthY = 0.0475;
  const lipZ = 0.0768;
  const rise = Math.tan(smile);
  const lobe = (s: 1 | -1): Shape =>
    ellipsoid([s * 0.009 * mouthWide, mouthY + 0.0034 * full + rise * 0.004, lipZ - 0.0012], [0.0118 * mouthWide, 0.0046 * full, 0.0078], [0, s * 0.32, s * smile]);
  const bow = (s: 1 | -1): Shape => ellipsoid([s * 0.0046 * mouthWide, mouthY + 0.0056 * full, lipZ + 0.0024], [0.0052, 0.0034 * full, 0.0052]);
  const lower = ellipsoid([0, mouthY - 0.005 * full, lipZ + 0.0002], [0.0138 * mouthWide, 0.0068 * full, 0.0084]);
  const lowerEnd = (s: 1 | -1): Shape =>
    ellipsoid([s * 0.012 * mouthWide, mouthY - 0.0026 * full + rise * 0.0055, lipZ - 0.0034], [0.008 * mouthWide, 0.0038 * full, 0.006], [0, s * 0.4, s * (smile + 0.1)]);
  const lipShapes = [lobe(1), lobe(-1), bow(1), bow(-1), lower, lowerEnd(1), lowerEnd(-1)];
  for (const shape of lipShapes) add(shape, 0.0022);
  const part = (s: 1 | -1): Shape => ellipsoid([s * 0.0105 * mouthWide, mouthY + rise * 0.0052, lipZ + 0.0058], [0.0122 * mouthWide, 0.0027, 0.0095], [0, s * 0.3, s * smile]);
  sub(part(1), 0.002);
  sub(part(-1), 0.002);
  // Groove under the nose and the dip under the lip.
  sub(ellipsoid([0, mouthY - 0.0165 * (0.6 + 0.4 * full), lipZ + 0.002], [0.012, 0.004, 0.008]), 0.006);
  const lips = unionOf(lipShapes, 0.0025);
  // The inside of the mouth, reached through the line between the lips.
  const hollow = ellipsoid([0, mouthY - 0.004, lipZ - 0.0105], [0.0185 * mouthWide, 0.0085, 0.0105]);
  sub(hollow, 0.0015);
  const cavity = unionOf([hollow, part(1), part(-1)]);

  // Ears.
  pair((s) => ellipsoid([s * (fem ? 0.0728 : 0.077), 0.09, -0.006], [0.0062, 0.03 * ears, 0.0175 * ears], [0, s * 0.42, -s * 0.14]), 0.006);
  pair((s) => ellipsoid([s * ((fem ? 0.0772 : 0.0815) + 0.004 * ears), 0.092, 0.0], [0.0042, 0.019 * ears, 0.0095 * ears], [0, s * 0.42, -s * 0.14]), 0.004, "sub");

  const reach = 0.012;
  const min: V3 = [-0.1 - reach, neck.from[1] * inv - 0.012, -0.125];
  const max: V3 = [0.1 + reach, 0.24, 0.125];
  return {
    ops,
    min,
    max,
    scale,
    eye: { x: eyeX, y: eyeY, z: eyeZ, radius: eyeR, tilt },
    scalp,
    cranium,
    paint: { lips, lipZ, almondL, almondR, nostrils: unionOf([nostril(1), nostril(-1)]), cheeks: [0.038, 0.074, 0.05], mouthY, rise, cavity },
    mouth: { y: mouthY, z: lipZ, half: 0.0235 * mouthWide, rise, full, wide: mouthWide },
    opening: { a: openA, b: openB, y: openY, ...arcs },
    nose: { y: noseY, wide: noseWide },
    feminine: fem,
    browPath: {
      inner: [0.012, eyeY + 0.0158 + (fem ? 0.001 : -0.002), 0],
      peak: [0.036, eyeY + 0.0205 + arch + (fem ? 0.001 : -0.0015), 0],
      tail: [0.054, eyeY + 0.0152 + arch * 0.3, 0],
      radius: 0.0034 * brow,
    },
  };
}

export type HeadBuild = { field: Field };

export function sculptHead(plan: HeadPlan): HeadBuild {
  return { field: buildField(plan.min, plan.max, HEAD_CELL, plan.ops) };
}

type RGB = { r: number; g: number; b: number };

export type HeadPalette = { skin: RGB };

/**
 * The broad colour of the head: skin, and the dark inside of the mouth. Brows,
 * lashes, lips, and shading are painted in a separate layer over this.
 */
export function paintHead(plan: HeadPlan, palette: HeadPalette, x: number, y: number, z: number, out: RGB): void {
  out.r = palette.skin.r;
  out.g = palette.skin.g;
  out.b = palette.skin.b;
  const p = plan.paint;
  if (z > 0.01 && p.cavity.dist(x, y, z) < 0.0012 && z < p.lipZ + 0.0025) {
    out.r = palette.skin.r * 0.2 + 0.03;
    out.g = palette.skin.g * 0.08;
    out.b = palette.skin.b * 0.08;
  }
}

export const FACE_MOVES = ["jaw", "smile", "frown", "browUp", "browDown", "pucker"] as const;
export type FaceMove = (typeof FACE_MOVES)[number];

const ramp = (lo: number, hi: number, v: number): number => {
  const t = Math.min(1, Math.max(0, (v - lo) / (hi - lo)));
  return t * t * (3 - 2 * t);
};
const bump = (dx: number, dy: number, dz: number, r: number): number => Math.exp(-(dx * dx + dy * dy + dz * dz) / (2 * r * r));

/**
 * How each point of the face moves for each expression, as offsets from the
 * sculpted position. The mesh blends these to open the jaw, smile, and so on.
 */
export function faceMoves(plan: HeadPlan, positions: Float32Array): Record<FaceMove, Float32Array> {
  const count = positions.length / 3;
  const out = Object.fromEntries(FACE_MOVES.map((name) => [name, new Float32Array(count * 3)])) as Record<FaceMove, Float32Array>;
  const { y: mouthY, z: lipZ, half, rise } = plan.mouth;
  const browY = plan.eye.y + 0.0175;
  const hingeY = 0.068, hingeZ = -0.004, open = 0.2;
  const cos = Math.cos(open), sin = Math.sin(open);
  for (let i = 0; i < count; i++) {
    const x = positions[i * 3], y = positions[i * 3 + 1], z = positions[i * 3 + 2];
    const ax = Math.abs(x), side = x < 0 ? -1 : 1;
    const front = ramp(-0.01, 0.03, z);
    if (front <= 0) continue;
    const at = i * 3;

    // Jaw: everything under the line of the lips swings down about a hinge near the ear.
    const seam = mouthY + rise * ax * 0.5;
    const under = ramp(seam + 0.0012, seam - 0.0012, y) * (1 - ramp(0.034, 0.062, ax)) * ramp(-0.035, 0.004, y) * front;
    if (under > 0) {
      const ry = y - hingeY, rz = z - hingeZ;
      out.jaw[at + 1] = (ry * cos - rz * sin - ry) * under;
      out.jaw[at + 2] = (ry * sin + rz * cos - rz) * under;
    }

    // Corners of the mouth.
    const cy = mouthY + rise * half * 0.5;
    const corner = bump(ax - half, y - cy, z - (lipZ - 0.004), 0.0125);
    const cheek = bump(ax - 0.036, y - (mouthY + 0.03), z - 0.05, 0.017);
    const lipsNear = bump(x * 0.6, y - mouthY, z - lipZ, 0.02);
    out.smile[at] = side * (0.0048 * corner + ax * 0.1 * lipsNear);
    out.smile[at + 1] = 0.0058 * corner + 0.0022 * cheek;
    out.smile[at + 2] = -0.0022 * corner + 0.0016 * cheek;
    out.frown[at] = side * 0.0008 * corner;
    out.frown[at + 1] = -0.0052 * corner;
    out.frown[at + 2] = -0.001 * corner;
    out.pucker[at] = -side * (0.0062 * corner + ax * 0.16 * lipsNear);
    out.pucker[at + 2] = 0.0026 * lipsNear;

    // Brows.
    const alongBrow = ramp(0.004, 0.014, ax) * (1 - ramp(0.058, 0.07, ax));
    const brow = Math.exp(-((y - browY) ** 2) / (2 * 0.0085 * 0.0085)) * alongBrow * ramp(0.03, 0.05, z);
    out.browUp[at + 1] = 0.0046 * brow;
    const inner = bump(ax - 0.017, y - browY, 0, 0.012) * ramp(0.03, 0.05, z);
    out.browDown[at] = -side * 0.0016 * inner;
    out.browDown[at + 1] = -0.004 * inner + 0.001 * brow;
  }
  return out;
}
