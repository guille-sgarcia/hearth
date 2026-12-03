/**
 * Stylized bicycle. Length runs along +X, both tires sit on y = 0.
 * The play scene leans it toward the house around that length axis,
 * which keeps both contact points on the ground.
 */
import { writeFileSync } from "node:fs";
import * as THREE from "three";
import { GLTFExporter } from "three/examples/jsm/exporters/GLTFExporter.js";

if (typeof globalThis.FileReader === "undefined") {
  globalThis.FileReader = class FileReader {
    constructor() {
      this.result = null;
      this.onloadend = null;
    }
    readAsArrayBuffer(blob) {
      blob.arrayBuffer().then((buffer) => {
        this.result = buffer;
        this.onloadend?.();
      });
    }
  };
}

const MAJOR = 0.33;
const TIRE = 0.028;
const HUB_Y = MAJOR + TIRE;

const rubber = new THREE.MeshStandardMaterial({ color: "#2a2c30", roughness: 0.72, metalness: 0.04, name: "Tire" });
const steel = new THREE.MeshStandardMaterial({ color: "#c5c8cc", roughness: 0.35, metalness: 0.72, name: "Spoke" });
const frameMat = new THREE.MeshStandardMaterial({ color: "#c4483a", roughness: 0.42, metalness: 0.18, name: "Frame" });
const leather = new THREE.MeshStandardMaterial({ color: "#6b4634", roughness: 0.62, metalness: 0.02, name: "Saddle" });
const grip = new THREE.MeshStandardMaterial({ color: "#2f3438", roughness: 0.8, metalness: 0.05, name: "Grip" });

const root = new THREE.Group();
root.name = "bicycle";

function tube(name, a, b, radius, material, segments = 12) {
  const start = new THREE.Vector3(...a);
  const end = new THREE.Vector3(...b);
  const dir = new THREE.Vector3().subVectors(end, start);
  const length = dir.length();
  const mesh = new THREE.Mesh(new THREE.CylinderGeometry(radius, radius, length, segments), material);
  mesh.name = name;
  mesh.position.copy(start).add(end).multiplyScalar(0.5);
  mesh.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), dir.normalize());
  root.add(mesh);
}

function wheel(name, x) {
  const group = new THREE.Group();
  group.name = name;
  group.position.set(x, HUB_Y, 0);
  const tire = new THREE.Mesh(new THREE.TorusGeometry(MAJOR, TIRE, 10, 28), rubber);
  tire.name = `${name}-tire`;
  group.add(tire);
  const hub = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.035, 0.07, 12), steel);
  hub.rotation.x = Math.PI / 2;
  hub.name = `${name}-hub`;
  group.add(hub);
  for (let i = 0; i < 8; i += 1) {
    const angle = (i / 8) * Math.PI;
    const spoke = new THREE.Mesh(new THREE.CylinderGeometry(0.006, 0.006, MAJOR * 1.85, 6), steel);
    spoke.position.set(Math.cos(angle) * MAJOR * 0.46, Math.sin(angle) * MAJOR * 0.46, 0);
    spoke.rotation.z = angle - Math.PI / 2;
    spoke.name = `${name}-spoke-${i}`;
    group.add(spoke);
  }
  root.add(group);
}

const rear = -0.52;
const front = 0.56;
const bb = [-0.06, 0.3, 0];
const seat = [-0.2, 0.9, 0];
const head = [0.4, 0.74, 0];

wheel("rear-wheel", rear);
wheel("front-wheel", front);
tube("chainstay", [rear, HUB_Y, 0], bb, 0.016, frameMat);
tube("seat-tube", bb, seat, 0.02, frameMat);
tube("down-tube", bb, head, 0.02, frameMat);
tube("top-tube", seat, head, 0.018, frameMat);
tube("fork", head, [front, HUB_Y, 0], 0.016, frameMat);
tube("seat-post", [seat[0], seat[1] - 0.08, 0], [seat[0], seat[1] + 0.04, 0], 0.014, steel);

const saddle = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.04, 0.22), leather);
saddle.name = "saddle";
saddle.position.set(seat[0] - 0.02, seat[1] + 0.06, 0);
root.add(saddle);

tube("stem", head, [head[0] - 0.02, head[1] + 0.12, 0], 0.014, steel);
tube("handlebar", [head[0] - 0.02, head[1] + 0.12, -0.18], [head[0] - 0.02, head[1] + 0.12, 0.18], 0.012, steel);
for (const side of [-1, 1]) {
  const gripMesh = new THREE.Mesh(new THREE.CylinderGeometry(0.016, 0.016, 0.1, 10), grip);
  gripMesh.rotation.x = Math.PI / 2;
  gripMesh.position.set(head[0] - 0.02, head[1] + 0.12, side * 0.2);
  gripMesh.name = side < 0 ? "grip-left" : "grip-right";
  root.add(gripMesh);
}

const crank = new THREE.Mesh(new THREE.CylinderGeometry(0.012, 0.012, 0.16, 8), steel);
crank.rotation.x = Math.PI / 2;
crank.position.set(bb[0], bb[1], 0);
crank.name = "crank";
root.add(crank);
for (const side of [-1, 1]) {
  const pedal = new THREE.Mesh(new THREE.BoxGeometry(0.09, 0.018, 0.06), grip);
  pedal.position.set(bb[0] + 0.07, bb[1] - 0.02, side * 0.09);
  pedal.name = side < 0 ? "pedal-left" : "pedal-right";
  root.add(pedal);
}

root.updateMatrixWorld(true);
let minY = Infinity;
root.traverse((obj) => {
  const mesh = obj;
  if (!mesh.isMesh) return;
  const box = new THREE.Box3().setFromObject(mesh);
  minY = Math.min(minY, box.min.y);
});
root.position.y -= minY;
root.updateMatrixWorld(true);

const exporter = new GLTFExporter();
const glb = await new Promise((resolve, reject) => {
  exporter.parse(root, resolve, reject, { binary: true });
});
writeFileSync(new URL("../src/building/assets/bicycle.glb", import.meta.url), Buffer.from(glb));
console.log("wrote bicycle.glb", glb.byteLength, "minY corrected by", minY.toFixed(4));
