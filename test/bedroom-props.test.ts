import { readFileSync, readdirSync } from "node:fs";
import { describe, expect, it } from "vitest";

const DIR = "public/models/props/bedroom";

const EXPECTED = [
  "double-bed",
  "single-bed",
  "nightstand",
  "dresser",
  "wardrobe",
  "desk",
  "desk-chair",
  "vanity",
  "mirror",
  "bedside-lamp",
  "rug",
  "curtains",
  "laundry-hamper",
  "crib",
  "loft-bed",
  "blanket-chest",
  "bookcase",
  "vanity-stool",
  "floor-lamp",
  "bed-bench",
  "framed-print",
];

function glbJson(path: string) {
  const buf = readFileSync(path);
  const length = buf.readUInt32LE(12);
  const type = buf.readUInt32LE(16);
  expect(type).toBe(0x4e4f534a);
  return JSON.parse(buf.subarray(20, 20 + length).toString("utf8")) as {
    asset?: { generator?: string };
    materials?: { name?: string; pbrMetallicRoughness?: { baseColorFactor?: number[] } }[];
    meshes?: { primitives?: { indices?: number }[] }[];
    nodes?: { name?: string }[];
    accessors?: { count?: number }[];
  };
}

describe("bedroom catalog", () => {
  it("ships the buy-mode set as Blender glTF, one file per object", () => {
    const files = readdirSync(DIR).filter((name) => name.endsWith(".glb")).sort();
    expect(files).toEqual(EXPECTED.map((name) => `${name}.glb`).sort());

    for (const name of EXPECTED) {
      const doc = glbJson(`${DIR}/${name}.glb`);
      expect(doc.asset?.generator ?? "", name).toMatch(/Blender/i);
      const nodes = (doc.nodes ?? []).map((node) => node.name ?? "");
      expect(nodes.some((node) => node.startsWith("placeholder_")), name).toBe(false);
      expect(doc.meshes?.length ?? 0, name).toBeGreaterThan(0);
      expect(doc.materials?.length ?? 0, name).toBeGreaterThan(0);
      let triangles = 0;
      for (const mesh of doc.meshes ?? []) {
        for (const primitive of mesh.primitives ?? []) {
          const accessor = doc.accessors?.[primitive.indices ?? -1];
          if (accessor?.count) triangles += accessor.count / 3;
        }
      }
      expect(triangles, name).toBeGreaterThan(200);
      const flatGray = (doc.materials ?? []).every((material) => {
        const color = material.pbrMetallicRoughness?.baseColorFactor;
        if (!color) return false;
        return color.slice(0, 3).every((channel) => Math.abs(channel - 0.5) < 0.04);
      });
      expect(flatGray, name).toBe(false);
    }
  });
});
