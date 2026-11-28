import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

function glb(path: string) {
  const buf = readFileSync(path);
  expect(buf.readUInt32LE(0)).toBe(0x46546c67);
  const jsonLength = buf.readUInt32LE(12);
  expect(buf.readUInt32LE(16)).toBe(0x4e4f534a);
  return JSON.parse(buf.subarray(20, 20 + jsonLength).toString("utf8")) as {
    asset?: { generator?: string };
    accessors?: { count?: number }[];
    meshes?: { primitives?: { indices?: number }[] }[];
    nodes?: { name?: string; extras?: Record<string, unknown> }[];
  };
}

describe("wrist part", () => {
  it("joins forearm to hand as an original high-poly Blender mesh", () => {
    const doc = glb("public/models/parts/wrists.glb");
    expect(doc.asset?.generator ?? "").toMatch(/Blender/i);

    const nodes = doc.nodes ?? [];
    const byName = new Map(nodes.map((node) => [node.name, node]));
    for (const name of ["wrist_l", "wrist_r"]) {
      const node = byName.get(name);
      expect(node, name).toBeTruthy();
      expect(node?.extras?.hearth_status).toBe("stylized");
      expect(node?.extras?.hearth_part).toBe("wrist");
      expect(node?.extras?.hearth_side).toBe(name.endsWith("l") ? "l" : "r");
    }
    expect(nodes.some((node) => String(node.name ?? "").startsWith("placeholder_"))).toBe(false);

    let tris = 0;
    for (const mesh of doc.meshes ?? []) {
      for (const prim of mesh.primitives ?? []) {
        expect(prim.indices).toBeGreaterThanOrEqual(0);
        tris += (doc.accessors?.[prim.indices ?? -1]?.count ?? 0) / 3;
      }
    }
    expect(tris).toBeGreaterThan(80_000);
  });
});
