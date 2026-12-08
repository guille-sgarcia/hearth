import { describe, expect, it } from "vitest";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import { applyStream } from "../src/sim/stream";
import { createWorld } from "../src/sim/world";
import { SCHEMA_VERSION, type World } from "../src/sim/types";
import { normalizeAppearance, randomAppearance, type Appearance } from "../src/sim/appearance";
import { setLook } from "../src/sim/look/apply";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { editLook } from "../src/sim/look/edit";
import { V1_KEYS } from "../src/sim/look/render";
import { seq } from "./look-fixture";

/** A schema-1 save as the game wrote it before looks: a flat `appearance` per agent and no look. */
function v1Envelope(world: World, looks?: Appearance[]) {
  const envelope = JSON.parse(serializeWorld(world));
  envelope.schemaVersion = 1;
  envelope.world.schemaVersion = 1;
  envelope.world.agents.forEach((agent: Record<string, unknown>, i: number) => {
    agent.appearance = looks?.[i] ?? pickV1(world.agents[i].appearance);
    delete agent.look;
    delete agent.wearing;
    delete agent.lastWorn;
    delete agent.dressLock;
  });
  return envelope;
}

function pickV1(look: Appearance): Appearance {
  return Object.fromEntries(V1_KEYS.map((key) => [key, look[key]])) as Appearance;
}

describe("save schema 2", () => {
  it("loads a v1 envelope with each person looking exactly as before", () => {
    const world = createWorld(3);
    const next = seq(7);
    const looks = world.agents.map((_, i) => (i === 0 ? pickV1(world.agents[0].appearance) : randomAppearance(next)));
    const loaded = deserializeWorld(JSON.stringify(v1Envelope(world, looks)));
    expect(loaded.schemaVersion).toBe(2);
    loaded.agents.forEach((agent, i) => {
      expect(pickV1(agent.appearance)).toEqual(normalizeAppearance(looks[i]));
      expect(agent.wearing).toEqual({ occasion: "everyday", outfit: agent.look.outfits.everyday[0].id });
      expect(agent.look.v).toBe(2);
    });
    // and saving again keeps them identical
    const again = deserializeWorld(serializeWorld(loaded));
    again.agents.forEach((agent, i) => expect(pickV1(agent.appearance)).toEqual(normalizeAppearance(looks[i])));
  });

  it("round-trips look, wearing and lastWorn, and never saves the appearance", () => {
    const world = createWorld(4);
    const mira = world.agents[0];
    mira.lastWorn = { sleep: mira.look.outfits.sleep[0].id };
    setLook(mira, mira.look);
    const raw = serializeWorld(world);
    const parsed = JSON.parse(raw);
    for (const agent of parsed.world.agents) expect(agent).not.toHaveProperty("appearance");
    const loaded = deserializeWorld(raw);
    loaded.agents.forEach((agent, i) => {
      expect(agent.look).toEqual(world.agents[i].look);
      expect(agent.wearing).toEqual(world.agents[i].wearing);
      expect(agent.appearance).toEqual(world.agents[i].appearance);
    });
    expect(loaded.agents[0].lastWorn).toEqual(mira.lastWorn);
  });

  it("repairs a broken look and wearing in a v2 save instead of failing", () => {
    const world = createWorld(5);
    const envelope = JSON.parse(serializeWorld(world));
    envelope.world.agents[0].look = { v: 2, person: null, outfits: 7 };
    envelope.world.agents[1].wearing = { occasion: "moon", outfit: 3 };
    const loaded = deserializeWorld(JSON.stringify(envelope));
    expect(loaded.agents[0].look.outfits.everyday.length).toBeGreaterThan(0);
    expect(loaded.agents[0].appearance.topStyle).toBeTruthy();
    expect(loaded.agents[1].wearing.occasion).toBe("everyday");
  });

  it("brings an older save's furniture up to the current house, keeping what happened to it", () => {
    const world = createWorld(3);
    const envelope = v1Envelope(world);
    // An older house: no washer, lamp or tub yet, the bed's old block, and no fixtures or lamp switches.
    envelope.world.objects = envelope.world.objects
      .filter((object: { id: string }) => !["ash-washer", "ash-lamp", "ash-tub"].includes(object.id))
      .map((object: Record<string, unknown>) => {
        const { fixture: _fixture, lit: _lit, ...rest } = object;
        return object.id === "ash-bed" ? { ...rest, block: { sx: 1.15, sz: 1.85 }, occupantId: "mira" } : rest;
      });
    envelope.world.objects.push({ id: "raised-shelf", kind: "cupboard", chunkId: "ash-house", label: "Shelf", x: 1, z: 1, yaw: 0, useX: 1, useZ: 2, block: null, servings: 3, occupantId: null });
    const loaded = deserializeWorld(JSON.stringify(envelope));
    const ids = loaded.objects.map((object) => object.id);
    for (const id of ["ash-washer", "ash-lamp", "ash-tub", "raised-shelf"]) expect(ids).toContain(id);
    const bed = loaded.objects.find((object) => object.id === "ash-bed")!;
    expect(bed.block).toEqual(world.objects.find((object) => object.id === "ash-bed")!.block);
    expect(bed.occupantId).toBe("mira");
    expect(bed.fixture).toBe(world.objects.find((object) => object.id === "ash-bed")!.fixture);
    expect(loaded.objects.find((object) => object.id === "ash-lamp")!.lit).toBe(true);
    // and a v2 save keeps a lamp switched off
    loaded.objects.find((object) => object.id === "ash-lamp")!.lit = false;
    const again = deserializeWorld(serializeWorld(loaded));
    expect(again.objects.find((object) => object.id === "ash-lamp")!.lit).toBe(false);
    expect(again.objects.filter((object) => object.id === "raised-shelf")).toHaveLength(1);
  });

  it("still rejects an unknown version", () => {
    const envelope = JSON.parse(serializeWorld(createWorld(1)));
    envelope.schemaVersion = 0;
    expect(() => deserializeWorld(JSON.stringify(envelope))).toThrow(/schema/i);
    envelope.schemaVersion = 3;
    expect(() => deserializeWorld(JSON.stringify(envelope))).toThrow(/schema/i);
  });
});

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
    expect(loaded.households.map((home) => ({ id: home.id, memberIds: home.memberIds }))).toEqual([
      { id: "ash", memberIds: ["mira", "jonah"] },
      { id: "birch", memberIds: ["adele", "ren"] },
      { id: "maple", memberIds: ["nia"] },
    ]);
    expect(loaded.visits).toEqual(world.visits);
    expect(loaded.objects.find((object) => object.id === "ash-fridge")?.servings).toBe(
      world.objects.find((object) => object.id === "ash-fridge")?.servings,
    );
    expect(loaded.control).toEqual({ wishX: 0, wishZ: 0, interact: false });
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    // The look is the saved truth; the appearance is derived from it.
    let look = mira.look;
    look = editLook(look, { k: "shape", key: "height", value: 0.9 }, CATALOGUE);
    look = editLook(look, { k: "shape", key: "eyeSize", value: 0.15 }, CATALOGUE);
    look = editLook(look, { k: "hair", scope: "person", pick: { id: "hair.crop" } }, CATALOGUE);
    look = editLook(look, { k: "wear", at: mira.wearing, slot: "top", pick: { id: "top.hoodie" } }, CATALOGUE);
    setLook(mira, look);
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
    const envelope = v1Envelope(world);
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
