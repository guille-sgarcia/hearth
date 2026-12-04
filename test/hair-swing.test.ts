import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { Swing, makeChain, uprightness } from "../src/view/figure/swing";
import { swingDangles } from "../src/view/figure/wear/earrings";

/** One lock hanging 0.3 m below a root on the crown, its tip the second weight. */
function lock(): Swing {
  return new Swing([
    makeChain(new THREE.Vector3(0, 0.1, -0.08), [new THREE.Vector3(0, -0.05, -0.09), new THREE.Vector3(0, -0.2, -0.09)]),
  ]);
}

function settle(swing: Swing, frame: THREE.Quaternion, place = new THREE.Vector3(0, 1, 0), support?: { ground: number }): THREE.Vector3 {
  for (let i = 0; i < 400; i += 1) swing.update(1 / 60, place, 0, 1, frame, support);
  // The tip's offset, back in the world.
  return swing.chains[0].offsets[1].clone().applyQuaternion(frame);
}

describe("hair under gravity", () => {
  it("leaves an upright head's hair where it is drawn", () => {
    const offset = settle(lock(), new THREE.Quaternion());
    expect(offset.length()).toBeLessThan(0.005);
  });

  it("lets a lying head's hair fall toward the world's down, a share of its length, not through what the head rests on", () => {
    // On the back: the head turned a quarter about its side-to-side axis, face up.
    const lying = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(1, 0, 0), -Math.PI / 2);
    expect(uprightness(lying)).toBeLessThan(0.1);
    const free = settle(lock(), lying);
    // Gravity pulls the tip down from where the head's frame carries it...
    expect(free.y).toBeLessThan(-0.03);
    // ...but only so far: the lock is moved, not torn off the head.
    expect(free.length()).toBeLessThan(0.3 * 0.35 + 0.01);
    // With a pillow just under the back of the head, the tip stops on it.
    const place = new THREE.Vector3(0, 1, 0);
    const ground = 0.97;
    const swing = lock();
    settle(swing, lying, place, { ground });
    for (const weight of swing.chains[0].weights) expect(weight.p.y).toBeGreaterThanOrEqual(ground - 1e-6);
  });

  it("hangs a drop earring toward the world's down whichever way the head is turned, never into the head", () => {
    const head = new THREE.Group();
    const drops = ([1, -1] as const).map((side) => {
      const ear = new THREE.Group();
      ear.position.set(side * 0.07, 0.02, 0);
      head.add(ear);
      const hang = new THREE.Group();
      hang.userData.dangle = { side, reach: 0.012 };
      ear.add(hang);
      return { side, hang };
    });
    // Lying on the side: the head turned a quarter about its front-to-back axis, so the right
    // ear is up and the left ear down, and the lobes' own down lies along the world's +x.
    head.quaternion.setFromAxisAngle(new THREE.Vector3(0, 0, 1), Math.PI / 2);
    head.updateMatrixWorld(true);
    for (let i = 0; i < 300; i += 1) swingDangles(head, 1 / 60);
    head.updateMatrixWorld(true);
    for (const { side, hang } of drops) {
      // In the ear's own frame the drop never points in toward the head.
      const local = new THREE.Vector3(0, -1, 0).applyQuaternion(hang.quaternion);
      expect(local.x * side).toBeGreaterThanOrEqual(-1e-6);
    }
    // The lower ear's drop, rigid, would point along the world's +x; swung, it hangs down.
    const lower = drops.find((drop) => drop.side === -1)!;
    const down = new THREE.Vector3(0, -1, 0).applyQuaternion(lower.hang.getWorldQuaternion(new THREE.Quaternion()));
    expect(down.y).toBeLessThan(-0.6);
  });
});
