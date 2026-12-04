import { worldScale } from "../view/figure/person";
import { BODY_SLIDERS, type Appearance } from "./appearance";
import type { Agent, World } from "./types";

const RADIUS = new Map<string, number>();

/** [constant, weight, muscle, shoulders, chest, hips, waist] for each frame, in unscaled metres. */
const GIRTH_FIT = {
  feminine: [0.1726, 0.0283, 0.0136, 0.0198, -0.0017, 0.0167, 0.0071],
  masculine: [0.213, 0.0263, 0.0254, 0.0383, 0.0024, 0.002, 0.0003],
} as const;
const SEAT_FIT = {
  feminine: [0.1425, 0.0323, -0.0079, -0.0015, -0.001, 0.0738, -0.0001],
  masculine: [0.1432, 0.0305, 0.0041, -0.0005, -0.0003, 0.062, 0.0028],
} as const;

function fit(c: readonly number[], look: Appearance): number {
  return c[0] + c[1] * look.weight + c[2] * look.muscle + c[3] * look.shoulders + c[4] * look.chest + c[5] * look.hips + c[6] * look.waist;
}

/**
 * Standing exclusion radius in metres.
 *
 * The widest of the torso (hips, seat, chest, shoulder cap), then the hem of a
 * skirt or dress when that garment is wider than the body. The figure is built
 * on the MakeHuman mesh, which the sim does not load: these are least-squares
 * fits (within about 2 cm) of the shaped person's measurements against the
 * body sliders, made from src/view/figure/person.ts's shapePerson. Two people stay at least
 * the sum of their radii apart, so they cannot occupy the same spot.
 */
export function bodyRadius(look: Appearance): number {
  const key = `${look.frame}|${look.topStyle}|${look.bottomStyle}|${BODY_SLIDERS.map((slider) => look[slider]).join(",")}`;
  const cached = RADIUS.get(key);
  if (cached !== undefined) return cached;
  const frame = look.frame === "masculine" ? "masculine" : "feminine";
  const seatHalf = fit(SEAT_FIT[frame], look);
  let girth = Math.max(fit(GIRTH_FIT[frame], look), seatHalf);
  // A skirt's or a dress's hem stands out from the seat.
  if (look.bottomStyle === "skirt") girth = Math.max(girth, (seatHalf + 0.014) * 1.3);
  else if (look.bottomStyle === "mini") girth = Math.max(girth, (seatHalf + 0.014) * 1.06);
  else if (look.topStyle === "dress") girth = Math.max(girth, (seatHalf + 0.012) * 0.98);
  const radius = (girth + 0.01) * worldScale(look);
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
