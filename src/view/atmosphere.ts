import * as THREE from "three";
import type { ShaderPass as ShaderPassType } from "three/addons/postprocessing/ShaderPass.js";
import { ShaderPass } from "three/addons/postprocessing/ShaderPass.js";

/**
 * The air over the lane: the sky dome (gradient, sun and moon, drifting
 * clouds, stars), the rain that rides the camera, the fit of the sun's shadow
 * to what the camera sees, and the last touch on the finished picture.
 */

// ---------------------------------------------------------------------------------------------
// Sky
// ---------------------------------------------------------------------------------------------

export type SkyUniforms = {
  uZenith: { value: THREE.Color };
  uHorizon: { value: THREE.Color };
  uSun: { value: THREE.Vector3 };
  uSunColor: { value: THREE.Color };
  /** 0 by day, 1 deep in the night: stars and the moon come out with it. */
  uNight: { value: number };
  /** How much of the sky is cloud, 0 to 1. */
  uCloud: { value: number };
  /** How dark the clouds' undersides are (rain clouds are heavy). */
  uCloudDark: { value: number };
  /** Where the clouds have blown to (in the cloud layer's own units). */
  uDrift: { value: THREE.Vector2 };
  uTime: { value: number };
};

const SKY_VERTEX = /* glsl */ `
  varying vec3 vDir;
  void main() {
    vDir = position;
    gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
  }
`;

const SKY_FRAGMENT = /* glsl */ `
  varying vec3 vDir;
  uniform vec3 uZenith;
  uniform vec3 uHorizon;
  uniform vec3 uSun;
  uniform vec3 uSunColor;
  uniform float uNight;
  uniform float uCloud;
  uniform float uCloudDark;
  uniform vec2 uDrift;
  uniform float uTime;

  float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
  }
  float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash12(i), hash12(i + vec2(1.0, 0.0)), u.x),
               mix(hash12(i + vec2(0.0, 1.0)), hash12(i + vec2(1.0, 1.0)), u.x), u.y);
  }
  float fbm(vec2 p) {
    float sum = 0.0;
    float amp = 0.5;
    mat2 turn = mat2(1.6, 1.2, -1.2, 1.6);
    for (int i = 0; i < 5; i++) {
      sum += amp * noise(p);
      p = turn * p;
      amp *= 0.5;
    }
    return sum;
  }

  void main() {
    vec3 dir = normalize(vDir);
    vec3 sun = normalize(uSun);
    vec3 moon = normalize(vec3(-sun.x, abs(sun.y) + 0.25, -sun.z));
    float up = dir.y;

    // The gradient: a soft bright band of haze along the horizon, the zenith colour overhead.
    float h = clamp(up, 0.0, 1.0);
    vec3 col = mix(uHorizon, uZenith, pow(h, 0.5));
    float haze = exp(-max(up, 0.0) * 9.0);
    col = mix(col, uHorizon * 1.08, haze * 0.55);
    // Below the horizon (seen past the street's edge), the haze, darkening a little toward the ground.
    if (up < 0.0) col = mix(uHorizon, uHorizon * 0.78, clamp(-up * 3.0, 0.0, 1.0));

    // The sun: a disc, a tight bright glow, and a broad warm scatter round it (stronger low down).
    float cosSun = max(dot(dir, sun), 0.0);
    float sunUp = smoothstep(-0.08, 0.05, sun.y);
    float disc = smoothstep(0.99955, 0.99975, cosSun);
    float glow = pow(cosSun, 180.0) * 0.6 + pow(cosSun, 12.0) * 0.16;
    float low = 1.0 - smoothstep(0.0, 0.45, sun.y);
    col += uSunColor * (disc * 6.0 + glow * (1.0 + low * 1.5)) * sunUp;
    col += uSunColor * pow(cosSun, 3.0) * 0.08 * low * sunUp * (1.0 - h);

    // Night: stars over the dome, faded toward the horizon's glow, and a pale moon.
    float night = uNight;
    if (night > 0.01 && up > 0.0) {
      vec2 cell = vec2(atan(dir.z, dir.x) * 140.0, asin(clamp(up, -1.0, 1.0)) * 140.0);
      vec2 id = floor(cell);
      float pick = hash12(id);
      float star = step(0.985, pick);
      vec2 at = fract(cell) - 0.5 - (vec2(hash12(id + 7.1), hash12(id + 3.7)) - 0.5) * 0.6;
      float point = smoothstep(0.22, 0.0, length(at));
      float twinkle = 0.65 + 0.35 * sin(uTime * (1.5 + pick * 4.0) + pick * 60.0);
      col += vec3(0.85, 0.9, 1.0) * star * point * twinkle * night * smoothstep(0.02, 0.35, up) * 1.6;
    }
    float cosMoon = max(dot(dir, moon), 0.0);
    float moonDisc = smoothstep(0.99935, 0.9996, cosMoon);
    col += vec3(0.82, 0.86, 0.95) * (moonDisc * 1.6 + pow(cosMoon, 400.0) * 0.25 + pow(cosMoon, 24.0) * 0.04) * night;

    // Clouds: one layer overhead, seen in perspective, thinning to the horizon.
    if (uCloud > 0.001 && up > 0.0) {
      vec2 uv = dir.xz / (up + 0.18) * 1.4 + uDrift;
      float shape = fbm(uv);
      float detail = fbm(uv * 3.1 - uDrift * 0.6);
      float d = shape * 0.75 + detail * 0.25;
      float cover = mix(0.72, 0.28, uCloud);
      float amount = smoothstep(cover, cover + 0.22, d);
      // Thicker cloud is darker beneath; the edge toward the sun catches its light.
      float thick = smoothstep(cover, cover + 0.45, d);
      vec3 lit = mix(vec3(1.0), uSunColor, 0.35) * (0.95 + 0.6 * pow(cosSun, 6.0) * sunUp);
      vec3 shade = mix(uHorizon, uZenith, 0.35) * (0.82 - uCloudDark * 0.42);
      vec3 cloud = mix(lit, shade, clamp(thick * (0.55 + uCloudDark * 0.6), 0.0, 1.0));
      // At night the clouds are dim shapes, lit faintly from below by the town.
      cloud = mix(cloud, vec3(0.06, 0.07, 0.1) + uHorizon * 0.35, night);
      float fade = smoothstep(0.0, 0.2, up);
      col = mix(col, cloud, amount * fade * mix(0.85, 0.97, uCloud));
    }

    // A touch of noise so the long gradients do not band into steps.
    col += (hash12(gl_FragCoord.xy + fract(uTime) * 61.0) - 0.5) / 255.0;
    gl_FragColor = vec4(col, 1.0);
  }
`;

export function createSky(): THREE.ShaderMaterial & { uniforms: SkyUniforms } {
  const uniforms: SkyUniforms = {
    uZenith: { value: new THREE.Color("#79b7e6") },
    uHorizon: { value: new THREE.Color("#f2d7be") },
    uSun: { value: new THREE.Vector3(0, 1, 0) },
    uSunColor: { value: new THREE.Color("#fff4e2") },
    uNight: { value: 0 },
    uCloud: { value: 0.25 },
    uCloudDark: { value: 0 },
    uDrift: { value: new THREE.Vector2() },
    uTime: { value: 0 },
  };
  return new THREE.ShaderMaterial({
    side: THREE.BackSide,
    depthWrite: false,
    depthTest: true,
    fog: false,
    uniforms,
    vertexShader: SKY_VERTEX,
    fragmentShader: SKY_FRAGMENT,
  }) as THREE.ShaderMaterial & { uniforms: SkyUniforms };
}

/** How much of the sky is cloud, and how heavy, for each kind of weather. */
export function cloudCover(kind: string): { cover: number; dark: number } {
  switch (kind) {
    case "clear":
      return { cover: 0.22, dark: 0 };
    case "cloudy":
      return { cover: 0.68, dark: 0.2 };
    case "fog":
      return { cover: 0.82, dark: 0.1 };
    case "rain":
      return { cover: 0.9, dark: 0.6 };
    case "storm":
      return { cover: 1, dark: 1 };
    default:
      return { cover: 0.3, dark: 0 };
  }
}

/** Ease the sky's clouds toward this weather and blow them along with `wind` (m/s). */
export function stirSky(sky: { uniforms: SkyUniforms }, dt: number, kind: string, night: number, wind: THREE.Vector3): void {
  const u = sky.uniforms;
  const step = Math.min(Math.max(dt, 0), 0.25);
  const want = cloudCover(kind);
  const k = Math.min(1, step * 0.4);
  u.uCloud.value += (want.cover - u.uCloud.value) * k;
  u.uCloudDark.value += (want.dark - u.uCloudDark.value) * k;
  u.uNight.value = night;
  u.uTime.value += step;
  // High up the wind is stronger than at the street; in the layer's units a breeze is a slow drift.
  u.uDrift.value.x -= wind.x * step * 0.0035;
  u.uDrift.value.y -= wind.z * step * 0.0035;
}

// ---------------------------------------------------------------------------------------------
// Rain
// ---------------------------------------------------------------------------------------------

export const RAIN_COUNT = 900;
/** Half the side of the box of rain round the camera (m), and its height. */
const RAIN_HALF = 15;
const RAIN_TOP = 16;

export type Rain = THREE.LineSegments & { userData: { speeds: Float32Array; heads: Float32Array } };

/** Drops as short streaks, each falling at its own speed. */
export function createRain(): Rain {
  const heads = new Float32Array(RAIN_COUNT * 3);
  const speeds = new Float32Array(RAIN_COUNT);
  for (let i = 0; i < RAIN_COUNT; i++) {
    heads[i * 3] = (Math.random() - 0.5) * RAIN_HALF * 2;
    heads[i * 3 + 1] = Math.random() * RAIN_TOP;
    heads[i * 3 + 2] = (Math.random() - 0.5) * RAIN_HALF * 2;
    speeds[i] = 0.8 + Math.random() * 0.4;
  }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute("position", new THREE.BufferAttribute(new Float32Array(RAIN_COUNT * 6), 3));
  // The head of each streak is bright, its tail fades out.
  const shade = new Float32Array(RAIN_COUNT * 6);
  for (let i = 0; i < RAIN_COUNT; i++) {
    shade.set([1, 1, 1, 0.15, 0.15, 0.15], i * 6);
  }
  geometry.setAttribute("color", new THREE.BufferAttribute(shade, 3));
  const material = new THREE.LineBasicMaterial({
    color: "#c9d6e4",
    vertexColors: true,
    transparent: true,
    opacity: 0.45,
    depthWrite: false,
    fog: true,
  });
  const lines = new THREE.LineSegments(geometry, material) as unknown as Rain;
  lines.userData.speeds = speeds;
  lines.userData.heads = heads;
  lines.frustumCulled = false;
  lines.visible = false;
  lines.name = "weather-rain";
  lines.renderOrder = 2;
  return lines;
}

/** Drops fall in a box that rides the camera, so the street stays wet wherever you look. The wind slants them. */
export function stirRain(rain: Rain, x: number, z: number, dt: number, storm: boolean, wind: THREE.Vector3): void {
  const heads = rain.userData.heads;
  const speeds = rain.userData.speeds;
  const attr = rain.geometry.getAttribute("position") as THREE.BufferAttribute;
  const out = attr.array as Float32Array;
  const fall = storm ? 11 : 8;
  // (Rain is carried by most of the wind's speed; the streak is the path of a short exposure.)
  const vx = wind.x * 0.85;
  const vz = wind.z * 0.85;
  const streak = storm ? 0.05 : 0.042;
  const material = rain.material as THREE.LineBasicMaterial;
  material.opacity = storm ? 0.6 : 0.42;
  // The box moved with the camera: drops it left behind come in at the other side.
  const shiftX = x - rain.position.x;
  const shiftZ = z - rain.position.z;
  for (let i = 0; i < RAIN_COUNT; i++) {
    const o = i * 3;
    const s = speeds[i];
    let hx = heads[o] + vx * s * dt - shiftX;
    let hy = heads[o + 1] - fall * s * dt;
    let hz = heads[o + 2] + vz * s * dt - shiftZ;
    if (hy < 0) {
      hy += RAIN_TOP;
      hx = (Math.random() - 0.5) * RAIN_HALF * 2;
      hz = (Math.random() - 0.5) * RAIN_HALF * 2;
    }
    hx = wrap(hx, RAIN_HALF);
    hz = wrap(hz, RAIN_HALF);
    heads[o] = hx;
    heads[o + 1] = hy;
    heads[o + 2] = hz;
    const v = i * 6;
    out[v] = hx;
    out[v + 1] = hy;
    out[v + 2] = hz;
    out[v + 3] = hx - vx * s * streak;
    out[v + 4] = hy + fall * s * streak;
    out[v + 5] = hz - vz * s * streak;
  }
  attr.needsUpdate = true;
  rain.position.set(x, 0, z);
}

/** Into [-half, half), however far out (the box can jump many sides at once when the camera does). */
function wrap(value: number, half: number): number {
  const side = half * 2;
  return ((((value + half) % side) + side) % side) - half;
}

// ---------------------------------------------------------------------------------------------
// The sun's shadow
// ---------------------------------------------------------------------------------------------

/**
 * Half the side (m) of the square the sun's shadow map covers, for a camera
 * `distance` from what it looks at and pitched `pitch` down. Near and steep,
 * the map is spent on a small patch and its shadows are crisp; far or low, it
 * stretches to cover the street, as wide as it ever was.
 */
export function shadowReach(distance: number, pitch: number): number {
  const flat = 1 - Math.min(1, Math.max(0, Math.sin(pitch)));
  const reach = Math.min(48, Math.max(14, 7 + distance * 2.2 + flat * 16));
  // In 2 m steps: a texel that changed size every frame of a zoom made the edges crawl anyway.
  return Math.min(48, Math.ceil(reach / 2) * 2);
}

const _right = new THREE.Vector3();
const _up = new THREE.Vector3();
const _worldUp = new THREE.Vector3(0, 1, 0);
const _dir = new THREE.Vector3();
const _snapped = new THREE.Vector3();

/**
 * Point the shadow-casting light down `dir` (toward the light) at `centre`, with
 * its map covering `half` metres each way. The centre is snapped to whole texels
 * of the map in the light's own frame, so walking along does not make every
 * shadow edge crawl.
 */
export function fitShadow(light: THREE.DirectionalLight, centre: THREE.Vector3, dir: THREE.Vector3, half: number, reach = 48): void {
  const shadow = light.shadow;
  const camera = shadow.camera;
  const size = Math.max(1, shadow.mapSize.x);
  const texel = (half * 2) / size;
  _dir.copy(dir).normalize();
  // (The shadow camera's own axes: x from its up crossed with its back, which is `dir`.)
  _right.crossVectors(_worldUp, _dir);
  if (_right.lengthSq() < 1e-6) _right.set(1, 0, 0);
  _right.normalize();
  _up.crossVectors(_dir, _right).normalize();
  const a = centre.dot(_right);
  const b = centre.dot(_up);
  const snapped = _snapped.copy(centre)
    .addScaledVector(_right, Math.round(a / texel) * texel - a)
    .addScaledVector(_up, Math.round(b / texel) * texel - b);
  light.target.position.copy(snapped);
  light.position.copy(snapped).addScaledVector(_dir, reach);
  light.target.updateMatrixWorld();
  if (camera.right !== half || camera.top !== half) {
    camera.left = -half;
    camera.right = half;
    camera.top = half;
    camera.bottom = -half;
    camera.updateProjectionMatrix();
  }
  // Smaller texels need less push off the surface to stay clear of acne.
  shadow.normalBias = Math.min(0.04, Math.max(0.012, texel * 0.85));
}

// ---------------------------------------------------------------------------------------------
// The finished picture
// ---------------------------------------------------------------------------------------------

/**
 * The last touch, on the picture after tone mapping: a gentle vignette, a
 * little more colour and contrast, and a dither against banding in the sky.
 */
export function createGradePass(): ShaderPassType {
  const pass = new ShaderPass({
    name: "HearthGrade",
    uniforms: {
      tDiffuse: { value: null },
      uVignette: { value: 0.22 },
      uSaturation: { value: 1.06 },
      uContrast: { value: 1.04 },
      uWarmth: { value: 0 },
      uTime: { value: 0 },
    },
    vertexShader: /* glsl */ `
      varying vec2 vUv;
      void main() {
        vUv = uv;
        gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
      }
    `,
    fragmentShader: /* glsl */ `
      uniform sampler2D tDiffuse;
      uniform float uVignette;
      uniform float uSaturation;
      uniform float uContrast;
      uniform float uWarmth;
      uniform float uTime;
      varying vec2 vUv;
      float hash12(vec2 p) {
        vec3 p3 = fract(vec3(p.xyx) * 0.1031);
        p3 += dot(p3, p3.yzx + 33.33);
        return fract((p3.x + p3.y) * p3.z);
      }
      void main() {
        vec4 texel = texture2D(tDiffuse, vUv);
        vec3 col = texel.rgb;
        float luma = dot(col, vec3(0.2126, 0.7152, 0.0722));
        col = mix(vec3(luma), col, uSaturation);
        col = (col - 0.5) * uContrast + 0.5;
        // Warm in the lamplit evening, cool and a little blue at night.
        col *= vec3(1.0 + uWarmth * 0.04, 1.0, 1.0 - uWarmth * 0.05);
        vec2 at = vUv - 0.5;
        float edge = smoothstep(0.8, 0.2, length(at * vec2(1.15, 1.0)));
        col *= mix(1.0, edge, uVignette);
        col += (hash12(gl_FragCoord.xy + fract(uTime) * 97.0) - 0.5) / 255.0;
        gl_FragColor = vec4(clamp(col, 0.0, 1.0), texel.a);
      }
    `,
  });
  return pass;
}
