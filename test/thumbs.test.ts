import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

type Gltf = {
  asset?: { generator?: string };
  nodes?: { name?: string; mesh?: number; extras?: Record<string, unknown> }[];
  meshes?: { primitives?: { attributes?: { POSITION?: number } }[] }[];
  accessors?: { count?: number; min?: number[]; max?: number[] }[];
};

function glbJson(path: string): Gltf {
  const buf = readFileSync(path);
  const jsonLength = buf.readUInt32LE(12);
  expect(buf.readUInt32LE(16)).toBe(0x4e4f534a);
  return JSON.parse(buf.subarray(20, 20 + jsonLength).toString("utf8")) as Gltf;
}

function positionCount(gltf: Gltf, meshIndex: number): { count: number; min: number[]; max: number[] } {
  const mesh = gltf.meshes?.[meshIndex];
  const seen = new Set<number>();
  let count = 0;
  const min = [Infinity, Infinity, Infinity];
  const max = [-Infinity, -Infinity, -Infinity];
  for (const prim of mesh?.primitives ?? []) {
    const index = prim.attributes?.POSITION;
    if (index === undefined || seen.has(index)) continue;
    seen.add(index);
    const accessor = gltf.accessors?.[index];
    count += accessor?.count ?? 0;
    accessor?.min?.forEach((value, axis) => {
      min[axis] = Math.min(min[axis], value);
    });
    accessor?.max?.forEach((value, axis) => {
      max[axis] = Math.max(max[axis], value);
    });
  }
  return { count, min, max };
}

describe("thumb part", () => {
  it("is a high-poly Blender pair, offset from the palm rather than a spike", () => {
    const gltf = glbJson("public/models/parts/thumbs.glb");
    expect(gltf.asset?.generator ?? "").toMatch(/Blender/i);

    const byName = new Map((gltf.nodes ?? []).map((node) => [node.name, node]));
    for (const name of ["thumb_l", "thumb_r"]) {
      const node = byName.get(name);
      expect(node?.extras?.hearth_kind).toBe("thumb");
      expect(node?.extras?.hearth_status).toBe("stylized");
      expect(node?.mesh).toBeTypeOf("number");
      const position = positionCount(gltf, node?.mesh ?? -1);
      expect(position.count).toBeGreaterThan(5000);
      expect(position.min.length).toBe(3);
      const spanX = position.max[0] - position.min[0];
      const spanY = position.max[1] - position.min[1];
      expect(spanY).toBeGreaterThan(spanX * 1.15);
      if (name === "thumb_r") expect(position.min[0]).toBeGreaterThan(0.02);
      if (name === "thumb_l") expect(position.max[0]).toBeLessThan(-0.02);
    }
  });
});
