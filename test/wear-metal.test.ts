import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { HOUSE_GOLD, metalTint, sceneLight } from "../src/view/figure/wear/metal";

describe("jewellery metal", () => {
  it("keeps gold yellow, not washed out to cream", () => {
    const hsl = { h: 0, s: 0, l: 0 };
    metalTint(HOUSE_GOLD).getHSL(hsl);
    expect(hsl.s).toBeGreaterThanOrEqual(0.55);
    expect(hsl.l).toBeLessThanOrEqual(0.68);
    expect(hsl.h * 360).toBeGreaterThan(30);
    expect(hsl.h * 360).toBeLessThan(60);
  });

  it("reflects less in a dim scene than in a bright one", () => {
    let frame = 0;
    const renderer = { info: { render: { get frame() { return frame; } } } } as unknown as THREE.WebGLRenderer;
    const bright = new THREE.Scene();
    bright.add(new THREE.DirectionalLight(0xffffff, 2.6), new THREE.HemisphereLight(0xffffff, 0x444444, 0.8));
    const dim = new THREE.Scene();
    dim.add(new THREE.AmbientLight(0xffffff, 0.3));
    const day = sceneLight(renderer, bright);
    frame++;
    const night = sceneLight(renderer, dim);
    expect(night).toBeLessThan(day * 0.5);
    expect(night).toBeGreaterThanOrEqual(0.12);
    expect(day).toBeLessThanOrEqual(1.2);
  });
});
