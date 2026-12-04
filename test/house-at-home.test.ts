import { describe, expect, it } from "vitest";
import { queueUse, stopAction, takeNotices } from "../src/sim/actions";
import { bodyClearance } from "../src/sim/bodies";
import { offersFor } from "../src/sim/object-actions";
import { simulate } from "../src/sim/simulate";
import type { Agent, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";

const ASH = createWorld(1).objects.filter((object) => object.id.startsWith("ash-"));

/** A fresh house with `id` as the player, standing idle in the hallway while the others get going. */
function homeWith(id: string, warm: number): { world: World; me: Agent } {
  const world = createWorld(1);
  for (const agent of world.agents) agent.role = agent.id === id ? "player" : "resident";
  const me = world.agents.find((agent) => agent.id === id)!;
  me.x = 10.5;
  me.z = 8.2;
  me.action = null;
  me.queue = [];
  for (let t = 0; t < warm; t += 0.05) simulate(world, 0.05);
  return { world, me };
}

const action = (agent: Agent): Agent["action"] => agent.action;

describe("Ash House with the household at home", () => {
  it("lets the player click every piece from the hallway and reach its hold, whoever comes to chat", () => {
    const misses: string[] = [];
    let walks = 0;
    for (const id of ["mira", "jonah"]) {
      for (const warm of [8, 40, 90, 150, 240]) {
        for (const piece of ASH) {
          for (const offer of offersFor(piece)) {
            if (offer.light !== undefined) continue;
            const { world, me } = homeWith(id, warm);
            const result = queueUse(world, me, piece.id, offer.id);
            if (!result.ok) {
              // Someone else already has it: that is a fair answer, not a miss.
              if (/using|already/i.test(result.reason)) continue;
              misses.push(`${id} ${warm}s ${piece.id}/${offer.id}: ${result.reason}`);
              continue;
            }
            walks++;
            let held = false;
            let overlaps = 0;
            for (let t = 0; t < 240; t += 0.05) {
              simulate(world, 0.05);
              const now = action(me);
              // (A few centimetres as someone steps off a piece beside the walk is not walking into them,
              // and nor is crossing the loft over someone on the floor below.)
              if (now?.type === "go" && world.agents.some((other) => other.id !== me.id && (other.story ?? 0) === (me.story ?? 0) && Math.hypot(other.x - me.x, other.z - me.z) < bodyClearance(me.appearance, other.appearance) - 0.05)) overlaps++;
              if (now?.type === "use" && now.objectId === piece.id && now.stage === "hold") {
                held = true;
                break;
              }
              if (!now && (me.queue ?? []).length === 0) break;
            }
            const told = takeNotices(world);
            // A walk that gives up must say why, and only for someone standing in the way.
            if (!held && told.length === 0) misses.push(`${id} ${warm}s ${piece.id}/${offer.id}: ended ${action(me)?.type ?? "idle"} at ${me.x.toFixed(2)},${me.z.toFixed(2)} with no word`);
            else if (!held && !told.some((line) => /in the way/.test(line))) misses.push(`${id} ${warm}s ${piece.id}/${offer.id}: ${told.join("; ")}`);
            if (overlaps > 0) misses.push(`${id} ${warm}s ${piece.id}/${offer.id}: walked into someone ${overlaps} times`);
          }
        }
      }
    }
    expect(misses).toEqual([]);
    expect(walks).toBeGreaterThan(150);
  }, 900000);

  it("starts a use queued while stepping aside once the step ends", () => {
    const { world, me } = homeWith("jonah", 0);
    // A short step to one side (as when someone comes over), with nothing after it.
    me.action = { type: "go", waypoints: [{ x: 10.53, z: 9.06, story: 0 }], next: { type: "idle" }, stuck: 0 };
    expect(queueUse(world, me, "ash-fridge", "snack").ok).toBe(true);
    let started = false;
    for (let t = 0; t < 30 && !started; t += 0.05) {
      simulate(world, 0.05);
      const now = action(me);
      started = (now?.type === "go" && now.next.type === "use" && now.next.objectId === "ash-fridge") || (now?.type === "use" && now.objectId === "ash-fridge");
    }
    expect(started).toBe(true);
  });

  it("starts a use queued during a chat once the chat ends", () => {
    const world = createWorld(1);
    const me = world.agents.find((agent) => agent.role === "player")!;
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    me.x = 10.5;
    me.z = 8.2;
    jonah.x = 11.0;
    jonah.z = 8.2;
    jonah.action = { type: "talk", partnerId: me.id, remaining: 1 };
    me.action = { type: "talk", partnerId: jonah.id, remaining: 1 };
    jonah.queue = [{ objectId: "ash-stereo", verb: "sit", clip: "listen", label: "Listen", hold: 4 }];
    for (let t = 0; t < 2 && action(jonah)?.type === "talk"; t += 0.05) simulate(world, 0.05);
    expect(action(jonah)?.type).toBe("go");
    expect((jonah.queue ?? []).length).toBe(0);
  });

  it("never throws away the player's walk when someone comes over to chat", () => {
    const world = createWorld(1);
    const me = world.agents.find((agent) => agent.role === "player")!;
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    me.x = 10.5;
    me.z = 8.2;
    jonah.x = 11.2;
    jonah.z = 8.2;
    jonah.needs.social = 5;
    jonah.socialCooldown = 0;
    jonah.action = { type: "go", waypoints: [], next: { type: "talk", partnerId: me.id }, stuck: 0 };
    expect(queueUse(world, me, "ash-bedroom-bookcase", "read").ok).toBe(true);
    const queued = me.action;
    simulate(world, 0.05);
    expect(action(me)?.type).toBe("go");
    expect(action(me)).toBe(queued);
    expect(action(jonah)?.type).not.toBe("talk");
  });

  it("ends a chat the player is in when they click a piece, and goes", () => {
    const world = createWorld(1);
    const me = world.agents.find((agent) => agent.role === "player")!;
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    me.x = 10.5;
    me.z = 8.2;
    jonah.x = 11.0;
    jonah.z = 8.2;
    jonah.action = { type: "talk", partnerId: me.id, remaining: 12 };
    me.action = { type: "talk", partnerId: jonah.id, remaining: 12 };
    expect(queueUse(world, me, "ash-stereo", "listen").ok).toBe(true);
    expect(action(me)?.type).toBe("go");
    expect(action(jonah)?.type).not.toBe("talk");
    stopAction(world, me);
    expect(me.action).toBeNull();
  });
});
