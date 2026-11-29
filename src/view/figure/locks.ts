import type { Appearance, HairStyle } from "../../sim/appearance";
import { cone, ellipsoid, type Shape, type V3 } from "./field";
import type { HeadPlan } from "./head";
import { crownFit, crownShell } from "./hair";

/**
 * Hair as locks.
 *
 * A hairstyle is grown as a few hundred locks. Each starts at a root on the
 * scalp, is combed along the head away from the part, then falls under its own
 * weight, sliding over the ears, neck, and shoulders without passing through
 * them. A lock is a flat band that splits toward its end into a few thinner
 * strands, each tapering to a point, so the edge of the hair breaks up instead
 * of ending in a rim.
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
};

export type LockSet = { locks: Lock[] };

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
  /** An extra pull, added to the direction of growth. */
  steer?: (p: V3, root: V3, travel: number) => Vec;
};

const STEP = 0.005;

export function planLocks(look: Appearance, head: HeadPlan, body: Obstacle = roughBody(), skull?: Obstacle): LockSet | null {
  const style: HairStyle = look.hair;
  if (style === "bald") return null;
  const rnd = random(hashString(`${look.hairColor}-${style}-${look.skin}`));
  const fem = head.feminine;
  const ear = (s: 1 | -1): Shape => ellipsoid([s * (fem ? 0.075 : 0.079), 0.09, -0.006], [0.012, 0.031, 0.02]);
  const ears = [ear(1), ear(-1)];
  const shell = crownShell(head);
  const bare = skull ?? head.scalp.dist;
  const scalp: Shape = { ...head.scalp, dist: (x, y, z) => Math.min(bare(x, y, z), shell.dist(x, y, z)) };
  // Long hair does not wrap the ears and jaw: it hangs as a sheet from the widest
  // part of the skull, wide enough to pass over the ears, and only closes in
  // again below the jaw.
  const drapes = style === "long" || style === "waves" || style === "bob";
  const fit = crownFit(head);
  const closeFrom = style === "bob" ? 0.085 : 0.04;
  const sheet: Obstacle = (x, y, z) => {
    // A rounded-square column round the head that follows the skull down from
    // the crown and flares out just enough to pass over the ears, so hair in
    // front of an ear lies as far out as hair over it.
    const over = y > fit.cy ? Math.sqrt(Math.max(0, 1 - ((y - fit.cy) / fit.ry) ** 2)) : 1;
    const flare = 0.017 * smooth(0.165, 0.1, y);
    const sx = Math.max(0.01, fit.rx * over + flare), sz = Math.max(0.01, fit.rz * over + flare * 0.3);
    // In front of the ears it rounds in close beside the face, so hair there lies along the temple and cheek.
    const szf = Math.min(sz, 0.052 - fit.cz);
    const ax = Math.abs(x) / sx, az = (z > fit.cz ? (z - fit.cz) / szf : (fit.cz - z) / sz);
    const r = Math.cbrt(ax * ax * ax + az * az * az);
    // Below the jaw it closes in round the neck at the front and sides; behind, it
    // spreads a little toward the shoulders, so the back falls as a full sheet.
    const front = smooth(-0.08, 0.0, z);
    const close = Math.max(0, closeFrom - y) * (style === "bob" ? 0.45 : 0.9) * (style === "bob" ? 1 : front);
    const spread = style === "bob" ? 0 : Math.max(0, 0.06 - y) * 0.22 * (1 - front);
    return (r - 1) * Math.min(sx, sz) + close - spread + Math.max(0, y - 0.17) * 4;
  };
  // Hanging hair passes well clear of the ears, so they stay covered.
  const earRoom = drapes ? 0.004 : 0;
  const obstacle: Obstacle = (x, y, z) =>
    Math.min(scalp.dist(x, y, z), ears[0].dist(x, y, z) - earRoom, ears[1].dist(x, y, z) - earRoom, body(x, y, z), drapes ? sheet(x, y, z) : 1);
  const gradient = (p: V3): Vec => {
    const e = 0.0015;
    return norm([
      obstacle(p[0] + e, p[1], p[2]) - obstacle(p[0] - e, p[1], p[2]),
      obstacle(p[0], p[1] + e, p[2]) - obstacle(p[0], p[1] - e, p[2]),
      obstacle(p[0], p[1], p[2] + e) - obstacle(p[0], p[1], p[2] - e),
    ]);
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

  // Where hair grows: above a hairline across the forehead, over the temples and
  // round behind the ears, down to the nape. The line wanders a little.
  const grows = (p: V3, jitter: number): boolean => {
    const [x, y, z] = p;
    const ax = Math.abs(x);
    const wander = jitter * 0.006;
    const front = 0.176 - 6.5 * ax * ax + wander;
    const sideburn = 0.112 + wander;
    const overEar = 0.128 + wander;
    const nape = 0.066 + 0.36 * z + wander;
    let line: number;
    if (z > 0.04) line = front;
    else if (z > 0.012) line = front + (sideburn - front) * smooth(0.04, 0.012, z) * smooth(0.04, 0.062, ax);
    else if (z > -0.03) line = Math.max(sideburn + (overEar - sideburn) * smooth(0.012, -0.004, z), nape);
    else line = Math.max(nape, overEar + (nape - overEar) * smooth(-0.03, -0.065, z));
    if (z > 0.04 && ax < 0.06) line = Math.max(line, front);
    return y > line;
  };

  /** Roots spread evenly over the growing scalp. */
  const roots = (count: number, keep: (p: V3) => boolean = () => true): { p: Vec; n: Vec }[] => {
    const out: { p: Vec; n: Vec }[] = [];
    const tries = count * 3;
    for (let i = 0; i < tries && out.length < count * 2; i++) {
      const t = (i + 0.5) / tries;
      const polar = Math.acos(1 - 2 * t);
      const turn = i * 2.399963 + rnd() * 0.3;
      const dir: V3 = [Math.sin(polar) * Math.sin(turn), Math.cos(polar), Math.sin(polar) * Math.cos(turn)];
      const p = onScalp(dir);
      if (!grows(p, rnd() * 2 - 1) || !keep(p)) continue;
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
  const partRow = (count: number): { p: Vec; n: Vec }[] => {
    const out: { p: Vec; n: Vec }[] = [];
    for (let i = 0; i < count; i++) {
      const a = 1.0 - (i / (count - 1)) * 0.95;
      for (const s of [1, -1]) {
        // Aim the root to land just its own side of the part, correcting for the head's curve.
        const want = part + s * 0.0025;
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

  const grow = (root: V3, normal: V3, g: Grower, length: number, layer: number): { points: Vec[]; normals: Vec[] } => {
    let p: Vec = add(root, normal, -0.0015);
    const points: Vec[] = [p];
    const normals: Vec[] = [[...normal] as Vec];
    let dir = norm(flatten(g.comb(p, root), normal));
    let travel = 0;
    const down: V3 = [0, -1, 0];
    // Locks held off the face line up at different depths of the frame, so together they make a band, not a line.
    const frame = rnd() * 0.024;
    // Each lock stops at its own distance from the face, some a little over the skin and
    // most a little short of it, so the hairline is a soft, uneven edge, not one clean arch.
    const edgeAt = rnd() * 0.009 - 0.0025, edgeWave = rnd() * 40;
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
      const half = open > 0 ? Math.max(0.001, open + edgeAt + 0.0015 * Math.sin(q[1] * 260 + edgeWave)) : 0;
      if (half > 0 && q[2] > 0.0 && Math.abs(q[0]) < half) {
        const s = q[0] === 0 ? 1 : Math.sign(q[0]);
        q = [s * half, q[1], q[2]];
      }
      // Face-framing locks are drawn in beside the cheek, so they hang in front of the ears.
      if (g.frame && half > 0 && q[1] < 0.12 && q[1] > 0.0 && q[2] > -0.03) {
        const want = half + frame;
        const s = Math.sign(q[0]) || 1;
        const pull = 0.6 * smooth(0.12, 0.09, q[1]);
        if (Math.abs(q[0]) > want) q = [s * (Math.abs(q[0]) - (Math.abs(q[0]) - want) * pull), q[1], q[2]];
      }
      // Beside the face, hair lies back along the cheek rather than standing forward of it.
      if (half > 0 && q[1] < 0.13 && q[1] > 0.0 && Math.abs(q[0]) < half + 0.025) {
        const limit = 0.045 - 0.4 * Math.max(0, Math.abs(q[0]) - half);
        if (q[2] > limit) q = [q[0], q[1], limit + (q[2] - limit) * 0.3];
      }
      // Lie at the right height over whatever is underneath: pushed out of it, and held to it on top of the head.
      const lift = g.lift(travel, layer, q);
      for (let k = 0; k < 2; k++) {
        const d = obstacle(q[0], q[1], q[2]);
        const nq = gradient(q);
        if (d < lift) q = add(q, nq, lift - d);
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
    const fade = lock.fade ?? Math.min(0.4, 0.035 / Math.max(total, 1e-3));
    locks.push({ ...lock, fade, seed: lock.seed ?? rnd(), points: grown.points, normals: grown.normals });
  };

  const part = style === "sidepart" ? -0.028 : style === "bob" ? 0 : style === "crop" ? 0.018 : 0.016;
  const side = (x: number) => (x - part >= 0 ? 1 : -1);

  /** Fine short wisps along the hairline that fade in from the skin, so the edge is soft. */
  const wisps = (inner: number, comb: Grower["comb"], count = 46, reach = 1.25, long = 1) => {
    const g: Grower = { comb, lift: () => 0.0009, fall: () => 0.1, window: () => 0, hug: 1 };
    // Two rows: fine baby hairs a little out on the skin, growing back into the hair, and
    // longer ones at the edge itself, so the line has depth and no hard rim.
    for (const [n, inset, scatter, size] of [[count * 2, -0.03, 0.035, 0.7], [count, -0.008, 0.03, 1]] as const) {
      for (const r of hairline(Math.round(n), inner, reach, inset, scatter)) {
        push(grow(r.p, r.n, g, (0.008 + rnd() * 0.014) * long * (0.6 + size * 0.4), 1), { width: (0.0008 + rnd() * 0.0007) * (0.7 + size * 0.5), flat: 0.4, split: 1, spread: 0, layer: 0.7, taper: 0.35, root: 0.9, fade: 0.55 });
      }
    }
  };
  /** Hairline hairs lie back off the face, and a little away from the part, into the hair behind them. */
  const backComb = (_p: V3, root: V3): Vec => {
    const s = side(root[0]);
    const front = smooth(0.0, 0.05, root[2]);
    return [s * (0.35 + 0.4 * (1 - front)), 0.5 * front - 0.6 * (1 - front), -0.4 - 0.6 * front];
  };

  if (style === "buzz") {
    // Stubble: a close nap of very short hairs lying back over the scalp, so the
    // edge of the cut is soft and the surface has a fine grain.
    const g: Grower = {
      comb: (p) => [p[0] * 1.5, -0.6, -0.8 + 0.3 * smooth(0.2, 0.1, p[1])],
      lift: () => 0.0014,
      fall: () => 0,
      window: () => 0,
      hug: 1,
    };
    for (const r of roots(3000)) {
      push(grow(r.p, r.n, g, 0.004 + rnd() * 0.004, 0.6), { width: 0.0008 + rnd() * 0.0004, flat: 0.5, split: 1, spread: 0, layer: 0.5 + rnd() * 0.4, taper: 0.4, root: 0.9, fade: 0.12 });
    }
    return { locks };
  }
  if (style === "long" || style === "waves" || style === "bob") {
    const bob = style === "bob";
    const wavy = style === "waves";
    const full = wavy ? 1.25 : 1;
    // Behind the crown the hair radiates down from a whorl instead of parting, so the back has no seam.
    const crown: V3 = [part * 0.5, 0.2, -0.045];
    // Hair parts, runs across the top of the head and back, then hangs.
    const comb = (p: V3, root: V3): Vec => {
      const s = side(root[0]);
      const front = smooth(-0.03, 0.06, root[2]);
      const top = smooth(0.06, 0.16, p[1]);
      const parted: Vec = [s * (0.35 + 0.5 * front) * top, -0.6 - 0.2 * front, -0.5 * (1 - front) - 0.12 + 0.15 * front];
      const behind = smooth(-0.015, -0.055, root[2]);
      if (behind <= 0) return parted;
      const away = norm(sub(p, crown));
      return mix(parted, [away[0] * 0.7, -0.6, away[2] * 0.8 - 0.1], behind);
    };
    // Hair at the temples and over the ears falls down and a little back.
    const sideComb = (_p: V3, root: V3): Vec => [side(root[0]) * 0.3, -1, -0.25];
    // The face stays clear: an arch from the part down to the temples, so the hair frames the forehead in curved sheets.
    const W = fem ? 0.066 : 0.07;
    const window = (y: number) => {
      if (y <= 0.03) return bob ? 0.05 : 0;
      const arch = Math.sqrt(clamp((0.174 - y) / 0.05));
      return (W - 0.12 * Math.max(0, 0.08 - y)) * arch;
    };
    const cutY = (p: V3) => (bob ? 0.012 - 0.012 * smooth(0.02, -0.08, p[2]) : -1);
    const grower = (layer: number, edge = false, drape = false, frame = false): Grower => ({
      comb: edge ? sideComb : comb,
      // Hair rises quickly off the part, with some lift either side of it, then lies at the depth of its layer.
      lift: (travel, lay, p) =>
        (edge ? 0.0016 : 0.002) +
        // A lock leaves the scalp under the hair already lying there, and only rises to its own layer as it goes.
        lay * 0.0032 * full * smooth(0, 0.05, travel) +
        0.0015 * smooth(0, 0.03, travel) * full +
        Math.min(travel, 0.14) * 0.008 * full +
        0.0012 * smooth(0.16, 0.2, p[1]) * smooth(0.0, 0.04, Math.abs(p[0] - part)) +
        (p[1] < 0.06 ? smooth(0.06, -0.06, p[1]) * 0.006 * full * (0.5 + lay) : 0),
      fall: (p, travel) => smooth(0.15, 0.06, p[1]) * 0.8 + smooth(0.08, 0.18, travel) * 0.2,
      stop: bob ? (p) => p[1] < cutY(p) : undefined,
      window,
      hug: 0.9 - layer * 0.3,
      // The front sections fall forward of the shoulders, over the chest.
      // Face-framing locks come forward beside the temple and cheek, in front of the ears.
      steer: drape ? (p) => [0, 0, 0.9 * smooth(0.04, -0.05, p[1])] : undefined,
      frame,
    });
    const count = bob ? 220 : 240;
    const spread = bob ? 0.35 : 0.5;
    for (const layer of [0, 0.5, 1, 2, 3, 4, 5]) {
      // Passes with root rows of their own: one along the hairline, so the face is
      // framed by a clean edge, one along the part, which the top layer leaves from,
      // and one over the temples and ears, so the ears stay covered.
      const set =
        layer === 2
          ? hairline(bob ? 26 : 34)
          : layer === 3
            ? partRow(bob ? 12 : 14)
            : layer === 5
              ? hairline(bob ? 24 : 30, 0.3, 0.45, 0.02, 0.04)
              : layer === 4
              ? roots(bob ? 40 : 56, (p) => Math.abs(p[0]) > 0.045 && p[1] > 0.12 && p[1] < 0.18 && p[2] > -0.04 && p[2] < 0.05)
              : roots(Math.round(count * (layer === 1 ? 0.4 : 0.3)));
      for (const r of set) {
        const nearPart = 1 - smooth(0.0, 0.06, Math.abs(r.p[0] - part));
        const lay = layer === 3 ? 0.45 : layer === 4 ? 0.85 : layer === 5 ? 0.95 : layer === 2 ? 0.1 : clamp(Math.min(layer, 1) * 0.7 + nearPart * 0.3 + (rnd() - 0.5) * 0.2);
        // The back hangs longest, so the ends make a soft V; every lock a little different.
        const back = smooth(-0.02, -0.1, r.p[2]) * (1 - smooth(0.02, 0.08, Math.abs(r.p[0])));
        // Layered: the outer hair is cut shorter than the hair under it, by differing
        // amounts, so the ends fall in steps rather than along one straight line.
        const cut = layer === 5 ? 0.1 + rnd() * 0.06 : lay > 0.5 ? rnd() * 0.13 * lay : rnd() * 0.05;
        const length = bob ? 0.3 : 0.39 + back * 0.06 + (r.p[2] < -0.04 ? 0.02 : 0) - cut + (rnd() - 0.5) * 0.04;
        const drape = !bob && layer !== 2 && r.p[2] > 0.0 && Math.abs(r.p[0]) > 0.035;
        const grown = grow(r.p, r.n, grower(lay, layer === 2 || layer === 4, drape, layer === 5 || layer === 2), length, lay);
        // Neighbouring locks wave together, as a clump; clumps round the head are out of step,
        // so the waves read as strands, not as stripes across the back.
        const around = Math.atan2(r.p[0], r.p[2] + 0.02);
        const clumpPhase = Math.floor(around * 3.2 + 10) * 2.39996 + Math.sin(around * 7) * 0.8 + rnd() * 0.5;
        if (wavy) waveLock(grown.points, 0.012, 0.075, clumpPhase);
        else if (!bob) waveLock(grown.points, 0.006, 0.1, clumpPhase, -0.01);
        if (bob) turnUnder(grown.points, grown.normals, 0.012);
        else flick(grown.points, grown.normals, (rnd() - 0.35) * 0.014);
        // Locks that fall in front over the chest are broader, so they read as clumps, not sticks.
        const wide = (layer === 2 ? 0.006 + rnd() * 0.003 : layer === 3 ? 0.008 + rnd() * 0.003 : 0.011 + rnd() * 0.006) * (drape ? 1.3 : 1);
        push(grown, { width: wide * (bob ? 1.1 : 1), flat: 0.26, split: bob || layer >= 2 ? 3 : 2, spread: bob ? spread : (drape ? 0.3 : 0.45) + rnd() * 0.4, layer: lay, taper: bob ? 0.86 : 0.45 + rnd() * 0.25, root: layer === 3 ? 0.85 : layer >= 2 ? 0.5 : 0.6, soft: bob ? 0.55 : 1, fade: layer === 3 ? 0.006 / length : undefined });
      }
    }
    if (bob) {
      // A fringe: combed forward from the crown and cut at the brow.
      const fringe = roots(160, (p) => p[2] > 0.03 && p[1] > 0.165);
      for (const r of fringe) {
        // Cut unevenly, in small points, so the fringe ends in soft wisps, not a shelf.
        const cutAt = 0.126 + (rnd() - 0.5) * 0.01;
        const g: Grower = {
          comb: (p) => [p[0] * 2, -0.2, 1],
          lift: (travel) => 0.0035 + Math.min(travel, 0.05) * 0.06,
          fall: (p) => smooth(0.17, 0.14, p[1]) * 0.9,
          stop: (p) => p[1] < cutAt + 0.04 * (Math.abs(p[0]) / 0.06) ** 2,
          window: () => 0,
          hug: 1,
        };
        push(grow(r.p, r.n, g, 0.12, 1), { width: 0.011 + rnd() * 0.004, flat: 0.3, split: 3, spread: 0.35, layer: 1, taper: 0.7, root: 0.8, soft: 0.6, fade: 0.15 });
      }
    }
    wisps(bob ? 0.75 : 0.0, (p, root) => (root[2] > 0.03 ? backComb(p, root) : sideComb(p, root)));
  } else if (style === "pony" || style === "tie") {
    const knot: V3 = style === "pony" ? [0, 0.158, -0.106] : [0, 0.212, -0.06];
    const g: Grower = {
      comb: (p) => sub(knot, p),
      lift: (travel, lay) => 0.0008 + lay * 0.0012 + Math.min(travel, 0.12) * 0.008,
      fall: () => 0,
      stop: (p) => len(sub(p, knot)) < 0.016,
      window: () => 0,
      hug: 1,
    };
    for (const layer of [0, 1]) {
      for (const r of roots(layer ? 170 : 110)) {
        push(grow(r.p, r.n, g, 0.3, layer), { width: 0.0065 + rnd() * 0.004, flat: 0.26, split: 1, spread: 0.3, layer: 0.5 + layer * 0.5, taper: 0.97, root: 0.6 });
      }
    }
    if (style === "pony") {
      // The tail: out from the tie, then down the back of the neck.
      for (let i = 0; i < 70; i++) {
        const a = rnd() * Math.PI * 2, r = Math.sqrt(rnd()) * 0.014;
        const start: V3 = [knot[0] + Math.cos(a) * r, knot[1] + Math.sin(a) * r * 0.8, knot[2] - 0.012];
        const length = 0.2 + rnd() * 0.06;
        const flare = 0.6 + rnd() * 0.8;
        const points: Vec[] = [];
        const normals: Vec[] = [];
        const n = 34;
        for (let k = 0; k <= n; k++) {
          const t = k / n;
          const outward = Math.sin(Math.min(1, t * 1.6) * Math.PI * 0.5);
          const y = start[1] - t * length * 0.95 + 0.012 * Math.sin(t * Math.PI);
          const back = -0.03 * outward - 0.012 * Math.sin(t * Math.PI) * flare + 0.012 * t * t;
          const widen = 1 + 1.4 * Math.sin(t * Math.PI * 0.8) * flare;
          const p: Vec = [start[0] + (start[0] - knot[0]) * (widen - 1) + 0.004 * Math.sin(t * 7 + a), y, start[2] + back + (start[2] - knot[2] + 0.012) * (widen - 1)];
          // Lie on the back of the neck.
          const d = obstacle(p[0], p[1], p[2]);
          const clearance = 0.004 + r * 0.6;
          const out = d < clearance ? add(p, gradient(p), clearance - d) : p;
          points.push(out);
          normals.push(norm([Math.cos(a), Math.sin(a) * 0.4, -0.6]));
        }
        push({ points, normals }, { width: 0.006 + rnd() * 0.004, flat: 0.35, split: 3, spread: 0.8, layer: 0.4 + r / 0.03, taper: 0.5 + rnd() * 0.2, root: 0.7 });
      }
    } else {
      // A bun: locks wound round and round the knot.
      const centre: V3 = [knot[0], knot[1] + 0.012, knot[2] - 0.012];
      for (let i = 0; i < 46; i++) {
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
        push({ points, normals }, { width: 0.008 + rnd() * 0.004, flat: 0.4, split: 2, spread: 0.6, layer: 0.6 + rnd() * 0.4, taper: 0.8, root: 0.4 });
      }
    }
    wisps(0.0, g.comb, 60, 1.4, 1.2);
    // A few loose strands at the temples and nape.
    for (const s of [1, -1] as const) {
      const r = { p: onScalp(norm([s * 0.75, 0.25, 0.55])) };
      const g2: Grower = {
        comb: () => [s * 0.25, -1, 0.05],
        lift: () => 0.0018,
        fall: (p) => smooth(0.15, 0.1, p[1]),
        // They end above the jaw, before they reach the ear and pile up against it.
        stop: (p) => p[1] < 0.075,
        window: (y) => (y < 0.16 ? 0.064 : 0),
        hug: 0.5,
      };
      push(grow(r.p, gradient(r.p), g2, 0.07 + rnd() * 0.02, 1), { width: 0.0022, flat: 0.4, split: 2, spread: 1.4, layer: 1, taper: 0.3, root: 0.6, fade: 0.15 });
    }
  } else if (style === "curls") {
    // Tight coils springing from a soft, dark mass: many fine spirals, and a
    // second shorter set crowding the front, so the outline is round and full.
    const front = [...roots(140, (p) => p[2] > 0.0), ...hairline(70, 0.15, 1.4, 0.0, 0.04)];
    const set = [...roots(640), ...front];
    set.forEach((r, i) => {
      const extra = i >= set.length - front.length;
      // Curls at the sideburns are cut shorter, so they do not hang down past the ears.
      const burn = smooth(0.145, 0.105, r.p[1]) * smooth(-0.07, -0.02, r.p[2]);
      // Low behind the ears and at the nape they are shorter too, so none hang down to the jaw.
      const low = smooth(0.12, 0.075, r.p[1]);
      const length = (extra ? 0.016 + rnd() * 0.01 : 0.028 + rnd() * 0.018) * (1 - 0.5 * Math.max(burn, low * 0.8));
      const sag = smooth(0.18, 0.06, r.p[1]);
      const jitter: Vec = [(rnd() - 0.5) * 0.7, (rnd() - 0.5) * 0.5, (rnd() - 0.5) * 0.7];
      const out = norm(add(add(r.n, [0, -1, 0], 0.3 + sag * 0.7), jitter));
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
      for (const p of points) {
        if (p[2] > 0.02 && p[1] < 0.16 && Math.abs(p[0]) < 0.06) p[1] = Math.max(p[1], 0.16 + (p[2] - 0.02) * 0.2);
      }
      const pitch = 0.0068 + rnd() * 0.0018;
      push({ points, normals }, { width: 0.0042, flat: 1, split: 1, spread: 0, layer: extra ? 0.8 + rnd() * 0.2 : rnd(), taper: 0.75, root: 0.8, coil: { radius: 0.0044 + rnd() * 0.0014, turns: length / pitch, wire: 0.0021 + rnd() * 0.0004 } });
    });
  } else {
    // Short hair: crop and side part. Tufts lie close at the sides and back and
    // stand up a little on top, combed forward and over from the part.
    const sidePart = style === "sidepart";
    const comb = (p: V3, root: V3): Vec => {
      const top = smooth(0.17, 0.205, root[1]);
      const front = smooth(-0.04, 0.05, root[2]);
      if (sidePart) {
        const s = side(root[0]);
        // Over from the part, and back off the forehead.
        return [s * (0.9 * top + 0.15), -0.4 * (1 - top) - 0.15, -0.5 * top + 0.4 * front * top - 0.25 * (1 - top)];
      }
      // A crop: brushed forward on top, down and back at the sides.
      return [(p[0] - part) * 2 * top, -1 * (1 - top) - 0.1, 0.9 * top * (0.3 + front) - 0.5 * (1 - top)];
    };
    // Each tuft is combed a little its own way, and on top they all sweep over to one side.
    const sweep = sidePart ? 0 : 0.06;
    const g = (lay: number, jitter: Vec, cut: number, low = 0): Grower => ({
      comb: (p, root) => {
        const top = smooth(0.17, 0.205, root[1]);
        return add(add(comb(p, root), [sweep * top, 0, 0]), jitter);
      },
      lift: (travel, _l, p) => (0.0022 + lay * 0.002) * (1 - 0.55 * low) + smooth(0.15, 0.2, p[1]) * Math.min(travel, 0.04) * (sidePart ? 0.2 : 0.16),
      fall: () => 0,
      // The front is cut short above the brow, a little unevenly.
      stop: (p) => p[2] > 0.035 && p[1] < (sidePart ? 0.162 : 0.17) + cut,
      window: () => 0,
      hug: 1,
    });
    for (const layer of [0, 1]) {
      for (const r of roots(layer ? 380 : 260)) {
        const top = smooth(0.15, 0.2, r.p[1]);
        // Sideburns and the nape are cut close and fine.
        const burn = smooth(0.14, 0.11, r.p[1]) * smooth(-0.02, 0.02, r.p[2]);
        const nape = smooth(0.1, 0.07, r.p[1]) * smooth(0.0, -0.04, r.p[2]);
        // The sides and back are tapered: shorter and closer the lower they grow, down to a fine fuzz at the ears and nape.
        const low = Math.max(smooth(0.165, 0.11, r.p[1]) * smooth(0.06, 0.02, r.p[2]), nape);
        // Lowest down, tufts give way to the fine nap below.
        if (low > 0.15 + rnd() * 0.15 || burn > 0.3 + rnd() * 0.25) continue;
        const close = (1 - 0.6 * Math.max(burn, nape)) * (1 - 0.55 * low);
        const pick = rnd();
        const length = (0.014 + top * (sidePart ? 0.055 : 0.03) * (0.6 + 0.9 * pick * pick) + rnd() * 0.007) * (layer ? 1 : 0.75) * close;
        const settle = 1 - 0.8 * Math.max(low, burn);
        const jitter: Vec = [(rnd() - 0.5) * 0.6 * settle, (rnd() - 0.5) * 0.3 * settle, (rnd() - 0.5) * 0.5 * settle];
        const grown = grow(r.p, r.n, g(layer, jitter, (rnd() - 0.5) * 0.012, low), length, layer);
        push(grown, { width: (0.0042 + rnd() * 0.0025) * (0.8 + top * 0.4) * (1 - 0.4 * burn) * (1 - 0.35 * low), flat: 0.34, split: 2, spread: (0.35 + rnd() * 0.35) * (1 - 0.5 * low), layer: layer * 0.7 + top * 0.3, taper: 0.45 + rnd() * 0.25, root: 0.7, fade: 0.02 });
      }
    }
    // A close nap of fine short hairs over the tapered sides and back, so they read as clipped hair, not bare patches.
    const napLow = (p: V3) => Math.max(smooth(0.175, 0.125, p[1]) * smooth(0.07, 0.03, p[2]), smooth(0.12, 0.08, p[1]) * smooth(0.0, -0.04, p[2]));
    const nap: Grower = { comb: (p, root) => add(comb(p, root), [0, -0.5, -0.2]), lift: () => 0.0012, fall: () => 0, window: () => 0, hug: 1 };
    for (const r of roots(1500, (p) => napLow(p) > 0.25)) {
      const low = napLow(r.p);
      push(grow(r.p, r.n, nap, (0.004 + rnd() * 0.004) * (1.3 - 0.6 * low), 0.4), { width: 0.0008 + rnd() * 0.0004, flat: 0.5, split: 1, spread: 0, layer: 0.4 + rnd() * 0.3, taper: 0.4, root: 0.9, fade: 0.5 });
    }
    // The hairline's fine hairs lie back into the cut, not forward over the brow.
    wisps(0.0, backComb, 34, 1.0, 0.5);
  }
  return { locks };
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

/** Bend the last part of a hanging lock in or out, so the ends do not all point straight down. */
function flick(points: Vec[], normals: Vec[], by: number): void {
  const n = points.length;
  const from = Math.floor(n * 0.7);
  for (let i = from; i < n; i++) {
    const t = (i - from) / Math.max(1, n - 1 - from);
    points[i] = add(points[i], normals[i], by * t * t);
    // Turned ends lift a little, as the curl takes up some of the length.
    points[i][1] += Math.abs(by) * t * t * 0.6;
  }
}

/** Curl the last part of a lock in toward the neck. */
function turnUnder(points: Vec[], normals: Vec[], by: number): void {
  const n = points.length;
  const from = Math.floor(n * 0.75);
  for (let i = from; i < n; i++) {
    const t = (i - from) / Math.max(1, n - 1 - from);
    const nn = normals[i];
    points[i] = add(points[i], nn, -by * t * t);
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
      tube(out, ns, widths, widths, 0, lock.seed, lock.layer, 4, -1);
      continue;
    }
    const total = lock.points.length;
    // Stubble and other tiny locks need only a few rings, and few sides.
    const tiny = lock.width < 0.0018 && total < 4;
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
    indices: new Uint32Array(idx),
  };
}
