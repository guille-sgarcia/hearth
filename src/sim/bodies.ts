import { planBody } from "../view/figure/body";
import { BODY_SLIDERS, type Appearance } from "./appearance";
import type { Agent, World } from "./types";

const RADIUS = new Map<string, number>();

/**
 * Standing exclusion radius in metres.
 *
 * Taken from the torso the sculpt already builds (hips, seat, chest, shoulder
 * cap), then the hem of a skirt or dress when that garment is wider than the
 * body. The mesh is not changed. Two people stay at least the sum of their
 * radii apart, so they cannot occupy the same spot.
 */
export function bodyRadius(look: Appearance): number {
  const key = `${look.frame}|${look.topStyle}|${look.bottomStyle}|${BODY_SLIDERS.map((slider) => look[slider]).join(",")}`;
  const cached = RADIUS.get(key);
  if (cached !== undefined) return cached;
  const marks = planBody(look).marks;
  const cap = marks.armRadius * (0.94 + 0.2 * marks.muscle);
  const shoulder = Math.hypot(marks.shoulder[0], marks.shoulder[2]) + cap;
  let girth = Math.max(marks.hipHalf, marks.seatHalf, marks.chestHalf, shoulder);
  // Hem radii match the lofts in src/view/figure/outfit.ts.
  if (look.bottomStyle === "skirt") girth = Math.max(girth, (marks.seatHalf + 0.014) * 1.3);
  else if (look.bottomStyle === "mini") girth = Math.max(girth, (marks.seatHalf + 0.014) * 1.06);
  else if (look.topStyle === "dress") girth = Math.max(girth, (marks.seatHalf + 0.012) * 0.98);
  const radius = (girth + 0.01) * marks.scale;
  RADIUS.set(key, radius);
  return radius;
}

/** Centre-to-centre distance that keeps two standing bodies from overlapping. */
export function bodyClearance(a: Appearance, b: Appearance): number {
  return bodyRadius(a) + bodyRadius(b);
}

/** True when `agent` standing at `(x, z)` would occupy `other`'s body. */
export function bodiesOverlap(agent: Agent, other: Agent, x = agent.x, z = agent.z): boolean {
  if (agent.id === other.id) return false;
  if ((agent.story ?? 0) !== (other.story ?? 0)) return false;
  const need = bodyClearance(agent.appearance, other.appearance);
  const dx = x - other.x;
  const dz = z - other.z;
  return dx * dx + dz * dz < need * need;
}

export function blockedByBody(world: World, agent: Agent, x: number, z: number): boolean {
  return world.agents.some((other) => bodiesOverlap(agent, other, x, z));
}

/** True when another standing body is against `agent`, within one walk slice. */
export function touchingBody(agent: Agent, other: Agent, slack = 0.08): boolean {
  if (agent.id === other.id) return false;
  if ((agent.story ?? 0) !== (other.story ?? 0)) return false;
  const need = bodyClearance(agent.appearance, other.appearance) + slack;
  const dx = agent.x - other.x;
  const dz = agent.z - other.z;
  return dx * dx + dz * dz <= need * need;
}
