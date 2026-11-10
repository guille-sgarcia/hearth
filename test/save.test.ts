import { describe, expect, it } from "vitest";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import { applyStream } from "../src/sim/stream";
import { createWorld } from "../src/sim/world";
import { SCHEMA_VERSION } from "../src/sim/types";

describe("persistence", () => {
  it("round-trips needs, bonds, money, and household after time passes", () => {
    const world = createWorld(5);
    simulate(world, 20);
    const raw = serializeWorld(world, "2026-11-10T00:00:00.000Z");
    const loaded = deserializeWorld(raw);
    expect(loaded.schemaVersion).toBe(SCHEMA_VERSION);
    expect(loaded.clock.day).toBe(world.clock.day);
    expect(loaded.clock.minute).toBeCloseTo(world.clock.minute, 5);
    expect(loaded.relationships).toEqual(world.relationships);
    expect(loaded.agents.map((agent) => ({ id: agent.id, needs: agent.needs, money: agent.money, x: agent.x, z: agent.z }))).toEqual(
      world.agents.map((agent) => ({ id: agent.id, needs: agent.needs, money: agent.money, x: agent.x, z: agent.z })),
    );
    expect(loaded.households[0].memberIds).toEqual(["mira", "jonah", "adele", "ren"]);
    expect(loaded.objects.find((object) => object.id === "ash-fridge")?.servings).toBe(
      world.objects.find((object) => object.id === "ash-fridge")?.servings,
    );
    expect(loaded.control).toEqual({ wishX: 0, wishZ: 0, interact: false });
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    mira.appearance.height = "tall";
    mira.appearance.hair = "crop";
    mira.appearance.eyes = "wide";
    const again = deserializeWorld(serializeWorld(world, "2026-11-10T00:00:00.000Z"));
    expect(again.agents.find((agent) => agent.id === "mira")?.appearance).toMatchObject({
      height: "tall",
      hair: "crop",
      eyes: "wide",
    });
  });

  it("fills look defaults when an older save omitted them", () => {
    const world = createWorld(1);
    const raw = serializeWorld(world).replace(/"height":"[a-z]+","eyes":"[a-z]+","nose":"[a-z]+","mouth":"[a-z]+"/g, "");
    const loaded = deserializeWorld(raw.replace(/,}/g, "}").replace(/,{2,}/g, ","));
    expect(loaded.agents[0].appearance.height).toBe("average");
    expect(loaded.agents[0].appearance.eyes).toBe("round");
    expect(loaded.agents[0].appearance.nose).toBe("straight");
    expect(loaded.agents[0].appearance.mouth).toBe("soft");
  });

  it("rejects a different schema", () => {
    const world = createWorld(1);
    const raw = serializeWorld(world).replace(`"schemaVersion":${SCHEMA_VERSION}`, `"schemaVersion":99`);
    expect(() => deserializeWorld(raw)).toThrow(/schema/i);
  });

  it("keeps bonds when the resident chunk set changes", () => {
    const world = createWorld(2);
    const before = JSON.stringify(world.relationships);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    mira.x = -29;
    mira.z = 8;
    applyStream(world, 9, 2);
    expect(world.activeChunks).toContain("cedar-house");
    expect(world.activeChunks).not.toContain("ash-house");
    expect(JSON.stringify(world.relationships)).toBe(before);
    expect(world.households[0].homeChunkId).toBe("ash-house");
  });
});
