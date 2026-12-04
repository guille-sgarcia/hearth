import type { Appearance, HairStyle } from "../../sim/appearance";
import { ellipsoid, region, unionOf, type Op, type Shape, type V3 } from "./field";
import type { HeadPlan } from "./headplan";

/**
 * Hair is sculpted as solid groomed volumes in the head's space, then combed:
 * shallow ridges run along the direction the hair falls.
 */
export type HairPlan = {
  ops: Op[];
  min: V3;
  max: V3;
  /** Ridges around the head. Zero leaves the surface smooth. */
  strands: number;
  /** Depth of side-to-side waves down the length, in metres. */
  wave: number;
  /** Where the hair parts, as an x offset on top of the head. */
  part: number;
  /** The bare face the hair stops short of, to soften the hairline toward. */
  face?: Shape;
};

export const HAIR_CELL = 0.005;

/**
 * The ear, standing off the side of the head, in head space: measured off the
 * person's own mesh (the box round the pinna), so hair clears the ear whatever
 * the head's size and shape.
 */
export function earShape(s: 1 | -1, head: Pick<HeadPlan, "ear" | "feminine">): Shape {
  const e = head.ear;
  if (!e) return ellipsoid([s * (head.feminine ? 0.0605 : 0.0745), 0.092, -0.007], [0.0085, 0.029, 0.018]);
  // (A little fuller than the box at the top and back, where an ellipsoid's round would leave the rim of the pinna out.)
  return ellipsoid([s * e.c[0], e.c[1], e.c[2]], [e.r[0], e.r[1] * 1.12, e.r[2] * 1.12]);
}

function inflate(shape: Shape, by: number): Shape {
  return {
    min: [shape.min[0] - by, shape.min[1] - by, shape.min[2] - by],
    max: [shape.max[0] + by, shape.max[1] + by, shape.max[2] + by],
    dist: (x, y, z) => shape.dist(x, y, z) - by,
  };
}

/**
 * A smooth dome over the skull for hair to lie on. Hair does not follow every
 * bump of the skull: it bridges them, so its outline is a clean round crown.
 * The dome is fitted to the skull's height, width, and depth.
 */
export function crownFit(head: HeadPlan): { cy: number; cz: number; rx: number; ry: number; rz: number } {
  const scalp = head.scalp;
  const cy = 0.13;
  const reach = (dx: number, dy: number, dz: number, cz: number): number => {
    let lo = 0, hi = 0.2;
    for (let i = 0; i < 24; i++) {
      const mid = (lo + hi) / 2;
      if (scalp.dist(dx * mid, cy + dy * mid, cz + dz * mid) < 0) lo = mid;
      else hi = mid;
    }
    return lo;
  };
  const front = reach(0, 0, 1, -0.014), back = reach(0, 0, -1, -0.014);
  const cz = -0.014 + (front - back) / 2;
  return { cy, cz, rx: reach(1, 0, 0, cz), ry: reach(0, 1, 0, cz), rz: (front + back) / 2 };
}

export function crownShell(head: HeadPlan): Shape {
  const { cy, cz, rx, ry, rz } = crownFit(head);
  // Wide enough to pass over the sides, and just under the very top.
  return ellipsoid([0, cy, cz], [rx * 0.985, ry - 0.001, rz * 0.985]);
}

/** A smooth curve through the given points (in order of their first number), with its slope. */
function smoothCurve(keys: [number, number][]): (t: number) => [number, number] {
  // Tangents from the neighbours, so the curve passes through every key without a corner.
  const slope = (k: number) => {
    if (k === 0 || k === keys.length - 1) return 0;
    return (keys[k + 1][1] - keys[k - 1][1]) / (keys[k + 1][0] - keys[k - 1][0]);
  };
  return (t) => {
    if (t <= keys[0][0]) return [keys[0][1], 0];
    if (t >= keys[keys.length - 1][0]) return [keys[keys.length - 1][1], 0];
    let i = 0;
    while (i < keys.length - 2 && keys[i + 1][0] < t) i++;
    const [a0, y0] = keys[i], [a1, y1] = keys[i + 1];
    const h = a1 - a0;
    const m0 = slope(i) * h, m1 = slope(i + 1) * h;
    const u = (t - a0) / h, u2 = u * u, u3 = u2 * u;
    const y = (2 * u3 - 3 * u2 + 1) * y0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * y1 + (u3 - u2) * m1;
    const dy = ((6 * u2 - 6 * u) * y0 + (3 * u2 - 4 * u + 1) * m0 + (-6 * u2 + 6 * u) * y1 + (3 * u2 - 2 * u) * m1) / h;
    return [y, dy];
  };
}

/**
 * The hairline: one continuous curve round the head. Seen from the front it is a
 * rounded arch across the forehead; seen from the side it runs from the corner of
 * the forehead down over the temple to a sideburn in front of the ear, up and over
 * the ear, and down behind it to the nape. Hair grows above either curve.
 *
 * Returns, for a point on the head, roughly how far inside the hairline it lies
 * along the surface, in metres: positive where hair grows, negative on bare skin.
 */
export type Hairline = (x: number, y: number, z: number) => number;

export function hairline(style: HairStyle, feminine: boolean): Hairline {
  const tied = style === "pony" || style === "tie";
  const short = style === "crop" || style === "sidepart" || style === "buzz";
  // A masculine line recedes a little at the corners of the forehead; a feminine one is a rounder arch.
  // (Only a little: a short cut has a full front, not an M.)
  const recede = !feminine && short ? 0.45 : !feminine ? 0.35 : 0;
  // A short cut's line sits low and full across the forehead; hair worn long or drawn back starts a little higher.
  const top = (short ? 0.156 : 0.166) - (style === "curls" ? 0.003 : 0) + (tied ? 0.002 : 0);
  // Across the forehead, by distance from the middle.
  // A man's short cut: a rounded centre a touch forward, the corners over the temples drawn back.
  // (A buzz follows the same natural line as a crop: only its hair is shorter.)
  const m = !feminine && short ? 1 : 0;
  const front = smoothCurve(
    m > 0
      ? [
          // (A rounded front a little forward of the corners, soft rounded recessions at the
          // corners, then down over the temple toward the sideburn.)
          [0, top - 0.007 * m],
          [0.016, top - 0.005 * m],
          [0.03, top + 0.001 * m],
          [0.045, top + 0.005 * m],
          [0.058, top - 0.001 * m],
          [0.07, top - 0.012],
          [0.082, top - 0.03],
        ]
      : [
          // (A rounded point at the middle, so the part closes in hair before it reaches the forehead.)
          [0, top - (short ? 0 : 0.005)],
          [0.012, top - (short ? 0.0005 : 0.003)],
          [0.024, top - 0.0018],
          [0.036, top - 0.0045 + recede * 0.006],
          [0.05, top - 0.009 + recede * 0.007],
          [0.07, top - 0.016],
        ],
  );
  // Along the side, from the front of the head (as minus z) back to the nape.
  const fem = feminine;
  // (Under a man's long hair, which is swept back off the face, the sideburn ends high, about the top
  // of the ear: lower, its paint showed between the face and the hair as a dark wedge at the temple.)
  const mh = !fem && (style === "long" || style === "waves" || style === "bob") ? 0.014 : 0;
  // (On the MakeHuman head the ear's front edge is at about z = -0.005 and its top about 0.104 up:
  // the temple comes down close behind the end of the brow to a sideburn just in front of the ear,
  // so no bare triangle shows at the temple.)
  const side = smoothCurve(
    m > 0
      ? [
          // A man's short cut: down tight over the temple, then a narrow sideburn about a centimetre
          // wide just in front of the ear, cut square at about the middle of the ear (its front edge
          // nearly upright), up over the ear and down behind it to a low nape. Never a long pointed
          // fin running down from the temple toward the eye.
          [-0.075, top + 0.01],
          [-0.06, top - 0.01],
          [-0.048, 0.143],
          [-0.037, 0.133],
          // (Ending a little above the middle of the ear: lower, the sideburn read as a dark wedge.)
          // (Ending at about the top of the tragus: lower, it read as a dark wedge down the cheek.)
          [-0.027, 0.127],
          [-0.021, 0.119],
          [-0.018, 0.11],
          [-0.015, 0.103],
          [-0.009, 0.1],
          [-0.002, 0.099],
          [0.003, 0.099],
          [0.008, 0.106],
          [0.013, 0.111],
          [0.019, 0.1],
          [0.026, 0.066],
          [0.034, 0.042],
          [0.045, 0.032],
          [0.06, 0.025],
          [0.08, 0.021],
          [0.12, 0.019],
        ]
      : fem
      ? [
          [-0.075, top + 0.01],
          [-0.06, top - 0.01],
          [-0.048, Math.min(0.142, top - 0.008)],
          [-0.038, 0.127],
          [-0.028, 0.114],
          [-0.018, 0.104],
          // The sideburn, just in front of the ear.
          [-0.01, 0.097],
          [-0.003, 0.096],
          // Up and over the ear, close round it.
          [0.004, 0.105],
          [0.01, 0.108],
          [0.019, 0.107],
          [0.026, 0.104],
          [0.034, 0.097],
          [0.045, 0.088],
          [0.06, 0.075],
          [0.08, 0.063],
          [0.12, 0.056],
        ]
      : [
    [-0.075, top + 0.01],
    [-0.06, top - 0.01],
    // (A man's short cut comes down tight over the temple to the top of the ear, so its sides show from the front.)
    [-0.048, Math.min(fem ? 0.146 : m > 0 ? 0.143 : 0.15, top - 0.006)],
    // (A man's short cut recedes a little at the temple, then comes down to a narrow sideburn, about
    // 1.5 cm wide, just in front of the ear: never a broad wedge down beside the eye.)
    [-0.038, fem ? 0.131 : m > 0 ? 0.13 : 0.136 + mh * 0.5],
    [-0.03, fem ? 0.117 : m > 0 ? 0.121 : 0.112 + mh],
    // The sideburn, in front of the ear.
    // (A short cut's is short: it ends about the top of the tragus.)
    // (Under hair worn long or drawn back it ends a little above that, so a tied cut shows no dark wedge down the cheek.)
    [-0.024, fem ? 0.104 : m > 0 ? 0.108 : 0.095 + mh],
    [-0.017, fem ? 0.103 : m > 0 ? 0.094 : 0.092 + mh],
    [-0.012, fem ? 0.102 : m > 0 ? 0.092 : 0.091 + mh],
    [-0.005, fem ? 0.111 : m > 0 ? 0.1 : 0.106],
    // Up and over the ear.
    // (A man's short cut wraps tight round the top and back of the ear, close behind it, then
    // runs down the occiput to a low nape well below the ear.)
    // (On the MakeHuman head the top of the ear is about 0.106 up; the line runs close round it,
    // and the ear itself is masked out of the paint, so the temple and the skin behind it are hair.)
    [0.0, m > 0 ? 0.109 : 0.114],
    [0.01, m > 0 ? 0.111 : 0.113],
    [0.019, m > 0 ? 0.1 : 0.109],
    [0.026, m > 0 ? 0.066 : 0.104],
    // Down behind it to the nape.
    [0.034, m > 0 ? 0.042 : 0.097],
    [0.045, m > 0 ? 0.032 : 0.088],
    [0.06, m > 0 ? 0.025 : 0.075],
    [0.08, m > 0 ? 0.021 : 0.063],
    [0.12, m > 0 ? 0.019 : 0.056],
        ],
  );
  return (x, y, z) => {
    const ax = Math.abs(x);
    const [fy, fs] = front(ax);
    const dFront = (y - fy) / Math.sqrt(1 + fs * fs);
    // The side line only takes over off the forehead, toward the temples.
    const [sy, ss] = side(-z);
    // (Only at the front: behind, the side line runs right round the nape.)
    const lift = 2 * Math.max(0, 0.05 - ax) * Math.min(1, Math.max(0, z / 0.03));
    const dSide = (y - sy - lift) / Math.sqrt(1 + ss * ss);
    // (Joined in a soft round, so where the front line turns down over the temple there is no notched corner.)
    const k = 0.007;
    const h = Math.min(1, Math.max(0, 0.5 + (0.5 * (dFront - dSide)) / k));
    const d = dSide + (dFront - dSide) * h + k * h * (1 - h);
    // A short cut fades out at the sideburns and the nape: low on the head its edge is a long,
    // soft thinning of short hairs into the skin, not a line.
    // (Under curls the paint thins over the temple and sideburn, where the coils are held up off the
    // cheek: full there it showed as a flat painted wedge beside the coils.)
    if (style === "curls" && d > 0) {
      const t = Math.min(1, Math.max(0, (0.15 - y) / 0.035)) * Math.min(1, Math.max(0, (z + 0.01) / 0.025));
      return d * (1 - 0.8 * t * t * (3 - 2 * t));
    }
    // (A buzz thins out over a wider band across the forehead and at the nape, so its edge is a soft
    // fade of stubble into the skin, never a hard painted line or a straight band across the neck.)
    if (style === "buzz" && d > 0) {
      const fore = Math.min(1, Math.max(0, (z - 0.015) / 0.03)) * Math.min(1, Math.max(0, (y - 0.115) / 0.03));
      const nape = Math.min(1, Math.max(0, (0.1 - y) / 0.04)) * Math.min(1, Math.max(0, (-z - 0.02) / 0.03));
      return d * (1 - 0.45 * fore * fore * (3 - 2 * fore)) * (1 - 0.45 * nape * nape * (3 - 2 * nape));
    }
    if (!short || style === "buzz") return d;
    // (Only a little at the sideburn, in front of the ear: there the edge is soft but clear, never a smear down the cheek.)
    // (A woman's starts lower, below where the tufts end, so the full painted hair meets their ends
    // and the fade runs on below them: no lighter band across the back where the tufts stop.)
    const fade = Math.min(1, Math.max(0, ((m > 0 ? 0.13 : 0.114) - y) / (m > 0 ? 0.05 : 0.045))) * (m > 0 ? 0.6 + 0.4 * Math.min(1, Math.max(0, (-z - 0.005) / 0.025)) : 1);
    // (A man's short cut is faded at the sides and back: from the round of the head down to the ears
    // and nape the painted hair thins toward a close stubble, so the sides read shorter than the top.)
    const sides = m > 0 && d > 0 ? Math.min(1, Math.max(0, (0.155 - y) / 0.045)) * Math.min(1, Math.max(0, (Math.abs(x) - 0.035) / 0.03 + Math.max(0, -z - 0.04) / 0.04)) : 0;
    const eased = sides * sides * (3 - 2 * sides);
    // (Over the temple and the sideburn, in front of the ear, a man's short cut thins out as well, so
    // the sideburn fades into the faded sides instead of standing as a dark block in front of the ear.)
    const temple = m > 0 && d > 0 ? Math.min(1, Math.max(0, (0.158 - y) / 0.04)) * Math.min(1, Math.max(0, (z + 0.008) / 0.02)) : 0;
    const templeE = temple * temple * (3 - 2 * temple);
    // (Across the front the line is drawn out over a wider band, so the hair thins into the forehead
    // over most of a centimetre, as a real hairline does, never a firm painted band.)
    const fore = Math.min(1, Math.max(0, (z - 0.015) / 0.03)) * Math.min(1, Math.max(0, (y - 0.115) / 0.03));
    const foreE = d > 0 ? fore * fore * (3 - 2 * fore) : 0;
    return d * (1 - 0.65 * fade * fade * (3 - 2 * fade)) * (1 - 0.65 * eased) * (1 - 0.55 * templeE) * (1 - 0.45 * foreE);
  };
}

/**
 * How much body a short cut has over the scalp, by how far inside the hairline a
 * point lies: nothing at the line, rising over the first few centimetres to a
 * full, rounded crop. The layer under the tufts is grown this thick, and the
 * tufts lie on it, so the cut reads as one sculpted mass with no scalp between.
 */
export function hairBulk(style: HairStyle): (inside: number, y?: number) => number {
  const full = style === "crop" ? 0.0115 : style === "sidepart" ? 0.0125 : 0;
  if (full === 0) return () => 0;
  return (d, y = 1) => {
    const t = Math.min(1, Math.max(0, (d - 0.004) / 0.032));
    // Full on top; over the temples and sides the cut is tight to the head, and it tapers
    // right down to the skin toward the nape and the sideburns, a fade, never a ledge.
    const h = Math.min(1, Math.max(0, (y - 0.15) / 0.05));
    const low = Math.min(1, Math.max(0, (d - 0.002) / 0.016));
    const sides = 0.12 * low * low * (3 - 2 * low);
    // Low on the head, behind and below the ears, the body sinks gently into the skin, so the
    // cut there is the short hair painted on the scalp: a fade, with no edge to the body at all.
    const fall = Math.min(1, Math.max(0, (0.15 - y) / 0.048));
    return full * (t * t * (3 - 2 * t) * 0.88 * h * h * (3 - 2 * h) + sides) - 0.0018 * (1 - low) - 0.0062 * fall * fall * (3 - 2 * fall);
  };
}

export function planHair(look: Appearance, head: HeadPlan): HairPlan | null {
  const style: HairStyle = look.hair;
  if (style === "bald") return null;
  const ops: Op[] = [];
  const add = (shape: Shape, k = 0.012) => ops.push({ shape, mode: "add", k });
  const cut = (shape: Shape, k = 0.006) => ops.push({ shape, mode: "sub", k });

  let strands = 0;
  const wave = 0;
  const part = style === "sidepart" ? -0.028 : style === "bob" ? 0 : 0.016;
  let low = 0.02;
  // Every style is grown as locks (see locks.ts), over short hair painted on the
  // scalp itself, which makes the hairline. Under the locks lies a thin layer the
  // colour of the roots, so nothing pale shows between them; it stops well inside
  // the hairline, under the first locks, so its edge never shows.
  const curly = style === "curls";
  const line = hairline(style, head.feminine);
  // (Under hair that hangs from a part the layer is a little fuller, so it fills the line of the
  // part between the two sides' roots and shows there as a fine darker line, never a gap.)
  const hangs = style === "long" || style === "waves" || style === "bob";
  const thick = curly ? 0.005 : style === "crop" || style === "sidepart" ? 0.002 : style === "buzz" ? 0.0008 : hangs ? 0.0028 : 0.0012;
  // Under stubble the layer lies well under the skin, out of sight: the paint is the hair.
  // (Just under, it came out through the skin over the crown as a smooth, unspeckled dome.)
  const bulk = hairBulk(style);
  // (A short cut lies on the skull itself over the temples and sides, as the tufts do: see locks.ts.)
  const dome = crownShell(head);
  const closeCut = style === "crop" || style === "sidepart";
  // (Under hair that hangs, the dome stops bridging below the back of the skull: carried on down as
  // an ellipsoid it stood out behind the nape as a bulb, and the bob over it read as a helmet.)
  const tuck = (y: number, z: number): number => 0.024 * Math.min(1, Math.max(0, (0.135 - y) / 0.07)) * Math.min(1, Math.max(0, (-0.02 - z) / 0.06));
  const shell: Shape = closeCut
    ? { ...dome, dist: (x, y, z) => dome.dist(x, y, z) + 0.02 * Math.min(1, Math.max(0, (0.18 - y) / 0.045)) }
    : hangs
      ? { ...dome, dist: (x, y, z) => dome.dist(x, y, z) + tuck(y, z) }
      : dome;
  const under = style === "buzz" ? inflate(head.scalp, -0.006) : inflate(unionOf([head.scalp, shell]), thick);
  // (A side part is a fine groove down to the scalp, from the front of the head back toward the crown.)
  const groove = (x: number, y: number, z: number): number =>
    style !== "sidepart" ? 0 : 0.009 * Math.max(0, 1 - Math.abs(x - part) / 0.0042) ** 2 * Math.min(1, Math.max(0, (y - 0.165) / 0.02)) * Math.min(1, Math.max(0, (z + 0.05) / 0.03));
  // (Under a short cut the body lies a few millimetres under the tufts, out of sight: it only fills
  // any gap between them. Level with them it showed between the tufts as a smooth, flat cap.)
  const sink = closeCut ? 0.0032 : 0;
  // (Under curls the layer is a full rounded mass, most of the curls' depth, swelling up from
  // the hairline over the first few centimetres: the coils sit in it, so no gap between them
  // shows the sky or the scalp, and the whole reads as one rounded volume.)
  const curlBody = (x: number, y: number, z: number): number => {
    // (Swelling slowly from the line, so the front of the curls is a soft rising edge, never a cut wall.)
    // (Rising sooner behind the line, so at the front of the crown the gaps between coils show this dark
    // mass, never the scalp.)
    const t = Math.min(1, Math.max(0, (line(x, y, z) - 0.008) / 0.03));
    // (Its surface is a close packed knobbling the size of a small coil, never a smooth dome: between
    // the coils over it, it reads as more coils deep in the shade.)
    const knob = Math.sin(x * 450 + y * 130) * Math.sin(y * 440 + z * 140) * Math.sin(z * 470 + x * 120);
    // (A little under the coils' own depth, so the coils on top are never sunk into a smooth dome.)
    return (0.0135 + 0.0035 * knob) * t * t * (3 - 2 * t);
  };
  // (Low over the temple, in front of the ear, where the coils are kept up off the cheek, the layer
  // under them sinks under the skin: standing out there it showed as a smooth flat patch.)
  const curlTemple = (x: number, y: number, z: number): number =>
    0.007 * Math.min(1, Math.max(0, (0.148 - y) / 0.025)) * Math.min(1, Math.max(0, (z + 0.035) / 0.02)) * Math.min(1, Math.max(0, (Math.abs(x) - 0.04) / 0.015));
  add(
    style === "buzz"
      ? under
      : curly
        ? { ...inflate(under, 0.02), dist: (x, y, z) => under.dist(x, y, z) - curlBody(x, y, z) + curlTemple(x, y, z) }
        : { ...inflate(under, 0.012), dist: (x, y, z) => under.dist(x, y, z) - bulk(line(x, y, z), y) + groove(x, y, z) + sink },
    0,
  );
  // (Under a short cut the body comes out close to the line, so only a narrow soft band of painted hair shows beyond it.)
  // (Under hair drawn back it stops well inside, under the locks' full hair: their front fades in
  // over the painted line, and the layer's own edge would show through there as a step.)
  const tiedBack = style === "pony" || style === "tie";
  const inset = curly ? 0.012 : style === "buzz" ? 0.007 : closeCut ? 0.0085 : tiedBack ? 0.021 : 0.009;
  cut(region((x, y, z) => line(x, y, z) - inset), 0.004);
  // (Under hanging hair the layer does not wrap the ears: grown over them it would stand out through the locks as a dark lump.)
  if (hangs) for (const s of [1, -1] as const) cut(inflate(earShape(s, head), 0.003), 0.004);
  // (Nothing low down and well out from the head's axis: there the scalp's sampled field reaches the top
  // of a heavy, muscular body's trapezius at the edge of its box, and a short cut, whose line runs down to
  // a low nape, grew two flat dark shards there, floating out beside the neck.)
  cut(region((x, y, z) => Math.max(0.1 - Math.hypot(x, z + 0.014), y - 0.07)), 0.004);
  if (style === "pony") low = -0.1;
  if (style === "long" || style === "waves") low = -0.25;
  strands = 0;
  const face: Shape | undefined = undefined;

  return {
    ops,
    min: [-0.15, Math.min(low, 0.02) - 0.01, -0.2],
    max: [0.15, 0.285, 0.125],
    strands,
    wave,
    part,
    face,
  };
}

/** Height of the combed ridge at a point: -1 in a furrow, 1 on a crest. */
export function strandRidge(plan: HairPlan, x: number, y: number, z: number): number {
  if (plan.strands === 0) return 0;
  // Around the crown the hair radiates from the part; lower down it hangs.
  const around = Math.atan2(x - plan.part, z + 0.012);
  const drift = Math.sin(y * 23 + around * 3) * 0.5 + (plan.wave > 0.003 ? Math.sin(y * 46 + around * 2) * 0.9 : 0);
  // Broad locks, each split into a few finer strands of uneven weight.
  const lock = Math.sin(around * 9 + drift * 0.6);
  const strand = Math.sin(around * plan.strands + drift);
  const fine = Math.sin(around * plan.strands * 2.3 + 1.7 + drift * 1.4);
  return Math.max(-1, Math.min(1, lock * 0.5 + strand * 0.42 + fine * 0.2));
}

/** How far the comb moves the surface, in metres. Locks deepen toward the ends. */
export function combDepth(plan: HairPlan, x: number, y: number, z: number): number {
  const ends = Math.min(1, Math.max(0, (0.12 - y) * 5));
  const waves = plan.wave > 0 && y < 0.1 ? Math.sin(y * 46 + Math.atan2(x, z) * 2) * plan.wave * Math.min(1, (0.1 - y) * 12) : 0;
  return strandRidge(plan, x, y, z) * (0.0013 + 0.0022 * ends) + waves;
}
