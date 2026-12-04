import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type HairStyle } from "../src/sim/appearance";
import { BONE } from "../src/view/figure/body";
import { loadHumanAsset } from "../src/view/figure/human";
import { buildFigure, type Figure } from "../src/view/figure/build";
import { RIG_CAPSULES, RIG_LINKS, deformHairPoint, type HairRig } from "../src/view/figure/hairrig";
import { SLEEP_LIE, poseFigure, seatFigure, swingFigure, walkRate } from "../src/view/character";

beforeAll(async () => {
  await loadHumanAsset();
});

/** How far clear of a body proxy the hanging hair is kept, head units. */
const SKIN = 0.008;
const L = RIG_LINKS;

type Bent = { rest: THREE.Vector3; bent: THREE.Vector3; h: number; rig: [number, number, number, number] };

/** Every hanging vertex of the hair's locks, bent as the shader bends it, in head space. */
function bentLocks(figure: Figure, every = 7, name = "hair-locks"): Bent[] {
  const rig = figure.swing.hair as HairRig;
  const locks = figure.group.getObjectByName(name) as THREE.Mesh;
  const pos = locks.geometry.getAttribute("position");
  const att = locks.geometry.getAttribute("hairRig");
  const out: Bent[] = [];
  for (let i = 0; i < pos.count; i += every) {
    const rest = new THREE.Vector3().fromBufferAttribute(pos, i);
    const r: [number, number, number, number] = [att.getX(i), att.getY(i), att.getZ(i), att.getW(i)];
    const bent = deformHairPoint(rig.uniforms, r, rest, new THREE.Vector3());
    out.push({ rest, bent, h: att.getW(i), rig: r });
  }
  return out;
}

/** The hair's locks and the solid hair under them, bent, as one mesh in the world (for casting rays). */
function bentMesh(figure: Figure): THREE.Mesh {
  const head = figure.group.getObjectByName("head-shape")!;
  head.updateWorldMatrix(true, false);
  const positions: number[] = [];
  const index: number[] = [];
  for (const name of ["hair-locks", "hair"]) {
    const bent = bentLocks(figure, 1, name);
    const base = positions.length / 3;
    for (const { bent: b } of bent) {
      const w = b.clone().applyMatrix4(head.matrixWorld);
      positions.push(w.x, w.y, w.z);
    }
    const geometry = (figure.group.getObjectByName(name) as THREE.Mesh).geometry;
    const idx = geometry.getIndex()!;
    for (let i = 0; i < idx.count; i++) index.push(base + idx.getX(i));
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(positions, 3));
  g.setIndex(index);
  return new THREE.Mesh(g, new THREE.MeshBasicMaterial({ side: THREE.DoubleSide }));
}

/** The worst stretch of any edge of the hanging locks, bent against rest: bent / (rest + 2 mm). */
function worstStretch(figure: Figure): number {
  const locks = figure.group.getObjectByName("hair-locks") as THREE.Mesh;
  const bent = bentLocks(figure, 1);
  const idx = locks.geometry.getIndex()!;
  let worst = 0;
  for (let i = 0; i < idx.count; i += 3) {
    for (let e = 0; e < 3; e++) {
      const a = bent[idx.getX(i + e)], b = bent[idx.getX(i + ((e + 1) % 3))];
      if (a.h < 0.1 && b.h < 0.1) continue;
      worst = Math.max(worst, a.bent.distanceTo(b.bent) / (a.rest.distanceTo(b.rest) + 0.002));
    }
  }
  return worst;
}

/** As worstStretch, but only within a sheet: not the edges that join the hair either side of a parting. */
function sheetStretch(figure: Figure): number {
  const rig = figure.swing.hair as HairRig;
  const locks = figure.group.getObjectByName("hair-locks") as THREE.Mesh;
  const bent = bentLocks(figure, 1);
  const idx = locks.geometry.getIndex()!;
  const inSheet = (b: Bent) => rig.spec.joined[Math.min(b.rig[0], b.rig[1])] || b.rig[2] < 0.02 || b.rig[2] > 0.98;
  let worst = 0;
  for (let i = 0; i < idx.count; i += 3) {
    for (let e = 0; e < 3; e++) {
      const a = bent[idx.getX(i + e)], b = bent[idx.getX(i + ((e + 1) % 3))];
      if ((a.h < 0.1 && b.h < 0.1) || !inSheet(a) || !inSheet(b)) continue;
      worst = Math.max(worst, a.bent.distanceTo(b.bent) / (a.rest.distanceTo(b.rest) + 0.002));
    }
  }
  return worst;
}

/**
 * Lay the person on the back as the game does: "clip" is the upright lying frame a clip pitches back
 * onto the bed (as the studio draws sleep); "bed" is the sleep pose itself, which lays the body down
 * about the hips with the wrapper level, as the person is held on the mattress.
 */
type LieFrame = "clip" | "bed";
const LIE_FRAMES: LieFrame[] = ["clip", "bed"];
function layDown(figure: Figure, how: LieFrame): void {
  poseFigure(figure, how === "clip" ? "lie" : "sleep", 0, 0, 0);
  figure.group.rotation.x = how === "clip" ? SLEEP_LIE : 0;
  figure.group.position.y = 0.45;
}

function settle(figure: Figure, frames = 90): void {
  for (let i = 0; i < frames; i++) swingFigure(figure, figure.group, figure.group.rotation.y, 1 / 60);
}

/** The tip of every chain, in the world. */
function chainTips(figure: Figure): THREE.Vector3[] {
  const rig = figure.swing.hair as HairRig;
  const head = figure.group.getObjectByName("head-shape")!;
  return rig.spec.chains.map((_, k) => rig.uniforms.joints[k * (L + 1) + L].clone().applyMatrix4(head.matrixWorld));
}

/** Every joint of every chain, in the world. */
function chainJoints(figure: Figure): THREE.Vector3[] {
  const rig = figure.swing.hair as HairRig;
  const head = figure.group.getObjectByName("head-shape")!;
  const out: THREE.Vector3[] = [];
  rig.spec.chains.forEach((_, k) => {
    for (let j = 1; j <= L; j++) out.push(rig.uniforms.joints[k * (L + 1) + j].clone().applyMatrix4(head.matrixWorld));
  });
  return out;
}

/** How far `p` (head space) lies outside capsule `c` of the rig's proxies, head units. */
function gap(figure: Figure, p: THREE.Vector3, c: number): number {
  const u = (figure.swing.hair as HairRig).uniforms;
  const a = u.caps[c * 2], b = u.caps[c * 2 + 1];
  const seg = new THREE.Line3(new THREE.Vector3(a.x, a.y, a.z), new THREE.Vector3(b.x, b.y, b.z));
  return seg.closestPointToPoint(p, true, new THREE.Vector3()).distanceTo(p) - a.w;
}

describe("hanging hair rig", () => {
  const looks: [HairStyle, "feminine" | "masculine", number][] = [
    ["long", "feminine", 0.5],
    ["waves", "feminine", 1],
    ["bob", "feminine", 0],
    ["long", "masculine", 0.8],
    ["pony", "feminine", 0.5],
  ];

  it("rigs the hair that hangs, and leaves short hair, curls and a bun as built", () => {
    for (const hair of ["crop", "sidepart", "buzz", "curls", "tie", "bald"] as const) {
      const figure = buildFigure(makeAppearance({ hair }));
      expect(figure.swing.hair, hair).toBeNull();
      figure.dispose();
    }
    for (const [hair, frame] of looks) {
      const figure = buildFigure(makeAppearance({ hair, frame }));
      expect(figure.swing.hair, hair).not.toBeNull();
      figure.dispose();
    }
  }, 120000);

  it("bends nothing in the pose the hair was built in", () => {
    for (const [hair, frame, weight] of looks) {
      const figure = buildFigure(makeAppearance({ hair, frame, weight }));
      figure.group.updateMatrixWorld(true);
      settle(figure, 5);
      let worst = 0;
      for (const { rest, bent } of bentLocks(figure, 5)) worst = Math.max(worst, rest.distanceTo(bent));
      expect(worst, `${hair} ${frame}`).toBeLessThan(0.0015);
      figure.dispose();
    }
  }, 120000);

  it("lets hair fall along gravity when the head tilts, instead of standing off like a board", () => {
    const figure = buildFigure(makeAppearance({ hair: "long" }));
    poseFigure(figure, "idle", 0, 0, 0);
    settle(figure);
    const head = figure.bones[BONE.head];
    const upright = chainTips(figure);
    head.rotation.z += 0.45;
    settle(figure);
    const tilted = chainTips(figure);
    // The tips of the hair at the sides move far less than they would held rigid to the head.
    figure.group.updateMatrixWorld(true);
    const pivot = head.getWorldPosition(new THREE.Vector3());
    const axis = new THREE.Vector3(0, 0, 1);
    for (const k of [2, 6]) {
      const rigid = upright[k].clone().sub(pivot).applyAxisAngle(axis, 0.45).add(pivot);
      const moved = tilted[k].distanceTo(upright[k]);
      expect(moved, `chain ${k}`).toBeLessThan(rigid.distanceTo(upright[k]) * 0.6);
    }
    // And the hanging hair below the jaw still hangs down: the middle back chain's last link within 20° of plumb.
    const u = (figure.swing.hair as HairRig).uniforms;
    const hs = figure.group.getObjectByName("head-shape")!.matrixWorld;
    const back = new THREE.Vector3().subVectors(tilted[4], u.joints[4 * (L + 1) + L - 1].clone().applyMatrix4(hs)).normalize();
    expect(back.dot(new THREE.Vector3(0, -1, 0))).toBeGreaterThan(Math.cos((20 * Math.PI) / 180));
    figure.dispose();
  }, 60000);

  it("keeps long hair out of the shoulders, chest and arms when the head turns, bows or the person walks", () => {
    for (const [hair, frame, weight] of looks.filter(([h]) => h !== "pony")) {
      const figure = buildFigure(makeAppearance({ hair, frame, weight }));
      const check = (what: string) => {
        let hanging = 0, pinched = 0;
        for (const { bent, rest, h } of bentLocks(figure, 11)) {
          if (h < 0.3) continue;
          hanging++;
          // (Where an upper arm swings in against the side, the hair caught between them is pinched
          // into one or the other: only a little of it, ever.)
          if (Math.min(gap(figure, bent, 4), gap(figure, bent, 5)) < SKIN * 1.5 && Math.min(gap(figure, bent, 2), gap(figure, bent, 3)) < SKIN * 0.5) {
            pinched++;
            continue;
          }
          for (let c = 0; c < RIG_CAPSULES; c++) {
            // (A cheek's round is at the skin, and the hair laid against the cheek at rest keeps its place
            // there: it is never pushed in further than it lay.)
            const least = c >= 7 ? Math.min(SKIN * 0.5, gap(figure, rest, c) - 0.001) : SKIN * 0.5;
            expect(gap(figure, bent, c), `${hair} ${frame} ${what} capsule ${c}`).toBeGreaterThan(least);
          }
        }
        expect(pinched / hanging, `${hair} ${frame} ${what} pinched`).toBeLessThan(0.02);
      };
      poseFigure(figure, "idle", 0, 0, 0);
      figure.bones[BONE.head].rotation.y += 0.8;
      settle(figure);
      check("head turned");
      poseFigure(figure, "idle", 0, 0, 0);
      figure.bones[BONE.head].rotation.x += 0.5;
      settle(figure);
      check("head bowed");
      for (let f = 0; f < 40; f++) {
        poseFigure(figure, "walk", f * 0.25, 1, 0);
        figure.group.position.z += 0.02;
        swingFigure(figure, figure.group, 0, 1 / 30);
        if (f % 10 === 9) check(`walking ${f}`);
      }
      figure.dispose();
    }
  }, 240000);

  it("lays hair on the pillow when lying down, not through it", () => {
    for (const [hair, frame, weight] of looks) for (const how of LIE_FRAMES) {
      const figure = buildFigure(makeAppearance({ hair, frame, weight }));
      layDown(figure, how);
      settle(figure);
      const u = (figure.swing.hair as HairRig).uniforms;
      expect(u.floor.w, hair).toBeGreaterThan(-100);
      for (const { bent, h } of bentLocks(figure, 11)) {
        if (h < 0.3) continue;
        expect(bent.dot(new THREE.Vector3(u.floor.x, u.floor.y, u.floor.z)) - u.floor.w, `${hair} ${frame}`).toBeGreaterThan(-1e-4);
      }
      // Standing again, the pillow is gone.
      figure.group.rotation.x = 0;
      figure.group.position.y = 0;
      poseFigure(figure, "idle", 0, 0, 0);
      settle(figure, 3);
      expect(u.floor.w).toBeLessThan(-100);
      figure.dispose();
    }
  }, 240000);

  it("lays the hair in front down the chest when lying on the back, on it, not through it or standing off it", () => {
    for (const hair of ["long", "waves"] as const) for (const how of LIE_FRAMES) {
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      layDown(figure, how);
      settle(figure, 150);
      const rig = figure.swing.hair as HairRig;
      let count = 0;
      for (const { bent, h, rig: r } of bentLocks(figure, 5)) {
        // (Hair in front: wholly on the chains that go forward over the shoulder, well down them.)
        if (h < 0.5 || !rig.spec.front[Math.round(r[0])] || !rig.spec.front[Math.round(r[1])]) continue;
        count++;
        const chest = Math.min(gap(figure, bent, 2), gap(figure, bent, 3));
        expect(chest, `${hair} through the chest`).toBeGreaterThan(-0.002);
        // (Out at the side it lies on the top of the shoulder or the upper arm laid over the body: on them, not off.)
        const body = Math.min(chest, gap(figure, bent, 1), gap(figure, bent, 4), gap(figure, bent, 5));
        // (Measured to the body's capsules, which lie inside the chest's own surface, and the chains keep a
        // centimetre or two over them; nine chains carry the sheet, so between them it bridges the hollow
        // under the collarbone a little.)
        expect(body, `${hair} standing off the chest`).toBeLessThan(0.05);
      }
      expect(count, hair).toBeGreaterThan(50);
      figure.dispose();
    }
  }, 120000);

  it("trails behind a walk, swings, and comes to rest when the person stops", () => {
    const figure = buildFigure(makeAppearance({ hair: "long" }));
    const head = figure.group.getObjectByName("head-shape")!;
    poseFigure(figure, "idle", 0, 0, 0);
    settle(figure);
    const at = (k: number) => chainTips(figure)[k].applyMatrix4(head.matrixWorld.clone().invert());
    const rest = at(4);
    // Walking forward (+z), the hair at the back trails behind (to -z).
    let trail = 0;
    for (let f = 0; f < 60; f++) {
      poseFigure(figure, "idle", 0, 0, 0);
      figure.group.position.z += 2.2 / 60;
      swingFigure(figure, figure.group, 0, 1 / 60);
      trail = Math.min(trail, at(4).z - rest.z);
    }
    expect(trail).toBeLessThan(-0.008);
    for (let f = 0; f < 400; f++) swingFigure(figure, figure.group, 0, 1 / 60);
    expect(at(4).distanceTo(rest)).toBeLessThan(0.002);
    figure.dispose();
  }, 60000);

  it("sits with the hair down the back, not into it", () => {
    const figure = buildFigure(makeAppearance({ hair: "long" }));
    poseFigure(figure, "sit", 0, 0, 0);
    seatFigure(figure, 0.46);
    settle(figure);
    for (const { bent, h } of bentLocks(figure, 11)) {
      if (h < 0.3) continue;
      for (let c = 0; c < RIG_CAPSULES; c++) expect(gap(figure, bent, c)).toBeGreaterThan(SKIN * 0.5);
    }
    figure.dispose();
  }, 60000);

  it("never stretches or folds a lock as it bends: walking, head turned", () => {
    for (const [hair, frame, weight] of [["long", "feminine", 0.5], ["waves", "feminine", 1], ["long", "feminine", 1], ["bob", "feminine", 0]] as const) {
      const figure = buildFigure(makeAppearance({ hair, frame, weight }));
      for (let f = 0; f < 36; f++) {
        poseFigure(figure, "walk", f * 0.25, 1, 0);
        figure.group.position.z += 0.022;
        swingFigure(figure, figure.group, 0, 1 / 30);
        if (f % 6 === 5) expect(worstStretch(figure), `${hair} ${weight} walking ${f}`).toBeLessThan(1.5);
      }
      for (const turn of [0.5, 1.2]) {
        poseFigure(figure, "idle", 0, 0, 0);
        figure.bones[BONE.head].rotation.y += turn;
        settle(figure);
        // (Turned as far as the neck goes, the front and back sheets part at the parting over the shoulder,
        // and a bob's ends are held off the cheek it swings against: the few faces that join them across
        // draw out to a little over twice their length, never more.)
        expect(worstStretch(figure), `${hair} ${weight} turned ${turn}`).toBeLessThan(turn < 1 ? 2 : 2.4);
      }
      figure.dispose();
    }
  }, 300000);

  it("keeps the back covered: no gap down the seam behind, standing or with the head turned", () => {
    for (const hair of ["long", "waves"] as const) {
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      poseFigure(figure, "idle", 0, 0, 0);
      settle(figure);
      figure.group.updateMatrixWorld(true);
      const nape = figure.bones[BONE.neck].getWorldPosition(new THREE.Vector3());
      const caster = new THREE.Raycaster();
      const rays: THREE.Vector3[] = [];
      for (let y = 0.04; y >= -0.2; y -= 0.02) for (let x = -0.06; x <= 0.0601; x += 0.015) rays.push(new THREE.Vector3(nape.x + x, nape.y + y, nape.z - 1));
      const hits = (mesh: THREE.Mesh) =>
        rays.map((o) => {
          caster.set(o, new THREE.Vector3(0, 0, 1));
          caster.far = 0.95;
          return caster.intersectObject(mesh).length > 0;
        });
      const rest = hits(bentMesh(figure));
      // At the nape, straight down the middle of the back, every ray meets hair.
      rays.forEach((o, i) => {
        if (Math.abs(o.x - nape.x) < 0.035 && o.y < nape.y + 0.03 && o.y > nape.y - 0.12) expect(rest[i], `${hair} rest ${o.x.toFixed(3)} ${o.y.toFixed(3)}`).toBe(true);
      });
      for (const turn of [0.5, 1.2]) {
        poseFigure(figure, "idle", 0, 0, 0);
        figure.bones[BONE.head].rotation.y += turn;
        settle(figure);
        figure.group.updateMatrixWorld(true);
        const now = hits(bentMesh(figure));
        // (Turned far, the roots behind the head have gone round with it, and the top of the back on the side
        // the face turns to shows a little at the shoulder blade; below the shoulders the fall stays whole.)
        const lost = rays.filter((o, i) => rest[i] && !now[i] && (turn < 1 || o.y < nape.y - 0.08));
        expect(lost.map((o) => `${(o.x - nape.x).toFixed(3)},${(o.y - nape.y).toFixed(3)}`), `${hair} turned ${turn}: rays through the hair behind`).toEqual([]);
      }
      figure.dispose();
    }
  }, 240000);

  it("keeps the chains clear of the chest and shoulders on a heavy body walking", () => {
    const figure = buildFigure(makeAppearance({ hair: "long", frame: "feminine", weight: 1, chest: 1, muscle: 1 }));
    const rig = figure.swing.hair as HairRig;
    const head = figure.group.getObjectByName("head-shape")!;
    for (let f = 0; f < 40; f++) {
      poseFigure(figure, "walk", f * 0.25, 1, 0);
      figure.group.position.z += 0.022;
      swingFigure(figure, figure.group, 0, 1 / 30);
      if (f % 4 !== 3) continue;
      const inv = head.matrixWorld.clone().invert();
      for (const p of chainJoints(figure)) {
        const q = p.applyMatrix4(inv);
        for (const c of [1, 2, 3]) {
          const a = rig.uniforms.caps[c * 2], b = rig.uniforms.caps[c * 2 + 1];
          const d = new THREE.Line3(new THREE.Vector3(a.x, a.y, a.z), new THREE.Vector3(b.x, b.y, b.z)).closestPointToPoint(q, true, new THREE.Vector3()).distanceTo(q);
          expect(d, `capsule ${c} frame ${f}`).toBeGreaterThan(a.w * 0.8);
        }
      }
    }
    figure.dispose();
  }, 120000);

  it("moves the same at 20 and at 60 frames a second, and is steady however long a frame", () => {
    for (const hair of ["long", "bob"] as const) {
      const tips: THREE.Vector3[][] = [];
      for (const fps of [20, 60]) {
        const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
        poseFigure(figure, "idle", 0, 0, 0);
        settle(figure);
        const head = figure.group.getObjectByName("head-shape")!;
        for (let f = 0; f < 3 * fps; f++) {
          poseFigure(figure, "walk", (f / fps) * 7, 1, 0);
          figure.group.position.z += 1.3 / fps;
          swingFigure(figure, figure.group, 0, 1 / fps);
        }
        const inv = head.matrixWorld.clone().invert();
        tips.push(chainTips(figure).map((p) => p.applyMatrix4(inv)));
        figure.dispose();
      }
      tips[0].forEach((p, k) => expect(p.distanceTo(tips[1][k]), `${hair} chain ${k}`).toBeLessThan(0.01));
      // A very long frame (a paused tab), then ordinary ones: back at rest, not flung off and stuck.
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      poseFigure(figure, "idle", 0, 0, 0);
      settle(figure, 200);
      const head = figure.group.getObjectByName("head-shape")!;
      const inv = head.matrixWorld.clone().invert();
      const rest = chainTips(figure).map((p) => p.applyMatrix4(inv));
      swingFigure(figure, figure.group, 0, 5);
      settle(figure, 60);
      chainTips(figure).forEach((p, k) => expect(p.applyMatrix4(inv).distanceTo(rest[k]), `${hair} after a long frame, chain ${k}`).toBeLessThan(0.002));
      figure.dispose();
    }
  }, 240000);

  it("cuts to the new pose rather than whipping out when the person is moved onto a seat", () => {
    for (const hair of ["long", "bob", "pony"] as const) {
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      poseFigure(figure, "idle", 0, 0, 0);
      settle(figure);
      const head = figure.group.getObjectByName("head-shape")!;
      // Snapped 0.4 m across onto a chair and sat down, in one frame.
      figure.group.position.x += 0.4;
      poseFigure(figure, "sit", 0, 0, 0);
      seatFigure(figure, 0.46);
      swingFigure(figure, figure.group, 0, 1 / 60);
      let was = chainTips(figure).map((p) => p.applyMatrix4(head.matrixWorld.clone().invert()));
      let worst = 0;
      for (let f = 0; f < 60; f++) {
        swingFigure(figure, figure.group, 0, 1 / 60);
        const now = chainTips(figure).map((p) => p.applyMatrix4(head.matrixWorld.clone().invert()));
        now.forEach((p, k) => (worst = Math.max(worst, p.distanceTo(was[k]))));
        was = now;
      }
      expect(worst, hair).toBeLessThan(0.03);
      figure.dispose();
    }
  }, 120000);

  it("keeps the fall across the back when the head turns far, not wrung side-on into a rope", () => {
    const figure = buildFigure(makeAppearance({ hair: "long", frame: "feminine", weight: 0.5 }));
    const rig = figure.swing.hair as HairRig;
    const head = figure.group.getObjectByName("head-shape")!;
    // How wide the lower back fall spreads across the body (world x) and how deep front to back (world z).
    const spread = (axis: number) => {
      figure.group.updateMatrixWorld(true);
      const vs = bentLocks(figure, 3)
        .filter(({ h, rig: r }) => h > 0.6 && !rig.spec.front[Math.round(r[0])] && !rig.spec.front[Math.round(r[1])])
        .map(({ bent }) => bent.clone().applyMatrix4(head.matrixWorld).getComponent(axis))
        .sort((a, b) => a - b);
      return vs[Math.floor(vs.length * 0.95)] - vs[Math.floor(vs.length * 0.05)];
    };
    poseFigure(figure, "idle", 0, 0, 0);
    settle(figure);
    const wide = spread(0), deep = spread(2);
    poseFigure(figure, "idle", 0, 0, 0);
    figure.bones[BONE.head].rotation.y += 1.2;
    settle(figure);
    // (Turned with the head, the hair round each chain stood side-on and the fall folded into a twisted
    // hank: deeper by three quarters, and narrower.)
    expect(spread(0) / wide).toBeGreaterThan(0.8);
    expect(spread(2) / deep).toBeLessThan(1.7);
    figure.dispose();
  }, 60000);

  it("parts long hair front from back over the shoulder, and swings a bob as one sheet", () => {
    const bob = buildFigure(makeAppearance({ hair: "bob", frame: "feminine", weight: 0 }));
    const bobRig = bob.swing.hair as HairRig;
    // (Every chain of a bob is held to the next: nothing tears it open over the ear as it swings.)
    expect(bobRig.spec.joined.slice(0, -1).every(Boolean)).toBe(true);
    bob.dispose();
    const long = buildFigure(makeAppearance({ hair: "long", frame: "feminine", weight: 0.5 }));
    const longRig = long.swing.hair as HairRig;
    expect(longRig.spec.joined.slice(0, -1).filter((j) => !j).length).toBe(2);
    long.dispose();
  }, 60000);

  it("keeps a bob out of the face when the head tilts", () => {
    const figure = buildFigure(makeAppearance({ hair: "bob", frame: "feminine", weight: 0 }));
    poseFigure(figure, "idle", 0, 0, 0);
    figure.bones[BONE.neck].rotation.z += 0.35;
    figure.bones[BONE.head].rotation.z += 0.25;
    settle(figure, 120);
    for (const { bent, h } of bentLocks(figure, 3)) {
      if (h < 0.05) continue;
      for (const c of [7, 8]) expect(gap(figure, bent, c), `cheek ${c}`).toBeGreaterThan(-0.002);
    }
    figure.dispose();
  }, 60000);

  it("skins a vertex the same through turns of either sign (the turns are summed in one hemisphere)", () => {
    const figure = buildFigure(makeAppearance({ hair: "long" }));
    poseFigure(figure, "idle", 0, 0, 0);
    figure.bones[BONE.head].rotation.y += 0.6;
    settle(figure);
    const u = (figure.swing.hair as HairRig).uniforms;
    const turned = () =>
      bentLocks(figure, 37).map(({ rest, rig }) => {
        const q = new THREE.Quaternion();
        const bent = deformHairPoint(u, rig, rest, new THREE.Vector3(), q);
        return { bent, axis: new THREE.Vector3(1, 0, 0).applyQuaternion(q) };
      });
    const before = turned();
    for (let i = 0; i < u.links.length; i += 2) if (i % 4 === 0) u.links[i].multiplyScalar(-1);
    const after = turned();
    before.forEach((b, i) => {
      expect(b.bent.distanceTo(after[i].bent)).toBeLessThan(1e-6);
      expect(b.axis.distanceTo(after[i].axis)).toBeLessThan(1e-5);
    });
    figure.dispose();
  }, 60000);
  it("carries the hair along at a run, not streaming out behind like a flag", () => {
    for (const hair of ["long", "pony"] as const) {
      for (const speed of [2.5, 5]) {
        const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
        const head = figure.group.getObjectByName("head-shape")!;
        poseFigure(figure, "idle", 0, 0, 0);
        settle(figure);
        const inv = () => head.matrixWorld.clone().invert();
        const rest = chainTips(figure).map((p) => p.applyMatrix4(inv()));
        for (let f = 0; f < 180; f++) {
          poseFigure(figure, "idle", 0, 0, 0);
          figure.group.position.z += speed / 60;
          swingFigure(figure, figure.group, 0, 1 / 60);
        }
        const now = chainTips(figure).map((p) => p.applyMatrix4(inv()));
        now.forEach((p, k) => expect(p.distanceTo(rest[k]), `${hair} at ${speed} m/s, chain ${k}`).toBeLessThan(0.04));
        figure.dispose();
      }
    }
  }, 120000);

  it("swings with the walk: the ends move against the head through a step, not held still like a helmet", () => {
    for (const [hair, least] of [["long", 0.015], ["bob", 0.005]] as const) {
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      const head = figure.group.getObjectByName("head-shape")!;
      const rate = walkRate(figure, 1.3);
      let phase = 0;
      const step = () => {
        phase += rate / 60;
        poseFigure(figure, "walk", phase, 1.3 / 1.2, 0);
        figure.group.position.z += 1.3 / 60;
        swingFigure(figure, figure.group, 0, 1 / 60);
      };
      // (Walking a while first, so only the walk's own swing is measured.)
      for (let f = 0; f < 120; f++) step();
      const cycle = Math.ceil(((2 * Math.PI) / rate) * 60);
      const tips: THREE.Vector3[][] = [];
      for (let f = 0; f < cycle; f++) {
        step();
        const inv = head.matrixWorld.clone().invert();
        tips.push(chainTips(figure).map((p) => p.applyMatrix4(inv)));
      }
      let most = 0;
      for (let k = 0; k < tips[0].length; k++) {
        const box = new THREE.Box3().setFromPoints(tips.map((t) => t[k]));
        most = Math.max(most, box.getSize(new THREE.Vector3()).length());
      }
      expect(most, hair).toBeGreaterThan(least);
      figure.dispose();
    }
  }, 120000);

  it("keeps the hair out of the face and whole when the head is rolled, standing or lying", () => {
    for (const hair of ["bob", "long", "waves"] as const) {
      for (const lying of [null, ...LIE_FRAMES] as (LieFrame | null)[]) {
        for (const roll of [0.2, 0.45]) {
          const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
          const rig = figure.swing.hair as HairRig;
          if (lying) layDown(figure, lying);
          else poseFigure(figure, "idle", 0, 0, 0);
          figure.bones[BONE.head].rotation.z += roll;
          settle(figure, 120);
          const what = `${hair} ${lying ? `lying (${lying})` : "standing"} rolled ${roll}`;
          // No hair in the cheeks or the face, further than it lay at rest.
          for (const { bent, rest, h, rig: r } of bentLocks(figure, 5)) {
            if (h < 0.05) continue;
            const inFront = rig.spec.front[Math.round(r[0])] || rig.spec.front[Math.round(r[1])] || hair === "bob";
            if (!inFront) continue;
            for (const c of [7, 8, 9]) expect(gap(figure, bent, c), `${what}: capsule ${c}`).toBeGreaterThan(Math.min(-0.002, gap(figure, rest, c) - 0.001));
          }
          // The chains in front, too.
          rig.spec.chains.forEach((_, k) => {
            if (!rig.spec.front[k] && hair !== "bob") return;
            for (let j = 1; j <= L; j++) {
              const p = rig.uniforms.joints[k * (L + 1) + j].clone();
              const restP = rig.uniforms.rest[k * (L + 1) + j];
              expect(gap(figure, p, 9), `${what}: chain ${k} joint ${j} in the face`).toBeGreaterThan(Math.min(-0.002, gap(figure, restP, 9) - 0.001));
            }
          });
          // And each sheet stays whole: standing, no edge of a lock drawn out to more than half again its
          // length. (Across a parting the front and back part, as they should.) Lying, the fall bends sharply
          // where it runs from under the head onto the pillow, and is drawn out more there, but never torn
          // into spikes as when each vertex was pushed out on its own (twelve times its length).
          expect(sheetStretch(figure), what).toBeLessThan(!lying ? 1.5 : hair === "bob" ? 1.65 : 4);
          figure.dispose();
        }
      }
    }
  }, 600000);

  it("moves as smoothly at 75 or 144 frames a second, or at an uneven rate, as at 60", () => {
    const jerk = (dts: number[]): number => {
      const figure = buildFigure(makeAppearance({ hair: "long", frame: "feminine", weight: 0.5 }));
      const head = figure.group.getObjectByName("head-shape")!;
      poseFigure(figure, "idle", 0, 0, 0);
      settle(figure);
      let phase = 0, t = 0, f = 0, sum = 0, n = 0, was = 1;
      let a: THREE.Vector3[] | null = null, b: THREE.Vector3[] | null = null;
      while (t < 2) {
        const dt = dts[f++ % dts.length];
        t += dt;
        phase += dt * 7;
        poseFigure(figure, "walk", phase, 1, 0);
        figure.group.position.z += 1.3 * dt;
        swingFigure(figure, figure.group, 0, dt);
        const inv = head.matrixWorld.clone().invert();
        const c = chainTips(figure).map((p) => p.applyMatrix4(inv));
        // (The tips' change of pace from one frame to the next, per second squared, so rates can be compared.)
        if (a && b && t > 0.5) {
          for (let k = 0; k < c.length; k++) sum += c[k].clone().sub(b[k]).divideScalar(dt).sub(b[k].clone().sub(a[k]).divideScalar(was)).length() / ((dt + was) / 2);
          n += c.length;
        }
        a = b;
        b = c;
        was = dt;
      }
      figure.dispose();
      return sum / n;
    };
    const smooth = jerk([1 / 60]);
    for (const [name, dts] of [["75", [1 / 75]], ["144", [1 / 144]], ["uneven", [1 / 60, 1 / 45, 1 / 30, 1 / 20, 1 / 50]]] as const) {
      expect(jerk([...dts]), name).toBeLessThan(smooth * 1.5);
    }
  }, 240000);

  it("lays long hair behind the shoulders under the body lying down, not out to the side like wings", () => {
    for (const [hair, frame, weight] of [["long", "feminine", 0.5], ["waves", "feminine", 0.5], ["waves", "feminine", 1], ["long", "masculine", 1]] as const) {
      for (const how of LIE_FRAMES) {
        const figure = buildFigure(makeAppearance({ hair, frame, weight }));
        const rig = figure.swing.hair as HairRig;
        layDown(figure, how);
        settle(figure, 150);
        figure.group.updateMatrixWorld(true);
        const chest = figure.bones[BONE.chest];
        const at = chest.getWorldPosition(new THREE.Vector3());
        const right = new THREE.Vector3(1, 0, 0).applyQuaternion(chest.getWorldQuaternion(new THREE.Quaternion()));
        const across = (p: THREE.Vector3) => Math.abs(p.clone().sub(at).dot(right));
        const shoulders = Math.max(across(figure.bones[BONE.armL].getWorldPosition(new THREE.Vector3())), across(figure.bones[BONE.armR].getWorldPosition(new THREE.Vector3())));
        const head = figure.group.getObjectByName("head-shape")!;
        rig.spec.chains.forEach((_, k) => {
          // (The hair in front lies on the chest and over the tops of the shoulders: a few centimetres past them at most.)
          const most = rig.spec.front[k] ? 0.04 : 0.01;
          for (let j = 2; j <= L; j++) {
            const p = rig.uniforms.joints[k * (L + 1) + j].clone().applyMatrix4(head.matrixWorld);
            expect(across(p) - shoulders, `${hair} ${frame} ${weight} ${how}: chain ${k} joint ${j} out past the shoulder`).toBeLessThan(most);
          }
        });
        figure.dispose();
      }
    }
  }, 240000);

  it("never folds a lock's end back up on itself, lying in bed with the head turned or rolled", () => {
    for (const hair of ["bob", "long", "waves"] as const) {
      for (const how of LIE_FRAMES) {
        for (const roll of [0, 0.2, 0.45]) {
          const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
          const rig = figure.swing.hair as HairRig;
          layDown(figure, how);
          figure.bones[BONE.head].rotation.z += roll;
          settle(figure, 120);
          const u = rig.uniforms;
          // (The limit is kept at the end of each step; the tests' angles, read off the shader's links, a hair over.)
          const most = (rig.spec.style.bend ?? 1.2) + 0.08;
          rig.spec.chains.forEach((_, k) => {
            for (let j = 1; j < L; j++) {
              const o = k * (L + 1);
              const was = u.rest[o + j].clone().sub(u.rest[o + j - 1]).angleTo(u.rest[o + j + 1].clone().sub(u.rest[o + j]));
              const now = u.joints[o + j].clone().sub(u.joints[o + j - 1]).angleTo(u.joints[o + j + 1].clone().sub(u.joints[o + j]));
              expect(now - was, `${hair} ${how} rolled ${roll}: chain ${k} link ${j}`).toBeLessThan(most);
            }
          });
          figure.dispose();
        }
      }
    }
  }, 600000);

  it("steps the hair of a person in the background half as finely, and it hangs and swings much the same", () => {
    const tips: THREE.Vector3[][] = [];
    for (const quality of [1, 0.5]) {
      const figure = buildFigure(makeAppearance({ hair: "long", frame: "feminine", weight: 0.5 }));
      const rig = figure.swing.hair as HairRig;
      poseFigure(figure, "idle", 0, 0, 0);
      // Walk a few steps, turning the head, then stop and settle.
      const path: THREE.Vector3[] = [];
      for (let i = 0; i < 150; i++) {
        figure.group.position.x += i < 90 ? 1.3 / 60 : 0;
        figure.bones[BONE.head].rotation.y = Math.sin(i / 20) * 0.5;
        figure.group.updateMatrixWorld(true);
        figure.swing.hair!.update(1 / 60, undefined, 0, 1, quality);
        if (i === 60) path.push(...chainTips(figure));
      }
      path.push(...chainTips(figure));
      tips.push(path);
      for (const v of [...rig.uniforms.links, ...rig.uniforms.push]) expect(v.toArray().every(Number.isFinite)).toBe(true);
      figure.dispose();
    }
    // Mid-walk every chain's tip within a few centimetres of where the finer step puts it, and at rest within one.
    const n = tips[0].length / 2;
    for (let i = 0; i < tips[0].length; i++) expect(tips[0][i].distanceTo(tips[1][i]), `tip ${i}`).toBeLessThan(i < n ? 0.04 : 0.01);
  }, 120000);

  it("builds every frame and build with a finite head and hair, at the ends of the sliders", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      for (const muscle of [0, 1]) {
        for (const weight of [0, 1]) {
          const figure = buildFigure(makeAppearance({ hair: "long", frame, muscle, weight }));
          settle(figure, 10);
          const what = `${frame} muscle ${muscle} weight ${weight}`;
          figure.group.traverse((o) => {
            expect(o.matrixWorld.elements.every(Number.isFinite), `${what}: ${o.name} matrix`).toBe(true);
            const g = (o as THREE.Mesh).geometry;
            if (g) for (const [k, att] of Object.entries(g.attributes)) expect(Array.from(att.array as ArrayLike<number>).every(Number.isFinite), `${what}: ${o.name} ${k}`).toBe(true);
          });
          const u = (figure.swing.hair as HairRig).uniforms;
          for (const v of [...u.links, ...u.push, ...u.caps, u.fwd, u.floor]) expect(v.toArray().every(Number.isFinite), what).toBe(true);
          figure.dispose();
        }
      }
    }
  }, 600000);
});
