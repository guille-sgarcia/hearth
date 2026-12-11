import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import * as THREE from "three";
import { GLTFLoader } from "three/examples/jsm/loaders/GLTFLoader.js";
import { KIT_SHELF } from "../src/building/catalog";

describe("step stool", () => {
  it("is a Sculta glTF the game loader accepts, sitting on y = 0", async () => {
    const buf = readFileSync("src/building/assets/step-stool.glb");
    const jsonLength = buf.readUInt32LE(12);
    const header = JSON.parse(buf.subarray(20, 20 + jsonLength).toString("utf8")) as {
      asset?: { generator?: string };
    };
    expect(header.asset?.generator ?? "").toMatch(/sculta/i);

    const gltf = await new GLTFLoader().parseAsync(buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.byteLength), "");
    const box = new THREE.Box3().setFromObject(gltf.scene);
    const size = box.getSize(new THREE.Vector3());
    expect(box.min.y).toBeCloseTo(0, 3);
    expect(size.x).toBeCloseTo(0.42, 2);
    expect(size.y).toBeCloseTo(0.248, 2);
    expect(size.z).toBeCloseTo(0.3, 2);

    const names: string[] = [];
    let meshes = 0;
    gltf.scene.traverse((child) => {
      names.push(child.name);
      if ((child as THREE.Mesh).isMesh) meshes += 1;
    });
    expect(meshes).toBeGreaterThan(0);
    expect(names).toContain("stool");

    const shelf = KIT_SHELF.find((entry) => entry.catalog === "step-stool");
    expect(shelf?.footprint).toEqual({ width: 0.42, depth: 0.3 });
  });
});
