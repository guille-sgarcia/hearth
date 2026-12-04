/**
 * Pinning a piece to the skin: a point on the baked body (a landmark, or the skin vertex nearest
 * a point worked out from landmarks), carried by the head bone, that follows the face's moves
 * (a smile, the jaw opening, raised brows) the way the skin under it does.
 */
import * as THREE from "three";
import type { BodyPlan } from "../body";
import { BONE } from "../body";
import type { Field } from "../field";
import { HUMAN_MOVES, jointOf, moveDeltas } from "../human";
import type { Buckle } from "../outfit";
import type { Person } from "../person";

export type V3 = [number, number, number];

/** What a piece is built against: the person as built, its bones, and what lies on the body. */
export type WearContext = {
  person: Person;
  plan: BodyPlan;
  bones: THREE.Bone[];
  /** The body's field and the garments' fields over it, for pieces that rest on them (a necklace). */
  solids: readonly Field[];
  /** The garments' surfaces as they are drawn, at rest (body frame): triangles a necklace lies over. */
  cloth?: readonly { name: string; position: ArrayLike<number>; index: ArrayLike<number> }[];
  /**
   * The figure's skeleton as its skin and clothes are bound to it, the group they hang in, and the
   * drawn surfaces' rest positions and bone weights (the body's and each garment's): for a piece
   * skinned as what it lies on is (a necklace).
   */
  skin?: {
    skeleton: THREE.Skeleton;
    bindMatrix: THREE.Matrix4;
    group: THREE.Object3D;
    pieces: readonly { position: ArrayLike<number>; skinIndex: ArrayLike<number>; skinWeight: ArrayLike<number> }[];
  };
  /** The skin's morph influences, in HUMAN_MOVES order (the face's moves, then the blink). */
  influences: () => ArrayLike<number> | undefined;
  /** Whether a point (body frame) is in the hair's mass as it falls at rest. Unset with no hair. */
  hairInside?: (x: number, y: number, z: number) => boolean;
  /** Whether the hair falls loose over the sides of the head (a bob, long hair), over the temples and ears. */
  hairLies?: boolean;
  /** The belts' buckles the outfit asks for. */
  buckles?: readonly Buckle[];
};

/** A point on the skin and how it moves with the face. */
export type Pin = {
  /** Welded vertex index. */
  v: number;
  /** Rest position and outward normal, in the body frame. */
  at: V3;
  normal: V3;
};

/** The face's moves at each welded vertex (made once per person). */
const moveCache = new WeakMap<Person, Float32Array[]>();
function movesOf(person: Person): Float32Array[] {
  let kept = moveCache.get(person);
  if (!kept) {
    kept = HUMAN_MOVES.map((move) => {
      const d = moveDeltas(move, person.human.asset, person.human.weights);
      for (let i = 0; i < d.length; i++) d[i] *= person.gain[(i / 3) | 0];
      return d;
    });
    moveCache.set(person, kept);
  }
  return kept;
}

export function vertexAt(person: Person, v: number): V3 {
  const P = person.human.positions;
  return [P[v * 3], P[v * 3 + 1], P[v * 3 + 2]];
}

/** The pin at a welded vertex. */
export function pinVertex(person: Person, v: number): Pin {
  const N = person.human.normals;
  return { v, at: vertexAt(person, v), normal: [N[v * 3], N[v * 3 + 1], N[v * 3 + 2]] };
}

/** The head's skin vertex nearest `near` (optionally only those `keep` allows). */
export function pinNear(person: Person, near: V3, keep: (v: number) => boolean = () => true): Pin {
  const P = person.human.positions;
  let best = -1, bestD = Infinity;
  for (let v = 0; v < person.major.length; v++) {
    if (person.major[v] !== BONE.head || !keep(v)) continue;
    const d = (P[v * 3] - near[0]) ** 2 + (P[v * 3 + 1] - near[1]) ** 2 + (P[v * 3 + 2] - near[2]) ** 2;
    if (d < bestD) {
      bestD = d;
      best = v;
    }
  }
  return pinVertex(person, Math.max(0, best));
}

/**
 * The head's skin seen from the front at (x, y): of the outward-facing vertices within `reach` of
 * that point across the face, the one furthest forward (so a lid or a fold behind is never taken).
 */
export function pinFront(person: Person, x: number, y: number, keep: (v: number) => boolean = () => true, reach = 0.0025): Pin {
  const P = person.human.positions, N = person.human.normals;
  let best = -1, bestZ = -Infinity, nearest = -1, nearestD = Infinity;
  for (let v = 0; v < person.major.length; v++) {
    if (person.major[v] !== BONE.head || N[v * 3 + 2] < 0.15 || !keep(v)) continue;
    const d = Math.hypot(P[v * 3] - x, P[v * 3 + 1] - y);
    if (d < nearestD) {
      nearestD = d;
      nearest = v;
    }
    if (d < reach && P[v * 3 + 2] > bestZ) {
      bestZ = P[v * 3 + 2];
      best = v;
    }
  }
  // (None so near: wider, still the furthest forward. The nearest across the face alone could
  // be one inside the mouth, a lip ring's hole taken 8 cm back in the head.)
  if (best < 0 && reach < 0.008) return pinFront(person, x, y, keep, reach * 2);
  return pinVertex(person, Math.max(0, best >= 0 ? best : nearest));
}

/** The mean rest position of a landmark's vertices. */
export function landmarkCentre(person: Person, name: string): V3 {
  const list = person.human.asset.landmarks[name];
  const P = person.human.positions;
  const c: V3 = [0, 0, 0];
  for (let i = 0; i < list.length; i++) for (let a = 0; a < 3; a++) c[a] += P[list[i] * 3 + a] / list.length;
  return c;
}

/**
 * Hang `object` on the head bone at `pin` (plus `offset` in the body frame), and keep it on the
 * skin as the face moves: each frame its place takes the pinned vertex's share of every move.
 */
export function pinToHead(ctx: WearContext, object: THREE.Object3D, pin: Pin, offset: V3 = [0, 0, 0]): void {
  const head = jointOf(ctx.person.human, "head");
  const rest = new THREE.Vector3(pin.at[0] + offset[0] - head[0], pin.at[1] + offset[1] - head[1], pin.at[2] + offset[2] - head[2]);
  object.position.copy(rest);
  const moves = movesOf(ctx.person);
  const v = pin.v * 3;
  const deltas = moves.map((d) => new THREE.Vector3(d[v], d[v + 1], d[v + 2]));
  if (deltas.every((d) => d.lengthSq() < 1e-12)) {
    ctx.bones[BONE.head].add(object);
    return;
  }
  // (A mesh's onBeforeRender runs after the renderer took its matrix: bring it up to date, as the teeth do.)
  const follow = () => {
    const k = ctx.influences();
    object.position.copy(rest);
    if (k) deltas.forEach((d, i) => object.position.addScaledVector(d, k[i] ?? 0));
    object.updateMatrixWorld();
  };
  object.traverse((o) => {
    if ((o as THREE.Mesh).isMesh) o.onBeforeRender = follow;
  });
  ctx.bones[BONE.head].add(object);
}

/** A rotation that turns +Z to `normal` (a stud's face, a ring's opening). */
export function facing(normal: V3): THREE.Quaternion {
  return new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 0, 1), new THREE.Vector3(...normal).normalize());
}

/**
 * A rotation for a ring through the skin at a pin: the ring (made in the XY plane) stands in the
 * plane holding the skin's normal and `along` (down for a hanging ring), so it passes through.
 */
export function throughSkin(normal: V3, along: V3 = [0, -1, 0]): THREE.Quaternion {
  const n = new THREE.Vector3(...normal).normalize();
  const a = new THREE.Vector3(...along);
  a.addScaledVector(n, -a.dot(n)).normalize();
  const axis = new THREE.Vector3().crossVectors(n, a).normalize();
  const m = new THREE.Matrix4().makeBasis(n, a, axis);
  return new THREE.Quaternion().setFromRotationMatrix(m);
}
