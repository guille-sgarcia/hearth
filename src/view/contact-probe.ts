import * as THREE from "three";

/**
 * The top of whatever stands under a point, measured on the drawn furniture: a ray straight down
 * from `from` (world y) at (x, z), the first visible surface it meets no lower than `to`. Null when
 * nothing is there. `objectId` names the piece being used: its own meshes are tried first, then the
 * rest of the scene (a desk's chair, a table's seat). Results are cached, so a pose can ask every
 * frame; the cache is keyed by where the piece stands and how it is turned, and let go on a build
 * edit, so a piece moved, turned or built round in build mode is measured anew. `ownOnly` measures
 * only the piece's own meshes (its front, not a flower bed or a rug before it).
 */
export type ContactProbe = ((objectId: string | null, x: number, z: number, from: number, to: number, ownOnly?: boolean) => number | null) & {
  /**
   * Bumped whenever what was measured may have changed (a build edit, or a piece's drawn root
   * replaced: a piece moved or turned is drawn anew a frame or more after the sim moves it). Plans
   * worked out from the probe are kept only while this stays the same.
   */
  generation?: number;
};

const _origin = new THREE.Vector3();
const _down = new THREE.Vector3(0, -1, 0);

function shown(object: THREE.Object3D): boolean {
  for (let at: THREE.Object3D | null = object; at; at = at.parent) if (!at.visible) return false;
  return true;
}

/**
 * A probe over `scene`. `pieces` finds a piece's own root by id (may be absent); `skip` is the set of
 * roots never measured (the people).
 */
export function createContactProbe(
  scene: THREE.Object3D,
  pieces: (id: string) => THREE.Object3D | undefined,
  skip: () => Iterable<THREE.Object3D>,
  where: (id: string) => { x: number; z: number; yaw?: number } | undefined,
  /** Bumped when the drawn pieces change (a build edit): everything measured before is let go. */
  revision: () => number = () => 0,
): ContactProbe {
  const ray = new THREE.Raycaster();
  const cache = new Map<string, number | null>();
  const hits: THREE.Intersection[] = [];
  const skipped = new Set<THREE.Object3D>();
  // Only meshes are measured (and only shown ones, never a person): the walk prunes hidden
  // branches and the people, and skips sprites, which cannot be hit without a camera.
  const visit = (object: THREE.Object3D): void => {
    if (!object.visible || skipped.has(object)) return;
    const mesh = object as THREE.Mesh;
    if (mesh.isMesh && !(object as unknown as THREE.Sprite).isSprite) mesh.raycast(ray, hits);
    for (const child of object.children) visit(child);
  };
  const first = (root: THREE.Object3D, to: number): number | null => {
    hits.length = 0;
    if (!shown(root)) return null;
    visit(root);
    let best: number | null = null;
    for (const hit of hits) if (hit.point.y >= to && (best === null || hit.point.y > best)) best = hit.point.y;
    return best;
  };
  let seen: number | null = null;
  /** The drawn root each piece was measured on (a redraw replaces it). */
  const drawn = new Map<string, THREE.Object3D | undefined>();
  const probe: ContactProbe = (objectId, x, z, from, to, ownOnly = false) => {
    const now = revision();
    if (now !== seen) {
      seen = now;
      cache.clear();
      drawn.clear();
      probe.generation = (probe.generation ?? 0) + 1;
    }
    if (objectId) {
      const root = pieces(objectId);
      if (!drawn.has(objectId)) drawn.set(objectId, root);
      else if (drawn.get(objectId) !== root) {
        // (Drawn anew since it was measured: what was measured against the old drawing is let go.)
        cache.clear();
        drawn.clear();
        drawn.set(objectId, root);
        probe.generation = (probe.generation ?? 0) + 1;
      }
    }
    const stand = objectId ? where(objectId) : undefined;
    const key = `${objectId ?? ""}${ownOnly ? "!" : ""}|${stand ? `${stand.x.toFixed(2)},${stand.z.toFixed(2)},${(stand.yaw ?? 0).toFixed(2)}` : ""}|${x.toFixed(2)},${z.toFixed(2)}|${from.toFixed(2)}|${to.toFixed(2)}`;
    const known = cache.get(key);
    if (known !== undefined) return known;
    skipped.clear();
    for (const root of skip()) skipped.add(root);
    ray.set(_origin.set(x, from, z), _down);
    ray.far = Math.max(0, from - to);
    const own = objectId ? pieces(objectId) : undefined;
    // (A piece hidden for now, on a story cut away from the view, is not measured, and nothing is kept.)
    if (own && !shown(own)) return null;
    let top = own ? first(own, to) : null;
    // (Only the piece itself when asked, unless it has no meshes of its own to measure.)
    if (top === null && !(ownOnly && own)) top = first(scene, to);
    if (cache.size > 4000) cache.clear();
    cache.set(key, top);
    return top;
  };
  probe.generation = 0;
  return probe;
}
