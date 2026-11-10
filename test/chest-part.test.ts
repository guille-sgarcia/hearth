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

describe("chest part", () => {
  it("is an original high-poly Blender mesh", () => {
    const glb = glbJson("public/models/parts/chest.glb");
    expect(glb.asset?.generator ?? "").toMatch(/Blender/i);
    const chest = (glb.nodes ?? []).find((node) => node.name === "chest");
    expect(chest?.extras?.hearth_status).toBe("stylized");
    expect(chest?.extras?.hearth_part).toBe("chest");
    expect(chest?.extras?.hearth_kind).toBe("body");
    const position = glb.meshes?.[0]?.primitives?.[0]?.attributes?.POSITION;
    expect(position).toBeTypeOf("number");
    expect(glb.accessors?.[position ?? 0]?.count ?? 0).toBeGreaterThan(100_000);
  });
});
