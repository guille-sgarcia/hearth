import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import { DEFAULT_RENDER, type RenderExtras, type RenderLook } from "../../sim/look/render";
import type { HeadPlan } from "./headplan";
import { skinTone } from "./materials";

/**
 * The painted layer of a face: brows drawn hair by hair, a lash line with
 * lashes, lids, lips with a bow and a highlight, blush, and the soft light and
 * shadow that give the sculpt its planes.
 *
 * The painting is a multiplier laid over the skin, looking straight at the
 * face: mid grey leaves skin as it is, darker shades it, lighter lifts it.
 * It is drawn from the same measurements as the sculpt, so it lines up.
 */

/** The face's broad roll from the light (see paintFace): reach as a share of the cheek's half-width, height over width, and how much darker at the edge. (Wider and lighter than it was, 1.15 / 0.11: it drew a darker plane down each side of a man's face from temple to jaw.) */
export const FACE_ROLL = { width: 1.45, tall: 1.55, depth: 0.08 };

/** The square of the face the painting covers, in the head's own metres. */
export const FACE_SPAN = 0.2;
export const FACE_LEFT = -0.1;
export const FACE_TOP = 0.17;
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

const smooth = (lo: number, hi: number, v: number): number => {
  const t = Math.min(1, Math.max(0, (v - lo) / (hi - lo)));
  return t * t * (3 - 2 * t);
};

/** Facial hair styles, painted on the skin (see beardCover and the beard in materials.ts). */
export type FacialHair = RenderLook["facialHair"];

/**
 * The colour and fullness of a look's facial hair: its own colour, or the hair's. (Drawn a little
 * lighter than the colour itself, as the scalp's short hair is: a beard is lit through, and at the
 * colour's own value a brown beard read black.)
 */
export function beardOf(look: Pick<RenderLook, "facialHair" | "beardColor" | "hairColor">): { color: THREE.Color; cover: number } {
  const color = new THREE.Color(look.beardColor || look.hairColor);
  const l = color.getHSL({ h: 0, s: 0, l: 0 }).l;
  color.multiplyScalar(1.6 - 0.6 * Math.min(1, Math.max(0, (l - 0.2) / 0.4)));
  // (Black hair is drawn a very dark warm brown: at black a beard was a flat cut-out.)
  const floor = new THREE.Color(0.03, 0.022, 0.018);
  color.setRGB(Math.max(color.r, floor.r), Math.max(color.g, floor.g), Math.max(color.b, floor.b));
  return { color, cover: look.facialHair === "stubble" ? 0.6 : 1 };
}

/**
 * How fully a painted beard of `style` covers the skin at a point of the head (head space), 0 to 1,
 * soft at its edges. The regions are worked out from the head's plan (mouth, nose, chin, jaw, ear),
 * so they stay on the face whatever its sliders make of it.
 */
export function beardCover(style: FacialHair, plan: HeadPlan, hx: number, hy: number, hz: number): number {
  if (style === "none") return 0;
  const ax = Math.abs(hx);
  const { mouth, nose, eye, chinY } = plan;
  const ear = plan.ear ?? { c: [plan.sides.cheek * 1.12, eye.y - 0.02, -0.022], r: [0.012, 0.025, 0.014] };
  const earFront = ear.c[2] + ear.r[2] * 0.7;
  const feather = 0.0022;
  // How far forward of the ear, 0 at the ear's front to 1 at the lips.
  const fwd = Math.min(1, Math.max(0, (hz - earFront) / Math.max(0.02, mouth.z - earFront)));
  // The face in front of the eyes (the upper lip, the chin), whatever the lips' fullness.
  const before = smooth(eye.z - 0.004, eye.z + 0.006, hz);
  // The lips are never covered: their outline as sculpted, with a little skin kept round it.
  const { outline } = mouth;
  const at = (arr: number[]): number => {
    const u = Math.min(1, Math.max(0, (hx + outline.half) / (2 * outline.half))) * (arr.length - 1);
    const i = Math.min(arr.length - 2, Math.floor(u));
    return arr[i] + (arr[i + 1] - arr[i]) * (u - i);
  };
  const lipTop = at(outline.top), lipLow = at(outline.bottom);
  const centreTop = outline.top[(outline.top.length - 1) >> 1], centreLow = outline.bottom[(outline.bottom.length - 1) >> 1];
  const lips =
    (1 - smooth(outline.half, outline.half + 0.0025, ax)) * before *
    smooth(lipLow - 0.0022, lipLow - 0.0008, hy) * (1 - smooth(lipTop + 0.0006, lipTop + 0.0018, hy));
  const bare = 1 - lips;
  // Never behind the front of the ear.
  const front = smooth(earFront - 0.004, earFront + 0.002, hz);
  const moustacheTop = Math.max(nose.y - 0.01, centreTop + 0.0085);
  // The moustache: from under the nose to the upper lip, a little past the corners of the mouth,
  // its lower edge following the lip.
  const moustache =
    (1 - smooth(outline.half * 1.02, outline.half * 1.22, ax)) * before *
    smooth(Math.min(lipTop, centreTop) - 0.001, Math.min(lipTop, centreTop) + 0.0012, hy + 0.005 * smooth(outline.half * 0.8, outline.half * 1.2, ax)) *
    // (Up to under the nose, but never less than a finger's width deep: a long nose hangs its tip
    // down nearly to the lip, and under it the skin over the lip still grows hair. Never on the nose.)
    (1 - smooth(moustacheTop - 0.0015, moustacheTop + 0.0015, hy + 0.005 * smooth(0.004, 0.02, ax))) *
    (1 - smooth(mouth.z + 0.006, mouth.z + 0.012, hz));
  // The chin: from under the lower lip round to a little under the chin, rounded at its foot.
  const chinHalf = outline.half * (0.95 - 0.35 * smooth(centreLow - 0.012, chinY - 0.004, hy));
  const chin =
    (1 - smooth(chinHalf - 0.002, chinHalf + 0.002, ax)) *
    (1 - smooth(centreLow - 0.0035, centreLow - 0.0012, hy)) *
    smooth(chinY - 0.014, chinY - 0.008, hy) * smooth(0.02, 0.035, hz);
  // The whole beard: below a cheek line that runs from the sideburn down to the corner of the mouth,
  // above a neck line from under the jaw's angle to a little under the chin.
  const cheekTop = eye.y - 0.012 - (eye.y - 0.012 - (mouth.y + 0.013)) * smooth(0.12, 0.8, fwd);
  const cheek = 1 - smooth(cheekTop - feather, cheekTop + feather, hy);
  const back = Math.min(1, Math.max(0, (hz - earFront) / 0.02));
  const lobe = ear.c[1] - ear.r[1] - 0.012;
  const neckLow = lobe + (chinY - 0.026 - lobe) * back;
  const neck = smooth(neckLow - feather, neckLow + feather, hy);
  // The edge of the jaw, from under the ear's lobe to the bottom of the chin.
  const jawEdge = ear.c[1] - ear.r[1] - 0.004 + (chinY - (ear.c[1] - ear.r[1] - 0.004)) * smooth(0, 0.85, fwd);
  switch (style) {
    case "stubble":
    case "full":
      return Math.max(moustache, cheek * neck * front) * bare;
    case "short": {
      // Kept close: its neck line a little higher and its cheek line a little lower.
      const neckShort = smooth(neckLow + 0.01 - feather, neckLow + 0.01 + feather, hy);
      const cheekShort = 1 - smooth(cheekTop - 0.004 - feather, cheekTop - 0.004 + feather, hy);
      return Math.max(moustache, cheekShort * neckShort * front) * bare;
    }
    case "moustache":
      return moustache * bare;
    case "goatee":
      return Math.max(moustache, chin) * bare;
    case "strap": {
      // A band about a finger wide along the edge of the jaw, from the sideburns round the chin.
      const band = (1 - smooth(jawEdge + 0.009, jawEdge + 0.014, hy)) * smooth(jawEdge - 0.016, jawEdge - 0.011, hy);
      const sideburn = 1 - smooth(0.1, 0.2, fwd);
      return cheek * front * Math.max(band * neck, sideburn * smooth(jawEdge - 0.008, jawEdge - 0.002, hy)) * bare;
    }
    case "sideburns":
      // Down in front of the ear to about the middle of the ear.
      return (
        front *
        (1 - smooth(earFront + 0.012, earFront + 0.018, hz)) *
        smooth(ear.c[1] - ear.r[1] * 0.3 - feather, ear.c[1] - ear.r[1] * 0.3 + feather, hy) *
        (1 - smooth(eye.y - 0.014, eye.y - 0.008, hy))
      );
  }
}

/**
 * A face's painting: `base` multiplies the skin (mid grey leaves it alone); `over`, when the look
 * wears makeup in colours of its own (eyeshadow, liner styles and colours, a blush colour, brow
 * colour, face art), is laid over the skin with its alpha, so a blue liner is blue on any skin.
 */
export type FacePainting = { base: HTMLCanvasElement; over: HTMLCanvasElement | null };

/**
 * `lidEdge`, when given, is the sculpted edge of the upper lid (see lidLine): the
 * height of the lid at a point along the opening, so the liner sits on it exactly.
 */
export function paintFace(input: Appearance & Partial<RenderExtras>, plan: HeadPlan, lidEdge?: (lx: number) => number, lowEdge?: (lx: number) => number): FacePainting | null {
  if (typeof document === "undefined") return null;
  const look: RenderLook = { ...DEFAULT_RENDER, ...input };
  const canvas = document.createElement("canvas");
  canvas.width = SIZE;
  canvas.height = SIZE;
  const baseCtx = canvas.getContext("2d");
  if (!baseCtx) return null;
  // Everything below draws on `ctx`: the multiplier, or (inside onOver) the makeup laid over it.
  let ctx: CanvasRenderingContext2D = baseCtx;
  let over: HTMLCanvasElement | null = null;
  let overCtx: CanvasRenderingContext2D | null = null;
  /** Draw on the over-canvas: paint in its own colour, laid over the skin (see FacePainting). */
  const onOver = (draw: () => void): void => {
    if (!overCtx) {
      over = document.createElement("canvas");
      over.width = SIZE;
      over.height = SIZE;
      overCtx = over.getContext("2d");
      if (!overCtx) return;
    }
    const kept = ctx;
    ctx = overCtx;
    try {
      draw();
    } finally {
      ctx.filter = "none";
      ctx = kept;
    }
  };
  /** A paint in its own colour (given linear), for the over-canvas. */
  const ink = (color: RGB, alpha = 1, darken = 1): string => {
    const c = new THREE.Color(color[0] * darken, color[1] * darken, color[2] * darken).convertLinearToSRGB();
    const byte = (v: number): number => Math.round(Math.max(0, Math.min(1, v)) * 255);
    return `rgba(${byte(c.r)},${byte(c.g)},${byte(c.b)},${alpha})`;
  };

  const scale = SIZE / FACE_SPAN;
  const px = (x: number): number => (x - FACE_LEFT) * scale;
  const py = (y: number): number => (FACE_TOP - y) * scale;
  const mm = (metres: number): number => metres * scale;

  const tone = skinTone(look.skin);
  const skin: RGB = [tone.r, tone.g, tone.b];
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
  const { y: mouthY } = plan.mouth;
  const dark = skin[0] + skin[1] + skin[2] < 0.5;
  // 0 on fair skin, 1 on deep: shading round the eyes is a multiply, and on deeper skin the same
  // multiply reads as a dark ring, so there it is laid on more lightly.
  const depth = Math.min(1, Math.max(0, (0.45 - (skin[0] + skin[1] + skin[2]) / 3) / 0.33));
  // (Not taken away entirely: with almost none of the socket's shade left, the eyes of mid and deep
  // faces sat in a pale ring, like glasses, against the shaded cheeks and temples.)
  const ring = 1 - 0.6 * depth;
  // 1 on the fairest skin, 0 from mid tones down: on fair skin the same light and shade read twice
  // as hard (a floodlit centre from nose to chin against grey sides), so there both are halved.
  const pale = Math.min(1, Math.max(0, ((skin[0] + skin[1] + skin[2]) / 3 - 0.45) / 0.2));
  // (Only a little now: halved, fair faces lost their modelling and read as a flat pale mask.)
  const soft = fem ? 1 - 0.15 * pale : 1;
  const random = seeded(Math.round(eyeX * 1e6) + look.hairColor.charCodeAt(1) + look.skin.charCodeAt(2) * 7);
  // The v1 liner amount; with no liner (linerStyle "none") the lash line is only the lashes' shadow.
  const linerAmount = look.linerStyle === "none" ? 0 : look.liner;
  const linerInk = look.linerColor ? linear(look.linerColor) : null;
  // A liner style other than today's, or a liner colour, is drawn over the skin in its colour.
  const linerOver = look.linerStyle !== "none" && (linerInk !== null || look.linerStyle !== "classic");
  const linerTone: RGB = linerInk ?? linear(fem ? "#1e120c" : "#2e1e15");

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
  // A masculine face is wider: its sides, and the shading that turns them, sit further out.
  const fw = fem ? 1 : 1.06;
  // The shading of the face's sides follows its measured outline (plan.sides), so it stays on the
  // cheek and the jaw whatever the jaw and cheek sliders make of them.
  const cheekX = plan.sides.cheek, jawX = plan.sides.jaw;
  for (const s of [1, -1]) {
    // Cheeks and the apples of the cheeks.
    // A man's cheek is rosy rather than orange: a little red, with the blue kept.
    spot(s * 0.037, eyeY - 0.03, 0.026, 0.02, fem ? warm(0.65) : mult(1.07, 0.97, 1.0, 0.6));
    // Temples and the side of the forehead: a warm, slightly darker band.
    spot(s * 0.056 * fw, eyeY + 0.016, 0.013, 0.026, shade(0.6, 0.85));
    // Under the eye: thin skin over the socket rim.
    spot(s * (eyeX - 0.001), openY - 0.0115, 0.013, 0.0045, cool(0.1), s * 0.12);
    spot(s * (eyeX - 0.01), openY - 0.0095, 0.006, 0.0035, shade(0.1, 0.92), s * 0.5);
    // Then lifted again, as a concealer would: the references' under-eyes are clear and bright,
    // and the cheek's warmth must not gather there into a dark ring.
    // (Lighter on deeper skin, and less now the under-eye is flat: a strong lift ringed mid and
    // deep eyes with a pale band.)
    // (Less on a man: with his lower lid raised, the lift ringed the eye with a pale band at game distance.)
    // (None on a man and less on a woman: at game distance any lift under the eye joined the lit
    // upper lid into a pale ring round the eye, like a pair of glasses.)
    if (fem) spot(s * (eyeX + 0.001), openY - 0.0105, 0.015, 0.0065, lift((0.4 - 0.2 * depth) * 0.5, 1.08), s * 0.1);
    if (fem) {
      // The jaw below the cheek: cooler, and a soft shadow under the cheekbone.
      spot(s * jawX * 0.92, mouthY + 0.002, 0.012, 0.02, cool(0.15), s * -0.25);
      // A soft warm hollow under the cheekbone, running down and in toward the mouth.
      spot(s * cheekX * 0.82, noseY - 0.004, 0.013, 0.017, shade(0.12, 0.9), s * -0.45);
    } else {
      // On a man the cheek is lit evenly; the only hollow is a soft diagonal from in front of
      // the lobe of the ear down toward the corner of the mouth, low in contrast and feathered wide.
      // A man's face is modelled softly: warm shade under the cheekbone that runs down into the
      // side of the face, never a band; the plane of the cheek above it stays lit.
      // (Its broad side shade is laid at the end, in one multiply pass.)
    }
    // The sides of the face turn from the light: a broad soft warm shade down from the temple past the cheek.
    spot(s * 0.056 * fw, eyeY + 0.02, 0.012, 0.022, shade(0.35, 0.9));
    // The whole outer band of the face, temple to jaw, rolls away from the light, so the
    // face reads as a rounded form lit from the front and not a flat mask. A man's face is
    // flat planes lit evenly, turning only near its edge.
    // (The broad roll of the face's sides is one radial falloff, laid at the end.)

    // The jaw line, from under the ear toward the chin, in soft shade.
    if (fem) spot(s * jawX * 0.95, mouthY - 0.019, 0.018, 0.01, shade(0.4 * soft, 0.88), s * 0.5);
    else {
      // A man's jaw: a firm dark band under its edge, from below the ear to the chin, and soft
      // vertical shade either side of the flat front of the chin.
      spot(s * jawX * 0.85, mouthY - 0.036, 0.03, 0.01, shade(0.25, 0.88), s * 0.5);
    }
  }
  spot(0, nose.y + 0.001, 0.009, 0.008, warm(0.55));
  spot(0, mouthY - 0.027, 0.013, 0.008, warm(0.35));
  if (!fem) {
    // Where a beard would grow, even shaved, skin is a little grey-blue.
    const beard = cool(0.08);
    spot(0, mouthY + 0.011, 0.02, 0.007, beard);
    spot(0, mouthY - 0.03, 0.026, 0.016, beard);
    // (Not beside the mouth: there it added to the box round the muzzle.)
    // Under the chin and the jaw the face turns down, away from the light.
    spot(0, mouthY - 0.05, 0.034, 0.008, shade(0.75, 0.8));
  }

  // ---- Planes. Light on the brow, the bridge and tip of the nose, the tops of the
  // cheekbones, the bow of the lip, and the chin; shadow beside the nose, in the
  // corners of the eyes, under the nose, the lower lip, and the cheekbones.
  spot(0, eyeY + 0.04, 0.03, 0.026, lift(0.75 * soft, 1.1));
  for (const s of [1, -1]) {
    spot(s * 0.029, eyeY + 0.025, 0.017, 0.0055, lift(0.45 * (1 - 0.5 * depth), 1.07), s * -0.05);
    // The top of the cheekbone: a round soft light on a woman, a long one along the bone on a man.
    if (fem) spot(s * 0.035, eyeY - 0.021, 0.017, 0.009, lift(dark ? 0.6 : 0.9, 1.13), s * 0.25);
    else spot(s * 0.04, eyeY - 0.022, 0.02, 0.014, lift(dark ? 0.35 : 0.5, 1.07), s * 0.2);
    // Beside the bridge of the nose, into the inner corner of the eye.
    spot(s * 0.0105, eyeY - 0.006, 0.0065, 0.016, shade(0.2, 0.93));
    spot(s * (eyeX - a * 1.02), openY + 0.0035, 0.0055, 0.0075, shade(0.6 * ring, 0.84));
    // The socket above the lid, under the brow's inner end, and the soft hollow
    // of the orbit round the whole eye that sets it into the head.
    spot(s * (eyeX - 0.006), openY + 0.0115, 0.0115, 0.0045, shade(0.45 * ring, 0.88), s * 0.2);
    spot(s * (eyeX + 0.001), openY + 0.0088, 0.0175, 0.0072, shade(0.75 * ring, 0.8), s * -0.08);
    spot(s * (eyeX + 0.01), openY + 0.0015, 0.007, 0.009, shade(0.3 * ring, 0.88));
    // One broad soft shade over the whole eye, lid and socket, so at game distance the eye reads as
    // a soft dark almond set into the face (as the references' do), not a pale band with a rim.
    spot(s * (eyeX + 0.002), openY + 0.004, 0.021, 0.012, shade((fem ? 0.4 : 0.42) * ring, 0.86), s * -0.05);
    // Round the wings of the nose.
    spot(s * (fem ? 0.0112 : 0.0158) * nose.wide, nose.y + 0.0016, fem ? 0.0032 : 0.0038, fem ? 0.0052 : 0.006, fem ? shade(0.3, 0.9) : shade(0.25, 0.9), s * 0.4);
    // The fold from the nose toward the corner of the mouth, barely there.
    spot(s * 0.019, mouthY + 0.0115, 0.0032, 0.0105, shade(0.3, 0.9), s * 0.45);
  }
  // The bridge is barely drawn from the front: only a soft shade either side of it.
  // On a man the sides of the bridge are a plane in soft shade from the inner brow down to the
  // wing, and its ridge a soft light, so the nose rises out of the face from between the eyes.
  for (const s of [1, -1]) spot(s * (fem ? 0.011 : 0.0098), (eyeY + nose.y) / 2 + (fem ? 0 : 0.002), fem ? 0.007 : 0.0055, (eyeY - nose.y) / (fem ? 2.2 : 1.8), shade(fem ? 0.1 : 0.7, fem ? 0.96 : 0.86), s * (fem ? 0 : 0.1));
  // (A soft light down the ridge of a woman's nose too, as the references keep: shaded, the bridge
  // sank into the face.)
  if (fem) spot(0, (eyeY + nose.y) / 2 + 0.002, 0.0035, (eyeY - nose.y) / 2.4, lift(dark ? 0.4 : 0.5, 1.08));
  else spot(0, (eyeY + nose.y) / 2 + 0.002, 0.0032, (eyeY - nose.y) / 2.2, lift(dark ? 0.45 : 0.7, 1.12));
  spot(0, nose.y + 0.004, fem ? 0.0034 : 0.0045, fem ? 0.0028 : 0.0036, lift(fem ? 0.6 * soft : 0.8, fem ? 1.14 : 1.26));
  if (!fem) spot(0.0006, nose.y + 0.0052, 0.0022, 0.0017, lift(0.9, 1.3));
  spot(0, nose.y - 0.0098, 0.0085, 0.003, shade(fem ? 0.35 : 0.55, 0.87));
  if (!fem) {
    // A man's nose: soft shade under the tip and in the crescent of each nostril, so the tip and
    // the wings stand out as round forms; the outer face rolls away from the light into warm shade.
    spot(0, nose.y - 0.0012, 0.0085, 0.0022, shade(0.6, 0.7));
    for (const s of [1, -1]) {
      spot(s * 0.0066 * nose.wide, nose.y - 0.0004, 0.0036, 0.0016, shade(0.6, 0.6), s * 0.3);
      // The crease round the back of each wing, curving from its top down to the cheek.
      blur(1.6);
      // (Faint: on the airbrushed face the sculpt no longer shades the wing, and a strong line read
      // as a drawn ring beside the nose.)
      ctx.strokeStyle = shade(0.2, 0.75);
      ctx.lineWidth = mm(0.0011);
      ctx.beginPath();
      const wx = px(s * 0.0146 * nose.wide), wy = py(nose.y + 0.003), wr = mm(0.0056);
      for (let i = 0; i <= 16; i++) {
        const t = -1.25 + (2.2 * i) / 16;
        const x = wx + s * Math.cos(t) * wr, y = wy - Math.sin(t) * wr * 1.05;
        if (i === 0) ctx.moveTo(x, y);
        else ctx.lineTo(x, y);
      }
      ctx.stroke();
      blur(0);
    }
  }
  // The skin between nose and lip faces the sky and would read as a pale band; keep it in the nose's shade.
  spot(0, (nose.y + mouthY) / 2 + 0.0005, 0.0105, (nose.y - mouthY) / 2.4, shade(dark ? 0.5 : 0.35, 0.9));
  if (!fem) {
    // The philtrum: a shaded groove from under the nose to the bow, between two faint lit ridges.
    spot(0, (nose.y + mouthY) / 2 + 0.001, 0.0022, (nose.y - mouthY) / 2.8, shade(0.55, 0.88));
    for (const s of [1, -1]) spot(s * 0.0042, (nose.y + mouthY) / 2 + 0.0005, 0.0013, (nose.y - mouthY) / 2.8, lift(0.5, 1.1), s * -0.12);
  }
  spot(0, plan.mouth.outline.bottom[(plan.mouth.outline.bottom.length - 1) / 2] - 0.002, 0.0115, 0.0055, shade(0.45, 0.88));
  // The front of the chin catches the light: a small round light on a woman, a broad flat one on a man.
  if (fem) {
    spot(0, mouthY - 0.024, 0.011, 0.0075, lift(dark ? 0.2 : 0.35 * soft, 1.08));
    // A faint warm flush across the cheeks and over the bridge of the nose, so on fair skin the
    // middle of the face is not the palest part of it.
    // (On every tone, more on fair skin: without it the faces read flat beige, and fair ones white,
    // at game distance; the references carry a soft warmth over the cheeks and the nose.)
    for (const s of [1, -1]) spot(s * 0.03, eyeY - 0.024, 0.024, 0.016, warm(0.3 + 0.4 * pale), s * 0.2);
    spot(0, nose.y + 0.012, 0.02, 0.008, warm(0.2 + 0.3 * pale));
    spot(0, nose.y + 0.002, 0.007, 0.006, warm(0.25 + 0.2 * pale));
    // A rosy flush on the apples of the cheeks and the tip of the nose that reads at game distance
    // (face_ref_f's), stronger on fair skin, where the same red shows least.
    for (const s of [1, -1]) spot(s * 0.033, eyeY - 0.028, 0.02, 0.014, mult(1.12, 0.9, 0.92, 0.45 + 0.35 * pale - 0.15 * depth), s * 0.2);
    spot(0, nose.y + 0.003, 0.0075, 0.0055, mult(1.1, 0.9, 0.92, 0.4 + 0.3 * pale));
  }
  else spot(0, mouthY - 0.032, 0.014, 0.01, lift(dark ? 0.25 : 0.3, 1.06));

  if (!fem) {
    // A man's face has a little blood colour too: a soft warm flush over the cheeks and the tip of the
    // nose, strongest on fair skin, which otherwise read ivory-grey at game distance.
    for (const s of [1, -1]) spot(s * 0.034, eyeY - 0.03, 0.024, 0.018, mult(1.09, 0.93, 0.92, 0.25 + 0.45 * pale - 0.15 * depth), s * 0.2);
    spot(0, nose.y + 0.003, 0.008, 0.006, mult(1.08, 0.93, 0.93, 0.3 + 0.3 * pale));
  }
  // (No separate light over the middle of a man's face: with the shade down each side it framed a lit
  // muzzle, a box from the wings of the nose to the chin. The face's roll is one radial falloff now.)

  // On the deepest skin the light planes need help to read at all: warm lights on the brow, the
  // tops of the cheekbones, the bridge and tip of the nose and the chin, as the references keep.
  if (depth > 0.5) {
    const k = (depth - 0.5) / 0.5;
    const glow = (amount: number, by: number): string => mult(by * 1.03, by, by * 0.94, amount * k);
    // (Stronger, with a warm red-brown over the cheeks: at 1.2-1.35 the deepest face still read as a
    // flat brown mask at game distance.)
    spot(0, eyeY + 0.035, 0.03, 0.022, glow(1, 1.38));
    for (const s of [1, -1]) {
      spot(s * 0.034, eyeY - 0.02, 0.022, 0.013, glow(1, 1.5), s * 0.25);
      spot(s * 0.033, eyeY - 0.03, 0.024, 0.017, mult(1.14, 0.94, 0.9, 0.6 * k), s * 0.2);
    }
    spot(0, (eyeY + nose.y) / 2 + 0.002, 0.0042, (eyeY - nose.y) / 2.3, glow(0.9, 1.38));
    spot(0, nose.y + 0.004, 0.005, 0.0035, glow(0.9, 1.4));
    spot(0, mouthY - 0.027, 0.012, 0.008, glow(0.8, 1.32));
    // ...and the sides of the face turn away into a deeper shade, so the lit planes stand out.
    for (const s of [1, -1]) spot(s * cheekX * 1.15, (eyeY + mouthY) / 2, 0.02, 0.06, mult(0.86, 0.8, 0.78, 0.7 * k));
  }

  // A broad, low warmth over the middle of the face (cheeks, nose, round the mouth), with the
  // temples and the jaw a touch cooler and deeper, as the references' even, warm skin has: without
  // it fair faces read pale and cool with a light centre at game distance.
  for (const s of [1, -1]) {
    spot(s * 0.028, (eyeY + mouthY) / 2 - 0.004, 0.03, 0.03, mult(1.08, 0.93, 0.91, 0.4 + 0.5 * pale), s * 0.1);
    spot(s * 0.055 * fw, eyeY + 0.01, 0.014, 0.03, shade(0.25, 0.92));
  }
  spot(0, mouthY - 0.002, 0.018, 0.012, mult(1.04, 0.96, 0.95, 0.3 + 0.3 * pale));
  if (pale > 0) spot(0, (eyeY + mouthY) / 2, 0.024, 0.045, mult(0.96, 0.93, 0.92, 0.7 * pale));

  // ---- Blush.
  if (look.blush > 0.02 && look.blushColor) {
    // A chosen blush colour is laid over the skin in that colour.
    const tone = linear(look.blushColor);
    onOver(() => {
      for (const s of [1, -1]) spot(s * 0.036, eyeY - 0.026, 0.022, 0.016, ink(tone, 0.12 + look.blush * 0.42), s * 0.25);
      spot(0, nose.y + 0.002, 0.007, 0.005, ink(tone, look.blush * 0.18));
    });
  } else if (look.blush > 0.02) {
    for (const s of [1, -1]) spot(s * 0.036, eyeY - 0.026, 0.021, 0.015, mult(1.1, 0.8, 0.8, (fem ? 0.22 : 0.08) + look.blush * 0.5), s * 0.25);
    spot(0, nose.y + 0.002, 0.007, 0.005, mult(1.06, 0.84, 0.86, look.blush * 0.3));
  }

  // ---- Contour: shade sculpted under the cheekbones, at the temples, down the sides of the nose and
  // under the jaw, with a light on the tops of the cheekbones and down the bridge.
  if (look.contour > 0.01) {
    const k = look.contour;
    const sculpt = (amount: number): string => (dark ? mult(0.84, 0.76, 0.72, amount) : mult(0.86, 0.78, 0.74, amount));
    for (const s of [1, -1]) {
      spot(s * cheekX * 0.8, noseY - 0.006, 0.02, 0.006, sculpt(0.75 * k), s * -0.45);
      spot(s * 0.055 * fw, eyeY + 0.03, 0.012, 0.02, sculpt(0.5 * k));
      spot(s * 0.0105, (eyeY + nose.y) / 2, 0.0035, (eyeY - nose.y) / 2.4, sculpt(0.45 * k));
      spot(s * jawX * 0.9, mouthY - 0.03, 0.022, 0.008, sculpt(0.5 * k), s * 0.45);
      spot(s * 0.036, eyeY - 0.018, 0.016, 0.006, lift(0.6 * k, 1.12), s * 0.3);
    }
    spot(0, (eyeY + nose.y) / 2 + 0.002, 0.0032, (eyeY - nose.y) / 2.3, lift(0.6 * k, 1.12));
  }

  // (No painted nostrils: the MakeHuman nose has its own, and dots painted on the front of the
  // tip read as freckles or a snout.)

  // ---- Eyes.
  const liner = fem ? 0.55 + 0.45 * linerAmount : 0.4 + 0.3 * linerAmount;
  for (const s of [1, -1]) {
    const cos = Math.cos(tilt), sin = Math.sin(tilt);
    // A point of the eye given outward from its centre and up, turned by the eye's tilt.
    const at = (lx: number, ly: number): [number, number] => [px(s * (eyeX + lx * cos - ly * sin)), py(openY + lx * sin + ly * cos)];
    const arc = (lx: number): number => Math.sqrt(Math.max(0, 1 - (lx / (a * 1.18)) ** 2));
    const upper = (lx: number): number => -upOff + upR * arc(lx);
    // The lower lid's margin as sculpted, where it is known.
    const lower = (lx: number): number => (lowEdge ? (lowEdge(lx) - openY - lx * Math.sin(tilt)) / Math.cos(tilt) : lowOff - lowR * arc(lx));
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
    // (`join` carries on the path, for the second side of a shape; without it a trace starts afresh.)
    const trace = (fn: (u: number) => [number, number], from = 0, to = 1, join = false): void => {
      for (let i = 0; i <= steps; i++) {
        const u = from + ((to - from) * i) / steps;
        const [x, y] = fn(u);
        if (i === 0 && !join) ctx.moveTo(x, y);
        else ctx.lineTo(x, y);
      }
    };
    const lxAt = (u: number): number => -edge + 2 * edge * u;

    // The lid from lashes to fold: a soft warm shadow, deepest at the outer corner.
    blur(5);
    // (Less red than it was: on mid tones a rosy-brown lid read as a peach band over the eye.)
    const lidTone = fem ? mult(0.78, 0.68, 0.68, (0.55 + 0.3 * linerAmount) * ring) : mult(0.78, 0.7, 0.67, 0.3 * ring);
    ctx.fillStyle = lidTone;
    ctx.beginPath();
    trace((u) => at(lxAt(u), rim(lxAt(u))));
    trace((u) => at(lxAt(1 - u) * 1.06, rim(lxAt(1 - u)) + 0.0052 + 0.0014 * (1 - u)));
    ctx.fill();
    spot(s * (eyeX + a * 0.85), openY + upR * 0.25, 0.007, 0.0045, mult(0.74, 0.62, 0.6, fem ? 0.25 + 0.3 * linerAmount : 0.2), s * 0.3);
    blur(0);

    // Eyeshadow, in its own colour over the skin: over the lid from the lashes up into the socket.
    // (Up into the socket, where it shows: open, the lid itself rolls up under the fold, and its
    // painting fades as it does; see lidFade in build.ts.)
    if (look.shadowStyle !== "none" && look.shadowAmount > 0.01) {
      const tone = linear(look.shadowColor);
      const k = look.shadowAmount;
      const lid = (from: number, to: number, out = 1.06): void => {
        ctx.beginPath();
        trace((u) => at(lxAt(u), rim(lxAt(u)) + from));
        // (Its upper edge comes down to the corners, so it ends round, not in a square cut.)
        trace((u) => at(lxAt(1 - u) * out, rim(lxAt(1 - u)) + from + (to - from) * Math.pow(Math.sin(Math.PI * (0.06 + 0.88 * u)), 0.55) + 0.0012 * Math.sin(Math.PI * u)), 0, 1, true);
        ctx.closePath();
      };
      const across = (inner: number, mid: number, outer: number): CanvasGradient => {
        const g = ctx.createLinearGradient(...at(-edge, 0), ...at(edge * 1.1, 0));
        g.addColorStop(0, ink(tone, inner * k));
        g.addColorStop(0.5, ink(tone, mid * k));
        g.addColorStop(1, ink(tone, outer * k));
        return g;
      };
      onOver(() => {
        switch (look.shadowStyle) {
          case "wash":
            blur(5);
            ctx.fillStyle = across(0.55, 0.7, 0.75);
            lid(-0.0004, 0.0105, 1.1);
            ctx.fill();
            break;
          case "crease":
            blur(4);
            ctx.strokeStyle = across(0.25, 0.8, 0.95);
            ctx.lineWidth = mm(0.0032);
            ctx.beginPath();
            trace((u) => {
              const lx = -edge * 0.6 + 1.6 * edge * u;
              return at(lx, rim(lx) + 0.0074 + 0.0012 * Math.sin(Math.PI * u));
            });
            ctx.stroke();
            break;
          case "halo":
            blur(5);
            ctx.fillStyle = across(0.85, 0.15, 0.9);
            lid(-0.0004, 0.0105, 1.1);
            ctx.fill();
            break;
          case "smoky": {
            blur(6);
            ctx.fillStyle = across(0.5, 0.75, 0.92);
            lid(-0.0004, 0.0122, 1.16);
            ctx.fill();
            // ...smudged under the lower lashes too.
            blur(4);
            ctx.strokeStyle = across(0, 0.35, 0.6);
            ctx.lineWidth = mm(0.0026);
            ctx.beginPath();
            trace((u) => {
              const lx = -a * 0.5 + (Math.min(a, edge) + a * 0.5) * u;
              return at(lx, lower(lx) - 0.0016);
            });
            ctx.stroke();
            break;
          }
          case "cut":
            // A clean lid under a sharp line of colour along the crease.
            blur(1.6);
            ctx.fillStyle = across(0.35, 0.45, 0.5);
            lid(-0.0004, 0.0066);
            ctx.fill();
            ctx.strokeStyle = across(0.4, 0.9, 0.95);
            ctx.lineWidth = mm(0.0016);
            ctx.beginPath();
            trace((u) => {
              const lx = -edge * 0.75 + 1.85 * edge * u;
              return at(lx, rim(lx) + 0.0076 + 0.0014 * Math.sin(Math.PI * u));
            });
            ctx.stroke();
            break;
        }
        blur(0);
      });
    }

    // The fold of the lid, a soft line above the lashes.
    // On a masculine face the sculpted fold, close under the heavy brow, is enough.
    // On a masculine face the sculpted fold, close under the heavy brow, is enough:
    // there it is only a broad warm shadow, never a second line.
    blur(fem ? 1.8 : 2.4);
    // (Fainter: over a closed lid it stayed behind as a drawn arc above the lashes.)
    ctx.strokeStyle = fem ? mult(0.62, 0.5, 0.48, 0.45) : mult(0.66, 0.52, 0.48, 0.35);
    ctx.lineWidth = mm(fem ? 0.0008 : 0.0011);
    ctx.beginPath();
    trace((u) => {
      const lx = -edge * 0.7 + 1.45 * edge * u;
      return at(lx, rim(lx) + (fem ? 0.0036 : 0.0042) + 0.0007 * Math.sin(Math.PI * u));
    });
    ctx.stroke();
    blur(0);
    // The socket between the fold and the brow: a soft warm hollow.
    blur(6);
    // (Lighter, a man's most: closed, the lid came down under a socket darker than itself.)
    ctx.fillStyle = fem ? mult(0.86, 0.76, 0.74, 0.42 * ring) : mult(0.84, 0.74, 0.7, 0.28 * ring);
    ctx.beginPath();
    trace((u) => at(lxAt(u) * 1.05, rim(lxAt(u)) + 0.0044));
    trace((u) => at(lxAt(1 - u) * 1.12, rim(lxAt(1 - u)) + 0.0095 + 0.001 * u));
    ctx.fill();
    blur(0);

    // The upper lash line: thin at the inner corner, fuller toward the outer, ending in a short flick.
    // A masculine line is a soft dark-brown lash shadow, thin at the inner half, thickest at the outer third.
    // A feminine line is a fine dark-brown line along the lashes, a little fuller only toward the outer corner.
    // (A feminine line is fuller than a man's: a dark band along the lashes, widest over the outer third.)
    // (A feminine line is hair-fine over the inner half and builds only over the outer third: fuller
    // inside, it read as an even black bar along the lid at game distance.)
    const weight = (u: number): number => (fem ? (0.0002 + 0.0019 * Math.pow(u, 2.4)) * (0.8 + 0.3 * liner) : 0.0006 + 0.0010 * Math.pow(u, 1.2));
    // Painted soft, as smoky liner under the lashes, which stand out from the lid on their own.
    blur(fem ? 1.2 : 1.8);
    if (fem) {
      // Fading to nothing at the inner corner.
      const fade = ctx.createLinearGradient(...at(-a * 0.72, 0), ...at(edge, 0));
      fade.addColorStop(0, toward(linear("#1e120c"), 0));
      fade.addColorStop(0.35, toward(linear("#1e120c"), 0.45));
      fade.addColorStop(0.7, toward(linear("#1e120c"), 0.95));
      ctx.fillStyle = fade;
    } else ctx.fillStyle = toward(linear("#3e281c"), 0.6);
    ctx.beginPath();
    // It starts at the tear duct, thin, and stops short of the inner corner of the opening.
    // A man's line stops at the corners of the opening as sculpted (about half the almond's
    // reach each way), so it never runs on past the eye as a drawn whisker or tick.
    const reachOut = fem ? edge : edge * 0.9;
    const reachIn = fem ? a * 0.72 : a * 0.55;
    const linerAt = (u: number): number => -reachIn + (reachOut + reachIn) * u;
    trace((u) => at(linerAt(u), rim(linerAt(u)) + weight(u) * Math.min(1, 0.25 + u * 3) * Math.min(1, 0.25 + (1 - u) / 0.18)));
    // The wing: at the outer corner the line lifts up and a little out, inside the
    // lid's crease, so it fans with the lashes and never runs on sideways as a tick.
    // A feminine line ends in a short wing past the outer corner, lifting up and out with the lashes.
    const flick = at(fem ? edge * (1.08 + 0.06 * linerAmount) : reachOut * 0.98, fem ? rim(edge * 0.97) + 0.0014 + 0.0006 * linerAmount : rim(reachOut) + 0.0002);
    ctx.lineTo(flick[0], flick[1]);
    trace((u) => at(linerAt(1 - u), rim(linerAt(1 - u)) - 0.0004));
    ctx.fill();
    blur(0);

    // Liner styles and liner colours, in the liner's own colour over the skin.
    if (linerOver) {
      const k = 0.45 + 0.55 * look.liner;
      // The line along the lashes, `wide` times the natural one, out to `out` past the corner.
      const upperLine = (wide: number, wingOut: number, wingUp: number): void => {
        ctx.beginPath();
        trace((u) => at(linerAt(u), rim(linerAt(u)) + (0.0002 + (0.0008 + 0.0016 * Math.pow(u, 1.6)) * wide) * Math.min(1, 0.3 + u * 3)));
        const tip = at(edge * (1 + wingOut), rim(edge * 0.97) + 0.0004 + wingUp);
        ctx.lineTo(tip[0], tip[1]);
        trace((u) => at(linerAt(1 - u), rim(linerAt(1 - u)) - 0.0003), 0, 1, true);
        ctx.closePath();
      };
      onOver(() => {
        blur(0.9);
        ctx.fillStyle = ink(linerTone, k);
        switch (look.linerStyle) {
          case "tight":
            upperLine(0.55, 0.02, 0);
            break;
          case "wing":
            upperLine(1.3, 0.42, 0.0052);
            break;
          case "graphic": {
            upperLine(2.1, 0.55, 0.0068);
            ctx.fill();
            // A floating line over the crease.
            ctx.strokeStyle = ink(linerTone, k);
            ctx.lineWidth = mm(0.0009);
            ctx.beginPath();
            trace((u) => {
              const lx = -edge * 0.3 + 1.55 * edge * u;
              return at(lx, rim(lx) + 0.0058 + 0.0012 * Math.sin(Math.PI * u) + 0.0012 * u);
            });
            ctx.stroke();
            break;
          }
          case "lower":
            upperLine(0.7, 0.04, 0);
            ctx.fill();
            ctx.strokeStyle = ink(linerTone, k * 0.9);
            ctx.lineWidth = mm(0.0011);
            ctx.beginPath();
            trace((u) => {
              const lx = -a * 0.55 + (Math.min(a * 0.98, edge * 0.97) + a * 0.55) * u;
              return at(lx, lower(lx) - 0.0009);
            });
            ctx.stroke();
            break;
          default:
            upperLine(1, 0.1, 0.0016);
        }
        if (look.linerStyle !== "graphic" && look.linerStyle !== "lower") ctx.fill();
        blur(0);
      });
    }

    // The upper lashes themselves stand out from the lid as their own strip (see buildLashes).

    // The rim of the lower lid catches light; a fine darker line sits just under it.
    ctx.lineWidth = mm(0.0006);
    blur(1.2);
    // (A man's is fainter: under the house eye it read as the edge of a bag.)
    ctx.strokeStyle = dark ? mult(0.8, 0.7, 0.68, fem ? 0.35 : 0.15) : mult(0.78, 0.66, 0.64, fem ? 0.35 : 0.15);
    ctx.lineWidth = mm(0.0012);
    ctx.beginPath();
    trace((u) => {
      const lx = -a * 0.8 + (Math.min(a * 0.92, edge * 0.97) + a * 0.8) * u;
      return at(lx, lower(lx) - 0.0009);
    });
    ctx.stroke();
    blur(0.8);
    // (Light on a woman too: a dark line under the eye as well as over it rings the eye like a doll's.)
    ctx.strokeStyle = mult(0.42, 0.32, 0.3, (fem ? 0.2 : 0.14) + 0.2 * linerAmount * (fem ? 1 : 0.3));
    ctx.lineWidth = mm(0.0005);
    ctx.beginPath();
    trace((u) => {
      const lx = -a * 0.35 + (Math.min(a * 0.98, edge * 0.95) + a * 0.35) * u;
      return at(lx, lower(lx) - 0.0009 - 0.0003 * u);
    });
    ctx.stroke();
    blur(0);
    // Lower lashes: a soft continuous brown smudge under the rim, fading out at the inner third.
    blur(2.2);
    const smudge = ctx.createLinearGradient(...at(-a * 0.4, 0), ...at(Math.min(a, edge), 0));
    smudge.addColorStop(0, mult(0.5, 0.4, 0.38, 0));
    smudge.addColorStop(0.45, mult(0.5, 0.4, 0.38, fem ? 0.22 : 0.18));
    smudge.addColorStop(1, mult(0.45, 0.36, 0.34, fem ? 0.36 : 0.25));
    ctx.strokeStyle = smudge;
    ctx.lineWidth = mm(fem ? 0.0015 : 0.0008);
    ctx.beginPath();
    trace((u) => {
      const lx = -a * 0.4 + (Math.min(a * 0.96, edge * 0.97) + a * 0.4) * u;
      return at(lx, lower(lx) - 0.0008 + 0.0003 * u);
    });
    ctx.stroke();
    blur(0);
    // A soft smoky shade under the outer half of the lower lashes.
    if (fem) {
      blur(4);
      const smoke = ctx.createLinearGradient(...at(0, 0), ...at(a * 1.05, 0));
      smoke.addColorStop(0, mult(0.72, 0.62, 0.62, 0));
      smoke.addColorStop(0.5, mult(0.78, 0.68, 0.66, 0.12 + 0.2 * linerAmount));
      smoke.addColorStop(1, mult(0.74, 0.64, 0.62, 0.2 + 0.25 * linerAmount));
      ctx.strokeStyle = smoke;
      ctx.lineWidth = mm(0.0026);
      ctx.beginPath();
      trace((u) => {
        const lx = -a * 0.1 + (Math.min(a, edge) + a * 0.1) * u;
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
  // (A feminine brow is a step darker than it was: on fair skin at 0.62 of the hair colour it faded
  // out at game distance, against the references' soft but clearly shaped brows.)
  // (A masculine brow follows the hair's colour more closely: at a third of it every man's brows
  // were the same near-black block whatever his hair.)
  const browColor = linear(look.hairColor).map((v, i) => (fem ? v * 0.45 + [0.03, 0.018, 0.012][i] * 0.55 : v * 0.58 + [0.02, 0.012, 0.008][i] * 0.42)) as RGB;
  // However fair the hair, the brow is clearly darker than the skin (at most about a third of its
  // light, a soft taupe on blondes): at the hair's own lightness fair brows vanished at game distance.
  {
    const lum = (c: RGB): number => 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
    // (A feminine brow at most about a quarter of the skin's light: blonde and red brows were faint at distance.)
    const cap = (fem ? 0.24 : 0.3) * lum(skin);
    const over = lum(browColor);
    if (over > cap) for (let i = 0; i < 3; i++) browColor[i] *= cap / over;
  }
  const { inner, tail, radius } = plan.browPath;
  // The brow's shape moves its arch (the control point of its curve) and sets its fullness.
  const browShape = look.browShape;
  const peak: [number, number, number] = [...plan.browPath.peak];
  const flat = (inner[1] + tail[1]) / 2;
  if (browShape === "straight") peak[1] = flat + (peak[1] - flat) * 0.25;
  else if (browShape === "arched") peak[1] += 0.0028;
  else if (browShape === "angled") {
    peak[0] = inner[0] + (tail[0] - inner[0]) * 0.72;
    peak[1] += 0.0008;
  }
  const fullness = browShape === "thin" ? 0.55 : browShape === "full" ? 1.35 : 1;
  // A chosen brow colour is laid over the skin in its colour; otherwise the brow deepens the skin.
  const browInk = look.browColor ? linear(look.browColor) : null;
  const browPaint = (alpha: number, darken = 1): string => (browInk ? ink(browInk, alpha * 0.8, darken) : toward(browColor, alpha, darken));
  const drawBrows = (): void => {
  for (const s of [1, -1]) {
    const point = (t: number): [number, number] => {
      if (browShape === "angled") {
        // Two near-straight runs meeting at a point.
        const k = 0.72;
        const a0 = t < k ? inner : peak, a1 = t < k ? peak : tail;
        const f = t < k ? t / k : (t - k) / (1 - k);
        return [a0[0] + (a1[0] - a0[0]) * f, a0[1] + (a1[1] - a0[1]) * f + 0.0006 * Math.sin(Math.PI * f)];
      }
      const u = 1 - t;
      return [u * u * inner[0] + 2 * u * t * peak[0] * 0.98 + t * t * tail[0], u * u * inner[1] + 2 * u * t * (peak[1] + 0.0008) + t * t * tail[1]];
    };
    // A feminine brow is slimmer and tapers harder to its tail.
    // Both start soft and round at the inner end rather than in a square cut.
    // (A masculine brow keeps its body to past the arch and tapers only over its tail: tapering all
    // along, it read bushy at the inner end and thin and scratchy at the tail.)
    const thick = (t: number): number => fullness * thickOf(t);
    const thickOf = (t: number): number =>
      fem
        ? // (A third fuller than it was: thin, the feminine brow vanished at game distance.)
          // (Then a fifth slimmer and crisper, 2.7: at 3.3 under a 3 px blur it read as a heavy painted block.)
          radius * 2.7 * (t < 0.22 ? 0.6 + 0.4 * Math.sin((t / 0.22) * Math.PI * 0.5) : 1.0 - Math.pow((t - 0.22) / 0.78, 1.4) * 0.78)
        : // (Back to the strong band it was: slimmed to a shaped arc with a crisp edge, it read as a
          // thin pencilled line on the broad masculine face.)
          radius * 2.25 * (t < 0.22 ? 0.7 + 0.3 * Math.sin((t / 0.22) * Math.PI * 0.5) : 1.0 - Math.pow((t - 0.22) / 0.78, 2.6) * 0.6);
    blur(fem ? 1.8 : 2.8);
    // The base is lighter at the inner end, where the hairs are sparse.
    const base = ctx.createLinearGradient(px(s * inner[0]), 0, px(s * tail[0]), 0);
    // (A masculine brow is a strong, dark, defined band, like the reference's; the lighter base of
    // earlier passes read pale and thin once the face was smoothed.)
    base.addColorStop(0, browPaint(0.5));
    base.addColorStop(0.3, browPaint(fem ? 0.88 : 0.82));
    base.addColorStop(1, browPaint(fem ? 0.8 : 0.78));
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
    const hairs = Math.round((fem ? 140 : 160) * fullness);
    for (let i = 0; i < hairs; i++) {
      const t = Math.pow(random(), 0.85) * 0.99;
      const [x, y] = point(t);
      const [x2, y2] = point(Math.min(1, t + 0.04));
      const along = Math.atan2(y2 - y, x2 - x);
      const angle = along + (fem ? 0.75 : 1.1) * Math.pow(1 - t, 2.4) + 0.1 + (random() - 0.5) * 0.3;
      const length = 0.0022 + random() * 0.0022;
      const across = (random() - 0.5) * thick(t) * 0.9;
      const fromX = x - Math.cos(angle) * length * 0.35, fromY = y + across - Math.sin(angle) * length * 0.35;
      ctx.strokeStyle = browPaint(0.25 + random() * 0.3, 0.6 + random() * 0.3);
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
  };
  if (browShape !== "none") {
    if (browInk) onOver(drawBrows);
    else drawBrows();
  }

  if (!fem) {
    // A man's face is modelled in deep warm shade, multiplied over what is painted already so
    // it builds on it and is never washed out by later light: the lower cheeks beside the mouth,
    // the hollow under the cheekbone, under the nose, and beside its wings. Over the whole face a
    // touch less yellow, so the skin reads peach and not olive.
    const deepen = (r: number, g: number, b: number, alpha: number): string => (dark ? `rgba(${Math.round(255 * r)},${Math.round(255 * (g + (r - g) * 0.3))},${Math.round(255 * (b + (r - b) * 0.3))},${alpha})` : `rgba(${Math.round(255 * r)},${Math.round(255 * g)},${Math.round(255 * b)},${alpha})`);
    ctx.save();
    ctx.globalCompositeOperation = "multiply";
    spot(0, eyeY - 0.03, 0.08, 0.12, deepen(1, 0.96, 0.97, 1));
    // One broad warm gradient each side: nothing within about 0.6 of the eye spacing of the nose,
    // deepening evenly out to the outline and past it, so it never stops in a band at the edge.
    for (const s of [1, -1]) {
      // The soft hollow beside the wing of the nose.
      spot(s * 0.016 * nose.wide, nose.y + 0.003, 0.005, 0.008, deepen(0.95, 0.9, 0.88, 0.5), s * 0.3);
    }
    spot(0, nose.y - 0.0028, 0.0095, 0.0038, deepen(0.78, 0.62, 0.58, 0.85));
    ctx.restore();
  }
  // The face rolls away from the light as one rounded form: a single soft radial falloff from the
  // middle of the face (between the nose and the upper lip) out to the outline, warm, never more
  // than about a tenth darker, with no edge anywhere. (In place of separate side shades and a lit
  // centre, which met in hard-edged panels: a box round a man's muzzle.)
  {
    ctx.save();
    ctx.globalCompositeOperation = "multiply";
    const rx = cheekX * FACE_ROLL.width, ry = rx * FACE_ROLL.tall;
    ctx.translate(px(0), py((noseY + mouthY) / 2 + 0.004));
    ctx.scale(mm(rx), mm(ry));
    const roll = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
    const k = FACE_ROLL.depth * (dark ? 1.15 : 1);
    const at = (f: number): string => {
      // A smoothstep from 40% of the way out to the edge, held beyond it.
      const t = Math.min(1, Math.max(0, (f - 0.4) / 0.6));
      const d = k * t * t * (3 - 2 * t);
      return `rgba(${Math.round(255 * (1 - d * 0.8))},${Math.round(255 * (1 - d * 1.05))},${Math.round(255 * (1 - d * 1.15))},1)`;
    };
    for (const f of [0, 0.4, 0.55, 0.7, 0.85, 1]) roll.addColorStop(f, at(f));
    ctx.fillStyle = roll;
    ctx.fillRect(-4, -4, 8, 8);
    ctx.restore();
  }

  // ---- Lips.
  // A feminine lip is a soft rose over the skin; a masculine one is close to the skin, only a
  // little deeper: his mouth is drawn by the line between the lips and the shade under them.
  const natural: RGB = fem
    ? // (A muted rose-brown, a step from the skin: a saturated coral read as lipstick at any distance.)
      dark ? [skin[0] * 0.58, skin[1] * 0.4, skin[2] * 0.46] : [skin[0] * 0.6, skin[1] * 0.4, skin[2] * 0.45]
    : // (About a third less saturated than it was: an orange-red slab read as a pout at game distance.)
      // (Then a little deeper and rosier again: at that the mouth read as a pale slab cut by a seam.)
      // (Then a dusky rose-brown, less orange: on the warmer skin it read as an orange slab.)
      dark ? [skin[0] * 0.76, skin[1] * 0.56, skin[2] * 0.62] : [skin[0] * 0.76, skin[1] * 0.55, skin[2] * 0.62];
  const chosen = linear(look.lipColor);
  // (A sheer finish lets the lip's own colour through.)
  const tint = (fem ? 0.25 + 0.6 * look.lipTint : 0.1 * look.lipTint) * (look.lipFinish === "sheer" ? 0.55 : 1);
  const lip = natural.map((v, i) => v + (chosen[i] * (dark ? 0.5 : 0.85) - v) * Math.min(1, tint * (dark ? 0.6 : 1))) as RGB;
  // On the deepest skin the lips are a little lighter and redder than the skin round them, or they vanish.
  // (From mid-deep tones on, and further on a man's lips: on the two deepest tones his mouth was lost.)
  if (depth > 0.3) for (let i = 0; i < 3; i++) lip[i] *= 1 + (depth - 0.3) * (fem ? [0.45, 0.33, 0.32] : [1.3, 0.9, 0.85])[i];
  const lineTone: RGB = [lip[0] * 0.32, lip[1] * 0.26, lip[2] * 0.26];
  // The lips are drawn on the sculpted lips (plan.mouth.outline): the colour fills the outline
  // corner to corner and the line between them follows the sculpted seam, so nothing runs on
  // past the mouth, and nothing misses it.
  const shape = plan.mouth.outline;
  const cx = shape.half;
  const sampled = (arr: number[]) => (x: number): number => {
    const u = Math.min(1, Math.max(0, (x + cx) / (2 * cx))) * (arr.length - 1);
    const i = Math.min(arr.length - 2, Math.floor(u));
    return arr[i] + (arr[i + 1] - arr[i]) * (u - i);
  };
  const seenY = sampled(shape.seam);
  const upperTop = sampled(shape.top);
  const lowerBottom = sampled(shape.bottom);
  const midY = seenY(0);
  const upH = upperTop(0) - midY;
  const lowH = midY - lowerBottom(0);
  const curve = (edge: (x: number) => number, from: number, to: number, lift = 0, first = true): void => {
    for (let i = 0; i <= 48; i++) {
      const x = from + ((to - from) * i) / 48;
      if (i === 0 && first) ctx.moveTo(px(x), py(edge(x) + lift));
      else ctx.lineTo(px(x), py(edge(x) + lift));
    }
  };
  // Upper lip: it faces down, so it is a little darker, darkest toward the line between the lips.
  // (A man's lips a little crisper at their edges: blurred wider they read as a flat sticker band.)
  blur(fem ? 1.0 : 1.4);
  const upFill = ctx.createLinearGradient(0, py(midY + upH), 0, py(midY));
  upFill.addColorStop(0, toward(lip, fem ? 0.9 : 0.85, fem ? 0.9 : 0.92));
  upFill.addColorStop(0.6, toward(lip, fem ? 0.95 : 0.9, fem ? 0.8 : 0.82));
  upFill.addColorStop(1, toward(lip, fem ? 0.95 : 0.9, fem ? 0.68 : 0.72));
  ctx.fillStyle = upFill;
  ctx.beginPath();
  curve(upperTop, -cx, cx);
  curve(seenY, cx, -cx, 0, false);
  ctx.fill();
  // Lower lip: fuller and lighter in its middle, its lower edge softer.
  blur(fem ? 1.4 : 1.9);
  const lowFill = ctx.createLinearGradient(0, py(midY), 0, py(midY - lowH));
  lowFill.addColorStop(0, toward(lip, fem ? 0.95 : 0.9, 0.74));
  lowFill.addColorStop(0.3, toward(lip, fem ? 0.95 : 0.9, fem ? 0.97 : 0.92));
  lowFill.addColorStop(0.7, toward(lip, fem ? 0.92 : 0.85, 1.0));
  lowFill.addColorStop(1, toward(lip, fem ? 0.7 : 0.45, 0.95));
  ctx.fillStyle = lowFill;
  ctx.beginPath();
  curve(seenY, -cx, cx);
  curve(lowerBottom, cx, -cx, 0, false);
  ctx.fill();
  // The colour melts into the skin at the corners: filled to a point there, each corner read as
  // a hard pinch, a tight mouth.
  blur(2.0);
  for (const s of [1, -1]) spot(s * cx * 0.98, seenY(s * cx * 0.98), cx * 0.2, Math.max(upH, lowH) * 0.9, mult(1, 1, 1, 0.75));
  blur(0);
  if (!fem) {
    // A man's lip has no colour of its own to speak of: its border is what draws it, a fine
    // line a little deeper than the skin round the upper lip and under the middle of the lower.
    blur(1.1);
    const border = ctx.createLinearGradient(px(-cx), 0, px(cx), 0);
    border.addColorStop(0, shade(0, 0.86));
    border.addColorStop(0.2, shade(0.5, 0.86));
    border.addColorStop(0.8, shade(0.5, 0.86));
    border.addColorStop(1, shade(0, 0.86));
    ctx.strokeStyle = border;
    ctx.lineWidth = mm(0.0007);
    ctx.beginPath();
    curve(upperTop, -cx * 0.85, cx * 0.85, -0.0002);
    ctx.stroke();
    blur(0);
  }
  // The ridge of the bow catches a fine light just above the upper lip's edge, which gives
  // the lip a crisp outline without drawing one.
  blur(1.2);
  const ridge = ctx.createLinearGradient(px(-cx), 0, px(cx), 0);
  ridge.addColorStop(0, lift(0));
  const ridgeK = look.lipFinish === "matte" ? 0.5 : 1;
  ridge.addColorStop(0.3, lift((fem ? 0.55 : 0.3) * ridgeK, 1.12));
  ridge.addColorStop(0.7, lift((fem ? 0.55 : 0.3) * ridgeK, 1.12));
  ridge.addColorStop(1, lift(0));
  ctx.strokeStyle = ridge;
  ctx.lineWidth = mm(0.0009);
  ctx.beginPath();
  curve(upperTop, -cx * 0.75, cx * 0.75, 0.0007);
  ctx.stroke();
  blur(0);
  // A matte lip: only a broad, faint lift across the middle of the lower lip, where it turns up
  // to the light (a small bright spot there reads as plastic).
  // A satin sheen is the same light, only a little stronger: one wide, low-contrast gradient over
  // the central part of the lower lip, never a spot (small lights read as plastic stickers).
  const finish = look.lipFinish;
  if (finish !== "matte") spot(0, midY - lowH * 0.45, cx * (fem ? 0.5 : 0.4), lowH * 0.42, mult(1.06, 1.05, 1.05, (fem ? 0.2 : 0.12) * (finish === "sheer" ? 1.4 : 1)));
  if (finish === "gloss") {
    // Gloss: a wet light along the middle of the lower lip and a small one on the upper.
    // (A soft white sheen over the colour: lifted as a multiply, it turned the lip's own warmth yellow.)
    onOver(() => {
      blur(2.2);
      spot(0, midY - lowH * 0.4, cx * 0.46, lowH * 0.2, ink([1, 1, 1], 0.32));
      spot(0, midY - lowH * 0.38, cx * 0.18, lowH * 0.1, ink([1, 1, 1], 0.3));
      spot(0, midY + upH * 0.5, cx * 0.2, upH * 0.13, ink([1, 1, 1], 0.16));
      blur(0);
    });
  }
  // The line between the lips: soft and dark, fullest in the middle, thinning out to nothing just
  // inside each corner, so no dark tick sits at the corners.
  ctx.lineCap = "round";
  ctx.lineJoin = "round";
  // (A masculine line is a soft shadow, not an inked seam: at 0.85 it cut the mouth in two.)
  blur(fem ? 1.6 : 2.6);
  const lineFade = ctx.createLinearGradient(px(-cx), 0, px(cx), 0);
  lineFade.addColorStop(0, toward(lineTone, 0));
  lineFade.addColorStop(0.12, toward(lineTone, fem ? 0.35 : 0.18));
  lineFade.addColorStop(0.35, toward(lineTone, fem ? 0.8 : 0.5));
  lineFade.addColorStop(0.65, toward(lineTone, fem ? 0.8 : 0.5));
  lineFade.addColorStop(0.88, toward(lineTone, fem ? 0.35 : 0.18));
  lineFade.addColorStop(1, toward(lineTone, 0));
  ctx.strokeStyle = lineFade;
  // (A masculine mouth rests pressed shut, and the top of the lower lip, rolled up against the upper,
  // faces the light just above the measured seam: there the line is broader and sits a little higher,
  // over that roll, or it reads as a pale line along the lips.)
  // (Then broader and centred a little lower on a man: with his fuller lower lip its rolled top
  // showed under the line as a pale strip between two dark ones.)
  ctx.lineWidth = mm(fem ? 0.0013 : 0.0032);
  ctx.beginPath();
  curve(seenY, -cx * 0.94, cx * 0.94, fem ? 0.0001 : 0.0001);
  ctx.stroke();
  blur(0);
  // The shadow under the lower lip, where it turns in toward the chin.
  spot(0, midY - lowH * 1.2, cx * (fem ? 0.5 : 0.6), lowH * (fem ? 0.32 : 0.4), shade(fem ? 0.4 : 0.6, fem ? 0.86 : 0.82));

  if (look.faceArt !== "none" && look.faceArtAmount > 0.01) onOver(() => paintArt(look.faceArt, linear(look.faceArtColor), look.faceArtAmount));

  return { base: canvas, over };

  /** Face paint, in its own colour over the skin. */
  function paintArt(kind: RenderLook["faceArt"], tone: RGB, k: number): void {
    const art = seeded(Math.round(eyeX * 1e6) + 17);
    ctx.fillStyle = ink(tone, k);
    switch (kind) {
      case "stripes":
        // Two short slanting stripes on each cheek.
        blur(0.8);
        for (const s of [1, -1])
          for (const i of [0, 1]) {
            const y = eyeY - 0.024 - i * 0.008;
            ctx.save();
            ctx.translate(px(s * (cheekX * 0.62)), py(y));
            ctx.rotate(s * 0.18);
            ctx.beginPath();
            ctx.ellipse(0, 0, mm(0.016), mm(0.0018), 0, 0, Math.PI * 2);
            ctx.fill();
            ctx.restore();
          }
        break;
      case "dots":
        // A row of dots along each cheekbone.
        blur(0.5);
        for (const s of [1, -1])
          for (let i = 0; i < 4; i++) {
            ctx.beginPath();
            ctx.arc(px(s * (eyeX - 0.004 + i * 0.0085)), py(eyeY - 0.02 - i * 0.002), mm(0.0016), 0, Math.PI * 2);
            ctx.fill();
          }
        break;
      case "stars": {
        // A few small stars by the outer corner of one eye.
        blur(0.4);
        const star = (x: number, y: number, r: number): void => {
          ctx.beginPath();
          for (let i = 0; i < 10; i++) {
            const t = (i / 10) * Math.PI * 2 - Math.PI / 2;
            const rr = i % 2 ? r * 0.45 : r;
            const X = px(x) + Math.cos(t) * mm(rr), Y = py(y) + Math.sin(t) * mm(rr);
            if (i === 0) ctx.moveTo(X, Y);
            else ctx.lineTo(X, Y);
          }
          ctx.closePath();
          ctx.fill();
        };
        star(eyeX + 0.02, eyeY - 0.004, 0.004);
        star(eyeX + 0.025, eyeY - 0.014, 0.0025);
        star(eyeX + 0.016, eyeY - 0.018, 0.0018);
        break;
      }
      case "band":
        // A band across the eyes from temple to temple.
        blur(1.2);
        ctx.fillStyle = ink(tone, k * 0.9);
        ctx.beginPath();
        ctx.moveTo(px(-0.075), py(openY + 0.011));
        ctx.quadraticCurveTo(px(0), py(openY + 0.016), px(0.075), py(openY + 0.011));
        ctx.lineTo(px(0.075), py(openY - 0.009));
        ctx.quadraticCurveTo(px(0), py(openY - 0.006), px(-0.075), py(openY - 0.009));
        ctx.closePath();
        ctx.fill();
        break;
      case "freckle-paint":
        // Painted freckles over the nose and the cheeks.
        blur(0.6);
        for (let i = 0; i < 90; i++) {
          const s = art() < 0.5 ? 1 : -1;
          const x = s * Math.pow(art(), 0.8) * 0.045, y = eyeY - 0.012 - art() * 0.026 + Math.abs(x) * 0.15;
          ctx.fillStyle = ink(tone, k * (0.45 + 0.5 * art()));
          ctx.beginPath();
          ctx.arc(px(x), py(y), mm(0.0006 + art() * 0.0007), 0, Math.PI * 2);
          ctx.fill();
        }
        break;
    }
    blur(0);
  }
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
  // (A masculine line is a soft dark-brown lash shadow, half see-through, feathered at its top: a
  // near-black one read as an inked outline round the eye.)
  const ink = soft ? "58,38,28" : "38,22,14";
  const strength = soft ? 0.62 : 1;
  const root = ctx.createLinearGradient(0, h, 0, soft ? 0 : h * 0.3);
  root.addColorStop(0, `rgba(${ink},${strength})`);
  root.addColorStop(0.55, `rgba(${ink},${strength * 0.92})`);
  root.addColorStop(1, `rgba(${ink},0)`);
  ctx.fillStyle = root;
  // Thin at the inner corner, fullest in the outer third, and closing to a point at the outer corner.
  ctx.beginPath();
  ctx.moveTo(0, h);
  for (let i = 0; i <= 40; i++) {
    const u = i / 40;
    // (A masculine line ends at the outer corner of the opening with no tail.)
    // (A feminine root line is fine at the inner corner and fullest over the outer third; a band of
    // even width read as a thick black bar along the lid.)
    const grow = Math.min(1, u / 0.72);
    const thick = soft ? 0.85 * Math.min(1, 0.3 + u * 1.4) * Math.min(1, Math.max(0, 0.9 - u) / 0.25) ** 0.8 : (0.1 + 0.26 * grow * grow * (3 - 2 * grow)) * Math.min(1, (1 - u) / 0.12) ** 0.6;
    ctx.lineTo(u * w, h * (1 - thick));
  }
  ctx.lineTo(w, h);
  ctx.closePath();
  ctx.fill();
  // Lashes grow in small clumps: three to five hairs whose roots spread along the lid and whose
  // tips gather to a point, each tapering from root to tip. Sparse and short at the inner corner,
  // densest and longest over the outer third, so the fringe reads as lashes and not a comb.
  const clumps = soft ? 0 : Math.round(56 * density);
  const hair = (x0: number, y0: number, cx: number, cy: number, x1: number, y1: number, width: number, alpha: number): void => {
    // A tapered hair: a thin wedge along a quadratic curve.
    ctx.fillStyle = `rgba(${ink},${alpha * strength})`;
    ctx.beginPath();
    const steps = 8;
    const pts: [number, number, number, number][] = [];
    for (let i = 0; i <= steps; i++) {
      const t = i / steps, s = 1 - t;
      const x = s * s * x0 + 2 * s * t * cx + t * t * x1, y = s * s * y0 + 2 * s * t * cy + t * t * y1;
      const dx = 2 * s * (cx - x0) + 2 * t * (x1 - cx), dy = 2 * s * (cy - y0) + 2 * t * (y1 - cy);
      const l = Math.hypot(dx, dy) || 1;
      pts.push([x, y, -dy / l, dx / l]);
    }
    pts.forEach(([x, y, nx, ny], i) => {
      const half = (width / 2) * (1 - (i / steps) * 0.9);
      if (i === 0) ctx.moveTo(x + nx * half, y + ny * half);
      else ctx.lineTo(x + nx * half, y + ny * half);
    });
    for (let i = steps; i >= 0; i--) {
      const [x, y, nx, ny] = pts[i];
      const half = (width / 2) * (1 - (i / steps) * 0.9);
      ctx.lineTo(x - nx * half, y - ny * half);
    }
    ctx.closePath();
    ctx.fill();
  };
  for (let c = 0; c < clumps; c++) {
    // Clumps crowd toward the outer corner.
    // (Few, short and fine at the inner corner; the longest over the outer third.)
    const u = Math.min(0.985, Math.pow((c + 0.3 + random() * 0.4) / clumps, 0.65));
    const reach = (0.12 + 0.88 * Math.pow(Math.min(1, u * 1.3), 1.8)) * (1 - 0.4 * Math.max(0, (u - 0.88) / 0.12)) * (0.85 + random() * 0.15);
    const tipX = u * w + ((u - 0.35) * 26 + (random() - 0.5) * 6);
    const tipY = h * (0.72 - 0.66 * reach);
    const n = 3 + Math.floor(random() * 3);
    for (let k = 0; k < n; k++) {
      const x = u * w + (k - (n - 1) / 2) * (w / clumps) * 0.55 + (random() - 0.5) * 3;
      const ty = tipY + random() * h * 0.08;
      hair(x, h * 0.86, x + (tipX - x) * 0.2, (h * 0.86 + ty) / 2, tipX + (random() - 0.5) * 3, ty, (2.2 + random() * 1.4) * (0.6 + 0.6 * u), 0.85 + random() * 0.15);
    }
  }
  if (!soft) {
    // The whole strip fades toward the inner corner, so it reads as lashes thinning in, not a bar.
    ctx.globalCompositeOperation = "destination-in";
    const fade = ctx.createLinearGradient(0, 0, w, 0);
    fade.addColorStop(0, "rgba(0,0,0,0.12)");
    fade.addColorStop(0.45, "rgba(0,0,0,0.6)");
    fade.addColorStop(0.7, "rgba(0,0,0,1)");
    ctx.fillStyle = fade;
    ctx.fillRect(0, 0, w, h);
    ctx.globalCompositeOperation = "source-over";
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

/**
 * A row of teeth, drawn flat round the arch (u, centre = front) for the teeth's cylinder: a pink
 * gum, each tooth a rounded ivory shape with a soft shaded gap either side and a darker neck at the
 * gum, and the whole row darkening toward the back of the mouth. `lower` turns it upside down.
 */
export function paintTeeth(lower: boolean): THREE.CanvasTexture | null {
  if (typeof document === "undefined") return null;
  const canvas = document.createElement("canvas");
  canvas.width = 512;
  canvas.height = 128;
  const ctx = canvas.getContext("2d");
  if (!ctx) return null;
  const w = canvas.width, h = canvas.height;
  if (lower) {
    ctx.translate(0, h);
    ctx.scale(1, -1);
  }
  // Gum over the top quarter; behind the teeth the mouth is dark.
  ctx.fillStyle = "#3a1d1d";
  ctx.fillRect(0, 0, w, h);
  const gum = ctx.createLinearGradient(0, 0, 0, h * 0.32);
  gum.addColorStop(0, "#8a4a4c");
  gum.addColorStop(1, "#c77d7c");
  ctx.fillStyle = gum;
  ctx.fillRect(0, 0, w, h * 0.32);
  // Teeth: widest in the front, narrowing round the arch.
  const edges: number[] = [0.5];
  const widths = lower ? [0.09, 0.085, 0.085, 0.09, 0.1, 0.1] : [0.12, 0.1, 0.09, 0.1, 0.11, 0.11];
  for (let i = 0, x = 0.5; i < widths.length; i++) {
    x += widths[i];
    edges.push(x);
  }
  const all = [...edges.slice(1).map((x) => 1 - x).reverse(), ...edges];
  for (let i = 0; i < all.length - 1; i++) {
    const x0 = all[i] * w, x1 = all[i + 1] * w;
    if (x1 < 0 || x0 > w) continue;
    const mid = (all[i] + all[i + 1]) / 2;
    // Toward the back of the mouth the teeth fall into shade.
    const back = Math.min(1, Math.abs(mid - 0.5) / 0.42);
    const k = (lower ? 0.88 : 1) * (1 - 0.45 * Math.pow(back, 1.5));
    const tooth = ctx.createLinearGradient(0, h * 0.22, 0, h * 0.95);
    const c = (r: number, g: number, b: number) => `rgb(${Math.round(r * k)},${Math.round(g * k)},${Math.round(b * k)})`;
    tooth.addColorStop(0, c(196, 178, 160));
    tooth.addColorStop(0.25, c(238, 230, 216));
    tooth.addColorStop(0.8, c(246, 241, 232));
    tooth.addColorStop(1, c(214, 208, 200));
    ctx.fillStyle = tooth;
    const pad = (x1 - x0) * 0.035, r = (x1 - x0) * 0.3;
    ctx.beginPath();
    ctx.moveTo(x0 + pad, h * 0.24);
    ctx.lineTo(x1 - pad, h * 0.24);
    ctx.lineTo(x1 - pad, h * 0.92 - r);
    ctx.quadraticCurveTo(x1 - pad, h * 0.92, x1 - pad - r, h * 0.92);
    ctx.lineTo(x0 + pad + r, h * 0.92);
    ctx.quadraticCurveTo(x0 + pad, h * 0.92, x0 + pad, h * 0.92 - r);
    ctx.closePath();
    ctx.fill();
    // A soft shade down each side of the tooth.
    const side = ctx.createLinearGradient(x0, 0, x1, 0);
    side.addColorStop(0, "rgba(110,80,70,0.08)");
    side.addColorStop(0.12, "rgba(90,60,50,0)");
    side.addColorStop(0.88, "rgba(90,60,50,0)");
    side.addColorStop(1, "rgba(110,80,70,0.08)");
    ctx.fillStyle = side;
    ctx.fill();
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 4;
  return texture;
}
