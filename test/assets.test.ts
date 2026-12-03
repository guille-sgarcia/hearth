import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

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
