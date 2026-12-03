/**
 * How people change clothes in the sim. Changes happen only at action boundaries (going to bed,
 * waking, starting or leaving a shift, starting an activity), never every frame: a change costs
 * the view a figure rebuild.
 *
 * | Situation                                   | Occasion  |
 * |---------------------------------------------|-----------|
 * | `use` with verb `sleep`                     | sleep     |
 * | `shift` at a WorkSite with `dress: "active"`| active    |
 * | anything else                               | everyday  |
 *
 * A player's own choice ("Change into", reason "player") sets `dressLock`: context leaves the
 * person in that occasion until they next go to sleep (at most one day). Going to sleep always
 * changes into sleepwear and clears the lock.
 *
 * The outfit within an occasion: the first when `look.rotate` is "first", else a random one from
 * the world's rng that is not the one worn last time (when there is a choice). With one outfit
 * per occasion no random number is drawn, so the world's stream is untouched.
 */
import { setWearing } from "./look/apply";
import { streamFrom } from "./look/rand";
import type { Occasion } from "./look/types";
import type { Agent, World } from "./types";
import { workSiteById } from "./workplaces";

export type DressReason = "wake" | "sleep" | "shift" | "context" | "player";

/** How long a player's choice holds against context, at most (sim minutes). */
export const PLAYER_LOCK_MINUTES = 24 * 60;

function now(world: World): number {
  return world.clock.day * 1440 + world.clock.minute;
}

/** Which occasion fits what the agent is doing now. Pure. */
export function occasionFor(world: World, agent: Agent): Occasion {
  void world;
  const action = agent.action;
  if (action?.type === "use" && action.verb === "sleep") return "sleep";
  if (action?.type === "shift") return workSiteById(action.workplaceId)?.dress ?? "everyday";
  return "everyday";
}

/** True while a player's choice holds against context. */
export function dressLocked(world: World, agent: Agent): boolean {
  return typeof agent.dressLock === "number" && agent.dressLock > now(world);
}

/**
 * Change into what fits the current action (occasionFor), unless a player's choice holds; sleep
 * always wins. `next` defaults to the world's rng (its state is written back). Returns true when
 * the person changed.
 */
export function redress(world: World, agent: Agent, next?: () => number): boolean {
  const occasion = occasionFor(world, agent);
  if (occasion === "sleep") return changeInto(world, agent, "sleep", "sleep", undefined, next);
  if (dressLocked(world, agent)) return false;
  return changeInto(world, agent, occasion, "context", undefined, next);
}

/**
 * Change into `occasion` (a no-op when already in it, unless `outfitId` names another outfit of
 * it). Updates agent.wearing, agent.lastWorn and agent.appearance. Returns true when the person
 * changed. Reason "player" also locks the choice against context until the next sleep; "sleep"
 * clears any lock.
 */
export function changeInto(
  world: World, agent: Agent, occasion: Occasion, reason: DressReason, outfitId?: string, next?: () => number,
): boolean {
  if (reason === "sleep") delete agent.dressLock;
  if (reason === "player") agent.dressLock = now(world) + PLAYER_LOCK_MINUTES;
  const list = agent.look.outfits[occasion];
  if (!list || list.length === 0) return false;
  const named = outfitId === undefined ? undefined : list.find((o) => o.id === outfitId);
  if (agent.wearing.occasion === occasion && (named === undefined || named.id === agent.wearing.outfit)) {
    if (list.some((o) => o.id === agent.wearing.outfit)) return false;
  }
  let chosen = named;
  if (!chosen) {
    if (agent.look.rotate === "first" || list.length === 1) chosen = list[0];
    else {
      const last = agent.lastWorn?.[occasion];
      const pool = list.filter((o) => o.id !== last);
      const from = pool.length > 0 ? pool : list;
      let roll: number;
      if (next) roll = next();
      else {
        const stream = streamFrom(world.rng);
        roll = stream.next();
        world.rng = stream.state();
      }
      chosen = from[Math.floor(roll * from.length) % from.length];
    }
  }
  agent.lastWorn = { ...agent.lastWorn, [occasion]: chosen.id };
  setWearing(agent, { occasion, outfit: chosen.id });
  return true;
}
