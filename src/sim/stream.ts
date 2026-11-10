import { CHUNKS, distanceToAabb, PLAY_STREAM_MARGIN, PLAY_STREAM_RADIUS } from "./layout";
import type { World } from "./types";

/**
 * Streaming never creates a second world and never moves an agent between
 * "lots". It only chooses which chunks of the one city are resident.
 * Enter within `radius`, leave beyond `radius + margin` so a doorway
 * does not flicker.
 */
export function nextActiveChunks(
  current: readonly string[],
  x: number,
  z: number,
  radius = PLAY_STREAM_RADIUS,
  margin = PLAY_STREAM_MARGIN,
): string[] {
  const keep = radius + margin;
  const active: string[] = [];
  for (const chunk of CHUNKS) {
    const distance = distanceToAabb(x, z, chunk.bounds);
    const was = current.includes(chunk.id);
    if (distance <= radius || (was && distance <= keep)) active.push(chunk.id);
  }
  return active;
}

export function applyStream(world: World, radius = PLAY_STREAM_RADIUS, margin = PLAY_STREAM_MARGIN): string[] {
  const player = world.agents.find((agent) => agent.role === "player") ?? world.agents[0];
  const next = nextActiveChunks(world.activeChunks, player.x, player.z, radius, margin);
  world.activeChunks = next;
  return next;
}
