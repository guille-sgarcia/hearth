import { runningActivities } from "./channels";
import type { Agent, Relationship, World } from "./types";

export function pairKey(a: string, b: string): [string, string] {
  return a < b ? [a, b] : [b, a];
}

export function findRelationship(world: World, a: string, b: string): Relationship | undefined {
  const [lo, hi] = pairKey(a, b);
  return world.relationships.find((rel) => rel.a === lo && rel.b === hi);
}

export function affinityBetween(world: World, a: string, b: string): number {
  return findRelationship(world, a, b)?.affinity ?? 0;
}

export function shiftAffinity(world: World, a: string, b: string, delta: number): number {
  const [lo, hi] = pairKey(a, b);
  let rel = world.relationships.find((item) => item.a === lo && item.b === hi);
  if (!rel) {
    rel = { a: lo, b: hi, affinity: 0, talks: 0 };
    world.relationships.push(rel);
  }
  rel.affinity = Math.max(-100, Math.min(100, rel.affinity + delta));
  if (delta > 0) rel.talks += 1;
  return rel.affinity;
}

export function bondLabel(affinity: number): string {
  if (affinity < 8) return "Distant";
  if (affinity < 28) return "Acquaintance";
  if (affinity < 52) return "Familiar";
  if (affinity < 74) return "Friendly";
  return "Close";
}

export function willAcceptTalk(world: World, guest: Agent, host: Agent): boolean {
  // Someone busy is not drawn into a chat: at something, on the way to something, with a list
  // waiting, at work, or walking where the player sent them.
  if (isBusy(host)) return false;
  const affinity = affinityBetween(world, guest.id, host.id);
  if (host.needs.energy < 18 || host.needs.hunger < 16) return false;
  if (affinity >= 48) return true;
  if (host.needs.social < 48) return true;
  if (affinity < 8 && host.needs.social > 55) return false;
  return host.needs.social < 70;
}

export function relationshipsFor(world: World, agentId: string): { other: Agent; affinity: number; talks: number }[] {
  const rows: { other: Agent; affinity: number; talks: number }[] = [];
  for (const other of world.agents) {
    if (other.id === agentId) continue;
    const rel = findRelationship(world, agentId, other.id);
    rows.push({ other, affinity: rel?.affinity ?? 0, talks: rel?.talks ?? 0 });
  }
  rows.sort((a, b) => b.affinity - a.affinity);
  return rows;
}

/**
 * At something, headed for something, with a list waiting, or at work. Standing about, ambling,
 * looking for company or already chatting is not busy: a chat can be joined or changed.
 */
export function isBusy(agent: Agent): boolean {
  if ((agent.queue?.length ?? 0) > 0) return true;
  for (const action of runningActivities(agent)) {
    if (action.type === "use" || action.type === "shift" || action.type === "ride") return true;
    if (action.type === "go" && (action.next.type === "use" || action.next.type === "shift" || action.next.type === "visit" || action.next.type === "board" || action.next.type === "arrive")) return true;
    // A walk the player asked for is theirs until it ends. A resident's wander is not.
    if (action.type === "go" && agent.role === "player" && action.next.type === "idle") return true;
  }
  return false;
}
