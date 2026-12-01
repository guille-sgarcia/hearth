import type { Appearance, HairStyle } from "../../sim/appearance";
import { cone, ellipsoid, type Field, type Shape, type V3 } from "./field";
import type { HeadPlan } from "./headplan";
import { crownFit, crownShell, earShape, hairBulk, hairline as hairlineOf } from "./hair";

/**
 * Hair as locks.
 *
 * A hairstyle is grown as a modest number of broad clumps, laid in layers that
 * overlap like roof tiles. Each starts at a root on the scalp, is combed along
 * the head away from the part, then falls under its own weight, sliding over the
 * ears, neck, and shoulders without passing through them, with a wave down its
 * length and its end turned in or out. A clump is thick and rounded, narrowing
 * in at the root and tapering to a soft point, and it is shaded as part of the
 * smooth volume the hair makes as a whole, so the hair reads as one sculpted
 * mass with clear big shapes rather than as separate strands. (Stubble and
 * curls are still grown as many fine hairs and coils.)
 *
 * Everything is in the head's space: the origin is the top of the neck, y is
 * up, and the face looks along +z.
 */

export type Lock = {
  /** The middle of the lock, root first. */
  points: V3[];
  /** Which way is out of the hair at each point: the flat of the lock faces this way. */
  normals: V3[];
  /** Half the width of the lock at its root and widest, in metres. */
  width: number;
  /** Thickness as a share of the width. */
  flat: number;
  /** How many strands it splits into toward the end. */
  split: number;
  /** How far the split strands spread, as a share of the width. */
  spread: number;
  /** 0 for the deepest hair, 1 for the outermost. */
  layer: number;
  /** A random number for this lock, 0..1. */
  seed: number;
  /** Where along the lock the taper to the tip begins, 0..1. */
  taper: number;
  /** Narrowest share of the width at the root. */
  root: number;
  /** A coil: radius of the turn and how many turns over the length. Zero for a straight lock. */
  coil?: { radius: number; turns: number; wire: number };
  /** How far along the lock (0..1) it takes to fade in from its root; hairline wisps fade in over most of their length. */
  fade?: number;
  /** How softly the end thins out: 1 for a wispy end, near 0 for a blunt cut. */
  soft?: number;
  /**
   * How far the lock's shading leans to the hair's mass as a whole (0..1): a
   * clump is lit as part of one smooth volume, so neighbours do not show as
   * separate light and dark patches. Defaults to 1; 0 for hair off the head.
   */
  mass?: number;
  /** How much of its own roundness a clump shows in its shading, over the mass's. Defaults to 0.42. */
  relief?: number;
  /** How the end draws in: below 1 a soft round end, above 1 a fine point. Defaults to 0.6. */
  point?: number;
  /** How much broader the lock grows toward its end (0 for none), so hanging hair keeps its body to the ends. */
  swell?: number;
  /** How much solid hair lies under the lock (0..1), filling any gap between it and its neighbours. */
  under?: number;
  /** Swept in finer steps, for a lock whose edge is seen against the skin. */
  fine?: boolean;
  /** Lies on the scalp and fades in by where it lies near the hairline (see build.ts), not along its length. */
  edge?: boolean;
};

export type LockSet = {
  locks: Lock[];
  /** Outward normal of the smooth volume the hair makes, round the head and down the back. */
  mass?: (p: V3) => Vec;
  /** What the ends of hanging hair must lie on, not pass through: the neck, shoulders and clothes. Negative inside. */
  clear?: Obstacle;
  /** The head the hair lies on: no part of a lock's breadth sinks into it. Negative inside. */
  skin?: Obstacle;
};

type Vec = [number, number, number];

const add = (a: V3, b: V3, s = 1): Vec => [a[0] + b[0] * s, a[1] + b[1] * s, a[2] + b[2] * s];
const sub = (a: V3, b: V3): Vec => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const dot = (a: V3, b: V3): number => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a: V3, b: V3): Vec => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const len = (a: V3): number => Math.hypot(a[0], a[1], a[2]);
const norm = (a: V3): Vec => {
  const l = len(a) || 1;
  return [a[0] / l, a[1] / l, a[2] / l];
};
const scale = (a: V3, s: number): Vec => [a[0] * s, a[1] * s, a[2] * s];
const mix = (a: V3, b: V3, t: number): Vec => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
const clamp = (x: number, lo = 0, hi = 1): number => Math.min(hi, Math.max(lo, x));
const smooth = (lo: number, hi: number, x: number): number => {
  const t = clamp((x - lo) / (hi - lo));
  return t * t * (3 - 2 * t);
};
/** Remove the part of `a` along the unit vector `n`. */
const flatten = (a: V3, n: V3): Vec => add(a, n, -dot(a, n));

function random(seed: number): () => number {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = s;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function hashString(text: string): number {
  let h = 2166136261;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 16777619);
  return h >>> 0;
}

/** Distance to whatever hair must lie on or fall past: negative inside. */
export type Obstacle = (x: number, y: number, z: number) => number;

/** A rough neck and shoulders for when the body itself is not to hand. */
export function roughBody(): Obstacle {
  const neck = cone([0, -0.12, -0.014], [0, 0.04, 0.0], 0.05, 0.043);
  const chest = ellipsoid([0, -0.26, -0.01], [0.17, 0.16, 0.095]);
  return (x, y, z) => Math.min(neck.dist(x, y, z), chest.dist(x, y, z));
}

type Grower = {
  /** Which way the hair is combed at a point on the head, before it is laid flat on the surface. */
  comb: (p: V3, root: V3) => Vec;
  /** How far over the surface the lock lies, by distance from the root. */
  lift: (travel: number, layer: number, p: V3) => number;
  /** How strongly the lock is pulled down, by distance from the root. */
  fall: (p: V3, travel: number) => number;
  /** Stop growing here. */
  stop?: (p: V3, travel: number) => boolean;
  /** Keep out of the face: the half-width of the clear window at a height, or 0 for none. */
  window: (y: number) => number;
  /** How closely the lock is held to the surface on the top of the head. */
  hug: number;
  /** Held in close beside the face, in front of the ears. */
  frame?: boolean;
  /** Held to the surface all the way down, not only on the top of the head: hair cut close. */
  cling?: boolean;
  /** An extra pull, added to the direction of growth. */
  steer?: (p: V3, root: V3, travel: number) => Vec;
};

const STEP = 0.005;
/** The way hair falls over the head as a whole: down, and a little back. */
// Its one still point, where every comb must leave from, is set at the crown whorl.
const FALL: V3 = norm([0, -0.8, 0.6]);

export function planLocks(look: Appearance, head: HeadPlan, body: Obstacle = roughBody(), skull?: Obstacle): LockSet | null {
  const style: HairStyle = look.hair;
  if (style === "bald") return null;
  const rnd = random(hashString(`${look.hairColor}-${style}-${look.skin}`));
  const fem = head.feminine;
  // (Fitted to the ear itself, standing a little off the side of the head: hair laid over a wider one stands out round the ears.)
  const ear = (s: 1 | -1): Shape => earShape(s, head);
  const ears = [ear(1), ear(-1)];
  const shell = crownShell(head);
  const bare = skull ?? head.scalp.dist;
  // A short cut lies close over the temples and sides, on the skull itself, not on the dome bridged over it.
  const close = style === "crop" || style === "sidepart";
  // (Under a bob the dome stops bridging below the back of the skull, as the layer under it does (hair.ts):
  // carried on down it stood out behind the nape as a bulb, and the bob over it read as a helmet.)
  const tuckBack = (y: number, z: number): number => (style === "bob" ? 0.024 * smooth(0.135, 0.065, y) * smooth(-0.02, -0.08, z) : 0);
  const scalp: Shape = { ...head.scalp, dist: (x, y, z) => Math.min(bare(x, y, z), shell.dist(x, y, z) + (close ? 0.02 * smooth(0.18, 0.135, y) : 0) + tuckBack(y, z)) };
  // Long hair does not wrap the ears and jaw: it hangs as a sheet from the widest
  // part of the skull, wide enough to pass over the ears, and only closes in
  // again below the jaw.
  const drapes = style === "long" || style === "waves" || style === "bob";
  const fit = crownFit(head);
  const closeFrom = style === "bob" ? 0.125 : 0.04;
  const sheet: Obstacle = (x, y, z) => {
    // A rounded-square column round the head that follows the skull down from
    // the crown and flares out just enough to pass over the ears, so hair in
    // front of an ear lies as far out as hair over it.
    const over = y > fit.cy ? Math.sqrt(Math.max(0, 1 - ((y - fit.cy) / fit.ry) ** 2)) : 1;
    // Flared over the ears, with some fullness at the temples and sides so the hair has body there.
    // (Wide enough at the ear to pass over the measured ear, so the side falls in one smooth curve with no bump.)
    const earOut = head.ear ? Math.max(0, head.ear.c[0] + head.ear.r[0] - fit.rx) : 0.004;
    const flare = (style === "bob" ? Math.max(0.003, earOut + 0.002) : Math.max(0.017, earOut + 0.004)) * smooth(0.19, 0.08, y) + (style === "bob" ? 0.002 : 0.003) * smooth(0.19, 0.14, y) * smooth(-0.04, 0.06, y);
    const sx = Math.max(0.01, fit.rx * over + flare), sz = Math.max(0.01, fit.rz * over + flare * 0.3);
    // In front of the ears it rounds in close beside the face, so hair there lies along the temple and cheek.
    const szf = Math.min(sz, 0.036 - fit.cz);
    const ax = Math.abs(x) / sx, az = (z > fit.cz ? (z - fit.cz) / szf : (fit.cz - z) / sz);
    // (Its front corners are rounded off, more so below the temple: hair beside the face turns
    // back round the cheek in a curve, instead of meeting it in a flat, upright wall.)
    const e = z > fit.cz ? 3 - 0.9 * smooth(0.15, 0.1, y) * smooth(-0.02, 0.06, y) : 3;
    const r = Math.pow(ax ** e + az ** e, 1 / e);
    // Below the jaw it closes in round the neck at the front and sides; behind, it
    // spreads a little toward the shoulders, so the back falls as a full sheet.
    const front = smooth(-0.08, 0.0, z);
    // (Only a little for long hair, which stays full past the jaw instead of gathering in round the neck.)
    // (A bob draws in a little more behind, so its back follows the skull down into the nape instead of standing out like a cap.)
    const close = Math.max(0, closeFrom - y) * (style === "bob" ? 0.36 + 0.16 * smooth(-0.04, -0.1, z) : 0.5) * (style === "bob" ? 1 : front);
    const spread = style === "bob" ? 0 : Math.max(0, 0.06 - y) * 0.22 * (1 - front);
    // (Behind, a bob follows the skull in under the occiput toward the nape: hung as a column straight
    // down from the widest part of the head it stood out behind like a helmet seen from the side.)
    const tuck = style === "bob" ? 0.02 * smooth(0.14, 0.07, y) * smooth(-0.02, -0.08, z) : 0;
    return (r - 1) * Math.min(sx, sz) + close - spread + tuck + Math.max(0, y - 0.17) * 4;
  };
  // Hanging hair passes well clear of the ears, so they stay covered.
  const earRoom = style === "bob" ? 0.0015 : drapes ? 0.004 : 0;
  // (A short cut stops above the ears, at its line: it never rides out over them.)
  // (Hanging hair passes over the ears in a broad soft swell, blended into the fall of the
  // hair round them, so no step shows in front of the ear.)
  const soften = (a: number, b: number, k: number): number => {
    const h = clamp(0.5 + (0.5 * (b - a)) / k);
    return b + (a - b) * h - k * h * (1 - h);
  };
  const obstacle: Obstacle = (x, y, z) => {
    const e = close ? 1 : Math.min(ears[0].dist(x, y, z), ears[1].dist(x, y, z)) - earRoom;
    const head = drapes ? soften(Math.min(scalp.dist(x, y, z), sheet(x, y, z)), e, 0.02) : Math.min(scalp.dist(x, y, z), e);
    return Math.min(head, body(x, y, z));
  };
  const gradient = (p: V3): Vec => {
    const e = 0.0015;
    return norm([
      obstacle(p[0] + e, p[1], p[2]) - obstacle(p[0] - e, p[1], p[2]),
      obstacle(p[0], p[1] + e, p[2]) - obstacle(p[0], p[1] - e, p[2]),
      obstacle(p[0], p[1], p[2] + e) - obstacle(p[0], p[1], p[2] - e),
    ]);
  };
  // The smooth volume the hair makes as a whole: the crown dome, and for hanging
  // hair the sheet it falls as. Each clump leans its shading toward this, so the
  // hair is lit as one sculpted mass with one sheen.
  // Over the crown it is the dome; below, hanging hair turns smoothly to the
  // outward normal of an upright elliptic column round the head, so its shading
  // has no seams where the hair leaves the skull.
  const mass = (p: V3): Vec => {
    const [x, y, z] = p;
    const dome = norm([x / (fit.rx * fit.rx), (y - fit.cy) / (fit.ry * fit.ry), (z - fit.cz) / (fit.rz * fit.rz)]);
    if (!drapes) return dome;
    const column = norm([x / (fit.rx * fit.rx), -0.25 / fit.rz, (z - fit.cz) / (fit.rz * fit.rz)]);
    return norm(mix(dome, column, smooth(0.15, 0.07, y)));
  };
  const centre: V3 = [0, 0.125, -0.014];
  /** Where a ray from the middle of the skull leaves the scalp. */
  const onScalp = (dir: V3): Vec => {
    let lo = 0.02, hi = 0.2;
    for (let i = 0; i < 26; i++) {
      const mid = (lo + hi) / 2;
      const p = add(centre, dir, mid);
      if (scalp.dist(p[0], p[1], p[2]) < 0) lo = mid;
      else hi = mid;
    }
    return add(centre, dir, lo);
  };

  // Where hair grows: inside the hairline (see hair.ts), which the short hair painted on
  // the scalp makes. The locks are rooted a little inside it, over that short hair, so the
  // edge itself is the soft painted one. The line a lock is rooted at wanders a little.
  const line = hairlineOf(style, fem);
  const grows = (p: V3, jitter: number): boolean => line(p[0], p[1], p[2]) > 0.005 + jitter * 0.002;

  /** Roots spread evenly over the growing scalp. */
  const roots = (count: number, keep?: (p: V3) => boolean): { p: Vec; n: Vec }[] => {
    const out: { p: Vec; n: Vec }[] = [];
    // Kept to a patch, the roots are sought more finely, so the patch is still covered.
    const tries = count * (keep ? 16 : 3);
    // (Kept to a patch, every try is made: stopping early would leave the roots bunched where the spiral starts, on top.)
    for (let i = 0; i < tries && (keep || out.length < count * 2); i++) {
      const t = (i + 0.5) / tries;
      const polar = Math.acos(1 - 2 * t);
      const turn = i * 2.399963 + rnd() * 0.3;
      const dir: V3 = [Math.sin(polar) * Math.sin(turn), Math.cos(polar), Math.sin(polar) * Math.cos(turn)];
      const p = onScalp(dir);
      if (!grows(p, rnd() * 2 - 1) || (keep && !keep(p))) continue;
      out.push({ p, n: gradient(p) });
    }
    // Thin to the count asked for, keeping the spread even.
    const stride = out.length / count;
    return stride <= 1 ? out : Array.from({ length: count }, (_, i) => out[Math.floor(i * stride)]);
  };

  /** Roots along the front hairline, from one temple round to the other. */
  const hairline = (count: number, inner = 0.55, reach = 1.2, inset = 0.03, scatter = 0.03): { p: Vec; n: Vec }[] => {
    const out: { p: Vec; n: Vec }[] = [];
    for (let i = 0; i < count; i++) {
      // By default only the temples and sides: across the forehead the hair from the part already makes the edge.
      const t = i / (count - 1);
      const turn = (t < 0.5 ? -1 : 1) * (inner + Math.abs(t - 0.5) * 2 * reach) + (rnd() - 0.5) * 0.04;
      const at = (polar: number): Vec => onScalp([Math.sin(polar) * Math.sin(turn), Math.cos(polar), Math.sin(polar) * Math.cos(turn)]);
      let lo = 0.05, hi = 1.9;
      for (let k = 0; k < 18; k++) {
        const mid = (lo + hi) / 2;
        if (grows(at(mid), 0)) lo = mid;
        else hi = mid;
      }
      const p = at(lo - inset - rnd() * scatter);
      out.push({ p, n: gradient(p) });
    }
    return out;
  };

  /** Roots either side of the part, from the front hairline back to the crown. */
  const partRow = (count: number, offset = 0.0025): { p: Vec; n: Vec }[] => {
    const out: { p: Vec; n: Vec }[] = [];
    for (let i = 0; i < count; i++) {
      // (From just behind the front hairline: a lock rooted right at it would hang down into the V of the part.)
      const a = 0.93 - (i / (count - 1)) * 0.88;
      for (const s of [1, -1]) {
        // Aim the root to land just its own side of the part, correcting for the head's curve.
        const want = part + s * offset;
        let dx = want / 0.105;
        let p = onScalp(norm([dx, Math.cos(a), Math.sin(a)]));
        for (let k = 0; k < 3; k++) {
          dx += (want - p[0]) / Math.max(0.03, len(sub(p, centre)));
          p = onScalp(norm([dx, Math.cos(a), Math.sin(a)]));
        }
        if (grows(p, 0)) out.push({ p, n: gradient(p) });
      }
    }
    return out;
  };

  const grow = (root: V3, normal: V3, g: Grower, length: number, layer: number, start?: V3): { points: Vec[]; normals: Vec[] } => {
    // (Carrying on from a lock already laid over the head, it starts where that left off, heading the same way.)
    let p: Vec = start ? [root[0], root[1], root[2]] : add(root, normal, -0.0015);
    const points: Vec[] = [p];
    const normals: Vec[] = [[...normal] as Vec];
    let dir = start ? norm(start) : norm(flatten(g.comb(p, root), normal));
    let travel = 0;
    const down: V3 = [0, -1, 0];
    // Locks held off the face line up at different depths of the frame, so together they make a band, not a line.
    const frame = rnd() * 0.024;
    // Each lock stops at its own distance from the face, some a little over the skin and
    // most a little short of it, so the hairline is a soft, uneven edge, not one clean arch.
    // (Only a little: the shading breaks the edge into strands, so the locks need not stagger to soften it.)
    const edgeAt = rnd() * 0.0016 - 0.0004, edgeWave = rnd() * 40;
    const steps = Math.ceil(length / STEP);
    for (let i = 0; i < steps; i++) {
      const n = gradient(p);
      const comb = norm(flatten(g.comb(p, root), n));
      const fall = g.fall(p, travel);
      let want = add(add(scale(dir, 1.3), comb, 1.0 * (1 - fall)), down, fall * 1.4);
      if (g.steer) want = add(want, g.steer(p, root, travel));
      want = norm(want);
      let q = add(p, want, STEP);
      // Keep clear of the face, then settle on whatever is underneath: the face
      // constraints come first, so the push out of the head always has the last word
      // and a lock is never tugged back and forth between them into a knot.
      const open = g.window(q[1]);
      // (The edge wanders slowly, never in notches.)
      const half = open > 0 ? Math.max(0.001, open + edgeAt + 0.0006 * Math.sin(q[1] * 70 + edgeWave)) : 0;
      // (Up at the top the window is centred on the part, so the V opens where the hair parts.)
      const mid = part * smooth(0.14, 0.17, q[1]);
      if (half > 0 && q[2] > 0.0 && Math.abs(q[0] - mid) < half) {
        const s = q[0] === mid ? 1 : Math.sign(q[0] - mid);
        q = [mid + s * half, q[1], q[2]];
      }
      // Face-framing locks are drawn in beside the cheek, so they hang in front of the ears.
      if (g.frame && half > 0 && q[1] < 0.12 && q[1] > 0.0 && q[2] > -0.03) {
        const want = half + frame;
        const s = Math.sign(q[0]) || 1;
        const pull = 0.6 * smooth(0.12, 0.09, q[1]);
        if (Math.abs(q[0]) > want) q = [s * (Math.abs(q[0]) - (Math.abs(q[0]) - want) * pull), q[1], q[2]];
      }
      // Beside the face, hair lies back along the temple and cheek, behind the cheekbone, rather
      // than standing forward of it; up at the temple it may come further forward, over the
      // curve of the forehead, but never out in front of it as a ledge.
      // (Above the brow, over the corners of the forehead, it is free to sweep across the skin from the part.)
      if (half > 0 && q[1] < 0.172 && q[1] > 0.0 && Math.abs(q[0]) < half + 0.025) {
        const limit = 0.014 + 0.9 * Math.max(0, q[1] - 0.125) + 2.2 * Math.max(0, q[1] - 0.146) - 0.4 * Math.max(0, Math.abs(q[0]) - half);
        if (q[2] > limit) q = [q[0], q[1], limit + (q[2] - limit) * 0.3];
      }
      // Lie at the right height over whatever is underneath: pushed out of it, and held to it on top of the head.
      const lift = g.lift(travel, layer, q);
      for (let k = 0; k < 2; k++) {
        const d = obstacle(q[0], q[1], q[2]);
        const nq = gradient(q);
        if (d < lift) q = add(q, nq, lift - d);
        else if (g.cling) q = add(q, nq, -(d - lift) * g.hug);
        else if (q[1] > 0.13 && travel < 0.2) q = add(q, nq, -(d - lift) * g.hug * smooth(0.13, 0.16, q[1]));
        else if (drapes && q[1] < 0.15 && q[1] > closeFrom - 0.03) {
          // Hanging hair settles against the sheet, beside the face most of all, so no lock stands off on its own.
          const ds = sheet(q[0], q[1], q[2]);
          if (ds > lift) {
            const e = 0.0015;
            const gs = norm([sheet(q[0] + e, q[1], q[2]) - sheet(q[0] - e, q[1], q[2]), 0, sheet(q[0], q[1], q[2] + e) - sheet(q[0], q[1], q[2] - e)]);
            q = add(q, gs, -(ds - lift) * (q[2] > 0 ? 0.6 : 0.25) * smooth(0.15, 0.12, q[1]));
          }
        }
      }
      const moved = sub(q, p);
      if (len(moved) < 1e-5) break;
      dir = norm(mix(dir, norm(moved), 0.85));
      travel += len(moved);
      p = q;
      points.push(p);
      normals.push(gradient(p));
      if (g.stop && g.stop(p, travel)) break;
    }
    return { points, normals };
  };

  const locks: Lock[] = [];
  const push = (grown: { points: Vec[]; normals: Vec[] }, lock: Omit<Lock, "points" | "normals" | "seed"> & { seed?: number }) => {
    if (grown.points.length < 3) return;
    // Every lock thins in from nothing over its first centimetres, so where one starts out
    // from under the hair over it there is no blunt end to see.
    let total = 0;
    for (let i = 1; i < grown.points.length; i++) total += len(sub(grown.points[i], grown.points[i - 1]));
    const fade = lock.fade ?? Math.min(0.3, 0.012 / Math.max(total, 1e-3));
    locks.push({ ...lock, fade, seed: lock.seed ?? rnd(), points: grown.points, normals: grown.normals });
  };

  const part = style === "sidepart" ? -0.028 : style === "bob" ? 0 : style === "crop" ? 0.018 : 0.016;
  const side = (x: number) => (x - part >= 0 ? 1 : -1);

  // Stubble is painted on the scalp (see hair.ts): no locks.
  if (style === "buzz") return null;
  if (style === "long" || style === "waves" || style === "bob") {
    const bob = style === "bob";
    const wavy = style === "waves";
    // A bob is cut close and neat: its layers lie flatter over one another than long hair's.
    const full = wavy ? 1.2 : bob ? 0.66 : 1;
    /**
     * Hanging hair is laid as broad sheets, side by side round the head like the
     * staves of a cask. Each leaves the part (or, behind, the crown) and runs
     * straight over the dome of the head to its own place round the widest part
     * of the skull, then hangs from there. Neighbours run alongside one another
     * the whole way, so they overlap in clean edges and the hair reads as one
     * groomed mass parted cleanly down the middle.
     */
    /** A point on the part, from just behind the front hairline (0) back to the crown (1). */
    const partAt = (t: number, s: number): Vec => {
      const a = 0.9 - t * 1.36;
      // (Toward the crown the two sides' roots cross a little over the part, so the top of the head shows no notch.)
      // (Even at the front they meet a hair's breadth over the part, so no pale gap opens down it.)
      const want = part * (1 - 0.5 * smooth(0.6, 1, t)) + s * (-0.0006 - 0.0066 * smooth(0.25, 0.7, t));
      let dx = want / 0.105;
      let p = onScalp(norm([dx, Math.cos(a), Math.sin(a)]));
      for (let k = 0; k < 3; k++) {
        dx += (want - p[0]) / Math.max(0.03, len(sub(p, centre)));
        p = onScalp(norm([dx, Math.cos(a), Math.sin(a)]));
      }
      return p;
    };
    // (Level all round, only a little lower behind, so no end hangs down at the nape.)
    // (The front corners round up toward the face, so the hem is one curve under the jaw, not a square corner.)
    // (The nape is cut about a centimetre shorter than the sides, so seen from the side the hem
    // slopes up toward the back instead of running flat to a square corner at the nape.)
    const cutY = (p: V3) => (bob ? 0.024 + 0.011 * smooth(-0.03, -0.1, p[2]) + 0.014 * smooth(0.0, 0.055, p[2]) : -1);
    /**
     * One sheet. `v` is where it lies round the head: 0 beside the face, 1 at the
     * middle of the back. `s` is the side of the part.
     */
    const sheetLock = (v: number, s: 1 | -1, lay: number, length: number, endY = -1): { points: Vec[]; normals: Vec[]; around: number } => {
      const root = partAt(clamp(v * 1.3), s);
      const around = 0.98 + (Math.PI - 0.98) * v;
      // It reaches the widest part of the head a little above the ear, lower behind.
      // (The sheets nearest the face come down lower, beside the temple: from the part they fall
      // steeply past the corner of the forehead, so the forehead shows as a tall arch, not under a brim.)
      const front = 1 - smooth(0.0, 0.25, v);
      const landY = 0.15 - 0.025 * v - (bob ? 0.012 : 0.028) * front;
      const dLand = norm([s * Math.sin(around), (landY - centre[1]) / 0.085, Math.cos(around)]);
      const dRoot = norm(sub(root, centre));
      const points: Vec[] = [];
      const normals: Vec[] = [];
      let travel = 0;
      const steps = 40;
      let prev: Vec | null = null;
      let prevBare: Vec | null = null;
      for (let i = 0; i <= steps; i++) {
        const u = i / steps;
        // (Leaving the part it rises steeply, then curves over: the hair has lift at its roots.)
        // (The sheets nearest the face dip down over the corners of the forehead on their way, so the
        // hair sweeps from the part across the hairline rather than standing back from it.)
        const dip = Math.sin(Math.PI * u) * front * ((bob ? 0.06 : 0.05) + 0.02 * lay);
        const d = norm(add(mix(dRoot, dLand, u), [0, -0.7, 0.7], dip));
        let p = onScalp(d);
        if (prevBare) travel += len(sub(p, prevBare));
        prevBare = p;
        const rise = smooth(0, 0.022, travel);
        // (A bob lies closer behind, down the back of the skull: there it is short hair over the occiput, not a dome over it.)
        // (And the sheets nearest the face lie closer over the corner of the forehead: stacked out
        // there at full lift they rolled out over the temple as a bulge, seen against the sky.)
        const back = (bob ? 1 - 0.45 * smooth(0.5, 1, v) : 1) * (1 - 0.45 * front * smooth(0.005, 0.03, travel) * smooth(0.11, 0.15, p[1]));
        const lift = 0.0008 + (rise * (0.0026 + 0.0095 * lay) * full + 0.0035 * full * smooth(0.01, 0.06, travel) * (1 - 0.6 * v)) * back;
        for (let k = 0; k < 2; k++) {
          const dd = obstacle(p[0], p[1], p[2]);
          if (dd < lift) p = add(p, gradient(p), lift - dd);
        }
        if (prev && len(sub(p, prev)) < 0.0015 && i < steps) continue;
        points.push(p);
        normals.push(gradient(p));
        prev = p;
      }
      const n = points.length;
      const T = norm(sub(points[n - 1], points[n - 3]));
      const liftEnd = 0.0008 + ((0.0026 + 0.0095 * lay) * full + 0.0035 * full * (1 - 0.6 * v)) * (bob ? 1 - 0.45 * smooth(0.5, 1, v) : 1);
      // The pieces nearest the face fall forward of the shoulders, over the chest; those beside the neck
      // go one way or the other, none along the top of the shoulder; the back hangs straight down it.
      // (A bob's hem is a little uneven: each clump is cut its own length.)
      // (Cut in chunks: each clump to its own length, up to about a centimetre either way.)
      const hem = (rnd() - 0.5) * (bob ? 0.016 : 0.004);
      const forward = !bob && v < 0.32;
      const behind = !bob && !forward && v < 0.55;
      const g: Grower = {
        comb: () => [s * 0.12, -1, forward ? 0.05 : -0.12 * v],
        lift: (_t, lyr, p) => liftEnd + (p[1] < 0.06 ? smooth(0.06, -0.06, p[1]) * 0.011 * full * (0.5 + lyr) : 0),
        fall: (_p, t) => 0.55 + 0.45 * smooth(0, 0.04, t),
        stop: bob ? (p) => p[1] < cutY(p) + hem : endY > -1 ? (p) => p[1] < endY : undefined,
        window: () => 0,
        hug: 0.4,
        steer: forward
          ? // (Only a little in toward the neck: the front falls broad over the chest, not gathered into two tails.)
            // (Spread across the front of the shoulder by where each one lies round the head, so they fall as a broad sheet.)
            (p) => [(s * (0.06 + 0.085 * (v / 0.32)) - p[0]) * 7 * smooth(0.02, -0.06, p[1]), 0, clamp((0.075 - 0.02 * (v / 0.32) - p[2]) * 9, -0.6, 0.9) * smooth(0.09, 0.02, p[1])]
          : behind
            ? // (Back, and early, before it reaches the shoulder: drawn in across the top of the shoulder
              // it would lie there as a flat flap.)
              (p) => [-Math.sign(p[0]) * 0.12 * smooth(0.03, -0.05, p[1]), 0, -1.0 * smooth(0.08, 0.0, p[1])]
            : bob
              ? (p) => [0, 0, 0.7 * smooth(-0.03, -0.07, p[2]) * smooth(0.11, 0.04, p[1])]
              : undefined,
      };
      // No lock strays out past the shoulder on its own: below the jaw, any that would are drawn back in to the mass.
      const steer0 = g.steer;
      g.steer = (p, root, t) => {
        const own: Vec = steer0 ? steer0(p, root, t) : [0, 0, 0];
        return add(own, [-Math.sign(p[0]) * 1.2 * smooth(0.105, 0.135, Math.abs(p[0])) * smooth(0.02, -0.04, p[1]), 0, 0]);
      };
      const hang = grow(points[n - 1], normals[n - 1], g, Math.max(0.02, length - travel), lay, T);
      return { points: [...points, ...hang.points.slice(1)], normals: [...normals, ...hang.normals.slice(1)], around };
    };
    const lay = (v: number, s: 1 | -1, layer: number, width: number, length: number, framing = false, endY = -1, flare = 1, out = 0) => {
      const grown = sheetLock(v, s, layer, length, endY);
      if (bob && grown.points.length < 12) return;
      // (Smoothed where it leaves the dome for the fall, so no sheet turns there in a corner that steps its outline.)
      settle(grown.points, obstacle, gradient, bob ? 4 : 12);
      // Neighbouring sheets wave together, so the ends gather into a few big waves.
      const phase = grown.around * 1.3 + (s > 0 ? 0 : 1.1) + rnd() * 0.35;
      if (framing) {
        // The layers that frame the face: from the temple they swing out past the cheekbone,
        // and their ends flick out and up, away from the face.
        frameSweep(grown.points, obstacle, gradient, flare, head.browPath.tail[0] + 0.017 + out, out * 400 + rnd() * 1.5);
      } else if (wavy) waveLock(grown.points, 0.016, 0.085, phase, 0.1);
      // (Gently: where neighbouring sheets wave far apart they cross through one another in torn seams.)
      else if (!bob) waveLock(grown.points, 0.0075, 0.11, phase, 0.06);
      // Each sheet lies flat over the smooth volume of the hair as a whole, never turned edge-on
      // to it: where the head under it gives way to the neck and shoulders its face would
      // otherwise twist round, and the side columns would show as a staircase of edges.
      for (let i = 0; i < grown.points.length; i++) {
        const p = grown.points[i];
        const w = 0.85 * smooth(0.1, 0.04, p[1]);
        grown.normals[i] = norm(mix(grown.normals[i], mass(p), w));
      }
      // (Well under, over its last several centimetres, so the hem turns in toward the neck as a bob does.)
      // (Each clump its own amount, so the hem curls under in chunks, not as one rolled edge.)
      if (bob) turnUnder(grown.points, grown.normals, 0.017 + 0.016 * rnd(), 0.06);
      // (A piece cut short of the rest turns its end out, away from the hair under it.)
      else if (!framing) flick(grown.points, grown.normals, endY > -1 ? 0.011 + rnd() * 0.006 : (rnd() - 0.55) * 0.008);
      push(grown, {
        width: width * (0.92 + rnd() * 0.16),
        // (Thick, rounded clumps, not flat boards: their sides roll under softly.)
        flat: bob ? 0.3 : framing ? 0.26 : 0.3,
        under: framing ? 0 : 1,
        split: 1,
        spread: 0,
        layer,
        // (Every end draws in to a fine point, so where ends of different lengths lie over one
        // another the outline is a soft feathered edge, never a staircase of blunt ends.)
        // (The under layer keeps fuller ends, so the mass stays solid seen from afar.)
        // (A bob's outer clumps draw in to soft points at the hem, so its edge is a little piecey, not one blunt line.)
        // (A bob's hem is cut blunt: every clump keeps its full width to a rounded end, so the hem is one soft line, never spikes.)
        // (A bob's clumps keep their width nearly to the end, then draw in, thinning in alpha: a chunky, soft hem.)
        taper: bob ? 0.84 + rnd() * 0.06 : framing ? 0.42 : layer < 0.5 ? 0.66 + rnd() * 0.06 : 0.42 + rnd() * 0.1,
        root: framing ? 0.5 : 0.8,
        // (The face-framing pieces thin out over their ends in alpha too, never a square cut.)
        soft: bob ? 0.5 : framing ? 0.75 : layer < 0.5 ? 0.3 : 0.35,
        point: bob ? 0.85 : framing ? 1.6 : 1.6,
        // (The pieces that fall over the chest broaden most, so the front is a full sheet, not two tails.)
        // (The face-framing pieces stay narrow: several of them, each its own tapered lock, not one broad sheet.)
        swell: bob ? 0 : framing ? 0.25 : (layer < 0.5 ? 0.35 : 0.15) + 0.85 * smooth(0.4, 0.2, v),
        // (The outer layers show their own roundness, so the hair reads as big sculpted clumps.)
        // (A bob shows little: its clumps are one smooth, polished shape, with no ribbed facets down the sides.)
        relief: bob ? 0.3 : layer > 0.5 ? 0.55 : 0.36,
        mass: 1,
        // (Solid right from the root: the roots meet along the part with no see-through notch.)
        fade: 0,
      });
    };
    // The back hangs longest, so the ends make a soft V; the outer sheets are cut a little shorter than those under them.
    const len0 = bob ? 0.3 : 0.45;
    for (const s of [1, -1] as const) {
      // (Fewer, broader sheets: the hair reads as a few big rounded clumps, each overlapping the next.)
      const under = bob ? 10 : 9;
      for (let i = 0; i < under; i++) {
        const v = (i + 0.3) / (under - 0.4) + (rnd() - 0.5) * 0.02;
        // (A bob's under sheets lie at two depths, so its sides show as overlapping swells, not one shell.)
        // (Each cut its own length, so the hem is a soft, uneven edge, not a ruled line.)
        lay(clamp(v), s, bob ? 0.25 : 0.15, bob ? 0.022 : 0.027, len0 + 0.05 * v + (rnd() - 0.5) * (bob ? 0.02 : 0.045));
      }
      // (A bob's outer layer is a few broad clumps, each its own rounded swell over the crown.)
      const top = bob ? 9 : 7;
      for (let i = 0; i < top; i++) {
        const v = i / (top - 0.6) + (rnd() - 0.5) * 0.02;
        // (The outer pieces at the front are as long as those under them, so they cover them over the chest.)
        const shorter = smooth(0.25, 0.6, v) * (0.012 + rnd() * 0.025);
        // (The front one frames the face: it is one of the sheets, so it lies with its neighbours and never crosses them.)
        const framing = !bob && i === 0;
        // The outer pieces round the face are cut in layers, each to its own length: the front
        // one to the cheekbone, the next to the jaw, the next to the collarbone, so the hair under
        // them shows below each tapered end.
        const endY = bob ? -1 : i === 0 ? 0.072 + rnd() * 0.01 : i === 1 ? 0.012 + rnd() * 0.012 : i === 2 ? -0.09 - rnd() * 0.02 : -1;
        if (framing) {
          // Face-framing pieces: several narrower locks side by side from the part, each cut to its
          // own length (cheekbone, mouth, jaw, chin) and each tapering to its own point, so the front
          // reads as separate strands of hair falling past the face, not one slab.
          const ends = [0.03, -0.01, -0.06];
          for (let k = 0; k < ends.length; k++) {
            const vk = clamp(k * 0.055 + (rnd() - 0.5) * 0.01);
            lay(vk, s, 0.97 - 0.12 * k, 0.0125 + rnd() * 0.003 + 0.0015 * k, len0 + 0.01, true, ends[k] + rnd() * 0.012, 0.5 + 0.3 * k + rnd() * 0.3, 0.005 * k);
          }
          continue;
        }
        lay(clamp(v), s, bob ? 0.75 : 0.7, bob ? 0.02 : 0.025, len0 + 0.04 * v + (bob ? 0 : 0.01 - shorter - (rnd() - 0.5) * 0.03), false, endY);
      }
    }
  } else if (style === "pony" || style === "tie") {
    const knot: V3 = style === "pony" ? [0, 0.158, -0.106] : [0, 0.212, -0.06];
    const g: Grower = {
      // Drawn back to the tie; but over the temples, close to the line, the hair is combed back along
      // the line itself, so the edge of the hair runs with the hairline instead of stepping across it.
      comb: (p) => {
        const near = smooth(0.026, 0.006, line(p[0], p[1], p[2])) * smooth(0.035, 0.055, Math.abs(p[0])) * smooth(0.17, 0.15, p[1]) * smooth(0.112, 0.128, p[1]) * smooth(-0.01, 0.02, p[2]);
        return mix(norm(sub(knot, p)), norm([0, -0.3, -1]), 0.85 * near);
      },
      lift: (travel, lay) => 0.001 + lay * 0.0016 + Math.min(travel, 0.12) * 0.006,
      fall: () => 0,
      stop: (p) => len(sub(p, knot)) < 0.016,
      window: () => 0,
      hug: 1,
    };
    for (const layer of [0, 1]) {
      // Broad, smooth bands drawn back to the tie.
      // (Rooted well inside the line: the row along the hairline below makes the edge, so no lock's blunt start steps along it.)
      // (Enough of them that the scalp layer never shows between them as a smooth, strandless patch.)
      for (const r of roots(layer ? 70 : 54, (p) => line(p[0], p[1], p[2]) > 0.009)) {
        push(grow(r.p, r.n, g, 0.3, layer), { width: 0.012 + rnd() * 0.004, flat: 0.3, split: 1, spread: 0, layer: 0.5 + layer * 0.5, taper: 0.9, root: 0.3, relief: 0.15, fade: 0.12, edge: true });
      }
    }
    if (style === "pony") {
      // The tail: one gathered mass out from the tie and down the back of the neck. Its locks
      // share one path and lie round it like the staves of a sheaf, wide enough to overlap, so
      // it reads as one round body of hair: gathered tight at the tie, full for most of its
      // length, then drawn in to a point, with a few loose wisps only at the very end.
      const start: V3 = [knot[0], knot[1], knot[2] - 0.01];
      const L = 0.22;
      const path = (t: number): Vec => [
        start[0] + 0.002 * Math.sin(t * 5),
        start[1] - t * L * 0.95 + 0.012 * Math.sin(t * Math.PI),
        start[2] - 0.03 * Math.sin(Math.min(1, t * 1.6) * Math.PI * 0.5) - 0.012 * Math.sin(t * Math.PI) + 0.012 * t * t,
      ];
      // The tail's radius along it: tight at the tie, full by a fifth of the way, drawn in toward the end.
      const radius = (t: number) => 0.007 + 0.011 * smooth(0, 0.22, t) - 0.0155 * smooth(0.6, 1.0, t);
      const tailLock = (a: number, depth: number, length: number, width: number, layer: number, wisp = false) => {
        const points: Vec[] = [];
        const normals: Vec[] = [];
        const n = 40;
        for (let k = 0; k <= n; k++) {
          const t = (k / n) * length;
          const c = path(t);
          const T = norm(sub(path(Math.min(1.2, t + 0.01)), path(Math.max(0, t - 0.01))));
          const u = norm(flatten([1, 0, 0], T));
          const w = cross(T, u);
          // (A slow twist down the tail, so its staves do not run as straight ribs.)
          const turn = a + 0.5 * t + (wisp ? 0.25 * Math.sin(t * 9 + a) * smooth(0.7, 1, t) : 0);
          const dir = add(scale(u, Math.cos(turn)), w, Math.sin(turn));
          let p = add(c, dir, radius(Math.min(1, t)) * depth);
          // Lie on the back of the neck, never through it.
          const d = obstacle(p[0], p[1], p[2]);
          if (d < 0.004) p = add(p, gradient(p), 0.004 - d);
          points.push(p);
          normals.push(norm(add(dir, [0, 0, -1], 0.15)));
        }
        push({ points, normals }, { width, flat: 0.4, split: 1, spread: 0, layer, taper: wisp ? 0.55 : 0.62 + rnd() * 0.08, root: 0.9, mass: 0, point: 1.1, soft: wisp ? 0.7 : 0.4, relief: 0.3, fade: 0 });
      };
      // A core, then the outer staves round it, overlapping.
      for (let i = 0; i < 5; i++) tailLock((i / 5) * Math.PI * 2 + rnd() * 0.4, 0.35, 0.93 + rnd() * 0.05, 0.013, 0.3);
      for (let i = 0; i < 9; i++) tailLock((i / 9) * Math.PI * 2 + rnd() * 0.25, 0.95, 0.96 + rnd() * 0.06, 0.0125 + rnd() * 0.002, 0.6 + 0.3 * rnd());
      // A few loose wisps at the tip.
      for (let i = 0; i < 3; i++) tailLock(rnd() * Math.PI * 2, 0.6, 1.04 + rnd() * 0.06, 0.004, 0.8, true);
      // A lock of hair wound round the tie, as a band: the gather point reads.
      {
        const T = norm(sub(path(0.04), path(0)));
        const u = norm(flatten([1, 0, 0], T));
        const w = cross(T, u);
        const c0 = path(0.015);
        const points: Vec[] = [];
        const normals: Vec[] = [];
        for (let k = 0; k <= 36; k++) {
          const a = (k / 36) * Math.PI * 2.2;
          const dir = add(scale(u, Math.cos(a)), w, Math.sin(a));
          points.push(add(add(c0, dir, 0.0085), T, 0.004 * (k / 36)));
          normals.push(dir);
        }
        push({ points, normals }, { width: 0.0045, flat: 0.7, split: 1, spread: 0, layer: 1, taper: 0.97, root: 1, mass: 0, point: 0.5, soft: 0.1, relief: 0.4, fade: 0 });
      }
    } else {
      // A bun: locks wound round and round the knot.
      const centre: V3 = [knot[0], knot[1] + 0.012, knot[2] - 0.012];
      for (let i = 0; i < 14; i++) {
        const axis = norm([rnd() - 0.5, 0.6 + rnd(), (rnd() - 0.5) * 0.8]);
        const u = norm(cross(axis, [0.3, 0.1, 1]));
        const w = cross(axis, u);
        const radius = 0.022 + rnd() * 0.014;
        const start = rnd() * Math.PI * 2;
        const sweep = Math.PI * (1.2 + rnd() * 0.9);
        const points: Vec[] = [];
        const normals: Vec[] = [];
        for (let k = 0; k <= 30; k++) {
          const a = start + (k / 30) * sweep;
          const dir = add(scale(u, Math.cos(a)), w, Math.sin(a));
          const r = radius * (0.85 + 0.15 * Math.sin((k / 30) * Math.PI));
          points.push(add(centre, add(dir, axis, (rnd() - 0.5) * 0.004), r));
          normals.push(norm(dir));
        }
        push({ points, normals }, { width: 0.013 + rnd() * 0.004, flat: 0.55, split: 1, spread: 0, layer: 0.6 + rnd() * 0.4, taper: 0.8, root: 0.4, mass: 0 });
      }
    }
    // Along the hairline a row of narrower bands that fade in from the skin, so the edge is soft, not scalloped.
    // (They fade in over their first centimetres, overlapping, so their roots melt into the painted line, with no steps.)
    // (Rooted right at the line, under the rest; they fade in by where they lie, not along their
    // length (see build.ts), so together they make one soft edge with the painted line.)
    for (const r of hairline(96, 0.0, 3.1, 0.0, 0.006)) {
      push(grow(r.p, r.n, g, 0.3, 0.2), { width: 0.012 + rnd() * 0.002, flat: 0.22, split: 1, spread: 0, layer: 0.3, taper: 0.9, root: 1, fade: 0.0001, relief: 0.15, edge: true });
    }
  } else if (style === "curls") {
    // Tight coils springing from a soft, dark mass: many fine spirals, and a
    // second shorter set crowding the front, so the outline is round and full.
    // Defined ringlets: thick spiral coils of a good size, grouped close enough that no
    // scalp shows between them, and a shorter set crowding the front.
    const front = [...roots(44, (p) => p[2] > 0.0), ...hairline(30, 0.15, 1.4, 0.0, 0.04)];
    // Right along the hairline, a row of small, tight curls, so the edge is soft and broken.
    const edge = hairline(40, 0.0, 1.6, 0.0, 0.015);
    // (Fewer, fuller coils over the mass under them, never a crowd of thin noodles.)
    const set = [...roots(200), ...front, ...edge];
    set.forEach((r, i) => {
      const small = i >= set.length - edge.length;
      const extra = !small && i >= set.length - edge.length - front.length;
      // Curls at the sideburns are cut shorter, so they do not hang down past the ears.
      const burn = smooth(0.145, 0.105, r.p[1]) * smooth(-0.07, -0.02, r.p[2]);
      // Low behind the ears and at the nape they are shorter too, so none hang down to the jaw.
      const low = smooth(0.12, 0.075, r.p[1]);
      const length = small ? 0.009 + rnd() * 0.006 : (extra ? 0.022 + rnd() * 0.008 : 0.031 + rnd() * 0.01) * (1 - 0.45 * Math.max(burn, low * 0.8));
      const sag = smooth(0.18, 0.06, r.p[1]);
      // (Only a little: a curl thrown far off the line of the head stood out past the round of the mass as a loose noodle.)
      const jitter: Vec = [(rnd() - 0.5) * 0.4, (rnd() - 0.5) * 0.3, (rnd() - 0.5) * 0.4];
      // (The small curls at the edge spring out and back from the skin, never down over it.)
      const out = small ? norm(add(add(r.n, [0, 0.5, -0.5]), jitter, 0.4)) : norm(add(add(r.n, [0, -1, 0], 0.3 + sag * 0.7), jitter));
      const points: Vec[] = [];
      const normals: Vec[] = [];
      const n = 30;
      for (let k = 0; k <= n; k++) {
        const t = k / n;
        let p: Vec = add(add(r.p, r.n, -0.002), out, t * length);
        p = add(p, [0, -1, 0], t * t * 0.008 * (0.5 + sag));
        points.push(p);
        normals.push(r.n);
      }
      // Keep clear of the face.
      // (Drawn back and up together, so a curl over the forehead tucks into the mass instead of kinking up into a spike.)
      for (const p of points) {
        if (p[2] > 0.02 && p[1] < 0.16 && Math.abs(p[0]) < 0.06) {
          const over = Math.min(0.012, 0.16 - p[1]);
          p[1] += over;
          p[2] -= over * 0.8;
        }
      }
      const pitch = 0.0125 + rnd() * 0.002;
      if (small) {
        push({ points, normals }, { width: 0.003, flat: 1, split: 1, spread: 0, layer: 0.5, taper: 0.6, root: 0.8, coil: { radius: 0.0028 + rnd() * 0.0008, turns: length / 0.007, wire: 0.0022 + rnd() * 0.0005 } });
        return;
      }
      push({ points, normals }, { width: 0.004, flat: 1, split: 1, spread: 0, layer: extra ? 0.8 + rnd() * 0.2 : rnd(), taper: 0.72, root: 0.8, coil: { radius: 0.006 + rnd() * 0.001, turns: length / pitch, wire: 0.0052 + rnd() * 0.0007 } });
    });
  } else {
    // Short hair: crop and side part. One coherent brushed mass: the body of the cut
    // (see hair.ts) is covered by broad, overlapping tufts that all follow one smooth
    // flow over the head, like shingles, so the cut reads as a groomed shape with a
    // clear direction and its strands drawn along it. A crop is brushed up off the
    // forehead and back, sweeping a little over to one side; a side part is brushed
    // over and back from the part. The sides lie tight, down and back to the ears.
    const sidePart = style === "sidepart";
    const bulk = hairBulk(style);
    /** The way the hair is brushed at a point. */
    const flow = (p: V3): Vec => {
      // How far up onto the top of the head: the sides below lie down and back.
      // (Over the front of the head too: there the hair is brushed up off the forehead, never down onto it.)
      const top = Math.max(smooth(0.15, 0.19, p[1]), smooth(0.025, 0.055, p[2]) * smooth(0.075, 0.05, Math.abs(p[0])));
      // (Round the ear it runs back, level, so no tuft turns down over the ear.)
      const byEar = smooth(0.15, 0.12, p[1]) * smooth(-0.07, -0.03, p[2]);
      const sides: Vec = [Math.sign(p[0]) * 0.1, -0.9 + 0.55 * byEar, -0.75 - 0.3 * byEar];
      // Behind the crown everything runs down to the nape.
      const behind = smooth(-0.03, -0.08, p[2]);
      if (sidePart) {
        const s = side(p[0]);
        // Over from the part, and back; on the small side it lies down and back.
        const big = s > 0;
        // (Over the front of the head the big side is brushed up and over, never down onto the forehead.)
        const front = smooth(0.03, 0.06, p[2]);
        // (The small side is brushed down and back, close, so its outline is one smooth curve, not stacked ends.)
        const over: Vec = big ? [0.85, -0.05 + 0.5 * front, -0.55] : [-0.35, -0.5 + 0.35 * front, -0.85];
        const along = mix(over, [s * 0.4, -0.3, -1], behind);
        return mix(sides, along, top);
      }
      // A crop: up off the forehead and back over the top, sweeping a little to one side.
      const upBack: Vec = [0.32 + (p[0] - part) * 0.6, 0.1, -1];
      return mix(sides, mix(upBack, [0.2 * Math.sign(p[0]), -0.6, -1], behind), top);
    };
    const tuft = (lay: number, stand: number, cut: number): Grower => ({
      comb: (p) => flow(p),
      // Each tuft lies on the body of the cut, over the tufts before it, and those on top stand a little.
      // (Toward the lower edge of the cut they lie right down on the skin, so the cut fades out there.)
      lift: (travel, _l, p) => {
        const inside = line(p[0], p[1], p[2]);
        const near = smooth(0.002, 0.018, inside);
        // (Over the sides they lie flatter still, so the outline there is one smooth curve, not stacked ends.)
        const up = smooth(0.14, 0.19, p[1]);
        return Math.max(0, bulk(inside, p[1])) + (0.0012 + lay * (0.0009 + 0.0015 * up)) * near + 0.0004 + stand * up * Math.min(travel, 0.03) * smooth(0.004, 0.025, inside);
      },
      fall: () => 0,
      // (A tuft never runs out over the skin past the soft painted edge, so the hairline stays the painted one.)
      // (Nor down over the ear: the cut lies tight round it.)
      // (Nor down below where the body of the cut sinks into the skin: there the painted fade is the cut.)
      stop: (p) => line(p[0], p[1], p[2]) < 0.004 + cut || p[1] < 0.12 - cut * 2 || (p[2] > -0.03 && p[1] < 0.146 - cut * 3) || Math.min(ears[0].dist(p[0], p[1], p[2]), ears[1].dist(p[0], p[1], p[2])) < 0.006,
      window: () => 0,
      hug: 1,
      cling: true,
    });
    // Many small tufts over the whole cut, each a rounded clump drawn to a point, overlapping
    // like brushed short hair: longer and fuller on top, short and close at the sides and back.
    for (const r of roots(sidePart ? 190 : 180)) {
      const top = smooth(0.15, 0.2, r.p[1]);
      const nape = smooth(0.11, 0.07, r.p[1]) * smooth(0.0, -0.04, r.p[2]);
      const low = Math.max(smooth(0.16, 0.11, r.p[1]), nape);
      const overEar = smooth(0.14, 0.125, r.p[1]) * smooth(0.045, 0.06, Math.abs(r.p[0])) * smooth(-0.045, -0.03, r.p[2]) * smooth(0.025, 0.01, r.p[2]);
      if (overEar > 0.3 || Math.min(ears[0].dist(r.p[0], r.p[1], r.p[2]), ears[1].dist(r.p[0], r.p[1], r.p[2])) < 0.012) continue;
      const inside = line(r.p[0], r.p[1], r.p[2]);
      // (Low over the sides, close to the line, the short hair painted on the scalp is the cut: a tuft there would only hang off the outline.)
      if (inside < 0.012 && r.p[1] < 0.145 && Math.abs(r.p[0]) > 0.05) continue;
      // (Nor low on the back and sides, where the cut is the painted fade.)
      // (Over the temples and above the ears too: there the cut lies flat, a smooth close outline.)
      if (r.p[1] < (r.p[2] > -0.03 ? 0.158 : 0.13)) continue;
      // (Nor right on a side part: it stays a clean line.)
      if (sidePart && Math.abs(r.p[0] - part) < 0.007 && r.p[2] > -0.05) continue;
      // (Deeper in, a layer lies over the one before: the tufts nearest the crown sit outermost.)
      const layer = clamp(0.35 + 0.35 * rnd() + 0.3 * top);
      const length = (0.026 + top * (sidePart ? 0.048 : 0.042) * (0.75 + 0.5 * rnd())) * (1 - 0.45 * low) * (0.9 + 0.2 * rnd());
      // (Only a little stand: the cut is one low rounded mass, its tufts lying along it.)
      const grown = grow(r.p, r.n, tuft(layer, 0.014, rnd() * 0.004), length, layer);
      push(grown, {
        width: (0.0108 + rnd() * 0.003) * (0.9 + top * 0.25) * (1 - 0.25 * low) * (0.6 + 0.4 * smooth(0.004, 0.02, inside)),
        // (Thin and broad, lit almost wholly as the mass: overlapping tufts meet in soft edges, not planks.)
        flat: 0.3,
        split: 1,
        spread: 0,
        layer,
        taper: 0.22 + rnd() * 0.12,
        root: 0.5,
        fade: 0.22,
        soft: 1,
        relief: 0.06,
        point: 1.0,
      });
    }
    // On a side part, a row either side of the part, rooted right at it, so it shows as a fine line.
    if (sidePart) {
      for (const r of partRow(14, 0.0032)) {
        const grown = grow(r.p, r.n, tuft(1, 0.012, 0), 0.045 + rnd() * 0.015, 1);
        push(grown, { width: 0.0085 + rnd() * 0.002, flat: 0.3, split: 1, spread: 0, layer: 1, taper: 0.3, root: 0.7, fade: 0.04, soft: 0.8, relief: 0.08, point: 1.25 });
      }
    }
    // Along the front of the hairline a row of short, narrow tufts rooted just inside the painted
    // line at uneven depths, fading in out of it, brushed up off the forehead and back (on a side
    // part, up and over), so the front is a soft, irregular feathered line with a little lift.
    // (Across the front only: over the temples the cut lies flat, its edge the painted one.)
    for (const r of hairline(sidePart ? 26 : 28, 0.0, 0.5, 0.006, 0.03)) {
      const corner = smooth(0.025, 0.06, Math.abs(r.p[0]));
      const small = sidePart && r.p[0] < part;
      const way: Vec = sidePart ? (small ? [-0.55, 0.0, -0.8] : [0.8, 0.35 - 0.3 * corner, -0.6]) : [0.3 + 0.4 * Math.sign(r.p[0]) * corner, 0.4 - 0.3 * corner, -0.8];
      const up: Grower = {
        comb: (p) => mix(way, flow(p), smooth(0.0, 0.04, Math.abs(p[1] - r.p[1]) + Math.abs(p[2] - r.p[2]))),
        lift: (travel, _l, p) => Math.max(0, bulk(line(p[0], p[1], p[2]), p[1])) + 0.0008 + 0.0012 * smooth(0, 0.01, travel) + Math.min(travel, 0.025) * (small ? 0.02 : 0.04 * (1 - 0.8 * corner)),
        fall: () => 0,
        window: () => 0,
        hug: 1,
        cling: true,
      };
      const lay = 0.8 + rnd() * 0.2;
      push(grow(r.p, r.n, up, 0.026 + rnd() * 0.018, lay), { width: 0.0078 + rnd() * 0.0025, flat: 0.3, split: 1, spread: 0, layer: lay, taper: 0.22 + rnd() * 0.12, root: 0.35, fade: 0.22, soft: 0.8, relief: 0.1, point: 1.25 });
    }
  }
  return { locks, mass, clear: drapes ? body : undefined, skin: drapes ? bare : undefined };
}

/** Ripple a hanging lock from side to side and in and out. */
function waveLock(points: Vec[], amp: number, period: number, phase: number, startY = 0.08): void {
  for (const p of points) {
    const below = startY - p[1];
    if (below <= 0) continue;
    // Beside the face the waves are gentler, so they do not swing across the cheek.
    const grow = smooth(0, 0.08, below) * (0.35 + 0.65 * smooth(0.04, -0.01, p[2]));
    const a = (below / period) * Math.PI * 2 + phase;
    // Mostly from side to side along the head, only a little in and out, so the waves do not band the light.
    const radial = norm([p[0], 0, p[2] + 0.02]);
    const across: Vec = [radial[2], 0, -radial[0]];
    p[0] += (radial[0] * 0.35 * Math.sin(a) + across[0] * Math.cos(a)) * amp * grow;
    p[2] += (radial[2] * 0.35 * Math.sin(a) + across[2] * Math.cos(a)) * amp * grow;
  }
}

/**
 * A face-framing layer: below the temple it swings out from the face past the
 * cheekbone, and over its last few centimetres it flicks out and up into a point.
 */
function frameSweep(points: Vec[], obstacle: Obstacle, gradient: (p: V3) => Vec, flare = 1, edge = 0.06, phase = 0): void {
  const n = points.length;
  let total = 0;
  const at: number[] = [0];
  for (let i = 1; i < n; i++) at.push((total += len(sub(points[i], points[i - 1]))));
  for (let i = 0; i < n; i++) {
    const p = points[i];
    if (p[1] > 0.15) continue;
    const s = Math.sign(p[0]) || 1;
    const y = p[1];
    // Only a gentle lean in toward the face below the temple, never a sharp turn: the piece
    // sweeps on down past the cheek in one long curve.
    const inward = 0.35 * smooth(0.14, 0.06, y) * smooth(-0.1, 0.0, y);
    const ax = Math.abs(p[0]);
    // (Never in over the end of the brow: the eye and the brow stay clear, in three-quarter view too.)
    let x = ax + (Math.min(ax, edge) - ax) * inward;
    x = Math.max(x, edge - 0.004 * smooth(0.15, 0.12, y));
    // A soft S down its length: out past the cheekbone, in at the jaw, out again over the collarbone.
    // (Each piece in its own phase, so their edges cross and the outline beside the face is broken, not one straight cut.)
    x += 0.006 * Math.sin((0.13 - y) * 38 + phase) * smooth(0.15, 0.11, y);
    // Over its last few centimetres a flick out and up into a point.
    // (Turned in instead, under the jaw, when the flare is negative.)
    const end = smooth(total - 0.05, total, at[i]);
    x += 0.013 * flare * end * end;
    p[0] = s * x;
    p[1] += 0.006 * Math.abs(flare) * end * end;
    // Brought forward over the side of the cheek, so it lies in front of the ear.
    p[2] += 0.009 * smooth(0.14, 0.09, y) * smooth(-0.08, 0.0, y) * (1 - end);
  }
  settle(points, obstacle, gradient, 10, 0.0075);
}

/**
 * Smooth a lock's path, then keep every point at least as far out of the head and
 * body as it was (or `least`), so smoothing never sinks a layer into the one under it.
 */
function settle(points: Vec[], obstacle: Obstacle, gradient: (p: V3) => Vec, passes: number, least = 0): void {
  const n = points.length;
  const was = points.map((p) => Math.max(least, Math.min(0.03, obstacle(p[0], p[1], p[2]))));
  for (let pass = 0; pass < passes; pass++) {
    for (let i = 1; i < n - 1; i++) {
      // (The first few points stay on the part.)
      if (i < 3) continue;
      const a = points[i - 1], b = points[i + 1], p = points[i];
      for (let k = 0; k < 3; k++) p[k] = p[k] * 0.5 + (a[k] + b[k]) * 0.25;
    }
  }
  points.forEach((p, i) => {
    for (let k = 0; k < 2; k++) {
      const d = obstacle(p[0], p[1], p[2]);
      if (d < was[i]) {
        const g = gradient(p);
        p[0] += g[0] * (was[i] - d);
        p[1] += g[1] * (was[i] - d);
        p[2] += g[2] * (was[i] - d);
      }
    }
  });
}

/** Bend the last part of a hanging lock in or out, so the ends do not all point straight down. */
function flick(points: Vec[], normals: Vec[], by: number): void {
  const n = points.length;
  const from = Math.floor(n * 0.7);
  for (let i = from; i < n; i++) {
    const t = (i - from) / Math.max(1, n - 1 - from);
    // (Low down, out from the body round its axis, never along the surface's normal: over the
    // top of a shoulder that points up, and would lay the end flat across the shoulder.)
    const p = points[i];
    const radial = norm([p[0], 0, p[2] + 0.02]);
    const dir = norm(mix(normals[i], radial, smooth(0.06, 0.0, p[1])));
    points[i] = add(points[i], dir, by * t * t);
    // Turned ends lift a little, as the curl takes up some of the length.
    points[i][1] += Math.abs(by) * t * t * 0.6;
  }
}

/** Curl the last part of a lock in toward the neck. */
function turnUnder(points: Vec[], normals: Vec[], by: number, over = 0.055): void {
  // Over the last `over` metres of its length, so every clump curls in at the same height whatever its length.
  const n = points.length;
  const at: number[] = new Array(n).fill(0);
  for (let i = n - 2; i >= 0; i--) at[i] = at[i + 1] + len(sub(points[i + 1], points[i]));
  for (let i = 0; i < n; i++) {
    if (at[i] >= over) continue;
    const t = 1 - at[i] / over;
    const nn = normals[i];
    // In toward the neck, and up a little as the end rolls under.
    points[i] = add(points[i], nn, -by * t * t);
    points[i][1] += by * 0.35 * t * t * t;
  }
}

/**
 * The solid body of hanging hair: under every lock that asks for it, a flat, broad
 * band of hair is stamped into the field the scalp layer is grown from, sunk just
 * under the lock, a little wider than it. Neighbouring bands run into one another,
 * so wherever locks wave apart the gap between them shows more hair, deeper in the
 * mass, never the background or the body.
 */
export function stampMantle(field: Field, set: LockSet, keep: (p: V3) => boolean = () => true): void {
  const { nx, ny, nz, cell, ox, oy, oz, data } = field;
  for (const lock of set.locks) {
    const amount = lock.under ?? 0;
    if (amount <= 0 || lock.points.length < 3) continue;
    const pts = lock.points, nrm = lock.normals, n = pts.length;
    let total = 0;
    const at: number[] = [0];
    for (let i = 1; i < n; i++) at.push((total += len(sub(pts[i], pts[i - 1]))));
    // The band's half-width and half-thickness, and where its middle lies, along the lock.
    const frames = pts.map((p, i) => {
      const v = at[i] / Math.max(total, 1e-6);
      const t = norm(sub(pts[Math.min(n - 1, i + 1)], pts[Math.max(0, i - 1)]));
      const up = norm(flatten(nrm[i], t));
      const side = cross(t, up);
      const tipT = (v - lock.taper) / Math.max(1e-3, 1 - lock.taper);
      // (It stops short of the lock's own end, so no band shows past a tapered tip.)
      const tip = tipT <= 0 ? 1 : Math.max(0, 1 - tipT * 1.25);
      const swell = 1 + (lock.swell ?? 0) * smooth(0.3, 0.85, v);
      const a = Math.min(0.03, lock.width * swell * 1.05 + 0.002) * tip * smooth(0.0, 0.08, v) * amount;
      const b = 0.0058 * Math.min(1, a / 0.006);
      const c = add(p, up, -0.0048);
      return { c, t, up, side, a, b };
    });
    for (let i = 0; i + 1 < n; i++) {
      const f0 = frames[i], f1 = frames[i + 1];
      if (f0.a < 0.002 && f1.a < 0.002) continue;
      if (!keep(f0.c) && !keep(f1.c)) continue;
      const r = Math.max(f0.a, f1.a) + cell * 2;
      const lo = [Math.min(f0.c[0], f1.c[0]) - r, Math.min(f0.c[1], f1.c[1]) - r, Math.min(f0.c[2], f1.c[2]) - r];
      const hi = [Math.max(f0.c[0], f1.c[0]) + r, Math.max(f0.c[1], f1.c[1]) + r, Math.max(f0.c[2], f1.c[2]) + r];
      const i0 = Math.max(0, Math.floor((lo[0] - ox) / cell)), i1 = Math.min(nx - 1, Math.ceil((hi[0] - ox) / cell));
      const j0 = Math.max(0, Math.floor((lo[1] - oy) / cell)), j1 = Math.min(ny - 1, Math.ceil((hi[1] - oy) / cell));
      const k0 = Math.max(0, Math.floor((lo[2] - oz) / cell)), k1 = Math.min(nz - 1, Math.ceil((hi[2] - oz) / cell));
      const seg = sub(f1.c, f0.c);
      const segLen2 = Math.max(1e-12, dot(seg, seg));
      for (let k = k0; k <= k1; k++) {
        const z = oz + k * cell;
        for (let j = j0; j <= j1; j++) {
          const y = oy + j * cell;
          for (let ii = i0; ii <= i1; ii++) {
            const x = ox + ii * cell;
            const q: V3 = [x, y, z];
            // (Only across this stretch of the lock: past its ends the next stretch takes over.)
            const u = dot(sub(q, f0.c), seg) / segLen2;
            if (u < -0.02 || u > 1.02) continue;
            const a = f0.a + (f1.a - f0.a) * u, b = f0.b + (f1.b - f0.b) * u;
            if (a < 0.0015) continue;
            const c = mix(f0.c, f1.c, u);
            const up = u < 0.5 ? f0.up : f1.up, side = u < 0.5 ? f0.side : f1.side;
            const rel = sub(q, c);
            // (Bowed round the head as the lock over it is: see the clumps in meshLocks.)
            const across = dot(rel, side);
            const sx = across / a, sy = (dot(rel, up) + (across * across) / (2 * 0.055)) / b;
            // A flattened round band: its distance, roughly, in metres.
            const d = (Math.sqrt(sx * sx + sy * sy) - 1) * b;
            const at3 = ii + nx * (j + ny * k);
            if (d < data[at3]) data[at3] = d;
          }
        }
      }
    }
  }
}

export type LockMesh = {
  positions: Float32Array;
  normals: Float32Array;
  /** Along the strand, for the highlight. */
  tangents: Float32Array;
  /** Across the lock in metres, along it from 0 at the root to 1 at the tip, across it from -1 to 1, and -1 on the side toward the head to 1 on the outside. */
  strand: Float32Array;
  /** The lock's random number, its layer, how much its root fades into the skin, and how softly its end thins out. */
  lock: Float32Array;
  /** 1 where the lock lies on the scalp and fades in at the hairline by where it lies, else 0. */
  edge: Float32Array;
  indices: Uint32Array;
};


/** Resample a polyline to `count` points evenly spaced along it. */
function resample(points: Vec[], count: number): { at: Vec[]; index: number[] } {
  const lengths = [0];
  for (let i = 1; i < points.length; i++) lengths.push(lengths[i - 1] + len(sub(points[i], points[i - 1])));
  const total = lengths[lengths.length - 1];
  const at: Vec[] = [];
  const index: number[] = [];
  let j = 0;
  for (let k = 0; k < count; k++) {
    const want = (total * k) / (count - 1);
    while (j < points.length - 2 && lengths[j + 1] < want) j++;
    const span = lengths[j + 1] - lengths[j] || 1;
    const t = clamp((want - lengths[j]) / span);
    at.push(mix(points[j], points[j + 1], t));
    index.push(j + t);
  }
  return { at, index };
}

/** Sweep each lock into a closed band that splits and tapers to points. */
export function meshLocks(set: LockSet): LockMesh {
  const pos: number[] = [];
  const nor: number[] = [];
  const tan: number[] = [];
  const str: number[] = [];
  const data: number[] = [];
  const edges: number[] = [];
  const idx: number[] = [];
  const rnd = random(91);

  const tube = (centre: Vec[], frameN: Vec[], widths: number[], thick: number[], across0: number, seed: number, layer: number, RING = 6, fade = 0, tipSoft = 1) => {
    const n = centre.length;
    const base = pos.length / 3;
    for (let i = 0; i < n; i++) {
      const t = norm(sub(centre[Math.min(n - 1, i + 1)], centre[Math.max(0, i - 1)]));
      const up = norm(flatten(frameN[i], t));
      const side = cross(t, up);
      const w = widths[i], h = thick[i];
      for (let k = 0; k < RING; k++) {
        const a = (k / RING) * Math.PI * 2;
        const c = Math.cos(a), s = Math.sin(a);
        // A lens: flatter on the side toward the head.
        const hs = s > 0 ? h : h * 0.55;
        const p = add(add(centre[i], side, c * w), up, s * hs);
        const nl = norm(add(scale(side, c / Math.max(w, 1e-5)), up, s / Math.max(hs, 1e-5)));
        // Soften: lean the normal well toward the lock's face, which follows the head, so the
        // edges do not read as rims and neighbouring locks shade as one mass with one sheen.
        // The side toward the head faces out too: where locks pass through one another, whichever
        // shows is shaded alike, so there is no speckle where they cross.
        const soft = s >= 0 ? norm(add(nl, up, 1.6)) : norm(add(scale(nl, 0.3), up, 1));
        pos.push(p[0], p[1], p[2]);
        nor.push(soft[0], soft[1], soft[2]);
        tan.push(t[0], t[1], t[2], 1);
        str.push(across0 + c * w, i / (n - 1), c, s);
        data.push(seed, layer, fade, tipSoft);
        edges.push(0);
      }
    }
    for (let i = 0; i + 1 < n; i++) {
      for (let k = 0; k < RING; k++) {
        const a = base + i * RING + k, b = base + i * RING + ((k + 1) % RING);
        const c = a + RING, d = b + RING;
        idx.push(a, c, b, b, c, d);
      }
    }
  };

  /**
   * A clump: a thick, rounded lock with a real cross-section, a half-round over a
   * flatter underside, bowed to lie along the curve of the head. It narrows in at
   * the root and tapers to a soft point at the tip. Its shading leans to the
   * smooth volume of the hair as a whole, keeping just enough of its own roundness
   * that the grooves between clumps read.
   */
  const clump = (lock: Lock) => {
    const total = lock.points.length;
    let length = 0;
    for (let i = 1; i < total; i++) length += len(sub(lock.points[i], lock.points[i - 1]));
    // (Rings every few millimetres, and the path through them rounded, so a lock that turns
    // where it leaves the head for the fall bends in a smooth curve, never a polygon corner.)
    const count = Math.max(8, lock.fine ? Math.min(180, Math.round(length / 0.0022)) : Math.min(220, Math.round(length / 0.0021)));
    const { at, index } = resample(lock.points as Vec[], count);
    for (let pass = 0; pass < 6; pass++) {
      const was = at.map((p) => [...p] as Vec);
      for (let i = 2; i < count - 1; i++) for (let k = 0; k < 3; k++) at[i][k] = was[i][k] * 0.5 + (was[i - 1][k] + was[i + 1][k]) * 0.25;
    }
    let normals = index.map((f) => {
      const i = Math.floor(f), t = f - i;
      return norm(mix(lock.normals[i], lock.normals[Math.min(total - 1, i + 1)], t));
    });
    // (Smoothed along the lock, so where the surface it lies on changes from the scalp to the
    // fall of the hair the lock turns gently instead of twisting over on itself.)
    for (let pass = 0, passes = Math.max(16, Math.round(count * 0.4)); pass < passes; pass++) {
      normals = normals.map((nn, i) => norm(add(add(scale(nn, 2), normals[Math.max(0, i - 1)]), normals[Math.min(count - 1, i + 1)])));
    }
    const SIDES = lock.width > 0.006 ? 10 : 8;
    const lean = set.mass ? (lock.mass ?? 1) : 0;
    const clear = set.clear;
    const skin = set.skin;
    const base = pos.length / 3;
    const raw: Vec[] = [];
    // The head curves away under a broad lock: bow the lock to follow it.
    const R = 0.055;
    for (let i = 0; i < count; i++) {
      const v = i / (count - 1);
      const t = norm(sub(at[Math.min(count - 1, i + 1)], at[Math.max(0, i - 1)]));
      const up = norm(flatten(normals[i], t));
      const side = cross(t, up);
      const rootGrow = lock.root + (1 - lock.root) * smooth(0, 0.2, v);
      // A full body that narrows into a thick, soft point: full for most of the taper,
      // then drawn in to the tip, so the end is neither a blunt round nor a thin wedge.
      const tipT = (v - lock.taper) / Math.max(1e-3, 1 - lock.taper);
      const tip = tipT <= 0 ? 1 : Math.pow(Math.max(0, 1 - tipT), lock.point ?? 0.6) * (1 - 0.25 * tipT * (1 - tipT));
      // (Closed at the root, so no open end shows where a lock starts out of the part.)
      const swell = 1 + (lock.swell ?? 0) * smooth(0.3, 0.85, v);
      const w = Math.max(lock.width * rootGrow * tip * swell * (i === 0 ? 0.4 : 1), 0.00015);
      const h = Math.max(w * lock.flat * (0.85 + 0.35 * clamp(tipT)), 0.0001);
      // Near its root a clump shows little of its own roundness, so the seams between
      // clumps melt into the smooth crown; lower down the grooves between them read.
      const relief = (lock.relief ?? 0.36) * (0.25 + 0.75 * smooth(0.04, 0.4, v));
      // The sheen runs along the fall of the hair as a whole, a smooth field over the
      // mass, so neighbouring clumps catch it alike; only lower down, where clumps wave
      // and part, does each one's own direction take over a little.
      const flowAt = (p: V3): Vec => {
        const m = set.mass ? set.mass(p) : up;
        const f = flatten(FALL, m);
        const l = len(f);
        return l > 1e-4 ? scale(f, 1 / l) : t;
      };
      for (let k = 0; k < SIDES; k++) {
        // (Rings are denser round the edges, so a broad lock seen edge-on has a rounded side, not a faceted one.)
        const th = (k / SIDES) * Math.PI * 2;
        const a = th - 0.28 * Math.sin(2 * th);
        const c = Math.cos(a), s = Math.sin(a);
        const hs = s > 0 ? h : h * 0.3;
        const x = c * w;
        const sag = (x * x) / (2 * R);
        let p = add(add(at[i], side, x), up, s * hs - sag);
        const laid: Vec = [p[0], p[1], p[2]];
        // Below the head, the broad clump rests on the shoulders and back: nothing of it passes into them.
        if (clear && p[1] < 0.07) {
          const d = clear(p[0], p[1], p[2]);
          const room = 0.0025;
          if (d < room) {
            const e = 0.002;
            const g = norm([clear(p[0] + e, p[1], p[2]) - clear(p[0] - e, p[1], p[2]), clear(p[0], p[1] + e, p[2]) - clear(p[0], p[1] - e, p[2]), clear(p[0], p[1], p[2] + e) - clear(p[0], p[1], p[2] - e)]);
            p = add(p, g, room - d);
          }
        }
        // Nor into the head: a broad lock laid over the turn of the forehead or temple would
        // otherwise sink its edge under the skin there, and show a cut line instead of its own edge.
        if (skin && p[1] > 0.06) {
          const d = skin(p[0], p[1], p[2]);
          const room = 0.0012 + 0.0004 * lock.layer;
          if (d < room) {
            const e = 0.0015;
            const g = norm([skin(p[0] + e, p[1], p[2]) - skin(p[0] - e, p[1], p[2]), skin(p[0], p[1] + e, p[2]) - skin(p[0], p[1] - e, p[2]), skin(p[0], p[1], p[2] + e) - skin(p[0], p[1], p[2] - e)]);
            // (Only an edge that grazes the skin: a point deep inside, where the gradient means
            // little, would be flung out through the hair as a spike.)
            p = add(p, g, Math.min(room - d, 0.005));
          }
        }
        const bent = norm(add(up, side, x / R));
        const own = norm(add(scale(side, c / w), up, s / hs));
        const m = lean > 0 && set.mass ? set.mass(p) : bent;
        const whole = norm(mix(bent, m, lean));
        // The top keeps some of its own roundness; the underside faces out like the top,
        // so wherever it shows through it is shaded alike and there is no speckle.
        const nrm = s >= 0 ? norm(add(whole, own, relief)) : norm(add(whole, own, 0.1));
        pos.push(p[0], p[1], p[2]);
        raw.push(laid);
        nor.push(nrm[0], nrm[1], nrm[2]);
        let tt: Vec = t;
        if (lean > 0) {
          const f = flowAt(p);
          const own2 = dot(t, f) < 0 ? scale(t, -1) : t;
          tt = norm(mix(own2, f, (lock.mass ?? 1) * (0.9 - 0.35 * smooth(0.12, -0.05, p[1]))));
        }
        tan.push(tt[0], tt[1], tt[2], 1);
        str.push(x, v, c, s);
        data.push(lock.seed, lock.layer, lock.fade ?? 0, lock.soft ?? 1);
        edges.push(lock.edge ? 1 : 0);
      }
    }
    // Each point was pushed clear of the head and body on its own, so neighbours may be pushed
    // by different amounts and the surface ripples, which the fine strands drawn on it show as
    // zigzags. Spread every push over its neighbours (never less than a point's own), so the
    // lock rides over what is under it as one smooth sheet.
    if (clear || skin) {
      let push: Vec[] = raw.map((r, j) => [pos[(base + j) * 3] - r[0], pos[(base + j) * 3 + 1] - r[1], pos[(base + j) * 3 + 2] - r[2]]);
      const at2 = (ii: number, kk: number) => push[Math.min(count - 1, Math.max(0, ii)) * SIDES + ((kk + SIDES) % SIDES)];
      // (First each push is widened to the largest of its near neighbours, two rings either way,
      // then the whole field is blurred: the lock rides over a bump as one broad swell. Kept to
      // the largest neighbour alone, every ring was pushed by its own amount and the strands
      // drawn over them stepped into a zigzag, seen from afar as a grid patch over the ear.)
      push = push.map((o, j) => {
        const i = Math.floor(j / SIDES), k = j % SIDES;
        let best = o;
        for (let di = -2; di <= 2; di++) for (let dk = -1; dk <= 1; dk++) {
          const q = at2(i + di, k + dk);
          if (len(q) > len(best)) best = q;
        }
        return best;
      });
      for (let pass = 0; pass < 6; pass++) {
        push = push.map((o, j) => {
          const i = Math.floor(j / SIDES), k = j % SIDES;
          const n4 = [at2(i - 1, k), at2(i + 1, k), at2(i, k - 1), at2(i, k + 1)];
          const avg: Vec = [o[0] * 0.4, o[1] * 0.4, o[2] * 0.4];
          for (const q of n4) for (let c = 0; c < 3; c++) avg[c] += q[c] * 0.15;
          return avg;
        });
      }
      push.forEach((o, j) => {
        for (let c = 0; c < 3; c++) pos[(base + j) * 3 + c] = raw[j][c] + o[c];
      });
    }
    for (let i = 0; i + 1 < count; i++) {
      for (let k = 0; k < SIDES; k++) {
        const a = base + i * SIDES + k, b = base + i * SIDES + ((k + 1) % SIDES);
        const c = a + SIDES, d = b + SIDES;
        idx.push(a, c, b, b, c, d);
      }
    }
  };

  for (const lock of set.locks) {
    if (lock.coil) {
      const count = Math.max(24, Math.round(lock.coil.turns * 11));
      const { at } = resample(lock.points as Vec[], count);
      const out: Vec[] = [];
      const ns: Vec[] = [];
      const widths: number[] = [];
      for (let i = 0; i < count; i++) {
        const t = norm(sub(at[Math.min(count - 1, i + 1)], at[Math.max(0, i - 1)]));
        const n0 = norm(flatten(lock.normals[0], t));
        const b0 = cross(t, n0);
        const a = (i / (count - 1)) * lock.coil.turns * Math.PI * 2 + lock.seed * 6.28;
        const r = lock.coil.radius * smooth(0, 0.15, i / (count - 1));
        const ring = add(scale(n0, Math.cos(a)), b0, Math.sin(a));
        out.push(add(at[i], ring, r));
        ns.push(ring);
        const v = i / (count - 1);
        widths.push(lock.coil.wire * (1 - smooth(lock.taper, 1, v) * 0.85));
      }
      tube(out, ns, widths, widths, 0, lock.seed, lock.layer, 6, -1);
      continue;
    }
    const total = lock.points.length;
    // Stubble and other tiny locks need only a few rings, and few sides.
    const tiny = lock.width < 0.0018 && total < 4;
    if (lock.split === 1 && !tiny) {
      clump(lock);
      continue;
    }
    const count = tiny ? 4 : Math.max(6, Math.min(26, Math.round(total * 0.6)));
    const { at, index } = resample(lock.points as Vec[], count);
    const normals = index.map((f) => {
      const i = Math.floor(f), t = f - i;
      return norm(mix(lock.normals[i], lock.normals[Math.min(total - 1, i + 1)], t));
    });
    const strands = lock.split;
    for (let s = 0; s < strands; s++) {
      const offset = strands === 1 ? 0 : (s / (strands - 1) - 0.5) * 2;
      const shorter = strands === 1 ? 1 : 0.78 + rnd() * 0.22;
      const keep = Math.max(4, Math.round(count * shorter));
      const centre: Vec[] = [];
      const ns: Vec[] = [];
      const widths: number[] = [];
      const thick: number[] = [];
      const jitter = rnd() - 0.5;
      for (let i = 0; i < keep; i++) {
        const v = i / (keep - 1);
        const t = norm(sub(at[Math.min(count - 1, i + 1)], at[Math.max(0, i - 1)]));
        const up = norm(flatten(normals[i], t));
        const side = cross(t, up);
        // Strands sit side by side across the lock, overlapping at the root and parting toward the tip.
        const part = smooth(lock.taper - 0.25, 1, v);
        const across = offset * lock.width * (0.45 + lock.spread * 0.6 * part) * (strands > 1 ? 0.75 : 0);
        const lift = (jitter * 0.6 + offset * 0.2) * lock.width * lock.flat * 1.2 * (0.3 + part);
        centre.push(add(add(at[i], side, across), up, lift));
        ns.push(normals[i]);
        const rootGrow = lock.root + (1 - lock.root) * smooth(0, 0.18, v);
        const tip = Math.pow(1 - smooth(lock.taper, 1, v), 0.85);
        const w = (lock.width / Math.sqrt(strands)) * (strands > 1 ? 0.95 : 1) * rootGrow * tip * (1 + 0.15 * jitter);
        widths.push(Math.max(w, 0.00012));
        thick.push(Math.max(w * lock.flat * (strands > 1 ? 1.3 : 1), 0.0001));
      }
      tube(centre, ns, widths, thick, offset * lock.width * 0.5, (lock.seed + s * 0.137) % 1, lock.layer, tiny ? 4 : strands > 1 ? 6 : 8, lock.fade ?? 0, lock.soft ?? 1);
    }
  }
  return {
    positions: new Float32Array(pos),
    normals: new Float32Array(nor),
    tangents: new Float32Array(tan),
    strand: new Float32Array(str),
    lock: new Float32Array(data),
    edge: new Float32Array(edges),
    indices: new Uint32Array(idx),
  };
}
