/**
 * Skinning a piece that lies on the body (a necklace) the way the cloth or the skin under it is
 * skinned: each point takes the bone weights of the nearest vertex of what it lies on. Carried
 * rigidly by one bone, a chain fitted at rest stayed where the collar or the shoulders' cloth had
 * been at rest; with the arms lowered and the neck bent, the cloth rose over it and swallowed it.
 */
import * as THREE from "three";
import type { WearContext } from "./pin";

/** Four bones and their weights. */
export type Weights = { bones: [number, number, number, number]; weights: [number, number, number, number] };

/** The bone weights of the drawn surface's vertex nearest each point (body frame, rest). */
export function weightsAt(ctx: WearContext, points: readonly THREE.Vector3[]): Weights[] | null {
  const pieces = ctx.skin?.pieces;
  if (!pieces?.length) return null;
  const lo = new THREE.Vector3(Infinity, Infinity, Infinity), hi = new THREE.Vector3(-Infinity, -Infinity, -Infinity);
  for (const p of points) {
    lo.min(p);
    hi.max(p);
  }
  lo.subScalar(0.03);
  hi.addScalar(0.03);
  const best = points.map(() => ({ d: Infinity, piece: -1, v: -1 }));
  pieces.forEach((piece, k) => {
    const P = piece.position;
    for (let v = 0; v * 3 + 2 < P.length; v++) {
      const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
      if (x < lo.x || x > hi.x || y < lo.y || y > hi.y || z < lo.z || z > hi.z) continue;
      for (let i = 0; i < points.length; i++) {
        const p = points[i];
        const d = (p.x - x) ** 2 + (p.y - y) ** 2 + (p.z - z) ** 2;
        if (d < best[i].d) best[i] = { d, piece: k, v };
      }
    }
  });
  if (best.some((b) => b.piece < 0)) return null;
  return best.map(({ piece, v }) => {
    const { skinIndex: I, skinWeight: W } = pieces[piece];
    return { bones: [I[v * 4], I[v * 4 + 1], I[v * 4 + 2], I[v * 4 + 3]], weights: [W[v * 4], W[v * 4 + 1], W[v * 4 + 2], W[v * 4 + 3]] };
  });
}

/** Two sets of weights blended (`t` of the second), the four heaviest kept. */
export function blend(a: Weights, b: Weights, t: number): Weights {
  const sum = new Map<number, number>();
  for (let k = 0; k < 4; k++) {
    if (a.weights[k] > 0) sum.set(a.bones[k], (sum.get(a.bones[k]) ?? 0) + a.weights[k] * (1 - t));
    if (b.weights[k] > 0) sum.set(b.bones[k], (sum.get(b.bones[k]) ?? 0) + b.weights[k] * t);
  }
  const top = [...sum.entries()].sort((x, y) => y[1] - x[1]).slice(0, 4);
  const total = top.reduce((s, [, w]) => s + w, 0) || 1;
  const out: Weights = { bones: [0, 0, 0, 0], weights: [0, 0, 0, 0] };
  top.forEach(([bone, w], k) => {
    out.bones[k] = bone;
    out.weights[k] = w / total;
  });
  return out;
}

/**
 * Give a geometry (body frame) skin weights from anchors along it: each vertex blends the weights
 * of its two nearest anchors. `groupOf`, if given, says which anchor-blend point a vertex takes
 * (a bead's every vertex its bead's middle, so it moves whole).
 */
export function skinGeometry(geometry: THREE.BufferGeometry, anchors: readonly THREE.Vector3[], weights: readonly Weights[], at?: (vertex: number, out: THREE.Vector3) => THREE.Vector3): void {
  const position = geometry.getAttribute("position");
  const index = new Uint16Array(position.count * 4), weight = new Float32Array(position.count * 4);
  const p = new THREE.Vector3();
  const cache = new Map<string, Weights>();
  for (let v = 0; v < position.count; v++) {
    if (at) at(v, p);
    else p.fromBufferAttribute(position, v);
    const key = at ? `${p.x.toFixed(6)},${p.y.toFixed(6)},${p.z.toFixed(6)}` : "";
    let w = key ? cache.get(key) : undefined;
    if (!w) {
      let i0 = 0, i1 = 0, d0 = Infinity, d1 = Infinity;
      for (let i = 0; i < anchors.length; i++) {
        const d = p.distanceToSquared(anchors[i]);
        if (d < d0) {
          d1 = d0;
          i1 = i0;
          d0 = d;
          i0 = i;
        } else if (d < d1) {
          d1 = d;
          i1 = i;
        }
      }
      const a = Math.sqrt(d0), b = Math.sqrt(d1);
      w = blend(weights[i0], weights[i1], Number.isFinite(b) && a + b > 0 ? a / (a + b) : 0);
      if (key) cache.set(key, w);
    }
    index.set(w.bones, v * 4);
    weight.set(w.weights, v * 4);
  }
  geometry.setAttribute("skinIndex", new THREE.BufferAttribute(index, 4));
  geometry.setAttribute("skinWeight", new THREE.BufferAttribute(weight, 4));
}

/** A skinned mesh of a body-frame geometry, bound to the figure's skeleton as its skin is. */
export function skinnedMesh(ctx: WearContext, geometry: THREE.BufferGeometry, material: THREE.Material | THREE.Material[]): THREE.SkinnedMesh {
  const skin = ctx.skin!;
  const mesh = new THREE.SkinnedMesh(geometry, material);
  mesh.frustumCulled = false;
  mesh.bind(skin.skeleton, skin.bindMatrix);
  return mesh;
}
