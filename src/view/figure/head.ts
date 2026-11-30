import type { Appearance } from "../../sim/appearance";
import { neckRoot, tri } from "./body";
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
  /** The height of the lower border of the jaw at (x, z): the neck is below it. */
  jawFloor: (x: number, z: number) => number;
  feminine: boolean;
};

export const HEAD_CELL = 0.00153;
/** How far the skin of the lids stands off the eyeball: more than a cell, so the ball never shows through it. */
export const LID = 0.0024;


export function planHead(look: Appearance, neck: { from: V3; to: V3; r0: number; r1: number }): HeadPlan {
  const fem = look.frame === "feminine";
  const scale = (fem ? 1.15 : 1.12) * tri(look.headSize, 0.93, 1, 1.07);
  const jaw = tri(look.jaw, 0.9, 1, 1.12);
  const chin = tri(look.chin, -0.006, 0, 0.008) + (fem ? 0 : 0.0015);
  const cheeks = tri(look.cheeks, 0.72, 1, 1.28);
  const eyeSize = tri(look.eyeSize, 0.84, 1, 1.17) * (fem ? 1.17 : 1.14);
  const spacing = tri(look.eyeSpacing, 0.9, 1, 1.1);
  const tilt = tri(look.eyeTilt, -0.1, 0.13, 0.33);
  const noseLen = tri(look.noseSize, -0.005, 0, 0.007);
  const noseWide = tri(look.noseWidth, 0.8, 1, 1.3) * (fem ? 1 : 1.0);
  const full = tri(look.lips, 0.62, 1, 1.42) * (fem ? 1.2 : 1.14);
  const mouthWide = tri(look.mouthWidth, 0.86, 1, 1.16) * (fem ? 1.17 : 1.27);
  const ears = tri(look.ears, 0.82, 1, 1.22) * (fem ? 0.8 : 0.87);
  const brow = tri(look.browWeight, 0.6, 1, 1.5) * (fem ? 1.12 : 1.18);
  const arch = tri(look.browArch, -0.003, 0.0015, 0.006);

  const smile = tri(look.smile, -0.04, 0.16, 0.38);

  // The eyes sit close: the gap between them is about one eye's width, and each
  // eye is about a fifth of the face across.
  const eyeX = (fem ? 0.0294 : 0.0302) * spacing;
  const eyeY = 0.1;
  // Large eyes: the ball is bigger than life, set back so its front stays in the socket.
  const eyeR = fem ? 0.0205 : 0.0216;
  const eyeZ = (fem ? 0.0672 : 0.0664) - eyeR;
  // The lower face: the base of the nose, the line of the mouth, and the lips' depth.
  // The face is long below the eyes, so the eyes sit about halfway down the head:
  // a long nose, the mouth well below it, and a full chin under the lip.
  const tipZ = (fem ? 0.0885 : 0.087) + noseLen;
  const noseY = (fem ? 0.066 : 0.0588) - noseLen * 0.3;
  const mouthY = fem ? 0.0445 : 0.0302;
  // The bottom of the chin.
  const cb = fem ? 0.004 : -0.0128;
  const lipZ = fem ? 0.0752 : 0.0743;
  // Old (short-faced) heights of the lower face, mapped onto the new long one, so
  // the masses sculpted round the mouth and chin keep their places relative to it.
  const low = (y: number): number => {
    const oldNose = fem ? 0.0662 : 0.0655, oldMouth = fem ? 0.0448 : 0.0442, oldChin = fem ? 0.013 : 0.004;
    if (y >= eyeY) return y;
    if (y >= oldNose) return eyeY - ((eyeY - y) * (eyeY - noseY)) / (eyeY - oldNose);
    if (y >= oldMouth) return noseY - ((oldNose - y) * (noseY - mouthY)) / (oldNose - oldMouth);
    return mouthY - ((oldMouth - y) * (mouthY - cb)) / (oldMouth - oldChin);
  };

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
  const vault = ellipsoid([0, 0.122, -0.014], [fem ? 0.0566 : 0.0685, fem ? 0.08 : 0.078, 0.0915]);
  const parietal = ellipsoid([0, 0.147, -0.02], [fem ? 0.06 : 0.0675, fem ? 0.051 : 0.048, 0.079]);
  // The forehead stands up from the brow before it turns back over the crown.
  const forehead = ellipsoid([0, fem ? 0.146 : 0.138, fem ? 0.016 : 0.029], [fem ? 0.056 : 0.06, fem ? 0.054 : 0.058, 0.056]);
  const cranium = unionOf([vault, parietal, forehead], 0.02);
  // The face is one column whose section is set at each height, passing smoothly
  // between sections so the jaw line is one curve. Seen from the front the outline is widest at the cheekbones and runs in one
  // soft convex curve down past the jaw to a rounded chin: narrow and pointed on a
  // feminine face, broad and blunt on a masculine one, never a box.
  const sy = [cb + (fem ? 0.009 : 0.0075), cb + 0.0205, mouthY - 0.002, (mouthY + noseY) / 2 + 0.002, noseY + 0.004];
  const column = headColumn(
    fem
      ? [
          // A soft, full lower face: a small round chin on a broad rounded jaw, the cheeks full down to the mouth.
          { y: sy[0] - chinDrop, rx: 0.037 * jw, front: 0.021, back: 0.012, cz: 0.047 + chin * 0.25, square: 2.2, taper: 0.12 },
          { y: sy[1] - chinDrop * 0.6, rx: 0.0545 * jw, front: 0.043, back: 0.014, cz: 0.029 + chin * 0.2, square: 2.2, taper: 0.22 },
          { y: sy[2], rx: 0.058 * jw, front: 0.053, back: 0.016, cz: 0.019, square: 2.15, taper: 0.2 },
          { y: sy[3], rx: 0.0585 * jw, front: 0.057, back: 0.03, cz: 0.013, square: 2.1, taper: 0.14 },
          { y: sy[4], rx: 0.0575, front: 0.049, back: 0.062, cz: 0.019, square: 2.05, taper: 0.1 },
          { y: 0.084, rx: 0.0508, front: 0.043, back: 0.087, cz: 0.026, square: 2.05 },
          { y: 0.105, rx: 0.0505, front: 0.047, back: 0.094, cz: 0.021, square: 2.15 },
          { y: 0.122, rx: 0.0538, front: 0.053, back: 0.096, cz: 0.016, square: 2.5 },
          // The same again, so the column stops without a kink where the dome of the skull takes over.
          { y: 0.132, rx: 0.0538, front: 0.053, back: 0.096, cz: 0.016, square: 2.5 },
        ]
      : [
          // A long, firm lower face: a broad squared chin, straight jaw edges up to a corner level
          // with the lower lip, then flat cheeks running up and out to the cheekbones.
          { y: cb + 0.006 - chinDrop, rx: 0.047 * jw, front: 0.018, back: 0.022, cz: 0.05 + chin * 0.25, square: 2.4, taper: 0.05 },
          { y: cb + 0.017 - chinDrop * 0.6, rx: 0.0615 * jw, front: 0.033, back: 0.042, cz: 0.036 + chin * 0.2, square: 2.5, taper: 0.08 },
          { y: mouthY - 0.016, rx: 0.0655 * jw, front: 0.047, back: 0.054, cz: 0.023, square: 2.5, taper: 0.1 },
          { y: mouthY + 0.006, rx: 0.0675 * jw, front: 0.054, back: 0.058, cz: 0.018, square: 2.35, taper: 0.11 },
          { y: sy[4], rx: 0.071, front: 0.048, back: 0.068, cz: 0.021, square: 2.2, taper: 0.08 },
          { y: 0.08, rx: 0.0728, front: 0.044, back: 0.086, cz: 0.026, square: 2.2 },
          { y: 0.103, rx: 0.0655, front: 0.047, back: 0.094, cz: 0.021, square: 2.05 },
          { y: 0.122, rx: 0.063, front: 0.053, back: 0.096, cz: 0.016, square: 2.1 },
          { y: 0.132, rx: 0.063, front: 0.053, back: 0.096, cz: 0.016, square: 2.1 },
        ],
  );
  add(column, 0);
  add(cranium, 0.024);
  // Cheekbones, and the soft pad of the cheek below and in front of them.
  // A man's cheekbone sits further out and back, at the side of the face, so it widens the
  // face there and leaves the cheek below it a flat plane, never a pad with a shelf under it.
  pair((s) => ellipsoid([s * (fem ? 0.0335 : 0.047), fem ? 0.083 : 0.078, fem ? 0.046 : 0.043], [(fem ? 0.0165 : 0.02) * cheeks, (fem ? 0.0115 : 0.026) * cheeks, (fem ? 0.015 : 0.015) * cheeks], [0, 0, s * (fem ? -0.2 : -0.3)]), fem ? 0.02 : 0.02);
  if (fem) pair((s) => ellipsoid([s * 0.029, low(0.077), 0.0505], [0.0135 * cheeks, 0.0135, 0.0125 * cheeks]), 0.022);
  // The apple of the cheek just under the eye, so the lower lid has something to sit on.
  // On a man it is long and low, so the cheek under it runs down flat, with no shelf.
  if (fem) pair((s) => ellipsoid([s * 0.029, eyeY - 0.019, 0.0565], [0.0105 * cheeks, 0.0078, 0.0085 * cheeks], [0, 0, s * 0.35]), 0.014);
  else pair((s) => ellipsoid([s * 0.031, eyeY - 0.024, 0.05], [0.0115 * cheeks, 0.016, 0.0095 * cheeks], [0, 0, s * 0.3]), 0.02);
  // The soft plane from the cheek down to the jaw, so the outline runs on in one curve.
  if (fem) pair((s) => ellipsoid([s * 0.027, (noseY + mouthY) / 2 + 0.004, 0.042], [0.0135, 0.018, 0.016]), 0.026);
  // On a man the cheek is full too: a broad round pad that runs on down to the jaw,
  // so the face is soft from cheekbone to chin, not a flat plane.
  // The chin: a rounded mass standing forward of the jaw, small and soft on a
  // feminine face, broad and blunt but still round on a masculine one.
  if (fem) add(ellipsoid([0, low(0.0218) - chinDrop, 0.066 + chin * 0.3], [0.015, 0.0105, 0.0098]), 0.018);
  else add(ellipsoid([0, cb + 0.015 - chinDrop, 0.0645 + chin * 0.3], [0.025, 0.0135, 0.0105]), 0.016);
  // Under the angle of a masculine jaw the thick neck comes up to meet it in a soft
  // fill, so the jaw line is a shadow and not a shelf standing out over the neck.
    // The lower border of a masculine jaw: from the front it is a broad U, rising from
  // the round of the chin out to the angles under the ears, and from the side it
  // climbs back to those angles, so the neck comes out from under a clean jaw line.
  // A feminine jaw does the same in a narrower, softer U, so the chin is small and round.
  const floor = fem
    ? (x: number, z: number): number => cb + 0.0005 - chinDrop + 6.5 * x * x + Math.max(0, 0.046 - z) * 0.32
    : (x: number, z: number): number => {
        // A broad chin whose floor curves up in one U into the jaw edges, which stay wide and run
        // back nearly level to a clear angle under the ear lobe, then turn up the back of the ramus.
        const x2 = x * x;
        const back = -0.002 - z;
        const ramus = 1.7 * (Math.sqrt(back * back + 0.000009) + back) * 0.5;
        return cb + 0.001 - chinDrop + 4.0 * x2 + 700 * x2 * x2 + Math.max(0, 0.054 - z) * 0.12 + ramus;
      };
  sub(region((x, y, z) => (y - floor(x, z)) * 0.8), fem ? 0.01 : 0.006);
  // Mouth mound: the curve of the teeth under the lips.
  add(ellipsoid([0, mouthY + 0.001, fem ? 0.0558 : 0.0548], [fem ? 0.025 : 0.027, 0.02, 0.0185]), 0.02);
  // Beside the mouth the cheek comes round to meet it, so the mouth sits in the face and not on a muzzle.
  if (fem) pair((s) => ellipsoid([s * 0.028, mouthY + 0.0045, 0.05], [0.011, 0.012, 0.012]), 0.014);
  // Brow ridge, and the soft fill of the temple behind it.
  pair((s) => cone([s * 0.012, eyeY + (fem ? 0.0215 : 0.0178), fem ? 0.0705 : 0.0734], [s * 0.047, eyeY + (fem ? 0.019 : 0.016), fem ? 0.054 : 0.0575], fem ? 0.0058 : 0.0112, fem ? 0.0046 : 0.009), 0.016);
  pair((s) => ellipsoid([s * (fem ? 0.044 : 0.055), eyeY + 0.02, 0.03], [0.012, 0.022, 0.02]), 0.02);

  const scalp = unionOf([cranium, column], 0.024);

  // The neck: the same cone the body's collar is cut around, a little fuller
  // where it meets the jaw.
  const inv = 1 / scale;
  // The neck rises from the collar and leans a little forward, and goes into the
  // head behind the jaw, under the ears, so the jaw overhangs it and the floor of
  // the mouth runs back from the chin to the throat. It meets the jaw in a tight
  // blend, so a soft shadow line runs under the jaw from the ear to the chin.
  const neckTop: V3 = [0, 0.05, fem ? -0.013 : -0.016];
  const neckR1 = fem ? 0.028 : 0.04;
  // Below, the neck follows the root the body keeps (body.ts, neckRoot): along its
  // axis, a few millimetres inside it at the collar and just outside it up the
  // neck, so the head's skin comes out of the body's at a grazing angle, with no
  // ledge or crease where one mesh hands over to the other.
  const neckBase = neckRoot(neck.from, neck.r1, fem);
  const rootAt = (t: number, grow: number): [V3, number] => [
    [(neckBase.a[0] + (neckBase.b[0] - neckBase.a[0]) * t) * inv, (neckBase.a[1] + (neckBase.b[1] - neckBase.a[1]) * t) * inv, (neckBase.a[2] + (neckBase.b[2] - neckBase.a[2]) * t) * inv],
    (neckBase.ra + (neckBase.rb - neckBase.ra) * t + grow) * inv,
  ];
  // The body's root is the skin of the lower neck: the head's neck runs up just inside
  // it and comes out only under the jaw, where both are shaded alike (build.ts, underJaw).
  const [neckBottom, neckR0] = rootAt(0.1, -0.004);
  const [neckMid, neckRm] = rootAt(0.75, -0.004);
  add(cone(neckBottom, neckMid, neckR0, neckRm), 0.006);
  add(cone(neckMid, neckTop, neckRm, neckR1), 0.005);
  // The long muscles from behind the ear down toward the notch between the collarbones,
  // sinking into the neck before they reach the body's root.
  pair((s) => cone([s * (fem ? 0.03 : 0.034), 0.058, -0.03], [s * 0.011, neckMid[1], neckMid[2] + neckRm * 0.62], fem ? 0.0065 : 0.0082, fem ? 0.005 : 0.006), 0.014);

  // Eyes: hollow the socket, lay a lid over the ball, then open the lid.
  pair((s) => sphere([s * eyeX, eyeY - 0.001, eyeZ + eyeR + 0.0115], 0.0128), 0.008, "sub");
  pair((s) => sphere([s * eyeX, eyeY, eyeZ], eyeR + LID), 0.017);
  // The opening is a lens: two arcs meeting in a point at each corner, with the
  // upper lid lying across the top of the iris.
  // An almond, far wider than tall: the upper lid lies across the top of the iris
  // and the lower lid just meets its bottom, so the iris is never a full circle.
  const openA = (fem ? 0.0196 : 0.025) * eyeSize;
  const openB = (fem ? 0.006 : 0.0076) * eyeSize;
  const openY = eyeY - (fem ? 0.0016 : 0.0005);
  // The upper lid arches high; the lower lid is nearly flat.
  const arcs = fem ? { upOff: openB * 0.55, upR: openB * 1.35, lowOff: openB * 1.7, lowR: openB * 2.4 } : { upOff: openB * 0.9, upR: openB * 1.62, lowOff: openB * 1.5, lowR: openB * 2.12 };
  const almond = (s: 1 | -1): Shape => {
    const z = eyeZ + eyeR + 0.001;
    // A man's cut reaches deeper, round the sides of the larger ball, so the white runs out into
    // the corners and the opening has no sloping skin pocket past it.
    const dz = fem ? 0.0115 : 0.019;
    const upper = ellipsoid([s * eyeX, openY - arcs.upOff, z], [openA * 1.18, arcs.upR, dz], [0, 0, s * tilt]);
    const lower = ellipsoid([s * eyeX, openY + arcs.lowOff, z], [openA * 1.18, arcs.lowR, dz], [0, 0, s * tilt]);
    // The cut stops at a floor just behind the ball and wider than it, so the
    // corners of the opening, past the sides of the ball, are shallow pockets and
    // not deep holes in the head.
    const floor = ellipsoid([s * eyeX, eyeY, eyeZ - eyeR * 0.6], [Math.min(openA * 1.22, eyeR * 1.12), eyeR * 0.98, eyeR], [0, 0, s * tilt]);
    return {
      min: [s * eyeX - openA * 1.3, openY - openB * 3.5, z - dz],
      max: [s * eyeX + openA * 1.3, openY + openB * 3.5, z + dz],
      dist: (x, y, zz) => Math.max(upper.dist(x, y, zz), lower.dist(x, y, zz), -floor.dist(x, y, zz)),
    };
  };
  // A point on the lid surface over the ball, at `lx` along the opening and `ly` up from its centre line.
  const lidPoint = (s: 1 | -1, lx: number, ly: number, out: number): V3 => {
    const c = Math.cos(tilt), sn = Math.sin(tilt);
    const dx = lx * c - ly * sn, dy = lx * sn + ly * c;
    const r = eyeR + LID + out;
    const dz = Math.sqrt(Math.max(0, r * r - dx * dx - (openY + dy - eyeY) ** 2));
    return [s * (eyeX + dx), openY + dy, eyeZ + dz];
  };
  const arcAt = (lx: number): number => Math.sqrt(Math.max(0, 1 - (lx / (openA * 1.18)) ** 2));
  const upperAt = (lx: number): number => -arcs.upOff + arcs.upR * arcAt(lx);
  const lowerAt = (lx: number): number => arcs.lowOff - arcs.lowR * arcAt(lx);
  /** A soft rope laid along a curve of the lid. */
  const rope = (s: 1 | -1, curve: (lx: number) => number, from: number, to: number, lift: number, out: number, r0: number, r1: number, mode: "add" | "sub", k: number): void => {
    const steps = 10;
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
  // Both rolls stop short of the outer corner, where the two arcs meet: run on past it, the
  // lower one climbs the arc's rising end and stands out as a thin ridge, like a drawn whisker.
  const meetAt = (arcs.lowOff + arcs.upOff) / (arcs.upR + arcs.lowR);
  const outer = openA * 1.18 * Math.sqrt(Math.max(0, 1 - meetAt * meetAt)) * 0.9;
  for (const s of [1, -1] as const) {
    // The upper lid has thickness: a soft roll above the lashes, then the fold.
    rope(s, upperAt, -openA * 0.95, Math.min(openA * 0.84, outer), 0.0008, 0.0002, 0.0005, 0.0009, "add", 0.0012);
    // The lower lid: a slim ledge along the bottom of the opening.
    rope(s, lowerAt, -openA * 0.8, Math.min(openA * 0.9, outer), -0.0007, 0, 0.0003, 0.00042, "add", 0.0008);
  }
  const almondL = almond(1);
  const almondR = almond(-1);
  sub(almondL, 0.0008);
  sub(almondR, 0.0008);
  // The lid fold is painted, not cut: a groove cut here leaves small lit ledges above the lid.

  // Nose: a bridge that grows out of the brow, narrow at the root and fuller
  // toward the tip, a round ball of a tip, a rounded wing each side of it with a
  // soft crease behind, and nostrils opening underneath, between the wings and the
  // columella. The profile runs forehead, a soft dip between the eyes, the bridge
  // (a little scooped on a feminine face, straight on a masculine one), the ball of
  // the tip, then back under the tip to the lip.
  const nw = 0.75 + 0.25 * noseWide;
  const nm = fem ? 1 : 1.04;
  const root: V3 = [0, eyeY + 0.0065, fem ? 0.0652 : 0.0672];
  const tipC: V3 = [0, noseY + (fem ? 0.0044 : 0.0038), tipZ - (fem ? 0.0047 : 0.0058)];
  const tipR = (fem ? 0.0045 : 0.0055) * nw;
  // The bridge is a body as wide as it is deep, its front a line from the root to
  // the top of the tip, so it reads as one form and not a ridge stuck on the face.
  const top: V3 = [0, tipC[1] + tipR * 0.55, tipC[2] + tipR * 0.25];
  const r0 = (fem ? 0.0036 : 0.0041) * nm, r1 = (fem ? 0.0054 : 0.0063) * nm * nw;
  const mid: V3 = [0, root[1] * 0.5 + top[1] * 0.5, (root[2] * 0.5 + top[2] * 0.5) - (fem ? 0.0009 : 0)];
  const rm = r0 * 0.55 + r1 * 0.45;
  add(cone([root[0], root[1], root[2] - r0], [mid[0], mid[1], mid[2] - rm], r0, rm), 0.013);
  add(cone([mid[0], mid[1], mid[2] - rm], [top[0], top[1], top[2] - r1], rm, r1), 0.01);
  // The sides of the nose slope out into the cheeks, wide and soft, so no wall stands up.
  add(ellipsoid([0, noseY + 0.0068, tipZ - 0.0165], [(fem ? 0.0094 : 0.0114) * nm * nw, 0.0098, 0.0076], [-0.35, 0, 0]), 0.013);
  // The tip: a ball, faintly two-lobed.
  // A masculine tip is broader and flatter across, so it reads as a wide soft tip and not a ball.
  // Wider than it is tall or deep, so from the front it is a soft rounded wedge and never a ball.
  if (fem) {
    pair((s) => ellipsoid([s * 0.0018 * nw, tipC[1], tipC[2] - 0.0004], [tipR * 0.95, tipR * 0.78, tipR * 0.8]), 0.007);
    add(ellipsoid(tipC, [tipR * 1.05, tipR * 0.82, tipR * 0.86]), 0.007);
  } else {
    // A man's tip is a distinct round ball, a little narrower than the span of the wings,
    // standing forward of them with a faint cleft, so it catches its own small light.
    pair((s) => ellipsoid([s * 0.0026 * nw, tipC[1] - 0.0004, tipC[2] - 0.0006], [tipR * 0.78, tipR * 0.76, tipR * 0.78]), 0.006);
    add(sphere([tipC[0], tipC[1], tipC[2] + 0.0004], tipR * 0.96), 0.006);
  }
  // The wings: a round lobe each side of the tip, set back from it and a little
  // higher than its underside, so from the side the columella shows below them.
  const wingAt = (s: 1 | -1): V3 => [s * (fem ? 0.0086 : 0.0148) * nw, noseY + (fem ? 0.0026 : 0.0018), tipZ - (fem ? 0.0122 : 0.0138)];
  const wingR: V3 = fem ? [0.0033, 0.0034, 0.0042] : [0.0056, 0.0045, 0.0052];
  // A man's wing meets the cheek in a tighter blend, so it stands as its own rounded form with a
  // crease round its back rather than melting into the cheek.
  pair((s) => ellipsoid(wingAt(s), wingR, [0, s * 0.5, 0]), fem ? 0.008 : 0.0055);
  // The wing meets the cheek in a soft shadow (painted), never a cut crease.
  // The columella: the strip of skin under the tip between the nostrils.
  add(cone([0, tipC[1] - tipR * 0.55, tipC[2] - 0.0015], [0, noseY + 0.0002, tipZ - (fem ? 0.0118 : 0.0128)], 0.0019, 0.0018), 0.003);
  // Nostrils open downward under the tip, between the columella and the wings: a
  // dent in the underside, hidden from the front by the tip and the wings.
  // Shallow, so they hold no deep pocket that would fill with the red of shadowed skin.
  const nostril = (s: 1 | -1): Shape => ellipsoid([s * (fem ? 0.0051 : 0.0066) * nw, noseY - (fem ? 0.0002 : 0), tipZ - (fem ? 0.0086 : 0.0096)], [fem ? 0.0019 : 0.0029, fem ? 0.0009 : 0.0013, fem ? 0.0028 : 0.0036], [0.25, s * 0.55, 0]);
  sub(nostril(1), 0.0016);
  sub(nostril(-1), 0.0016);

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
  const upperLip = wrap(ellipsoid([0, mouthY + (fem ? 0.0031 : 0.0034) * full, lipZ - 0.0028], [0.0182 * mouthWide, (fem ? 0.0041 : 0.0046) * full, fem ? 0.0054 : 0.0052]));
  const bow = (s: 1 | -1): Shape => wrap(ellipsoid([s * 0.0045 * mouthWide, mouthY + 0.0056 * full, lipZ - 0.0014], [0.0062, 0.0033 * full, 0.0037]));
  const tubercle = wrap(ellipsoid([0, mouthY + 0.0019 * full, lipZ - 0.0012], [0.0036, 0.0021 * full, 0.0034]));
  // Lower lip: one fuller pad, tapering into the corners, set a touch behind the upper.
  const lower = wrap(ellipsoid([0, mouthY - (fem ? 0.0048 : 0.0052) * full, lipZ - (fem ? 0.0026 : 0.0039)], [0.0175 * mouthWide, (fem ? 0.006 : 0.0064) * full, fem ? 0.006 : 0.0068]));
  const lipShapes = [upperLip, bow(1), bow(-1), tubercle, lower];
  for (const shape of lipShapes) add(shape, 0.0024);
  // The line between the lips: one thin cut along the same arch, so it is a clean curve.
  const parting = wrap(ellipsoid([0, mouthY, lipZ + 0.003], [0.0192 * mouthWide, 0.0007, 0.0062]));
  sub(parting, 0.001);
  // The philtrum: a shallow groove from the nose to the bow, between two soft ridges.
  sub(ellipsoid([0, (noseY + mouthY) / 2 + 0.001, lipZ + (fem ? 0.0026 : 0.0018)], [0.0028, (noseY - mouthY) * 0.3, 0.0008]), 0.004);
  if (fem) pair((s) => cone([s * 0.0031, noseY - 0.0055, lipZ + 0.0006 + noseLen * 0.2], [s * 0.0043 * mouthWide, mouthY + 0.0062 * full, lipZ + 0.0002], fem ? 0.0008 : 0.0006, fem ? 0.0009 : 0.0007), 0.004);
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
  const earX = fem ? 0.0585 : 0.0782;
  const earRot: (s: 1 | -1) => V3 = (s) => [0, s * (fem ? 0.2 : 0.38), -s * 0.12];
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
    jawFloor: floor,
    feminine: fem,
    browPath: {
      inner: [eyeX - (fem ? 0.0195 : 0.0198), eyeY + (fem ? 0.0182 : 0.0118), 0],
      peak: [eyeX + (fem ? 0.0045 : 0.002), eyeY + (fem ? 0.0238 : 0.0145) + arch * 0.7, 0],
      tail: [eyeX + (fem ? 0.0225 : 0.0215), eyeY + (fem ? 0.0172 : 0.0122) + arch * 0.3, 0],
      radius: (fem ? 0.0026 : 0.0038) * brow,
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
  const ear = Math.min(1, Math.max(0, (ax - (plan.feminine ? 0.061 : 0.0725)) / 0.008)) * Math.min(1, Math.max(0, 1 - Math.abs(y - 0.09) / 0.04)) * Math.min(1, Math.max(0, 1 - Math.abs(z + 0.006) / 0.03));
  if (ear > 0) {
    out.r *= 1 + 0.04 * ear;
    out.g *= 1 - 0.06 * ear;
    out.b *= 1 - 0.06 * ear;
  }
  // A man's face turns from the light only near its outline, in a narrow warm shade from
  // temple to jaw, so the cheek stays a broad lit plane and the head reads round, not as a slab.
  if (!plan.feminine && z > -0.02 && y > -0.02 && y < 0.14) {
    const t = Math.min(1, Math.max(0, (ax - 0.05) / 0.03));
    const s = t * t * (3 - 2 * t) * Math.min(1, Math.max(0, (0.135 - y) / 0.02));
    out.r *= 1 - 0.04 * s;
    out.g *= 1 - 0.08 * s;
    out.b *= 1 - 0.1 * s;
    // The jaw line: a lit band along the top of its edge, on the side of the face, with the
    // under-jaw below it in shade (build.ts, underJaw), so the jaw reads as a clean corner.
    const h = y - plan.jawFloor(x, z);
    const side = Math.min(1, Math.max(0, (ax - 0.024) / 0.02));
    const band = Math.exp(-(((h - 0.0055) / 0.0035) ** 2)) * side;
    out.r *= 1 + 0.07 * band;
    out.g *= 1 + 0.08 * band;
    out.b *= 1 + 0.09 * band;
    // Just under the corner, before the neck's own shade, the turn of the jaw is dark.
    const under = Math.exp(-(((h + 0.0015) / 0.0025) ** 2)) * Math.min(1, Math.max(0, (ax - 0.012) / 0.02));
    out.r *= 1 - 0.07 * under;
    out.g *= 1 - 0.1 * under;
    out.b *= 1 - 0.1 * under;
  }
  const p = plan.paint;
  // The shallow pockets at the corners of the eye, past the ball: a little pinker and darker than the lid.
  if (z > 0.04 && y > plan.eye.y - 0.015 && y < plan.eye.y + 0.012) {
    const inside = Math.min(p.almondL.dist(x, y, z), p.almondR.dist(x, y, z));
    if (inside < 0.0012) {
      const t = Math.min(1, (0.0012 - inside) / 0.001);
      // Under the upper lid the wall of the opening is in the lid's own shadow, a deep warm
      // brown, so it reads as the lash line's underside and never as a pale rim over the ball.
      const o = plan.opening;
      const lx = Math.abs(x) - plan.eye.x;
      const under = plan.feminine ? 0 : Math.min(1, Math.max(0, (y - o.y - lx * Math.sin(plan.eye.tilt)) / 0.0015)) * t;
      out.r *= (1 - 0.06 * t) * (1 - 0.6 * under);
      out.g *= (1 - 0.16 * t) * (1 - 0.66 * under);
      out.b *= (1 - 0.14 * t) * (1 - 0.66 * under);
    }
  }
  // The nostrils: dark inside, deepening into the opening.
  if (z > 0.06 && ax < 0.014 && y < plan.nose.y + 0.002 && y > plan.nose.y - 0.01) {
    const d = p.nostrils.dist(x, y, z);
    // A warm brown shade, never pink: seen from the side the opening shows past the wing.
    if (d < 0.0012) {
      const t = Math.min(1, (0.0012 - d) / 0.0012);
      out.r *= 1 - 0.6 * t;
      out.g *= 1 - 0.66 * t;
      out.b *= 1 - 0.68 * t;
    }
  }
  // The inside of the mouth. Only well behind the lips, so the line between the
  // lips is the painted one, a clean curve, and not the steps of the mesh.
  // Toward the corners it gives way to the lips' own colour, so the line between them
  // ends where the painted lips do and never runs on past a corner as a dark slit.
  const inner = 1 - Math.min(1, Math.max(0, (ax - plan.mouth.half * 0.55) / (plan.mouth.half * 0.4)));
  if (inner > 0 && z > 0.01 && p.cavity.dist(x, y, z) < 0.0012 && z < p.lipZ - 0.002) {
    const t = inner * inner * (3 - 2 * inner);
    out.r += (palette.skin.r * 0.26 + 0.045 - out.r) * t;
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
    const under = ramp(seam + band, seam - band, y) * (1 - ramp(0.05, 0.08, ax)) * ramp(-0.045, -0.018, y) * front;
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
