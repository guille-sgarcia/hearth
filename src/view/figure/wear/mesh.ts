/**
 * Small shared shapes for jewellery: rings, studs, bars, beads. Each call makes a new geometry
 * that the caller owns (and disposes with the piece).
 */
import * as THREE from "three";

/** A ring of `radius` (to the middle of the wire) and wire thickness `wire`, in the XY plane. */
export function ring(radius: number, wire: number, arc = Math.PI * 2): THREE.TorusGeometry {
  return new THREE.TorusGeometry(radius, wire, 8, Math.max(12, Math.round(radius * 4000)), arc);
}

/** A round stud head. */
export function stud(radius: number): THREE.SphereGeometry {
  return new THREE.SphereGeometry(radius, 12, 8);
}

/** A bar of `length` with a ball at each end, along Y. */
export function barbell(length: number, wire: number, ball: number): THREE.BufferGeometry {
  const shaft = new THREE.CylinderGeometry(wire, wire, length, 6);
  const top = new THREE.SphereGeometry(ball, 10, 6).translate(0, length / 2, 0);
  const bottom = new THREE.SphereGeometry(ball, 10, 6).translate(0, -length / 2, 0);
  const merged = mergeGeometries([shaft, top, bottom]);
  for (const g of [shaft, top, bottom]) g.dispose();
  return merged;
}

/** A thin wire hanging from y = 0 down to -length. */
export function wire(length: number, thickness: number): THREE.CylinderGeometry {
  return new THREE.CylinderGeometry(thickness, thickness, length, 5).translate(0, -length / 2, 0) as THREE.CylinderGeometry;
}

/** A faceted drop (a teardrop gem), its top at y = 0. */
export function drop(size: number): THREE.BufferGeometry {
  const g = new THREE.OctahedronGeometry(size, 1);
  g.scale(0.75, 1.25, 0.75);
  g.translate(0, -size * 1.25, 0);
  return g;
}

/** Non-indexed position/normal merge of a few simple geometries (no three addons in figure code). */
export function mergeGeometries(parts: THREE.BufferGeometry[]): THREE.BufferGeometry {
  const flat = parts.map((g) => (g.index ? g.toNonIndexed() : g));
  let count = 0;
  for (const g of flat) count += g.getAttribute("position").count;
  const position = new Float32Array(count * 3), normal = new Float32Array(count * 3);
  let at = 0;
  for (const g of flat) {
    position.set(g.getAttribute("position").array as Float32Array, at * 3);
    normal.set(g.getAttribute("normal").array as Float32Array, at * 3);
    at += g.getAttribute("position").count;
  }
  flat.forEach((g, i) => {
    if (g !== parts[i]) g.dispose();
  });
  const out = new THREE.BufferGeometry();
  out.setAttribute("position", new THREE.BufferAttribute(position, 3));
  out.setAttribute("normal", new THREE.BufferAttribute(normal, 3));
  return out;
}
