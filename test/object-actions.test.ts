import { describe, expect, it } from "vitest";
import { cancelAction, dropQueued, queueUse } from "../src/sim/actions";
import { sampleClip } from "../src/view/action-clip";
import { EXIT_SECONDS, offersFor } from "../src/sim/object-actions";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import type { World } from "../src/sim/types";

function playerOf(world: World) {
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) throw new Error("missing player");
  return player;
}

/** Keep the other residents from taking the bed while the test drives the player. */
function parkOthers(world: World, exceptId: string): void {
  for (const agent of world.agents) {
    if (agent.id === exceptId) continue;
    agent.action = { type: "talk", partnerId: exceptId, remaining: 8000 };
    agent.socialCooldown = 400;
    agent.queue = [];
  }
  for (const object of world.objects) {
    if (object.occupantId && object.occupantId !== exceptId) object.occupantId = null;
  }
}

describe("object actions", () => {
  it("offers a lie-down on a bed, a sit on a seat, and a meal at a table", () => {
    const world = createWorld(1);
    const bed = world.objects.find((object) => object.kind === "bed");
    const seat = world.objects.find((object) => object.kind === "sofa");
    const table = world.objects.find((object) => object.kind === "counter");
    const larder = world.objects.find((object) => object.kind === "fridge");
    if (!bed || !seat || !table || !larder) throw new Error("missing household pieces");
    expect(offersFor(bed).map((offer) => offer.label)).toEqual(["Sleep", "Nap"]);
    expect(offersFor(seat).map((offer) => offer.label)).toContain("Sit");
    expect(offersFor(table).map((offer) => offer.label)).toEqual(["Eat here", "Prepare"]);
    expect(offersFor(larder).map((offer) => offer.label)).toContain("Take a meal");
    const lying = sampleClip("sleep", 1);
    const standing = sampleClip("sleep", 0);
    expect(standing.pitch).toBeLessThan(0.2);
    expect(lying.to).toBe("sleep");
    expect(lying.pitch).toBeGreaterThan(1.2);
    expect(sampleClip("sit", 1).to).toBe("sit");
  });

  it("queues a use, occupies the object, and frees it when cancelled", () => {
    const world = createWorld(2);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    cancelAction(world, mira);
    const bed = world.objects.find((object) => object.id === "ash-bed");
    const sofa = world.objects.find((object) => object.id === "ash-sofa");
    if (!bed || !sofa) throw new Error("missing ash furniture");
    mira.x = bed.useX;
    mira.z = bed.useZ;
    mira.story = bed.story ?? 0;

    const slept = queueUse(world, mira, bed.id, "sleep");
    expect(slept.ok).toBe(true);
    expect(bed.occupantId).toBe(mira.id);
    expect(mira.action?.type === "go" || mira.action?.type === "use").toBe(true);

    const waited = queueUse(world, mira, sofa.id, "sit");
    expect(waited.ok).toBe(true);
    expect(mira.queue?.map((item) => item.label)).toEqual(["Sit"]);
    expect(sofa.occupantId).toBeNull();
    expect(bed.occupantId).toBe(mira.id);

    const guest = world.agents.find((agent) => agent.id === "jonah");
    if (!guest) throw new Error("missing jonah");
    const refused = queueUse(world, guest, bed.id, "nap");
    expect(refused.ok).toBe(false);

    simulate(world, 0.25);
    expect(bed.occupantId).toBe(mira.id);
    expect(mira.action?.type).toBe("use");
    if (mira.action?.type === "use") expect(mira.action.stage).toBe("enter");

    dropQueued(mira, 0);
    expect(mira.queue).toEqual([]);
    expect(bed.occupantId).toBe(mira.id);

    cancelAction(world, mira);
    expect(mira.action).toBeNull();
    expect(mira.queue).toEqual([]);
    expect(bed.occupantId).toBeNull();
    expect(sofa.occupantId).toBeNull();
  });

  it("keeps the bed while the sleeper gets up, then frees it", () => {
    const world = createWorld(3);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    const bed = world.objects.find((object) => object.id === "ash-bed");
    if (!bed) throw new Error("missing bed");
    bed.occupantId = mira.id;
    mira.x = bed.useX;
    mira.z = bed.useZ;
    mira.action = {
      type: "use",
      objectId: bed.id,
      verb: "sleep",
      label: "Nap",
      remaining: 0.04,
      stage: "hold",
      stageTime: 0,
      untilRested: false,
    };
    simulate(world, 0.2);
    expect(bed.occupantId).toBe(mira.id);
    expect(mira.action?.type).toBe("use");
    if (mira.action?.type === "use") expect(mira.action.stage).toBe("exit");
    simulate(world, EXIT_SECONDS.sleep + 0.15);
    expect(mira.action).toBeNull();
    expect(bed.occupantId).toBeNull();
  });
});
