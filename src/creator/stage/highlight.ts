/**
 * A soft glow over the hovered region: translucent capsules (or spheres) laid over the region's
 * place on both sides, drawn on top of the figure with additive light. When the figure can list a
 * region's vertices (WP5 `regionVertices`) this can tint those instead.
 */
import * as THREE from "three";
import type { Figure } from "../../view/figure/build";
import type { RegionPlace } from "../regions";
import { placeWorld, worldLength } from "./sculpt";

export type Highlight = {
  object: THREE.Object3D;
  /** Glow these places (null hides it). Call every frame while shown: it follows the pose. */
  show(figure: Figure | null, places: readonly { at: RegionPlace; sides: readonly (1 | -1)[] }[] | null): void;
  dispose(): void;
};

export function createHighlight(colour = "#ffd9a0"): Highlight {
  const group = new THREE.Group();
  group.name = "highlight";
  group.renderOrder = 10;
  const material = new THREE.MeshBasicMaterial({
    color: colour, transparent: true, opacity: 0.22, depthTest: false, depthWrite: false, blending: THREE.AdditiveBlending,
  });
  const ball = new THREE.SphereGeometry(1, 20, 14);
  const tube = new THREE.CylinderGeometry(1, 1, 1, 20, 1, true);
  const pool: THREE.Mesh[] = [];
  const pts = [new THREE.Vector3(), new THREE.Vector3()];
  const mid = new THREE.Vector3();
  const up = new THREE.Vector3(0, 1, 0);
  const dir = new THREE.Vector3();

  const mesh = (i: number, geometry: THREE.BufferGeometry): THREE.Mesh => {
    let m = pool[i];
    if (!m) {
      m = new THREE.Mesh(geometry, material);
      m.renderOrder = 10;
      m.frustumCulled = false;
      pool[i] = m;
      group.add(m);
    }
    m.geometry = geometry;
    m.visible = true;
    return m;
  };

  return {
    object: group,
    show(figure, places) {
      let used = 0;
      if (figure && places) {
        for (const { at, sides } of places) {
          for (const side of sides) {
            const p = placeWorld(figure, at, side, pts);
            const r = worldLength(figure, at.radius) * 1.15;
            if (p.length === 1) {
              const m = mesh(used++, ball);
              m.position.copy(p[0]);
              m.quaternion.identity();
              m.scale.setScalar(r);
            } else {
              // A capsule: a tube with a ball at each end.
              mid.addVectors(p[0], p[1]).multiplyScalar(0.5);
              dir.subVectors(p[1], p[0]);
              const len = dir.length();
              const t = mesh(used++, tube);
              t.position.copy(mid);
              t.quaternion.setFromUnitVectors(up, dir.normalize());
              t.scale.set(r, len, r);
              for (const end of p) {
                const m = mesh(used++, ball);
                m.position.copy(end);
                m.quaternion.identity();
                m.scale.setScalar(r);
              }
            }
          }
        }
      }
      for (let i = used; i < pool.length; i++) pool[i].visible = false;
      group.visible = used > 0;
    },
    dispose() {
      ball.dispose();
      tube.dispose();
      material.dispose();
      group.clear();
    },
  };
}
