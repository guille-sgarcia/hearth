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
const SIZE = 2048;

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

/**
 * `lidEdge`, when given, is the sculpted edge of the upper lid (see lidLine): the
 * height of the lid at a point along the opening, so the liner sits on it exactly.
 */
export function paintFace(look: Appearance, plan: HeadPlan, lidEdge?: (lx: number) => number): HTMLCanvasElement | null {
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
  /** Blur in pixels of a 1024 canvas, so the softness does not change with the size. */
  const blur = (pixels: number): void => {
    ctx.filter = pixels > 0 ? `blur(${(pixels * SIZE) / 1024}px)` : "none";
  };
  /** A soft oval of paint that fades to nothing at its edge, like an airbrush. */
  const spot = (x: number, y: number, rx: number, ry: number, paint: string, turn = 0): void => {
    ctx.save();
    ctx.translate(px(x), py(y));
    ctx.rotate(-turn);
    ctx.scale(mm(rx), mm(ry));
    const fade = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
    const alpha = Number(paint.match(/,([^,]+)\)$/)?.[1] ?? 1);
    const at = (a: number): string => paint.replace(/,[^,]+\)$/, `,${a.toFixed(3)})`);
    fade.addColorStop(0, at(alpha));
    fade.addColorStop(0.35, at(alpha * 0.82));
    fade.addColorStop(0.65, at(alpha * 0.38));
    fade.addColorStop(1, at(0));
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
  const noseY = nose.y;
  const { y: mouthY, half, rise, full, wide } = plan.mouth;
  const dark = skin[0] + skin[1] + skin[2] < 0.5;
  const random = seeded(Math.round(eyeX * 1e6) + look.hairColor.charCodeAt(1) + look.skin.charCodeAt(2) * 7);

  // ---- Tone. Skin is warmer where blood is close (cheeks, nose, chin, lips),
  // cooler and a little darker where it is thin over shadow (under the eyes,
  // the temples, a shaved jaw), and lighter on the planes that face the sky.
  const deep = dark ? 1.1 : 1; // darker skin needs more push to show the same change
  const warm = (amount: number): string => mult(1 + 0.05 * deep, 1 - 0.1 * deep, 1 - 0.1 * deep, amount);
  // On dark skin a cool cast reads ashy, so there it only deepens a little.
  const cool = (amount: number): string => (dark ? mult(0.96, 0.94, 0.94, amount) : mult(0.93, 0.93, 0.985, amount));
  const lift = (amount: number, by = 1.09): string => mult(by + (dark ? 0.03 : 0), by + (dark ? 0.01 : 0), by - (dark ? 0.02 : 0) - 0.01, amount);
  const shade = (amount: number, by = 0.88): string => {
    // On dark skin shadow turns warmer, not grey, or it reads as dirt.
    const v = dark ? by - 0.03 : by;
    return dark ? mult(v * 1.02, v * 0.92, v * 0.9, amount) : mult(v, v * 0.95, v * 0.95, amount);
  };
  for (const s of [1, -1]) {
    // Cheeks and the apples of the cheeks.
    spot(s * 0.037, eyeY - 0.03, 0.026, 0.02, warm(0.65));
    // Temples and the side of the forehead.
    spot(s * 0.056, eyeY + 0.016, 0.013, 0.026, shade(0.6, 0.85));
    // Under the eye: thin skin over the socket rim.
    spot(s * (eyeX - 0.001), openY - 0.0125, 0.015, 0.005, cool(0.5), s * 0.12);
    spot(s * (eyeX - 0.01), openY - 0.0095, 0.006, 0.0035, shade(0.35, 0.9), s * 0.5);
    // The jaw below the cheek: cooler, and a soft shadow under the cheekbone.
    spot(s * 0.042, mouthY + 0.002, 0.012, 0.02, cool(0.3), s * -0.25);
    // A soft warm hollow under the cheekbone, running down and in toward the mouth.
    spot(s * 0.047, noseY - 0.004, 0.012, 0.016, shade(0.62, 0.84), s * -0.45);
    // The sides of the face turn from the light: a broad soft warm shade down from the temple past the cheek.
    spot(s * 0.057, eyeY - 0.025, 0.014, 0.04, shade(0.55, 0.84), s * 0.12);
    spot(s * 0.056, eyeY + 0.02, 0.012, 0.022, shade(0.35, 0.9));
    // The whole outer band of the face, temple to jaw, rolls away from the light, so the
    // face reads as a rounded form lit from the front and not a flat mask.
    spot(s * 0.066, eyeY - 0.02, 0.018, 0.07, shade(0.75, 0.8));
    // The jaw line, from under the ear toward the chin, in soft shade.
    spot(s * 0.043, mouthY - 0.019, 0.022, 0.011, shade(0.5, 0.86), s * 0.5);
  }
  spot(0, nose.y + 0.001, 0.009, 0.008, warm(0.55));
  spot(0, mouthY - 0.027, 0.013, 0.008, warm(0.35));
  if (!fem) {
    // Where a beard would grow, even shaved, skin is a little grey-blue.
    const beard = cool(0.55);
    spot(0, mouthY + 0.011, 0.02, 0.007, beard);
    spot(0, mouthY - 0.025, 0.024, 0.014, beard);
    for (const s of [1, -1]) spot(s * 0.038, mouthY - 0.011, 0.014, 0.022, beard, s * 0.6);
  }

  // ---- Planes. Light on the brow, the bridge and tip of the nose, the tops of the
  // cheekbones, the bow of the lip, and the chin; shadow beside the nose, in the
  // corners of the eyes, under the nose, the lower lip, and the cheekbones.
  spot(0, eyeY + 0.04, 0.03, 0.026, lift(0.75, 1.1));
  for (const s of [1, -1]) {
    spot(s * 0.029, eyeY + 0.025, 0.017, 0.0055, lift(0.45, 1.07), s * -0.05);
    spot(s * 0.035, eyeY - 0.021, 0.017, 0.009, lift(dark ? 0.5 : 0.75, 1.12), s * 0.25);
    // Beside the bridge of the nose, into the inner corner of the eye.
    spot(s * 0.0105, eyeY - 0.006, 0.0065, 0.016, shade(0.2, 0.93));
    spot(s * (eyeX - a * 1.02), openY + 0.0035, 0.0055, 0.0075, shade(0.6, 0.84));
    // The socket above the lid, under the brow's inner end, and the soft hollow
    // of the orbit round the whole eye that sets it into the head.
    spot(s * (eyeX - 0.006), openY + 0.0115, 0.0115, 0.0045, shade(0.45, 0.88), s * 0.2);
    spot(s * (eyeX + 0.001), openY + 0.0088, 0.0175, 0.0072, shade(0.75, 0.8), s * -0.08);
    spot(s * (eyeX + 0.01), openY + 0.0015, 0.007, 0.009, shade(0.3, 0.88));
    // Round the wings of the nose.
    spot(s * (fem ? 0.0146 : 0.0184) * nose.wide, nose.y + 0.0018, 0.0044, 0.0064, shade(0.5, 0.86), s * 0.4);
    // The fold from the nose toward the corner of the mouth, barely there.
    spot(s * 0.019, mouthY + 0.0115, 0.0032, 0.0105, shade(0.3, 0.9), s * 0.45);
  }
  // The bridge is barely drawn from the front: only a soft shade either side of it.
  for (const s of [1, -1]) spot(s * 0.011, (eyeY + nose.y) / 2, 0.007, (eyeY - nose.y) / 2.2, shade(0.1, 0.96));
  // The ridge of the bridge catches the light in a narrow stripe; temper it, so the bridge is soft shading only.
  spot(0, (eyeY + nose.y) / 2 + 0.002, 0.0045, (eyeY - nose.y) / 2.6, shade(fem ? 0.2 : 0.35, 0.94));
  spot(0, nose.y + 0.004, 0.0034, 0.0028, lift(0.6, 1.14));
  spot(0, nose.y - 0.0098, 0.0085, 0.003, shade(0.55, 0.87));
  // The skin between nose and lip faces the sky and would read as a pale band; keep it in the nose's shade.
  spot(0, (nose.y + mouthY) / 2 + 0.0005, 0.0105, (nose.y - mouthY) / 2.4, shade(dark ? 0.5 : 0.35, 0.9));
  spot(0, mouthY - 0.0142 * full, 0.0115, 0.0055, shade(0.45, 0.88));
  spot(0, mouthY - 0.024, 0.011, 0.0075, lift(dark ? 0.3 : 0.55, 1.09));

  // ---- Blush.
  if (look.blush > 0.02) {
    for (const s of [1, -1]) spot(s * 0.036, eyeY - 0.026, 0.021, 0.015, mult(1.1, 0.8, 0.8, (fem ? 0.22 : 0.08) + look.blush * 0.5), s * 0.25);
    spot(0, nose.y + 0.002, 0.007, 0.005, mult(1.06, 0.84, 0.86, look.blush * 0.3));
  }

  // ---- Nostrils, and the crease round each wing.
  blur(1.2);
  for (const s of [1, -1]) {
    const nx = s * (fem ? 0.0058 : 0.0074) * nose.wide;
    spot(nx, nose.y + 0.0002, 0.0034, 0.0018, mult(0.42, 0.3, 0.28, 0.85), s * 0.3);
    spot(nx, nose.y, 0.0019, 0.001, mult(0.25, 0.17, 0.16, 0.85), s * 0.3);
  }
  ctx.lineCap = "round";
  for (const s of [1, -1]) {
    const cx = s * (fem ? 0.0124 : 0.0162) * nose.wide;
    ctx.strokeStyle = shade(0.35, 0.78);
    ctx.lineWidth = mm(0.0008);
    ctx.beginPath();
    ctx.ellipse(px(cx), py(nose.y - 0.0004), mm(0.0036), mm(0.0038), 0, s > 0 ? Math.PI * 1.1 : Math.PI * 0.8, s > 0 ? Math.PI * 2.2 : Math.PI * 1.9);
    ctx.stroke();
  }
  blur(0);

  // ---- Eyes.
  const liner = fem ? 0.55 + 0.45 * look.liner : 0.4 + 0.3 * look.liner;
  for (const s of [1, -1]) {
    const cos = Math.cos(tilt), sin = Math.sin(tilt);
    // A point of the eye given outward from its centre and up, turned by the eye's tilt.
    const at = (lx: number, ly: number): [number, number] => [px(s * (eyeX + lx * cos - ly * sin)), py(openY + lx * sin + ly * cos)];
    const arc = (lx: number): number => Math.sqrt(Math.max(0, 1 - (lx / (a * 1.18)) ** 2));
    const upper = (lx: number): number => -upOff + upR * arc(lx);
    const lower = (lx: number): number => lowOff - lowR * arc(lx);
    // Toward the corners the sculpted lid closes a little sooner than the arc, so the
    // painted lash line lifts there to stay on the lid and not fall into the corner.
    const cornerLift = (lx: number): number => {
      const t = Math.min(1, Math.max(0, (Math.abs(lx) - 0.45 * a) / (0.45 * a)));
      return 0.0012 * t * t * (3 - 2 * t);
    };
    // The lid's edge as sculpted, where it is known; the drawn arc otherwise.
    const rim = (lx: number): number => (lidEdge ? (lidEdge(lx) - openY - lx * sin) / cos : upper(lx) + cornerLift(lx));
    // The outer corner, where the two arcs of the opening meet.
    const meet = (lowOff + upOff) / (upR + lowR);
    const edge = Math.min(a * 0.975, a * 1.18 * Math.sqrt(Math.max(0, 1 - meet * meet)) * (fem ? 0.95 : 0.9));
    const steps = 32;
    const trace = (fn: (u: number) => [number, number], from = 0, to = 1): void => {
      for (let i = 0; i <= steps; i++) {
        const u = from + ((to - from) * i) / steps;
        const [x, y] = fn(u);
        if (i === 0) ctx.moveTo(x, y);
        else ctx.lineTo(x, y);
      }
    };
    const lxAt = (u: number): number => -edge + 2 * edge * u;

    // The lid from lashes to fold: a soft warm shadow, deepest at the outer corner.
    blur(5);
    const lidTone = fem ? mult(0.7, 0.55, 0.56, 0.6 + 0.3 * look.liner) : mult(0.74, 0.63, 0.6, 0.55);
    ctx.fillStyle = lidTone;
    ctx.beginPath();
    trace((u) => at(lxAt(u), rim(lxAt(u))));
    trace((u) => at(lxAt(1 - u) * 1.06, rim(lxAt(1 - u)) + 0.0052 + 0.0014 * (1 - u)));
    ctx.fill();
    spot(s * (eyeX + a * 0.85), openY + upR * 0.25, 0.007, 0.0045, mult(0.74, 0.62, 0.6, fem ? 0.25 + 0.3 * look.liner : 0.2), s * 0.3);
    // Past the outer corner, round the flick, so no pale wedge of skin shows between it and the lid.
    spot(s * (eyeX + (edge + 0.0014) * cos), openY + (edge + 0.0014) * sin + rim(edge) + 0.0022, 0.0034, 0.0026, fem ? mult(0.72, 0.58, 0.58, 0.5) : mult(0.78, 0.67, 0.64, 0.35));
    blur(0);

    // The fold of the lid, a soft line above the lashes.
    // On a masculine face the sculpted fold, close under the heavy brow, is enough.
    // On a masculine face the sculpted fold, close under the heavy brow, is enough:
    // there it is only a broad warm shadow, never a second line.
    blur(fem ? 1.8 : 4);
    ctx.strokeStyle = fem ? mult(0.55, 0.42, 0.4, 0.75) : mult(0.72, 0.6, 0.56, 0.5);
    ctx.lineWidth = mm(fem ? 0.0008 : 0.0014);
    ctx.beginPath();
    trace((u) => {
      const lx = -edge * 0.8 + 1.9 * edge * u;
      return at(lx, rim(lx) + (fem ? 0.0036 : 0.0034) + 0.0007 * Math.sin(Math.PI * u));
    });
    ctx.stroke();
    blur(0);
    // The socket between the fold and the brow: a soft warm hollow.
    blur(6);
    ctx.fillStyle = fem ? mult(0.86, 0.76, 0.74, 0.55) : mult(0.84, 0.74, 0.7, 0.5);
    ctx.beginPath();
    trace((u) => at(lxAt(u) * 1.05, rim(lxAt(u)) + 0.0044));
    trace((u) => at(lxAt(1 - u) * 1.12, rim(lxAt(1 - u)) + 0.0095 + 0.001 * u));
    ctx.fill();
    blur(0);

    // The upper lash line: thin at the inner corner, fuller toward the outer, ending in a short flick.
    // A masculine line is a soft dark-brown lash shadow, thin at the inner half, thickest at the outer third.
    const weight = (u: number): number => (fem ? (0.0015 + 0.0044 * Math.pow(u, 1.3) * (1 - 0.3 * Math.pow(u, 6))) * (0.7 + 0.45 * liner) : 0.0005 + 0.0011 * Math.pow(u, 1.3));
    // Painted soft, as smoky liner under the lashes, which stand out from the lid on their own.
    blur(fem ? 2.0 : 0.9);
    ctx.fillStyle = fem ? mult(0.035, 0.028, 0.028, 0.97) : toward(linear("#120b08"), 0.9);
    ctx.beginPath();
    // It starts at the tear duct, thin, and stops short of the inner corner of the opening.
    const linerAt = (u: number): number => -a * 0.72 + (edge + a * 0.72) * u;
    trace((u) => at(linerAt(u), rim(linerAt(u)) + weight(u) * Math.min(1, 0.25 + u * 3)));
    // The wing: at the outer corner the line lifts up and a little out, inside the
    // lid's crease, so it fans with the lashes and never runs on sideways as a tick.
    const flick = at(fem ? edge - 0.0004 : edge * 0.97, fem ? rim(edge) + weight(1) * 0.9 + 0.0019 : rim(edge) + 0.0002);
    ctx.lineTo(flick[0], flick[1]);
    trace((u) => at(linerAt(1 - u), rim(linerAt(1 - u)) - 0.0004));
    ctx.fill();
    blur(0);

    // The upper lashes themselves stand out from the lid as their own strip (see buildLashes).

    // The rim of the lower lid catches light; a fine darker line sits just under it.
    ctx.lineWidth = mm(0.0006);
    blur(1.2);
    ctx.strokeStyle = dark ? mult(0.8, 0.7, 0.68, 0.35) : mult(0.78, 0.66, 0.64, 0.35);
    ctx.lineWidth = mm(0.0012);
    ctx.beginPath();
    trace((u) => {
      const lx = -a * 0.8 + a * 1.72 * u;
      return at(lx, lower(lx) - 0.0009);
    });
    ctx.stroke();
    blur(0.8);
    ctx.strokeStyle = mult(0.42, 0.32, 0.3, 0.3 + 0.25 * look.liner * (fem ? 1 : 0.3));
    ctx.lineWidth = mm(0.0005);
    ctx.beginPath();
    trace((u) => {
      const lx = -a * 0.35 + a * 1.33 * u;
      return at(lx, lower(lx) - 0.0009 - 0.0003 * u);
    });
    ctx.stroke();
    blur(0);
    // Lower lashes: a soft continuous brown smudge under the rim, fading out at the inner third.
    blur(2.2);
    const smudge = ctx.createLinearGradient(...at(-a * 0.4, 0), ...at(a, 0));
    smudge.addColorStop(0, mult(0.5, 0.4, 0.38, 0));
    smudge.addColorStop(0.45, mult(0.5, 0.4, 0.38, fem ? 0.55 : 0.3));
    smudge.addColorStop(1, mult(0.45, 0.36, 0.34, fem ? 0.75 : 0.4));
    ctx.strokeStyle = smudge;
    ctx.lineWidth = mm(fem ? 0.0015 : 0.0008);
    ctx.beginPath();
    trace((u) => {
      const lx = -a * 0.4 + a * 1.36 * u;
      return at(lx, lower(lx) - 0.0008 + 0.0003 * u);
    });
    ctx.stroke();
    blur(0);
    // A soft smoky shade under the outer half of the lower lashes.
    if (fem) {
      blur(4);
      const smoke = ctx.createLinearGradient(...at(0, 0), ...at(a * 1.05, 0));
      smoke.addColorStop(0, mult(0.72, 0.62, 0.62, 0));
      smoke.addColorStop(0.5, mult(0.72, 0.62, 0.62, 0.35 + 0.2 * look.liner));
      smoke.addColorStop(1, mult(0.66, 0.56, 0.56, 0.5 + 0.25 * look.liner));
      ctx.strokeStyle = smoke;
      ctx.lineWidth = mm(0.0026);
      ctx.beginPath();
      trace((u) => {
        const lx = -a * 0.1 + a * 1.1 * u;
        return at(lx, lower(lx) - 0.0019);
      });
      ctx.stroke();
      blur(0);
    }
    // The pink of the inner corner.
    const duct = at(-a * 1.0, (upper(-edge) + lower(-edge)) / 2 - 0.0002);
    blur(1);
    ctx.fillStyle = mult(1.08, 0.8, 0.8, 0.6);
    ctx.beginPath();
    ctx.ellipse(duct[0], duct[1], mm(0.0011), mm(0.0008), 0, 0, Math.PI * 2);
    ctx.fill();
    blur(0);
  }

  // ---- Brows: a soft base, then hairs. Inner hairs stand up; outer hairs lie along the brow.
  // A feminine brow is only a little darker than the hair; a masculine one deeper.
  const browColor = linear(look.hairColor).map((v, i) => (fem ? v * 0.62 + [0.03, 0.018, 0.012][i] * 0.38 : v * 0.45 + [0.02, 0.012, 0.008][i] * 0.55)) as RGB;
  const { inner, peak, tail, radius } = plan.browPath;
  for (const s of [1, -1]) {
    const point = (t: number): [number, number] => {
      const u = 1 - t;
      return [u * u * inner[0] + 2 * u * t * peak[0] * 0.98 + t * t * tail[0], u * u * inner[1] + 2 * u * t * (peak[1] + 0.0008) + t * t * tail[1]];
    };
    // A feminine brow is slimmer and tapers harder to its tail.
    // Both start soft and round at the inner end rather than in a square cut.
    const thick = (t: number): number => radius * (fem ? 2.7 : 2.45) * (t < 0.22 ? 0.32 + 0.68 * Math.sin((t / 0.22) * Math.PI * 0.5) : 1.0 - Math.pow((t - 0.22) / 0.78, fem ? 1.5 : 1.6) * (fem ? 0.82 : 0.55));
    blur(fem ? 2.6 : 2.0);
    // The base is lighter at the inner end, where the hairs are sparse.
    const base = ctx.createLinearGradient(px(s * inner[0]), 0, px(s * tail[0]), 0);
    base.addColorStop(0, toward(browColor, fem ? 0.3 : 0.35));
    base.addColorStop(0.25, toward(browColor, fem ? 0.68 : 0.86));
    base.addColorStop(1, toward(browColor, fem ? 0.62 : 0.8));
    ctx.fillStyle = base;
    ctx.beginPath();
    for (let i = 0; i <= 24; i++) {
      const t = i / 24;
      const [x, y] = point(t);
      if (i === 0) ctx.moveTo(px(s * x), py(y + thick(t) / 2));
      else ctx.lineTo(px(s * x), py(y + thick(t) / 2));
    }
    for (let i = 24; i >= 0; i--) {
      const t = i / 24;
      const [x, y] = point(t);
      ctx.lineTo(px(s * x), py(y - thick(t) / 2));
    }
    ctx.fill();
    blur(0);
    ctx.lineCap = "round";
    const hairs = fem ? 190 : 200;
    for (let i = 0; i < hairs; i++) {
      const t = Math.pow(random(), 0.85) * 0.99;
      const [x, y] = point(t);
      const [x2, y2] = point(Math.min(1, t + 0.04));
      const along = Math.atan2(y2 - y, x2 - x);
      const angle = along + (fem ? 0.75 : 1.1) * Math.pow(1 - t, 2.4) + 0.1 + (random() - 0.5) * 0.3;
      const length = 0.0022 + random() * 0.0022;
      const across = (random() - 0.5) * thick(t) * 0.9;
      const fromX = x - Math.cos(angle) * length * 0.35, fromY = y + across - Math.sin(angle) * length * 0.35;
      ctx.strokeStyle = toward(browColor, 0.25 + random() * 0.3, 0.6 + random() * 0.3);
      ctx.lineWidth = mm(0.00018 + random() * 0.00014);
      ctx.beginPath();
      ctx.moveTo(px(s * fromX), py(fromY));
      ctx.quadraticCurveTo(
        px(s * (fromX + Math.cos(angle) * length * 0.55)),
        py(fromY + Math.sin(angle) * length * 0.55 + 0.0002),
        px(s * (fromX + Math.cos(angle - 0.15) * length)),
        py(fromY + Math.sin(angle - 0.15) * length),
      );
      ctx.stroke();
    }
  }

  // ---- Lips.
  // A masculine lip is close to the skin, only a little deeper and rosier.
  const natural: RGB = fem
    ? dark ? [skin[0] * 0.5, skin[1] * 0.3, skin[2] * 0.42] : [skin[0] * 0.74, skin[1] * 0.4, skin[2] * 0.42]
    : dark ? [skin[0] * 0.56, skin[1] * 0.38, skin[2] * 0.45] : [skin[0] * 0.74, skin[1] * 0.5, skin[2] * 0.5];
  const chosen = linear(look.lipColor);
  const tint = fem ? 0.3 + 0.65 * look.lipTint : 0.06 + 0.25 * look.lipTint;
  const lip = natural.map((v, i) => v + (chosen[i] * (dark ? 0.42 : 0.8) - v) * Math.min(1, tint * (dark ? 0.5 : 1.25))) as RGB;
  const cornerY = mouthY + rise * half * 0.5;
  const upH = (fem ? 0.0088 : 0.0094) * full;
  const lowH = (fem ? 0.0101 : 0.0092) * full;
  const peakX = 0.0047 * wide;
  const upperOutline = (): void => {
    ctx.moveTo(px(-half), py(cornerY));
    // Thin in the outer thirds, rising to two clear peaks over a dipped bow.
    ctx.bezierCurveTo(px(-half * 0.72), py(mouthY + upH * 0.22 + rise * half * 0.3), px(-half * 0.42), py(mouthY + upH * 0.62), px(-peakX), py(mouthY + upH));
    ctx.quadraticCurveTo(px(-peakX * 0.45), py(mouthY + upH * 0.98), px(0), py(mouthY + upH * 0.7));
    ctx.quadraticCurveTo(px(peakX * 0.45), py(mouthY + upH * 0.98), px(peakX), py(mouthY + upH));
    ctx.bezierCurveTo(px(half * 0.42), py(mouthY + upH * 0.62), px(half * 0.72), py(mouthY + upH * 0.22 + rise * half * 0.3), px(half), py(cornerY));
  };
  // The light rim of skin along the upper lip's edge.
  blur(1.8);
  ctx.strokeStyle = lift(dark ? 0.12 : !fem ? 0.2 : 0.22, 1.1);
  ctx.lineWidth = mm(0.0009);
  ctx.beginPath();
  upperOutline();
  ctx.stroke();
  blur(fem ? 1.1 : 1.6);
  // Upper lip: darker, since it faces down, and darkest toward the line between the lips.
  const upFill = ctx.createLinearGradient(0, py(mouthY + upH), 0, py(mouthY));
  upFill.addColorStop(0, toward(lip, fem ? 0.86 : 0.72, 0.86));
  upFill.addColorStop(0.45, toward(lip, fem ? 0.92 : 0.8, 0.7));
  upFill.addColorStop(0.75, toward(lip, 0.95, 0.66));
  upFill.addColorStop(1, toward(lip, 0.95, 0.72));
  ctx.fillStyle = upFill;
  ctx.beginPath();
  upperOutline();
  ctx.lineTo(px(half), py(cornerY));
  ctx.bezierCurveTo(px(half * 0.6), py(mouthY + 0.0002 + rise * half * 0.2), px(half * 0.25), py(mouthY - 0.0003), px(0), py(mouthY + 0.0001));
  ctx.bezierCurveTo(px(-half * 0.25), py(mouthY - 0.0003), px(-half * 0.6), py(mouthY + 0.0002 + rise * half * 0.2), px(-half), py(cornerY));
  ctx.fill();
  // Lower lip: fuller and lighter in the middle, fading softly at its lower edge.
  const lowFill = ctx.createLinearGradient(0, py(mouthY), 0, py(mouthY - lowH * 1.1));
  lowFill.addColorStop(0, toward(lip, 0.95, 0.45));
  lowFill.addColorStop(0.3, toward(lip, fem ? 0.92 : 0.78, 0.92));
  lowFill.addColorStop(0.5, toward(lip, fem ? 0.92 : 0.78, 1.0));
  lowFill.addColorStop(0.8, toward(lip, fem ? 0.88 : 0.72, 0.96));
  lowFill.addColorStop(1, toward(lip, fem ? 0.6 : 0.4, 0.88));
  ctx.fillStyle = lowFill;
  ctx.beginPath();
  ctx.moveTo(px(-half), py(cornerY));
  ctx.bezierCurveTo(px(-half * 0.6), py(mouthY + 0.0002 + rise * half * 0.2), px(-half * 0.25), py(mouthY - 0.0003), px(0), py(mouthY + 0.0001));
  ctx.bezierCurveTo(px(half * 0.25), py(mouthY - 0.0003), px(half * 0.6), py(mouthY + 0.0002 + rise * half * 0.2), px(half), py(cornerY));
  ctx.bezierCurveTo(px(half * 0.72), py(mouthY - lowH * 1.0), px(half * 0.3), py(mouthY - lowH * 1.2), px(0), py(mouthY - lowH * 1.18));
  ctx.bezierCurveTo(px(-half * 0.3), py(mouthY - lowH * 1.2), px(-half * 0.72), py(mouthY - lowH * 1.0), px(-half), py(cornerY));
  ctx.fill();
  blur(0);
  // Gloss: a soft sheen across the lower lip and a small one on each lobe of the upper.
  spot(0, mouthY - lowH * 0.5, half * 0.26, lowH * 0.17, mult(1.14, 1.12, 1.14, 0.3));
  spot(half * 0.1, mouthY - lowH * 0.47, half * 0.08, lowH * 0.07, mult(1.3, 1.28, 1.3, 0.3));
  // One faint highlight along the ridge of the bow, and a crisp darker vermilion edge under it.
  spot(0, mouthY + upH * 0.86, peakX * 1.3, upH * 0.1, mult(1.12, 1.1, 1.1, dark ? 0.35 : 0.45));
  blur(0.6);
  ctx.strokeStyle = toward(lip, 0.45, 0.8);
  ctx.lineWidth = mm(0.0005);
  ctx.beginPath();
  upperOutline();
  ctx.stroke();
  blur(0);
  // The line between the lips, and the soft shadow at each corner.
  // The line is a dark version of the lip, thickest at the centre dip, thinning into the corners.
  const line = toward(lip, 1, 0.22);
  // Seen from the front the upper lip overhangs the lower in the middle, under the bow, so the
  // line runs higher there than the cut between the lips; out toward the corners it follows the cut.
  const seenY = (x: number): number => {
    const t = Math.min(1, Math.abs(x) / half);
    return mouthY + 0.0036 * Math.exp(-((x / (half * 0.42)) ** 2)) + (cornerY - mouthY) * t * t;
  };
  const along = (from: number, to: number, lift: number): void => {
    for (let i = 0; i <= 40; i++) {
      const x = from + ((to - from) * i) / 40;
      if (i === 0) ctx.moveTo(px(x), py(seenY(x) + lift));
      else ctx.lineTo(px(x), py(seenY(x) + lift));
    }
  };
  ctx.lineCap = "round";
  ctx.lineJoin = "round";
  // A soft shadow over the underside of the upper lip, then the line itself.
  blur(2.4);
  ctx.strokeStyle = toward(lip, 0.5, 0.5);
  ctx.lineWidth = mm(0.0018);
  ctx.beginPath();
  along(-half * 0.85, half * 0.85, 0.0009);
  ctx.stroke();
  blur(1.0);
  ctx.strokeStyle = line;
  ctx.lineWidth = mm(0.0017);
  ctx.beginPath();
  along(-half * 0.9, half * 0.9, 0);
  ctx.stroke();
  // The top of the lower lip, where it turns in under the upper, in soft shade.
  blur(1.6);
  ctx.strokeStyle = toward(lip, 0.55, 0.62);
  ctx.lineWidth = mm(0.0016);
  ctx.beginPath();
  along(-half * 0.82, half * 0.82, -0.0012);
  ctx.stroke();
  blur(1.0);
  // Thinner as it dips down into each corner.
  ctx.lineWidth = mm(0.0008);
  for (const s of [1, -1]) {
    ctx.beginPath();
    ctx.moveTo(px(s * half * 0.88), py(seenY(half * 0.88) + 0.0002));
    ctx.quadraticCurveTo(px(s * half * 0.98), py(cornerY), px(s * half * 1.03), py(cornerY - 0.0009));
    ctx.stroke();
  }
  blur(0);
  // A soft shadowed dimple tucks each corner in.
  for (const s of [1, -1]) {
    spot(s * half * 0.97, cornerY - 0.0002, 0.0038, 0.003, mult(0.66, 0.56, 0.56, 0.55));
    spot(s * half * 0.98, cornerY, 0.0015, 0.0012, mult(0.5, 0.4, 0.4, 0.4));
  }

  return canvas;
}

/**
 * The upper lashes, drawn flat: along the lid from the inner corner (left) to the
 * outer (right), from the root (bottom) to the tips (top). The bottom band is the
 * solid line where the lashes grow; above it, hairs in small clumps, longest
 * toward the outer corner, so the strip reads as one dark, soft-edged fringe.
 */
export function paintLashes(seed: number, density: number, soft = false): HTMLCanvasElement | null {
  if (typeof document === "undefined") return null;
  const canvas = document.createElement("canvas");
  canvas.width = 512;
  canvas.height = 128;
  const ctx = canvas.getContext("2d");
  if (!ctx) return null;
  const w = canvas.width, h = canvas.height;
  const random = seeded(seed);
  ctx.clearRect(0, 0, w, h);
  // The root line: one solid dark mass hugging the lid, softening at its top edge.
  // A masculine line is near-black brown and thin, without long lashes.
  const ink = soft ? "26,17,13" : "12,9,8";
  const strength = soft ? 0.88 : 1;
  const root = ctx.createLinearGradient(0, h, 0, h * 0.3);
  root.addColorStop(0, `rgba(${ink},${strength})`);
  root.addColorStop(0.55, `rgba(${ink},${strength * 0.92})`);
  root.addColorStop(1, `rgba(${ink},0)`);
  ctx.fillStyle = root;
  // Thin at the inner corner, fullest in the outer third, and closing to a point at the outer corner.
  ctx.beginPath();
  ctx.moveTo(0, h);
  for (let i = 0; i <= 40; i++) {
    const u = i / 40;
    const thick = (soft ? 0.3 * Math.min(1, 0.3 + u * 1.6) : 0.74 * Math.min(1, 0.35 + u * 1.3)) * Math.min(1, (1 - u) / 0.12) ** 0.6;
    ctx.lineTo(u * w, h * (1 - thick));
  }
  ctx.lineTo(w, h);
  ctx.closePath();
  ctx.fill();
  ctx.lineCap = "round";
  // Short, dense hairs in soft clumps: they read as a fringe on the mass, not a comb.
  const count = soft ? 0 : Math.round(150 * density);
  for (let i = 0; i < count; i++) {
    const u = Math.min(0.995, Math.max(0.005, (i + random() * 0.9) / count));
    const clump = Math.round(u * 34) / 34;
    const x = (u * 0.6 + clump * 0.4) * w;
    const reach = (0.3 + 0.7 * Math.pow(Math.min(1, u * 1.25), 1.4)) * (1 - 0.6 * Math.max(0, (u - 0.85) / 0.15)) * (0.75 + random() * 0.25);
    const top = h * (0.7 - 0.62 * reach);
    const lean = (u - 0.3) * 18 + (random() - 0.5) * 6;
    ctx.strokeStyle = `rgba(${ink},${(0.7 + random() * 0.3) * strength})`;
    ctx.lineWidth = 5 + random() * 3;
    ctx.beginPath();
    ctx.moveTo(x, h * 0.85);
    ctx.quadraticCurveTo(x + lean * 0.2, (h * 0.85 + top) / 2, x + lean, top);
    ctx.stroke();
  }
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
  const pupil = 0.3;

  const body = ctx.createLinearGradient(0, 0, 0, h);
  body.addColorStop(0, "#050404");
  body.addColorStop(pupil - 0.012, "#050404");
  body.addColorStop(pupil + 0.03, css(pale));
  body.addColorStop(0.62, css(mid));
  body.addColorStop(0.8, css(deep));
  body.addColorStop(0.92, "#0c0907");
  body.addColorStop(1, "#060504");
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
