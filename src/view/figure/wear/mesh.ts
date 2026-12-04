/**
 * Small shared shapes for jewellery: rings, studs, bars, beads, links, a teardrop stone. Each call
 * makes a new geometry that the caller owns (and disposes with the piece). Smooth enough to stay
 * round up close (a ring's wire is ten sides, its circle a segment every couple of millimetres).
 */
import * as THREE from "three";

/** A ring of `radius` (to the middle of the wire) and wire thickness `wire`, in the XY plane. */
export function ring(radius: number, wire: number, arc = Math.PI * 2): THREE.TorusGeometry {
  return new THREE.TorusGeometry(radius, wire, 10, Math.max(20, Math.round((radius * 6000 * arc) / (Math.PI * 2))), arc);
}

/** A round stud head. */
export function stud(radius: number): THREE.SphereGeometry {
  return new THREE.SphereGeometry(radius, 16, 12);
}

/** A low dome (a stud's face) of `radius`, its flat back at z = 0, rising `rise` toward +Z. */
export function dome(radius: number, rise = radius * 0.55): THREE.BufferGeometry {
  const g = new THREE.SphereGeometry(radius, 18, 8, 0, Math.PI * 2, 0, Math.PI / 2);
  // (The sphere's top half stands along +Y: lay it toward +Z and flatten it.)
  g.rotateX(Math.PI / 2);
  g.scale(1, 1, rise / radius);
  return g;
}

/** A bar of `length` with a ball at each end, along Y. */
export function barbell(length: number, wire: number, ball: number): THREE.BufferGeometry {
  const shaft = new THREE.CylinderGeometry(wire, wire, length, 8);
  const top = new THREE.SphereGeometry(ball, 14, 10).translate(0, length / 2, 0);
  const bottom = new THREE.SphereGeometry(ball, 14, 10).translate(0, -length / 2, 0);
  const merged = mergeGeometries([shaft, top, bottom]);
  for (const g of [shaft, top, bottom]) g.dispose();
  return merged;
}

/** A thin wire hanging from y = 0 down to -length. */
export function wire(length: number, thickness: number): THREE.CylinderGeometry {
  return new THREE.CylinderGeometry(thickness, thickness, length, 6).translate(0, -length / 2, 0) as THREE.CylinderGeometry;
}

/** A teardrop stone `size` long, its narrow top at y = 0, hanging down -Y (smooth, turned on a lathe). */
export function teardrop(size: number, width = 0.42): THREE.BufferGeometry {
  const points: THREE.Vector2[] = [];
  const n = 14;
  for (let i = 0; i <= n; i++) {
    const t = i / n;
    // Narrow at the top, fullest two-thirds down, round at the bottom.
    const r = size * width * Math.sin(Math.PI * t) ** 0.8 * (0.35 + 0.65 * t);
    points.push(new THREE.Vector2(Math.max(r, i === 0 || i === n ? 0 : 1e-5), -size * t));
  }
  return new THREE.LatheGeometry(points, 20);
}

/** A faceted drop (a teardrop gem), its top at y = 0. */
export function drop(size: number): THREE.BufferGeometry {
  const g = new THREE.OctahedronGeometry(size, 1);
  g.scale(0.75, 1.25, 0.75);
  g.translate(0, -size * 1.25, 0);
  return g;
}

/**
 * A fine chain from y = 0 down to -length: small oval links, each turned a quarter from the one
 * before, so it glints along its length as a chain does.
 */
export function chainLinks(length: number, link = 0.0016, wire = 0.00028): THREE.BufferGeometry {
  const count = Math.max(2, Math.round(length / (link * 0.78)));
  const step = length / count;
  const parts: THREE.BufferGeometry[] = [];
  for (let i = 0; i < count; i++) {
    const g = new THREE.TorusGeometry(link * 0.5, wire, 5, 10);
    g.scale(0.62, 1, 1);
    if (i % 2) g.rotateY(Math.PI / 2);
    g.translate(0, -step * (i + 0.5), 0);
    parts.push(g);
  }
  const merged = mergeGeometries(parts);
  for (const g of parts) g.dispose();
  return merged;
}

/**
 * A fine chain along `curve`: a tube of even thickness (a radius that swelled and narrowed read up
 * close as a lumpy bent wire), its links drawn in the light alone: the normals rock along the tube
 * `links` times, so each link catches its own small glint as a chain does.
 */
export function chainTube(curve: THREE.Curve<THREE.Vector3>, segments: number, radius: number, links: number, closed: boolean): THREE.TubeGeometry {
  const radial = 8;
  const g = new THREE.TubeGeometry(curve, segments, radius, radial, closed);
  const normal = g.getAttribute("normal") as THREE.BufferAttribute;
  const n = new THREE.Vector3();
  for (let i = 0; i <= segments; i++) {
    const t = g.tangents[i % g.tangents.length];
    const rock = 0.55 * Math.sin((Math.PI * 2 * links * i) / segments);
    for (let j = 0; j <= radial; j++) {
      const at = i * (radial + 1) + j;
      if (at >= normal.count) break;
      n.fromBufferAttribute(normal, at).addScaledVector(t, rock).normalize();
      normal.setXYZ(at, n.x, n.y, n.z);
    }
  }
  return g;
}

/**
 * Non-indexed position/normal merge of a few simple geometries (no three addons in figure code).
 * With `groups`, each part is its own draw group (material index i), for one mesh in two materials.
 */
export function mergeGeometries(parts: THREE.BufferGeometry[], groups = false): THREE.BufferGeometry {
  const flat = parts.map((g) => (g.index ? g.toNonIndexed() : g));
  let count = 0;
  for (const g of flat) count += g.getAttribute("position").count;
  const position = new Float32Array(count * 3), normal = new Float32Array(count * 3);
  let at = 0;
  const out = new THREE.BufferGeometry();
  flat.forEach((g, i) => {
    position.set(g.getAttribute("position").array as Float32Array, at * 3);
    normal.set(g.getAttribute("normal").array as Float32Array, at * 3);
    if (groups) out.addGroup(at, g.getAttribute("position").count, i);
    at += g.getAttribute("position").count;
  });
  flat.forEach((g, i) => {
    if (g !== parts[i]) g.dispose();
  });
  out.setAttribute("position", new THREE.BufferAttribute(position, 3));
  out.setAttribute("normal", new THREE.BufferAttribute(normal, 3));
  return out;
}
