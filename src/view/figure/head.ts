import type { Appearance } from "../../sim/appearance";
import { tri } from "./body";
import { buildField, cone, ellipsoid, applyOp, sample, sphere, unionOf, type Field, type Op, type Shape, type V3 } from "./field";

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
  mouth: { y: number; z: number; half: number; rise: number };
  browPath: { inner: V3; peak: V3; tail: V3; radius: number };
  /** Half-width and half-height of the eye opening. */
  opening: { a: number; b: number; y: number };
};

export const HEAD_CELL = 0.002;


export function planHead(look: Appearance, neck: { from: V3; to: V3; r0: number; r1: number }): HeadPlan {
  const fem = look.frame === "feminine";
  const scale = (fem ? 1.17 : 1.12) * tri(look.headSize, 0.93, 1, 1.07);
  const jaw = tri(look.jaw, 0.9, 1, 1.12) * (fem ? 1 : 1.06);
  const chin = tri(look.chin, -0.006, 0, 0.008) + (fem ? 0 : 0.003);
  const cheeks = tri(look.cheeks, 0.72, 1, 1.28);
  const eyeSize = tri(look.eyeSize, 0.84, 1, 1.17) * (fem ? 1.0 : 0.92);
  const spacing = tri(look.eyeSpacing, 0.9, 1, 1.1);
  const tilt = tri(look.eyeTilt, -0.16, 0.05, 0.26);
  const noseLen = tri(look.noseSize, -0.005, 0, 0.007) + (fem ? 0 : 0.002);
  const noseWide = tri(look.noseWidth, 0.8, 1, 1.3) * (fem ? 1 : 1.1);
  const full = tri(look.lips, 0.62, 1, 1.42) * (fem ? 1.2 : 0.9);
  const mouthWide = tri(look.mouthWidth, 0.86, 1, 1.16) * (fem ? 0.98 : 1.0);
  const ears = tri(look.ears, 0.82, 1, 1.22);
  const brow = tri(look.browWeight, 0.6, 1, 1.5) * (fem ? 0.9 : 1.2);
  const arch = tri(look.browArch, -0.003, 0.0015, 0.006);

  const smile = tri(look.smile, -0.1, 0.12, 0.36);

  const eyeX = 0.0318 * spacing;
  const eyeY = 0.104;
  const eyeZ = 0.0558;
  const eyeR = 0.0138;

  const ops: Op[] = [];
  const add = (shape: Shape, k: number) => ops.push({ shape, mode: "add", k });
  const sub = (shape: Shape, k: number) => ops.push({ shape, mode: "sub", k });
  const pair = (make: (s: 1 | -1) => Shape, k: number, mode: "add" | "sub" = "add") => {
    ops.push({ shape: make(1), mode, k }, { shape: make(-1), mode, k });
  };

  // Skull, face, jaw: a broad brow tapering past high cheekbones to a small chin.
  const cranium = ellipsoid([0, 0.13, -0.014], [fem ? 0.0722 : 0.0768, 0.092, 0.093]);
  const face = ellipsoid([0, fem ? 0.086 : 0.084, 0.016], [(fem ? 0.0595 : 0.065) * (0.7 + 0.3 * jaw), fem ? 0.066 : 0.071, 0.068]);
  add(cranium, 0);
  add(face, 0.03);
  add(ellipsoid([0, fem ? 0.05 : 0.045, 0.02], [(fem ? 0.039 : 0.051) * jaw, fem ? 0.04 : 0.043, 0.05]), 0.024);
  add(ellipsoid([0, (fem ? 0.0265 : 0.02) - chin, 0.057 + chin * 0.5], [(fem ? 0.0148 : 0.023) * (0.7 + 0.3 * jaw), 0.014, 0.0165]), 0.024);
  pair((s) => ellipsoid([s * 0.036, 0.084, 0.046], [0.018 * cheeks, 0.015 * cheeks, 0.016 * cheeks]), 0.024);
  pair((s) => ellipsoid([s * 0.028, 0.062, 0.049], [0.014 * cheeks, 0.018 * cheeks, 0.013 * cheeks]), 0.03);
  // Mouth mound.
  add(ellipsoid([0, 0.051, 0.056], [0.026, 0.023, 0.023]), 0.022);
  // Brow ridge.
  pair((s) => cone([s * 0.014, eyeY + 0.0185, 0.0705], [s * 0.05, eyeY + 0.0165, 0.053], fem ? 0.005 : 0.0095, fem ? 0.0045 : 0.007), 0.016);

  const scalp = unionOf([cranium, face], 0.03);

  // The neck: the same cone the body's collar is cut around.
  const inv = 1 / scale;
  add(cone([neck.from[0] * inv, neck.from[1] * inv, neck.from[2] * inv], [neck.to[0] * inv, neck.to[1] * inv, neck.to[2] * inv], neck.r0 * inv, neck.r1 * inv), 0.022);

  // Eyes: hollow the socket, lay a lid over the ball, then open the lid.
  pair((s) => sphere([s * eyeX, eyeY - 0.001, eyeZ + eyeR + 0.0115], 0.0128), 0.008, "sub");
  pair((s) => sphere([s * eyeX, eyeY, eyeZ], eyeR + 0.0022), 0.006);
  // The opening is a lens: two arcs meeting in a point at each corner, with the
  // upper lid lying across the top of the iris.
  const openA = 0.0192 * eyeSize;
  const openB = 0.0074 * eyeSize;
  const openY = eyeY - 0.0015;
  const almond = (s: 1 | -1): Shape => {
    const z = eyeZ + eyeR + 0.001;
    const upper = ellipsoid([s * eyeX, openY - openB * 1.1, z], [openA * 1.18, openB * 2.1, 0.0115], [0, 0, s * tilt]);
    const lower = ellipsoid([s * eyeX, openY + openB * 1.1, z], [openA * 1.18, openB * 2.1, 0.0115], [0, 0, s * tilt]);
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
  // The fold above the upper lid.
  pair((s) => ellipsoid([s * eyeX, openY + openB + 0.0038, eyeZ + eyeR - 0.0005], [openA * 0.95, 0.0014, 0.0045], [0.35, 0, s * (tilt + 0.06)]), 0.0028, "sub");

  // Nose: barely a bridge, a small soft tip, and nostrils tucked underneath.
  const tipZ = 0.0905 + noseLen;
  const noseY = 0.07 - noseLen * 0.3;
  add(cone([0, eyeY - 0.004, 0.0685], [0, noseY + 0.008, tipZ - 0.006], 0.0038, (fem ? 0.005 : 0.006) * (0.7 + 0.3 * noseWide)), 0.012);
  add(sphere([0, noseY + 0.0015, tipZ], (fem ? 0.0056 : 0.0072) * (0.75 + 0.25 * noseWide)), 0.006);
  pair((s) => sphere([s * 0.0078 * noseWide, noseY - 0.002, tipZ - 0.009], fem ? 0.004 : 0.0052), 0.0055);
  const nostril = (s: 1 | -1): Shape => ellipsoid([s * 0.0042 * noseWide, noseY - 0.0062, tipZ - 0.0065], [0.0022, 0.0016, 0.003]);
  sub(nostril(1), 0.0015);
  sub(nostril(-1), 0.0015);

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
    mouth: { y: mouthY, z: lipZ, half: 0.0235 * mouthWide, rise },
    opening: { a: openA, b: openB, y: openY },
    browPath: {
      inner: [0.012, eyeY + 0.0158 + (fem ? 0.001 : -0.002), 0],
      peak: [0.036, eyeY + 0.0205 + arch + (fem ? 0.001 : -0.0015), 0],
      tail: [0.054, eyeY + 0.0152 + arch * 0.3, 0],
      radius: 0.0034 * brow,
    },
  };
}

/** Find the skin along +z at a point on the face. */
function surfaceZ(field: Field, x: number, y: number): number {
  let z = 0.12;
  const step = field.cell * 0.5;
  while (z > 0 && sample(field, x, y, z) > 0) z -= step;
  return z;
}

export type HeadBuild = { field: Field; brows: Shape; lashes: V3[][] };

export function sculptHead(plan: HeadPlan): HeadBuild {
  const field = buildField(plan.min, plan.max, HEAD_CELL, plan.ops);
  // Brows are laid on the finished skin so they follow the ridge.
  const { inner, peak, tail, radius } = plan.browPath;
  const strokes: Shape[] = [];
  const steps = 7;
  for (const s of [1, -1] as const) {
    let last: V3 | null = null;
    let lastR = 0;
    for (let i = 0; i <= steps; i++) {
      const t = i / steps;
      // A curve from the inner end over the peak to the tail.
      const u = 1 - t;
      const x = u * u * inner[0] + 2 * u * t * peak[0] * 0.98 + t * t * tail[0];
      const y = u * u * inner[1] + 2 * u * t * (peak[1] + 0.0018) + t * t * tail[1];
      const r = radius * (t < 0.15 ? 0.8 + t * 1.6 : 1.04 - (t - 0.15) * 0.82);
      const point: V3 = [s * x, y, surfaceZ(field, s * x, y) - r * 0.4];
      if (last) strokes.push(cone(last, point, lastR, r));
      last = point;
      lastR = r;
    }
  }
  const brows = unionOf(strokes, 0.0005);
  applyOp(field, { shape: brows, mode: "add", k: 0.0012 });
  // Lashes run along the upper lid from the inner corner to a flick past the outer one.
  const lashes: V3[][] = [];
  const { a: wide, b: tall, y: openY } = plan.opening;
  for (const s of [1, -1] as const) {
    const line: V3[] = [];
    const count = 14;
    for (let i = 0; i <= count; i++) {
      const t = i / count;
      const angle = Math.PI * (0.94 - t * 0.98);
      const grow = 1.04 + Math.max(0, t - 0.86) * 1.4;
      const lx = Math.cos(angle) * wide * grow;
      // The upper arc of the lens.
      const ly = -tall * 1.1 + tall * 2.1 * Math.sqrt(Math.max(0, 1 - (lx / (wide * 1.18)) ** 2)) + 0.0005 + Math.max(0, t - 0.86) * 0.014;
      const c = Math.cos(plan.eye.tilt), n = Math.sin(plan.eye.tilt);
      const x = s * (plan.eye.x + lx * c - ly * n);
      const y = openY + lx * n + ly * c;
      line.push([x, y, surfaceZ(field, x, y) + 0.0004]);
    }
    lashes.push(line);
  }
  return { field, brows, lashes };
}

function mix(out: { r: number; g: number; b: number }, to: { r: number; g: number; b: number }, t: number): void {
  out.r += (to.r - out.r) * t;
  out.g += (to.g - out.g) * t;
  out.b += (to.b - out.b) * t;
}

type RGB = { r: number; g: number; b: number };

export type HeadPalette = { skin: RGB; lip: RGB; hair: RGB; blush: RGB; shade: RGB; lash: RGB };

/** Paint the face: lips, cheeks, lash line, brows. `out` starts as anything. */
export function paintHead(plan: HeadPlan, brows: Shape, look: Appearance, palette: HeadPalette, x: number, y: number, z: number, out: RGB): void {
  out.r = palette.skin.r;
  out.g = palette.skin.g;
  out.b = palette.skin.b;
  if (z < 0.01) return;
  const p = plan.paint;

  // Warmth where blood sits near the skin.
  const cx = Math.abs(x) - p.cheeks[0];
  const cheek = Math.exp(-(cx * cx + (y - p.cheeks[1]) ** 2 + (z - p.cheeks[2]) ** 2) / (2 * 0.017 * 0.017));
  mix(out, palette.blush, cheek * (0.1 + 0.5 * look.blush));
  const nose = Math.exp(-((x * x) + (y - 0.069) ** 2) / (2 * 0.009 * 0.009)) * (z > 0.08 ? 1 : 0);
  mix(out, palette.blush, nose * 0.1);

  // Lips are painted by their outline as seen from the front.
  const lip = z > 0.05 ? p.lips.dist(x, y, p.lipZ) : 1;
  if (lip < 0.0004) {
    const edge = Math.min(1, (0.0004 - lip) / 0.0012);
    mix(out, palette.lip, edge * (0.86 + 0.14 * look.lipTint));
    // The line between the lips is darker.
    const seam = Math.exp(-((y - p.mouthY - p.rise * Math.abs(x) * 0.5) ** 2) / (2 * 0.0011 * 0.0011));
    mix(out, palette.shade, seam * 0.35 * edge);
  }

  // Inside the mouth it is dark.
  if (p.cavity.dist(x, y, z) < 0.0017 && z < p.lipZ + 0.0068) {
    out.r = palette.skin.r * 0.2 + 0.03;
    out.g = palette.skin.g * 0.08;
    out.b = palette.skin.b * 0.08;
    return;
  }

  const almond = Math.min(p.almondL.dist(x, y, z), p.almondR.dist(x, y, z));
  if (almond < 0.0034) {
    const upperLid = y > plan.eye.y - 0.0015;
    const rim = Math.max(0, 1 - Math.abs(almond - 0.0008) / (upperLid ? 0.0032 : 0.0022));
    mix(out, palette.lash, rim * (upperLid ? 0.62 + 0.38 * look.liner : 0.12 + 0.3 * look.liner));
  }
  if (p.nostrils.dist(x, y, z) < 0.001) mix(out, palette.shade, 0.18);

  const b = brows.dist(x, y, z);
  if (b < 0.0013) mix(out, palette.hair, Math.min(1, (0.0013 - b) / 0.0008));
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
