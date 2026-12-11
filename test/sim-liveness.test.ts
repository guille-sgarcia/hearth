import { describe, expect, it } from "vitest";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import { beginIntent, cancelAction, progressAction } from "../src/sim/actions";
import { runningActivities } from "../src/sim/channels";
import { doorStep, leaveGuest, switchHousehold } from "../src/sim/households";

describe("residents keep living", () => {
  it("never stand for good on a walk that has arrived, over a day and a half", () => {
    const world = createWorld(7);
    world.clock.timeScale = 1.5;
    const stuckSince = new Map<string, number>();
    let worst = 0;
    for (let m = 0; m < 1440 * 1.5; m += 1) {
      for (let k = 0; k < 14; k++) simulate(world, 0.05);
      for (const agent of world.agents) {
        if (agent.role === "player") continue;
        const arrived = runningActivities(agent).some((action) => action.type === "go" && action.waypoints.length === 0);
        if (!arrived) stuckSince.delete(agent.id);
        else {
          if (!stuckSince.has(agent.id)) stuckSince.set(agent.id, m);
          worst = Math.max(worst, m - (stuckSince.get(agent.id) ?? m));
        }
      }
    }
    // (A walk ends within its own substep when it arrives: a few minutes is already a freeze.)
    expect(worst).toBeLessThan(5);
    // And they look after themselves: nobody's hunger has run out.
    for (const agent of world.agents) if (agent.role !== "player") expect(agent.needs.hunger).toBeGreaterThan(0);
  }, 60000);

  it("ends a walk to a neighbour's door in the visit, once", () => {
    const world = createWorld(4);
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    leaveGuest(world, "jonah");
    const door = doorStep("birch-house")!;
    jonah.x = door.x + 3;
    jonah.z = door.z;
    jonah.action = null;
    delete jonah.channels;
    beginIntent(world, jonah, { type: "visit", hostHouseholdId: "birch" });
    const before = jonah.memory.length;
    for (let i = 0; i < 400; i++) progressAction(world, jonah, 0.05, 0.075);
    expect(jonah.action).toBeNull();
    expect(jonah.memory.length - before).toBe(1);
  });

  it("lets go of the piece the new player was walking to when the played home switches", () => {
    const world = createWorld(7);
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    cancelAction(world, adele);
    beginIntent(world, adele, { type: "eat", objectId: "birch-cupboard" });
    const cupboard = world.objects.find((object) => object.id === "birch-cupboard")!;
    if (cupboard.occupantId !== "adele") return;
    switchHousehold(world, "birch");
    for (let i = 0; i < 14 * 60; i++) simulate(world, 0.05);
    if (adele.role === "player" && !adele.action) expect(cupboard.occupantId).toBeNull();
  });
});
