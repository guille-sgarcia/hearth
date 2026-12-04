import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { BONE } from "../src/view/figure/body";
import { buildFigure, renderLookOf, type Figure } from "../src/view/figure/build";
import { loadHumanAsset } from "../src/view/figure/human";

beforeAll(async () => {
  await loadHumanAsset();
});

/** The first thing a ray from `from` along `dir` meets on the figure (world space): its name and where. */
function firstHit(figure: Figure, from: THREE.Vector3, dir: THREE.Vector3): { name: string; at: THREE.Vector3 } | null {
  const ray = new THREE.Raycaster(from, dir.clone().normalize());
  const hits = ray.intersectObject(figure.group, true).filter((h) => (h.object as THREE.Mesh).isMesh && h.object.visible);
  return hits.length ? { name: hits[0].object.name, at: hits[0].point } : null;
}

describe("a shirt collar", () => {
  it("covers the back of the neck down into the shirt, with no band of bare neck under the fall, heavy or slim", () => {
    for (const patch of [{ frame: "masculine", weight: 1, muscle: 0.8, headSize: 0.6, ears: 0.65 }, { frame: "masculine", weight: 0.2 }, { frame: "feminine", weight: 1 }] as Partial<Appearance>[]) {
      const figure = buildFigure(makeAppearance({ ...patch, hair: "bald", topStyle: "collar" }));
      figure.settle();
      figure.group.updateMatrixWorld(true);
      const neck = figure.bones[BONE.neck].getWorldPosition(new THREE.Vector3());
      const scale = figure.plan.marks.scale;
      // The top of the collar's stand behind the neck (world).
      const collar = figure.group.getObjectByName("collar") as THREE.Mesh;
      const P = collar.geometry.getAttribute("position");
      let top = -Infinity;
      for (let i = 0; i < P.count; i++) {
        const p = new THREE.Vector3().fromBufferAttribute(P, i).applyMatrix4(collar.matrixWorld);
        if (Math.abs(p.x - neck.x) < 0.03 * scale && p.z < neck.z) top = Math.max(top, p.y);
      }
      expect(top, JSON.stringify(patch)).toBeGreaterThan(neck.y - 0.1);
      // From behind, level and looking down a little (as a camera behind the person does), at the back of
      // the neck: whatever skin a ray meets lies above the collar's top, never under the fall between the
      // collar and the shirt.
      let bare = 0, cloth = 0;
      for (const slope of [0, 0.25, 0.45]) {
        const dir = new THREE.Vector3(0, -slope, 1).normalize();
        for (let y = neck.y - 0.05 * scale; y < neck.y + 0.05 * scale; y += 0.005) {
          for (const x of [-0.02, -0.01, 0, 0.01, 0.02]) {
            const at = new THREE.Vector3(neck.x + x * scale, y, neck.z);
            const hit = firstHit(figure, at.clone().addScaledVector(dir, -0.5), dir);
            if (!hit) continue;
            if (hit.name !== "body") cloth++;
            else if (hit.at.y < top - 0.006) bare++;
          }
        }
      }
      expect(cloth, JSON.stringify(patch)).toBeGreaterThan(50);
      expect(bare, `${JSON.stringify(patch)}: rays meeting bare neck under the collar`).toBe(0);
      figure.dispose();
    }
  }, 120000);
});

describe("face and ear rings", () => {
  it("hides a septum ring's top in the nose: it comes out under the columella as a horseshoe", async () => {
    const { piercingPin, septumRadius, septumRingFrame, SEPTUM_IN } = await import("../src/view/figure/wear/piercings");
    const figure = buildFigure({ ...renderLookOf(makeAppearance({ hair: "buzz" })), septum: "ring" });
    const ctx = figure.group.userData.wear;
    const pin = piercingPin(ctx, "septum");
    const r = septumRadius(ctx);
    const { centre } = septumRingFrame(pin, r);
    // The ring's top over the skin under the columella by most of its radius: only its lower arc shows.
    const top = centre.y + r * Math.cos(Math.PI * 25 / 180);
    expect(top - pin.at[1]).toBeGreaterThan(0.7 * r);
    expect(SEPTUM_IN).toBeGreaterThan(0.7);
    figure.dispose();
  }, 60000);

  it("shows only the lower arc of a septum ring from the front, under a big masculine nose too", () => {
    for (const patch of [{ hair: "buzz" }, { frame: "masculine", hair: "buzz", noseSize: 0.9, noseWidth: 0.25 }, { frame: "masculine", hair: "buzz", noseSize: 0.2, noseWidth: 0.9 }] as Partial<Appearance>[]) {
      const figure = buildFigure({ ...renderLookOf(makeAppearance(patch)), septum: "ring" });
      figure.settle();
      figure.group.updateMatrixWorld(true);
      let ring: THREE.Mesh | null = null;
      figure.group.traverse((o) => {
        if (o.name === "piercing" && (o as THREE.Mesh).isMesh) ring = o as THREE.Mesh;
      });
      expect(ring, JSON.stringify(patch)).not.toBeNull();
      const mesh = ring! as THREE.Mesh;
      const { radius } = (mesh.geometry as THREE.TorusGeometry).parameters;
      const { tube } = (mesh.geometry as THREE.TorusGeometry).parameters;
      // Round the ring's middle line, on its face toward the viewer: from in front (a little above, as one
      // looks at a face), how much of the ring shows, and does its foot?
      const dir = new THREE.Vector3(0, -0.15, -1).normalize();
      let seen = 0, foot = 0;
      const N = 72;
      for (let k = 0; k < N; k++) {
        const t = (k / N) * Math.PI * 2;
        const p = new THREE.Vector3(radius * Math.cos(t), radius * Math.sin(t), tube * 0.9).applyMatrix4(mesh.matrixWorld);
        const hit = firstHit(figure, p.clone().addScaledVector(dir, -0.3), dir);
        const shows = hit !== null && hit.name === "piercing" && hit.at.distanceTo(p) < 0.0012;
        if (shows) seen++;
        if (shows && Math.sin(t) < -0.9) foot++;
      }
      const arc = (seen / N) * 360;
      expect(foot, `${JSON.stringify(patch)}: the ring's foot shows`).toBeGreaterThan(0);
      // (A horseshoe: its top in the columella and the nostrils, never a whole ring hung from the nose.)
      expect(arc, `${JSON.stringify(patch)}: degrees of the ring in sight`).toBeLessThan(235);
      figure.dispose();
    }
  }, 120000);

  it("sizes a huggie to the lobe: centred in its thickness, as wide as the lobe and a wire, its plane through it", async () => {
    const { lobeSpot } = await import("../src/view/figure/wear/earrings");
    for (const patch of [{ hair: "pony" }, { frame: "masculine", hair: "buzz", ears: 1 }, { hair: "buzz", ears: 0 }] as Partial<Appearance>[]) {
      const figure = buildFigure({ ...renderLookOf(makeAppearance(patch)), earL: "huggie", earR: "huggie" });
      figure.settle();
      figure.group.updateMatrixWorld(true);
      const ctx = figure.group.userData.wear;
      for (const side of [1, -1] as const) {
        const spot = lobeSpot(ctx, side);
        let ring: THREE.Mesh | null = null;
        figure.group.traverse((o) => {
          if (o.name !== "earring" || !(o as THREE.Mesh).isMesh) return;
          if (Math.sign(figure.group.worldToLocal(o.getWorldPosition(new THREE.Vector3())).x) === side) ring = o as THREE.Mesh;
        });
        const m = ring! as THREE.Mesh;
        const { radius, tube } = (m.geometry as THREE.TorusGeometry).parameters;
        const what = `${JSON.stringify(patch)} ${side}`;
        // (Rest frame of the lobe: the ring's place is from the hole.)
        const x = spot.hole[0] + m.position.x;
        const inner = Math.abs(spot.face[0]) - spot.thick;
        expect(Math.abs(x), `${what}: inside the lobe's thickness`).toBeGreaterThan(inner - 0.0003);
        expect(Math.abs(x), `${what}: inside the lobe's thickness`).toBeLessThan(Math.abs(spot.face[0]) + 0.0003);
        expect(2 * (radius + tube), `${what}: no wider than the lobe and the wire`).toBeLessThan(spot.thick + 4 * tube + 0.0012);
        // Its plane holds the lobe's outward normal (the ring's own axis across it).
        const axis = new THREE.Vector3(0, 0, 1).applyQuaternion(m.quaternion);
        expect(Math.abs(axis.dot(new THREE.Vector3(...spot.normal))), `${what}: plane through the lobe`).toBeLessThan(0.1);
      }
      figure.dispose();
    }
  }, 120000);

  it("wraps a huggie round the lobe's edge under its hole: its foot just under the edge, its top in the lobe", async () => {
    const { lobeSpot } = await import("../src/view/figure/wear/earrings");
    for (const patch of [{ hair: "pony" }, { frame: "masculine", hair: "buzz", ears: 1 }, { hair: "buzz", ears: 0 }] as Partial<Appearance>[]) {
      const figure = buildFigure({ ...renderLookOf(makeAppearance(patch)), earL: "huggie", earR: "huggie" });
      figure.settle();
      figure.group.updateMatrixWorld(true);
      const ctx = figure.group.userData.wear;
      for (const side of [1, -1] as const) {
        const spot = lobeSpot(ctx, side);
        const ring = (() => {
          let found: THREE.Mesh | null = null;
          figure.group.traverse((o) => {
            if (o.name !== "earring" || !(o as THREE.Mesh).isMesh) return;
            const p = figure.group.worldToLocal(o.getWorldPosition(new THREE.Vector3()));
            if (Math.sign(p.x) === side) found = o as THREE.Mesh;
          });
          return found as THREE.Mesh | null;
        })();
        expect(ring, `${JSON.stringify(patch)} ${side}`).not.toBeNull();
        // The ring's inner foot (in the rest frame of the lobe) against the edge under the hole.
        const g = ring!.geometry as THREE.TorusGeometry;
        const { radius, tube } = g.parameters;
        const foot = ring!.position.y - radius + tube;
        const edge = spot.edge - spot.hole[1];
        expect(Math.abs(foot - edge), `${JSON.stringify(patch)} ${side}: foot to edge`).toBeLessThan(0.0008);
        expect(ring!.position.y + radius - tube, "its top in the lobe, over the edge").toBeGreaterThan(edge + 0.0018);
      }
      figure.dispose();
    }
  }, 120000);
});
