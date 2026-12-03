import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { TREES } from "../src/sim/layout";

function glbJson(path: string): { asset?: { generator?: string }; nodes?: { name?: string; extras?: Record<string, unknown> }[]; meshes?: unknown[] } {
  const buf = readFileSync(path);
  const jsonLength = buf.readUInt32LE(12);
  const type = buf.readUInt32LE(16);
  expect(type).toBe(0x4e4f534a);
  return JSON.parse(buf.subarray(20, 20 + jsonLength).toString("utf8"));
}

describe("Blender art path", () => {
  it("exports stylized Blender people and the continuous neighborhood", () => {
    const manifest = JSON.parse(readFileSync("art/manifest.json", "utf8")) as { status: string; files: string[] };
    expect(manifest.status).toBe("stylized");
    expect(manifest.files).toEqual(expect.arrayContaining([
      "art/blender/characters/person.blend",
      "art/blender/furniture/furniture.blend",
      "art/blender/city/cinder-lane.blend",
    ]));

    const person = glbJson("public/models/person.glb");
    const city = glbJson("public/models/cinder-lane.glb");
    expect(person.asset?.generator ?? "").toMatch(/Blender/i);
    expect(city.asset?.generator ?? "").toMatch(/Blender/i);
    const personNames = (person.nodes ?? []).map((node) => node.name);
    expect(personNames).toEqual(expect.arrayContaining(["leg_l", "head", "hair_bob", "face_soft", "clothes_wrap", "clothes_tee", "clothes_collar", "eye_l"]));
    expect(person.nodes?.every((node) => node.extras?.hearth_status === "stylized")).toBe(true);
    expect(personNames.some((name) => name?.startsWith("placeholder_"))).toBe(false);

    const cityNodes = city.nodes ?? [];
    const chunks = cityNodes.filter((node) => node.extras?.hearth_kind === "chunk").map((node) => node.extras?.hearth_chunk);
    expect(chunks).toEqual(expect.arrayContaining([
      "ash-house",
      "birch-house",
      "cedar-house",
      "maple-house",
      "willow-house",
      "moss-house",
      "orchard-house",
      "cinder-green",
      "cinder-street",
      "harbor",
      "bakery",
      "ferry",
      "dye-works",
      "orchard-rows",
      "kiln-market",
      "ellison-stall",
      "press",
    ]));
    expect(cityNodes.some((node) => node.extras?.hearth_kind === "ground")).toBe(true);
    expect(cityNodes.some((node) => node.extras?.hearth_kind === "door" && node.extras?.hearth_structure === "ash-house")).toBe(true);
    expect(cityNodes.some((node) => node.extras?.hearth_kind === "hedge")).toBe(true);
    for (const id of ["ash-front-mailbox", "ash-front-curb-bin"]) {
      const node = cityNodes.find((entry) => entry.extras?.hearth_id === id);
      expect(node?.extras?.hearth_kind).toBe("prop");
      expect(node?.extras?.hearth_structure).toBe("ash-house");
      const at = (node as { translation?: number[] }).translation ?? [];
      expect(at[1] ?? 0).toBe(0);
      expect(Math.abs((at[0] ?? 0) - 10)).toBeGreaterThan(1.5);
      expect(at[2] ?? 99).toBeLessThan(2.4);
    }
    expect(cityNodes.some((node) => node.name === "lamp_0_post")).toBe(true);
    expect(cityNodes.some((node) => node.extras?.hearth_glow === "street" && node.name === "lamp_0_head")).toBe(true);
    const hose = cityNodes.find((node) => node.extras?.hearth_id === "ash-hose-reel");
    expect(hose?.extras?.hearth_kind).toBe("prop");
    expect(hose?.extras?.hearth_structure).toBe("ash-house");
    const hoseAt = (hose as { translation?: number[] } | undefined)?.translation ?? [];
    expect(hoseAt[1] ?? 99).toBe(0);
    expect(hoseAt[0] ?? 0).toBeGreaterThan(16);
    expect(hoseAt[2] ?? 0).toBeGreaterThan(4);
    expect(hoseAt[2] ?? 99).toBeLessThan(12);
    const hoseKit = glbJson("src/building/assets/hose-reel.glb");
    expect(hoseKit.asset?.generator ?? "").toMatch(/Blender/i);
    expect((hoseKit.nodes ?? []).some((node) => node.name === "HoseReel.kit")).toBe(true);
    expect((city.meshes ?? []).length).toBeGreaterThan(80);
    expect(cityNodes.every((node) => node.extras?.hearth_status === "stylized")).toBe(true);
  });

  it("plants trunks and stems on the ground and keeps street trunks on the verge", () => {
    const city = glbJson("public/models/cinder-lane.glb") as {
      nodes?: {
        name?: string;
        translation?: number[];
        mesh?: number;
        children?: number[];
        extras?: { hearth_kind?: string };
      }[];
      meshes?: { primitives: { attributes: { POSITION?: number } }[] }[];
      accessors?: { min: number[]; max: number[] }[];
    };
    const nodes = city.nodes ?? [];
    const meshMinY = (node: (typeof nodes)[number], parentY = 0) => {
      if (node.mesh == null) return null;
      const y = parentY + (node.translation?.[1] ?? 0);
      let min = Infinity;
      let max = -Infinity;
      for (const prim of city.meshes?.[node.mesh]?.primitives ?? []) {
        const acc = city.accessors?.[prim.attributes.POSITION ?? -1];
        if (!acc) continue;
        min = Math.min(min, acc.min[1] + y);
        max = Math.max(max, acc.max[1] + y);
      }
      return { min, max };
    };
    for (const [index, tree] of TREES.entries()) {
      const root = nodes.find((node) => node.name === `tree_${index}`);
      expect(root?.translation?.[0]).toBeCloseTo(tree.x, 2);
      expect(root?.translation?.[2]).toBeCloseTo(tree.z, 2);
      const trunk = nodes.find((node) => node.name === `tree_${index}_trunk`);
      const crown = nodes.find((node) => node.name === `tree_${index}_crown`);
      const trunkBox = trunk ? meshMinY(trunk, root?.translation?.[1] ?? 0) : null;
      const crownBox = crown ? meshMinY(crown, root?.translation?.[1] ?? 0) : null;
      expect(trunkBox?.min ?? 1).toBeLessThanOrEqual(0.02);
      expect(crownBox && trunkBox ? crownBox.min : 1).toBeLessThan(trunkBox?.max ?? 0);
    }
    const shrubs = nodes.filter((node) => /_shrub_/.test(node.name ?? "") && node.children);
    expect(shrubs.length).toBeGreaterThan(20);
    for (const shrub of shrubs) {
      const stem = nodes.find((node) => node.name === `${shrub.name}_stem`);
      const leaf = nodes.find((node) => node.name === `${shrub.name}_leaf`);
      const stemBox = stem ? meshMinY(stem, shrub.translation?.[1] ?? 0) : null;
      const leafBox = leaf ? meshMinY(leaf, shrub.translation?.[1] ?? 0) : null;
      expect(stemBox?.min ?? 1, shrub.name).toBeLessThanOrEqual(0.02);
      expect(leafBox && stemBox ? leafBox.min : 99, shrub.name).toBeLessThan(stemBox?.max ?? 0);
    }
    const hedges = nodes.filter((node) => node.extras?.hearth_kind === "hedge");
    expect(hedges.length).toBeGreaterThan(0);
    for (const hedge of hedges) {
      expect(meshMinY(hedge)?.min ?? 1, hedge.name).toBeLessThanOrEqual(0.02);
    }
  });

  it("exports a soft original skin material from Blender", () => {
    const skin = glbJson("public/models/parts/skin.glb") as {
      asset?: { generator?: string };
      images?: unknown[];
      materials?: {
        name?: string;
        pbrMetallicRoughness?: {
          baseColorTexture?: unknown;
          metallicFactor?: number;
          roughnessFactor?: number;
        };
      }[];
      nodes?: { name?: string }[];
    };
    expect(skin.asset?.generator ?? "").toMatch(/Blender/i);
    expect((skin.images ?? []).length).toBeGreaterThan(0);
    const material = (skin.materials ?? []).find((entry) => entry.name === "Skin");
    expect(material?.pbrMetallicRoughness?.baseColorTexture).toBeTruthy();
    expect(material?.pbrMetallicRoughness?.metallicFactor ?? 0).toBe(0);
    expect(material?.pbrMetallicRoughness?.roughnessFactor ?? 0).toBeGreaterThan(0.45);
    expect((skin.nodes ?? []).map((node) => node.name)).toContain("skin");
  });
});
