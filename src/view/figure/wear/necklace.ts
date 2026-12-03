/**
 * The necklace: a chain, a pendant on a chain, or a strand of pearls, lying round the neck and
 * down over the collarbones on the skin or the top, carried by the chest bone.
 */
import * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { BONE } from "../body";
import { sample } from "../field";
import { metal, pearl } from "./metal";
import type { WearContext } from "./pin";

export function buildNecklace(look: RenderLook, ctx: WearContext, owned: { dispose: () => void }[], added: THREE.Object3D[]): void {
  if (look.necklace === "none") return;
  const plan = ctx.plan;
  const chest = plan.joints[BONE.chest];
  const layers = ctx.solids;
  const front = (x: number, y: number): number => {
    let z = 0.3;
    const inside = (): boolean => layers.some((layer) => y > layer.oy + layer.cell && y < layer.oy + (layer.ny - 2) * layer.cell && sample(layer, x, y, z) < 0);
    while (z > -0.05 && !inside()) z -= 0.002;
    return z;
  };
  // (Hanging lower, and falling mostly at the front: a short drop with a broad bottom read from the
  // front as a stiff straight bar across the collarbones.)
  const drop = look.necklace === "pendant" ? 0.09 : look.necklace === "chain" ? 0.072 : 0.064;
  const r = plan.marks.neckRadius;
  const base = plan.marks.neckBase;
  const top = base[1] + 0.012;
  const points: THREE.Vector3[] = [];
  const count = 44;
  for (let i = 0; i < count; i++) {
    const turn = (i / count) * Math.PI * 2;
    const fall = (1 - Math.cos(turn)) / 2;
    const x = Math.sin(turn) * r * (1.25 + 0.5 * fall);
    const y = top - drop * fall ** 2.1;
    const rest = Math.max(front(x, y), front(x, y - 0.01), front(x, y + 0.008), front(x + 0.008, y), front(x - 0.008, y));
    // (Lying on the skin or the top: from the sides round the front it rests 3.5 mm off the
    // surface under it. Held 11 mm off, or at the ring round the neck, it stood off as a hoop.)
    const ring = base[2] - Math.cos(turn) * r * 1.3;
    const w = Math.min(1, Math.max(0, (fall - 0.1) / 0.2));
    const z = ring + (rest + 0.0035 - ring) * w;
    points.push(new THREE.Vector3(x - chest[0], y - chest[1], z - chest[2]));
  }
  const loop = new THREE.CatmullRomCurve3(points, true);
  const gold = metal(look.necklaceColor);
  owned.push(gold);
  const chestBone = ctx.bones[BONE.chest];
  const put = (object: THREE.Object3D) => {
    chestBone.add(object);
    added.push(object);
  };
  if (look.necklace === "pearls") {
    const pearls = pearl();
    const bead = new THREE.SphereGeometry(0.0054, 12, 8);
    owned.push(pearls, bead);
    const strand = new THREE.InstancedMesh(bead, pearls, 46);
    strand.name = "necklace";
    const place = new THREE.Matrix4();
    for (let i = 0; i < 46; i++) {
      const at = loop.getPointAt(i / 46);
      strand.setMatrixAt(i, place.makeTranslation(at.x, at.y, at.z));
    }
    strand.castShadow = true;
    owned.push(strand);
    put(strand);
  } else {
    const chainGeometry = new THREE.TubeGeometry(loop, 96, 0.0019, 6, true);
    owned.push(chainGeometry);
    const chain = new THREE.Mesh(chainGeometry, gold);
    chain.name = "necklace";
    put(chain);
    if (look.necklace === "pendant") {
      const low = points[count / 2];
      const charmGeometry = new THREE.OctahedronGeometry(0.0075);
      owned.push(charmGeometry);
      const charm = new THREE.Mesh(charmGeometry, gold);
      charm.name = "necklace";
      charm.position.set(low.x, low.y - 0.008, low.z + 0.003);
      charm.scale.set(0.8, 1.2, 0.5);
      put(charm);
    }
  }
}
