import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { BONE } from "../src/view/figure/body";
import { loadHumanAsset } from "../src/view/figure/human";
import { shapePerson } from "../src/view/figure/person";

beforeAll(async () => {
  await loadHumanAsset();
});

/** Stature, heads tall (crown to chin), and crotch and wrist heights as fractions of the stature. */
function measure(patch: Partial<Appearance>) {
  const person = shapePerson(makeAppearance(patch));
  const P = person.human.positions;
  const n = person.major.length;
  let crown = -Infinity, chin = Infinity, ground = Infinity;
  for (let v = 0; v < n; v++) {
    const y = P[v * 3 + 1];
    ground = Math.min(ground, y);
    crown = Math.max(crown, y);
  }
  const m = person.plan.marks;
  // The chin: the lowest point of the head on the face's centre line, in front of the neck.
  for (let v = 0; v < n; v++) {
    if (person.major[v] !== BONE.head) continue;
    if (Math.abs(P[v * 3]) > 0.01 || P[v * 3 + 2] < m.neckBase[2] + 0.03) continue;
    chin = Math.min(chin, P[v * 3 + 1]);
  }
  const stature = crown - ground;
  return { stature, heads: stature / (crown - chin), crotch: (m.crotchY - ground) / stature, wrist: (m.wrist[1] - ground) / stature };
}

describe("house proportions", () => {
  it("stands about seven heads tall (head 1:6.5 or smaller), the crotch a little under half the height", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      const r = measure({ frame });
      expect(r.heads).toBeGreaterThan(6.5);
      expect(r.heads).toBeLessThan(7.8);
      expect(r.crotch).toBeGreaterThan(0.465);
      expect(r.crotch).toBeLessThan(0.5);
    }
  });
});
