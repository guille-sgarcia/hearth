/**
 * The necklace: a fine chain, a pendant on a chain, or a strand of pearls, lying round the neck and
 * down over the collarbones on the skin or the top, carried by the chest bone. A pendant hangs from
 * the chain's lowest point on a pendulum (hang.ts): down along gravity, lying on the chest where the
 * chest is in the way, swinging a little as the body moves.
 */
import * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { BONE } from "../body";
import { sample } from "../field";
import { makeHanger, type Hanger } from "./hang";
import { chainTube, dome, mergeGeometries, ring } from "./mesh";
import { kitMetal, kitStone, pearl, type MetalKit } from "./metal";
import type { WearContext } from "./pin";
import { skinGeometry, skinnedMesh, weightsAt } from "./skin";

/** How far the chain's middle lies off the skin or the cloth under it (its wire is 0.78 mm thick). */
export const CHAIN_GAP = 0.0019;
/** A pearl's radius. */
const PEARL = 0.0042;
/** The pendant's medallion: its middle this far down the hanger, and its half thickness. */
export const MEDALLION_DROP = 0.0095;
/** How far a chain settles below the straight line across a hollow it spans. */
const SAG = 0.0015;
const MEDALLION_HALF = 0.00075;

/** The body and the clothes over it as one distance (metres; negative inside), where measured. */
export function wornDistance(ctx: WearContext): (x: number, y: number, z: number) => number {
  const layers = ctx.solids;
  return (x, y, z) => {
    let d = 1;
    for (const s of layers) {
      if (x <= s.ox || y <= s.oy + s.cell || z <= s.oz || x >= s.ox + (s.nx - 1) * s.cell || y >= s.oy + (s.ny - 2) * s.cell || z >= s.oz + (s.nz - 1) * s.cell) continue;
      d = Math.min(d, sample(s, x, y, z));
    }
    return d;
  };
}

/**
 * From a point inside the body, out along `dir` (a unit vector) to where the body or the cloth
 * over it ends, plus `gap`: the distance from `from` along `dir`. Null when nothing is there.
 */
function surfaceAlong(D: (x: number, y: number, z: number) => number, from: THREE.Vector3, dir: THREE.Vector3, gap: number, reach = 0.3, over = 0.015): number | null {
  const at = (t: number) => D(from.x + dir.x * t, from.y + dir.y * t, from.z + dir.z * t);
  const step = 0.002;
  let t = 0;
  if (at(0) >= gap) {
    // Outside already: come in from beyond to the first skin or cloth met.
    t = reach;
    while (t > 0 && at(t) >= gap) t -= step;
    if (t <= 0) return null;
    let lo = t, hi = t + step;
    for (let i = 0; i < 8; i++) {
      const m = (lo + hi) / 2;
      if (at(m) >= gap) hi = m;
      else lo = m;
    }
    return hi;
  }
  while (t < reach && at(t) < gap) t += step;
  if (t >= reach) return null;
  // Out of the skin; if cloth lies a little further out (a shirt over the chest, a collar standing
  // off the neck), on out over that too: a necklace is worn over the clothes. (Left under them it
  // showed only where the neckline opened, as a short bar.)
  const until = Math.min(reach, t + over);
  for (let u = t + step; u < until; u += step)
    if (at(u) < gap) {
      while (u < reach && at(u) < gap) u += step;
      t = u;
    }
  let lo = t - step, hi = t;
  for (let i = 0; i < 8; i++) {
    const m = (lo + hi) / 2;
    if (at(m) >= gap) hi = m;
    else lo = m;
  }
  return hi;
}

/**
 * The garments' triangles as drawn (at rest, body frame) within a box, flat: nine numbers each.
 * A necklace is fitted to these as well as to the fields: a collar's flaps and band are a mesh of
 * their own, outside every field, and a hood's roll is drawn a little off its field. (Fitted to
 * the fields alone, pearls ran half through a shirt's collar and a chain through a hood.)
 */
export function clothTriangles(ctx: WearContext, lo: [number, number, number], hi: [number, number, number]): Float32Array {
  const out: number[] = [];
  for (const piece of ctx.cloth ?? []) {
    const P = piece.position, I = piece.index;
    for (let t = 0; t + 2 < I.length; t += 3) {
      const a = I[t] * 3, b = I[t + 1] * 3, c = I[t + 2] * 3;
      let keep = true;
      for (let k = 0; k < 3 && keep; k++) {
        const mn = Math.min(P[a + k], P[b + k], P[c + k]), mx = Math.max(P[a + k], P[b + k], P[c + k]);
        if (mx < lo[k] || mn > hi[k]) keep = false;
      }
      if (keep) out.push(P[a], P[a + 1], P[a + 2], P[b], P[b + 1], P[b + 2], P[c], P[c + 1], P[c + 2]);
    }
  }
  return new Float32Array(out);
}

/**
 * Along a ray from `o` in direction `d` (unit), the furthest crossing of any of `tris` between
 * `from` and `to`: where the outermost drawn cloth on that side ends. Null when none is crossed.
 */
export function outermostHit(tris: Float32Array, o: THREE.Vector3, d: THREE.Vector3, from: number, to: number): number | null {
  let best: number | null = null;
  for (let i = 0; i < tris.length; i += 9) {
    const ax = tris[i], ay = tris[i + 1], az = tris[i + 2];
    const e1x = tris[i + 3] - ax, e1y = tris[i + 4] - ay, e1z = tris[i + 5] - az;
    const e2x = tris[i + 6] - ax, e2y = tris[i + 7] - ay, e2z = tris[i + 8] - az;
    const px = d.y * e2z - d.z * e2y, py = d.z * e2x - d.x * e2z, pz = d.x * e2y - d.y * e2x;
    const det = e1x * px + e1y * py + e1z * pz;
    if (Math.abs(det) < 1e-14) continue;
    const inv = 1 / det;
    const sx = o.x - ax, sy = o.y - ay, sz = o.z - az;
    const u = (sx * px + sy * py + sz * pz) * inv;
    if (u < 0 || u > 1) continue;
    const qx = sy * e1z - sz * e1y, qy = sz * e1x - sx * e1z, qz = sx * e1y - sy * e1x;
    const v = (d.x * qx + d.y * qy + d.z * qz) * inv;
    if (v < 0 || u + v > 1) continue;
    const t = (e2x * qx + e2y * qy + e2z * qz) * inv;
    if (t >= from && t <= to && (best === null || t > best)) best = t;
  }
  return best;
}

const _tri = new THREE.Triangle();
const _near = new THREE.Vector3();
const _away = new THREE.Vector3();
/** The distance from `p` to the nearest of `tris` (nine numbers each), looked for within `reach`. */
export function nearestTriangle(tris: Float32Array, p: THREE.Vector3, reach: number, at?: THREE.Vector3): number {
  let best = Infinity;
  for (let i = 0; i < tris.length; i += 9) {
    if (Math.min(tris[i], tris[i + 3], tris[i + 6]) > p.x + reach || Math.max(tris[i], tris[i + 3], tris[i + 6]) < p.x - reach) continue;
    if (Math.min(tris[i + 1], tris[i + 4], tris[i + 7]) > p.y + reach || Math.max(tris[i + 1], tris[i + 4], tris[i + 7]) < p.y - reach) continue;
    if (Math.min(tris[i + 2], tris[i + 5], tris[i + 8]) > p.z + reach || Math.max(tris[i + 2], tris[i + 5], tris[i + 8]) < p.z - reach) continue;
    _tri.a.set(tris[i], tris[i + 1], tris[i + 2]);
    _tri.b.set(tris[i + 3], tris[i + 4], tris[i + 5]);
    _tri.c.set(tris[i + 6], tris[i + 7], tris[i + 8]);
    const d = _tri.closestPointToPoint(p, _near).distanceTo(p);
    if (d < best) {
      best = d;
      at?.copy(_near);
    }
  }
  return best;
}

export type NecklacePath = {
  /** The loop's points (body frame, rest), and each one's outward direction off the surface. */
  points: THREE.Vector3[];
  outward: THREE.Vector3[];
  /** The loop's lowest point at the front (the pendant's bail). */
  low: THREE.Vector3;
  /** The pendant's medallion at rest on the chest: its middle, and the side it is kept to. */
  medallion: THREE.Vector3;
  normal: THREE.Vector3;
};

/**
 * The necklace's path round the neck and over the chest, in the body frame (rest). Every point,
 * back and sides as well as front, is fitted to the surface under it: out from the neck's middle
 * at its height to where the skin or the cloth (a collar, a neckline) ends, and lying just off it.
 * The loop falls toward the front over the collarbones, and a little toward the back onto the
 * slope of the shoulders. (Held level and round at the back it stood off the neck in the air, and
 * kinked where it crossed a collar.)
 */
export function necklacePath(look: RenderLook, ctx: WearContext): NecklacePath {
  const plan = ctx.plan;
  const D = wornDistance(ctx);
  // (Hanging lower, and falling mostly at the front: a short drop with a broad bottom read from the
  // front as a stiff straight bar across the collarbones.)
  const drop = look.necklace === "pendant" ? 0.09 : look.necklace === "chain" ? 0.072 : 0.064;
  const gap = look.necklace === "pearls" ? PEARL + 0.0006 : CHAIN_GAP;
  const r = plan.marks.neckRadius;
  const base = plan.marks.neckBase;
  const top = base[1] + 0.012;
  const count = 48;
  const ys: number[] = [], dirs: THREE.Vector3[] = [], radii: number[] = [], least: number[] = [];
  const from = new THREE.Vector3();
  // The cloth as drawn round the neck and over the upper chest.
  const tris = clothTriangles(ctx, [-0.3, base[1] - 0.2, base[2] - 0.3], [0.3, base[1] + 0.06, base[2] + 0.3]);
  /** How far out along `dir` from `o` the drawn cloth ends, with `gap` over it (0 for none in reach). */
  const overCloth = (o: THREE.Vector3, dir: THREE.Vector3, near: number, reach: number): number => {
    const hit = tris.length ? outermostHit(tris, o, dir, 0, near + reach) : null;
    return hit === null ? 0 : hit + gap;
  };
  for (let i = 0; i < count; i++) {
    const turn = (i / count) * Math.PI * 2;
    const fall = (1 - Math.cos(turn)) / 2;
    // The loop's plan: round the neck at the back, a broadening U at the front.
    const x = Math.sin(turn) * r * (1.25 + 0.5 * fall);
    const z = -Math.cos(turn) * r * 1.3;
    const y = top - drop * fall ** 2.1 - 0.006 * (1 - fall) ** 2;
    const dir = new THREE.Vector3(x, 0, z).normalize();
    from.set(0, y, base[2]);
    const t = surfaceAlong(D, from, dir, gap);
    // (Over every layer drawn there within a few centimetres: a collar's band and flaps, a hood's
    // roll, which stands 4-5 cm off a heavy neck. Further out is another part of the body.)
    const flat = t ?? Math.hypot(x, z);
    const out = Math.max(flat, overCloth(from, dir, flat, 0.06));
    ys.push(y);
    dirs.push(dir);
    radii.push(out);
    least.push(out);
  }
  // A chain is pulled taut across hollows (between the collarbones, a cleavage, a neckline's
  // notch): it spans one, not sinks into it. Where the straight line between a point's two
  // neighbours passes outside it, it moves out to that line, seen from above. (Averaged as radii
  // it was pushed off the back of the neck, which is nearer the neck's middle than its sides are.)
  for (let k = 0; k < 4; k++)
    for (let i = 0; i < count; i++) {
      const a = radii[(i + count - 1) % count], b = radii[(i + 1) % count];
      const da = dirs[(i + count - 1) % count], db = dirs[(i + 1) % count], d = dirs[i];
      // Where the ray along d meets the chord from a·da to b·db (2D, x and z).
      const ax = da.x * a, az = da.z * a, ex = db.x * b - ax, ez = db.z * b - az;
      const den = d.x * ez - d.z * ex;
      if (Math.abs(den) < 1e-9) continue;
      // (Under its own weight it still settles a little into a shallow hollow: it is lifted to
      // 1.5 mm under the line, not to the line. Lifted all the way it stood 4-5 mm off the slopes
      // beside the neck, between the ridges of the shoulders.)
      const t = (ax * ez - az * ex) / den - SAG;
      if (t > radii[i]) radii[i] = t;
    }
  for (let i = 0; i < count; i++) radii[i] = Math.max(radii[i], least[i]);
  const points = radii.map((t, i) => new THREE.Vector3(0, ys[i], base[2]).addScaledVector(dirs[i], t));
  // (Moved out across a hollow, a point may have come into a garment standing beyond it, a hood
  // over the back of the neck: out over that again.)
  for (const [i, p] of points.entries())
    if (D(p.x, p.y, p.z) < gap) {
      const t = surfaceAlong(D, from.set(0, ys[i], base[2]).addScaledVector(dirs[i], radii[i] - 0.001), dirs[i], gap, 0.1, 0.004);
      if (t !== null) p.addScaledVector(dirs[i], t - 0.001);
    }
  /** Half a millimetre away from the nearest cloth (`_away`, just found), and outward. */
  const push = (p: THREE.Vector3, dir: THREE.Vector3, free = false, step = 0.0005): void => {
    // (Across first, not up or down: lifted over a band's top edge it went under the collar's
    // fold. Only beside an edge that pushing across does not clear, straight away from it.)
    const away = p.clone().sub(_away);
    if (!free) away.setY(0);
    if (away.lengthSq() < 1e-12 || (!free && away.dot(dir) < 0)) away.copy(dir);
    p.addScaledVector(free ? away.normalize() : away.normalize().add(dir).normalize(), step);
  };
  // (Kept its wire's gap off any drawn cloth at a slant to it too, a collar's flap met edge-on:
  // along the ray it cleared it, across it the wire cut its edge.)
  if (tris.length)
    for (const [i, p] of points.entries())
      for (let k = 0; k < 16 && nearestTriangle(tris, p, gap, _away) < gap; k++) push(p, dirs[i], k >= 6);
  // (And between them: the curve drawn through them may cut a flap's corner. The two points either
  // side of a stretch that does are moved out a little, until none does.)
  if (tris.length)
    for (let pass = 0; pass < 30; pass++) {
      const curve = new THREE.CatmullRomCurve3(points, true, "centripetal");
      // Each point by how far the curve beside it is short of the gap (half a millimetre a pass
      // was too slow for a pearl's whole width at a strap's edge).
      const moved = new Map<number, number>();
      for (let j = 0; j < count * 3; j++) {
        const p = curve.getPoint(j / (count * 3));
        const short = gap - nearestTriangle(tris, p, gap);
        if (short <= 0.0004) continue;
        const i = Math.floor(j / 3);
        for (const k of [i, (i + 1) % count]) moved.set(k, Math.max(moved.get(k) ?? 0, short));
      }
      if (!moved.size) break;
      for (const [i, short] of moved) {
        nearestTriangle(tris, points[i], 0.02, _away);
        push(points[i], dirs[i], pass >= 6, Math.min(0.001, Math.max(0.0005, short * 0.35)));
      }
    }
  const low = points[count / 2].clone();
  // The medallion's rest: on the chest a little below the bail, lying on it.
  const front = new THREE.Vector3(0, 0, 1);
  const medY = low.y - MEDALLION_DROP;
  const restAt = (y: number): number | null => {
    const t0 = surfaceAlong(D, from.set(0, y, base[2]), front, MEDALLION_HALF + 0.0004);
    return t0 === null ? null : Math.max(t0, overCloth(from, front, t0, 0.03) - gap + MEDALLION_HALF + 0.0004);
  };
  let tm = restAt(medY);
  // (Its foot, 6.4 mm further down the line from the bail, kept out of a bulge of cloth there, a
  // hood's ends crossing on the breastbone: lying on the line through the middle, that hid its
  // lower half.)
  const tf = tm === null ? null : restAt(medY - 0.0064);
  if (tm !== null && tf !== null) {
    const footLine = tm + (tm - (low.z - base[2])) * (0.0064 / MEDALLION_DROP);
    if (tf > footLine) tm += ((tf - footLine) * MEDALLION_DROP) / (MEDALLION_DROP + 0.0064);
  }
  const medallion = new THREE.Vector3(0, medY, tm === null ? low.z : base[2] + tm);
  // (Never behind the bail by more than the wire: a chest falling away below hangs it free.)
  medallion.z = Math.max(medallion.z, low.z - 0.004);
  // The side it is kept to: square to the line from the bail to its rest on the chest.
  const rest = medallion.clone().sub(low).normalize();
  const normal = new THREE.Vector3(0, rest.z, -rest.y).normalize();
  return { points, outward: dirs, low, medallion, normal };
}

type Kit = MetalKit & { added: THREE.Object3D[]; hangers: Hanger[] };

export function buildNecklace(look: RenderLook, ctx: WearContext, kit: Kit): void {
  if (look.necklace === "none") return;
  const chest = ctx.plan.joints[BONE.chest];
  const path = necklacePath(look, ctx);
  // Skinned as the cloth or the skin under each point is, so it stays on them as the arms, the
  // shoulders and the neck move them; else (no skin to hand) carried by the chest.
  const weights = ctx.skin ? weightsAt(ctx, path.points) : null;
  const shift = weights ? new THREE.Vector3() : new THREE.Vector3(-chest[0], -chest[1], -chest[2]);
  const points = path.points.map((p) => p.clone().add(shift));
  const loop = new THREE.CatmullRomCurve3(points, true, "centripetal");
  const chestBone = ctx.bones[BONE.chest];
  const put = (object: THREE.Object3D) => {
    chestBone.add(object);
    kit.added.push(object);
  };
  const make = (geometry: THREE.BufferGeometry, material: THREE.Material | THREE.Material[], at?: (vertex: number, out: THREE.Vector3) => THREE.Vector3): THREE.Mesh => {
    if (!weights) {
      const m = new THREE.Mesh(geometry, material);
      put(m);
      return m;
    }
    skinGeometry(geometry, points, weights, at);
    const m = skinnedMesh(ctx, geometry, material);
    ctx.skin!.group.add(m);
    kit.added.push(m);
    return m;
  };
  if (look.necklace === "pearls") {
    const pearls = pearl();
    kit.owned.push(pearls);
    const n = Math.max(24, Math.round(loop.getLength() / (PEARL * 2.08)));
    // One indexed mesh of every bead, each moved whole by the weights at its middle.
    const bead = new THREE.SphereGeometry(PEARL, 14, 10);
    const bp = bead.getAttribute("position"), bn = bead.getAttribute("normal"), bi = bead.getIndex()!;
    const per = bp.count;
    const position = new Float32Array(per * n * 3), normal = new Float32Array(per * n * 3), index = new Uint32Array(bi.count * n);
    const middles: THREE.Vector3[] = [];
    for (let i = 0; i < n; i++) {
      const at = loop.getPointAt(i / n);
      middles.push(at);
      for (let v = 0; v < per; v++) {
        position.set([bp.getX(v) + at.x, bp.getY(v) + at.y, bp.getZ(v) + at.z], (i * per + v) * 3);
        normal.set([bn.getX(v), bn.getY(v), bn.getZ(v)], (i * per + v) * 3);
      }
      for (let k = 0; k < bi.count; k++) index[i * bi.count + k] = bi.getX(k) + i * per;
    }
    bead.dispose();
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute("position", new THREE.BufferAttribute(position, 3));
    geometry.setAttribute("normal", new THREE.BufferAttribute(normal, 3));
    geometry.setIndex(new THREE.BufferAttribute(index, 1));
    kit.owned.push(geometry);
    const strand = make(geometry, pearls, (v, out) => out.copy(middles[Math.floor(v / per)]));
    strand.name = "necklace";
    strand.castShadow = true;
    return;
  }
  const gold = kitMetal(kit, look.necklaceColor);
  // A fine chain: an even wire, its links catching the light along it.
  const length = loop.getLength();
  const links = Math.round(length / 0.0032);
  const chainGeometry = chainTube(loop, links * 4, 0.00078, links, true);
  kit.owned.push(chainGeometry);
  const chain = make(chainGeometry, gold);
  chain.name = "necklace";
  chain.castShadow = false;
  if (look.necklace !== "pendant") return;
  // The pendant: a bail on the chain, a small polished medallion under it with a stone in its face,
  // in one mesh of two materials.
  const pivot = new THREE.Group();
  pivot.name = "necklace";
  pivot.position.set(path.low.x - chest[0], path.low.y - chest[1], path.low.z - chest[2]);
  const piece = new THREE.Group();
  const bail = ring(0.0016, 0.00045).rotateY(Math.PI / 2).translate(0, -0.0013, 0);
  const disc = new THREE.CylinderGeometry(0.0064, 0.0064, MEDALLION_HALF * 2, 32).rotateX(Math.PI / 2).translate(0, -MEDALLION_DROP, 0);
  const rim = ring(0.0064, 0.00055).translate(0, -MEDALLION_DROP, 0);
  const metalPart = mergeGeometries([bail, disc, rim]);
  const gemPart = dome(0.0032, 0.0016).translate(0, -MEDALLION_DROP, 0.0007);
  const geometry = mergeGeometries([metalPart, gemPart], true);
  for (const g of [bail, disc, rim, metalPart, gemPart]) g.dispose();
  kit.owned.push(geometry);
  const medallion = new THREE.Mesh(geometry, [gold, kitStone(kit, look.necklaceColor)]);
  medallion.name = "necklace";
  medallion.castShadow = false;
  piece.add(medallion);
  pivot.add(piece);
  put(pivot);
  // (The medallion lies on the chest, never in it: kept to the side of the line from the bail to
  // its rest on the cloth or the skin, which is how far in gravity may swing it.)
  pivot.userData.medallionRest = path.medallion.clone();
  kit.hangers.push(makeHanger(pivot, 0.016, path.normal, 0));
}
