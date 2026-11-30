import type { Appearance } from "../../sim/appearance";
import { tri } from "./body";
import { cone, ellipsoid, region, sphere, unionOf, type Field, type Op, type Shape, type V3 } from "./field";
import { buildFieldBlocked } from "./fieldblocks";
import { headColumn } from "./headcolumn";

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

export const HEAD_CELL = 0.00153;


export function planHead(look: Appearance, neck: { from: V3; to: V3; r0: number; r1: number }): HeadPlan {
  const fem = look.frame === "feminine";
  const scale = (fem ? 1.15 : 1.12) * tri(look.headSize, 0.93, 1, 1.07);
  const jaw = tri(look.jaw, 0.9, 1, 1.12) * (fem ? 1 : 1.06);
  const chin = tri(look.chin, -0.006, 0, 0.008) + (fem ? 0 : 0.0015);
  const cheeks = tri(look.cheeks, 0.72, 1, 1.28);
  const eyeSize = tri(look.eyeSize, 0.84, 1, 1.17) * (fem ? 1.17 : 1.09);
  const spacing = tri(look.eyeSpacing, 0.9, 1, 1.1);
  const tilt = tri(look.eyeTilt, -0.1, 0.13, 0.33);
  const noseLen = tri(look.noseSize, -0.005, 0, 0.007);
  const noseWide = tri(look.noseWidth, 0.8, 1, 1.3) * (fem ? 1 : 1.1);
  const full = tri(look.lips, 0.62, 1, 1.42) * (fem ? 1.2 : 1.14);
  const mouthWide = tri(look.mouthWidth, 0.86, 1, 1.16) * (fem ? 1.16 : 1.38);
  const ears = tri(look.ears, 0.82, 1, 1.22);
  const brow = tri(look.browWeight, 0.6, 1, 1.5) * (fem ? 1.12 : 1.3);
  const arch = tri(look.browArch, -0.003, 0.0015, 0.006);

  const smile = tri(look.smile, -0.04, 0.16, 0.38);

  const eyeX = (fem ? 0.0338 : 0.0336) * spacing;
  const eyeY = 0.1;
  // Large eyes: the ball is bigger than life, set back so its front stays in the socket.
  const eyeR = fem ? 0.0176 : 0.017;
  const eyeZ = (fem ? 0.0672 : 0.0662) - eyeR;
  // The lower face: the base of the nose, the line of the mouth, and the lips' depth.
  // The nose is long and the mouth sits well below it, with a clear chin under the lip.
  const tipZ = (fem ? 0.0885 : 0.0898) + noseLen;
  const noseY = (fem ? 0.0662 : 0.0655) - noseLen * 0.3;
  const mouthY = fem ? 0.0448 : 0.0442;
  const lipZ = fem ? 0.0752 : 0.0748;

  const ops: Op[] = [];
  const add = (shape: Shape, k: number) => ops.push({ shape, mode: "add", k });
  const sub = (shape: Shape, k: number) => ops.push({ shape, mode: "sub", k });
  const pair = (make: (s: 1 | -1) => Shape, k: number, mode: "add" | "sub" = "add") => {
    ops.push({ shape: make(1), mode, k }, { shape: make(-1), mode, k });
  };

  // The head is a round skull with the face hung in front of it. The face is
  // one column whose outline is set at each height: a soft chin, a jaw that
  // stays wide back to its angle under the ear, full cheeks, and a broad brow.
  // The column stops inside the skull, so the crown is the skull's own dome.
  const jw = jaw;
  const chinDrop = chin * 0.7;
  // The skull: an egg seen from the side, and from the front wide through the
  // parietals above the ears, so the crown is a broad dome and not a point.
  const vault = ellipsoid([0, 0.122, -0.014], [fem ? 0.0705 : 0.0725, fem ? 0.08 : 0.078, 0.0915]);
  const parietal = ellipsoid([0, 0.147, -0.02], [fem ? 0.068 : 0.0705, fem ? 0.051 : 0.048, 0.079]);
  // The forehead stands up from the brow before it turns back over the crown.
  const forehead = ellipsoid([0, fem ? 0.146 : 0.141, 0.016], [fem ? 0.056 : 0.056, fem ? 0.054 : 0.051, 0.056]);
  const cranium = unionOf([vault, parietal, forehead], 0.02);
  // The face is one column whose section is set at each height: an oval that
  // tapers to a soft, defined chin on a feminine face, and a squarer jaw with a
  // longer chin on a masculine one. Each section reaches further back than
  // forward, so the jaw keeps its width back to its angle under the ear, and
  // the column passes smoothly between sections, so the jaw line is one curve.
  const column = headColumn([
    { y: (fem ? 0.0228 : 0.0105) - chinDrop, rx: (fem ? 0.032 : 0.0385) * jw, front: fem ? 0.024 : 0.022, back: 0.012, cz: (fem ? 0.0445 : 0.0485) + chin * 0.25, square: fem ? 2.25 : 3.2, taper: fem ? 0.2 : 0.08 },
    { y: (fem ? 0.033 : 0.0215) - chinDrop * 0.6, rx: (fem ? 0.0445 : 0.0545) * jw, front: fem ? 0.046 : 0.048, back: 0.014, cz: (fem ? 0.0255 : 0.025) + chin * 0.2, square: fem ? 2.05 : 2.7, taper: fem ? 0.22 : 0.34 },
    { y: fem ? 0.0395 : 0.032, rx: (fem ? 0.0482 : 0.0578) * jw, front: fem ? 0.055 : 0.056, back: fem ? 0.02 : 0.026, cz: 0.016, square: fem ? 2.05 : 2.6, taper: fem ? 0.24 : 0.38 },
    { y: fem ? 0.048 : 0.047, rx: (fem ? 0.0525 : 0.0615) * jw, front: fem ? 0.058 : 0.056, back: fem ? 0.032 : 0.038, cz: 0.012, square: fem ? 2.1 : 2.5, taper: fem ? 0.2 : 0.3 },
    { y: 0.065, rx: fem ? 0.0585 : 0.065, front: fem ? 0.048 : 0.046, back: 0.062, cz: 0.02, square: fem ? 2.0 : 2.2, taper: fem ? 0.1 : 0.14 },
    { y: 0.086, rx: fem ? 0.061 : 0.0668, front: 0.042, back: 0.088, cz: 0.027, square: fem ? 2.05 : 2.12 },
    { y: 0.106, rx: fem ? 0.0618 : 0.0665, front: 0.047, back: 0.094, cz: 0.021, square: fem ? 2.15 : 2.25 },
    { y: 0.122, rx: fem ? 0.0628 : 0.068, front: 0.053, back: 0.096, cz: 0.016, square: 2.5 },
    // The same again, so the column stops without a kink where the dome of the skull takes over.
    { y: 0.132, rx: fem ? 0.0628 : 0.068, front: 0.053, back: 0.096, cz: 0.016, square: 2.5 },
  ]);
  add(column, 0);
  add(cranium, 0.024);
  // Cheekbones, and the soft pad of the cheek below and in front of them.
  pair((s) => ellipsoid([s * (fem ? 0.0395 : 0.0415), 0.085, 0.046], [0.0165 * cheeks, 0.0115 * cheeks, 0.015 * cheeks], [0, 0, s * -0.2]), fem ? 0.02 : 0.014);
  pair((s) => ellipsoid([s * (fem ? 0.0335 : 0.037), 0.077, fem ? 0.0505 : 0.045], [(fem ? 0.0135 : 0.0125) * cheeks, fem ? 0.0132 : 0.011, (fem ? 0.0125 : 0.0105) * cheeks]), fem ? 0.022 : 0.018);
  // The apple of the cheek just under the eye, so the lower lid has something to sit on.
  pair((s) => ellipsoid([s * (fem ? 0.031 : 0.032), eyeY - 0.0175, fem ? 0.0565 : 0.0555], [0.0105 * cheeks, 0.0078, 0.0085 * cheeks], [0, 0, s * 0.35]), fem ? 0.014 : 0.016);
  // The soft plane from the cheek down to the jaw, so the outline runs on in one curve.
  if (fem) pair((s) => ellipsoid([s * 0.031, 0.054, 0.041], [0.0118, 0.017, 0.0165]), 0.026);
  // On a man the same plane is broader and runs on down to the jaw, so the cheek is lean but not hollow.
  else pair((s) => ellipsoid([s * 0.034, 0.05, 0.036], [0.0125, 0.019, 0.017]), 0.024);
  // The chin: a rounded mass standing forward of the jaw, small and soft on a
  // feminine face, broader and squarer on a masculine one.
  if (fem) add(ellipsoid([0, 0.0218 - chinDrop, 0.067 + chin * 0.3], [0.0202, 0.0098, 0.0095]), 0.016);
  // A masculine chin is broad and square: two masses side by side under a flat front.
  else add(ellipsoid([0, 0.0148 - chinDrop, 0.0676 + chin * 0.3], [0.03, 0.0115, 0.0098]), 0.013);
  // The angles of the jaw under the ears, so the jaw line turns a corner there.
  if (fem) pair((s) => ellipsoid([s * 0.04, 0.049, -0.011], [0.006, 0.008, 0.011]), 0.02);
  // A masculine jaw has a firm lower border: one plane under it, rising from the
  // chin back to the angle under the ear, so the jaw line is a clean edge, not a roll.
  if (!fem) {
    const floorY = 0.0062 - chinDrop;
    const climb = 0.4;
    const n = 1 / Math.hypot(1, climb);
    sub(region((_x, y, z) => Math.max((y - floorY - Math.max(0, 0.05 + chin * 0.3 - z) * climb) * n, -0.03 - z)), 0.016);
  }
  // Mouth mound: the curve of the teeth under the lips.
  add(ellipsoid([0, mouthY + 0.001, 0.0558], [fem ? 0.025 : 0.027, 0.02, 0.0185]), 0.02);
  // Beside the mouth the cheek comes round to meet it, so the mouth sits in the face and not on a muzzle.
  if (fem) pair((s) => ellipsoid([s * 0.028, mouthY + 0.0045, 0.05], [0.011, 0.012, 0.012]), 0.014);
  // Brow ridge, and the soft fill of the temple behind it.
  pair((s) => cone([s * 0.013, eyeY + (fem ? 0.0185 : 0.0165), fem ? 0.0705 : 0.0712], [s * 0.049, eyeY + (fem ? 0.016 : 0.0148), fem ? 0.054 : 0.0565], fem ? 0.0058 : 0.0112, fem ? 0.0046 : 0.009), 0.016);
  pair((s) => ellipsoid([s * 0.054, eyeY + 0.02, 0.03], [0.012, 0.022, 0.02]), 0.02);

  const scalp = unionOf([cranium, column], 0.024);

  // The neck: the same cone the body's collar is cut around, a little fuller
  // where it meets the jaw.
  const inv = 1 / scale;
  // The neck rises from the collar and leans a little forward, and goes into the
  // head behind the jaw, under the ears, so the jaw overhangs it and the floor of
  // the mouth runs back from the chin to the throat. It meets the jaw in a tight
  // blend, so a soft shadow line runs under the jaw from the ear to the chin.
  const neckTop: V3 = [0, 0.05, fem ? -0.009 : -0.01];
  const neckBottom: V3 = [neck.from[0] * inv, neck.from[1] * inv, neck.from[2] * inv - 0.006];
  const neckR0 = neck.r0 * inv * (fem ? 0.9 : 1.08);
  const neckR1 = fem ? 0.0255 : 0.048;
  add(cone(neckBottom, neckTop, neckR0, neckR1), 0.007);
  // The long muscles from behind the ear down to the notch between the collarbones.
  pair((s) => cone([s * (fem ? 0.03 : 0.034), 0.058, -0.03], [s * 0.011, neckBottom[1] + 0.03, neckBottom[2] + neckR0 * 0.75], fem ? 0.0065 : 0.0082, fem ? 0.005 : 0.006), 0.014);

  // Eyes: hollow the socket, lay a lid over the ball, then open the lid.
  pair((s) => sphere([s * eyeX, eyeY - 0.001, eyeZ + eyeR + 0.0115], 0.0128), 0.008, "sub");
  pair((s) => sphere([s * eyeX, eyeY, eyeZ], eyeR + 0.0016), 0.006);
  // The opening is a lens: two arcs meeting in a point at each corner, with the
  // upper lid lying across the top of the iris.
  // An almond, far wider than tall: the upper lid lies across the top of the iris
  // and the lower lid just meets its bottom, so the iris is never a full circle.
  const openA = (fem ? 0.0188 : 0.0202) * eyeSize;
  const openB = (fem ? 0.0074 : 0.0055) * eyeSize;
  const openY = eyeY - (fem ? 0.0016 : 0.0012);
  // The upper lid arches high; the lower lid is nearly flat.
  const arcs = fem ? { upOff: openB * 0.8, upR: openB * 1.5, lowOff: openB * 1.7, lowR: openB * 2.4 } : { upOff: openB * 1.3, upR: openB * 2.0, lowOff: openB * 1.7, lowR: openB * 2.4 };
  const almond = (s: 1 | -1): Shape => {
    const z = eyeZ + eyeR + 0.001;
    const upper = ellipsoid([s * eyeX, openY - arcs.upOff, z], [openA * 1.18, arcs.upR, 0.0115], [0, 0, s * tilt]);
    const lower = ellipsoid([s * eyeX, openY + arcs.lowOff, z], [openA * 1.18, arcs.lowR, 0.0115], [0, 0, s * tilt]);
    // The cut stops at a floor just behind the ball and wider than it, so the
    // corners of the opening, past the sides of the ball, are shallow pockets and
    // not deep holes in the head.
    const floor = ellipsoid([s * eyeX, eyeY, eyeZ - eyeR * 0.6], [openA * 1.22, eyeR * 0.98, eyeR], [0, 0, s * tilt]);
    return {
      min: [s * eyeX - openA * 1.3, openY - openB * 3.5, z - 0.0115],
      max: [s * eyeX + openA * 1.3, openY + openB * 3.5, z + 0.0115],
      dist: (x, y, zz) => Math.max(upper.dist(x, y, zz), lower.dist(x, y, zz), -floor.dist(x, y, zz)),
    };
  };
  // A point on the lid surface over the ball, at `lx` along the opening and `ly` up from its centre line.
  const lidPoint = (s: 1 | -1, lx: number, ly: number, out: number): V3 => {
    const c = Math.cos(tilt), sn = Math.sin(tilt);
    const dx = lx * c - ly * sn, dy = lx * sn + ly * c;
    const r = eyeR + 0.0016 + out;
    const dz = Math.sqrt(Math.max(0, r * r - dx * dx - (openY + dy - eyeY) ** 2));
    return [s * (eyeX + dx), openY + dy, eyeZ + dz];
  };
  const arcAt = (lx: number): number => Math.sqrt(Math.max(0, 1 - (lx / (openA * 1.18)) ** 2));
  const upperAt = (lx: number): number => -arcs.upOff + arcs.upR * arcAt(lx);
  const lowerAt = (lx: number): number => arcs.lowOff - arcs.lowR * arcAt(lx);
  /** A soft rope laid along a curve of the lid. */
  const rope = (s: 1 | -1, curve: (lx: number) => number, from: number, to: number, lift: number, out: number, r0: number, r1: number, mode: "add" | "sub", k: number): void => {
    const steps = 7;
    for (let i = 0; i < steps; i++) {
      const u0 = i / steps, u1 = (i + 1) / steps;
      const l0 = from + (to - from) * u0, l1 = from + (to - from) * u1;
      const bulge = (u: number): number => Math.sin(Math.PI * u);
      ops.push({
        shape: cone(lidPoint(s, l0, curve(l0) + lift, out * (0.3 + 0.7 * bulge(u0))), lidPoint(s, l1, curve(l1) + lift, out * (0.3 + 0.7 * bulge(u1))), r0 + (r1 - r0) * bulge(u0), r0 + (r1 - r0) * bulge(u1)),
        mode,
        k,
      });
    }
  };
  for (const s of [1, -1] as const) {
    // The upper lid has thickness: a soft roll above the lashes, then the fold.
    rope(s, upperAt, -openA * 0.95, openA * 1.0, 0.0008, 0.0002, 0.0005, 0.0009, "add", 0.0012);
    // The lower lid: a slim ledge along the bottom of the opening.
    rope(s, lowerAt, -openA * 0.8, openA * 0.9, -0.0007, 0, 0.0003, 0.00042, "add", 0.0008);
  }
  const almondL = almond(1);
  const almondR = almond(-1);
  sub(almondL, 0.0008);
  sub(almondR, 0.0008);
  // The lid fold: a shallow groove where the lid tucks under the brow.
  for (const s of [1, -1] as const) rope(s, upperAt, -openA * 0.7, openA * 1.05, (fem ? 0.0048 : 0.0046) * eyeSize, 0.0012, 0.0006, 0.001, "sub", 0.0018);

  // Nose: a bridge that grows out of the brow, narrow at the root and fuller
  // toward the tip, a round ball of a tip, a rounded wing each side of it with a
  // soft crease behind, and nostrils opening underneath, between the wings and the
  // columella. The profile runs forehead, a soft dip between the eyes, the bridge
  // (a little scooped on a feminine face, straight on a masculine one), the ball of
  // the tip, then back under the tip to the lip.
  const nw = 0.75 + 0.25 * noseWide;
  const nm = fem ? 1 : 1.12;
  const root: V3 = [0, eyeY + 0.0065, fem ? 0.0652 : 0.0672];
  const tipC: V3 = [0, noseY + 0.0044, tipZ - (fem ? 0.0047 : 0.0053)];
  const tipR = (fem ? 0.0054 : 0.0066) * nw;
  // The bridge is a body as wide as it is deep, its front a line from the root to
  // the top of the tip, so it reads as one form and not a ridge stuck on the face.
  const top: V3 = [0, tipC[1] + tipR * 0.55, tipC[2] + tipR * 0.25];
  const r0 = (fem ? 0.0026 : 0.0034) * nm, r1 = (fem ? 0.0046 : 0.006) * nm * nw;
  const mid: V3 = [0, root[1] * 0.5 + top[1] * 0.5, (root[2] * 0.5 + top[2] * 0.5) - (fem ? 0.0009 : 0)];
  const rm = r0 * 0.55 + r1 * 0.45;
  add(cone([root[0], root[1], root[2] - r0], [mid[0], mid[1], mid[2] - rm], r0, rm), 0.013);
  add(cone([mid[0], mid[1], mid[2] - rm], [top[0], top[1], top[2] - r1], rm, r1), 0.01);
  // The sides of the nose slope out into the cheeks, wide and soft, so no wall stands up.
  add(ellipsoid([0, noseY + 0.0065, tipZ - 0.0165], [0.0104 * nm * nw, 0.0092, 0.0074], [-0.35, 0, 0]), 0.012);
  // The tip: a ball, faintly two-lobed.
  pair((s) => sphere([s * 0.0012 * nw, tipC[1], tipC[2]], tipR * 0.9), 0.004);
  add(sphere(tipC, tipR * 0.92), 0.004);
  // The wings: a round lobe each side of the tip, set back from it and a little
  // higher than its underside, so from the side the columella shows below them.
  const wingAt = (s: 1 | -1): V3 => [s * (fem ? 0.0104 : 0.0138) * nw, noseY + 0.0026, tipZ - (fem ? 0.0122 : 0.0134)];
  const wingR: V3 = fem ? [0.0039, 0.0038, 0.0048] : [0.0052, 0.0047, 0.0056];
  pair((s) => ellipsoid(wingAt(s), wingR, [0, s * 0.5, 0]), 0.004);
  // A soft crease round the back and top of each wing, where it meets the cheek.
  pair((s) => {
    const [x, y, z] = wingAt(s);
    return ellipsoid([x + s * 0.0033, y + 0.0014, z - 0.0028], [0.0009, 0.0048, 0.0032], [0.2, s * 0.6, s * 0.15]);
  }, 0.002, "sub");
  // The columella: the strip of skin under the tip between the nostrils.
  add(cone([0, tipC[1] - tipR * 0.55, tipC[2] - 0.0015], [0, noseY + 0.0002, tipZ - (fem ? 0.0118 : 0.0128)], 0.0019, 0.0018), 0.003);
  // Nostrils open downward under the tip, between the columella and the wings: a
  // dent in the underside, hidden from the front by the tip and the wings.
  const nostril = (s: 1 | -1): Shape => ellipsoid([s * (fem ? 0.006 : 0.0072) * nw, noseY, tipZ - (fem ? 0.0082 : 0.009)], [0.0027, 0.0016, 0.0036], [0.25, s * 0.55, 0]);
  sub(nostril(1), 0.0012);
  sub(nostril(-1), 0.0012);

  // Mouth. The lips wrap round the curve of the teeth, so each is a shape bent back
  // toward the corners; `smile` turns the corners up or down.
  const rise = Math.tan(smile);
  const curl = 27;
  /** A shape bent round the dental arch, its ends lifted by the smile. */
  const wrap = (shape: Shape, lift = 1): Shape => ({
    min: [shape.min[0], shape.min[1] - 0.006, shape.min[2] - 0.012],
    max: [shape.max[0], shape.max[1] + 0.006, shape.max[2]],
    dist: (x, y, z) => shape.dist(x, y - rise * lift * x * x * 9, z + curl * x * x),
  });
  // Upper lip: one long body, with the two peaks of the bow over its middle and a small bead under them.
  const upperLip = wrap(ellipsoid([0, mouthY + 0.0035 * full, lipZ - 0.0024], [0.0198 * mouthWide, 0.0049 * full, fem ? 0.0054 : 0.0052]));
  const bow = (s: 1 | -1): Shape => wrap(ellipsoid([s * 0.0043 * mouthWide, mouthY + 0.0058 * full, lipZ - 0.0016], [0.0056, 0.0028 * full, 0.0034]));
  const tubercle = wrap(ellipsoid([0, mouthY + 0.0019 * full, lipZ - 0.0012], [0.0036, 0.0021 * full, 0.0034]));
  // Lower lip: one fuller pad, tapering into the corners, set a touch behind the upper.
  const lower = wrap(ellipsoid([0, mouthY - 0.0044 * full, lipZ - 0.0026], [0.0162 * mouthWide, 0.0055 * full, fem ? 0.0058 : 0.0056]));
  const lipShapes = [upperLip, bow(1), bow(-1), tubercle, lower];
  for (const shape of lipShapes) add(shape, 0.0024);
  // The line between the lips: one thin cut along the same arch, so it is a clean curve.
  const parting = wrap(ellipsoid([0, mouthY, lipZ + 0.003], [0.0182 * mouthWide, 0.00095, 0.0062]));
  sub(parting, 0.0014);
  // The philtrum: a shallow groove from the nose to the bow, between two soft ridges.
  sub(ellipsoid([0, (noseY + mouthY) / 2 + 0.001, lipZ + 0.0026], [0.0028, (noseY - mouthY) * 0.3, 0.0008]), 0.004);
  pair((s) => cone([s * 0.0031, noseY - 0.0055, lipZ + 0.0006 + noseLen * 0.2], [s * 0.0043 * mouthWide, mouthY + 0.0062 * full, lipZ + 0.0002], 0.0008, 0.0009), 0.004);
  // The soft fill between the lower lip and the chin, so the profile runs on in an S and not a step.
  add(ellipsoid([0, mouthY - 0.0135, lipZ - 0.0088], [fem ? 0.0115 : 0.0145, 0.0075, 0.0062]), 0.009);
  // The dip under the lip.
  sub(ellipsoid([0, mouthY - 0.0142 * (0.6 + 0.4 * full), lipZ + 0.0052], [0.012, 0.003, 0.004]), 0.006);
  const lips = unionOf(lipShapes, 0.0025);
  // The inside of the mouth, reached through the line between the lips.
  const hollow = ellipsoid([0, mouthY - 0.004, lipZ - 0.0125], [0.0155 * mouthWide, 0.0085, 0.0105]);
  sub(hollow, 0.0015);
  const cavity = unionOf([hollow, parting]);

  // Ears.
  // Ears span the brow to the base of the nose: a shell with a rolled rim, a
  // hollow bowl, and a soft lobe.
  const earX = fem ? 0.0728 : 0.0768;
  const earRot: (s: 1 | -1) => V3 = (s) => [0, s * (fem ? 0.16 : 0.08), -s * 0.16];
  pair((s) => ellipsoid([s * earX, 0.093, -0.008], [0.0058, 0.0285 * ears, 0.0168 * ears], earRot(s)), 0.006);
  pair((s) => ellipsoid([s * (earX + 0.0004), 0.071 - 0.004 * ears, -0.003], [0.0034, 0.0085 * ears, 0.0078 * ears], earRot(s)), 0.005);
  pair((s) => ellipsoid([s * (earX + 0.0052), 0.095, -0.0055], [0.004, 0.0205 * ears, 0.0112 * ears], earRot(s)), 0.003, "sub");
  pair((s) => ellipsoid([s * (earX + 0.0042), 0.088, -0.002], [0.0042, 0.0095 * ears, 0.0062 * ears], earRot(s)), 0.002, "sub");

  // The box just holds the head: ear to ear, nose to the back of the skull, neck to crown.
  const min: V3 = [-0.097, neck.from[1] * inv - 0.012, -0.118];
  const max: V3 = [0.097, 0.226, 0.106];
  return {
    ops,
    min,
    max,
    scale,
    eye: { x: eyeX, y: eyeY, z: eyeZ, radius: eyeR, tilt },
    scalp,
    cranium,
    paint: { lips, lipZ, almondL, almondR, nostrils: unionOf([nostril(1), nostril(-1)]), cheeks: [0.038, 0.074, 0.05], mouthY, rise, cavity },
    mouth: { y: mouthY, z: lipZ, half: 0.0222 * mouthWide, rise, full, wide: mouthWide },
    opening: { a: openA, b: openB, y: openY, ...arcs },
    nose: { y: noseY, wide: noseWide },
    feminine: fem,
    browPath: {
      inner: [0.0128, eyeY + 0.0158 + (fem ? -0.0032 : -0.0063), 0],
      peak: [0.035, eyeY + 0.0205 + arch * 0.7 + (fem ? -0.0048 : -0.0084), 0],
      tail: [0.055, eyeY + 0.0152 + arch * 0.3 + (fem ? -0.0042 : -0.0052), 0],
      radius: 0.0034 * brow,
    },
  };
}

export type HeadBuild = { field: Field };

export function sculptHead(plan: HeadPlan): HeadBuild {
  return { field: buildFieldBlocked(plan.min, plan.max, HEAD_CELL, plan.ops) };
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
  // Ears are thin, and blood shows through them.
  const ax = Math.abs(x);
  const ear = Math.min(1, Math.max(0, (ax - 0.064) / 0.008)) * Math.min(1, Math.max(0, 1 - Math.abs(y - 0.09) / 0.04)) * Math.min(1, Math.max(0, 1 - Math.abs(z + 0.006) / 0.03));
  if (ear > 0) {
    out.r *= 1 + 0.04 * ear;
    out.g *= 1 - 0.1 * ear;
    out.b *= 1 - 0.1 * ear;
  }
  const p = plan.paint;
  // The shallow pockets at the corners of the eye, past the ball: a little pinker and darker than the lid.
  if (z > 0.04 && y > plan.eye.y - 0.015 && y < plan.eye.y + 0.012) {
    const inside = Math.min(p.almondL.dist(x, y, z), p.almondR.dist(x, y, z));
    if (inside < 0.0012) {
      const t = Math.min(1, (0.0012 - inside) / 0.001);
      out.r *= 1 - 0.06 * t;
      out.g *= 1 - 0.16 * t;
      out.b *= 1 - 0.14 * t;
    }
  }
  // The nostrils: dark inside, deepening into the opening.
  if (z > 0.06 && ax < 0.012 && y < plan.nose.y + 0.002 && y > plan.nose.y - 0.01) {
    const d = p.nostrils.dist(x, y, z);
    if (d < 0.0014) {
      const t = Math.min(1, (0.0014 - d) / 0.0018);
      out.r *= 1 - 0.62 * t;
      out.g *= 1 - 0.7 * t;
      out.b *= 1 - 0.68 * t;
    }
  }
  // The inside of the mouth. Only well behind the lips, so the line between the
  // lips is the painted one, a clean curve, and not the steps of the mesh.
  // Toward the corners it gives way to the lips' own colour, so the line between them
  // ends where the painted lips do and never runs on past a corner as a dark slit.
  const inner = 1 - Math.min(1, Math.max(0, (ax - plan.mouth.half * 0.35) / (plan.mouth.half * 0.35)));
  if (inner > 0 && z > 0.01 && p.cavity.dist(x, y, z) < 0.0012 && z < p.lipZ - 0.002) {
    const t = inner * inner * (3 - 2 * inner);
    out.r += (palette.skin.r * 0.2 + 0.03 - out.r) * t;
    out.g += (palette.skin.g * 0.08 - out.g) * t;
    out.b += (palette.skin.b * 0.08 - out.b) * t;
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
    // Sharp between the lips, and softer out on the cheeks, so the skin there stretches without a crease.
    const band = Math.min(0.012, 0.0012 + Math.max(0, ax - half * 0.8) * 1.3);
    const under = ramp(seam + band, seam - band, y) * (1 - ramp(0.05, 0.08, ax)) * ramp(-0.032, -0.005, y) * front;
    if (under > 0) {
      const ry = y - hingeY, rz = z - hingeZ;
      out.jaw[at + 1] = (ry * cos - rz * sin - ry) * under;
      out.jaw[at + 2] = (ry * sin + rz * cos - rz) * under;
    }
    // As the jaw drops the lips part and draw back over the teeth, rather than
    // rolling out: the edge of the upper lip lifts a little, and both edges tuck in.
    const nearLips = (1 - ramp(half * 0.75, half * 1.15, ax)) * ramp(lipZ - 0.012, lipZ - 0.004, z);
    const upperEdge = ramp(seam - 0.0006, seam + 0.0012, y) * (1 - ramp(seam + 0.004, seam + 0.009, y)) * nearLips;
    const lowerEdge = ramp(seam + 0.0006, seam - 0.0012, y) * (1 - ramp(seam - 0.005, seam - 0.01, y)) * nearLips;
    out.jaw[at + 1] += 0.0012 * upperEdge;
    out.jaw[at + 2] -= 0.0012 * upperEdge + 0.0012 * lowerEdge;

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
