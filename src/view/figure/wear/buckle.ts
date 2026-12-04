/**
 * A belt's buckle: a small metal frame with a bar across its middle and a prong over the strap,
 * sitting on the strap's doubled end at the front (the outfit leaves a thin leather pad there and
 * says where). Carried by the hips, as the belt is.
 */
import * as THREE from "three";
import { BONE } from "../body";
import type { Buckle } from "../outfit";
import { mergeGeometries } from "./mesh";
import { HOUSE_SILVER, kitMetal, type MetalKit } from "./metal";
import type { WearContext } from "./pin";

type Kit = MetalKit & { added: THREE.Object3D[] };

/** A rounded rectangle's middle line, `w` by `h` with corners of radius `r`, in the XY plane. */
function roundedRect(w: number, h: number, r: number): THREE.Vector3[] {
  const out: THREE.Vector3[] = [];
  const corners: [number, number, number][] = [
    [w / 2 - r, h / 2 - r, 0],
    [-w / 2 + r, h / 2 - r, Math.PI / 2],
    [-w / 2 + r, -h / 2 + r, Math.PI],
    [w / 2 - r, -h / 2 + r, (Math.PI * 3) / 2],
  ];
  for (const [cx, cy, a0] of corners)
    for (let i = 0; i <= 6; i++) {
      const a = a0 + (i / 6) * (Math.PI / 2);
      out.push(new THREE.Vector3(cx + Math.cos(a) * r, cy + Math.sin(a) * r, 0));
    }
  return out;
}

/** The buckle's geometry about its middle, its back on z = 0, facing +Z. */
export function buckleGeometry(width: number, height: number): THREE.BufferGeometry {
  const tube = 0.0013;
  const frame = new THREE.TubeGeometry(new THREE.CatmullRomCurve3(roundedRect(width - 2 * tube, height - 2 * tube, 0.0042), true, "centripetal"), 96, tube, 10, true).translate(0, 0, tube);
  const bar = new THREE.CylinderGeometry(tube * 0.8, tube * 0.8, height - 2 * tube, 10).translate(0, 0, tube * 0.8);
  // The prong: from the bar over the frame's right side, lying on the strap.
  const reach = width / 2 + tube * 0.6;
  const prong = new THREE.CylinderGeometry(0.0006, 0.0007, reach, 8).rotateZ(Math.PI / 2).translate(reach / 2, 0, 0.0008);
  const merged = mergeGeometries([frame, bar, prong]);
  for (const g of [frame, bar, prong]) g.dispose();
  return merged;
}

export function buildBuckles(buckles: readonly Buckle[], ctx: WearContext, kit: Kit): void {
  const hips = ctx.plan.joints[BONE.hips];
  for (const b of buckles) {
    // (Gold on a brown or a pink belt, silver on black or white.)
    const metal = kitMetal(kit, b.belt === "brown" || b.belt === "pink" ? "#d9b56a" : "", HOUSE_SILVER);
    const geometry = buckleGeometry(b.width, b.height);
    kit.owned.push(geometry);
    const m = new THREE.Mesh(geometry, metal);
    m.name = "buckle";
    m.castShadow = false;
    m.position.set(b.at[0] - hips[0], b.at[1] - hips[1], b.at[2] - hips[2]);
    ctx.bones[BONE.hips].add(m);
    kit.added.push(m);
  }
}
