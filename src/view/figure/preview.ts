/**
 * A fast, body-only preview of a shape change, for dragging a slider or sculpting on the person:
 * the skin is morphed to the new look in place (tens of milliseconds), while the clothes, hair,
 * eyes and the skeleton stay as built. The creator shows it during a drag and builds the figure
 * properly on release; `previewShape(figure, null)` puts the built skin back.
 */
import type * as THREE from "three";
import { renderLookOf, type Figure, type LookInput } from "./build";
import { humanAsset } from "./human";
import { shapePerson, worldScale } from "./person";

type Rest = { position: Float32Array; normal: Float32Array; scale: number };
const rests = new WeakMap<Figure, Rest>();

/**
 * Morph the figure's skin to `look`'s shape (null: back to the look it was built with). Returns
 * false when the figure has no skin to morph.
 */
export function previewShape(figure: Figure, look: LookInput | null): boolean {
  const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh | undefined;
  if (!body) return false;
  const position = body.geometry.getAttribute("position") as THREE.BufferAttribute;
  const normal = body.geometry.getAttribute("normal") as THREE.BufferAttribute;
  const P = position.array as Float32Array, N = normal.array as Float32Array;
  let rest = rests.get(figure);
  if (!look) {
    if (!rest) return true;
    P.set(rest.position);
    N.set(rest.normal);
    figure.group.scale.setScalar(rest.scale);
    rests.delete(figure);
  } else {
    if (!rest) {
      rest = { position: P.slice(), normal: N.slice(), scale: figure.group.scale.x };
      rests.set(figure, rest);
    }
    const full = renderLookOf(look);
    const person = shapePerson(full, figure.plan.marks.lift);
    const remap = humanAsset().remap;
    const W = person.human.positions, M = person.human.normals;
    // Each render vertex from its welded vertex. (The few the build pushed in under an open shoe's
    // upper come back out a few millimetres: they are hidden by the shoe all the same.)
    for (let r = 0; r < remap.length; r++) {
      const v = remap[r] * 3, at = r * 3;
      for (let a = 0; a < 3; a++) {
        P[at + a] = W[v + a];
        N[at + a] = M[v + a];
      }
    }
    figure.group.scale.setScalar(worldScale(full));
  }
  position.needsUpdate = true;
  normal.needsUpdate = true;
  body.geometry.computeBoundingSphere();
  return true;
}

/** Whether the figure is showing a preview rather than the shape it was built with. */
export function previewing(figure: Figure): boolean {
  return rests.has(figure);
}
