import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { HAIR_STYLES, BOTTOM_STYLES, SHOE_STYLES, TOP_STYLES, makeAppearance, randomAppearance, type Appearance } from "../src/sim/appearance";
import { BONE, BONE_NAMES } from "../src/view/figure/body";
import { buildField, meshField, sample, sphere, type Surface } from "../src/view/figure/field";
import { buildOutfit, shoeLift } from "../src/view/figure/outfit";
import { buildFoot } from "../src/view/figure/foot";
import { earShape, hairline, planHair } from "../src/view/figure/hair";
import { meshLocks, planLocks } from "../src/view/figure/locks";
import { Swing, makeChain } from "../src/view/figure/swing";
import { jointOf, loadHumanAsset } from "../src/view/figure/human";
import { bodyField, footMesh, shapePerson, skinWeigher } from "../src/view/figure/person";
import { fitHeadSpace, headField, planHeadFor } from "../src/view/figure/headplan";
import { buildFigure, hairKey } from "../src/view/figure/build";
import { poseFigure, seatFigure } from "../src/view/character";

beforeAll(async () => {
  await loadHumanAsset();
});

function bounds(surface: Surface): { min: number[]; max: number[] } {
  const min = [Infinity, Infinity, Infinity];
  const max = [-Infinity, -Infinity, -Infinity];
  for (let i = 0; i < surface.positions.length; i++) {
    min[i % 3] = Math.min(min[i % 3], surface.positions[i]);
    max[i % 3] = Math.max(max[i % 3], surface.positions[i]);
  }
  return { min, max };
}

function dressed(look: Appearance) {
  const person = shapePerson(look, shoeLift(look.shoeStyle));
  const field = bodyField(person, 0.012);
  return { person, plan: person.plan, field, weigh: skinWeigher(person) };
}

function headOf(look: Appearance) {
  const person = shapePerson(look);
  const space = fitHeadSpace(person);
  return planHeadFor(look, person, space, headField(person, space));
}

describe("figure on the MakeHuman body", () => {
  it("meshes a sphere as a closed surface with outward normals", () => {
    const surface = meshField(buildField([-0.3, -0.3, -0.3], [0.3, 0.3, 0.3], 0.02, [{ shape: sphere([0, 0, 0], 0.2), mode: "add", k: 0 }]));
    expect(surface.indices.length).toBeGreaterThan(600);
    for (let i = 0; i < surface.positions.length; i += 3) {
      const [x, y, z] = [surface.positions[i], surface.positions[i + 1], surface.positions[i + 2]];
      const r = Math.hypot(x, y, z);
      expect(r).toBeGreaterThan(0.185);
      expect(r).toBeLessThan(0.215);
      expect((x * surface.normals[i] + y * surface.normals[i + 1] + z * surface.normals[i + 2]) / r).toBeGreaterThan(0.9);
    }
    const edges = new Map<string, number>();
    for (let t = 0; t < surface.indices.length; t += 3) {
      for (let e = 0; e < 3; e++) {
        const a = surface.indices[t + e], b = surface.indices[t + ((e + 1) % 3)];
        const key = a < b ? `${a}-${b}` : `${b}-${a}`;
        edges.set(key, (edges.get(key) ?? 0) + 1);
      }
    }
    expect([...edges.values()].every((count) => count === 2)).toBe(true);
  });

  it("stands on the ground as one body of human size, the shoe lifting it", () => {
    const bare = shapePerson(makeAppearance({ shoeStyle: "barefoot" }));
    let lo = Infinity, hi = -Infinity, sx = 0;
    const P = bare.human.positions;
    for (let i = 0; i < P.length; i += 3) {
      lo = Math.min(lo, P[i + 1]);
      hi = Math.max(hi, P[i + 1]);
      sx += P[i];
    }
    expect(lo).toBeCloseTo(0, 5);
    expect(hi).toBeGreaterThan(1.55);
    expect(Math.abs(sx / (P.length / 3))).toBeLessThan(0.002);
    const m = bare.plan.marks;
    expect(m.headPivot[1] * m.scale).toBeGreaterThan(1.4);
    expect(m.headPivot[1] * m.scale).toBeLessThan(1.65);
    const heeled = shapePerson(makeAppearance({ shoeStyle: "heels" }), shoeLift("heels"));
    expect(heeled.plan.marks.hipY).toBeCloseTo(m.hipY + shoeLift("heels"), 3);
    expect(shoeLift("heels")).toBeGreaterThan(0.05);
    // The measured marks lie where a body's do.
    expect(m.waistY).toBeGreaterThan(m.hipY);
    expect(m.ribY).toBeGreaterThan(m.waistY);
    expect(m.shoulderY).toBeGreaterThan(m.ribY);
    expect(m.crotchY).toBeLessThan(m.hipY);
    expect(m.sitHeight).toBeGreaterThan(0.03);
    expect(m.sitHeight).toBeLessThan(0.2);
    expect(m.armAngle).toBeGreaterThan(0.45);
    expect(m.armAngle).toBeLessThan(0.65);
  });

  it("answers the sliders", () => {
    const marks = (patch: Partial<Appearance>) => shapePerson(makeAppearance(patch)).plan.marks;
    expect(marks({ weight: 1 }).waistHalf).toBeGreaterThan(marks({ weight: 0 }).waistHalf * 1.15);
    expect(marks({ hips: 1 }).hipHalf).toBeGreaterThan(marks({ hips: 0 }).hipHalf * 1.2);
    expect(marks({ hips: 1 }).seatHalf).toBeGreaterThan(marks({ hips: 0 }).seatHalf * 1.3);
    // The weight slider reads in the belly on both frames, and low muscle is not more weight.
    const belly = (patch: Partial<Appearance>) => {
      const person = shapePerson(makeAppearance(patch));
      const P = person.human.positions, y0 = person.plan.marks.hipY + 0.12;
      let lo = Infinity, hi = -Infinity;
      for (let i = 0; i < P.length; i += 3) {
        // (A slab a few rows of the mesh deep: on a heavy belly its rows are up to 5 cm apart.)
        if (Math.abs(P[i + 1] - y0) > 0.025 || Math.abs(P[i]) > 0.05) continue;
        lo = Math.min(lo, P[i + 2]);
        hi = Math.max(hi, P[i + 2]);
      }
      return hi - lo;
    };
    for (const frame of ["feminine", "masculine"] as const) {
      expect(belly({ frame, weight: 1 }) - belly({ frame, weight: 0 }), frame).toBeGreaterThan(0.04);
      expect(belly({ frame, muscle: 0 }), frame).toBeLessThan(belly({ frame, weight: 1 }));
    }
    // The legs slider is a few centimetres of standing height, not a different person.
    const tall = (patch: Partial<Appearance>) => {
      const P = shapePerson(makeAppearance(patch)).human.positions;
      let top = 0;
      for (let i = 1; i < P.length; i += 3) top = Math.max(top, P[i]);
      return top;
    };
    for (const frame of ["feminine", "masculine"] as const) {
      const mid = tall({ frame });
      expect(Math.abs(tall({ frame, legs: 1 }) - mid), frame).toBeLessThan(0.05);
      expect(Math.abs(tall({ frame, legs: 0 }) - mid), frame).toBeLessThan(0.05);
      expect(tall({ frame, legs: 1 }), frame).toBeGreaterThan(tall({ frame, legs: 0 }) + 0.02);
    }
    expect(marks({ height: 1 }).scale).toBeGreaterThan(marks({ height: 0 }).scale * 1.1);
    expect(marks({ frame: "masculine" }).shoulder[0]).toBeGreaterThan(marks({}).shoulder[0]);
    expect(headOf(makeAppearance({ eyeSpacing: 1 })).eye.x).toBeGreaterThan(headOf(makeAppearance({ eyeSpacing: 0 })).eye.x);
    // Every mark is measured, whatever the sliders.
    for (const patch of [{ weight: 0 }, { weight: 0.3 }, { weight: 1, muscle: 1 }, { frame: "masculine" as const, weight: 0 }, { frame: "masculine" as const, muscle: 1, height: 1 }]) {
      for (const [key, value] of Object.entries(marks(patch))) {
        for (const v of [value].flat()) if (typeof v === "number") expect(Number.isFinite(v), `${key} ${JSON.stringify(patch)}`).toBe(true);
      }
    }
  });

  it("gives cloth the bone weights of the skin under it", () => {
    const { plan, weigh } = dressed(makeAppearance());
    const bones = [0, 0, 0, 0];
    const weights = [0, 0, 0, 0];
    const m = plan.marks;
    weigh((m.elbow[0] + m.wrist[0]) / 2, (m.elbow[1] + m.wrist[1]) / 2, (m.elbow[2] + m.wrist[2]) / 2, bones, weights);
    expect(bones[0]).toBe(BONE.foreL);
    expect(weights[0]).toBeGreaterThan(0.9);
    weigh(-m.knee[0], (m.knee[1] + m.hip[1]) / 2, m.knee[2] + 0.05, bones, weights);
    expect(bones[0]).toBe(BONE.legR);
    expect(weights[0] + weights[1] + weights[2] + weights[3]).toBeCloseTo(1, 5);
    // At the elbow the cloth bends with both halves of the arm.
    weigh(m.elbow[0], m.elbow[1], m.elbow[2], bones, weights);
    expect(new Set([bones[0], bones[1]])).toEqual(new Set([BONE.armL, BONE.foreL]));
    expect(weights[0] + weights[1] + weights[2] + weights[3]).toBeCloseTo(1, 5);
  });

  it("bakes a closed distance field of the body, sealed at the eyes and mouth", () => {
    const { person, field } = dressed(makeAppearance());
    const h = person.human;
    for (const name of ["eyeL", "eyeR", "chest", "hips", "head"]) {
      const p = jointOf(h, name);
      expect(sample(field, p[0], p[1], p[2]), name).toBeLessThan(0);
    }
    // Just behind the line between the lips.
    const lips = h.asset.landmarks.lipLoop;
    const mouth = [0, 1, 2].map((a) => [...lips].reduce((s, v) => s + h.positions[v * 3 + a], 0) / lips.length);
    expect(sample(field, mouth[0], mouth[1], mouth[2] - 0.008)).toBeLessThan(0);
    const crown = jointOf(h, "headTop");
    expect(sample(field, crown[0], crown[1] + 0.05, crown[2])).toBeGreaterThan(0.03);
    expect(sample(field, 0, 1.0, 0.4)).toBeGreaterThan(0.1);
  });

  it("cuts every garment, shoe, and hairstyle", () => {
    const { plan, field, weigh } = dressed(makeAppearance());
    for (const topStyle of TOP_STYLES) {
      const outfit = buildOutfit(makeAppearance({ topStyle, bottomStyle: "jeans", shoeStyle: "barefoot" }), plan, field, weigh);
      expect(outfit.garments.length).toBeGreaterThan(0);
      for (const garment of outfit.garments) expect(garment.surface.indices.length, `${topStyle}/${garment.name}`).toBeGreaterThan(300);
      // The chest is under cloth; the face is not.
      expect(outfit.covered(0, plan.marks.ribY, plan.marks.chestFront - 0.02)).toBe(true);
      expect(outfit.covered(0, plan.marks.headPivot[1] + 0.05, 0.08)).toBe(false);
    }
    for (const bottomStyle of BOTTOM_STYLES) {
      const outfit = buildOutfit(makeAppearance({ topStyle: "tee", bottomStyle, shoeStyle: "barefoot" }), plan, field, weigh);
      const piece = outfit.garments.find((garment) => garment.name === bottomStyle);
      expect(piece, bottomStyle).toBeTruthy();
      const box = bounds(piece!.surface);
      expect(box.max[1]).toBeGreaterThan(plan.marks.hipY);
      expect(box.max[1]).toBeLessThan(plan.marks.waistY + 0.12);
    }
    for (const shoeStyle of SHOE_STYLES) {
      const look = makeAppearance({ shoeStyle });
      const person = shapePerson(look, shoeLift(shoeStyle));
      const pieces = buildFoot(look, person.plan, 1, footMesh(person, 1));
      const names = pieces.map((piece) => piece.name);
      expect(names.includes(shoeStyle), shoeStyle).toBe(shoeStyle !== "barefoot");
      for (const piece of pieces) {
        const box = bounds(piece.surface);
        expect(piece.surface.indices.length, `${shoeStyle}/${piece.name}`).toBeGreaterThan(600);
        expect(box.min[1], `${shoeStyle}/${piece.name}`).toBeGreaterThan(-0.004);
        expect(box.min[0], `${shoeStyle}/${piece.name}`).toBeGreaterThan(0);
      }
    }
    // A heel lifts the heel of the person's own foot well off the ground, and keeps the toes down.
    const footOf = (shoeStyle: Appearance["shoeStyle"]) => {
      const person = shapePerson(makeAppearance({ shoeStyle }), shoeLift(shoeStyle));
      const P = person.human.positions;
      let back = Infinity, front = -Infinity;
      for (let v = 0; v < person.major.length; v++) {
        if (person.major[v] !== BONE.footL) continue;
        back = Math.min(back, P[v * 3 + 2]);
        front = Math.max(front, P[v * 3 + 2]);
      }
      let heel = Infinity, toe = Infinity;
      for (let v = 0; v < person.major.length; v++) {
        if (person.major[v] !== BONE.footL) continue;
        if (P[v * 3 + 2] < back + 0.03) heel = Math.min(heel, P[v * 3 + 1]);
        if (P[v * 3 + 2] > front - 0.03) toe = Math.min(toe, P[v * 3 + 1]);
      }
      return { heel, toe };
    };
    expect(footOf("heels").heel).toBeGreaterThan(footOf("barefoot").heel + 0.04);
    expect(footOf("heels").toe).toBeLessThan(footOf("barefoot").toe + 0.02);
    const head = headOf(makeAppearance());
    for (const hair of HAIR_STYLES) {
      const hairPlan = planHair(makeAppearance({ hair }), head);
      if (hair === "bald") expect(hairPlan).toBeNull();
      else expect(meshField(buildField(hairPlan!.min, hairPlan!.max, 0.008, hairPlan!.ops)).indices.length, hair).toBeGreaterThan(500);
    }
  });

  it("measures the ear off the head, and hanging hair passes over it", () => {
    for (const patch of [{}, { frame: "masculine" as const }, { headSize: 0 }, { headSize: 1, frame: "masculine" as const }]) {
      for (const hair of ["long", "bob"] as const) {
        const look = makeAppearance({ ...patch, hair });
        const head = headOf(look);
        // The pinna stands well out from the side of the skull.
        expect(head.ear, JSON.stringify(patch)).toBeTruthy();
        expect(head.ear!.c[0] + head.ear!.r[0]).toBeGreaterThan(0.07);
        const set = planLocks(look, head)!;
        const mesh = meshLocks(set);
        const ears = [earShape(1, head), earShape(-1, head)];
        let inside = 0;
        for (let i = 0; i < mesh.positions.length; i += 3) {
          const [x, y, z] = [mesh.positions[i], mesh.positions[i + 1], mesh.positions[i + 2]];
          if (Math.min(ears[0].dist(x, y, z), ears[1].dist(x, y, z)) < -0.001) inside++;
        }
        // No lock passes through the ear (so the ear never pokes out through the hair).
        expect(inside / (mesh.positions.length / 3), `${hair} ${JSON.stringify(patch)}`).toBeLessThan(0.002);
      }
    }
  }, 60000);

  it("hides the ear under hanging hair from three-quarter, side and back views", () => {
    for (const patch of [{}, { frame: "masculine" as const }, { headSize: 1, jaw: 1 }, { headSize: 0 }]) {
      for (const hair of ["long", "waves", "bob"] as const) {
        const look = makeAppearance({ ...patch, hair });
        const head = headOf(look);
        const mesh = meshLocks(planLocks(look, head)!);
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute("position", new THREE.BufferAttribute(mesh.positions, 3));
        geometry.setIndex(new THREE.BufferAttribute(mesh.indices, 1));
        const hairMesh = new THREE.Mesh(geometry, new THREE.MeshBasicMaterial({ side: THREE.DoubleSide }));
        const ray = new THREE.Raycaster();
        const e = head.ear!;
        // Points just inside the pinna's outer surface, cast toward the camera: each must meet hair.
        // (Not from the front: there the face itself hides the ear, which this mesh-only check cannot see.)
        for (const view of [[0.6, 0, 0.8], [1, 0, 0], [0.6, 0, -0.8]] as const) {
          const d = new THREE.Vector3(...view).normalize();
          let seen = 0, total = 0;
          for (let a = 0; a < 24; a++) {
            for (let b = 0; b < 12; b++) {
              const th = (a / 24) * Math.PI * 2, ph = ((b + 0.5) / 12) * Math.PI;
              const n = new THREE.Vector3(Math.sin(ph) * Math.cos(th), Math.cos(ph), Math.sin(ph) * Math.sin(th));
              if (n.dot(d) <= 0) continue;
              total++;
              ray.set(new THREE.Vector3(e.c[0] + n.x * e.r[0] * 0.95, e.c[1] + n.y * e.r[1] * 0.95, e.c[2] + n.z * e.r[2] * 0.95), d);
              if (ray.intersectObject(hairMesh).length === 0) seen++;
            }
          }
          expect(seen / total, `${hair} ${JSON.stringify(patch)} ${view}`).toBeLessThan(0.03);
        }
      }
    }
  }, 120000);

  it("hides the ear under hanging hair from the studio's front camera, on both frames", () => {
    const masculine = { frame: "masculine" as const };
    for (const patch of [{}, { headSize: 1, jaw: 1 }, { headSize: 0 }, masculine, { ...masculine, headSize: 1, jaw: 1 }, { ...masculine, headSize: 0 }]) {
      for (const hair of ["long", "waves", "bob"] as const) {
        const look = makeAppearance({ ...patch, hair });
        const head = headOf(look);
        const mesh = meshLocks(planLocks(look, head)!);
        const geometry = new THREE.BufferGeometry();
        geometry.setAttribute("position", new THREE.BufferAttribute(mesh.positions, 3));
        geometry.setIndex(new THREE.BufferAttribute(mesh.indices, 1));
        const hairMesh = new THREE.Mesh(geometry, new THREE.MeshBasicMaterial({ side: THREE.DoubleSide }));
        const ray = new THREE.Raycaster();
        // The far ear seen from a camera a little to one side of the face (as the studio's face shot is):
        // points on the pinna cast toward the camera; those the face itself hides are left out.
        for (const s of [1, -1]) {
          const e = head.ear!;
          const camera = new THREE.Vector3(-s * 0.14, 0.15, 0.8);
          let seen = 0, total = 0;
          for (let a = 0; a < 24; a++) {
            for (let b = 0; b < 12; b++) {
              const th = (a / 24) * Math.PI * 2, ph = ((b + 0.5) / 12) * Math.PI;
              const n = new THREE.Vector3(Math.sin(ph) * Math.cos(th), Math.cos(ph), Math.sin(ph) * Math.sin(th));
              const o = new THREE.Vector3(s * e.c[0] + n.x * e.r[0] * 0.95, e.c[1] + n.y * e.r[1] * 0.95, e.c[2] + n.z * e.r[2] * 0.95);
              const d = camera.clone().sub(o).normalize();
              if (n.dot(d) <= 0) continue;
              let face = false;
              for (let t = 0.004; t < 0.2 && !face; t += 0.002) face = head.scalp.dist(o.x + d.x * t, o.y + d.y * t, o.z + d.z * t) < -0.001;
              if (face) continue;
              total++;
              ray.set(o, d);
              if (ray.intersectObject(hairMesh).length === 0) seen++;
            }
          }
          expect(seen / total, `${hair} ${JSON.stringify(patch)} ${s}`).toBeLessThan(hair === "bob" ? 0.08 : 0.13);
        }
      }
    }
  }, 120000);

  it("never lays hanging hair into the face, across the face and head sliders", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      for (const patch of [{}, { headSize: 0 }, { headSize: 1 }, { jaw: 0 }, { jaw: 1 }, { cheeks: 1 }, { ears: 1 }]) {
        for (const hair of ["long", "waves", "bob"] as const) {
          const look = makeAppearance({ frame, ...patch, hair });
          const head = headOf(look);
          const mesh = meshLocks(planLocks(look, head)!);
          const line = hairline(hair, frame === "feminine");
          let inside = 0, over = 0;
          for (let i = 0; i < mesh.positions.length; i += 3) {
            const [x, y, z] = [mesh.positions[i], mesh.positions[i + 1], mesh.positions[i + 2]];
            // Hair lying over bare skin (outside the hairline), on the head.
            if (line(x, y, z) > -0.004 || y < -0.02 || z < -0.06) continue;
            over++;
            if (head.scalp.dist(x, y, z) < -0.001) inside++;
          }
          expect(over, `${frame} ${hair} ${JSON.stringify(patch)}`).toBeGreaterThan(1000);
          expect(inside, `${frame} ${hair} ${JSON.stringify(patch)}`).toBe(0);
        }
      }
    }
  }, 300000);

  it("builds a dressed, haired, skinned person the pose code drives", () => {
    for (const look of [makeAppearance({ hair: "long", topStyle: "dress", shoeStyle: "heels" }), makeAppearance({ frame: "masculine", hair: "crop", shoeStyle: "barefoot" })]) {
      const figure = buildFigure(look);
      expect(figure.bones.map((b) => b.name)).toEqual([...BONE_NAMES]);
      const names: string[] = [];
      figure.group.traverse((o) => names.push(o.name));
      for (const name of ["body", "hair", "eye", "teeth"]) expect(names).toContain(name);
      const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh;
      // Skin under the clothes is not drawn.
      expect(body.geometry.index!.count).toBeLessThan(body.geometry.getAttribute("position").count * 2 * 3);
      expect(body.geometry.getAttribute("faceUv")).toBeTruthy();
      for (const mesh of figure.group.children) {
        const skinned = mesh as THREE.SkinnedMesh;
        if (!skinned.isSkinnedMesh) continue;
        const w = skinned.geometry.getAttribute("skinWeight");
        for (let i = 0; i < w.count; i += 97) expect(w.getX(i) + w.getY(i) + w.getZ(i) + w.getW(i), mesh.name).toBeCloseTo(1, 3);
      }
      poseFigure(figure, "walk", 1.2, 0.8);
      expect(figure.bones[BONE.legL].rotation.x).not.toBe(0);
      // The jaw opens only past the resting -0.1.
      figure.express("jaw", 0.5);
      expect(body.morphTargetInfluences![0]).toBeCloseTo(0.6, 5);
      figure.express("jaw", -0.1);
      expect(body.morphTargetInfluences![0]).toBe(0);
      figure.blink(1);
      expect(body.morphTargetInfluences![6]).toBe(1);
      figure.dispose();
    }
  }, 60000);

  it("repaints a change of clothes' colour in place and rebuilds for anything else", () => {
    const look = makeAppearance({ topStyle: "collar", top: "#f4f1ec", bottomStyle: "jeans", shoeStyle: "sneakers", print: "none" });
    const figure = buildFigure(look);
    const shirt = figure.group.getObjectByName("shirt") as THREE.Mesh;
    const shoe = figure.group.getObjectByName("sneakers") as THREE.Mesh;
    const before = Float32Array.from(shirt.geometry.getAttribute("color").array as Float32Array);
    const shoeBefore = Float32Array.from(shoe.geometry.getAttribute("color").array as Float32Array);
    expect(figure.recolor({ ...look, top: "#2c3e6b", shoes: "#c8202c" })).toBe(true);
    const after = shirt.geometry.getAttribute("color").array as Float32Array;
    // The shirt turned from near white to dark blue, and the shoes changed too.
    expect(after[0] + after[1] + after[2]).toBeLessThan((before[0] + before[1] + before[2]) * 0.5);
    expect(Array.from(shoe.geometry.getAttribute("color").array as Float32Array).some((v, i) => Math.abs(v - shoeBefore[i]) > 0.05)).toBe(true);
    expect(figure.recolor({ ...look, top: "#2c3e6b", shoes: "#c8202c", topStyle: "tee" })).toBe(false);
    expect(figure.recolor({ ...look, top: "#2c3e6b", shoes: "#c8202c", skin: "#6f432b" })).toBe(false);
    figure.dispose();
  });

  it("wraps a seated skirt round the thighs instead of standing it out as a drum", () => {
    for (const bottomStyle of ["mini", "skirt"] as const) {
      const figure = buildFigure(makeAppearance({ bottomStyle, topStyle: "sweater", hair: "bald", shoeStyle: "barefoot" }));
      const skirt = figure.group.getObjectByName(bottomStyle) as THREE.SkinnedMesh;
      const { marks } = figure.plan;
      // Front-to-back depth of the cloth (in rest space) well below the crotch.
      const depth = (): number => {
        const P = skirt.geometry.getAttribute("position").array as Float32Array;
        let lo = Infinity, hi = -Infinity;
        for (let i = 0; i < P.length; i += 3) if (P[i + 1] < marks.crotchY - 0.04 && P[i + 1] > marks.crotchY - 0.08) { lo = Math.min(lo, P[i + 2]); hi = Math.max(hi, P[i + 2]); }
        return hi - lo;
      };
      poseFigure(figure, "idle", 0);
      figure.settle();
      const standing = depth();
      poseFigure(figure, "sit", 0);
      figure.settle();
      const seated = depth();
      expect(seated, bottomStyle).toBeLessThan(standing - 0.01);
      expect(seated, bottomStyle).toBeLessThan(marks.thighRadius * 2 + 0.05);
      // And back again on standing up.
      poseFigure(figure, "idle", 0);
      figure.settle();
      expect(depth()).toBeCloseTo(standing, 5);
      figure.dispose();
    }
  });

  it("sits with the soles on the floor whatever the legs", () => {
    for (const patch of [{}, { frame: "masculine" as const }, { frame: "masculine" as const, legs: 1, height: 1 }, { legs: 0, height: 0 }]) {
      const figure = buildFigure(makeAppearance({ ...patch, hair: "bald", shoeStyle: "barefoot" }));
      poseFigure(figure, "sit", 0);
      seatFigure(figure, 0.46);
      figure.group.updateMatrixWorld(true);
      const { joints, marks } = figure.plan;
      for (const foot of [BONE.footL, BONE.footR]) {
        const ankle = figure.bones[foot].getWorldPosition(new THREE.Vector3());
        // The ankle stands as high over the floor as it does standing.
        expect(ankle.y, JSON.stringify(patch)).toBeCloseTo(joints[foot][1] * marks.scale, 2);
      }
      const hips = figure.bones[BONE.hips].getWorldPosition(new THREE.Vector3());
      expect(hips.y).toBeGreaterThan(0.46);
      figure.dispose();
    }
  }, 60000);

  it("keeps painted hair off the ear but not off the skin round it", () => {
    const person = shapePerson(makeAppearance({ frame: "masculine" }));
    const P = person.human.positions;
    const lobe = person.human.asset.landmarks.earLobeL;
    const at = [0, 1, 2].map((a) => [...lobe].reduce((s, v) => s + P[v * 3 + a], 0) / lobe.length);
    let onEar = 0, behind = 0, behindHigh = 0;
    for (let v = 0; v < person.ear.length; v++) {
      const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
      if (Math.hypot(x - at[0], y - at[1], z - at[2]) < 0.006) onEar = Math.max(onEar, person.ear[v]);
      // On the skull 3 cm behind the lobe, and 3 cm behind and 3 cm above it.
      if (x > 0 && Math.abs(z - (at[2] - 0.03)) < 0.006 && Math.abs(y - at[1]) < 0.006) behind = Math.max(behind, person.ear[v]);
      if (x > 0 && Math.abs(z - (at[2] - 0.03)) < 0.006 && Math.abs(y - (at[1] + 0.03)) < 0.006) behindHigh = Math.max(behindHigh, person.ear[v]);
    }
    expect(onEar).toBeGreaterThan(0.9);
    expect(behind).toBeLessThan(0.1);
    expect(behindHigh).toBeLessThan(0.1);
  });

  it("swings a hanging weight behind a walk and lets it settle", () => {
    const stopAtBody = (offset: THREE.Vector3) => {
      offset.z = Math.min(offset.z, 0.008);
    };
    const chain = makeChain(new THREE.Vector3(0, 0.1, -0.09), [new THREE.Vector3(0, -0.07, -0.1), new THREE.Vector3(0, -0.25, -0.1)], stopAtBody);
    const swing = new Swing([chain]);
    const place = new THREE.Vector3(0, 1.5, 0);
    const facing = Math.PI / 2;
    const tip = chain.offsets[1];
    // Walking forward, the tip trails behind, further than the weight above it.
    for (let i = 0; i < 90; i++) {
      place.x += 1.7 / 60;
      swing.update(1 / 60, place, facing, 1);
    }
    expect(tip.z).toBeLessThan(-0.05);
    expect(tip.z).toBeLessThan(chain.offsets[0].z);
    expect(Math.abs(tip.x)).toBeLessThan(0.002);
    // On stopping it swings forward past where it hangs, but not into the body.
    let furthest = -1;
    for (let i = 0; i < 40; i++) {
      swing.update(1 / 60, place, facing, 1);
      furthest = Math.max(furthest, tip.z);
    }
    expect(furthest).toBeGreaterThan(0);
    expect(furthest).toBeLessThanOrEqual(0.008 + 1e-6);
    // Then it comes to rest.
    for (let i = 0; i < 400; i++) swing.update(1 / 60, place, facing, 1);
    expect(tip.length()).toBeLessThan(0.002);
    // A link never stretches.
    const link = chain.weights[1].p.distanceTo(chain.weights[0].p);
    expect(link).toBeCloseTo(0.18, 3);
  });

  it("draws the same stranger from the same seed", () => {
    const roll = (seed: number) => {
      let state = seed;
      return randomAppearance(() => {
        state = (state * 1664525 + 1013904223) >>> 0;
        return state / 4294967296;
      });
    };
    expect(roll(11)).toEqual(roll(11));
    expect(roll(11)).not.toEqual(roll(12));
    const look = roll(5);
    for (const key of ["height", "weight", "eyeSize", "lips"] as const) {
      expect(look[key]).toBeGreaterThanOrEqual(0);
      expect(look[key]).toBeLessThanOrEqual(1);
    }
  });
  it("keeps the hair's form through chin, nose and weight changes, but not a new skull or hairstyle", () => {
    for (const hair of ["crop", "long"] as const) {
      const base = makeAppearance({ frame: hair === "long" ? "feminine" : "masculine", hair });
      const key = (patch: Partial<Appearance>) => {
        const look = { ...base, ...patch };
        return hairKey(look, shapePerson(look));
      };
      const k0 = key({});
      expect(key({ chin: 0.9 })).toBe(k0);
      expect(key({ noseSize: 0.9 })).toBe(k0);
      expect(key({ weight: base.weight + 0.25 })).toBe(k0);
      expect(key({ headSize: 0.95 })).not.toBe(k0);
      expect(key({ ears: 0.9 })).not.toBe(k0);
      expect(key({ hair: hair === "long" ? "bob" : "sidepart" })).not.toBe(k0);
    }
  });
});
