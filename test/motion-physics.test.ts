import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { freshMotion, leanMotion, trackMotion, TRACK_SNAP } from "../src/view/character";
import { cloudCover, fitShadow, shadowReach } from "../src/view/atmosphere";
import { windAt, WIND_BASE, stirWind, windNow, setLocalWind, localWind } from "../src/view/wind";
import { makeChain, Swing } from "../src/view/figure/swing";
import { swingDoor } from "../src/view/neighborhood";

describe("drawn body tracking", () => {
  it("follows a steady walk with no lag once settled, even when the sim's steps arrive unevenly", () => {
    const motion = freshMotion(0, 0);
    let simX = 0;
    let t = 0;
    const frame = 1 / 60;
    let worst = 0;
    for (let i = 0; i < 600; i++) {
      t += frame;
      // The sim steps every 16 ms on its own clock: a frame sees 0, 1 or 2 of its steps.
      simX = Math.floor(t / 0.016) * 0.016 * 1.4;
      trackMotion(motion, simX, 0, frame);
      if (i > 120) worst = Math.max(worst, Math.abs(Math.hypot(motion.vx, motion.vz) - 1.4));
    }
    expect(Math.abs(motion.x - simX)).toBeLessThan(0.03);
    // The pace read from the tracked body stays near the true pace, frame after frame.
    expect(worst).toBeLessThan(0.45);
  });

  it("puts the body straight at a far jump, and settles exactly on a stop", () => {
    const motion = freshMotion(0, 0);
    trackMotion(motion, TRACK_SNAP + 1, 2, 1 / 60);
    expect(motion.x).toBe(TRACK_SNAP + 1);
    expect(motion.z).toBe(2);
    for (let i = 0; i < 240; i++) trackMotion(motion, 4, 2, 1 / 60);
    expect(motion.x).toBe(4);
    expect(motion.vx).toBe(0);
  });

  it("does not run past the spot where the sim stopped", () => {
    const motion = freshMotion(0, 0);
    let t = 0;
    let simX = 0;
    for (let i = 0; i < 120; i++) {
      t += 1 / 60;
      simX = Math.min(2, Math.floor(t / 0.016) * 0.016 * 1.4);
      trackMotion(motion, simX, 0, 1 / 60);
    }
    let furthest = 0;
    for (let i = 0; i < 120; i++) {
      trackMotion(motion, 2, 0, 1 / 60);
      furthest = Math.max(furthest, motion.x);
    }
    expect(furthest).toBeLessThan(2 + 0.03);
    expect(motion.x).toBe(2);
  });

  it("leans forward setting off, back stopping, and into a turn", () => {
    const go = freshMotion(0, 0);
    // Facing +z (yaw 0), speeding up along +z.
    go.az = 6;
    for (let i = 0; i < 20; i++) leanMotion(go, 0, 1 / 60, true);
    expect(go.pitch).toBeGreaterThan(0.03);
    const stop = freshMotion(0, 0);
    stop.az = -6;
    for (let i = 0; i < 20; i++) leanMotion(stop, 0, 1 / 60, true);
    expect(stop.pitch).toBeLessThan(-0.03);
    // Turning toward the body's right (-x when facing +z) leans the top toward -x: roll positive.
    const turn = freshMotion(0, 0);
    turn.ax = -5;
    for (let i = 0; i < 20; i++) leanMotion(turn, 0, 1 / 60, true);
    expect(turn.roll).toBeGreaterThan(0.03);
    // Held by a clip, the lean goes back upright.
    for (let i = 0; i < 120; i++) leanMotion(turn, 0, 1 / 60, false);
    expect(Math.abs(turn.roll)).toBeLessThan(0.005);
  });
});

describe("door hinge", () => {
  it("swings open, overshoots only a little, and settles", () => {
    let state = { angle: 0, speed: 0 };
    let most = 0;
    for (let i = 0; i < 120; i++) {
      state = swingDoor(state.angle, state.speed, -1.15, 1 / 60);
      most = Math.min(most, state.angle);
    }
    expect(state.angle).toBeCloseTo(-1.15, 2);
    expect(most).toBeGreaterThan(-1.15 - 0.15);
    expect(most).toBeLessThan(-1.15 - 0.005);
  });

  it("never swings closed through its frame", () => {
    let state = { angle: -1.15, speed: 0 };
    for (let i = 0; i < 120; i++) {
      state = swingDoor(state.angle, state.speed, 0, 1 / 30);
      expect(state.angle).toBeLessThanOrEqual(0.04);
    }
    expect(Math.abs(state.angle)).toBeLessThan(0.05);
  });
});

describe("wind", () => {
  it("blows harder in a storm than on a clear day, and never backwards past still", () => {
    const out = new THREE.Vector3();
    let clear = 0;
    let storm = 0;
    for (let t = 0; t < 300; t += 0.5) {
      clear += windAt(t, WIND_BASE.clear, out).length();
      storm += windAt(t, WIND_BASE.storm, out).length();
      expect(out.y).toBe(0);
      expect(Number.isFinite(out.x)).toBe(true);
    }
    expect(storm).toBeGreaterThan(clear * 3);
  });

  it("reaches only a person out in the open", () => {
    stirWind(1, "storm");
    expect(windNow().length()).toBeGreaterThan(0);
    setLocalWind(0);
    expect(localWind().length()).toBe(0);
    setLocalWind(1);
    expect(localWind().length()).toBeCloseTo(windNow().length(), 6);
  });
});

describe("hanging cloth", () => {
  it("stays finite and settles after a long frame and a hard turn", () => {
    const chain = makeChain(new THREE.Vector3(0, 0, 0), [new THREE.Vector3(0, -0.2, 0.05), new THREE.Vector3(0, -0.4, 0.08)]);
    const swing = new Swing([chain]);
    const place = new THREE.Vector3();
    swing.update(1 / 60, place, 0, 1);
    swing.update(0.5, place.set(0.3, 0, 0), Math.PI, 1);
    for (let i = 0; i < 400; i++) swing.update(1 / 60, place, Math.PI, 1);
    for (const offset of chain.offsets) {
      expect(Number.isFinite(offset.x)).toBe(true);
      expect(offset.length()).toBeLessThan(0.01);
    }
    // A zero-length frame changes nothing and makes no NaN.
    swing.update(0, place, Math.PI, 1);
    expect(Number.isFinite(chain.weights[1].p.x)).toBe(true);
  });
});

describe("sun shadow fit", () => {
  it("spends the map on a small patch when the camera is near and steep", () => {
    expect(shadowReach(6.2, 0.62)).toBeLessThan(32);
    expect(shadowReach(40, 0.1)).toBe(48);
    expect(shadowReach(1, 1.4)).toBe(14);
  });

  it("snaps the centre to whole texels so shadows do not crawl", () => {
    const light = new THREE.DirectionalLight();
    light.shadow.mapSize.set(2048, 2048);
    const dir = new THREE.Vector3(0.4, 0.8, 0.3).normalize();
    fitShadow(light, new THREE.Vector3(1.0, 0, 2.0), dir, 20);
    // The shadow camera's own axes across the light (x from up crossed with the light's direction).
    const right = new THREE.Vector3().crossVectors(new THREE.Vector3(0, 1, 0), dir).normalize();
    const up = new THREE.Vector3().crossVectors(dir, right).normalize();
    const texel = 40 / 2048;
    const across = () => [light.target.position.dot(right), light.target.position.dot(up)];
    const [a1, b1] = across();
    expect(Math.abs(a1 / texel - Math.round(a1 / texel))).toBeLessThan(1e-6);
    expect(Math.abs(b1 / texel - Math.round(b1 / texel))).toBeLessThan(1e-6);
    fitShadow(light, new THREE.Vector3(1.0 + 0.001, 0, 2.0), dir, 20);
    // A step smaller than a texel (40 m / 2048) leaves the map's texels where they were.
    const [a2, b2] = across();
    expect(Math.abs(a2 - a1)).toBeLessThan(1e-6);
    expect(Math.abs(b2 - b1)).toBeLessThan(1e-6);
    expect(light.shadow.camera.right).toBe(20);
    expect(light.position.clone().sub(light.target.position).normalize().dot(dir)).toBeCloseTo(1, 6);
  });

  it("covers more sky with cloud as the weather turns", () => {
    expect(cloudCover("storm").cover).toBeGreaterThan(cloudCover("cloudy").cover);
    expect(cloudCover("cloudy").cover).toBeGreaterThan(cloudCover("clear").cover);
  });
});
