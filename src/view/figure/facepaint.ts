import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import type { HeadPlan } from "./head";

/**
 * The painted layer of a face: brows drawn hair by hair, a lash line with
 * lashes, lids, lips with a bow and a highlight, blush, and the soft light and
 * shadow that give the sculpt its planes.
 *
 * The painting is a multiplier laid over the skin, looking straight at the
 * face: mid grey leaves skin as it is, darker shades it, lighter lifts it.
 * It is drawn from the same measurements as the sculpt, so it lines up.
 */

/** The square of the face the painting covers, in the head's own metres. */
export const FACE_SPAN = 0.18;
export const FACE_LEFT = -0.09;
export const FACE_TOP = 0.165;
const SIZE = 1024;

/** Where a point of the head falls on the painting, as texture coordinates. */
export function faceUv(x: number, y: number): [number, number] {
  return [(x - FACE_LEFT) / FACE_SPAN, 1 - (FACE_TOP - y) / FACE_SPAN];
}

type RGB = [number, number, number];

function linear(hex: string): RGB {
  const c = new THREE.Color(hex);
  return [c.r, c.g, c.b];
}

function seeded(seed: number): () => number {
  let state = seed >>> 0 || 1;
  return () => {
    state = (state * 1664525 + 1013904223) >>> 0;
    return state / 4294967296;
  };
}

export function paintFace(look: Appearance, plan: HeadPlan): HTMLCanvasElement | null {
  if (typeof document === "undefined") return null;
  const canvas = document.createElement("canvas");
  canvas.width = SIZE;
  canvas.height = SIZE;
  const ctx = canvas.getContext("2d");
  if (!ctx) return null;

  const scale = SIZE / FACE_SPAN;
  const px = (x: number): number => (x - FACE_LEFT) * scale;
  const py = (y: number): number => (FACE_TOP - y) * scale;
  const mm = (metres: number): number => metres * scale;

  const skin = linear(look.skin);
  /** A paint that multiplies skin by these amounts. 1 leaves it alone. */
  const mult = (r: number, g: number, b: number, alpha = 1): string => {
    const byte = (v: number): number => Math.round(Math.max(0, Math.min(2, v)) * 127.5);
    return `rgba(${byte(r)},${byte(g)},${byte(b)},${alpha})`;
  };
  /** A paint that turns skin into this colour. */
  const toward = (color: RGB, alpha = 1, darken = 1): string =>
    mult((color[0] / Math.max(skin[0], 0.02)) * darken, (color[1] / Math.max(skin[1], 0.02)) * darken, (color[2] / Math.max(skin[2], 0.02)) * darken, alpha);
  const blur = (pixels: number): void => {
    ctx.filter = pixels > 0 ? `blur(${pixels}px)` : "none";
  };
  const spot = (x: number, y: number, rx: number, ry: number, paint: string): void => {
    ctx.save();
    ctx.translate(px(x), py(y));
    ctx.scale(mm(rx), mm(ry));
    const fade = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
    fade.addColorStop(0, paint);
    fade.addColorStop(1, paint.replace(/,[^,]+\)$/, ",0)"));
    ctx.fillStyle = fade;
    ctx.beginPath();
    ctx.arc(0, 0, 1, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();
  };

  ctx.fillStyle = mult(1, 1, 1);
  ctx.fillRect(0, 0, SIZE, SIZE);

  const fem = plan.feminine;
  const { x: eyeX, y: eyeY, tilt } = plan.eye;
  const { a, y: openY, upOff, upR, lowOff, lowR } = plan.opening;
  const nose = plan.nose;
  const { y: mouthY, half, rise, full, wide } = plan.mouth;
  const dark = skin[0] + skin[1] + skin[2] < 0.5;

  // ---- Light and shadow that shape the face.
  const shade = dark ? 0.84 : 0.88;
  const lift = dark ? 1.22 : 1.1;
  for (const s of [1, -1]) {
    spot(s * 0.047, mouthY + 0.014, 0.02, 0.03, mult(shade, shade * 0.97, shade * 0.97, 0.9));
    spot(s * 0.008, eyeY - 0.012, 0.0045, 0.018, mult(shade, shade * 0.96, shade * 0.96, 0.6));
    // The wing of the nostril, and the crease beside it.
    spot(s * 0.0098 * nose.wide, nose.y - 0.003, 0.0035, 0.004, mult(shade * 0.93, shade * 0.86, shade * 0.86, 0.75));
    spot(s * (eyeX - 0.014), eyeY + 0.006, 0.012, 0.012, mult(shade * 0.96, shade * 0.9, shade * 0.9, 0.8));
    spot(s * 0.041, eyeY - 0.021, 0.02, 0.011, mult(lift, lift, lift, 0.7));
    spot(s * 0.03, eyeY + 0.024, 0.02, 0.008, mult(lift, lift, lift, 0.45));
  }
  spot(0, (eyeY + nose.y) / 2 - 0.004, 0.0024, (eyeY - nose.y) / 2.6, mult(lift, lift, lift, 0.5));
  spot(0, nose.y + 0.002, 0.0035, 0.003, mult(lift, lift, lift, 0.45));
  spot(0, nose.y - 0.0105, 0.012, 0.0045, mult(shade * 0.95, shade * 0.9, shade * 0.9, 0.8));
  spot(0, mouthY - 0.0145 * full, 0.014, 0.0055, mult(shade * 0.96, shade * 0.92, shade * 0.92, 0.85));
  spot(0, mouthY - 0.03, 0.012, 0.009, mult(lift, lift, lift, 0.5));
  spot(0, eyeY + 0.04, 0.03, 0.02, mult(lift, lift, lift, 0.4));

  // ---- Blush.
  if (look.blush > 0.02) {
    for (const s of [1, -1]) spot(s * 0.039, eyeY - 0.03, 0.023, 0.017, mult(1.12, 0.72, 0.76, 0.2 + look.blush * 0.6));
    spot(0, nose.y + 0.002, 0.008, 0.006, mult(1.08, 0.82, 0.84, look.blush * 0.35));
  }

  // ---- Nostrils.
  blur(1.5);
  for (const s of [1, -1]) spot(s * 0.0036 * nose.wide, nose.y - 0.0058, 0.003, 0.002, mult(0.4, 0.28, 0.26, 0.85));
  blur(0);

  // ---- Eyes: lid shadow, lash line, lashes.
  const liner = fem ? 0.55 + 0.45 * look.liner : 0.22 + 0.4 * look.liner;
  const lashColor = mult(0.06, 0.045, 0.04);
  for (const s of [1, -1]) {
    const cos = Math.cos(tilt), sin = Math.sin(tilt);
    // A point of the eye given outward from its centre and up, turned by the eye's tilt.
    const at = (lx: number, ly: number): [number, number] => [px(s * (eyeX + lx * cos - ly * sin)), py(openY + lx * sin + ly * cos)];
    const arc = (lx: number): number => Math.sqrt(Math.max(0, 1 - (lx / (a * 1.18)) ** 2));
    const upper = (lx: number): number => -upOff + upR * arc(lx);
    const lower = (lx: number): number => lowOff - lowR * arc(lx);
    const edge = a * 0.975;
    const steps = 28;

    // Shadow on the lid, from the lashes up to the fold.
    blur(4);
    ctx.fillStyle = mult(0.7, 0.58, 0.56, fem ? 0.22 + 0.4 * look.liner : 0.2);
    ctx.beginPath();
    for (let i = 0; i <= steps; i++) {
      const lx = -edge + (2 * edge * i) / steps;
      const [x, y] = at(lx, upper(lx));
      if (i === 0) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
    }
    for (let i = steps; i >= 0; i--) {
      const lx = -edge + (2 * edge * i) / steps;
      const [x, y] = at(lx * 1.04, upper(lx) + 0.0052);
      ctx.lineTo(x, y);
    }
    ctx.fill();
    blur(0);

    // The crease of the lid, a soft arc above the lashes.
    blur(1.2);
    ctx.strokeStyle = mult(0.62, 0.5, 0.48, 0.55);
    ctx.lineWidth = mm(0.0005);
    ctx.beginPath();
    for (let i = 0; i <= steps; i++) {
      const lx = -edge * 0.9 + (1.95 * edge * i) / steps;
      const [x, y] = at(lx, upper(lx) + 0.0034 + 0.0012 * Math.sin((Math.PI * i) / steps));
      if (i === 0) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
    }
    ctx.stroke();
    blur(0);

    // The lash line: thin at the inner corner, heavy at the outer, ending in a flick.
    const weight = (u: number): number => (0.0008 + 0.0025 * Math.pow(u, 0.8)) * liner;
    ctx.fillStyle = lashColor;
    ctx.beginPath();
    for (let i = 0; i <= steps; i++) {
      const u = i / steps;
      const lx = -edge + 2 * edge * u;
      const [x, y] = at(lx, upper(lx) + weight(u));
      if (i === 0) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
    }
    const flick = at(a * 1.24, upper(edge) + 0.0042 * liner);
    ctx.lineTo(flick[0], flick[1]);
    for (let i = steps; i >= 0; i--) {
      const lx = -edge + (2 * edge * i) / steps;
      const [x, y] = at(lx, upper(lx) - 0.00035);
      ctx.lineTo(x, y);
    }
    ctx.fill();

    // Lashes fan up and out from the outer two thirds.
    ctx.strokeStyle = lashColor;
    ctx.lineCap = "round";
    const lashes = fem ? 13 : 6;
    for (let i = 0; i < lashes; i++) {
      const u = 0.28 + (0.72 * i) / (lashes - 1);
      const lx = -edge + 2 * edge * u;
      const lean = (u - 0.32) * 1.25;
      const length = (0.0016 + 0.0026 * u) * (fem ? 0.75 + 0.5 * look.liner : 0.5);
      const from = at(lx, upper(lx) + weight(u) * 0.6);
      const mid = at(lx + Math.sin(lean) * length * 0.5, upper(lx) + weight(u) + Math.cos(lean) * length * 0.62);
      const to = at(lx + Math.sin(lean) * length * 1.15, upper(lx) + weight(u) + Math.cos(lean) * length * 0.9);
      ctx.lineWidth = mm(0.00032);
      ctx.beginPath();
      ctx.moveTo(from[0], from[1]);
      ctx.quadraticCurveTo(mid[0], mid[1], to[0], to[1]);
      ctx.stroke();
    }

    // A fainter line under the outer part of the eye, and the pink of the inner corner.
    ctx.strokeStyle = mult(0.3, 0.2, 0.18, 0.35 + 0.35 * look.liner * (fem ? 1 : 0.3));
    ctx.lineWidth = mm(0.00035);
    ctx.beginPath();
    for (let i = 0; i <= 16; i++) {
      const lx = -a * 0.25 + (a * 1.2 * i) / 16;
      const [x, y] = at(lx, lower(lx) - 0.0004);
      if (i === 0) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
    }
    ctx.stroke();
    const duct = at(-a * 0.96, upper(-edge) - 0.0004);
    ctx.fillStyle = mult(1.15, 0.8, 0.8, 0.6);
    ctx.beginPath();
    ctx.arc(duct[0], duct[1], mm(0.0012), 0, Math.PI * 2);
    ctx.fill();
  }

  // ---- Brows: a soft base, then hairs. Inner hairs stand up; outer hairs lie along the brow.
  const browColor = linear(look.hairColor).map((v, i) => v * 0.4 + [0.02, 0.012, 0.008][i] * 0.6) as RGB;
  const { inner, peak, tail, radius } = plan.browPath;
  const random = seeded(Math.round(eyeX * 1e6) + look.hairColor.charCodeAt(1));
  for (const s of [1, -1]) {
    const point = (t: number): [number, number] => {
      const u = 1 - t;
      return [u * u * inner[0] + 2 * u * t * peak[0] * 0.98 + t * t * tail[0], u * u * inner[1] + 2 * u * t * (peak[1] + 0.0018) + t * t * tail[1]];
    };
    const thick = (t: number): number => radius * 2.15 * (t < 0.15 ? 0.78 + t * 1.5 : 1.0 - (t - 0.15) * 0.84);
    blur(1.6);
    ctx.fillStyle = toward(browColor, 0.78);
    ctx.beginPath();
    for (let i = 0; i <= 20; i++) {
      const t = i / 20;
      const [x, y] = point(t);
      if (i === 0) ctx.moveTo(px(s * x), py(y + thick(t) / 2));
      else ctx.lineTo(px(s * x), py(y + thick(t) / 2));
    }
    for (let i = 20; i >= 0; i--) {
      const t = i / 20;
      const [x, y] = point(t);
      ctx.lineTo(px(s * x), py(y - thick(t) / 2));
    }
    ctx.fill();
    blur(0);
    ctx.strokeStyle = toward(browColor, 0.7, 0.7);
    ctx.lineWidth = mm(0.0003);
    ctx.lineCap = "round";
    const hairs = fem ? 110 : 150;
    for (let i = 0; i < hairs; i++) {
      const t = Math.pow(random(), 0.9) * 0.98;
      const [x, y] = point(t);
      const [x2, y2] = point(Math.min(1, t + 0.04));
      const along = Math.atan2(y2 - y, x2 - x);
      const angle = along + 1.15 * Math.pow(1 - t, 2.2) + 0.1 + (random() - 0.5) * 0.3;
      const length = 0.0026 + random() * 0.002;
      const across = (random() - 0.5) * thick(t) * 0.85;
      const fromX = x - Math.cos(angle) * length * 0.35, fromY = y + across - Math.sin(angle) * length * 0.35;
      ctx.beginPath();
      ctx.moveTo(px(s * fromX), py(fromY));
      ctx.lineTo(px(s * (fromX + Math.cos(angle) * length)), py(fromY + Math.sin(angle) * length));
      ctx.stroke();
    }
  }

  // ---- Lips.
  const natural: RGB = [skin[0] * 0.92, skin[1] * 0.6, skin[2] * 0.62];
  const chosen = linear(look.lipColor);
  const tint = fem ? 0.35 + 0.65 * look.lipTint : 0.1 + 0.6 * look.lipTint;
  const lip = natural.map((v, i) => v + (chosen[i] * 0.8 - v) * Math.min(1, tint * 1.25)) as RGB;
  const cornerY = mouthY + rise * half * 0.5;
  const upH = 0.0088 * full;
  const lowH = 0.0118 * full;
  const peakX = 0.0048 * wide;
  const seam = (ctx2: CanvasRenderingContext2D, from: number): void => {
    ctx2.quadraticCurveTo(px(0), py(mouthY - 0.0007), px(-from * half), py(cornerY));
  };
  blur(1.1);
  // Upper lip, a touch darker because it faces down.
  ctx.fillStyle = toward(lip, 0.92, 0.84);
  ctx.beginPath();
  ctx.moveTo(px(-half), py(cornerY));
  ctx.quadraticCurveTo(px(-half * 0.55), py(mouthY + upH * 0.78 + rise * half * 0.25), px(-peakX), py(mouthY + upH));
  ctx.quadraticCurveTo(px(0), py(mouthY + upH * 0.62), px(peakX), py(mouthY + upH));
  ctx.quadraticCurveTo(px(half * 0.55), py(mouthY + upH * 0.78 + rise * half * 0.25), px(half), py(cornerY));
  seam(ctx, 1);
  ctx.fill();
  // Lower lip.
  ctx.fillStyle = toward(lip, 0.92, 1);
  ctx.beginPath();
  ctx.moveTo(px(half), py(cornerY));
  seam(ctx, 1);
  ctx.bezierCurveTo(px(-half * 0.72), py(mouthY - lowH * 1.22), px(half * 0.72), py(mouthY - lowH * 1.22), px(half), py(cornerY));
  ctx.fill();
  blur(0);
  // The shine on the lower lip and the line between the lips.
  spot(0, mouthY - lowH * 0.48, half * 0.42, lowH * 0.3, mult(1.32, 1.28, 1.28, 0.42));
  spot(0, mouthY + upH * 0.52, half * 0.2, upH * 0.22, mult(1.18, 1.16, 1.16, 0.35));
  ctx.strokeStyle = mult(0.36, 0.24, 0.24, 0.85);
  ctx.lineWidth = mm(0.0005);
  ctx.lineCap = "round";
  ctx.beginPath();
  ctx.moveTo(px(half * 1.02), py(cornerY));
  ctx.quadraticCurveTo(px(0), py(mouthY - 0.0007), px(-half * 1.02), py(cornerY));
  ctx.stroke();
  for (const s of [1, -1]) spot(s * half * 1.04, cornerY, 0.0028, 0.0024, mult(0.6, 0.5, 0.5, 0.7));

  return canvas;
}

/** The coloured part of an eye, drawn unrolled: the pupil along the top edge, the rim along the bottom. */
export function paintIris(color: string): HTMLCanvasElement | null {
  if (typeof document === "undefined") return null;
  const canvas = document.createElement("canvas");
  canvas.width = 512;
  canvas.height = 128;
  const ctx = canvas.getContext("2d");
  if (!ctx) return null;
  const w = canvas.width, h = canvas.height;
  const base = new THREE.Color(color);
  const css = (c: THREE.Color, alpha = 1): string => `rgba(${Math.round(c.r * 255)},${Math.round(c.g * 255)},${Math.round(c.b * 255)},${alpha})`;
  const srgb = (c: THREE.Color): THREE.Color => c.clone().convertLinearToSRGB();
  const mid = srgb(base.clone().multiplyScalar(1.2));
  const pale = srgb(base.clone().multiplyScalar(1.9).lerp(new THREE.Color("#ffe9b8"), 0.12));
  const deep = srgb(base.clone().multiplyScalar(0.32));
  const pupil = 0.36;

  const body = ctx.createLinearGradient(0, 0, 0, h);
  body.addColorStop(0, "#050404");
  body.addColorStop(pupil - 0.012, "#050404");
  body.addColorStop(pupil + 0.03, css(pale));
  body.addColorStop(0.62, css(mid));
  body.addColorStop(0.86, css(deep));
  body.addColorStop(1, "#0a0807");
  ctx.fillStyle = body;
  ctx.fillRect(0, 0, w, h);

  // Fibres running from the pupil to the rim.
  const random = seeded(color.charCodeAt(1) * 31 + color.charCodeAt(3));
  for (let i = 0; i < 420; i++) {
    const x = random() * w;
    const light = random() < 0.55;
    ctx.strokeStyle = light ? css(pale, 0.1 + random() * 0.22) : css(deep, 0.1 + random() * 0.25);
    ctx.lineWidth = 0.6 + random() * 1.6;
    ctx.beginPath();
    ctx.moveTo(x, h * (pupil + 0.01 + random() * 0.08));
    ctx.lineTo(x + (random() - 0.5) * 5, h * (0.6 + random() * 0.3));
    ctx.stroke();
  }
  // Light pooling in the lower half, opposite the catch-light.
  const pool = ctx.createLinearGradient(0, 0, w, 0);
  pool.addColorStop(0.05, css(pale, 0));
  pool.addColorStop(0.25, css(pale, 0.3));
  pool.addColorStop(0.45, css(pale, 0));
  ctx.fillStyle = pool;
  ctx.fillRect(0, h * (pupil + 0.03), w, h * 0.5);
  return canvas;
}
