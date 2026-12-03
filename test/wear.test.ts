import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { DEFAULT_RENDER, EAR_ITEMS, EAR_UPPER, FACIAL_HAIR, GLASSES, type RenderLook } from "../src/sim/look/render";
import type { HeadPlan } from "../src/view/figure/headplan";
import { BONE } from "../src/view/figure/body";
import { buildFigure, renderLookOf } from "../src/view/figure/build";
import { jointOf, loadHumanAsset } from "../src/view/figure/human";
import { shapePerson } from "../src/view/figure/person";
import { earAnchors, lobeItems } from "../src/view/figure/wear/earrings";
import { glassesFit } from "../src/view/figure/wear/glasses";
import { piercingPins } from "../src/view/figure/wear/piercings";
import type { WearContext } from "../src/view/figure/wear/pin";

beforeAll(async () => {
  await loadHumanAsset();
});

const contextFor = (look: RenderLook): WearContext => {
  const person = shapePerson(look);
  return { person, plan: person.plan, bones: [], solids: [], influences: () => undefined };
};
const named = (figure: { group: THREE.Group }, name: string): THREE.Object3D[] => {
  const out: THREE.Object3D[] = [];
  figure.group.traverse((o) => {
    if (o.name === name && (o as THREE.Mesh).isMesh) out.push(o);
  });
  return out;
};
const ALL_PIERCED: Partial<RenderLook> = { noseL: "stud", noseR: "ring", septum: "ring", browPierceL: "stud", browPierceR: "ring", lipPierce: "ring" };

describe("wear: jewellery and piercings", () => {
  it("keeps v1 earrings as they were: both ears, the house gold, when no side is set", () => {
    expect(lobeItems(renderLookOf(makeAppearance({ earrings: "hoops" }))).map((s) => s.item)).toEqual(["hoop", "hoop"]);
    expect(lobeItems(renderLookOf(makeAppearance({ earrings: "none" }))).map((s) => s.item)).toEqual(["none", "none"]);
    expect(lobeItems({ ...DEFAULT_RENDER, earL: "drop", earR: "none" }).map((s) => s.item)).toEqual(["drop", "none"]);
    const figure = buildFigure(makeAppearance({ earrings: "studs", hair: "buzz", frame: "masculine" }));
    const studs = named(figure, "earring");
    expect(studs.length).toBe(2);
    // On the head bone's side of the figure, one each side, at the lobes.
    const xs = studs.map((s) => s.getWorldPosition(new THREE.Vector3()).x).sort((a, b) => a - b);
    expect(xs[0]).toBeLessThan(-0.05);
    expect(xs[1]).toBeGreaterThan(0.05);
    figure.dispose();
  }, 60000);

  it("builds every ear and face piece on three bodies of both frames", () => {
    const bodies: Partial<Appearance>[] = [{ weight: 0.1, muscle: 0.2 }, {}, { weight: 1, muscle: 0.9, headSize: 1 }];
    for (const frame of ["feminine", "masculine"] as const)
      for (const body of bodies) {
        for (let i = 1; i < EAR_ITEMS.length; i++) {
          const look = { ...renderLookOf(makeAppearance({ frame, ...body })), earL: EAR_ITEMS[i], earR: EAR_ITEMS[(i % (EAR_ITEMS.length - 1)) + 1], earUpL: EAR_UPPER[(i % 3) + 1], earUpR: EAR_UPPER[((i + 1) % 3) + 1] };
          const ctx = contextFor(look);
          const anchors = earAnchors(look, ctx);
          expect(anchors.length).toBe(4);
          const head = jointOf(ctx.person.human, "head");
          for (const a of anchors) {
            expect(Math.abs(a[0]), `${frame} ear piece out at the side`).toBeGreaterThan(0.045);
            expect(Math.abs(a[1] - head[1]), "near the head joint's height").toBeLessThan(0.12);
          }
        }
        const look = { ...renderLookOf(makeAppearance({ frame, ...body })), ...ALL_PIERCED };
        const ctx = contextFor(look);
        const pins = piercingPins(look, ctx);
        expect(pins.length).toBe(6);
        const eye = ctx.person.eyes.centre[0];
        const [noseL, noseR, septum, browL, browR, lip] = pins;
        expect(browL.at[1]).toBeGreaterThan(eye[1]);
        expect(browR.at[0]).toBeLessThan(0);
        expect(noseL.at[0]).toBeGreaterThan(0);
        expect(noseR.at[0]).toBeLessThan(0);
        for (const p of [noseL, noseR, septum]) expect(p.at[1]).toBeLessThan(eye[1] - 0.02);
        expect(lip.at[1]).toBeLessThan(septum.at[1]);
        // Pinned to the skin: each pin is a vertex of the head, facing out.
        for (const p of pins) {
          expect(ctx.person.major[p.v]).toBe(BONE.head);
          const P = ctx.person.human.positions;
          expect(Math.hypot(P[p.v * 3] - p.at[0], P[p.v * 3 + 1] - p.at[1], P[p.v * 3 + 2] - p.at[2])).toBeLessThan(0.003);
        }
      }
  }, 120000);

  it("follows the face's sliders: a higher ear lifts the earring, a lower brow the brow bar", () => {
    const at = (patch: Partial<RenderLook>) => {
      const look = { ...renderLookOf(makeAppearance({})), earL: "stud" as const, browPierceL: "stud" as const, ...patch };
      const ctx = contextFor(look);
      return { ear: earAnchors(look, ctx)[0], brow: piercingPins(look, ctx)[0].at };
    };
    expect(at({ earHeight: 1 }).ear[1]).toBeGreaterThan(at({ earHeight: 0 }).ear[1] + 0.002);
    expect(at({ browHeight: 1 }).brow[1]).toBeGreaterThan(at({ browHeight: 0 }).brow[1]);
  }, 60000);

  it("puts on other jewellery in place (dress) and refuses anything that needs a rebuild", () => {
    const look = { ...renderLookOf(makeAppearance({ hair: "buzz", necklace: "chain" })), earL: "stud" as const };
    const figure = buildFigure(look);
    expect(named(figure, "earring").length).toBe(1);
    expect(figure.dress({ ...look, earL: "hoop", earR: "drop", earRColor: "#c9ccd2", necklace: "pearls", ...ALL_PIERCED })).toBe(true);
    expect(named(figure, "earring").length).toBeGreaterThanOrEqual(3);
    expect(named(figure, "piercing").length).toBe(6);
    expect(named(figure, "necklace").length).toBe(1);
    expect(figure.dress({ ...look, earL: "none", ...ALL_PIERCED, necklace: "none" })).toBe(true);
    expect(named(figure, "earring").length).toBe(0);
    expect(named(figure, "necklace").length).toBe(0);
    // A cut, a body or a colour change is not dressing.
    expect(figure.dress({ ...look, topStyle: "hoodie" })).toBe(false);
    expect(figure.dress({ ...look, weight: 0.9 })).toBe(false);
    expect(figure.dress({ ...look, top: "#000000" })).toBe(false);
    figure.dispose();
  }, 60000);
});

describe("wear: glasses", () => {
  it("sits every frame before the eyes, its arms clear of the head, on narrow and broad faces", () => {
    const faces: Partial<Appearance>[] = [{ frame: "feminine", headSize: 0, eyeSpacing: 0 }, { frame: "masculine", headSize: 1, eyeSpacing: 1, noseSize: 1, cheeks: 1 }];
    for (const face of faces)
      for (const style of GLASSES.filter((g) => g !== "none")) {
        const look = renderLookOf(makeAppearance(face));
        const ctx = contextFor({ ...look, glasses: style });
        const fit = glassesFit(ctx.person, style);
        const eye = ctx.person.eyes.centre[0];
        expect(fit.z, `${style}: in front of the eye`).toBeGreaterThan(eye[2] + ctx.person.eyes.radius);
        expect(fit.z, `${style}: but not far`).toBeLessThan(eye[2] + 0.05);
        expect(Math.abs(fit.centre[0][1] - eye[1])).toBeLessThan(0.006);
        // The lenses do not meet over the nose.
        expect(fit.centre[0][0] - fit.w).toBeGreaterThan(0.002);
        // Each arm keeps outside the head's skin along its length and ends at the ear.
        const P = ctx.person.human.positions;
        for (const [i, arm] of fit.arms.entries()) {
          const s = i === 0 ? 1 : -1;
          for (const p of arm.slice(0, -1)) {
            let side = 0;
            for (let v = 0; v < ctx.person.major.length; v++) {
              if (ctx.person.major[v] !== BONE.head || ctx.person.ear[v] > 0.3 || P[v * 3] * s <= 0) continue;
              if (Math.abs(P[v * 3 + 1] - p[1]) < 0.004 && Math.abs(P[v * 3 + 2] - p[2]) < 0.004) side = Math.max(side, Math.abs(P[v * 3]));
            }
            expect(Math.abs(p[0]), `${style} arm clear of the head`).toBeGreaterThanOrEqual(side);
          }
          expect(arm[arm.length - 2][2]).toBeLessThan(eye[2] - 0.05);
        }
      }
  }, 120000);

  it("puts glasses on and takes them off in place", () => {
    const look = renderLookOf(makeAppearance({ hair: "bob" }));
    const figure = buildFigure(look);
    expect(named(figure, "glasses").length).toBe(0);
    expect(figure.dress({ ...look, glasses: "cat", glassesColor: "#a8323a", lensShade: 0.5 })).toBe(true);
    expect(named(figure, "glasses").length).toBeGreaterThan(4);
    expect(figure.dress(look)).toBe(true);
    expect(named(figure, "glasses").length).toBe(0);
    figure.dispose();
  }, 60000);
});

describe("face painting: facial hair", () => {
  it("paints each style on its own part of the face, never on the lips or above the eyes", () => {
    for (const frame of ["masculine", "feminine"] as const) {
      const counts: Partial<Record<(typeof FACIAL_HAIR)[number], number>> = {};
      for (const style of FACIAL_HAIR) {
        const figure = buildFigure({ ...renderLookOf(makeAppearance({ frame, hair: "buzz" })), facialHair: style });
        const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh;
        const cover = body.geometry.getAttribute("beardCover");
        if (style === "none") {
          expect(cover, "no beard, no beard attribute").toBeUndefined();
          figure.dispose();
          continue;
        }
        const plan = body.userData.headPlan as HeadPlan;
        const rest = body.geometry.getAttribute("headRest");
        const { outline } = plan.mouth;
        let n = 0;
        for (let i = 0; i < cover.count; i++) {
          const c = cover.getX(i);
          if (c < 0.5) continue;
          n++;
          const x = rest.getX(i), y = rest.getY(i);
          expect(y, `${style}: below the eyes`).toBeLessThan(plan.eye.y);
          // (The lips' outline as sculpted, at this point across the mouth.)
          const along = (arr: number[]) => arr[Math.round(Math.min(1, Math.max(0, (x + outline.half) / (2 * outline.half))) * (arr.length - 1))];
          const onLip = Math.abs(x) < outline.half * 0.8 && y < along(outline.top) - 0.0015 && y > along(outline.bottom) + 0.0015 && rest.getZ(i) > plan.mouth.z - 0.01;
          expect(onLip, `${style}: not on the lips (${x.toFixed(4)}, ${y.toFixed(4)})`).toBe(false);
        }
        counts[style] = n;
        figure.dispose();
      }
      for (const style of FACIAL_HAIR) if (style !== "none") expect(counts[style], `${frame} ${style}`).toBeGreaterThan(20);
      // The full beard holds the moustache and the goatee; a short one is a full one kept close.
      expect(counts.full!).toBeGreaterThan(counts.short!);
      expect(counts.short!).toBeGreaterThan(counts.goatee!);
      expect(counts.goatee!).toBeGreaterThan(counts.moustache!);
      expect(counts.full).toBe(counts.stubble);
    }
  }, 240000);

  it("keeps facial hair on the face whatever its sliders", () => {
    const at = (patch: Partial<RenderLook>): THREE.Vector3 => {
      const figure = buildFigure({ ...renderLookOf(makeAppearance({ frame: "masculine", hair: "buzz" })), facialHair: "moustache", ...patch });
      const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh;
      const cover = body.geometry.getAttribute("beardCover"), rest = body.geometry.getAttribute("headRest");
      const c = new THREE.Vector3();
      let w = 0;
      for (let i = 0; i < cover.count; i++) {
        const k = cover.getX(i);
        c.x += Math.abs(rest.getX(i)) * k;
        c.y += rest.getY(i) * k;
        c.z += rest.getZ(i) * k;
        w += k;
      }
      const plan = body.userData.headPlan as HeadPlan;
      figure.dispose();
      // Between the mouth and the nose, in front of the face.
      expect(c.y / w).toBeGreaterThan(plan.mouth.y);
      expect(c.y / w).toBeLessThan(plan.nose.y + 0.004);
      return c.divideScalar(w);
    };
    const longNose = at({ noseSize: 1 });
    const shortNose = at({ noseSize: 0 });
    expect(Number.isFinite(longNose.y + shortNose.y)).toBe(true);
  }, 120000);
});
