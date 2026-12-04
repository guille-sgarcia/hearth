import * as THREE from "three";
import { RIG_DECLARE, rigShaderUniforms, type HairRigUniforms } from "./hairrig";

/**
 * Surfaces for a figure. Broad colour comes from the vertices. These add what
 * is too fine for vertices: weave, stitching, prints, pores, and freckles, all
 * drawn from the sculpted position so they stay put as the figure moves. They
 * also bend hair and loose cloth by a sway the animation supplies.
 */

export type Weave = "plain" | "knit" | "denim" | "fine";

export type Sway = {
  /**
   * Offsets of the pendulum weights, in the mesh's own units, set every frame.
   * Hair: sixteen, a bend and a tip for each of eight locks round the head.
   * Cloth: seven. A swing for the hem's front, back, left, and right, then one holding
   * the forward leg's angle, the rear leg's angle, and the height of the hip joints,
   * one holding their depth, the thigh's length and the seat's depth below them,
   * and one holding the seat's half-width.
   */
  offsets: THREE.Vector3[];
  kind: "hair" | "cloth";
  /** Hair that hangs: the rig that bends it (see hairrig.ts). Hair without one is drawn as built. */
  rig?: HairRigUniforms;
  /** Height where the sway begins, and the distance over which it reaches full strength. */
  from: number;
  length: number;
};

export type ClothDetail = {
  /** Heights of stitched hems and bands. */
  rows?: number[];
  /** Distance of each leg's centre from the middle; draws side seams. */
  seam?: number;
  /**
   * Jeans: a fly, front pocket openings and back patch pockets, stitched, drawn below the
   * waistband (`band`), the fly down to the crotch; `front`/`back` are the depths (z) past which
   * the front and back are drawn, `side` the hips' half-width.
   */
  jeans?: { band: number; crotch: number; front: number; back: number; side: number };
  /** A belt or sash between two heights, crisp at its edges, clear of a buckle `skip` wide at the front. */
  band?: { lo: number; hi: number; skip: number; color: THREE.Color };
  /** Thread colour. Without one, stitches are a darker shade of the cloth. */
  thread?: THREE.Color;
  print?: { kind: "stripes" | "dots" | "heart" | "star"; color: THREE.Color; y: number; size: number; half: number };
};

const NOISE = `
float hearthHash(vec3 p) {
  p = fract(p * 0.3183099 + 0.1);
  p *= 17.0;
  return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float hearthNoise(vec3 x) {
  vec3 i = floor(x);
  vec3 f = fract(x);
  f = f * f * (3.0 - 2.0 * f);
  return mix(
    mix(mix(hearthHash(i), hearthHash(i + vec3(1, 0, 0)), f.x), mix(hearthHash(i + vec3(0, 1, 0)), hearthHash(i + vec3(1, 1, 0)), f.x), f.y),
    mix(mix(hearthHash(i + vec3(0, 0, 1)), hearthHash(i + vec3(1, 0, 1)), f.x), mix(hearthHash(i + vec3(0, 1, 1)), hearthHash(i + vec3(1, 1, 1)), f.x), f.y),
    f.z);
}
float hearthNear(float v) {
  // 1 when a pattern of this frequency is large enough on screen to draw; 0 when it would shimmer.
  return 1.0 - smoothstep(0.6, 2.0, fwidth(v));
}`;

const WEAVE_GLSL: Record<Weave, string> = {
  plain: "",
  // Ribs running down the garment with rows across them.
  knit: `
    float ribs = sin(vRest.x * 620.0 + vRest.z * 380.0);
    float rows = sin(vRest.y * 1100.0);
    float weave = ribs * 0.65 + rows * ribs * 0.35;
    // (Faint, and gone well before it is fine enough to shimmer: at a distance a knit reads as smooth cloth.)
    float near = hearthNear(vRest.x * 1240.0 + vRest.z * 760.0) * hearthNear(vRest.y * 880.0);
    diffuseColor.rgb *= 1.0 + weave * 0.04 * near;
    hearthBump = weave * 0.2 * near;`,
  // A diagonal twill with paler threads.
  denim: `
    float twillAt = (vRest.x + vRest.y * 1.6 + vRest.z) * 1500.0;
    float twill = sin(twillAt);
    float slub = hearthNoise(vec3(vRest.x * 700.0, vRest.y * 60.0, vRest.z * 700.0));
    float near = hearthNear(twillAt);
    diffuseColor.rgb *= 1.0 + twill * 0.11 * near + (slub - 0.5) * 0.12;
    hearthBump = twill * 0.35 * near;`,
  // A tight flat cloth.
  fine: `
    float warpAt = vRest.y * 1900.0;
    float warp = sin(vRest.x * 1900.0 + vRest.z * 1300.0) * sin(warpAt);
    float near = hearthNear(warpAt);
    diffuseColor.rgb *= 1.0 + warp * 0.06 * near;
    hearthBump = warp * 0.25 * near;`,
};

const DETAIL_GLSL = `
    // Stitched rows: two lines of dashes just inside a hem or band.
    float around = atan(vRest.x, vRest.z) * 0.16 + vRest.x * 0.5;
    float dash = step(0.38, fract(around * 150.0));
    for (int i = 0; i < 4; i++) {
      float off = abs(vRest.y - uRows[i]);
      float line = (1.0 - smoothstep(0.0005, 0.0011, abs(off - 0.005))) + (1.0 - smoothstep(0.0005, 0.0011, abs(off - 0.0085)));
      diffuseColor.rgb = mix(diffuseColor.rgb, uThread.a > 0.5 ? uThread.rgb : diffuseColor.rgb * 0.55, min(1.0, line) * dash * hearthNear(vRest.y * 900.0));
    }
    // Side seams down each leg: a flat seam with a row of stitches beside it.
    if (uSeam > 0.0 && vRest.y < uSeamTop) {
      float leg = abs(abs(vRest.x) - uSeam);
      float outer = step(uSeam, abs(vRest.x));
      float seam = 1.0 - smoothstep(0.0006, 0.0014, abs(vRest.z + 0.004));
      float stitch = (1.0 - smoothstep(0.0005, 0.0011, abs(abs(vRest.z + 0.004) - 0.0042))) * step(0.38, fract(vRest.y * 150.0));
      float show = hearthNear(vRest.z * 900.0) * step(0.02, leg);
      diffuseColor.rgb = mix(diffuseColor.rgb, diffuseColor.rgb * 0.6, seam * show);
      diffuseColor.rgb = mix(diffuseColor.rgb, uThread.a > 0.5 ? uThread.rgb : diffuseColor.rgb * 0.55, stitch * show * outer);
    }
    // Jeans: the fly, the front pockets' openings and the back pockets, each a sewn line with stitches.
    if (uJeans.w > 0.0) {
      float ax = abs(vRest.x), y = vRest.y, band = uJeans.x;
      vec3 thread = uThread.a > 0.5 ? uThread.rgb : diffuseColor.rgb * 0.55;
      float fine = hearthNear(vRest.y * 900.0);
      float seamDark = 0.0, stitch = 0.0;
      if (vRest.z > uJeans.z && y < band) {
        // The centre seam, and the fly's J of stitches on one side of it.
        float low = uJeans.y + 0.045;
        seamDark = max(seamDark, (1.0 - smoothstep(0.0005, 0.0013, ax)) * step(uJeans.y, y));
        float jx = vRest.x - 0.026, d = y > low ? abs(jx) : abs(length(vec2(vRest.x, y - low)) - 0.026);
        float onJ = step(-0.001, vRest.x) * step(low - 0.028, y);
        stitch = max(stitch, (1.0 - smoothstep(0.0004, 0.001, d)) * onJ * step(0.4, fract((y + vRest.x) * 150.0)));
        seamDark = max(seamDark, (1.0 - smoothstep(0.0, 0.0012, abs(vRest.x - 0.031))) * step(low, y) * 0.6);
        // A front pocket: a curve from the waistband down to the side, its edge sewn.
        vec2 c = vec2(uJeans4.x, band);
        vec2 r = vec2(uJeans4.x - 0.075, 0.075);
        float e = (length((vec2(ax, y) - c) / r) - 1.0) * min(r.x, r.y);
        float inPocket = step(ax, c.x) * step(y, band);
        seamDark = max(seamDark, (1.0 - smoothstep(0.0004, 0.0014, abs(e))) * inPocket);
        stitch = max(stitch, (1.0 - smoothstep(0.0004, 0.001, abs(e + 0.005))) * inPocket * step(0.4, fract(atan(y - c.y, ax - c.x) * 9.0)));
      }
      if (vRest.z < uJeans4.y && y < band) {
        // Back patch pockets, a little pointed at the bottom, and the yoke seam over them.
        vec2 q = vec2(ax - 0.075, y - (band - 0.105));
        q.y += abs(q.x) * 0.25;
        vec2 b = abs(q) - vec2(0.04, 0.065);
        float box = length(max(b, 0.0)) + min(max(b.x, b.y), 0.0);
        stitch = max(stitch, (1.0 - smoothstep(0.0004, 0.001, abs(box + 0.004))) * step(0.4, fract((y + ax) * 150.0)));
        seamDark = max(seamDark, (1.0 - smoothstep(0.0004, 0.0014, abs(box))) * 0.8);
        float yoke = band - 0.03 - (0.12 - min(ax, 0.12)) * 0.25;
        seamDark = max(seamDark, (1.0 - smoothstep(0.0004, 0.0013, abs(y - yoke))) * step(0.02, ax));
      }
      diffuseColor.rgb = mix(diffuseColor.rgb, diffuseColor.rgb * 0.62, seamDark * fine);
      diffuseColor.rgb = mix(diffuseColor.rgb, thread, stitch * fine);
    }
    // A belt or sash, its edges sharp whatever the mesh under it.
    if (uBand.y > uBand.x) {
      float w = fwidth(vRest.y) + 0.0002;
      float on = smoothstep(uBand.x - w, uBand.x + w, vRest.y) * (1.0 - smoothstep(uBand.y - w, uBand.y + w, vRest.y));
      on *= 1.0 - step(abs(vRest.x), uBand.z) * step(0.0, vRest.z);
      diffuseColor.rgb = mix(diffuseColor.rgb, uBandColor, on);
    }
    // Prints.
    if (uPrint.x > 0.5) {
      float body = step(abs(vRest.x), uPrint.w) ;
      if (uPrint.x < 1.5) {
        diffuseColor.rgb = mix(diffuseColor.rgb, uPrintColor, step(0.5, fract(vRest.y * 22.0)));
      } else if (uPrint.x < 2.5) {
        vec2 cell = fract(vec2(atan(vRest.x, vRest.z) * 5.0 + floor(vRest.y * 30.0) * 0.5, vRest.y * 30.0)) - 0.5;
        diffuseColor.rgb = mix(diffuseColor.rgb, uPrintColor, 1.0 - smoothstep(0.2, 0.26, length(cell)));
      } else if (vRest.z > 0.0) {
        vec2 p = vec2(vRest.x, vRest.y - uPrint.y) / uPrint.z;
        float shape;
        if (uPrint.x < 3.5) {
          p.y += 0.1;
          float a = p.x * p.x + pow(p.y * 1.15 - sqrt(abs(p.x)) * 0.78, 2.0);
          shape = 1.0 - smoothstep(0.5, 0.56, a);
        } else {
          float ang = atan(p.x, p.y);
          float r = length(p);
          float spoke = cos(floor(0.5 + ang / 1.2566) * 1.2566 - ang) * r;
          shape = 1.0 - smoothstep(0.34, 0.38, spoke + (r - spoke) * 0.0 + abs(sin(ang * 2.5)) * r * 0.42);
        }
        diffuseColor.rgb = mix(diffuseColor.rgb, uPrintColor, shape * body);
      }
    }`;

const SKIN_GLSL = `
    // Skin is never one flat colour: a faint mottle, and pores that catch the light.
    float mottle = hearthNoise(vRest * 420.0) * 0.6 + hearthNoise(vRest * 1300.0) * 0.4;
    float pores = hearthNoise(vRest * 3800.0);
    float poresNear = hearthNear(vRest.y * 2400.0);
    diffuseColor.rgb *= 1.0 + (mottle - 0.5) * 0.04 + (pores - 0.5) * 0.012 * poresNear;
    hearthBump = (pores - 0.5) * 0.16 * poresNear + (mottle - 0.5) * 0.06;
    if (uFreckles > 0.0) {
      // Freckles scatter across the nose and cheeks, each a different size and strength.
      vec3 cell = vRest * 470.0;
      vec3 id = floor(cell);
      vec3 at = fract(cell) - 0.5;
      float pick = hearthHash(id);
      vec3 jitter = vec3(hearthHash(id + 7.0), hearthHash(id + 13.0), hearthHash(id + 29.0)) - 0.5;
      float spot = 1.0 - smoothstep(0.1 + pick * 0.14, 0.22 + pick * 0.14, length(at - jitter * 0.5));
      // (Kept to the bridge and the tops of the cheeks: spread wider they reached the lids and the jaw.)
      float cheeks = exp(-(pow(abs(vRest.x) - 0.03, 2.0) * 1.3 + pow(vRest.y - 0.08, 2.0) * 1.6) / 0.0007);
      float nose = exp(-(vRest.x * vRest.x + pow(vRest.y - 0.085, 2.0)) / 0.0004);
      float where = clamp(cheeks + nose, 0.0, 1.0) * step(0.03, vRest.z);
      where *= where;
      float on = step(1.0 - uFreckles * 0.75, hearthHash(id + 3.0));
      // On deeper skin a freckle is only a little darker and browner than the skin, and fainter: the
      // same orange read there as a rash.
      float fair = smoothstep(0.08, 0.35, dot(diffuseColor.rgb, vec3(0.33)));
      vec3 fleck = mix(vec3(0.72, 0.64, 0.6), vec3(0.62, 0.42, 0.3), fair);
      diffuseColor.rgb = mix(diffuseColor.rgb, diffuseColor.rgb * fleck, spot * on * where * mix(0.45, 0.75, fair));
    }`;

// Light that enters skin comes out a little past where it fell, and reddened: each sun's light
// wraps round the turn of a form into a warm band, so the shadow side of a face or an arm never
// falls straight to grey. (A wrapped Lambert term, added over the plain one, tinted blood-warm.)
const SKIN_WRAP = `
    #if NUM_DIR_LIGHTS > 0
    {
      vec3 wrapLight = vec3(0.0);
      for (int i = 0; i < NUM_DIR_LIGHTS; i++) {
        float ndl = dot(normal, directionalLights[i].direction);
        float wrapped = max(0.0, (ndl + 0.55) / 1.55);
        wrapLight += directionalLights[i].color * max(0.0, wrapped * wrapped - max(ndl, 0.0) * 0.82);
      }
      reflectedLight.directDiffuse += wrapLight * BRDF_Lambert(diffuseColor.rgb) * vec3(0.55, 0.26, 0.16) * (1.0 - scalpCov);
    }
    #endif`;

// A hem has four sides that swing, and the whole skirt turns about the hips with
// the legs under it: the front with the thigh that is further forward, the back
// with the one further back. Seated, the front lies along the lap and hangs down
// again past the knees, while the back and sides stay round the seat and fold
// forward where they meet it, gathered in to the width of the hips.
// uSway[4]: front angle, back angle, height of the hip joints; uSway[5]: their depth, the
// thigh's length, and how far the seat is below them; uSway[6].x: the half-width of the seat,
// .y: how far the top of the thigh stands out from the hip joints, with the cloth on it; .z: the hip joints' distance from the middle.
const CLOTH_TURN = `
      float hemHang = clamp((uSwayFrom - position.y) / uSwayLength, 0.0, 1.0);
      float hemFront = smoothstep(-0.03, 0.06, position.z - uSway[5].x);
      float hemSit = smoothstep(0.8, 1.3, -uSway[4].y);
      float hemAngle = mix(uSway[4].y, uSway[4].x, hemFront) * smoothstep(0.02, 0.3, hemHang);
      float hemPast = hemFront * smoothstep(uSway[5].y - 0.03, uSway[5].y + 0.03, uSway[4].z - position.y);
      float hemTurn = hemAngle * (1.0 - hemPast) * mix(1.0, hemFront, hemSit);
      float hemC = cos(hemTurn);
      float hemS = sin(hemTurn);
      objectNormal = vec3(objectNormal.x, objectNormal.y * hemC - objectNormal.z * hemS, objectNormal.y * hemS + objectNormal.z * hemC);`;

const CLOTH_SWAY = `
      float front = smoothstep(-0.02, 0.07, position.z);
      float back = smoothstep(0.02, -0.07, position.z);
      float left = smoothstep(0.0, 0.12, position.x);
      float right = smoothstep(0.0, -0.12, position.x);
      float total = front + back + left + right + 0.0001;
      transformed += (uSway[0] * front + uSway[1] * back + uSway[2] * left + uSway[3] * right) / total * (hemHang * hemHang) * 0.7;
      // Seated, the back and sides fold forward along the seat, keeping their length.
      vec3 hemFold = transformed;
      float hemUnder = max(0.0, uSway[4].z - uSway[5].z - hemFold.y);
      hemFold.y += hemUnder;
      hemFold.z += hemUnder;
      hemFold.x = mix(hemFold.x, clamp(hemFold.x, -uSway[6].x, uSway[6].x), smoothstep(0.0, 0.05, hemUnder));
      vec2 hemArm = vec2(transformed.y - uSway[4].z, transformed.z - uSway[5].x);
      // Seated, the lap lies close over the thighs (the bell stood well out from them):
      // anything further out than the thigh's top is drawn most of the way down onto it.
      float hemOver = max(0.0, hemArm.y - uSway[6].y);
      hemArm.y -= hemOver * 0.75 * hemSit * smoothstep(0.02, 0.2, hemHang);
      // Between the thighs nothing holds it up: it sags there toward the knees.
      float hemGap = 1.0 - smoothstep(0.0, uSway[6].z * 1.3, abs(transformed.x));
      hemArm.y -= uSway[6].y * 0.55 * hemGap * hemSit * hemFront * smoothstep(0.1, 0.6, hemHang);
      // (Below the knee the front drops straight down from where the knee has gone.)
      float hemExcess = max(0.0, -hemArm.x - uSway[5].y) * hemFront;
      hemArm.x += hemExcess;
      float hemCp = cos(hemAngle);
      float hemSp = sin(hemAngle);
      transformed.y = uSway[4].z + hemArm.x * hemCp - hemArm.y * hemSp - hemExcess;
      transformed.z = uSway[5].x + hemArm.x * hemSp + hemArm.y * hemCp;
      transformed.x = mix(transformed.x, clamp(transformed.x, -uSway[6].x, uSway[6].x), hemSit * smoothstep(0.05, 0.4, hemHang));
      transformed = mix(transformed, hemFold, hemSit * (1.0 - hemFront));`;

// Locks of hair: soft, low-contrast strands drawn along each lock. Roots are
// darker, each lock is shadowed at its edges and underneath where its
// neighbours overlap it, and the ends thin out (hashed alpha) into wisps.
const LOCK_GLSL = `
    float across = vStrand.x;
    float along = vStrand.y;
    float edge = abs(vStrand.z);
    float outside = vStrand.w;
    float lockSeed = vLock.x;
    float coiled = step(vLock.z, -0.5);
    // Broad soft bands across each clump: a few wide lighter and darker stripes, the
    // way a clump of hair gathers into sub-locks.
    float clump = hearthNoise(vec3(across * 380.0 + lockSeed * 91.0, along * 1.2, lockSeed * 13.0));
    // Many hair-fine strands combed along the lock: thin, closely spaced dark lines and a
    // few brighter single hairs, each of its own weight. They meander slowly across as they
    // go, all together, so they follow the flow of the clump and never line up into ribbing.
    // (Only a little: hair runs straight and parallel along its clump; strands that wander far read as woodgrain.)
    // (Drawn by the angle round the lock, not its width in metres: the width changes from ring to
    // ring, and across each quad's diagonal that would kink every line into a zigzag.)
    float acrossS = vStrand.z * mix(0.012, 0.02, uHairLong);
    float wander = hearthNoise(vec3(acrossS * 260.0 + lockSeed * 37.0, along * 4.0, lockSeed * 5.0)) * mix(0.5, 0.45, uHairLong)
      + hearthNoise(vec3(acrossS * 90.0 + lockSeed * 11.0, along * 1.5, lockSeed * 9.0)) * mix(0.9, 0.7, uHairLong);
    // Strands of uneven spacing: the spacing itself wanders across the lock, so the lines
    // bunch and spread instead of running as an even ruled field.
    // (Fine: about a pixel or two apart seen close, so the hair is drawn in single strands, not brush streaks.)
    float pitch = mix(0.00068, 0.00056, uHairLong);
    float bunch = hearthNoise(vec3(acrossS * 150.0 + lockSeed * 23.0, along * 1.6, lockSeed * 29.0));
    float strandAt = acrossS / pitch + wander + bunch * mix(1.5, 1.1, uHairLong);
    float strandId = floor(strandAt);
    float strandF = fract(strandAt);
    // (Faded out only where a strand would be finer than a couple of pixels, so it never shimmers.)
    // (Nor where the lock runs toward the eye, seen end-on: there the strands and the rings
    // between them crowd into a grid, so the lock keeps only its broad tone.)
    float endOn = 1.0 - smoothstep(0.004, 0.012, fwidth(along) * mix(1.0, 0.45, uHairLong));
    float lineNear = (1.0 - smoothstep(0.3, 0.58, fwidth(strandAt))) * endOn;
    float weight = hearthNoise(vec3(strandId * 1.7 + lockSeed * 31.0, along * 3.0, lockSeed * 17.0));
    // Crisp hair-fine lines: a thin dark groove and, beside it on some strands, a thin bright hair.
    // (Their edges are drawn soft by at least a pixel, so a line running across the pixels never breaks into steps.)
    float strandAA = fwidth(strandAt);
    float darkLine = smoothstep(max(mix(0.22, 0.2, uHairLong), 0.04 + strandAA * 1.8), 0.04, abs(strandF - 0.5)) * smoothstep(0.25, 0.6, weight);
    float lightLine = smoothstep(max(0.12, 0.02 + strandAA * 1.8), 0.02, abs(strandF - 0.16)) * smoothstep(0.45, 0.8, weight);
    // (On hanging hair a few single strands are a good deal lighter: stray bright hairs that catch the light.)
    lightLine *= 1.0 + uHairLong * 0.8 * smoothstep(0.86, 0.95, weight);
    // A second, finer set between them, for when the hair is seen close.
    float fineAt = acrossS / (pitch * 0.5) + wander * 2.2 + 0.37;
    float fineNear = (1.0 - smoothstep(0.22, 0.42, fwidth(fineAt))) * endOn;
    float fineW = hearthNoise(vec3(floor(fineAt) * 2.3 + lockSeed * 7.0, along * 4.0, lockSeed * 3.0));
    float fineLine = smoothstep(max(0.18, 0.02 + fwidth(fineAt) * 1.1), 0.02, abs(fract(fineAt) - 0.5)) * smoothstep(0.35, 0.8, fineW);
    // The lines are strong in some sub-locks and almost gone in others, so they break up
    // into clumps rather than covering the hair evenly.
    float show = mix(1.0, 0.7 + 0.5 * smoothstep(0.25, 0.75, bunch), uHairLong);
    float lines = 0.5 + ((lightLine * 0.95 - darkLine * 0.85) * 0.5 * lineNear - fineLine * mix(0.2, 0.42, uHairLong) * fineNear) * show;
    // How far off hanging hair is seen (by the size of a pixel on it): from across a room its strands,
    // sub-locks and per-lock shading fade into one soft glossy mass with broad highlights, never streaks.
    float hairFar = uHairLong * smoothstep(0.0009, 0.0024, length(fwidth(vRest)));
    // From further off, where the lines are too fine to draw, the hair keeps a faint grain.
    // (At the lines' own average tone, a shade under the middle: where a lock is seen end-on and
    // its lines drop out it would otherwise show as a pale, blank facet among the strands.)
    float grain = hearthNoise(vec3(across * 1400.0 + lockSeed * 40.0, along * 3.0, lockSeed * 3.0));
    lines = mix(0.455 + (grain - 0.5) * 0.35, lines, max(lineNear, 0.0));
    lines = 0.47 + (lines - 0.47) * (1.0 - 0.9 * hairFar);
    clump = 0.5 + (clump - 0.5) * (1.0 - 0.85 * hairFar);
    bunch = 0.5 + (bunch - 0.5) * (1.0 - 0.85 * hairFar);
    // Light hair shows its strands and the shadows between its locks more, or it reads as one flat pale.
    float lockFair = smoothstep(0.2, 0.55, dot(diffuseColor.rgb, vec3(0.3, 0.59, 0.11)));
    // Sub-locks: a few broad lighter and darker bands across each clump, the way hair gathers.
    // (Long and straight along the clump, and clear: light and dark bands of hair, as in a groomed lock.)
    // (On hanging hair all of this is quiet: seen from across a room, strong strand and clump bands read
    // as a crimped, streaky texture, where the references show one soft glossy mass.)
    float sub = (bunch - 0.5) * mix(0.0, 0.04, uHairLong);
    // (Hanging hair's strand lines are quieter still, fair hair most: at full-body distance they read as
    // fine vertical streaks across the fall.)
    diffuseColor.rgb *= 0.9 + sub + (0.07 + 0.05 * lockFair) * mix(1.0, 0.3, uHairLong) * (clump - 0.5) + (mix(0.62, 0.3, uHairLong) + 0.16 * lockFair * (1.0 - 0.85 * uHairLong)) * (lines - 0.5);
    // Each clump is lit as a rounded tube: a lighter band down its middle, deeper toward its
    // sides where it tucks under the next one, so the big forms read first and the strands second.
    float tube = mix(1.0 - edge * edge, 0.8, 0.85 * hairFar);
    // (On hanging hair only a little, so from across a room each lock is not a stripe of its own.)
    diffuseColor.rgb *= mix(1.0, mix(mix(0.95, 0.945, uHairLong), mix(1.02, 1.015, uHairLong), tube) - (mix(0.04, 0.03, uHairLong) + 0.05 * lockFair * (1.0 - 0.8 * uHairLong)) * smoothstep(0.7, 1.0, edge) * (1.0 - 0.8 * hairFar), 1.0 - coiled);
    diffuseColor.rgb *= mix(0.88, 1.0, smoothstep(-0.9, 0.4, outside));
    // Roots are darker; ends catch a little more light.
    // (Only on hanging hair: on a short cut every tuft's root lies beside another's end, and
    // shading along each one would show them all as separate scales.)
    float rootIn = mix(1.0, smoothstep(0.0, max(vLock.z, 0.001) * 1.3, along), uHairLong);
    // (Fine hairline wisps fade in instead, and keep their colour.)
    rootIn = max(rootIn, 0.5 * step(0.5, vLock.z));
    // The ends are the same tone as the body, a shade deeper at the very tips, never paler.
    diffuseColor.rgb *= mix(0.86, 1.0, rootIn) * (1.0 - 0.07 * uHairLong * smoothstep(0.7, 1.0, along));
    // Hanging hair is a shade deeper at its roots along the part, fair hair most, so the part reads as a line.
    // (Fair hair most of all, and over a longer stretch: light hair is visibly darker and warmer at its roots.)
    diffuseColor.rgb *= 1.0 - uHairLong * (0.12 + 0.2 * lockFair) * smoothstep(mix(0.07, 0.13, lockFair), 0.0, along) * (1.0 - coiled);
    diffuseColor.rgb *= mix(vec3(1.0), vec3(0.94, 0.86, 0.74), uHairLong * lockFair * smoothstep(0.12, 0.0, along) * (1.0 - coiled));
    // Ends and edges thin out; hairline wisps fade in from the skin.
    // (A blunt cut, soft near 0, stays solid to its end: a neat edge, never faded points.)
    // (On hanging hair the sides of a lock thin out before its middle, so even a broad end fades to a soft point, never a cut band.)
    // (And each sub-lock across it ends at its own length, so a fading end is a ragged comb of clumps:
    // faded evenly across, the blended ends showed as pale see-through rectangles hung below the hem.)
    // (By a slow wave across the lock, a little: each sub-lock at a length of its own read as a saw-toothed
    // hem of spikes.)
    float endAt = hearthNoise(vec3(acrossS * 40.0 + lockSeed * 13.0, 0.5, lockSeed * 7.0));
    float alongT = min(1.0, along + (0.14 * edge * edge + 0.16 * (endAt - 0.5)) * vLock.w * uHairLong * (1.0 - coiled));
    // (Hanging hair that fades at all fades right out by its end: left a quarter solid, every lock ended
    // in a pale see-through block cut square across at the end of its strip.)
    float fadeTo = mix(0.9, 0.5, coiled) * mix(smoothstep(0.0, 0.25, vLock.w), 1.0, coiled);
    fadeTo = mix(fadeTo, 1.0, uHairLong * (1.0 - coiled) * step(0.0001, vLock.w));
    float thin = 1.0 - smoothstep(mix(0.97, 0.8, vLock.w), 1.0, alongT) * fadeTo;
    // Every lock fades in from nothing at its root, so where it starts out from under the
    // hair over it there is no edge to see; the rows that make the part start nearly solid.
    float rootAlpha = vLock.z < 0.025 ? 0.5 : 0.0;
    thin *= mix(1.0, mix(rootAlpha, 1.0, smoothstep(0.0, max(vLock.z, 0.001), along)), step(0.0001, vLock.z));
    // Fine hairline wisps are finer than a pixel from any distance: there they fade away
    // instead of scattering single bright pixels round the hairline.
    float pixel = length(fwidth(vRest));
    thin *= mix(1.0, 1.0 - smoothstep(0.0007, 0.0018, pixel), step(0.5, vLock.z));
    // On a short cut the sides of each tuft thin out into separate hairs too, so where a tuft
    // lies along the hairline its side is a soft, broken edge over the short hair, not a cut.
    // Every lock's sides break up into separate strands, combed along it: where one lock lies
    // over another, or over the skin at the hairline, its edge is a soft comb of hairs, never a cut.
    // (Broken by streaks that run along the lock, so the edge is a comb of strands, not a band.)
    // (Each clump is a solid shape with a clean rounded side: the strands are drawn on its
    // surface, never cut into its outline, so overlapping clumps meet in neat edges.)
    // Near the hairline every lock fades in by where it lies, not by how far along it is, so the
    // edge of the hair is one soft line running with the painted hairline, broken into single
    // hairs, never a row of lock ends. (vEdge: 0 for full hair, 1 at the line itself.)
    float edgeIn = (1.0 - vEdge) * 1.5 - 0.5 * (0.35 + 0.65 * weight);
    // (Seen edge-on, at the outline of the head, the fading hair would stand off the skin as a
    // scatter of dots against the sky: there the painted line alone makes the edge.)
    float edgeFacing = abs(dot(normalize(vNormal), normalize(vViewPosition)));
    edgeIn -= 0.9 * vEdge * (1.0 - smoothstep(0.12, 0.45, edgeFacing));
    float edgeA = smoothstep(0.0, 0.45, edgeIn);
    // (The solid pass stops only where the hair is nearly full, so its hard cut lies under the
    // blended fade and never shows as a jagged edge.)
    #ifdef USE_ALPHATEST
    edgeA = step(0.94, edgeA);
    #endif
    thin *= mix(1.0, edgeA, step(0.0001, vEdge));
    diffuseColor.a *= thin;
    // (The strands break up the sheen strongly, so they show on dark hair, where colour alone barely can.)
    hairGlint = clamp(0.5 + (lines - 0.5) * 2.4 + (clump - 0.5) * 0.3, 0.0, 1.0) * smoothstep(0.0, 0.25, along) * (0.75 + 0.35 * tube);
    // (Only the faintest tilt: the strands are colour and sheen, not carved relief.)
    hearthBump = (lines - 0.5) * 0.05 * lineNear * (1.0 - uHairLong);`;

// One soft highlight band across the strands, following the lock's direction
// round the head, and a broader tinted one below it (after Kajiya and Kay).
const LOCK_LIGHT = `
  #if NUM_DIR_LIGHTS > 0
  {
    // The highlight follows the fall of the hair over the head as a whole, not each
    // lock's own direction, so it runs as one soft band across many locks.
    vec3 hairT = normalize(vHairT);
    vec3 hairDown = normalize((viewMatrix * vec4(0.0, -1.0, 0.0, 0.0)).xyz);
    vec3 hairFlow = hairDown - normal * dot(hairDown, normal);
    float flowSize = length(hairFlow);
    if (flowSize > 0.0001) {
      // On the top of the head, where the fall of the hair is not defined, each lock's own direction leads.
      hairFlow /= flowSize;
      // (Hanging hair only: on a short cut, turning each tuft to run down the head flipped it round the
      // crown, where the tufts run up and back, and the shifted highlight drew a dark disc round the whorl.)
      hairT = normalize(mix(hairT * mix(1.0, sign(dot(hairT, hairFlow) + 0.0001), uHairLong), hairFlow, 0.4 * uHairLong * smoothstep(0.1, 0.5, flowSize)));
    }
    float shiftJitter = (hearthNoise(vRest * vec3(90.0, 12.0, 90.0)) - 0.5) * 0.6;
    vec3 t1 = normalize(hairT + normal * (uHairShift.x + shiftJitter * 0.05));
    vec3 t2 = normalize(hairT + normal * (uHairShift.y + shiftJitter * 0.05));
    vec3 hairSpec = vec3(0.0);
    // Fair hair's sheen takes its own colour; dark hair's is a cool soft white, a little stronger, so its shape still reads.
    float hairLum = dot(diffuseColor.rgb, vec3(0.3, 0.59, 0.11));
    float hairFair = smoothstep(0.04, 0.35, hairLum);
    // (Never a grey or silver sheen: even on dark hair it carries some of the hair's own hue.)
    vec3 hairHue = diffuseColor.rgb / max(0.0001, max(diffuseColor.r, max(diffuseColor.g, diffuseColor.b)));
    // (Dark hair's sheen is a soft warm-neutral grey, one band, never blue.)
    // (Warm, tinted with the hair's own hue, and softer on dark hair, so it never reads as a dusty grey streak.)
    vec3 hairTint = mix(mix(vec3(0.3, 0.285, 0.27), hairHue * 0.4, 0.6) * mix(0.68, 1.0, hairFair), diffuseColor.rgb * 2.4, 0.7 * hairFair);
    // (A short cut is one close, smooth dome: on dark hair a full sheen over it reads as grey hair.)
    // (Hanging hair keeps that damping too unless it is fair: a full sheen over black hair reads ash-brown.)
    hairTint *= mix(0.55 + 0.45 * hairFair, 1.0, uHairLong * hairFair);
    // Near-black hair: the bands are much fainter, so it reads black with a soft gloss.
    // (Hanging near-black hair keeps more of its sheen, or a bob's back reads as one featureless black mass.)
    float hairDark = mix(mix(0.35, 0.6, uHairLong), 1.0, smoothstep(0.02, 0.06, hairLum));
    for (int i = 0; i < NUM_DIR_LIGHTS; i++) {
      vec3 L = directionalLights[i].direction;
      vec3 H = normalize(L + geometryViewDir);
      float d1 = dot(t1, H);
      float d2 = dot(t2, H);
      float s1 = pow(max(0.0, 1.0 - d1 * d1), uHairShine.x);
      float s2 = pow(max(0.0, 1.0 - d2 * d2), uHairShine.y);
      float lit = smoothstep(-0.1, 0.5, dot(normal, L));
      // A third, very broad lobe: the soft gloss that keeps the form of dark hair readable
      // all the way down, where the narrow band does not reach.
      float s3 = pow(max(0.0, 1.0 - d2 * d2), 2.5) * smoothstep(-0.2, 0.6, dot(normal, L));
      // (Fair hair's sheen is stronger: on light hair it is the band of light that shows its form.)
      hairSpec += directionalLights[i].color * lit * hairDark * (s1 * uHairShine.z * (1.0 + 0.7 * uHairLong) * (1.0 + 0.55 * hairFair * hairFair) * hairTint + s2 * uHairShine.w * diffuseColor.rgb * 2.0);
      hairSpec += directionalLights[i].color * s3 * mix(vec3(0.008, 0.009, 0.011), diffuseColor.rgb * 0.25, hairFair);
      // On hanging hair, a soft broad sheen band across the crown, under the crisp one, tinted with the hair's own colour.
      float s4 = pow(max(0.0, 1.0 - d1 * d1), 14.0) * smoothstep(0.0, 0.6, dot(normal, L));
      hairSpec += directionalLights[i].color * s4 * uHairLong * mix(hairHue * 0.08, diffuseColor.rgb * 0.8, hairFair) * (0.6 + 0.4 * hairFair);
    }
    // Where the surface turns faster than a pixel can show (thin lock edges seen from afar), the
    // highlight would land on single pixels as glitter: there it fades.
    float turning = length(fwidth(normal));
    hairSpec *= 1.0 - smoothstep(0.15, 0.6, turning);
    // Coils catch the light in many small turns: their sheen is softer, so they do not glitter.
    hairSpec *= 1.0 - 0.45 * step(vLock.z, -0.5);
    reflectedLight.directSpecular += hairSpec * mix(0.6 + 0.8 * hairGlint, 0.6 + 0.8 * hairGlint, uHairLong) * vLockShade * (1.0 - 0.4 * uHairLong * smoothstep(0.4, 0.95, vStrand.y));
  }
  #endif`;

// The body of a short cut: a fine brushed grain, running back over the top of the head and
// down the sides, so the hair between the tufts reads as short hair, not a smooth cap.
const GRAIN_GLSL = `
    vec3 grainN = normalize(vRest - vec3(0.0, 0.12, -0.012));
    float grainTop = smoothstep(0.3, 0.7, grainN.y);
    vec3 grainAt = mix(vec3(2300.0, 170.0, 2300.0), vec3(2300.0, 2300.0, 170.0), grainTop);
    float grainV = hearthNoise(vRest * grainAt) * 0.6 + hearthNoise(vRest * grainAt * 2.0 + 3.0) * 0.4;
    float grainNear = hearthNear(vRest.x * 2300.0 + vRest.y * 2300.0 + vRest.z * 2300.0);
    diffuseColor.rgb *= 1.0 + (grainV - 0.5) * 0.4 * grainNear;
    hearthBump = (grainV - 0.5) * 0.08 * grainNear;`;

/**
 * Hair painted on the scalp: under every style the skin of the scalp takes the
 * colour of dense short hair, which thins out at the hairline (a per-vertex
 * distance inside it, the attribute scalpLine) into fine hairs over the skin.
 */
export type Scalp = {
  /** The colour of the short hair at the roots. */
  color: THREE.Color;
  /** How fully it covers the skin inside the line: 1 for hair, less for stubble. */
  cover: number;
  /** How far inside the line the hair is full, in metres. */
  soft: number;
  /** How far the finest hairs at the edge reach out past the line, in metres. */
  reach: number;
  /** How much light it scatters back out of its shadows, 1 for the usual. */
  glow?: number;
};

// The scalp under the hair: a soft hairline of fine short hairs fading into the skin,
// dense short hair inside it, with a faint grain along the way it grows.
const SCALP_GLSL = `
    float scalpD = vScalp;
    // The line wanders a little, as a real hairline does.
    float scalpWob = (hearthNoise(vRest * 140.0) - 0.5) * 0.0026 + (hearthNoise(vRest * 420.0) - 0.5) * 0.0012;
    // Fine hairs: streaks that run up from the line, the way short hair grows.
    vec3 scalpAt = vRest * vec3(1500.0, 230.0, 1500.0);
    float scalpHairs = hearthNoise(scalpAt) * 0.65 + hearthNoise(scalpAt * 2.1 + 7.0) * 0.35;
    float scalpNear = hearthNear(vRest.x * 1500.0 + vRest.z * 1500.0);
    float scalpEdge = scalpD + scalpWob + (scalpHairs - 0.5) * uScalp.w * 2.2 * mix(0.5, 1.0, scalpNear);
    scalpCov = smoothstep(-uScalp.w, uScalp.z, scalpEdge) * uScalp.y * step(0.5, uScalp.x);
    vec3 scalpTone = uScalpColor * (0.88 + 0.24 * mix(0.5, scalpHairs, scalpNear));
    // Stubble (cover under 1) is a stipple of hair ends with skin between them: dark dots,
    // large enough to read from across a room, finer and sparser toward the line.
    float stubble = 1.0 - step(0.985, uScalp.y);
    // (One fine, even grain: from further off it settles to one even tone, never blotches.)
    // (Fine and soft: the cut ends of single hairs, a third the size of a freckle, so close up it is
    // an even stubble and from across a room one even tone, never a sandpaper speckle.)
    // (A little coarser, with a little skin between the hairs, so a buzz reads as even stubble close
    // up rather than a painted cap.)
    float stubDots = hearthNoise(vRest * 1900.0) * 0.6 + hearthNoise(vRest * 3800.0 + 5.0) * 0.4;
    float stubNear = hearthNear(vRest.x * 1900.0 + vRest.y * 1900.0 + vRest.z * 1900.0);
    float stubDot = mix(0.5, smoothstep(0.3, 0.7, stubDots), stubNear);
    // (Low contrast between the dots, so the stubble is one even tone all over, never a speckled patch.)
    scalpTone = mix(scalpTone, mix(diffuseColor.rgb, scalpTone * 0.82, 0.86) * (0.72 + 0.36 * stubDot), stubble);
    // Thinner toward the edge, where the skin shows between the hairs.
    // (Stubble already shows the skin between its dots: there the edge only thins, it never pales.)
    scalpTone = mix(scalpTone, mix(scalpTone, diffuseColor.rgb, mix(0.3, 0.08, stubble)), 1.0 - smoothstep(0.0, uScalp.z * 1.2, scalpEdge));
    diffuseColor.rgb = mix(diffuseColor.rgb, scalpTone, scalpCov);
    // Light passes into short hair and scatters back out of it, so where the tufts above shade
    // it, it stays the colour of the hair rather than falling to black.
    // (More under a short cut, where the tufts over it would otherwise leave it a dark band.)
    scalpGlow = scalpTone * scalpCov * 0.22 * uScalp.x;
    hearthBump = mix(hearthBump, (scalpHairs - 0.5) * 0.12 * scalpNear + (stubDots - 0.5) * 0.1 * stubNear * stubble, scalpCov);`;

/**
 * Facial hair painted on the skin: per vertex, how fully a style covers it (the attribute
 * beardCover, worked out in facepaint.ts from the head's plan); here, the hair drawn there.
 */
export type Beard = {
  color: THREE.Color;
  /** 1 for a grown beard; less for stubble, a stipple of hair ends with skin between them. */
  cover: number;
};

// Facial hair: short hairs that lie down and forward, thinning at the edge of their region into
// single hairs; stubble is the cut ends of hairs, a fine even stipple with skin between.
const BEARD_GLSL = `
    float beardD = vBeard;
    if (beardD > 0.001) {
      vec3 beardAt = vRest * vec3(1300.0, 420.0, 1300.0);
      float beardHairs = hearthNoise(beardAt) * 0.6 + hearthNoise(beardAt * 2.3 + 11.0) * 0.4;
      float beardNear = hearthNear(vRest.x * 1300.0 + vRest.z * 1300.0);
      float beardDots = hearthNoise(vRest * 2100.0) * 0.6 + hearthNoise(vRest * 4200.0 + 5.0) * 0.4;
      float dotNear = hearthNear(vRest.x * 2100.0 + vRest.y * 2100.0 + vRest.z * 2100.0);
      // The edge breaks up into single hairs rather than stopping in a line.
      float beardEdge = beardD + (mix(0.5, beardHairs, beardNear) - 0.5) * 0.7;
      float stubbly = 1.0 - step(0.985, uBeard.y);
      beardCov = smoothstep(0.25, 0.75, beardEdge) * mix(1.0, 0.92, stubbly);
      vec3 beardTone = uBeardColor * (0.82 + 0.32 * mix(0.5, beardHairs, beardNear));
      float beardDot = mix(0.5, smoothstep(0.3, 0.7, beardDots), dotNear);
      // Stubble: the skin shows between the hair ends, so it is a darkening of the skin toward the
      // hair's colour, one even tone from across a room.
      vec3 stubTone = mix(diffuseColor.rgb, beardTone * 0.85, uBeard.y) * (0.78 + 0.3 * beardDot);
      beardTone = mix(beardTone, stubTone, stubbly);
      diffuseColor.rgb = mix(diffuseColor.rgb, beardTone, beardCov);
      beardCov *= mix(1.0, uBeard.y, stubbly);
      hearthBump = mix(hearthBump, (beardHairs - 0.5) * 0.14 * beardNear + (beardDots - 0.5) * 0.1 * dotNear * stubbly, beardCov);
    }`;

// Makeup in colours of its own (facepaint.ts, FacePainting.over), laid over the skin with its alpha,
// placed as the face's painting is, but worn on the lid itself (the attribute overMask): eyeshadow
// and liner stay on the lid as it rolls up open and comes down in a blink.
const OVER_GLSL = `
    vec4 overPaint = texture2D(uOver, vFaceUv);
    diffuseColor.rgb = mix(diffuseColor.rgb, overPaint.rgb, overPaint.a * vOverMask);`;

type Options = { weave?: Weave; detail?: ClothDetail; sway?: Sway; skin?: boolean; freckles?: number; face?: THREE.Texture | null; locks?: boolean; long?: boolean; scalp?: Scalp; headSpace?: boolean; grain?: boolean; beard?: Beard; over?: THREE.Texture | null };

/** Add position-based drawing and sway to a standard surface. */
function decorate<T extends THREE.Material>(material: T, options: Options): T {
  const { weave = "plain", detail, sway, skin, locks, grain } = options;
  const hasDetail = Boolean(detail);
  const draws = weave !== "plain" || hasDetail || skin || locks || grain;
  if (!draws && !sway) return material;

  const rows = [-99, -99, -99, -99];
  detail?.rows?.slice(0, 4).forEach((y, i) => {
    rows[i] = y;
  });
  // (Live: a skirt hides its hem's stitching seated, where its lap shape no longer hangs at that height.)
  material.userData.rows = rows;
  const kinds = { stripes: 1, dots: 2, heart: 3, star: 4 } as const;
  const print = detail?.print;
  const uniforms: Record<string, THREE.IUniform> = {
    uRows: { value: rows },
    uSeam: { value: detail?.seam ?? 0 },
    uSeamTop: { value: 9 },
    uBand: { value: detail?.band ? new THREE.Vector3(detail.band.lo, detail.band.hi, detail.band.skip) : new THREE.Vector3(0, 0, 0) },
    uBandColor: { value: detail?.band?.color ?? new THREE.Color() },
    uJeans: { value: detail?.jeans ? new THREE.Vector4(detail.jeans.band, detail.jeans.crotch, detail.jeans.front, 1) : new THREE.Vector4(0, 0, 0, 0) },
    uJeans4: { value: new THREE.Vector2(detail?.jeans?.side ?? 0, detail?.jeans?.back ?? 0) },
    uThread: { value: detail?.thread ? new THREE.Vector4(detail.thread.r, detail.thread.g, detail.thread.b, 1) : new THREE.Vector4(0, 0, 0, 0) },
    uPrint: { value: print ? new THREE.Vector4(kinds[print.kind], print.y, print.size, print.half) : new THREE.Vector4(0, 0, 1, 0) },
    uPrintColor: { value: print?.color ?? new THREE.Color("#ffffff") },
    uFreckles: { value: options.freckles ?? 0 },
    uFace: { value: options.face ?? null },
    uOver: { value: options.over ?? null },
    uLidBlink: { value: 0 },
    uSway: { value: sway?.offsets.length ? sway.offsets : [new THREE.Vector3()] },
    ...rigShaderUniforms(sway?.rig),
    uSwayFrom: { value: sway?.from ?? 0 },
    uSwayLength: { value: sway?.length ?? 1 },
    uHairShift: { value: new THREE.Vector2(0.12, -0.18) },
    uHairLong: { value: options.long ? 1 : 0 },
    uHairShine: { value: new THREE.Vector4(48, 8, 0.22, 0.08) },
    uScalp: { value: new THREE.Vector4(options.scalp ? (options.scalp.glow ?? 1) : 0, options.scalp?.cover ?? 0, options.scalp?.soft ?? 0.004, options.scalp?.reach ?? 0.002) },
    uScalpColor: { value: options.scalp?.color ?? new THREE.Color() },
    uBeard: { value: new THREE.Vector2(options.beard ? 1 : 0, options.beard?.cover ?? 0) },
    uBeardColor: { value: options.beard?.color ?? new THREE.Color() },
  };
  const beard = Boolean(options.beard);
  const overPaint = Boolean(options.face && options.over);

  const rigged = sway?.kind === "hair" && Boolean(sway.rig);
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, uniforms);
    let vertex = shader.vertexShader.replace("#include <common>", `#include <common>\nvarying vec3 vRest;${options.headSpace ? "\nattribute vec3 headRest;\nattribute float mouthShut;\nvarying float vShut;" : ""}\nuniform vec3 uSway[${Math.max(1, sway?.offsets.length ?? 1)}];${rigged ? RIG_DECLARE : ""}\nuniform float uSwayFrom;\nuniform float uSwayLength;${options.face ? "\nattribute vec2 faceUv;\nattribute float faceMask;\nattribute float lidBlink;\nattribute vec4 lidUv;\nattribute float lidMix;\nuniform float uLidBlink;\nvarying vec4 vLidUv;\nvarying float vLidMix;\nvarying float vLidOn;\nvarying vec2 vFaceUv;\nvarying float vFaceMask;" : ""}${options.scalp ? "\nattribute float scalpLine;\nvarying float vScalp;" : ""}${beard ? "\nattribute float beardCover;\nvarying float vBeard;" : ""}${overPaint ? "\nattribute float overMask;\nvarying float vOverMask;" : ""}${locks ? "\nattribute vec4 hairStrand;\nattribute vec4 hairLock;\nattribute vec3 hairTangent;\nattribute float hairEdge;\nvarying float vEdge;\nvarying vec4 vStrand;\nvarying vec4 vLock;\nvarying vec3 vHairT;\nvarying float vLockShade;" : ""}`);
    vertex = vertex.replace(
      "#include <begin_vertex>",
      `#include <begin_vertex>
      vRest = ${options.headSpace ? "headRest;\n      vShut = mouthShut" : "position"};
      ${options.face ? "vFaceUv = faceUv;\n      vLidUv = lidUv;\n      vLidMix = lidMix;\n      vLidOn = uLidBlink * lidBlink;\n      vFaceMask = mix(faceMask, 0.8, vLidOn);" : ""}
      ${options.scalp ? "vScalp = scalpLine;" : ""}
      ${beard ? "vBeard = beardCover;" : ""}
      ${overPaint ? "vOverMask = overMask;" : ""}
      ${locks ? "vStrand = hairStrand;\n      vEdge = hairEdge;\n      vLock = hairLock;\n      vHairT = normalMatrix * " + (rigged ? "rigTurn(hairRigQ, hairTangent)" : "hairTangent") + ";\n      vLockShade = 0.8 + 0.2 * hairLock.y;" : ""}
      ${sway?.kind === "cloth" ? CLOTH_SWAY : rigged ? "transformed = hairRigPos;" : ""}`,
    );
    if (sway?.kind === "cloth") vertex = vertex.replace("#include <beginnormal_vertex>", `#include <beginnormal_vertex>${CLOTH_TURN}`);
    // (Hair is bent first, so its normal turns with it.)
    if (rigged) vertex = vertex.replace("#include <beginnormal_vertex>", `#include <beginnormal_vertex>\n      hairRigDeform(position);\n      objectNormal = rigTurn(hairRigQ, objectNormal);`);
    shader.vertexShader = vertex;
    if (!draws) return;
    let fragment = shader.fragmentShader.replace(
      "#include <common>",
      `#include <common>
      varying vec3 vRest;
      uniform float uRows[4];
      uniform float uSeam;
      uniform float uSeamTop;
      uniform vec3 uBand;
      uniform vec3 uBandColor;
      uniform vec4 uJeans;
      uniform vec2 uJeans4;
      uniform vec4 uThread;
      uniform vec4 uPrint;
      uniform vec3 uPrintColor;
      uniform float uFreckles;
      ${options.face ? "uniform sampler2D uFace;\n      varying vec2 vFaceUv;\n      varying float vFaceMask;\n      varying vec4 vLidUv;\n      varying float vLidMix;\n      varying float vLidOn;" : ""}
      ${options.headSpace ? "varying float vShut;" : ""}
      ${options.scalp ? "varying float vScalp;\n      uniform vec4 uScalp;\n      uniform vec3 uScalpColor;" : ""}
      ${overPaint ? "uniform sampler2D uOver;\n      varying float vOverMask;" : ""}
      ${beard ? "varying float vBeard;\n      uniform vec2 uBeard;\n      uniform vec3 uBeardColor;" : ""}
      ${locks ? "varying float vEdge;\n      varying vec4 vStrand;\n      varying vec4 vLock;\n      varying vec3 vHairT;\n      varying float vLockShade;\n      uniform vec2 uHairShift;\n      uniform vec4 uHairShine;\n      uniform float uHairLong;" : ""}
      float hearthBump = 0.0;
      float paintTone = 1.0;
      float hairGlint = 0.0;
      float scalpCov = 0.0;
      float beardCov = 0.0;
      vec3 scalpGlow = vec3(0.0);
      ${NOISE}`,
    );
    fragment = fragment.replace(
      "#include <color_fragment>",
      `#include <color_fragment>
      {${WEAVE_GLSL[weave]}
      }
      {${hasDetail ? DETAIL_GLSL : ""}
      }
      {${skin ? SKIN_GLSL : ""}
      }
      {${locks ? LOCK_GLSL : ""}
      }
      {${grain ? GRAIN_GLSL : ""}
      }
      {${beard ? BEARD_GLSL : ""}
      }
      {${options.face ? "// The painted face multiplies the skin: mid grey leaves it alone.\n        vec3 paint = texture2D(uFace, vFaceUv).rgb * 2.0;\n        // A closed lid takes the painting of the skin round the closed eye (lidUv in build.ts).\n        if (vLidOn > 0.001) paint = mix(paint, mix(texture2D(uFace, vLidUv.xy).rgb, texture2D(uFace, vLidUv.zw).rgb, vLidMix) * 2.0, vLidOn);\n        diffuseColor.rgb *= mix(vec3(1.0), paint, vFaceMask);\n        paintTone = clamp(dot(mix(vec3(1.0), paint, vFaceMask), vec3(0.3, 0.45, 0.25)), 0.0, 1.0);" : ""}
      }
      {${overPaint ? OVER_GLSL : ""}
      }
      {${options.headSpace ? "// Inside the mouth the skin goes dark, without its sheen or gloss.\n        diffuseColor.rgb *= 1.0 - 0.86 * vShut;\n        paintTone *= 1.0 - vShut;" : ""}
      }
      {${options.scalp ? SCALP_GLSL : ""}
      }`,
    );
    // Light scatters under skin and comes back out warm, so its shadows are never grey.
    if (skin) fragment = fragment.replace("#include <emissivemap_fragment>", "#include <emissivemap_fragment>\n      totalEmissiveRadiance += diffuseColor.rgb * vec3(0.055, 0.014, 0.007) * (1.0 - max(scalpCov, beardCov)) + scalpGlow + diffuseColor.rgb * 0.22 * beardCov;");
    // Where the face is painted dark (lash line, brows, the line between the lips) the skin's
    // sheen and gloss go with it, or dark paint reads as a pale brown film.
    if (options.face || options.headSpace)
      fragment = fragment.replace(
        "#include <lights_physical_fragment>",
        "#include <lights_physical_fragment>\n      #ifdef USE_SHEEN\n      material.sheenColor *= paintTone * paintTone;\n      #endif\n      #ifdef USE_CLEARCOAT\n      material.clearcoat *= paintTone;\n      #endif\n      material.specularF90 *= paintTone * paintTone;\n      material.specularColor *= paintTone;",
      );
    // Hair on the scalp is matte, without the skin's sheen and gloss.
    if (options.scalp)
      fragment = fragment.replace(
        "#include <lights_physical_fragment>",
        "#include <lights_physical_fragment>\n      material.roughness = mix(material.roughness, 0.85, scalpCov);\n      #ifdef USE_SHEEN\n      material.sheenColor *= 1.0 - scalpCov;\n      #endif\n      #ifdef USE_CLEARCOAT\n      material.clearcoat *= 1.0 - scalpCov;\n      #endif",
      );
    // Facial hair is matte, like the scalp's.
    if (beard)
      fragment = fragment.replace(
        "#include <lights_physical_fragment>",
        "#include <lights_physical_fragment>\n      material.roughness = mix(material.roughness, 0.85, beardCov);\n      #ifdef USE_SHEEN\n      material.sheenColor *= 1.0 - beardCov;\n      #endif\n      material.specularColor *= 1.0 - 0.7 * beardCov;",
      );
    // Tip the normal by the slope of the drawn pattern, so threads and pores catch light.
    fragment = fragment.replace(
      "#include <normal_fragment_maps>",
      `#include <normal_fragment_maps>
      normal = normalize(normal - vec3(dFdx(hearthBump), dFdy(hearthBump), 0.0) * 0.55);`,
    );
    if (locks) fragment = fragment.replace("#include <lights_fragment_end>", `#include <lights_fragment_end>${LOCK_LIGHT}`);
    if (skin) fragment = fragment.replace("#include <lights_fragment_end>", `#include <lights_fragment_end>${SKIN_WRAP}`);
    shader.fragmentShader = fragment;
  };
  // A blink fades the painted lid off the lid it closes (see the lidBlink attribute in build.ts).
  if (options.face) material.userData.lidBlink = uniforms.uLidBlink;
  material.customProgramCacheKey = () => `hearth-${weave}-${hasDetail ? "d" : ""}${skin ? "s" : ""}${sway ? sway.kind : ""}${rigged ? "R" : ""}${options.face ? "f" : ""}${locks ? "l" : ""}${options.scalp ? "h" : ""}${options.headSpace ? "r" : ""}${grain ? "g" : ""}${beard ? "b" : ""}${overPaint ? "o" : ""}`;
  return material;
}

/** Skin: soft, with a warm glow at grazing angles in place of true scattering. */
/**
 * The colour a skin tone is drawn with. The fairest tones are so bright that the
 * light and the tone mapping wash them out to a grey white; they keep their warmth
 * by being drawn a little more saturated and a touch darker.
 */
export function skinTone(hex: string): THREE.Color {
  const c = new THREE.Color(hex);
  const hsl = c.getHSL({ h: 0, s: 0, l: 0 });
  const fair = Math.min(1, Math.max(0, (hsl.l - 0.62) / 0.22));
  // The deepest tones lose their form to a red-black under warm light: lift them a little toward a
  // warm brown, with less red saturation, so the planes of the face still read.
  // (Lifted further and kept warmer than before: at x1.42 with a quarter of the saturation gone the
  // deepest tone still read as a flat, muddy brown-black.)
  // (Lifted further again, x1.95 at the deepest: with the face smoothed its planes turn only
  // gently, and on a near-black base that modelling did not read at all.)
  // (The lift now ramps in over the whole lower half of the range, by how dark the tone is: the
  // lightness here is linear, and ramped in from 0.34 over 0.13 it lifted the four deepest tones
  // nearly alike, so the fifth rendered lighter than the fourth and the fifth to seventh read as one
  // tone. A little more saturation on the deep tones, so they read warm brown, not grey-brown.)
  const deep = Math.min(1, Math.max(0, (0.3 - hsl.l) / 0.25));
  c.setHSL(hsl.h + 0.006 * deep, Math.min(1, hsl.s * (1 + 1.2 * fair) * (1 + 0.08 * deep)), hsl.l * (1 - 0.07 * fair) * (1 + 0.95 * deep));
  // (Then the fair and light-mid tones are warmed past what saturation alone gives, green and above
  // all blue taken down: rendered, the fairest forehead came out (234, 214, 193) against face_ref_f's
  // (255, 218, 190) and cheek (254, 197, 159), an ivory-grey where the references are peach.)
  const light = Math.min(1, Math.max(0, (hsl.l - 0.3) / 0.3));
  // (Green down nearly as far as blue: with blue alone taken down they turned cream-yellow.)
  c.g *= 1 - 0.17 * light;
  c.b *= 1 - 0.3 * light;
  return c;
}

export function skinMaterial(freckles = 0, face: THREE.Texture | null = null, scalp?: Scalp, headSpace = false, hex?: string, beard?: Beard, over: THREE.Texture | null = null): THREE.MeshPhysicalMaterial {
  // On the deepest tones a broader, brighter sheen carries the form: with fair skin's matte finish
  // the deepest face read as a flat brown mask.
  const deep = hex ? Math.min(1, Math.max(0, (0.4 - new THREE.Color(hex).getHSL({ h: 0, s: 0, l: 0 }).l) / 0.2)) : 0;
  return decorate(
    new THREE.MeshPhysicalMaterial({
      vertexColors: true,
      // (A warm, low, broad specular and no clearcoat: a white sheen over light skin greys it.)
      roughness: 0.62 - 0.14 * deep,
      metalness: 0,
      specularIntensity: 0.35 + 0.3 * deep,
      specularColor: new THREE.Color("#ffd9c4"),
      sheen: 0.3,
      sheenRoughness: 0.5,
      sheenColor: new THREE.Color("#c0563c"),
    }),
    { skin: true, freckles, face, scalp, headSpace, beard, over },
  );
}

export function clothMaterial(weave: Weave, roughness: number, detail?: ClothDetail, sway?: Sway): THREE.MeshPhysicalMaterial {
  const soft = weave === "knit";
  return decorate(
    new THREE.MeshPhysicalMaterial({
      vertexColors: true,
      roughness,
      metalness: 0,
      sheen: soft ? 0.35 : 0.12,
      sheenRoughness: soft ? 0.8 : 0.5,
      sheenColor: new THREE.Color("#8c8c8c"),
    }),
    { weave, detail, sway },
  );
}

/**
 * Hair. Locks are drawn twice: first the solid body of each lock, which hides
 * whatever is behind it, then the thinning ends and edges blended softly over
 * that, so the outline is a smooth fade rather than a scatter of dots.
 */
/** The shadow a rigged hair mesh casts: bent as the hair is. */
export function hairDepthMaterial(rig: HairRigUniforms): THREE.MeshDepthMaterial {
  const material = new THREE.MeshDepthMaterial({ depthPacking: THREE.RGBADepthPacking });
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, rigShaderUniforms(rig));
    shader.vertexShader = shader.vertexShader
      .replace("#include <common>", `#include <common>${RIG_DECLARE}`)
      .replace("#include <begin_vertex>", "#include <begin_vertex>\n      hairRigDeform(position);\n      transformed = hairRigPos;");
  };
  material.customProgramCacheKey = () => "hearth-hair-depth";
  return material;
}

export function hairMaterial(sway: Sway, locks = false, fringe = false, long = true, grain = false): THREE.MeshPhysicalMaterial {
  const material = decorate(
    new THREE.MeshPhysicalMaterial({
      vertexColors: true,
      roughness: locks ? 0.66 : 0.75,
      metalness: 0,
      specularIntensity: locks ? 0.05 : 0.18,
      sheen: locks ? 0.06 : 0.1,
      sheenRoughness: 0.55,
      sheenColor: new THREE.Color("#c8b8a0"),
    }),
    { sway, locks, long, grain },
  );
  if (locks) {
    if (fringe) {
      material.transparent = true;
      material.depthWrite = false;
    } else material.alphaTest = 0.5;
  }
  return material;
}

export function metalMaterial(color: string): THREE.MeshStandardMaterial {
  return new THREE.MeshStandardMaterial({ color, metalness: 1, roughness: 0.28 });
}

export function pearlMaterial(): THREE.MeshPhysicalMaterial {
  return new THREE.MeshPhysicalMaterial({ color: "#f6f1ea", roughness: 0.22, metalness: 0, clearcoat: 0.8, clearcoatRoughness: 0.2, sheen: 0.4, sheenColor: new THREE.Color("#ffd9e0") });
}
