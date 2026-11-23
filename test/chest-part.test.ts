import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

function glbJson(path: string): {
  asset?: { generator?: string };
  nodes?: { name?: string; extras?: Record<string, unknown> }[];
  accessors?: { count?: number }[];
  meshes?: { primitives?: { attributes?: { POSITION?: number } }[] }[];
} {
  const buf = readFileSync(path);
  const jsonLength = buf.readUInt32LE(12);
  const type = buf.readUInt32LE(16);
  expect(type).toBe(0x4e4f534a);
  return JSON.parse(buf.subarray(20, 20 + jsonLength).toString("utf8"));
}

describe("torso parts", () => {
  it("exports four continuous Blender torsos", () => {
    const glb = glbJson("public/models/parts/chest.glb");
    expect(glb.asset?.generator ?? "").toMatch(/Blender/i);
    const names = (glb.nodes ?? []).map((node) => node.name);
    for (const name of ["female_thin", "female_thick", "male_thin", "male_thick"]) {
      expect(names).toContain(name);
      const node = glb.nodes?.find((item) => item.name === name);
      expect(node?.extras?.hearth_status).toBe("stylized");
      expect(node?.extras?.hearth_part).toBe("torso");
      expect(node?.extras?.hearth_sex).toBe(name.startsWith("female") ? "female" : "male");
      expect(node?.extras?.hearth_build).toBe(name.endsWith("thick") ? "thick" : "thin");
    }
    const counts = (glb.meshes ?? []).map((mesh) => {
      const index = mesh.primitives?.[0]?.attributes?.POSITION;
      return glb.accessors?.[index ?? 0]?.count ?? 0;
    });
    expect(Math.min(...counts)).toBeGreaterThan(20_000);
  });
});
