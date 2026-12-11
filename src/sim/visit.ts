import { isGuest, welcome } from "./households";
import { chunkContaining, STRUCTURES } from "./layout";
import type { Agent, World } from "./types";

/** Just inside a house's front door, where someone who was asked in comes to stand. */
export function doorInside(chunkId: string): { x: number; z: number } | null {
  const home = STRUCTURES.find((item) => item.id === chunkId && item.kind === "house" && item.doorX !== null);
  if (!home || home.doorX === null) return null;
  const south = home.minZ >= 0;
  return { x: home.doorX, z: south ? home.minZ + 0.75 : home.maxZ - 0.75 };
}

/**
 * The actor is at their own house, and that household already knows the neighbor.
 * Someone unknown is not asked in. A person who already lives there is not a guest.
 */
export function canAskIn(world: World, actor: Agent, guest: Agent): boolean {
  if (actor.id === guest.id || actor.householdId === guest.householdId) return false;
  if (isGuest(world, guest.id, actor.householdId)) return false;
  if (chunkContaining(actor.x, actor.z)?.id !== actor.homeChunkId) return false;
  return welcome(world, guest, actor.householdId);
}
