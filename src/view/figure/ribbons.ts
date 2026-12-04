import type { V3 } from "./field";
import type { HeadPlan } from "./headplan";

/**
 * Hanging hair (long, waves, bob) as ribbons cut from one smooth surface.
 *
 * Each side of the part gets one hair surface: a row of guide columns, each
 * running from a root on the part (or, behind, the crown) over the dome of the
 * head to its own place round the widest part of the skull, then falling. A
 * column falls straight down under its own weight and is pushed out of whatever
 * is under it (ear, earring, jaw, shoulder, chest), sliding off a shoulder
 * forward or back, so long hair falls straight from the widest part of the head
 * while a bob is drawn in to the nape.
 * The columns are smoothed along and across, so the surface has no kinks, and
 * waves are laid on the surface as a whole, so neighbouring locks wave together.
 *
 * Every lock is a strip of this surface (a lens in section, bowed exactly as the
 * surface is), lifted off it by its layer. Because every lock samples the same
 * smooth surface, neighbours never cross or tear apart, and the strand lines
 * drawn along them run parallel to the lock at even spacing: the across
 * coordinate is the lock's own width, the along coordinate its arc length.
 *
 * All in head space: origin at the top of the neck, y up, the face along +z.
 */

type Vec = [number, number, number];
export type Obstacle = (x: number, y: number, z: number) => number;

/** A lock already swept into rings: `sides` points per ring, root ring first. */
export type Ribbon = {
  pos: Vec[];
  nrm: Vec[];
  tan: Vec[];
  /** Across the lock in metres, then the cos and sin of the ring angle, per point. */
  x: number[];
  c: number[];
  s: number[];
  /**
   * Where each point lies round the hair, per point: 0 at the middle of the back, rising to 1 at the
   * face on the left side (+x) and falling to -1 on the right. The two sides meet at 0, so it runs
   * on smoothly across the seam behind, and it separates hair that goes forward over a shoulder from
   * hair beside it that goes down the back (see hairrig.ts).
   */
  col: number[];
  rings: number;
  sides: number;
};

export type RibbonLock = {
  /** The middle of the lock along its top, root first (for the solid hair stamped under it). */
  points: Vec[];
  normals: Vec[];
  width: number;
  layer: number;
  taper: number;
  under: number;
  soft: number;
  ribbon: Ribbon;
  /** Where (in `Ribbon.col`, unsigned) the hair going forward over the shoulder parts from the hair going down the back. */
  split: number;
};

export type RibbonContext = {
  style: "long" | "waves" | "bob";
  feminine: boolean;
  head: HeadPlan;
  /** The skull, the smooth dome bridged over it, and the ears: what the hair lies on. Negative inside. */
  scalp: Obstacle;
  /** The neck, shoulders and clothes. Negative inside. */
  body: Obstacle;
  /** A root on the part, from its front (0) back to the crown (1), on side `s`. */
  partAt: (t: number, s: number) => Vec;
  centre: V3;
  rnd: () => number;
};

const add = (a: V3, b: V3, s = 1): Vec => [a[0] + b[0] * s, a[1] + b[1] * s, a[2] + b[2] * s];
const sub = (a: V3, b: V3): Vec => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const dot = (a: V3, b: V3): number => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a: V3, b: V3): Vec => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const len = (a: V3): number => Math.hypot(a[0], a[1], a[2]);
const norm = (a: V3): Vec => {
  const l = len(a) || 1;
  return [a[0] / l, a[1] / l, a[2] / l];
};
const mix = (a: V3, b: V3, t: number): Vec => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
const clamp = (x: number, lo = 0, hi = 1): number => Math.min(hi, Math.max(lo, x));
const smooth = (lo: number, hi: number, x: number): number => {
  const t = clamp((x - lo) / (hi - lo));
  return t * t * (3 - 2 * t);
};

/** Ring spacing along the surface, in metres. */
const STEP = 0.0025;
/** Guide columns per side. */
const COLUMNS = 44;
/** Height step of a column as it falls. */
const FALL_STEP = 0.003;
/** The axis the falling columns are measured round. */
const AXIS_Z = -0.014;

type Surface = { P: Vec[][]; N: Vec[][]; rings: number; /** Where the columns going forward over the chest give way to those going down the back. */ split: number; s: 1 | -1 };

export function hangingLocks(ctx: RibbonContext): RibbonLock[] {
  const { style, head } = ctx;
  const bob = style === "bob";
  const wavy = style === "waves";
  const fem = ctx.feminine;
  const out: RibbonLock[] = [];
  // (A bob is cut the same on both sides: one set of random numbers serves both, so its hem and
  // layers mirror and neither side shows a ragged hem or a lump the other lacks.)
  const pool = Array.from({ length: 400 }, () => ctx.rnd());
  for (const s of [1, -1] as const) {
    let drawn = 0;
    const rnd = bob ? () => pool[drawn++ % pool.length] : ctx.rnd;
    const surface = buildSurface(ctx, s);
    const lay = (lock: LockSpec) => {
      const made = cutLock(surface, lock);
      if (made) out.push({ ...made, split: 1 - Math.min(COLUMNS - 1, surface.split) / (COLUMNS - 1) });
    };
    const M = COLUMNS - 1;
    // How the hem runs round the head (as a height), by where a lock lies round it (0 at the face, 1 behind).
    const hem = (v: number): number => {
      // (A bob reaches the jaw all round, a little longer at the front: a soft A-line.)
      // (Graduated: shorter behind, so the back rounds in under the skull to a short nape.)
      if (bob) return bobHem(v);
      // (A man's long hair is cut to the shoulder, longer behind.)
      // (Above the shoulder at the side, so it never folds over the shoulder into a gap behind the jaw.)
      if (!fem) return -0.012 - 0.04 * smooth(0.5, 1, v) + 0.012 * smooth(0.25, 0.0, v);
      // Long hair: a soft V behind, and the front a little shorter, cut in layers.
      return -0.215 - 0.05 * smooth(0.3, 1, v) + 0.03 * smooth(0.25, 0.0, v);
    };
    if (fem && !bob) {
      // A backing layer under everything: a few very broad, slightly darker sheets that keep their
      // share of the columns however far apart they spread, ending a little above the hem. Wherever the
      // locks over them part low on the fall, hair shows between them, never the background, so at a
      // distance long hair is one soft mass with the lock ends only at its hem.
      // (Never across the parting over the shoulder: a sheet spanning columns that go forward and back
      // was stretched over the shoulder as loose strands. So the front and back are filled apart.)
      const split = Math.min(M, surface.split);
      const parts: [number, number, number][] = split < M - 1 ? [[0, split - 2.2, 2], [split + 2.2, M, 4]] : [[0, M, 6]];
      for (const [a, b, n] of parts) for (let i = 0; i < n; i++) {
        if (b - a < 2) continue;
        const piece = (b - a) / n;
        const v = (a + piece * (i + 0.5)) / M;
        lay({
          column: v * M,
          half: 0.03,
          span: Math.min(piece * 0.9, Math.min(v * M - a, b - v * M)),
          // (These make the hem: a few broad lobes, each rounding off at its corners and fading softly,
          // so from across a room the fall ends in one gently uneven edge, never a fringe of lock ends.)
          endY: hem(v) - 0.004,
          cut: hem,
          off: -0.0004,
          layer: 0.0,
          flat: 0.08,
          taper: 0.9,
          tipLen: 0.03,
          point: 1.0,
          tipMin: 0.8,
          round: 0.012,
          relief: 0.1,
          soft: 0.6,
          under: 0,
          seed: rnd(),
        });
      }
    }
    if (bob) {
      // Under a bob, one continuous sheet round the whole side, cut on the hem: so the hem is one
      // unbroken bevelled line, never a row of separate lock ends at slightly different depths (which
      // showed as teeth along the front corners).
      for (const [a, b] of [[0, M * 0.62], [M * 0.38, M]] as const) {
        const mid = (a + b) / 2;
        lay({ column: mid, half: 0.03, span: (b - a) / 2, endY: bobHem(mid / M), cut: bobHem, off: 0.0002 + (a > 0 ? 0.0006 : 0), layer: 0.1, flat: 0.06, taper: 0.97, tipLen: 0.004, point: 0.6, tipMin: 0.98, relief: 0.08, soft: 0, under: 0, seed: rnd() });
      }
    }
    // The under layer: broad locks, edge to edge with plenty of overlap.
    // (A man's long hair: fewer, broader locks, so it reads as chunky pointed locks, never strings.)
    const nUnder = bob ? 13 : fem ? 11 : 13;
    for (let i = 0; i < nUnder; i++) {
      const v = (i + 0.35) / (nUnder - 0.3);
      const w = bob ? 0.017 : fem ? 0.024 : 0.033;
      lay({
        column: clamp(v) * M,
        half: w * (0.92 + 0.16 * rnd()),
        // (A man's locks are each their own length, varying gently from one to the next round the head,
        // so their ends overlap unevenly but never jump from long to short like torn paper.)
        // (A bob's hem is one continuous bevelled line round the head: no lock is cut to a length of its own,
        // and its locks end just above the sheet under them, which makes the hem.)
        // (A woman's end a little above the hem too: the broad sheets under them make its edge.)
        endY: hem(v) - (bob || fem ? -0.004 : 0.006) - (bob ? 0 : fem ? rnd() * 0.006 : 0.012 * Math.sin(i * 1.9 + 0.7) + (rnd() - 0.5) * 0.012),
        cut: bob ? bobHem : undefined,
        // (Alternate locks lie at two depths, so neighbours overlap like tiles and their edges read.)
        off: 0.0004 + (bob ? 0.0012 : 0.0008) * (i % 2),
        layer: 0.15 + 0.1 * (i % 2),
        // (Flat, so the layer over it clears it everywhere: where the two met at a shallow angle
        // their strand lines interleaved in a dotted moire.)
        flat: bob ? 0.2 : 0.12,
        // (A bob's locks end round and blunt, tucked under, never in pointed teeth.)
        taper: bob ? 0.93 : fem ? 0.74 : 0.8,
        // (Long hair keeps its full width to within a few centimetres of the end, so the fall reads
        // as one soft mass with a slightly uneven hem, never a fringe of long pointed strings.)
        // (A bob's ends thin over their last centimetre or two, in thickness and alpha, so neighbouring ends merge into one edge.)
        // (A bob's ends stay nearly full width, rounded only at their corners, and fade over their last
        // centimetre: thinned to 40% they showed as a torn fringe of sticks from behind.)
        // (A man's locks taper to about a third of their width over their last 3 cm and fade softly
        // there, curving out off the hair under them: cut broad with rounded corners they read as torn
        // cardboard flaps, drawn to hard points as a saw-tooth.)
        tipLen: bob ? 0.012 : fem ? 0.035 : 0.032,
        point: bob ? 0.6 : fem ? 1.0 : 0.9,
        flickOut: bob || fem ? 0 : 0.006,
        // (A woman's long locks end broad, so the hem is one gently uneven edge, not a fringe of strings.)
        tipMin: bob ? 0.94 : fem ? 0.7 : 0.32,
        relief: bob ? 0.3 : fem ? 0.2 : 0.36,
        // (A bob's ends are opaque to the cut: faded, the hashed alpha broke the hem into a row of teeth.)
        soft: bob ? 0 : fem ? 0.18 : 0.35,
        under: 0,
        seed: rnd(),
      });
    }
    // The outer layer, laid over the joins of the one under it, each cut a little shorter so the
    // layers show at the hem.
    // (A man's outer layer is a few broad clumps, each wide at the root and drawn to its own point.)
    const nOuter = bob ? 12 : fem ? 10 : 7;
    for (let i = 0; i < nOuter; i++) {
      const v = (i + 0.85) / (nOuter + 0.1);
      const front = smooth(0.25, 0.0, v);
      // (A man's long hair falls as separate pointed locks: narrower, each its own length.)
      const w = bob ? 0.016 : fem ? 0.021 : 0.037;
      // (On a bob every other lock of the outer layer is cut a good step shorter, so its edge shows as layers.)
      // (A man's outer locks are cut about as long as those under them, each its own length, so no tier line shows halfway down.)
      // (On a bob, each a little shorter by its own small amount: a step on every other lock showed its ends as scales.)
      // (A woman's end well above the hem, over the hair under them, so at a distance their ends never
      // show as a scalloped fringe along the hem.)
      const shorter = bob ? 0.009 : fem ? 0.03 + rnd() * 0.015 + front * 0.03 : 0.004 + 0.016 * Math.sin(i * 2.3 + 1.1) + rnd() * 0.012 + front * 0.01;
      lay({
        column: clamp(v) * M,
        half: w * (0.9 + 0.2 * rnd()),
        endY: hem(v) + shorter,
        cut: bob ? bobHem : undefined,
        // (Toward the face the outer layer stands further off the layer under it, which lies close on the
        // cheek: so the hair in front of the ear has depth, and hides it from three-quarter as well.)
        // (A woman's outer layer lies close over the one under it: standing further off, the edge of each
        // outer lock showed in close profile as a ridge and a dark groove curving down past the temple.)
        off: (bob ? 0.0044 : fem ? 0.0036 : 0.0056) + (bob ? 0.001 : 0.0008) * (i % 2),
        offLow: bob || !fem ? 0 : 0.0035 * (1 - smooth(0.2, 0.4, v)),
        layer: 0.62 + 0.25 * (i % 2),
        // (A man's outer locks are rounder, so each reads as its own glossy lock with a groove beside it.)
        flat: bob ? 0.2 : fem ? 0.22 : 0.38,
        taper: bob ? 0.92 : fem ? 0.55 : 0.7,
        tipLen: bob ? 0.012 : fem ? 0.045 : 0.032,
        point: bob ? 0.6 : fem ? 1.2 : 0.9,
        tipMin: bob ? 0.94 : fem ? 0.62 : 0.32,
        // (A man's outer locks flick out at their ends, each at its own length, so they read as separate glossy locks.)
        flickOut: bob || fem ? 0 : 0.012,
        relief: bob ? 0.3 : fem ? 0.28 : 0.75,
        soft: bob ? 0 : fem ? 0.2 : 0.35,
        under: 0,
        seed: rnd(),
      });
    }
    if (!bob) {
      // Face-framing pieces: narrower locks at the very front, cut to the cheekbone, the jaw and
      // the collarbone, each tapering to its own soft point, so the front reads as separate locks.
      // (A man's are a fringe of five, cut from the cheekbone down to the jaw, so the front falls in
      // separate pointed locks from the part over the temple and out past the cheekbone.)
      const ends = fem ? [0.06, 0.0, -0.12] : [0.085, 0.06, 0.04, 0.02, 0.005];
      for (let k = 0; k < ends.length; k++) {
        lay({
          column: (fem ? 0.012 + 0.03 * k : 0.01 + 0.022 * k) * M + 1.2,
          half: (fem ? (wavy ? 0.02 : 0.016) : 0.015) + 0.002 * k,
          endY: ends[k] + rnd() * 0.012,
          // (Close over the hair under them, so they never stand off it as loose strings.)
          off: fem ? 0.0048 - 0.0005 * k : 0.0082 - 0.0008 * k,
          layer: 0.97 - 0.1 * k,
          flat: 0.24,
          taper: fem ? 0.45 : 0.55,
          // (A man's taper and fade like his other locks, flicking out off the hair under them.)
          tipLen: fem ? 0.04 : 0.03,
          point: fem ? 1.2 : 0.9,
          // (A woman's end broad too, so at a distance no long pointed string hangs down the front.)
          tipMin: fem ? 0.4 : 0.3,
          flickOut: fem ? 0 : 0.01,
          soft: fem ? 0.4 : 0.35,
          under: 0,
          seed: rnd(),
        });
      }
    }
    if (bob) {
      // The layers of a bob: two tiers of shorter locks over the crown and sides, each ending above
      // the one under it in a rounded, turned-under end, so the cut shows its layers from the side
      // and behind (stacked toward the nape), not one shell.
      for (const tier of [1]) {
        // (Many broad locks, overlapping well, ending full width: the layer's edge is one soft line, not a row of separate notched ends.)
        const n = 12;
        for (let i = 0; i < n; i++) {
          const v = (i + (tier ? 0.9 : 0.4)) / n;
          lay({
            column: clamp(v) * M,
            half: 0.022 * (0.95 + 0.1 * rnd()),
            // (Cut on one continuous line following the hem a few centimetres above it, so the layer
            // reads as one soft step round the head, never a row of ends at lengths of their own like scales.)
            endY: bobHem(v) + BOB_TIER,
            cut: (u) => bobHem(u) + BOB_TIER,
            // (Standing a little further off the hair under it and rolling in at its end, so the layer's
            // edge shows as a soft rounded step all round, as a layered bob's does.)
            off: tier ? 0.011 : 0.0075,
            flickOut: -0.0075,
            layer: tier ? 0.98 : 0.9,
            flat: 0.22,
            relief: 0.3,
            taper: 0.86,
            tipLen: 0.015,
            point: 0.8,
            tipMin: 0.85,
            soft: 0.6,
            under: 0,
            seed: rnd(),
          });
        }
      }
    }
    void wavy;
  }
  void head;
  return out;
}

/** The height a bob is cut to round the head (0 at the face, 1 behind): to the jaw at the sides, a
 * little longer at the front, and graduated up behind, shortest at the middle of the nape, so from
 * behind its hem is a convex curve and in profile it rounds in under the skull. */
// (A gentle graduation: from the jaw at the sides it rises smoothly across the back, about 2 cm at the
// middle of the nape, with no corner where the side meets the back: a steeper rise showed as a step
// in back three-quarter view.)
// (At the very front it rounds up over the last few columns, so the front corner of the hem is a soft
// bevel under the jaw, never a sharp point cut on a diagonal.)
/** How far above the hem a bob's layer tier is cut. */
const BOB_TIER = 0.036;
const bobHem = (v: number): number => {
  const back = smooth(0.1, 1.0, v);
  const corner = 1 - smooth(0.0, 0.24, v);
  return 0.006 + 0.028 * back * back * (3 - 2 * back) + 0.014 * corner * corner;
};

type LockSpec = {
  /** Which guide column the lock's middle follows (fractional). */
  column: number;
  /** Half the width at its widest, in metres. */
  half: number;
  endY: number;
  /** How far it lies off the surface, in metres. */
  off: number;
  /** How much further off it stands below the temple (rising smoothly from above it), in metres. */
  offLow?: number;
  layer: number;
  flat: number;
  taper: number;
  point: number;
  soft: number;
  under: number;
  seed: number;
  /** If set, the lock keeps its full width until this far (in metres) from its end, whatever its length. */
  tipLen?: number;
  /** The narrowest the tip draws in to, as a share of the full width (the alpha softens the rest). */
  tipMin?: number;
  /** How much of its own roundness the lock shows in its shading, over the hair surface's. */
  relief?: number;
  /** If set, the cut runs on round the head with this hem (by column, 0 at the face, 1 behind): each
   * point across the lock ends at `endY` plus the hem's rise from the lock's middle, so a sloping hem
   * is one continuous line, never a stair of level cuts. */
  cut?: (v: number) => number;
  /** If set, the corners of the lock's end are cut back by this much (in metres, at the edges), so the
   * end is a rounded arc across the lock, never a square cut or a point. */
  round?: number;
  /** If set, the lock's end curls out off the hair under it by this much at its tip, in metres. */
  flickOut?: number;
  /** If set, the lock spans this many guide columns either side of its middle all the way down,
   * however far they spread apart, instead of a fixed width in metres. */
  span?: number;
};

/** One side's hair surface: guide columns, smoothed, waved, with their normals. */
function buildSurface(ctx: RibbonContext, s: 1 | -1): Surface {
  const { style, scalp, body, partAt, centre } = ctx;
  const bob = style === "bob";
  const wavy = style === "waves";
  const fem = ctx.feminine;
  // (The body and clothes are measured standing with the arms out; lowered to the sides in a pose the
  // shoulders and the cloth over them rise and swell by a centimetre or more. So below the neck the hair
  // keeps that much further off them, or in profile it passed into the shoulder of a top.)
  const obstacle: Obstacle = (x, y, z) => (y < 0.075 ? Math.min(scalp(x, y, z), body(x, y, z) - 0.016 * smooth(0.03, -0.05, y)) : scalp(x, y, z));
  /** How far out along `dir` from `from` the obstacle ends, searched from `start` inward. */
  const exit = (from: V3, dir: V3, start: number, stride: number): number => {
    let r = start;
    let p = add(from, dir, r);
    // (A start that is already inside the head gives no bracket: search from well outside instead.)
    if (obstacle(p[0], p[1], p[2]) < 0) {
      r = 0.16;
      p = add(from, dir, r);
    }
    let guard = 0;
    while (obstacle(p[0], p[1], p[2]) > 0 && r > 0 && guard++ < 200) {
      r -= stride;
      p = add(from, dir, r);
    }
    if (r <= 0) return 0;
    let lo = r, hi = r + stride;
    for (let k = 0; k < 9; k++) {
      const mid = (lo + hi) / 2;
      const q = add(from, dir, mid);
      if (obstacle(q[0], q[1], q[2]) < 0) lo = mid;
      else hi = mid;
    }
    return lo;
  };
  // How much the hair stands off the head: a little at the roots, fuller once it leaves them.
  // (Enough that the hair has body at the crown and temples and stands off the head as a mass,
  // not a thin shell combed tight on the skull.)
  // (A man's shorter hanging hair lies closer to the head, so it tapers with the skull instead of standing out as a helmet.)
  // (But lifted a little at the part, so the crown is not flat-topped in profile.)
  const crownLift = bob ? 0.0042 : !fem ? (wavy ? 0.026 : 0.027) : wavy ? 0.015 : 0.013;
  const sideLift = bob ? 0.007 : !fem ? (wavy ? 0.017 : 0.015) : wavy ? 0.022 : 0.019;
  const bottom = bob ? -0.02 : -0.33;
  const splitAz = fem && !bob ? 1.85 : 1.5;
  const columns: Vec[][] = [];
  const azimuths: number[] = [];
  for (let m = 0; m < COLUMNS; m++) {
    const v = m / (COLUMNS - 1);
    const root = partAt(clamp(v * 1.3), s);
    // (The front columns come down beside the cheekbone, in front of the ear, so the ears are covered.)
    // (Past the middle of the back by a little, so the two sides overlap there and no gap opens down the nape.)
    // (A man's long hair is swept back off the face from the part: its front columns land behind the
    // temple, so it frames the face beside the cheekbones instead of hanging over them as a curtain.)
    // (A man's long hair comes down from a centre part over the corners of the forehead and the
    // temples, as a fringe of locks framing the face, then clears the cheekbones.)
    // (A man's bob lands further back too: his wider cheeks and jaw were walled in by its front as a
    // rectangular window.)
    const around0 = fem ? 0.8 : bob ? 0.9 : 0.82;
    const around = around0 + (Math.PI + 0.06 - around0) * v;
    const front = 1 - smooth(0.0, 0.25, v);
    const landY = 0.15 - 0.025 * v - (bob ? 0.012 : 0.028) * front;
    const dLand = norm([s * Math.sin(around), (landY - centre[1]) / 0.085, Math.cos(around)]);
    const dRoot = norm(sub(root, centre));
    const pts: Vec[] = [];
    // Over the dome, from the part to where the column lands.
    let travel = 0;
    let prev: Vec | null = null;
    let prevR = 0;
    const N = 48;
    for (let k = 0; k <= N; k++) {
      const u = k / N;
      // (The columns nearest the face dip down over the corners of the forehead on their way,
      // so the hair sweeps from the part across the hairline rather than standing back from it.)
      const dip = Math.sin(Math.PI * u) * front * (bob ? 0.05 : 0.045);
      const d = norm(add(mix(dRoot, dLand, u), [0, -0.7, 0.7], dip));
      // (Searched inward from just outside where the last point along the column met the head, not
      // from far out each time: the path over the dome is smooth, so this saves most of the search.)
      const r = exit(centre, d, prevR > 0 ? Math.min(0.16, prevR + 0.012) : 0.16, 0.004);
      prevR = r;
      const bare = add(centre, d, r);
      if (prev) travel += len(sub(bare, prev));
      prev = bare;
      // (Rising from the part: the hair has lift at its roots.)
      // (The columns nearest the face lie closer over the corner of the forehead, so no roll stands out at the temple.)
      // (Swelling to the side lift as it nears where it lands, so the dome and the fall are one
      // continuous surface: a step between the two showed as a shelf round the back of the head.)
      const full = crownLift + (sideLift - crownLift) * smooth(0.2, landY, bare[1]);
      // (A man's hair rises quickly from the part, so it has lift there, as in the reference.)
      // (Quicker still and higher, so the part is raised and the two sides arc away from it.)
      const lift = 0.0009 + (full - 0.0009) * smooth(0, fem || bob ? 0.03 : 0.011, travel) * (1 - 0.35 * front * smooth(0.11, 0.15, bare[1]));
      pts.push(add(bare, d, lift));
    }
    // Then falling. Hair falls straight down under its own weight from where it leaves the head,
    // and drapes over whatever is under it: pushed out of the ear, jaw or shoulder, and sliding off
    // a shoulder forward or back (whichever way it was going), so long hair never lies out along the
    // shoulder like a wing, and in front it falls straight down the chest.
    const last = pts[pts.length - 1];
    const azimuth0 = Math.atan2(s * last[0], last[2] - AXIS_Z);
    // (A woman's long hair at the side goes forward over the shoulder, parting behind it, so in profile
    // the side of the neck is covered by hair falling over the front of the shoulder, not a slot between two falls.)
    const way = azimuth0 < splitAz ? 1 : -1;
    // A bob is drawn in under the back of the skull to the nape (only behind: at the sides and front
    // it falls straight to the jaw and frames the face), and its hem curls under toward the neck.
    // (Not over the ear at the side: pulled in there the hair draped over the pinna as a lump.)
    // (Drawn in more, and from further round, so from behind the bob narrows to the nape instead of hanging as a box.)
    const nape = bob ? 1.9 * smooth(0.45, 1, v) : 0;
    const hemY = bobHem(v);
    let p: Vec = [...last] as Vec;
    // (At the sides a bob falls straight past the ear and only eases back in slowly below it, so its
    // sides frame the face in one clean fall instead of following the head back in under the ear.)
    const held = bob ? 1 - smooth(0.45, 0.7, v) : 0;
    let reach = Math.hypot(p[0], p[2] - AXIS_Z);
    let wideX = s * p[0];
    // (Behind, away from the shoulder, the hair falls from the back of the head and lies down the back:
    // it neither drifts back nor spreads out behind, or in profile it stood 8 to 12 cm off the shoulder
    // blades as a stiff lobe with daylight under it.)
    const downBack = way < 0 ? smooth(splitAz + 0.2, splitAz + 0.7, azimuth0) : 0;
    for (let k = 0; k < 160 && p[1] > bottom; k++) {
      const radial = norm([p[0], 0, p[2] - AXIS_Z]);
      // (Long hair spreads a little as it falls, so it hangs as a full shape, not strings down the cheeks;
      // a man's shorter long hair flares out more, so its ends clear the cheekbones.)
      const spread = (1 - (fem ? 0.75 : 0.4) * downBack) * (bob ? 0 : (!fem ? 0.1 : wavy ? 0.12 : 0.09) * smooth(0.12, 0.07, p[1]) * (1 - (fem ? 1 : 0.3) * front * smooth(0.12, 0.08, p[1]) * smooth(0.0, 0.04, p[1])));
      // (Below the jaw the front drifts a little forward and the back a little back, so the hair parts over the shoulder.)
      // (The hair right over the shoulder starts to part from below the jaw, so it falls either side
      // of the shoulder in a gentle slope instead of landing on top of it and rolling over it.)
      const overShoulder = smooth(1.2, 0.2, Math.abs(azimuth0 - splitAz));
      // (Going back, it drifts only while the shoulder is under it: once clear of the shoulder it falls
      // straight, or it went on drifting back all the way down and hung well off the back.)
      const clearBehind = way < 0 && p[1] < 0.0 ? smooth(0.045, 0.02, obstacle(p[0], p[1], p[2])) : 1;
      const drift = bob || !fem ? 0 : (1 - downBack) * clearBehind * (0.18 * smooth(-0.02, -0.07, p[1]) + 0.32 * overShoulder * smooth(0.0, -0.06, p[1]));
      // (The hair nearest the face is drawn in a little beside the cheek as it falls, so it covers the ear.)
      // (Strongly enough that it lies on the cheek in front of the ear: seen from a little to one side,
      // a gap between the cheek and the hair showed the far ear.)
      // (A woman's hair eases from lying on the cheek to standing over the ear across a broad band of
      // columns, so in profile there is no ridge and dark groove where the two meet over the temple.)
      const near = fem && !bob ? 1 - smooth(0.0, 0.45, v) : front;
      const lift = (bob ? sideLift : sideLift + (sideLift * 0.45 + 0.003 - sideLift) * smooth(0.06, 0.01, p[1])) * (1 - 0.78 * (fem && !bob ? Math.max(front, 0.7 * near) : front) * smooth(0.125, 0.095, p[1]));
      // (A man's hair is drawn in only while there is air between it and the head: once it lies on the
      // side of the head it is drawn in no further, or it slid on round the jaw and hung across the
      // cheek as a curtain. Drawn in firmly over the ear, so the fall itself hides the ear from the front.)
      const gap = fem || bob ? 1 : obstacle(p[0], p[1], p[2]);
      const hug = (bob ? (fem ? 0.7 : 0.85) : fem ? 0.7 : 1.4) * (1 - smooth(0.0, 0.25, v)) * smooth(0.15, 0.115, p[1]) * smooth(0.03, 0.055, p[1]) * smooth(0.006, 0.014, gap);
      // (Only beside the ear and cheekbone: lower down, beside a narrow jaw, it slid round onto the front of the face.)
      const curl = bob ? 0.0016 * smooth(hemY + 0.05, hemY, p[1]) * (1 + 0.5 * smooth(0.0, 0.3, v)) : 0;
      // (A man's hair spreads out to the side and back, never forward: spread out along its own radius,
      // the front of it hung forward of the cheek as a curtain in profile. Below the cheekbone the
      // front sweeps back and out, so it clears the cheek and the eyes.)
      const outward: Vec = fem || bob ? radial : norm(mix(radial, [s, 0, -0.35], front));
      // (From the cheekbone down, out as well as back, so the edge beside the face runs on a diagonal
      // from the temple out toward the jaw, never a straight vertical curtain edge down the cheek.)
      // (Only below the ear lobe: higher, it opened the hair over the ear and showed it from the front.)
      // (Twice as strong, from just under the cheekbone: so from the front the edge of each curtain
      // arcs out away from the cheek, as face_ref_m's does, instead of running down the cheek contour.)
      const sweep = fem || bob ? 0 : 2.0 * front * smooth(0.095, 0.02, p[1]);
      // (And its ends flick out a little, as cut hair at the shoulder does.)
      const flick = fem || bob ? 0 : 0.3 * smooth(0.02, -0.05, p[1]);
      let q: Vec = add(add(add([p[0] - s * hug * FALL_STEP, p[1] - FALL_STEP, p[2]], outward, (spread + flick - nape) * FALL_STEP), radial, -curl), [0.45 * s * sweep, 0, way * drift - 0.85 * sweep], FALL_STEP);
      // Off the head it lies a little closer over the body than it stands off the skull.
      // (Beside the cheek it lies close: it stands off the skull, not off the face.)
      // (Eased in over a few centimetres, never a step, which would show as a ridge round the hair.)
      for (let it = 0; it < 3; it++) {
        const d = obstacle(q[0], q[1], q[2]);
        if (d >= lift) break;
        const g = gradient(obstacle, q);
        q = add(q, g, lift - d);
        // Sliding off: a push up (onto a shoulder) is turned into a slide forward or back along it.
        // (Not on a man's hair cut about the shoulder: it only rests on the top of the shoulder, and
        // neighbouring columns sliding off different ways tore its side into crossing locks.)
        if (g[1] > 0.3 && (fem || bob)) {
          const slideT = norm(sub([0, 0, way], scaleV(g, way * g[2])));
          // (Never more than about a step at a time: a larger shove zigzagged the path into stair-stepped ridges.)
          q = add(q, slideT, Math.min((lift - d) * 1.8 + FALL_STEP * g[1], 1.4 * FALL_STEP));
        }
      }
      if (held > 0) {
        // (Nor does it slide round a narrowing jaw toward the chin: from the front the sides of a bob
        // fall straight, never tucking in to a V under the face.)
        // (Only below the ear lobe, so the hair beside the ear still lies in on the cheek and hides it.)
        if (p[1] < 0.055) {
          if (s * q[0] < wideX - 0.0001) q[0] += s * held * (wideX - 0.0001 - s * q[0]);
          wideX = Math.max(wideX - 0.0001, s * q[0]);
        } else wideX = s * q[0];
        const r = Math.hypot(q[0], q[2] - AXIS_Z);
        const keep = reach - 0.12 * FALL_STEP;
        if (r < keep) {
          const t = held * (keep - r) / Math.max(r, 1e-4);
          q = [q[0] * (1 + t), q[1], AXIS_Z + (q[2] - AXIS_Z) * (1 + t)];
        }
        reach = Math.max(keep, Math.hypot(q[0], q[2] - AXIS_Z));
      }
      p = q;
      pts.push(p);
    }
    columns.push(pts);
    azimuths.push(azimuth0);
  }
  // Every column resampled to rings evenly spaced along it.
  const rows = columns.map((pts) => resample(pts, STEP));
  const rings = Math.min(...rows.map((r) => r.length));
  const P: Vec[][] = rows.map((r) => r.slice(0, rings));
  // Smoothed along (the first rings stay on the part) and across.
  for (let pass = 0; pass < 12; pass++) {
    for (const col of P) {
      const was = col.map((p) => [...p] as Vec);
      for (let i = 2; i < rings - 1; i++) col[i] = add(scaleV(was[i], 0.5), add(was[i - 1], was[i + 1]), 0.25);
    }
  }
  for (let pass = 0; pass < 6; pass++) {
    const was = P.map((col) => col.map((p) => [...p] as Vec));
    for (let m = 1; m < COLUMNS - 1; m++) for (let i = 1; i < rings; i++) P[m][i] = add(scaleV(was[m][i], 0.5), add(was[m - 1][i], was[m + 1][i]), 0.25);
  }
  // Nothing sinks into the head or body after smoothing.
  for (const col of P) {
    for (let i = 1; i < rings; i++) {
      const p = col[i];
      const d = obstacle(p[0], p[1], p[2]);
      if (d < 0.0012) {
        const g = gradient(obstacle, p);
        col[i] = add(p, g, 0.0012 - d);
      }
    }
  }
  // A bob's hem turns under: over its last few centimetres the hair rolls in toward the neck, more
  // the nearer the hem, so the edge reads as a soft rounded bevel from every side, curving in a little
  // under the jaw at the front, never a flat cut.
  // (Lit as the surface was before it rolled in, more so nearer the hem: lit as it turns, the whole lower
  // half of the bob went a flat dark band from behind.)
  const N0 = bob ? normals(P, rings) : null;
  const rolled: number[][] = [];
  if (bob) {
    for (let m = 0; m < COLUMNS; m++) {
      rolled.push(new Array(rings).fill(0));
      const v = m / (COLUMNS - 1);
      const hemY = bobHem(v);
      // (No forward sweep at the front: pushed forward round the jaw, the front ends flicked out into
      // small points beside the chin.)
      for (let i = 1; i < rings; i++) {
        const p = P[m][i];
        // (From well above the hem, so the whole lower third of the bob rounds in, its widest about the
        // cheekbone: rolled in over only the last few centimetres it hung straight and read flared.)
        // (Never from above the ear lobe: rolled in there, the side showed the ear from the front.)
        const t = smooth(Math.min(hemY + 0.075, 0.062), hemY - 0.004, p[1]);
        if (t <= 0) continue;
        rolled[m][i] = t;
        const radial = norm([p[0], 0, p[2] - AXIS_Z]);
        // (Less at the very front, where rolled in further it reached into the jaw on a small head.)
        // (Behind, a little less and over the last centimetres only, so from behind the bob tapers to the
        // nape rather than rolling under into a mushroom with a flat dark ring for a hem.)
        let q = add(p, radial, -0.016 * Math.pow(t, 1.8) * (0.35 + 0.65 * smooth(0.04, 0.3, v)) * (1 - 0.3 * smooth(0.6, 1, v)));
        // (Never into the jaw or neck: rolled in, it rests on them.)
        const d = obstacle(q[0], q[1], q[2]);
        if (d < 0.003) q = add(q, gradient(obstacle, q), 0.003 - d);
        P[m][i] = q;
      }
    }
  }
  // Waves, laid on the surface as a whole: neighbouring locks wave together, so none tears from the next.
  // (A man's shorter hair waves less: a full wave on it parts the locks over the ear.)
  const amp = (wavy ? 0.014 : bob ? 0 : 0.0095) * (fem ? 1 : 0.6);
  if (amp > 0) {
    // (Long hair waves only gently, on a long period: a closer wave read as crimped from across a room.)
    const period = wavy ? 0.085 : 0.115;
    for (let m = 0; m < COLUMNS; m++) {
      const v = m / (COLUMNS - 1);
      // (The phase drifts slowly round the head, so the waves run as separate locks, not level ripples.)
      // (The two sides come to the same phase at the middle of the back, where they meet: waving
      // apart there, they opened a see-through slot down the seam below the crown.)
      const seam = smooth(0.72, 1, v);
      const phase = v * 2.2 + (s > 0 ? 0 : 1.3) * (1 - seam) + 1.1 * Math.sin(v * 8.5 + (s > 0 ? 0.7 : 2.9) * (1 - seam) + 1.8 * seam);
      for (let i = 0; i < rings; i++) {
        const p = P[m][i];
        // (Rising gently from the temple, so the wave runs the whole length, not only below the jaw.)
        const below = 0.135 - p[1];
        if (below <= 0) continue;
        // (Less at the very front, beside the face, where a full wave parted the front locks into strings
        // with the sky between them, seen past the far cheek.)
        const grow = smooth(0, 0.14, below) * (0.45 + 0.55 * smooth(0.04, -0.01, p[2])) * (0.45 + 0.55 * smooth(0.04, 0.22, v));
        // (Where the hair lies close over the shoulder the wave dies down: a wave pushed into the
        // shoulder was shoved back out over its top as a torn flap.)
        const room = p[1] < 0.04 ? obstacle(p[0], p[1], p[2]) : 1;
        const calm = 0.15 + 0.85 * smooth(0.006, 0.04, room);
        const a = (below / period) * Math.PI * 2 + phase;
        // (Round the head and out from it, measured from the upright axis: well defined everywhere,
        // even where the hair parts over the shoulder and neighbouring columns go different ways.)
        const radial = norm([p[0], 0, p[2] - AXIS_Z]);
        const across: Vec = [radial[2] * s, 0, -radial[0] * s];
        // (Less across at the side of the head, where the hair over the ear and jaw would part from its neighbours and show the neck.)
        // (In and out from the head as much as round it, so the wave reads in the outline from every
        // side: round the head alone it showed from behind but not from the front.)
        // (Not across at the seam behind, where the two sides wave across in opposite directions.)
        const side = (0.45 + 0.55 * Math.abs(radial[2])) * (1 - seam);
        P[m][i] = add(add(p, across, Math.cos(a) * amp * grow * side * calm), radial, (0.55 + 0.35 * (1 - Math.abs(radial[2]))) * Math.sin(a) * amp * grow * calm);
      }
    }
  }
  // (Nor after the waves: a wave in toward the head never takes the hair into the cheek or neck.)
  for (const col of P) {
    for (let i = 1; i < rings; i++) {
      const p = col[i];
      const d = obstacle(p[0], p[1], p[2]);
      if (d < 0.002) col[i] = add(p, gradient(obstacle, p), 0.002 - d);
    }
  }
  let split = COLUMNS;
  for (let m = 1; m < COLUMNS; m++) if (azimuths[m - 1] < splitAz && azimuths[m] >= splitAz) split = m - 1 + (splitAz - azimuths[m - 1]) / (azimuths[m] - azimuths[m - 1]);
  const N = normals(P, rings);
  if (N0) for (let m = 0; m < COLUMNS; m++) for (let i = 1; i < rings; i++) if (rolled[m][i] > 0) N[m][i] = norm(mix(N[m][i], N0[m][i], 0.75 * rolled[m][i]));
  if (bob) {
    // (Just under the edge of the layer tier the hair under it turns away from the light, a soft dark
    // band in its shadow, so the layer reads as a step even in black hair.)
    for (let m = 0; m < COLUMNS; m++) {
      const tierY = bobHem(m / (COLUMNS - 1)) + BOB_TIER;
      // (Not beside the face, where the locks lifted along the turned normals could reach the cheek.)
      const away = smooth(0.08, 0.2, m / (COLUMNS - 1));
      if (away <= 0) continue;
      for (let i = 1; i < rings; i++) {
        const p = P[m][i];
        const band = smooth(tierY + 0.002, tierY - 0.003, p[1]) * smooth(tierY - 0.022, tierY - 0.008, p[1]);
        if (band <= 0) continue;
        const radial = norm([p[0], 0, p[2] - AXIS_Z]);
        N[m][i] = norm(mix(N[m][i], add(scaleV(radial, -0.2), [0, -1, 0]), 0.8 * band * away));
      }
    }
  }
  return { P, N, rings, split, s };
}

const scaleV = (a: V3, s: number): Vec => [a[0] * s, a[1] * s, a[2] * s];

function gradient(f: Obstacle, p: V3): Vec {
  const e = 0.0015;
  return norm([f(p[0] + e, p[1], p[2]) - f(p[0] - e, p[1], p[2]), f(p[0], p[1] + e, p[2]) - f(p[0], p[1] - e, p[2]), f(p[0], p[1], p[2] + e) - f(p[0], p[1], p[2] - e)]);
}

/** Outward normals of the surface, from its two directions. */
function normals(P: Vec[][], rings: number): Vec[][] {
  const M = P.length;
  return P.map((col, m) =>
    col.map((p, i) => {
      const along = sub(col[Math.min(rings - 1, i + 1)], col[Math.max(0, i - 1)]);
      const across = sub(P[Math.min(M - 1, m + 1)][i], P[Math.max(0, m - 1)][i]);
      let n = cross(along, across);
      const out: Vec = p[1] > 0.125 ? sub(p, [0, 0.125, AXIS_Z]) : [p[0], 0, p[2] - AXIS_Z];
      if (len(n) < 1e-9) n = out;
      let o = dot(n, out) < 0 ? norm(scaleV(n, -1)) : norm(n);
      // (Near the part both sides turn to the round of the head, which is one smooth field across it,
      // so the two sides meet in one tone, never a step of light and shade along the part.)
      const atPart = 0.85 * (1 - smooth(0.0, 0.05, i * STEP));
      if (atPart > 0) o = norm(mix(o, norm(sub(p, [0, 0.11, AXIS_Z])), atPart));
      // (Where the hem turns under, the surface faces the ground; it is lit as if it faced out a little more, or it goes black.)
      return o[1] < -0.2 ? norm([o[0], -0.2 + (o[1] + 0.2) * 0.3, o[2]]) : o;
    }),
  );
}

/** Points evenly spaced along a polyline. */
function resample(points: Vec[], step: number): Vec[] {
  const out: Vec[] = [points[0]];
  let carry = 0;
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1], b = points[i];
    const l = len(sub(b, a));
    let at = step - carry;
    while (at <= l) {
      out.push(mix(a, b, at / l));
      at += step;
    }
    carry = l - (at - step);
  }
  return out;
}

/** The surface at a fractional column and a fractional ring. */
function sampleAt(S: Surface, m: number, ring: number): { p: Vec; n: Vec } {
  const M = S.P.length;
  const mm = clamp(m, 0, M - 1);
  const m0 = Math.min(M - 2, Math.floor(mm));
  const t = mm - m0;
  const ii = clamp(ring, 0, S.rings - 1);
  const i0 = Math.min(S.rings - 2, Math.floor(ii));
  const u = ii - i0;
  const p = mix(mix(S.P[m0][i0], S.P[m0 + 1][i0], t), mix(S.P[m0][i0 + 1], S.P[m0 + 1][i0 + 1], t), u);
  const n = norm(mix(mix(S.N[m0][i0], S.N[m0 + 1][i0], t), mix(S.N[m0][i0 + 1], S.N[m0 + 1][i0 + 1], t), u));
  return { p, n };
}

const SIDES = 10;
/** Where a lock that straddles the parting over the shoulder ends: above the shoulder, so its end never lies on it as a roll. */
const STRADDLE_END = -0.045;

/** Cut one lock from the surface and sweep it into rings. */
function cutLock(S: Surface, spec0: LockSpec): Omit<RibbonLock, "split"> | null {
  const M = S.P.length;
  // (A long lock that would straddle the parting over the shoulder is moved to whichever side it
  // mostly lies on, so it falls whole in front of or behind the shoulder: cut short across it, its end
  // was stretched over the top of the shoulder as a torn flap.)
  let spec = spec0;
  {
    const reachCols = spec.half / 0.0065 + 0.6;
    const off = spec.column - S.split;
    if (spec.endY < STRADDLE_END - 0.035 && Math.abs(off) < reachCols && S.split < M - 1) {
      spec = { ...spec, column: S.split + (off >= 0 ? 1 : -1) * reachCols * 0.75, half: spec.half * 0.85 };
    }
  }
  // Where each column passes the lock's hem, as a fractional ring: every point across the lock
  // runs down its own column to the same height, so the end is cut level, never slanted into a saw.
  // (Below the jaw the hair over the side of the neck parts, some forward over the chest, the rest down
  // the back: a lock that would straddle the parting ends at the jaw, never stretched across the shoulder.)
  // (Only a lock that reaches well down past the shoulder: hair cut about the shoulder, as a man's long
  // hair is, ends where it is cut, or the side behind the jaw showed a square notch in profile.)
  const straddle = spec.endY < STRADDLE_END - 0.035 && Math.abs(spec.column - S.split) < spec.half / 0.0065 + 0.6;
  const endY = straddle ? Math.max(spec.endY, STRADDLE_END) : spec.endY;
  // (Such a lock, cut short over the shoulder, draws in to a long soft point, so its end never shows as a square notch.)
  const shortened = straddle && !(spec.endY > STRADDLE_END);
  let taper = shortened ? Math.min(spec.taper, 0.4) : spec.taper;
  const point = straddle && !(spec.endY > STRADDLE_END) ? Math.max(spec.point, 1.4) : spec.point;
  const cut = spec.cut;
  const cutMid = cut ? cut(spec.column / (M - 1)) : 0;
  const ends = S.P.map((col, m) => {
    const y = cut ? endY + cut(m / (M - 1)) - cutMid : endY;
    for (let i = 8; i < S.rings; i++) {
      if (col[i][1] < y) return i - 1 + (col[i - 1][1] - y) / Math.max(1e-6, col[i - 1][1] - col[i][1]);
    }
    return S.rings - 1;
  });
  const endAt = (m: number): number => {
    const mm = clamp(m, 0, M - 1);
    const m0 = Math.min(M - 2, Math.floor(mm));
    return ends[m0] + (ends[m0 + 1] - ends[m0]) * (mm - m0);
  };
  const reach = endAt(spec.column);
  const rings = Math.round(reach) + 1;
  if (rings < 8) return null;
  // (A lock cut short over the shoulder keeps its width nearly as long, or its long taper opened a V
  // down the side of the neck, seen in profile as a slot between the front and back hair.)
  if (spec.tipLen) taper = clamp(1 - (shortened ? spec.tipLen * 1.6 : spec.tipLen) / Math.max(reach * STEP, 1e-3), 0.3, 0.97);
  const pos: Vec[] = [], nrm: Vec[] = [], tan: Vec[] = [], xs: number[] = [], cs: number[] = [], ss: number[] = [], col: number[] = [];
  const points: Vec[] = [], normals: Vec[] = [];
  for (let j = 0; j < rings; j++) {
    const v = j / (rings - 1);
    const ring = v * reach;
    const travel = ring * STEP;
    const mid = sampleAt(S, spec.column, ring);
    const t = norm(sub(sampleAt(S, spec.column, ring + 1).p, sampleAt(S, spec.column, ring - 1).p));
    // Column spacing here, so the width is in metres whatever the spread of the columns.
    const gap = Math.max(0.004, len(sub(sampleAt(S, spec.column + 0.5, ring).p, sampleAt(S, spec.column - 0.5, ring).p)));
    // Narrow at the very root on the part, full by a couple of centimetres, drawn to a soft point at the end.
    const rootGrow = 0.55 + 0.45 * smooth(0, 0.025, travel);
    const tipT = (v - taper) / Math.max(1e-3, 1 - taper);
    const tip = tipT <= 0 ? 1 : Math.pow(Math.max(0, 1 - tipT), point) * (1 - 0.2 * tipT * (1 - tipT));
    const half = Math.max(0.00015, spec.half * rootGrow * Math.max(tip, spec.tipMin ?? 0));
    const cols = spec.span ? spec.span * (half / Math.max(spec.half, 1e-6)) : half / gap;
    const h = Math.max(0.0001, Math.min(half, spec.half * 0.7) * spec.flat * smooth(0, 0.02, travel + 0.004));
    const side = norm(cross(t, mid.n));
    // (Every layer rises off the one under it gradually from the part, so over the crown the layers lie
    // as one smooth surface: lifted to full height at the root, the outer locks' edges stood up as a
    // shelf across the crown in profile.)
    const off = spec.off * (0.25 + 0.75 * smooth(0.0, 0.07, travel)) + (spec.flickOut ?? 0) * Math.pow(smooth(Math.max(0, 1 - 0.07 / Math.max(reach * STEP, 0.08)), 1, v), 2);
    points.push(add(mid.p, mid.n, off));
    normals.push(mid.n);
    for (let k = 0; k < SIDES; k++) {
      // (Rings are denser round the edges, so a lock seen edge-on has a rounded side, not a faceted one.)
      const th = (k / SIDES) * Math.PI * 2;
      const a = th - 0.28 * Math.sin(2 * th);
      const c = Math.cos(a), sn = Math.sin(a);
      const m = spec.column + c * cols;
      const at = sampleAt(S, m, v * Math.max(0, endAt(m) - ((spec.round ?? 0) * c * c) / STEP));
      // A lens bowed as the surface is: rounded over the top, flatter underneath.
      const hs = sn > 0 ? h : h * 0.3;
      const p = add(at.p, at.n, off + (spec.offLow ?? 0) * smooth(0.17, 0.125, at.p[1]) + sn * hs);
      // Lit as the smooth hair surface, with a little of the lock's own roundness on top.
      const ownN = norm(add(scaleV(side, c / Math.max(half, 1e-5)), at.n, sn / Math.max(hs, 1e-5)));
      const n = sn >= 0 ? norm(add(at.n, ownN, spec.relief ?? 0.32)) : norm(add(at.n, ownN, 0.08));
      pos.push(p);
      nrm.push(n);
      tan.push(t);
      xs.push(c * half);
      cs.push(c);
      ss.push(sn);
      // (Across the lock by its width in metres at the columns' usual spacing, not by how many columns it
      // spans: where the columns crowd together beside the face a narrow lock spans many, and its two
      // edges were bent by different chains and tore it across.)
      col.push(S.s * (1 - clamp(spec.column + c * Math.min(cols, spec.span ?? half / 0.0065), 0, M - 1) / (M - 1)));
    }
  }
  return {
    points,
    normals,
    width: spec.half,
    layer: spec.layer,
    taper,
    under: spec.under,
    soft: spec.soft,
    ribbon: { pos, nrm, tan, x: xs, c: cs, s: ss, col, rings, sides: SIDES },
  };
}
