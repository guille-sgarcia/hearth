import { describe, expect, it } from "vitest";
import { applyTick, captureTick } from "../src/sim/live-tick";
import { createWorld } from "../src/sim/world";

describe("live tick", () => {
  it("copies a step onto the world the view already holds", () => {
    const world = createWorld(1);
    const player = world.agents.find((agent) => agent.role === "player");
    if (!player) throw new Error("no player");
    const appearance = player.appearance;
    const tick = captureTick(world, 1, ["The path is blocked"], 0);
    player.x += 4;
    applyTick(world, tick);
    expect(player.x).toBe(tick.agents.find((agent) => agent.id === player.id)?.x);
    expect(player.appearance).toBe(appearance);
    expect(tick.notices).toEqual(["The path is blocked"]);
  });
});
