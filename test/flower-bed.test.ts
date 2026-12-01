import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { ASH_FLOWER_BEDS } from "../src/view/neighborhood";

function glbJson(path: string): { asset?: { generator?: string }; meshes?: { name?: string }[] } {
  const buf = readFileSync(path);
  const jsonLength = buf.readUInt32LE(12);
  return JSON.parse(buf.subarray(20, 20 + jsonLength).toString("utf8"));
}

describe("Ash House flower beds", () => {
  it("uses the original planted bed mesh", () => {
    const gltf = glbJson("src/building/assets/flower-bed.glb");
    expect(gltf.asset?.generator ?? "").toMatch(/Blender/i);
    const names = (gltf.meshes ?? []).map((mesh) => mesh.name);
    expect(names).toEqual(expect.arrayContaining(["flower_bed_frame", "flower_bed_soil", "flower_bed_leaf"]));
  });

  it("lines the front yard grass, clear of the door and the sidewalk", () => {
    expect(ASH_FLOWER_BEDS.length).toBeGreaterThan(2);
    for (const bed of ASH_FLOWER_BEDS) {
      expect(bed.z).toBeGreaterThan(2.2);
      expect(bed.z).toBeLessThan(2.9);
      expect(Math.abs(bed.x - 10)).toBeGreaterThan(1.6);
      expect(bed.x).toBeGreaterThan(4.2);
      expect(bed.x).toBeLessThan(15.8);
    }
  });
});
