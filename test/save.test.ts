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
    mira.appearance.height = 0.9;
    mira.appearance.hair = "crop";
    mira.appearance.eyeSize = 0.15;
    mira.appearance.topStyle = "hoodie";
    const again = deserializeWorld(serializeWorld(world, "2026-11-10T00:00:00.000Z"));
    expect(again.agents.find((agent) => agent.id === "mira")?.appearance).toMatchObject({
      height: 0.9,
      hair: "crop",
      eyeSize: 0.15,
      topStyle: "hoodie",
    });
  });

  it("carries a look saved in words over to sliders", () => {
    const world = createWorld(1);
    const envelope = JSON.parse(serializeWorld(world));
    envelope.world.agents[0].appearance = {
      skin: "#8c5a3c", hair: "bob", hairColor: "#1c1a1a", top: "#2c3e6b", bottom: "#4a3a32", shoes: "#241c18", eye: "#6a4328",
      face: "angular", clothes: "collar", build: "slight", height: "tall", sex: "male", fat: "heavy", muscle: "muscular",
      shoulders: "wide", chest: "flat", waist: "narrow", hips: "average", eyes: "wide", nose: "button", mouth: "full",
    };
    delete envelope.world.agents[1].appearance;
    const loaded = deserializeWorld(JSON.stringify(envelope));
    const look = loaded.agents[0].appearance;
    expect(look.frame).toBe("masculine");
    expect(look.height).toBeGreaterThan(0.7);
    expect(look.weight).toBeGreaterThan(0.7);
    expect(look.waist).toBeLessThan(0.3);
    expect(look.hips).toBe(0.5);
    expect(look.eyeSize).toBeGreaterThan(0.7);
    expect(look.noseSize).toBeLessThan(0.3);
    expect(look.topStyle).toBe("collar");
    expect(look.hair).toBe("bob");
    expect(look.skin).toBe("#8c5a3c");
    // A missing look falls back to a whole one.
    expect(loaded.agents[1].appearance.hair).toBeTruthy();
    expect(loaded.agents[1].appearance.height).toBe(0.5);
    // Options that did not exist yet come back switched off.
    expect(look).toMatchObject({ print: "none", belt: "none", necklace: "none", earrings: "none", freckles: 0 });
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
