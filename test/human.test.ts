import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { BONE, BONE_NAMES, BONE_PARENT } from "../src/view/figure/body";
import { HUMAN_MOVES, SLIDER_TARGETS, humanGeometry, jointOf, loadHumanAsset, lookWeights, moveDeltas, morphHuman, type HumanAsset, type MorphedHuman, type ShapeLook } from "../src/view/figure/human";
import { DEFAULT_RENDER, EXTRA_DEFAULTS } from "../src/sim/look/render";
import { NEW_SHAPE_KEYS, SHAPE_DEF, type ShapeKey } from "../src/sim/look/shape-keys";
import { LIVE_KEYS, shapeLive } from "../src/sim/look/support";

let asset: HumanAsset;
beforeAll(async () => {
  asset = await loadHumanAsset();
});

type V = [number, number, number];
const at = (m: MorphedHuman, v: number): V => [m.positions[v * 3], m.positions[v * 3 + 1], m.positions[v * 3 + 2]];
const dist = (a: V, b: V) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);
/** The bone carrying most of a welded vertex's weight. */
const major = (v: number) => asset.skinIndex[v * 4];
const verts = (pred: (v: number) => boolean) => {
  const out: number[] = [];
  for (let v = 0; v < asset.header.welded; v++) if (pred(v)) out.push(v);
  return out;
};
const maxOver = (m: MorphedHuman, list: number[], f: (p: V) => number) => Math.max(...list.map((v) => f(at(m, v))));
/** Distance from p to the line through a and b. */
const fromAxis = (p: V, a: V, b: V) => {
  const u: V = [b[0] - a[0], b[1] - a[1], b[2] - a[2]];
  const w: V = [p[0] - a[0], p[1] - a[1], p[2] - a[2]];
  const t = (u[0] * w[0] + u[1] * w[1] + u[2] * w[2]) / (u[0] * u[0] + u[1] * u[1] + u[2] * u[2]);
  return dist(p, [a[0] + u[0] * t, a[1] + u[1] * t, a[2] + u[2] * t]);
};
const look = (patch: Partial<Appearance>) => makeAppearance(patch);

describe("baked MakeHuman asset", () => {
  it("parses into Hearth's 17-bone layout", () => {
    const h = asset.header;
    expect(h.welded).toBe(25704);
    expect(h.render).toBe(27029);
    expect(h.triangles).toBe(51404);
    expect(h.bones).toEqual([...BONE_NAMES]);
    expect(h.parents).toEqual([...BONE_PARENT]);
    expect(h.license).toMatch(/CC0/);
    for (const i of asset.index) expect(i).toBeLessThan(h.render);
    expect(Math.max(...asset.remap)).toBeLessThan(h.welded);
    for (const name of ["eyeLoopL", "eyeLoopR", "eyeLidL", "eyeLidR", "lipLoop", "mouthCorners", "browL", "browR", "earLobeL", "earLobeR"]) expect(asset.landmarks[name].length).toBeGreaterThan(1);
    for (const t of asset.targets) expect(t.count).toBeGreaterThan(0);
  });

  it("stands feminine and masculine at MakeHuman's heights, soles on the ground", () => {
    const fem = morphHuman(look({ frame: "feminine" }));
    const masc = morphHuman(look({ frame: "masculine" }));
    expect(fem.height).toBeGreaterThan(1.56);
    // (The house body lengthens the legs over MakeHuman's average: the feminine by about 16 cm,
    // the masculine by about 11, so both stand about seven and a quarter heads tall; see
    // proportions.test.ts. The figure is scaled back to about MakeHuman's height in the world.)
    expect(fem.height).toBeLessThan(1.82);
    expect(masc.height).toBeGreaterThan(1.7);
    expect(masc.height).toBeLessThan(1.86);
    for (const m of [fem, masc]) {
      let lo = Infinity, sx = 0;
      for (let v = 0; v < asset.header.welded; v++) {
        lo = Math.min(lo, m.positions[v * 3 + 1]);
        sx += m.positions[v * 3];
      }
      expect(lo).toBeCloseTo(0, 6);
      expect(Math.abs(sx / asset.header.welded)).toBeLessThan(0.005);
      // The head pivot sits where Hearth's fixed offsets expect it (about 1.44-1.6 m once the
      // figure is scaled back to its height in the world, HOUSE_SCALE; up to 1.75 before).
      expect(jointOf(m, "head")[1]).toBeGreaterThan(1.4);
      expect(jointOf(m, "head")[1]).toBeLessThan(1.75);
    }
    // Rest arms hang 0.56 rad out in the frontal plane, elbows nearly straight. (The bake fits
    // the re-pose on a gender-0.5 shape, so each frame keeps a 4-5 degree bend: see human-asset.md.)
    for (const m of [fem, masc]) {
      const a = jointOf(m, "armL"), e = jointOf(m, "foreL"), w = jointOf(m, "handL");
      expect(Math.atan2(e[0] - a[0], a[1] - e[1])).toBeCloseTo(0.56, 1);
      expect(Math.abs(e[2] - a[2])).toBeLessThan(0.02);
      const u: V = [e[0] - a[0], e[1] - a[1], e[2] - a[2]], f: V = [w[0] - e[0], w[1] - e[1], w[2] - e[2]];
      const cos = (u[0] * f[0] + u[1] * f[1] + u[2] * f[2]) / (Math.hypot(...u) * Math.hypot(...f));
      expect(Math.acos(cos)).toBeLessThan(0.09);
    }
  });

  it("moves the right part of the body, the right way, for every shape slider", () => {
    const torso = (b: number) => verts((v) => major(v) === b);
    const headVerts = torso(BONE.head);
    // [slider, frame, measure that must grow from 0 to 1, where the biggest movement must be]
    const cases: [keyof Appearance, Appearance["frame"], (m: MorphedHuman) => number, (p: V, m: MorphedHuman) => boolean, number?, string?][] = [
      ["weight", "feminine", (m) => maxOver(m, torso(BONE.spine), (p) => Math.abs(p[0])), () => true],
      ["muscle", "masculine", (m) => maxOver(m, torso(BONE.armL), (p) => fromAxis(p, jointOf(m, "armL"), jointOf(m, "foreL"))), () => true, 0.4],
      ["shoulders", "feminine", (m) => jointOf(m, "armL")[0], (p, m) => p[1] > jointOf(m, "chest")[1]],
      ["chest", "feminine", (m) => maxOver(m, torso(BONE.chest), (p) => p[2]), (p, m) => p[1] > jointOf(m, "spine")[1] && p[2] > 0],
      ["chest", "masculine", (m) => maxOver(m, torso(BONE.chest), (p) => p[2]), (p, m) => p[1] > jointOf(m, "spine")[1] && p[2] > 0],
      ["waist", "feminine", (m) => maxOver(m, torso(BONE.spine), (p) => Math.abs(p[0])), (p, m) => p[1] > jointOf(m, "hips")[1] && p[1] < jointOf(m, "chest")[1] + 0.1],
      ["hips", "feminine", (m) => maxOver(m, torso(BONE.hips), (p) => Math.abs(p[0])), (p, m) => p[1] > jointOf(m, "shinL")[1] && p[1] < jointOf(m, "spine")[1]],
      // Longer legs lift everything above them; measured from the hips, the legs move most.
      ["legs", "masculine", (m) => jointOf(m, "hips")[1], (p, m) => p[1] < jointOf(m, "hips")[1], 0, "hips"],
      ["headSize", "feminine", (m) => maxOver(m, headVerts, (p) => p[1]) - jointOf(m, "head")[1], (p, m) => p[1] > jointOf(m, "neck")[1]],
      ["jaw", "masculine", (m) => maxOver(m, headVerts.filter((v) => Math.abs(at(m, v)[1] - at(m, asset.landmarks.mouthCorners[0])[1] + 0.028) < 0.012 && at(m, v)[2] > jointOf(m, "head")[2]), (p) => Math.abs(p[0])), (p, m) => p[1] < jointOf(m, "eyeL")[1]],
      ["chin", "feminine", (m) => maxOver(m, headVerts.filter((v) => at(m, v)[1] < at(m, asset.landmarks.mouthCorners[0])[1] - 0.025 && Math.abs(at(m, v)[0]) < 0.01), (p) => p[2]), (p, m) => p[1] < jointOf(m, "jaw")[1]],
      ["cheeks", "feminine", (m) => maxOver(m, headVerts.filter((v) => Math.abs(at(m, v)[1] - jointOf(m, "eyeL")[1] + 0.025) < 0.012 && at(m, v)[2] > jointOf(m, "eyeL")[2] - 0.03), (p) => Math.abs(p[0])), (p, m) => p[1] < jointOf(m, "eyeL")[1] && Math.abs(p[0]) > 0.02],
      // MakeHuman scales the opening, not the eyeball.
      ["eyeSize", "feminine", (m) => maxOver(m, [...asset.landmarks.eyeLidL], (p) => p[0]) - Math.min(...[...asset.landmarks.eyeLidL].map((v) => at(m, v)[0])), (p, m) => Math.min(dist(p, jointOf(m, "eyeL")), dist(p, jointOf(m, "eyeR"))) < 0.03],
      ["eyeSpacing", "masculine", (m) => jointOf(m, "eyeL")[0], (p, m) => Math.min(dist(p, jointOf(m, "eyeL")), dist(p, jointOf(m, "eyeR"))) < 0.035],
      ["browArch", "feminine", () => 0, (p, m) => p[1] > jointOf(m, "eyeL")[1] && Math.min(dist(p, jointOf(m, "eyeL")), dist(p, jointOf(m, "eyeR"))) < 0.04],
      ["noseSize", "feminine", (m) => maxOver(m, headVerts, (p) => p[2]), (p, m) => Math.abs(p[0]) < 0.025 && p[1] < jointOf(m, "eyeL")[1] && p[1] > at(m, asset.landmarks.mouthCorners[0])[1]],
      ["noseWidth", "masculine", () => 0, (p, m) => Math.abs(p[0]) < 0.03 && p[1] < jointOf(m, "eyeL")[1] && p[1] > at(m, asset.landmarks.mouthCorners[0])[1]],
      ["lips", "feminine", () => 0, (p, m) => Math.abs(p[0]) < 0.035 && Math.abs(p[1] - at(m, asset.landmarks.mouthCorners[0])[1]) < 0.02],
      ["mouthWidth", "feminine", (m) => dist(at(m, asset.landmarks.mouthCorners[0]), at(m, asset.landmarks.mouthCorners[1])), (p, m) => Math.abs(p[1] - at(m, asset.landmarks.mouthCorners[0])[1]) < 0.025],
      ["smile", "feminine", (m) => at(m, asset.landmarks.mouthCorners[0])[1] - jointOf(m, "head")[1], (p, m) => Math.abs(p[1] - at(m, asset.landmarks.mouthCorners[0])[1]) < 0.025],
      ["ears", "masculine", (m) => maxOver(m, headVerts, (p) => Math.abs(p[0])), (p, m) => Math.abs(p[0]) > 0.05 && p[2] < jointOf(m, "eyeL")[2] - 0.05],
    ];
    for (const [key, frame, measure, where, from = 0, anchor] of cases) {
      const lo = morphHuman(look({ frame, [key]: from }));
      const hi = morphHuman(look({ frame, [key]: 1 }));
      let best = 0, bestV = 0;
      for (let v = 0; v < asset.header.welded; v++) {
        const a = anchor ? jointOf(lo, anchor) : [0, 0, 0], b = anchor ? jointOf(hi, anchor) : [0, 0, 0];
        const p = at(lo, v), q = at(hi, v);
        const d = dist([p[0] - a[0], p[1] - a[1], p[2] - a[2]], [q[0] - b[0], q[1] - b[1], q[2] - b[2]]);
        if (d > best) [best, bestV] = [d, v];
      }
      expect(best, `${key} moves something`).toBeGreaterThan(0.002);
      expect(where(at(hi, bestV), hi), `${key} (${frame}) moves the right place: ${at(hi, bestV).map((x) => x.toFixed(3))} chest ${jointOf(hi, "chest")[1].toFixed(3)} spine ${jointOf(hi, "spine")[1].toFixed(3)}`).toBe(true);
      expect(measure(hi), `${key} grows its measure`).toBeGreaterThanOrEqual(measure(lo));
      if (measure(hi) !== 0) expect(measure(hi) - measure(lo), `${key} grows its measure`).toBeGreaterThan(0.0005);
    }
    // browWeight is paint only.
    expect([...lookWeights(look({ browWeight: 1 }))]).toEqual([...lookWeights(look({ browWeight: 0 }))]);
    // Height is the figure's uniform scale, not a morph.
    expect([...lookWeights(look({ height: 1 }))]).toEqual([...lookWeights(look({ height: 0 }))]);
  });

  it("normalises skin weights over the 17 bones", () => {
    for (let v = 0; v < asset.header.welded; v++) {
      let sum = 0;
      for (let k = 0; k < 4; k++) {
        sum += asset.skinWeight[v * 4 + k];
        expect(asset.skinIndex[v * 4 + k]).toBeLessThan(17);
      }
      expect(sum).toBe(255);
    }
    const geometry = humanGeometry(morphHuman(look({})));
    const w = geometry.getAttribute("skinWeight");
    for (let i = 0; i < w.count; i++) expect(w.getX(i) + w.getY(i) + w.getZ(i) + w.getW(i)).toBeCloseTo(1, 5);
    // Forearm skin goes to the forearm, thigh skin to the thigh.
    const m = morphHuman(look({}));
    const e = jointOf(m, "foreL"), h = jointOf(m, "handL");
    const mid: V = [(e[0] + h[0]) / 2, (e[1] + h[1]) / 2, (e[2] + h[2]) / 2];
    const near = verts((v) => dist(at(m, v), mid) < 0.05);
    expect(near.length).toBeGreaterThan(10);
    for (const v of near) expect(major(v)).toBe(BONE.foreL);
    expect(geometry.morphAttributes.position.length).toBe(HUMAN_MOVES.length);
  });

  it("moves joints with the morphs", () => {
    for (const [patch, joint, bone] of [
      [{ legs: 0 }, "shinL", BONE.shinL],
      [{ legs: 1 }, "shinL", BONE.shinL],
      [{ shoulders: 1, frame: "masculine" }, "armL", BONE.armL],
      [{ weight: 1, muscle: 1 }, "foreL", BONE.foreL],
      [{ weight: 0, muscle: 0 }, "handL", BONE.handL],
      [{ headSize: 1 }, "head", BONE.head],
    ] as [Partial<Appearance>, string, number][]) {
      const m = morphHuman(look(patch));
      const j = jointOf(m, joint);
      // The joint stays inside its limb: some vertex of the bone or its parent is close by.
      const own = verts((v) => major(v) === bone || major(v) === BONE_PARENT[bone]);
      const nearest = Math.min(...own.map((v) => dist(at(m, v), j)));
      expect(nearest, `${joint} for ${JSON.stringify(patch)}`).toBeLessThan(0.07);
    }
    const short = morphHuman(look({ legs: 0 })), long = morphHuman(look({ legs: 1 }));
    const knee = (m: MorphedHuman) => jointOf(m, "shinL")[1];
    expect(knee(long) - knee(short)).toBeGreaterThan(0.02);
    expect(jointOf(long, "hips")[1] - jointOf(short, "hips")[1]).toBeGreaterThan(0.04);
  });

  it("opens the jaw at the chin, not the eyes or the back of the head", () => {
    const m = morphHuman(look({}));
    const d = moveDeltas("jaw", asset);
    const len = (v: number) => Math.hypot(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
    const chin = verts((v) => major(v) === BONE.head && Math.abs(at(m, v)[0]) < 0.01 && at(m, v)[1] < jointOf(m, "jaw")[1] - 0.03 && at(m, v)[2] > jointOf(m, "jaw")[2]);
    expect(Math.max(...chin.map(len))).toBeGreaterThan(0.01);
    const eyes = [...asset.landmarks.eyeLoopL, ...asset.landmarks.eyeLoopR];
    expect(Math.max(...eyes.map(len))).toBeLessThan(0.0002);
    const back = verts((v) => major(v) === BONE.head && at(m, v)[2] < jointOf(m, "head")[2] - 0.02 && at(m, v)[1] > jointOf(m, "eyeL")[1]);
    expect(back.length).toBeGreaterThan(50);
    expect(Math.max(...back.map(len))).toBe(0);
    for (const move of HUMAN_MOVES) {
      const dd = moveDeltas(move, asset);
      let top = 0;
      for (let i = 0; i < dd.length; i++) top = Math.max(top, Math.abs(dd[i]));
      expect(top, move).toBeGreaterThan(0.002);
      expect(top, move).toBeLessThan(0.04);
    }
  });

  it("closes the lids on a blink", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      const m = morphHuman(look({ frame }));
      const d = moveDeltas("blink", asset, m.weights);
      const c = jointOf(m, "eyeL");
      // Lid gap at the middle of the opening: upper lid margin minus lower lid margin.
      const mid = [...asset.landmarks.eyeLidL].filter((v) => Math.abs(at(m, v)[0] - c[0]) < 0.004);
      const upper = mid.filter((v) => at(m, v)[1] > c[1]), lower = mid.filter((v) => at(m, v)[1] <= c[1]);
      const meanY = (list: number[], amount: number) => list.reduce((s, v) => s + at(m, v)[1] + d[v * 3 + 1] * amount, 0) / list.length;
      const gap = (amount: number) => meanY(upper, amount) - meanY(lower, amount);
      expect(gap(0)).toBeGreaterThan(0.006);
      expect(gap(1)).toBeLessThan(gap(0) * 0.3);
    }
  });

});

describe("regional shape keys", () => {
  const shaped = (patch: Partial<ShapeLook>) => ({ ...makeAppearance({ frame: patch.frame ?? "feminine" }), ...patch }) as ShapeLook;
  const names = () => new Set(asset.targets.map((t) => t.name));

  it("drives only targets that are baked, and every live shape key has a row", () => {
    const baked = names();
    for (const [key, drives] of Object.entries(SLIDER_TARGETS)) {
      for (const drive of drives!) {
        const ends = Array.isArray(drive[1]) ? drive[1].map((end) => `${drive[0]}-${end}`) : [drive[0]];
        for (const name of ends) expect(baked.has(name), `${key}: ${name}`).toBe(true);
      }
    }
    for (const key of NEW_SHAPE_KEYS) if (shapeLive(key)) expect(SLIDER_TARGETS[key], key).toBeTruthy();
    for (const key of NEW_SHAPE_KEYS) if (SLIDER_TARGETS[key]) expect(LIVE_KEYS.has(key), `${key} has a row but is not live`).toBe(true);
    // Tier C keys need targets that are not baked yet.
    for (const key of NEW_SHAPE_KEYS) if (SHAPE_DEF.get(key)!.tier === "C") expect(shapeLive(key), key).toBe(false);
  });

  it("leaves the default person exactly as before when every new key is at its default", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      const plain = makeAppearance({ frame });
      const full = { ...DEFAULT_RENDER, ...plain, ...EXTRA_DEFAULTS };
      expect([...lookWeights(full)].sort()).toEqual([...lookWeights(plain)].sort());
      const a = morphHuman(plain), b = morphHuman(full);
      expect(Array.from(b.positions)).toEqual(Array.from(a.positions));
    }
  });

  it("grows each limb, the belly and the seat with its soft and muscle keys", () => {
    const radius = (m: MorphedHuman, bone: number, a: string, b: string) => {
      const list = verts((v) => major(v) === bone);
      const A = jointOf(m, a), B = jointOf(m, b);
      let sum = 0;
      for (const v of list) sum += fromAxis(at(m, v), A, B);
      return sum / list.length;
    };
    const cases: [ShapeKey, (m: MorphedHuman) => number][] = [
      ["upperArmFat", (m) => radius(m, BONE.armL, "armL", "foreL")],
      ["upperArmMuscle", (m) => radius(m, BONE.armL, "armL", "foreL")],
      ["forearmFat", (m) => radius(m, BONE.foreL, "foreL", "handL")],
      ["forearmMuscle", (m) => radius(m, BONE.foreL, "foreL", "handL")],
      ["thighFat", (m) => radius(m, BONE.legL, "legL", "shinL")],
      ["thighMuscle", (m) => radius(m, BONE.legL, "legL", "shinL")],
      ["calfFat", (m) => radius(m, BONE.shinL, "shinL", "footL")],
      ["calfMuscle", (m) => radius(m, BONE.shinL, "shinL", "footL")],
      ["neckWidth", (m) => radius(m, BONE.neck, "neck", "head")],
      ["belly", (m) => maxOver(m, verts((v) => major(v) === BONE.spine || major(v) === BONE.hips), (p) => p[2])],
      ["buttocks", (m) => -Math.min(...verts((v) => major(v) === BONE.hips).map((v) => at(m, v)[2]))],
      ["handSize", (m) => dist(jointOf(m, "handL"), at(m, verts((v) => major(v) === BONE.handL).reduce((best, v) => (at(m, v)[1] < at(m, best)[1] ? v : best))))],
    ];
    for (const frame of ["feminine", "masculine"] as const)
      for (const [key, measure] of cases) {
        const lo = measure(morphHuman(shaped({ frame, [key]: 0 })));
        const mid = measure(morphHuman(shaped({ frame, [key]: 0.5 })));
        const hi = measure(morphHuman(shaped({ frame, [key]: 1 })));
        expect(mid, `${key} (${frame}) 0 → 0.5`).toBeGreaterThan(lo);
        expect(hi, `${key} (${frame}) 0.5 → 1`).toBeGreaterThan(mid);
      }
  });

  it("moves the face where each face key says", () => {
    const ear = (m: MorphedHuman) => at(m, asset.landmarks.earLobeL[0]);
    const lift = (m: MorphedHuman) => jointOf(m, "eyeL")[1] - jointOf(m, "head")[1];
    expect(ear(morphHuman(shaped({ earHeight: 1 })))[1]).toBeGreaterThan(ear(morphHuman(shaped({ earHeight: 0 })))[1]);
    expect(lift(morphHuman(shaped({ eyeHeight: 1 })))).toBeGreaterThan(lift(morphHuman(shaped({ eyeHeight: 0 }))));
    // Unipolar keys add nothing at 0 and something at 1.
    for (const key of ["dimples", "chinCleft", "earPoint", "outlineLong", "outlineTriangle", "outlineRound"] as const) {
      expect([...lookWeights(shaped({ [key]: 0 }))].sort(), key).toEqual([...lookWeights(shaped({}))].sort());
      expect(lookWeights(shaped({ [key]: 1 })).size, key).toBeGreaterThan(lookWeights(shaped({})).size);
    }
    // Bust keys move only the feminine frame.
    expect([...lookWeights(shaped({ frame: "masculine", breastLift: 1 }))].sort()).toEqual([...lookWeights(shaped({ frame: "masculine" }))].sort());
    expect([...lookWeights(shaped({ breastLift: 1 }))].sort()).not.toEqual([...lookWeights(shaped({}))].sort());
  });
});
