import * as THREE from "three";

/**
 * The top of whatever stands under a point, measured on the drawn furniture: a ray straight down
 * from `from` (world y) at (x, z), the first visible surface it meets no lower than `to`. Null when
 * nothing is there. `objectId` names the piece being used: its own meshes are tried first, then the
 * rest of the scene (a desk's chair, a table's seat). Results are cached, so a pose can ask every
 * frame; the cache is keyed by where the piece stands, so a piece moved in build mode is measured anew.
 */
export type ContactProbe = (objectId: string | null, x: number, z: number, from: number, to: number) => number | null;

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
  where: (id: string) => { x: number; z: number } | undefined,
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
  return (objectId, x, z, from, to) => {
    const stand = objectId ? where(objectId) : undefined;
    const key = `${objectId ?? ""}|${stand ? `${stand.x.toFixed(2)},${stand.z.toFixed(2)}` : ""}|${x.toFixed(2)},${z.toFixed(2)}|${from.toFixed(2)}|${to.toFixed(2)}`;
    const known = cache.get(key);
    if (known !== undefined) return known;
    skipped.clear();
    for (const root of skip()) skipped.add(root);
    ray.set(_origin.set(x, from, z), _down);
    ray.far = Math.max(0, from - to);
    const own = objectId ? pieces(objectId) : undefined;
    let top = own ? first(own, to) : null;
    if (top === null) top = first(scene, to);
    if (cache.size > 4000) cache.clear();
    cache.set(key, top);
    return top;
  };
}
