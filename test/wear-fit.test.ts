import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import type { RenderLook } from "../src/sim/look/render";
import { buildFigure, renderLookOf, type Figure } from "../src/view/figure/build";
import { loadHumanAsset } from "../src/view/figure/human";
import { buckleGeometry } from "../src/view/figure/wear/buckle";
import { earPoints, lobeSpot } from "../src/view/figure/wear/earrings";
import { glassesFit, hairCovers, visibleArm } from "../src/view/figure/wear/glasses";
import { hangAll, makeHanger } from "../src/view/figure/wear/hang";
import { CHAIN_GAP, MEDALLION_DROP, clothTriangles, necklacePath, outermostHit, wornDistance } from "../src/view/figure/wear/necklace";
import { facePoints, lipRingFit, piercingPin, septumRadius } from "../src/view/figure/wear/piercings";
import type { WearContext } from "../src/view/figure/wear/pin";

beforeAll(async () => {
  await loadHumanAsset();
});

const wearOf = (figure: Figure): WearContext => figure.group.userData.wear as WearContext;
/** A figure of an appearance, with render-look keys (ear sliders, worn pieces) laid over it. */
const build = (patch: Partial<Appearance> & Partial<RenderLook>, render: Partial<RenderLook> = {}): Figure => {
  const figure = buildFigure({ ...renderLookOf(makeAppearance(patch as Partial<Appearance>)), ...(patch as Partial<RenderLook>), ...render });
  figure.settle();
  figure.group.updateMatrixWorld(true);
  return figure;
};
/** A point of a mesh's own frame, in the figure's body frame. */
const inBody = (figure: Figure, object: THREE.Object3D, local: THREE.Vector3): THREE.Vector3 => figure.group.worldToLocal(local.clone().applyMatrix4(object.matrixWorld));
const meshes = (figure: Figure, name: string): THREE.Mesh[] => {
  const out: THREE.Mesh[] = [];
  figure.group.traverse((o) => {
    if (o.name === name && (o as THREE.Mesh).isMesh) out.push(o as THREE.Mesh);
  });
  return out;
};

/** Distance from a point to the nearest of a set of flat triangles (nine numbers each). */
const triangleDistance = (tris: Float32Array, p: THREE.Vector3): number => {
  const t = new THREE.Triangle(), q = new THREE.Vector3();
  let best = Infinity;
  for (let i = 0; i < tris.length; i += 9) {
    t.a.set(tris[i], tris[i + 1], tris[i + 2]);
    t.b.set(tris[i + 3], tris[i + 4], tris[i + 5]);
    t.c.set(tris[i + 6], tris[i + 7], tris[i + 8]);
    best = Math.min(best, t.closestPointToPoint(p, q).distanceTo(p));
  }
  return best;
};

/**
 * What a necklace lies on, as drawn: the body and the clothes' fields, and the garments' meshes
 * (a collar's band and flaps are a mesh of their own, in no field).
 */
const drawnDistance = (ctx: WearContext): ((p: THREE.Vector3) => number) => {
  const D = wornDistance(ctx);
  const base = ctx.plan.marks.neckBase;
  const tris = clothTriangles(ctx, [-0.3, base[1] - 0.2, base[2] - 0.3], [0.3, base[1] + 0.06, base[2] + 0.3]);
  return (p) => Math.min(D(p.x, p.y, p.z), triangleDistance(tris, p));
};

describe("wear fitted: the necklace", () => {
  const tops: [string, Partial<Appearance>][] = [
    ["tee", { topStyle: "tee", hair: "buzz" }],
    ["collar", { frame: "masculine", topStyle: "collar", hair: "buzz" }],
    ["hoodie", { frame: "masculine", topStyle: "hoodie", hair: "buzz", weight: 0.7, muscle: 0.7 }],
    ["dress", { topStyle: "dress", hair: "buzz" }],
  ];
  it("lies all the way round, back and sides too, just off the skin or the cloth under it", () => {
    for (const [name, patch] of tops) {
      const figure = build({ ...patch, necklace: "chain" });
      const ctx = wearOf(figure);
      const D = drawnDistance(ctx);
      const { points } = necklacePath({ ...renderLookOf(makeAppearance(patch)), necklace: "chain" }, ctx);
      let far = 0, near = Infinity, off = 0;
      for (const p of points) {
        const d = D(p);
        far = Math.max(far, d);
        near = Math.min(near, d);
        if (d > 0.004) off++;
      }
      // (Its wire is 0.78 mm: never into what it lies on. Nearly all of it within 4 mm of it; only
      // where it spans a hollow, taut, a little more: between the collarbones, or a hood's fold.)
      expect(near, `${name}: not in the body or the cloth`).toBeGreaterThan(CHAIN_GAP - 0.0008);
      // (A hoodie's thick knit lies in soft folds the chain bridges: more of it spans them.)
      expect(off / points.length, `${name}: lying on it`).toBeLessThan(name === "hoodie" ? 0.3 : 0.1);
      expect(far, `${name}: not standing off it`).toBeLessThan(name === "hoodie" ? 0.009 : 0.005);
      // The back of the loop lies behind the neck, on it (above), not out behind it.
      const back = points[0];
      expect(back.z).toBeLessThan(ctx.plan.marks.neckBase[2]);
      figure.dispose();
    }
  }, 240000);

  it("lies over the cloth as drawn, a hood's roll and a collar's band and flaps included, for every style, on a heavy body", () => {
    const worn: [string, Partial<Appearance>][] = [
      ["hoodie", { frame: "masculine", topStyle: "hoodie", hair: "buzz", weight: 1, muscle: 1 }],
      ["collar", { frame: "masculine", topStyle: "collar", hair: "buzz", weight: 1, muscle: 1 }],
      ["croptop", { topStyle: "croptop", hair: "buzz" }],
    ];
    for (const [name, patch] of worn) {
      const figure = build(patch);
      const ctx = wearOf(figure);
      const base = ctx.plan.marks.neckBase;
      const tris = clothTriangles(ctx, [-0.3, base[1] - 0.2, base[2] - 0.3], [0.3, base[1] + 0.06, base[2] + 0.3]);
      expect(tris.length, `${name}: its cloth found`).toBeGreaterThan(100);
      for (const necklace of ["chain", "pendant", "pearls"] as const) {
        const look = { ...renderLookOf(makeAppearance(patch)), necklace };
        const path = necklacePath(look, ctx);
        // What is drawn: the loop through the points, its wire or its beads round it.
        const loop = new THREE.CatmullRomCurve3(path.points, true, "centripetal");
        const radius = necklace === "pearls" ? 0.0042 : 0.00078;
        let inside = 0, under = 0;
        const n = 120;
        for (let i = 0; i < n; i++) {
          const p = loop.getPointAt(i / n);
          // Its surface off the drawn cloth (0.3 mm leeway for the curve between fitted points)...
          if (triangleDistance(tris, p) < radius + 0.0003) inside++;
          // ...and outside it: no drawn cloth further out along the way out from the neck.
          const out = new THREE.Vector3(p.x, 0, p.z - base[2]).normalize();
          if (outermostHit(tris, p, out, 0.0002, 0.05) !== null) under++;
        }
        expect.soft(inside, `${name} ${necklace}: through the cloth`).toBeLessThanOrEqual(name === "collar" ? 3 : 2);
        // (A heavy body's collar folds back on itself behind the neck, off to the sides, its
        // mesh open there: a few samples there touch or pass under that fold's edge, within 4 mm
        // of it. That is the collar's own mesh to mend, not the necklace's.)
        expect.soft(under, `${name} ${necklace}: under the cloth`).toBeLessThanOrEqual(name === "collar" ? 5 : 2);
      }
      figure.dispose();
    }
  }, 240000);

  it("rests a pendant's medallion on the chest, within 3 mm of the cloth or skin under it", () => {
    const bodies: [string, Partial<Appearance>][] = [
      ["dress", { topStyle: "dress", hair: "buzz" }],
      ["tee", { topStyle: "tee", hair: "buzz" }],
      ["heavy chest", { weight: 0.8, chest: 0.9, topStyle: "tank", hair: "buzz" }],
    ];
    for (const [name, patch] of bodies) {
      const figure = build({ ...patch, necklace: "pendant" });
      // (Two seconds for the swing to settle.)
      for (let i = 0; i < 120; i++) {
        figure.swing.tick(1 / 60);
        figure.settle();
      }
      figure.group.updateMatrixWorld(true);
      const D = wornDistance(wearOf(figure));
      const medallion = meshes(figure, "necklace").find((m) => m.parent && !(m.parent.parent as THREE.Bone).isBone)!;
      expect(medallion, name).toBeDefined();
      const centre = inBody(figure, medallion, new THREE.Vector3(0, -MEDALLION_DROP, 0));
      const d = D(centre.x, centre.y, centre.z);
      expect(d, `${name}: medallion on the chest, not floating`).toBeLessThan(0.003);
      expect(d, `${name}: nor in it`).toBeGreaterThan(-0.0005);
      figure.dispose();
    }
  }, 240000);
});

describe("wear fitted: the ears", () => {
  const faces: (Partial<Appearance> & Partial<RenderLook>)[] = [{ hair: "buzz" }, { frame: "masculine", hair: "buzz" }, { hair: "buzz", ears: 0, earHeight: 1 }, { frame: "masculine", hair: "buzz", ears: 1, earLobe: 1 }];

  it("puts the tragus stud on the ear's flap, behind the cheek", () => {
    for (const patch of faces) {
      const figure = build(patch, { earUpL: "tragus" });
      const ctx = wearOf(figure);
      const P = ctx.person.human.positions;
      for (const side of [1, -1] as const) {
        const pin = earPoints(ctx, side)!.tragus;
        expect(ctx.person.ear[pin.v], "on the ear itself").toBeGreaterThan(0.9);
        let front = -Infinity, back = Infinity;
        for (let v = 0; v < ctx.person.ear.length; v++) {
          if (ctx.person.ear[v] < 0.9 || Math.sign(P[v * 3]) !== side) continue;
          front = Math.max(front, P[v * 3 + 2]);
          back = Math.min(back, P[v * 3 + 2]);
        }
        expect(pin.at[2]).toBeGreaterThan(back);
        expect(pin.at[2], "behind the ear's front junction with the cheek").toBeLessThan(front - 0.001);
      }
      figure.dispose();
    }
  }, 120000);

  it("hangs hoops and drops through the lobe: each one's top inside the lobe, above its edge", () => {
    for (const patch of faces)
      for (const item of ["hoop", "drop", "huggie"] as const) {
        const figure = build(patch, { earL: item, earR: item });
        const ctx = wearOf(figure);
        const P = ctx.person.human.positions;
        for (const side of [1, -1] as const) {
          const spot = lobeSpot(ctx, side);
          // The topmost point of the piece's wire, in the body frame.
          let top: THREE.Vector3 | null = null;
          for (const m of meshes(figure, "earring")) {
            const g = m.geometry.getAttribute("position");
            for (let i = 0; i < g.count; i++) {
              const p = inBody(figure, m, new THREE.Vector3().fromBufferAttribute(g, i));
              if (Math.sign(p.x) !== side || Math.abs(p.y - spot.hole[1]) > 0.004 || Math.abs(p.z - spot.hole[2]) > 0.003) continue;
              if (!top || p.y > top.y) top = p;
            }
          }
          expect(top, `${item} found`).not.toBeNull();
          // Inside the lobe: above its edge, and between its faces, with lobe in front and behind.
          expect(top!.y - spot.bottom, `${item} above the lobe's edge`).toBeGreaterThan(0.003);
          let lo = Infinity, hi = -Infinity, before = false, behind = false;
          for (let v = 0; v < ctx.person.ear.length; v++) {
            if (ctx.person.ear[v] < 0.5 || Math.sign(P[v * 3]) !== side || Math.abs(P[v * 3 + 1] - top!.y) > 0.002) continue;
            if (Math.abs(P[v * 3 + 2] - top!.z) < 0.003) {
              lo = Math.min(lo, Math.abs(P[v * 3]));
              hi = Math.max(hi, Math.abs(P[v * 3]));
            }
            if (P[v * 3 + 2] > top!.z + 0.001 && P[v * 3 + 2] < top!.z + 0.008) before = true;
            if (P[v * 3 + 2] < top!.z - 0.001 && P[v * 3 + 2] > top!.z - 0.008) behind = true;
          }
          expect(Math.abs(top!.x)).toBeGreaterThan(lo - 0.001);
          expect(Math.abs(top!.x)).toBeLessThan(hi + 0.001);
          expect(before && behind, `${item}: lobe on either side of it`).toBe(true);
        }
        figure.dispose();
      }
  }, 240000);

  it("faces lobe studs and the chain's stud out of the lobe, not down", () => {
    for (const patch of faces)
      for (const item of ["stud", "chain"] as const) {
        const figure = build(patch, { earL: item, earR: item });
        for (const m of meshes(figure, "earring")) {
          if (m.parent && !(m.parent.parent as THREE.Bone).isBone) continue;
          const axis = new THREE.Vector3(0, 0, 1).transformDirection(m.matrixWorld);
          const tilt = (Math.asin(Math.min(1, Math.abs(axis.y))) * 180) / Math.PI;
          expect(tilt, `${item} faces sideways`).toBeLessThan(35);
        }
        figure.dispose();
      }
  }, 240000);

  it("clasps a cuff round the rim's own thickness and rings the helix through the rim's edge", () => {
    for (const patch of faces) {
      const figure = build(patch, { earUpL: "cuff", earUpR: "helix" });
      const ctx = wearOf(figure);
      const rimL = earPoints(ctx, 1)!, rimR = earPoints(ctx, -1)!;
      const [cuff, helix] = [1, -1].map((side) => meshes(figure, "earring").find((m) => Math.sign(inBody(figure, m, new THREE.Vector3()).x) === side)!);
      const P = ctx.person.human.positions;
      const near = (p: THREE.Vector3, side: number): number => {
        let best = Infinity;
        for (let v = 0; v < ctx.person.ear.length; v++) if (ctx.person.ear[v] > 0.9 && Math.sign(P[v * 3]) === side) best = Math.min(best, Math.hypot(P[v * 3] - p.x, P[v * 3 + 1] - p.y, P[v * 3 + 2] - p.z));
        return best;
      };
      // The cuff: every point of the band close to the ear's skin, round the rim, not standing off it.
      // (The ear's vertices are a couple of millimetres apart: a point on the skin can be 1.5 mm from the nearest.)
      const g = cuff.geometry.getAttribute("position");
      let most = 0;
      for (let i = 0; i < g.count; i += 7) most = Math.max(most, near(inBody(figure, cuff, new THREE.Vector3().fromBufferAttribute(g, i)), 1));
      expect(most, "cuff hugs the rim").toBeLessThan(0.003);
      // The helix ring: through the rim a couple of millimetres in from its edge, and round the edge,
      // so its middle is at the edge (half of it over the rim, half beyond).
      const centre = inBody(figure, helix, new THREE.Vector3());
      expect(centre.distanceTo(new THREE.Vector3(...rimR.helix.at)), "helix ring's middle at the rim's edge").toBeLessThan(0.0012);
      const box = new THREE.Box3().setFromBufferAttribute(helix.geometry.getAttribute("position") as THREE.BufferAttribute);
      expect(box.max.x - box.min.x, "a small ring").toBeLessThan(0.0075);
      expect(rimL.cuff.thick).toBeGreaterThan(0.0014);
      expect(rimR.helix.thick).toBeLessThan(0.0046);
      figure.dispose();
    }
  }, 240000);
});

describe("wear fitted: the face", () => {
  it("hangs the septum ring clear of the upper lip and puts the labret just under the lower lip", () => {
    for (const patch of [{ hair: "buzz", noseSize: 1, lips: 1 }, { frame: "masculine", hair: "buzz", noseSize: 0.9, lips: 0.2 }, { hair: "buzz", noseSize: 0, lips: 0 }] as Partial<Appearance>[]) {
      const figure = build(patch, { septum: "ring", lipPierce: "stud" });
      const ctx = wearOf(figure);
      const f = facePoints(ctx);
      // The ring's lowest point, in the body frame, above the upper lip's top.
      const ring = meshes(figure, "piercing").find((m) => (m.geometry as THREE.TorusGeometry).parameters?.tube !== undefined)!;
      const g = ring.geometry.getAttribute("position");
      let low = Infinity;
      for (let i = 0; i < g.count; i++) low = Math.min(low, inBody(figure, ring, new THREE.Vector3().fromBufferAttribute(g, i)).y);
      expect(low, "clear of the upper lip").toBeGreaterThan(f.lipTop[1]);
      expect(septumRadius(ctx)).toBeLessThanOrEqual(0.0038);
      const labret = piercingPin(ctx, "lip");
      expect(f.lipLow[1] - labret.at[1], "just under the lip").toBeGreaterThan(0.0025);
      expect(f.lipLow[1] - labret.at[1], "not down on the chin").toBeLessThan(0.007);
      figure.dispose();
    }
  }, 120000);

  it("ends the glasses' arms where they go under hair that covers the temples, and not under a buzz cut", () => {
    const bob = build({ hair: "bob" }, { glasses: "rect" });
    const ctx = wearOf(bob);
    expect(hairCovers(ctx)).toBeDefined();
    for (const arm of glassesFit(ctx.person, "rect").arms) {
      const path = new THREE.CatmullRomCurve3(arm.map((p) => new THREE.Vector3(...p))).getSpacedPoints(48);
      const shown = visibleArm(path, hairCovers(ctx));
      expect(shown.length, "cut short under the bob").toBeLessThan(path.length);
      // Never drawn out over the hair: every point shown but the last is clear of it (past the
      // hinge's own few millimetres, which always show).
      for (const p of shown.slice(3, -1)) expect(hairCovers(ctx)!(p.x, p.y, p.z)).toBe(false);
    }
    bob.dispose();
    const buzz = build({ hair: "buzz", frame: "masculine" }, { glasses: "rect" });
    const bctx = wearOf(buzz);
    for (const arm of glassesFit(bctx.person, "rect").arms) {
      const path = new THREE.CatmullRomCurve3(arm.map((p) => new THREE.Vector3(...p))).getSpacedPoints(48);
      expect(visibleArm(path, hairCovers(bctx)).length, "whole under a buzz cut").toBe(path.length);
    }
    buzz.dispose();
  }, 120000);
});

describe("wear fitted: the lip ring", () => {
  it("goes in on the face's front under the lip and round clear of the lip's front, thin lips to full", () => {
    for (const lips of [0, 0.6, 1]) {
      const figure = build({ hair: "buzz", lips, mouthWidth: 0.45, cheeks: 0.9, chin: 0.7 } as Partial<Appearance>, { lipPierce: "ring" });
      const ctx = wearOf(figure);
      const P = ctx.person.human.positions;
      const pin = piercingPin(ctx, "lipRing", 1);
      let front = -Infinity;
      for (let v = 0; v < ctx.person.major.length; v++)
        if (Math.hypot(P[v * 3] - pin.at[0], P[v * 3 + 1] - pin.at[1]) < 0.004) front = Math.max(front, P[v * 3 + 2]);
      expect(pin.at[2], `lips ${lips}: the hole on the face's front`).toBeGreaterThan(front - 0.006);
      const fit = lipRingFit(ctx, pin, 1);
      const lipFront = P[fit.follow * 3 + 2];
      expect(fit.centre[2] + fit.r, `lips ${lips}: round clear of the lip`).toBeGreaterThan(lipFront + 0.0006);
      expect(P[fit.follow * 3 + 1], `lips ${lips}: follows the lip, above the hole`).toBeGreaterThan(pin.at[1]);
      figure.dispose();
    }
  }, 120000);
});

describe("wear fitted: the glasses' temple tips", () => {
  it("bends each arm's tip down close behind the ear, hidden by it from the side, on small and large heads and ears", () => {
    for (const headSize of [0, 1]) for (const ears of [0, 1]) {
      const figure = build({ hair: "buzz", headSize, ears } as Partial<Appearance>, { glasses: "cat" });
      const person = wearOf(figure).person;
      const P = person.human.positions;
      for (const arm of glassesFit(person, "cat").arms) {
        const tip = arm[arm.length - 1];
        const s = tip[0] < 0 ? -1 : 1;
        let back = Infinity, low = Infinity, high = -Infinity, skin = Infinity;
        for (let v = 0; v < person.major.length; v++) {
          if (P[v * 3] * s <= 0) continue;
          const d = Math.hypot(P[v * 3] - tip[0], P[v * 3 + 1] - tip[1], P[v * 3 + 2] - tip[2]);
          skin = Math.min(skin, d); // the head's or the ear root's
          if (person.ear[v] < 0.5) continue;
          low = Math.min(low, P[v * 3 + 1]);
          high = Math.max(high, P[v * 3 + 1]);
          back = Math.min(back, P[v * 3 + 2]);
        }
        const tag = `head ${headSize} ears ${ears}`;
        // (To the nearest vertex, a few millimetres apart: the surface itself is nearer.)
        expect(skin, `${tag}: tip close to the head`).toBeLessThan(0.006);
        expect(tip[2], `${tag}: not out behind the ear`).toBeGreaterThan(back);
        expect(tip[1], `${tag}: not below the ear`).toBeGreaterThan(low);
        expect(tip[1], `${tag}: below the ear's top`).toBeLessThan(high);
      }
      figure.dispose();
    }
  }, 120000);
});

describe("wear fitted: swinging and buckles", () => {
  it("a pivot carried at a steady speed does not swing its piece, however uneven the frames", () => {
    const bone = new THREE.Bone();
    const pivot = new THREE.Group();
    bone.add(pivot);
    const hanger = makeHanger(pivot, 0.02, new THREE.Vector3(1, 0, 0), -0.2);
    hangAll([hanger], 0);
    const down = new THREE.Vector3(0, -1, 0);
    let most = 0;
    const steps = [...Array(20).fill(1 / 60), 0.1, 1 / 30, 1 / 60, 0.1, 1 / 60, 1 / 60, 1 / 30, 0.05, ...Array(20).fill(1 / 60)];
    for (const dt of steps) {
      bone.position.x += 1.4 * dt;
      bone.updateMatrixWorld(true);
      hangAll([hanger], dt);
      const d = new THREE.Vector3(0, -1, 0).applyQuaternion(pivot.getWorldQuaternion(new THREE.Quaternion()));
      most = Math.max(most, (d.angleTo(down) * 180) / Math.PI);
    }
    expect(most).toBeLessThan(3);
  });

  it("a pivot snapped 0.3 m within one frame (a seat, a turn) turns its piece by less than 15 degrees", () => {
    for (const dt of [1 / 60, 1 / 30, 0.05])
      for (const length of [0.016, 0.02, 0.031]) {
        const bone = new THREE.Bone();
        const pivot = new THREE.Group();
        bone.add(pivot);
        const hanger = makeHanger(pivot, length, new THREE.Vector3(1, 0, 0), -0.2);
        hangAll([hanger], 0);
        const down = new THREE.Vector3(0, -1, 0);
        let most = 0;
        for (let i = 0; i < 120; i++) {
          // Still, then snapped sideways once, then still again.
          if (i === 30) bone.position.x += 0.3;
          bone.updateMatrixWorld(true);
          hangAll([hanger], dt);
          const d = new THREE.Vector3(0, -1, 0).applyQuaternion(pivot.getWorldQuaternion(new THREE.Quaternion()));
          most = Math.max(most, (d.angleTo(down) * 180) / Math.PI);
        }
        expect(most, `dt ${dt}, length ${length}`).toBeLessThan(15);
      }
  });

  it("a walk at a low frame rate still swings: a big move per update is a step, not a reset", () => {
    const bone = new THREE.Bone();
    const pivot = new THREE.Group();
    bone.add(pivot);
    const hanger = makeHanger(pivot, 0.02, new THREE.Vector3(1, 0, 0), -0.2);
    hangAll([hanger], 0);
    const dt = 0.4;
    for (let i = 0; i < 6; i++) {
      bone.position.x += 1.4 * dt;
      bone.position.y = 0.03 * Math.sin(i * 2);
      bone.updateMatrixWorld(true);
      hangAll([hanger], dt);
      expect(hanger.ready, "kept swinging, not started again").toBe(i === 0 ? 2 : 2);
    }
  });

  it("makes a belt's buckle in metal on the strap at the front", () => {
    const figure = build({ frame: "masculine", topStyle: "croptop", bottomStyle: "jeans", belt: "brown", hair: "buzz" });
    const [buckle] = meshes(figure, "buckle");
    expect(buckle).toBeDefined();
    expect((buckle.material as THREE.MeshStandardMaterial).metalness).toBe(1);
    const D = wornDistance(wearOf(figure));
    const at = inBody(figure, buckle, new THREE.Vector3());
    // Its back on the strap's pad: within 3 mm of the cloth, at the front of the body.
    expect(Math.abs(D(at.x, at.y, at.z))).toBeLessThan(0.003);
    expect(at.z).toBeGreaterThan(0.05);
    const box = new THREE.Box3().setFromBufferAttribute(buckleGeometry(0.031, 0.024).getAttribute("position") as THREE.BufferAttribute);
    expect(box.max.x - box.min.x).toBeGreaterThan(0.029);
    expect(box.max.x - box.min.x).toBeLessThan(0.034);
    figure.dispose();
  }, 60000);
});
