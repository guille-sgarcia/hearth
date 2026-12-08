import * as THREE from "three";
import type { Agent } from "../sim/types";
import type { Rig } from "./character";

const _box = new THREE.Box3();
const _hit = new THREE.Vector3();
const _feet = new THREE.Vector3();

/**
 * The person under the pointer, other than the one being played.
 * A box around the body counts, so a click still lands before the figure has finished building.
 */
export function pickPerson(
  raycaster: THREE.Raycaster,
  agents: readonly Agent[],
  characters: ReadonlyMap<string, Rig>,
): { id: string; distance: number } | null {
  let best: { id: string; distance: number } | null = null;
  for (const agent of agents) {
    if (agent.role === "player") continue;
    const rig = characters.get(agent.id);
    if (rig) rig.wrapper.getWorldPosition(_feet);
    else _feet.set(agent.x, 0, agent.z);
    _box.min.set(_feet.x - 0.42, _feet.y, _feet.z - 0.42);
    _box.max.set(_feet.x + 0.42, _feet.y + 1.85, _feet.z + 0.42);
    const hit = raycaster.ray.intersectBox(_box, _hit);
    if (!hit) continue;
    const distance = hit.distanceTo(raycaster.ray.origin);
    if (!best || distance < best.distance) best = { id: agent.id, distance };
  }
  return best;
}
