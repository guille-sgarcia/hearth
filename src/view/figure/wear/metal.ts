/**
 * The metals jewellery and piercings are made of. A colour of "" means the piece's own default
 * (the gold every piece wore before colours could be chosen).
 *
 * Polished metal is almost all reflection: it shows its surroundings and the lights' small hot
 * spots, and has next to no colour of its own in shade. The scenes keep their environment dim and
 * flat (it lights the skin and the cloth too), and a millimetre wire mirroring a dim, flat room
 * reads as dull brown or gunmetal whatever its colour. So jewellery carries a small environment of
 * its own (`jewelleryEnv`): a bright overhead light, a light horizon with two tall window strips
 * either side, and a darker floor, the way a polished piece is lit in a shop. Its glints then read
 * the same in any room, and each metal's colour is lifted toward the pale, bright tint real gold
 * and silver have (a saturated mid-tone gold read olive or brass).
 */
import * as THREE from "three";
import { pearlMaterial } from "../materials";

/** Today's gold: every necklace and earring was this before colours could be chosen. */
export const HOUSE_GOLD = "#e2b64e";
/** The default silver of upper-ear pieces, face piercings and wire frames. */
export const HOUSE_SILVER = "#e6e8ec";

const SIZE = 24;
let env: THREE.CubeTexture | null = null;

/** The light a polished piece mirrors, in a direction (sRGB 0-1). */
function lightAt(x: number, y: number, z: number): [number, number, number] {
  const l = Math.hypot(x, y, z);
  x /= l;
  y /= l;
  z /= l;
  // Floor dark, horizon light, sky brighter; a soft overhead light; tall windows either side.
  const t = Math.min(1, Math.max(0, (y + 0.35) / 0.9));
  let v = 0.16 + (0.78 - 0.16) * t * t * (3 - 2 * t);
  if (y > 0.82) v = Math.max(v, 1);
  if (Math.abs(x) > 0.72 && Math.abs(z) < 0.22 && y > -0.15 && y < 0.7) v = Math.max(v, 0.98);
  if (z > 0.75 && y > 0.25 && y < 0.6 && Math.abs(x) < 0.35) v = Math.max(v, 0.9);
  // (A touch warm from above, a touch cool from the sides, as a real room is.)
  return [Math.min(1, v * (1 + 0.03 * y)), v, Math.min(1, v * (1 - 0.02 * y))];
}

/** The small shared environment jewellery mirrors (made once, never freed). */
export function jewelleryEnv(): THREE.CubeTexture {
  if (env) return env;
  const faces: THREE.DataTexture[] = [];
  // px, nx, py, ny, pz, nz: each texel's direction.
  const dir = [
    (u: number, v: number) => [1, -v, -u],
    (u: number, v: number) => [-1, -v, u],
    (u: number, v: number) => [u, 1, v],
    (u: number, v: number) => [u, -1, -v],
    (u: number, v: number) => [u, -v, 1],
    (u: number, v: number) => [-u, -v, -1],
  ];
  for (let f = 0; f < 6; f++) {
    const data = new Uint8Array(SIZE * SIZE * 4);
    for (let j = 0; j < SIZE; j++)
      for (let i = 0; i < SIZE; i++) {
        const [x, y, z] = dir[f]((2 * (i + 0.5)) / SIZE - 1, (2 * (j + 0.5)) / SIZE - 1);
        const c = lightAt(x, y, z);
        const at = (j * SIZE + i) * 4;
        data[at] = Math.round(c[0] * 255);
        data[at + 1] = Math.round(c[1] * 255);
        data[at + 2] = Math.round(c[2] * 255);
        data[at + 3] = 255;
      }
    const face = new THREE.DataTexture(data, SIZE, SIZE, THREE.RGBAFormat);
    face.colorSpace = THREE.SRGBColorSpace;
    face.needsUpdate = true;
    faces.push(face);
  }
  env = new THREE.CubeTexture(faces as unknown as HTMLImageElement[]);
  env.colorSpace = THREE.SRGBColorSpace;
  env.needsUpdate = true;
  return env;
}

/**
 * A metal's albedo from a chosen colour: kept to its hue, but pale and bright as polished metal is
 * (gold about #f0cf85, silver about #e6e8ec), however dark or saturated the swatch.
 */
export function metalTint(color: string): THREE.Color {
  const c = new THREE.Color(color);
  const hsl = { h: 0, s: 0, l: 0 };
  c.getHSL(hsl);
  // (A near-black "gunmetal" stays darker, but still a mirror, not a matt grey. A gold keeps its
  // yellow: lifted to 0.7 and more and held under 0.7 saturation it read as champagne or pewter.)
  const l = hsl.l < 0.2 ? 0.42 : Math.max(0.6, Math.min(0.88, hsl.l + 0.03));
  return new THREE.Color().setHSL(hsl.h, Math.min(hsl.s, 0.68), l);
}

/** The scene's light as the jewellery last saw it (worked out once a frame). */
const seen = { frame: -1, scene: null as THREE.Object3D | null, level: 1 };
/** The light of the studio the jewellery's own environment was tuned in: environment 0.3, lights 3.65. */
const TUNED = 0.3 * 2 + 3.65;

/**
 * How lit the scene is, against the studio the jewellery was tuned in (1): its environment's
 * strength and its broad lights (sun, sky, fill; lamps are lights of their own and shine on the
 * metal as on anything else). The jewellery's own small environment is scaled by it, so in a dim
 * room or at night it is no brighter than the person wearing it.
 */
export function sceneLight(renderer: THREE.WebGLRenderer, scene: THREE.Object3D): number {
  const frame = renderer.info.render.frame;
  if (seen.frame === frame && seen.scene === scene) return seen.level;
  const s = scene as THREE.Scene;
  let light = s.isScene && s.environment ? s.environmentIntensity * 2 : 0;
  for (const child of scene.children) {
    if (!child.visible) continue;
    const l = child as THREE.Light;
    if ((l as THREE.DirectionalLight).isDirectionalLight || (l as THREE.HemisphereLight).isHemisphereLight || (l as THREE.AmbientLight).isAmbientLight) light += l.intensity;
  }
  seen.frame = frame;
  seen.scene = scene;
  seen.level = Math.min(1.2, Math.max(0.12, light / TUNED));
  return seen.level;
}

/** Let a material's reflections (and a stone's glow) follow the scene's light, frame by frame. */
function followLight(material: THREE.MeshStandardMaterial, envIntensity: number, glow = 0): void {
  material.envMapIntensity = envIntensity;
  material.onBeforeRender = (renderer, scene) => {
    const k = sceneLight(renderer, scene);
    material.envMapIntensity = envIntensity * k;
    if (glow) material.emissiveIntensity = glow * k * k;
  };
}

/** A metal of a colour (or the house gold for ""). Owned by the caller: dispose it with the piece. */
export function metal(color: string, fallback = HOUSE_GOLD): THREE.MeshStandardMaterial {
  const m = new THREE.MeshStandardMaterial({ color: metalTint(color || fallback), metalness: 1, roughness: 0.24, envMap: jewelleryEnv(), envMapIntensity: 1.15 });
  followLight(m, 1.15);
  return m;
}

/** What a figure's pieces are made with: one material per colour, shared by every piece. */
export type MetalKit = { owned: { dispose: () => void }[]; metals?: Map<string, THREE.Material> };

/** The figure's metal of a colour, made the first time and shared after. */
export function kitMetal(kit: MetalKit, color: string, fallback = HOUSE_GOLD): THREE.MeshStandardMaterial {
  kit.metals ??= new Map();
  const key = "metal:" + (color || fallback);
  let m = kit.metals.get(key) as THREE.MeshStandardMaterial | undefined;
  if (!m) {
    m = metal(color, fallback);
    kit.metals.set(key, m);
    kit.owned.push(m);
  }
  return m;
}

/** The figure's stone for a metal colour, shared likewise. */
export function kitStone(kit: MetalKit, metalColor: string): THREE.MeshPhysicalMaterial {
  kit.metals ??= new Map();
  const key = "stone:" + metalColor;
  let m = kit.metals.get(key) as THREE.MeshPhysicalMaterial | undefined;
  if (!m) {
    m = stone(metalColor);
    kit.metals.set(key, m);
    kit.owned.push(m);
  }
  return m;
}

/** Pearls keep their own lustre whatever the metal of the clasp. */
export function pearl(): THREE.MeshPhysicalMaterial {
  const m = pearlMaterial();
  m.envMap = jewelleryEnv();
  followLight(m, 0.55);
  return m;
}

/**
 * A gem set in a piece (a drop's stone): deep and clear, with a hard glossy coat that catches the
 * light. The stone is the metal's own colour when that is a jewel colour (a rose metal wears a rose
 * stone); gold, silver and other plain metals wear a sapphire blue.
 */
export function stone(metalColor: string): THREE.MeshPhysicalMaterial {
  const c = new THREE.Color(metalColor || HOUSE_GOLD);
  const hsl = { h: 0, s: 0, l: 0 };
  c.getHSL(hsl);
  const plain = hsl.s < 0.35 || (hsl.h > 0.07 && hsl.h < 0.16);
  const gem = plain ? new THREE.Color("#2c5fa8") : new THREE.Color().setHSL(hsl.h, Math.min(1, hsl.s * 1.1), Math.min(0.42, hsl.l * 0.7));
  const m = new THREE.MeshPhysicalMaterial({
    color: gem,
    roughness: 0.04,
    metalness: 0,
    clearcoat: 1,
    clearcoatRoughness: 0.02,
    specularIntensity: 1,
    ior: 1.75,
    envMap: jewelleryEnv(),
    envMapIntensity: 1.2,
    // (A faint glow of its own colour, as light coming back out of the stone: unlit it was black.)
    emissive: gem,
    emissiveIntensity: 0.1,
  });
  // (In a dim room the glow goes with the light, faster than the reflections.)
  followLight(m, 1.2, 0.1);
  return m;
}
