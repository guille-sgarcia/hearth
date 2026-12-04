import * as THREE from 'three';

import { floorRest } from './stories.ts';

const box = new THREE.Box3();
const seat = new THREE.Vector3();

/**
 * Drop or lift a moved piece until its lowest point sits on the finished floor.
 * A wall-mounted piece (the hood) keeps the height it was given.
 * Parent Y is the shell, so a foundation raises the floor with the house.
 */
export function settlePieceBase(object: THREE.Object3D, story = 0): void {
  if (object.userData.hearth_mount === 'wall') return;
  object.updateWorldMatrix(true, true);
  box.setFromObject(object);
  if (!Number.isFinite(box.min.y)) return;
  const parentY = object.parent ? object.parent.getWorldPosition(seat).y : 0;
  const delta = parentY + floorRest(story) - box.min.y;
  if (Math.abs(delta) < 0.004) return;
  object.position.y += delta;
}
