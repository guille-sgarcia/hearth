import * as THREE from "three";
import type { Appearance } from "../src/sim/appearance";
import { buildFigure, type Figure } from "../src/view/figure/build";

/**
 * Real figures for contact tests: built on the MakeHuman mesh (call loadHumanAsset first) and
 * measured on their skinned vertices, posed as the game draws them.
 */
const built = new Map<string, Figure>();

export function figureFor(name: string, look: Appearance): Figure {
  let figure = built.get(name);
  if (!figure) {
    figure = buildFigure(look);
    built.set(name, figure);
  }
  return figure;
}

/** The figure in a wrapper, as a rig holds it. */
export function wrapped(figure: Figure): THREE.Group {
  const wrapper = new THREE.Group();
  figure.group.parent?.remove(figure.group);
  wrapper.add(figure.group);
  return wrapper;
}

export type PosedVertex = {
  /** Where the vertex stands at rest, metres before the figure's scale (the plan's frame). */
  rest: THREE.Vector3;
  /** Where it is now, in world space. */
  world: THREE.Vector3;
  /** The bone that moves it most. */
  bone: string;
};

/** Every skinned vertex of the figure (body, clothes, shoes), posed. */
export function posedVertices(figure: Figure): PosedVertex[] {
  const root = figure.group;
  let top: THREE.Object3D = root;
  while (top.parent) top = top.parent;
  top.updateMatrixWorld(true);
  const out: PosedVertex[] = [];
  const scale = figure.plan.marks.scale;
  root.traverse((obj) => {
    const mesh = obj as THREE.SkinnedMesh;
    if (!mesh.isSkinnedMesh || !mesh.skeleton || !mesh.visible) return;
    mesh.skeleton.update();
    const pos = mesh.geometry.getAttribute("position");
    const ids = mesh.geometry.getAttribute("skinIndex");
    const weights = mesh.geometry.getAttribute("skinWeight");
    for (let i = 0; i < pos.count; i++) {
      let best = 0;
      let bone = 0;
      for (let k = 0; k < 4; k++) {
        const w = weights.getComponent(i, k);
        if (w > best) {
          best = w;
          bone = ids.getComponent(i, k);
        }
      }
      // (The bind matrix carries it into the figure's scaled frame as it was bound, at rest.)
      const rest = new THREE.Vector3().fromBufferAttribute(pos, i).applyMatrix4(mesh.bindMatrix).divideScalar(scale);
      const world = new THREE.Vector3();
      mesh.getVertexPosition(i, world);
      world.applyMatrix4(mesh.matrixWorld);
      out.push({ rest, world, bone: mesh.skeleton.bones[bone].name });
    }
  });
  return out;
}

/** A world point in the figure group's frame, in metres (the group's scale applied). */
export function inGroup(figure: Figure, world: THREE.Vector3): THREE.Vector3 {
  const point = figure.group.worldToLocal(world.clone());
  return point.multiplyScalar(figure.group.scale.x || 1);
}
