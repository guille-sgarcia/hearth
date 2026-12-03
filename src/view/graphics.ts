import * as THREE from "three";
import { ShaderPass } from "three/addons/postprocessing/ShaderPass.js";
import { FXAAShader } from "three/addons/shaders/FXAAShader.js";
import type { View } from "./neighborhood";

/** Off leaves the frame unsmoothed. FXAA is a screen pass. MSAA is samples on the composer's targets. */
export type AaMode = "off" | "fxaa" | "msaa";

export type GraphicsSettings = {
  /** Use the display's pixel ratio instead of the 1.5 cap. */
  fullResolution: boolean;
  antialias: AaMode;
  /** Sharper shadow maps and tighter materials. Also turns on full resolution and MSAA. */
  highQuality: boolean;
};

export const DEFAULT_GRAPHICS: GraphicsSettings = {
  fullResolution: false,
  antialias: "off",
  highQuality: false,
};

const QUALITY_KEY = "hearthQuality";

/** Pixel ratio the renderer should use. Full resolution is the device ratio; otherwise it stays capped. */
export function resolutionScale(fullResolution: boolean, devicePixelRatio: number): number {
  const dpr = Number.isFinite(devicePixelRatio) && devicePixelRatio > 0 ? devicePixelRatio : 1;
  return fullResolution ? dpr : Math.min(dpr, 1.5);
}

/** High quality is a preset: it turns the other two controls on. Turning it off leaves them as they are. */
export function applyPreset(current: GraphicsSettings, next: Partial<GraphicsSettings>): GraphicsSettings {
  const merged: GraphicsSettings = {
    fullResolution: next.fullResolution ?? current.fullResolution,
    antialias: next.antialias ?? current.antialias,
    highQuality: next.highQuality ?? current.highQuality,
  };
  if (next.highQuality === true) {
    merged.fullResolution = true;
    merged.antialias = "msaa";
  }
  return merged;
}

export type GraphicsControl = {
  settings: GraphicsSettings;
  apply: (next: Partial<GraphicsSettings>) => GraphicsSettings;
  syncSize: () => void;
};

type Tuned = THREE.MeshStandardMaterial & {
  userData: {
    hearthBaseRough?: number;
    hearthBaseEnv?: number;
    [QUALITY_KEY]?: number;
  };
};

export function attachGraphics(view: View): GraphicsControl {
  const fxaa = new ShaderPass(FXAAShader);
  fxaa.enabled = false;
  const output = view.composer.passes[view.composer.passes.length - 1];
  if (output) view.composer.removePass(output);
  view.composer.addPass(fxaa);
  if (output) view.composer.addPass(output);

  const control: GraphicsControl = {
    settings: { ...DEFAULT_GRAPHICS },
    apply: (next) => applyToView(view, fxaa, (control.settings = applyPreset(control.settings, next))),
    syncSize: () => syncSize(view, fxaa, control.settings),
  };
  view.graphics = control;
  applyToView(view, fxaa, control.settings);
  return control;
}

function applyToView(view: View, fxaa: ShaderPass, settings: GraphicsSettings): GraphicsSettings {
  const scale = resolutionScale(settings.fullResolution, window.devicePixelRatio || 1);
  view.renderer.setPixelRatio(scale);
  view.composer.setPixelRatio(scale);
  setComposerSamples(view, settings.antialias === "msaa" ? 4 : 0);
  fxaa.enabled = settings.antialias === "fxaa";
  syncSize(view, fxaa, settings);
  tuneShadows(view, settings.highQuality);
  tuneMaterials(view, settings.highQuality);
  return settings;
}

function setComposerSamples(view: View, samples: number): void {
  const composer = view.composer;
  if (composer.renderTarget1.samples === samples) return;
  const width = composer.renderTarget1.width;
  const height = composer.renderTarget1.height;
  const target = new THREE.WebGLRenderTarget(width, height, {
    type: THREE.HalfFloatType,
    samples,
  });
  target.texture.name = "EffectComposer.rt1";
  composer.reset(target);
}

function syncSize(view: View, fxaa: ShaderPass, settings: GraphicsSettings): void {
  const size = new THREE.Vector2();
  view.renderer.getSize(size);
  const scale = resolutionScale(settings.fullResolution, window.devicePixelRatio || 1);
  const resolution = fxaa.material.uniforms.resolution.value as THREE.Vector2;
  resolution.set(1 / Math.max(1, size.x * scale), 1 / Math.max(1, size.y * scale));
}

function tuneShadows(view: View, highQuality: boolean): void {
  const size = highQuality ? 4096 : 2048;
  const shadow = view.sun.shadow;
  shadow.mapSize.set(size, size);
  shadow.radius = highQuality ? 0.4 : 2;
  shadow.bias = highQuality ? -0.00012 : -0.00025;
  shadow.normalBias = highQuality ? 0.018 : 0.04;
  if (shadow.map) {
    shadow.map.dispose();
    shadow.map = null;
  }
  view.renderer.shadowMap.type = highQuality ? THREE.PCFShadowMap : THREE.PCFSoftShadowMap;
  view.renderer.shadowMap.needsUpdate = true;
}

/** Sharper materials: lower roughness and a stronger environment reflection. New meshes pick this up on the next apply. */
export function tuneMaterials(view: View, highQuality: boolean): void {
  const stamp = highQuality ? 1 : 0;
  const anisotropy = highQuality ? view.renderer.capabilities.getMaxAnisotropy() : 1;
  view.scene.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh) return;
    const list = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    for (const material of list) tuneOne(material as Tuned, stamp, anisotropy);
  });
}

function tuneOne(material: Tuned | null | undefined, stamp: number, anisotropy: number): void {
  if (!material || !("roughness" in material)) return;
  if (material.userData.hearthBaseRough === undefined) {
    material.userData.hearthBaseRough = material.roughness;
    material.userData.hearthBaseEnv = material.envMapIntensity ?? 1;
  }
  const maps = [material.map, material.normalMap, material.roughnessMap, material.metalnessMap];
  for (const map of maps) {
    if (map && map.anisotropy !== anisotropy) {
      map.anisotropy = anisotropy;
      map.needsUpdate = true;
    }
  }
  if (material.userData[QUALITY_KEY] === stamp) return;
  material.userData[QUALITY_KEY] = stamp;
  const baseRough = material.userData.hearthBaseRough ?? material.roughness;
  const baseEnv = material.userData.hearthBaseEnv ?? 1;
  material.roughness = stamp ? Math.max(0.08, baseRough * 0.62) : baseRough;
  material.envMapIntensity = stamp ? baseEnv + 0.45 : baseEnv;
  material.needsUpdate = true;
}
