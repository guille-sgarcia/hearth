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
  paint: { lips: Shape; lipZ: number; almondL: Shape; almondR: Shape; nostrils: Shape; cheeks: V3; mouthY: number };
  browPath: { inner: V3; peak: V3; tail: V3; radius: number };
};

export const HEAD_CELL = 0.0025;


export function planHead(look: Appearance, neck: { from: V3; to: V3; r0: number; r1: number }): HeadPlan {
  const fem = look.frame === "feminine";
  const scale = (fem ? 1.17 : 1.12) * tri(look.headSize, 0.93, 1, 1.07);
  const jaw = tri(look.jaw, 0.9, 1, 1.12) * (fem ? 1 : 1.06);
  const chin = tri(look.chin, -0.006, 0, 0.008) + (fem ? 0 : 0.003);
  const cheeks = tri(look.cheeks, 0.72, 1, 1.28);
  const eyeSize = tri(look.eyeSize, 0.84, 1, 1.17) * (fem ? 1.14 : 0.98);
  const spacing = tri(look.eyeSpacing, 0.9, 1, 1.1);
  const tilt = tri(look.eyeTilt, -0.16, 0.05, 0.26);
  const noseLen = tri(look.noseSize, -0.005, 0, 0.007) + (fem ? 0 : 0.002);
  const noseWide = tri(look.noseWidth, 0.8, 1, 1.3) * (fem ? 1 : 1.1);
  const full = tri(look.lips, 0.62, 1, 1.42) * (fem ? 1.06 : 0.86);
  const mouthWide = tri(look.mouthWidth, 0.86, 1, 1.16);
  const ears = tri(look.ears, 0.82, 1, 1.22);
  const brow = tri(look.browWeight, 0.6, 1, 1.5) * (fem ? 0.9 : 1.2);
  const arch = tri(look.browArch, -0.003, 0.0015, 0.006);

  const eyeX = 0.0338 * spacing;
  const eyeY = 0.106;
  const eyeZ = 0.0548;
  const eyeR = 0.0148;

  const ops: Op[] = [];
  const add = (shape: Shape, k: number) => ops.push({ shape, mode: "add", k });
  const sub = (shape: Shape, k: number) => ops.push({ shape, mode: "sub", k });
  const pair = (make: (s: 1 | -1) => Shape, k: number, mode: "add" | "sub" = "add") => {
    ops.push({ shape: make(1), mode, k }, { shape: make(-1), mode, k });
  };

  // Skull, face, jaw.
  const cranium = ellipsoid([0, 0.13, -0.014], [0.0768, 0.093, 0.094]);
  const face = ellipsoid([0, fem ? 0.088 : 0.084, 0.016], [0.0655 * (0.7 + 0.3 * jaw), fem ? 0.066 : 0.071, 0.0695]);
  add(cranium, 0);
  add(face, 0.03);
  pair((s) => sphere([s * (fem ? 0.035 : 0.041) * jaw, fem ? 0.043 : 0.04, 0.016], fem ? 0.0225 : 0.028), 0.036);
  add(ellipsoid([0, (fem ? 0.021 : 0.016) - chin, 0.058 + chin * 0.5], [(fem ? 0.019 : 0.024) * (0.7 + 0.3 * jaw), 0.018, 0.0195]), 0.028);
  pair((s) => ellipsoid([s * 0.041, 0.073, 0.046], [0.024 * cheeks, 0.024 * cheeks, 0.02 * cheeks]), 0.024);
  // Mouth mound.
  add(ellipsoid([0, 0.045, 0.0575], [0.03, 0.025, 0.024]), 0.022);
  // Brow ridge.
  pair((s) => cone([s * 0.014, 0.1285, 0.0715], [s * 0.05, 0.1265, 0.054], fem ? 0.0055 : 0.0095, fem ? 0.005 : 0.007), 0.016);

  const scalp = unionOf([cranium, face], 0.03);

  // Neck stub, the same cone the body uses, so the two skins agree.
  const inv = 1 / scale;
  add(cone([neck.from[0] * inv, neck.from[1] * inv, neck.from[2] * inv], [neck.to[0] * inv, neck.to[1] * inv, neck.to[2] * inv], neck.r0 * inv, neck.r1 * inv), 0.022);

  // Eyes: hollow the socket, lay a lid over the ball, then open the lid.
  pair((s) => sphere([s * eyeX, eyeY - 0.001, eyeZ + 0.0255], 0.0165), 0.011, "sub");
  pair((s) => sphere([s * eyeX, eyeY, eyeZ], eyeR + 0.0024), 0.007);
  const almond = (s: 1 | -1): Shape =>
    ellipsoid([s * eyeX, eyeY - 0.003, eyeZ + eyeR + 0.001], [0.0176 * eyeSize, 0.0079 * eyeSize, 0.0115], [0, 0, s * tilt]);
  const almondL = almond(1);
  const almondR = almond(-1);
  sub(almondL, 0.0012);
  sub(almondR, 0.0012);

  // Nose.
  const tipZ = 0.0945 + noseLen;
  const noseY = 0.0675 - noseLen * 0.3;
  add(cone([0, 0.106, 0.0705], [0, noseY + 0.006, tipZ - 0.004], 0.0052, 0.0066 * (0.7 + 0.3 * noseWide)), 0.012);
  add(sphere([0, noseY, tipZ], 0.0078 * (0.75 + 0.25 * noseWide)), 0.007);
  pair((s) => sphere([s * 0.0098 * noseWide, noseY - 0.0035, tipZ - 0.0095], 0.0056), 0.006);
  const nostril = (s: 1 | -1): Shape => ellipsoid([s * 0.0052 * noseWide, noseY - 0.0085, tipZ - 0.0055], [0.003, 0.0024, 0.004]);
  sub(nostril(1), 0.002);
  sub(nostril(-1), 0.002);

  // Mouth.
  const mouthY = 0.0392;
  const lipZ = 0.0778;
  const upper = ellipsoid([0, mouthY + 0.0034 * full, lipZ], [0.0235 * mouthWide, 0.0048 * full, 0.0082]);
  const bow = (s: 1 | -1): Shape => ellipsoid([s * 0.0062 * mouthWide, mouthY + 0.005 * full, lipZ + 0.0022], [0.0072, 0.0034 * full, 0.006]);
  const lower = ellipsoid([0, mouthY - 0.0048 * full, lipZ - 0.0004], [0.0195 * mouthWide, 0.0062 * full, 0.0084]);
  add(upper, 0.0022);
  add(bow(1), 0.002);
  add(bow(-1), 0.002);
  add(lower, 0.0022);
  sub(ellipsoid([0, mouthY, lipZ + 0.0085], [0.0245 * mouthWide, 0.0015, 0.0075]), 0.002);
  // Under-lip dip.
  sub(ellipsoid([0, mouthY - 0.0165 * (0.6 + 0.4 * full), lipZ + 0.002], [0.012, 0.004, 0.008]), 0.006);
  const lips = unionOf([upper, bow(1), bow(-1), lower], 0.003);

  // Ears.
  pair((s) => ellipsoid([s * 0.077, 0.094, -0.006], [0.0062, 0.03 * ears, 0.0175 * ears], [0, s * 0.42, -s * 0.14]), 0.006);
  pair((s) => ellipsoid([s * (0.0815 + 0.004 * ears), 0.096, 0.0], [0.0042, 0.019 * ears, 0.0095 * ears], [0, s * 0.42, -s * 0.14]), 0.004, "sub");

  const reach = 0.012;
  const min: V3 = [-0.1 - reach, Math.min(-0.03, neck.from[1] * inv + 0.02), -0.125];
  const max: V3 = [0.1 + reach, 0.24, 0.125];
  return {
    ops,
    min,
    max,
    scale,
    eye: { x: eyeX, y: eyeY, z: eyeZ, radius: eyeR, tilt },
    scalp,
    cranium,
    paint: { lips, lipZ, almondL, almondR, nostrils: unionOf([nostril(1), nostril(-1)]), cheeks: [0.041, 0.066, 0.052], mouthY },
    browPath: {
      inner: [0.0135, 0.1292 + (fem ? 0.001 : -0.002), 0],
      peak: [0.037, 0.1326 + arch + (fem ? 0.001 : -0.0015), 0],
      tail: [0.0545, 0.1272 + arch * 0.3, 0],
      radius: 0.0027 * brow,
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

export type HeadBuild = { field: Field; brows: Shape };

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
  return { field, brows };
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
  const nose = Math.exp(-((x * x) + (y - 0.066) ** 2) / (2 * 0.009 * 0.009)) * (z > 0.08 ? 1 : 0);
  mix(out, palette.blush, nose * 0.1);

  // Lips are painted by their outline as seen from the front.
  const lip = z > 0.05 ? p.lips.dist(x, y, p.lipZ) : 1;
  if (lip < 0.0004) {
    const edge = Math.min(1, (0.0004 - lip) / 0.0012);
    mix(out, palette.lip, edge * (0.62 + 0.36 * look.lipTint));
    // The line between the lips is darker.
    const seam = Math.exp(-((y - p.mouthY) ** 2) / (2 * 0.0011 * 0.0011));
    mix(out, palette.shade, seam * 0.35 * edge);
  }

  const almond = Math.min(p.almondL.dist(x, y, z), p.almondR.dist(x, y, z));
  if (almond < 0.0034) {
    const upperLid = y > plan.eye.y - 0.001;
    const rim = Math.max(0, 1 - Math.abs(almond - 0.0008) / (upperLid ? 0.0032 : 0.0022));
    mix(out, palette.lash, rim * (upperLid ? 0.62 + 0.38 * look.liner : 0.12 + 0.3 * look.liner));
  }
  if (p.nostrils.dist(x, y, z) < 0.0012) mix(out, palette.shade, 0.55);

  const b = brows.dist(x, y, z);
  if (b < 0.0016) mix(out, palette.hair, Math.min(1, (0.0016 - b) / 0.0012) * 0.94);
}
