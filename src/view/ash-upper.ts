import * as THREE from "three";
import { ashSlabBottom, ashSlabPolygon, ashSlabTop, ashStairRails, ashUpperWalls, ASH_SHELL, ASH_STAIR } from "../building/ash-loft.ts";
import { FINISHED_FLOOR, stairOpening, STORY_HEIGHT } from "../building/stories.ts";
import { createFloorSlab, createStairMesh } from "../building/view.ts";

const PLASTER = "#f4e4d0";
const ROOF = "#c4472f";

function wallBox(a: { x: number; z: number }, b: { x: number; z: number }, thickness: number, height: number, base: number): THREE.Mesh {
  const length = Math.hypot(b.x - a.x, b.z - a.z);
  const mesh = new THREE.Mesh(
    new THREE.BoxGeometry(length, height, thickness),
    new THREE.MeshStandardMaterial({ color: PLASTER, roughness: 0.86 }),
  );
  mesh.position.set((a.x + b.x) / 2, base + height / 2, (a.z + b.z) / 2);
  mesh.rotation.y = Math.atan2(-(b.z - a.z), b.x - a.x);
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  return mesh;
}

function gable(eave: number, rise: number): THREE.Mesh {
  const overhang = 0.45;
  const x0 = ASH_SHELL.minX - overhang;
  const x1 = ASH_SHELL.maxX + overhang;
  const z0 = ASH_SHELL.minZ - overhang;
  const z1 = ASH_SHELL.maxZ + overhang;
  const mid = (z0 + z1) / 2;
  const peak = eave + rise;
  const positions = new Float32Array([
    x0, eave, z0, x1, eave, z0, x1, peak, mid, x0, eave, z0, x1, peak, mid, x0, peak, mid,
    x0, eave, z1, x0, peak, mid, x1, peak, mid, x0, eave, z1, x1, peak, mid, x1, eave, z1,
  ]);
  const geom = new THREE.BufferGeometry();
  geom.setAttribute("position", new THREE.BufferAttribute(positions, 3));
  geom.computeVertexNormals();
  const mesh = new THREE.Mesh(geom, new THREE.MeshStandardMaterial({ color: ROOF, roughness: 0.9, side: THREE.DoubleSide }));
  mesh.castShadow = true;
  mesh.name = "ash-loft-roof";
  mesh.userData.hearth_kind = "roof";
  mesh.userData.hearth_structure = "ash-house";
  mesh.userData.hearth_upper = 1;
  return mesh;
}

const RAIL_WOOD = "#8a5a36";
const RAIL_HEIGHT = 0.92;

/** The banister round the stair hole: a handrail on square posts, along the loft's rail lines. */
function stairRailing(floor: number): THREE.Group {
  const group = new THREE.Group();
  group.name = "ash-stair-rail";
  group.userData.hearth_upper = 1;
  group.userData.hearth_kind = "trim";
  group.userData.hearth_structure = "ash-house";
  const wood = new THREE.MeshStandardMaterial({ color: RAIL_WOOD, roughness: 0.7 });
  for (const rail of ashStairRails()) {
    const length = Math.hypot(rail.b.x - rail.a.x, rail.b.z - rail.a.z);
    const yaw = Math.atan2(-(rail.b.z - rail.a.z), rail.b.x - rail.a.x);
    const hand = new THREE.Mesh(new THREE.BoxGeometry(length + 0.06, 0.06, 0.07), wood);
    hand.position.set((rail.a.x + rail.b.x) / 2, floor + RAIL_HEIGHT, (rail.a.z + rail.b.z) / 2);
    hand.rotation.y = yaw;
    hand.castShadow = true;
    group.add(hand);
    const posts = Math.max(2, Math.round(length / 0.16) + 1);
    for (let i = 0; i < posts; i += 1) {
      const t = i / (posts - 1);
      const thick = i === 0 || i === posts - 1 ? 0.07 : 0.028;
      const post = new THREE.Mesh(new THREE.BoxGeometry(thick, RAIL_HEIGHT, thick), wood);
      post.position.set(rail.a.x + (rail.b.x - rail.a.x) * t, floor + RAIL_HEIGHT / 2, rail.a.z + (rail.b.z - rail.a.z) * t);
      post.rotation.y = yaw;
      post.castShadow = true;
      group.add(post);
    }
  }
  return group;
}

/**
 * Second story of Ash House, drawn on the baked shell.
 * The slab bears on the existing walls. The stair starts on the ground floor.
 */
export function mountAshUpper(parent: THREE.Object3D): { walls: THREE.Object3D[]; roofs: THREE.Object3D[] } {
  const group = new THREE.Group();
  group.name = "ash-upper";
  const top = ashSlabTop();
  const slab = createFloorSlab(ashSlabPolygon(), [stairOpening(ASH_STAIR)], ashSlabBottom(), top, "#c4a574");
  if (slab) {
    slab.name = "ash-loft-slab";
    slab.userData.hearth_kind = "floor";
    slab.userData.hearth_structure = "ash-house";
    group.add(slab);
  }
  group.add(createStairMesh(ASH_STAIR, FINISHED_FLOOR, top));
  group.add(stairRailing(top));
  const walls: THREE.Object3D[] = [];
  const facing = ["s", "e", "n", "w"];
  ashUpperWalls().forEach((wall, index) => {
    const mesh = wallBox(wall.a, wall.b, wall.thickness, STORY_HEIGHT, top);
    mesh.name = wall.id;
    mesh.userData.hearth_kind = "wall";
    mesh.userData.hearth_structure = "ash-house";
    mesh.userData.hearth_exterior = 1;
    mesh.userData.hearth_facing = facing[index] ?? "n";
    mesh.userData.hearth_upper = 1;
    group.add(mesh);
    walls.push(mesh);
  });
  const roof = gable(top + STORY_HEIGHT, 1.35);
  group.add(roof);
  parent.add(group);
  return { walls, roofs: [roof] };
}
