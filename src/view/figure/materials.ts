import * as THREE from "three";

/**
 * Surfaces for a figure. Colour comes from the vertices; these add the way
 * light sits on skin, cloth, and hair, and a fine weave that shows up close.
 */

export type Weave = "plain" | "knit" | "denim" | "fine";

const WEAVE_GLSL: Record<Weave, string> = {
  plain: "",
  // Ribs running down the garment with rows across them.
  knit: `
    float ribs = sin(vRest.x * 620.0 + vRest.z * 380.0);
    float rows = sin(vRest.y * 1100.0);
    float weave = ribs * 0.65 + rows * ribs * 0.35;
    float size = fwidth(vRest.x * 620.0 + vRest.z * 380.0) + fwidth(vRest.y * 1100.0) * 0.4;
    diffuseColor.rgb *= 1.0 + weave * 0.085 * (1.0 - smoothstep(0.7, 2.2, size));`,
  // A diagonal twill with paler threads.
  denim: `
    float twill = sin((vRest.x + vRest.y * 1.6 + vRest.z) * 1500.0);
    float slub = sin(vRest.y * 240.0 + sin(vRest.x * 90.0) * 3.0);
    float size = fwidth((vRest.x + vRest.y * 1.6 + vRest.z) * 1500.0);
    diffuseColor.rgb *= 1.0 + twill * 0.1 * (1.0 - smoothstep(0.7, 2.2, size)) + slub * 0.03;`,
  // A tight flat cloth.
  fine: `
    float warp = sin(vRest.x * 1900.0 + vRest.z * 1300.0) * sin(vRest.y * 1900.0);
    float size = fwidth(vRest.y * 1900.0);
    diffuseColor.rgb *= 1.0 + warp * 0.06 * (1.0 - smoothstep(0.7, 2.2, size));`,
};

function withWeave<T extends THREE.Material>(material: T, weave: Weave): T {
  if (weave === "plain") return material;
  material.onBeforeCompile = (shader) => {
    shader.vertexShader = shader.vertexShader
      .replace("#include <common>", "#include <common>\nvarying vec3 vRest;")
      .replace("#include <begin_vertex>", "#include <begin_vertex>\nvRest = position;");
    shader.fragmentShader = shader.fragmentShader
      .replace("#include <common>", "#include <common>\nvarying vec3 vRest;")
      .replace("#include <color_fragment>", `#include <color_fragment>\n{${WEAVE_GLSL[weave]}\n}`);
  };
  material.customProgramCacheKey = () => `weave-${weave}`;
  return material;
}

/** Skin: soft, with a warm glow at grazing angles in place of true scattering. */
export function skinMaterial(): THREE.MeshPhysicalMaterial {
  return new THREE.MeshPhysicalMaterial({
    vertexColors: true,
    roughness: 0.52,
    metalness: 0,
    sheen: 0.3,
    sheenRoughness: 0.5,
    sheenColor: new THREE.Color("#c0563c"),
    clearcoat: 0.06,
    clearcoatRoughness: 0.6,
  });
}

export function clothMaterial(weave: Weave, roughness: number): THREE.MeshPhysicalMaterial {
  const soft = weave === "knit";
  return withWeave(
    new THREE.MeshPhysicalMaterial({
      vertexColors: true,
      roughness,
      metalness: 0,
      sheen: soft ? 0.35 : 0.12,
      sheenRoughness: soft ? 0.8 : 0.5,
      sheenColor: new THREE.Color("#8c8c8c"),
    }),
    weave,
  );
}

export function hairMaterial(): THREE.MeshPhysicalMaterial {
  return new THREE.MeshPhysicalMaterial({
    vertexColors: true,
    roughness: 0.38,
    metalness: 0,
    sheen: 0.25,
    sheenRoughness: 0.3,
    sheenColor: new THREE.Color("#b8a890"),
  });
}
