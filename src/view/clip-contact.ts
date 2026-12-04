import type { ClipId, SimObject } from "../sim/types";
import type { ContactProbe } from "./contact-probe";

/**
 * Where a use settles, measured on the drawn piece: the hips over the seat and back against its
 * backrest, the feet in front of a counter rather than under it, the hands on what they work.
 * Worked out once per use (the probe is cached too); a missing probe or a piece the rays do not
 * find keeps the authored stops.
 */
export type HandGoal = { side: 1 | -1; x: number; y: number; z: number };

export type ContactPlan = {
  /** The hips at the hold (world x, z). */
  hipX: number;
  hipZ: number;
  /** The seat's top (world y) under the hips, when the use sits on something measured. */
  seat: number | null;
  /** Where the hands rest at the hold (world). */
  hands: HandGoal[];
  /** The surface the hands work on (world y), or null. */
  work: number | null;
};

/** Clips that sit on something with the soles on the floor. */
export const SEATED_CLIPS = new Set<ClipId>(["sit", "toilet", "watch", "work"]);

/** How far the toes keep off the front of the piece at a standing use (metres, ankle to face). */
const STAND_OFF: Partial<Record<ClipId, number>> = {
  rinse: 0.3,
  cook: 0.3,
  eat: 0.32,
  wash: 0.42,
  dry: 0.42,
  tidy: 0.3,
  read: 0.55,
  listen: 0.5,
  snack: 0.45,
  dish: 0.42,
};

type Frame = {
  /** Unit, from the use point toward the piece. */
  ax: number;
  az: number;
  /** Unit, the way the person faces at the hold, and their left. */
  fx: number;
  fz: number;
  lx: number;
  lz: number;
};

export function planContact(
  clip: ClipId,
  object: SimObject,
  probe: ContactProbe | null,
  floor: number,
  yaw: number,
  hold: { x: number; z: number },
  /** The figure's seat: hip joint to the back of the clothed seat (metres). */
  seatBack: number,
  seated: boolean,
): ContactPlan {
  const plan: ContactPlan = { hipX: hold.x, hipZ: hold.z, seat: null, hands: [], work: null };
  if (!probe) return plan;
  const len = Math.hypot(object.x - object.useX, object.z - object.useZ) || 1;
  const f: Frame = {
    ax: (object.x - object.useX) / len,
    az: (object.z - object.useZ) / len,
    fx: Math.sin(yaw),
    fz: Math.cos(yaw),
    lx: Math.cos(yaw),
    lz: -Math.sin(yaw),
  };
  const top = (x: number, z: number, high = 1.3, low = 0.05): number | null => probe(object.id, x, z, floor + high, floor + low);
  if (seated) {
    seatPlan(plan, clip, top, floor, f, seatBack);
    return plan;
  }
  const off = STAND_OFF[clip];
  if (off === undefined) return plan;
  // The piece's front: the first thing above the floor walking from the use point toward it.
  let face: number | null = null;
  for (let d = 0; d <= len + 0.6; d += 0.02) {
    if (top(object.useX + f.ax * d, object.useZ + f.az * d, 1.5, 0.06) !== null) {
      face = d;
      break;
    }
  }
  if (face === null) return plan;
  const stand = Math.max(0, Math.min(len, face - off));
  plan.hipX = object.useX + f.ax * stand;
  plan.hipZ = object.useZ + f.az * stand;
  const at = (d: number, side = 0): [number, number] => [object.useX + f.ax * d + f.lx * side, object.useZ + f.az * d + f.lz * side];
  const goal = (side: 1 | -1, d: number, across: number, y: number) => {
    const [x, z] = at(d, across);
    plan.hands.push({ side, x, y, z });
  };
  const surface = (d: number, across = 0, high = 1.5) => {
    const [x, z] = at(d, across);
    return top(x, z, high, 0.06);
  };
  if (clip === "rinse") {
    // Into the basin: below its rim, above its bottom.
    const rim = surface(face + 0.03);
    const bowl = top(object.x - f.ax * 0.03, object.z - f.az * 0.03, 1.5, 0.06);
    if (rim === null) return plan;
    const y = Math.max((bowl ?? rim - 0.12) + 0.07, rim - 0.08);
    const mid = Math.max(face + 0.08, Math.min(len - 0.04, face + 0.16));
    goal(1, mid, 0.075, y);
    goal(-1, mid, -0.075, y);
    plan.work = y;
  } else if (clip === "cook" || clip === "eat" || clip === "dish") {
    const y = surface(face + 0.16);
    if (y === null) return plan;
    plan.work = y;
    if (clip === "cook") {
      goal(-1, face + 0.17, -0.07, y + 0.05);
      goal(1, face + 0.14, 0.16, y + 0.035);
    } else {
      // A hand on the table's edge; the other carries food to the mouth.
      goal(1, face + 0.08, 0.17, y + 0.02);
    }
  } else if (clip === "wash" || clip === "dry") {
    const lid = surface(face + 0.12);
    if (lid === null) return plan;
    plan.work = lid;
    // The door low on the front; the other hand steadies on the top's front edge.
    goal(-1, face - 0.01, -0.03, floor + (lid - floor) * 0.5);
    goal(1, face + 0.07, 0.17, lid + 0.015);
  } else if (clip === "tidy") {
    const cover = surface(face + 0.3);
    if (cover === null) return plan;
    plan.work = cover;
    goal(1, face + 0.3, 0.24, cover + 0.02);
    goal(-1, face + 0.3, -0.24, cover + 0.02);
  }
  return plan;
}

/** The median of the measured tops (nulls dropped), or null when fewer than half were found. */
function median(values: (number | null)[]): number | null {
  const found = values.filter((value): value is number => value !== null).sort((a, b) => a - b);
  if (found.length * 2 < values.length) return null;
  const mid = found.length >> 1;
  return found.length % 2 ? found[mid] : (found[mid - 1] + found[mid]) / 2;
}

function seatPlan(
  plan: ContactPlan,
  clip: ClipId,
  top: (x: number, z: number, high?: number, low?: number) => number | null,
  floor: number,
  f: Frame,
  seatBack: number,
): void {
  // The seat under the hips: the two sitting bones either side of the middle (a two-cushion
  // lounge has its seam in the middle, a toilet its opening).
  const seatAt = (x: number, z: number): number | null => {
    const samples: (number | null)[] = [];
    for (const side of [-0.15, -0.09, 0.09, 0.15]) samples.push(top(x + f.lx * side - f.fx * 0.03, z + f.lz * side - f.fz * 0.03, 1.25, 0.15));
    const seat = median(samples);
    return seat !== null && seat < floor + 0.8 ? seat : null;
  };
  let x = plan.hipX;
  let z = plan.hipZ;
  let seat = seatAt(x, z);
  if (seat === null) return;
  // The backrest: the first rise behind the hips well above the seat. The hips go back until the
  // seat of the clothes meets it.
  for (let d = 0.02; d <= 0.5; d += 0.02) {
    let rise = -Infinity;
    for (const side of [-0.1, 0.1]) rise = Math.max(rise, top(x - f.fx * d + f.lx * side, z - f.fz * d + f.lz * side, 1.3, 0.15) ?? -Infinity);
    if (rise > seat + 0.1) {
      const shift = Math.max(-0.15, Math.min(0.3, d - seatBack - 0.012));
      x -= f.fx * shift;
      z -= f.fz * shift;
      break;
    }
  }
  seat = seatAt(x, z) ?? seat;
  plan.hipX = x;
  plan.hipZ = z;
  plan.seat = seat;
  if (clip !== "work" && clip !== "eat") return;
  // At a desk: the desk's front edge ahead, and the keys on its top. At a table: a forearm on its
  // edge, and the other hand at the plate (the pose carries it up to the mouth and back).
  // (Past the chair's own seat first: a low table can stand no higher than the chair.)
  let clear = false;
  for (let d = 0.1; d <= 0.9; d += 0.02) {
    const edge = top(x + f.fx * d, z + f.fz * d, 1.3, 0.15);
    if (edge === null || edge < seat - 0.08 || edge > seat + 0.15) clear = true;
    if (clear && edge !== null && (edge > seat + 0.15 || (d > 0.25 && edge > floor + 0.3))) {
      const keys = median([0.1, 0.14, 0.18].map((ahead) => top(x + f.fx * (d + ahead), z + f.fz * (d + ahead), 1.3, 0.15))) ?? edge;
      plan.work = keys;
      if (clip === "eat") {
        plan.hands.push({ side: 1, x: x + f.fx * (d + 0.07) + f.lx * 0.2, y: keys + 0.03, z: z + f.fz * (d + 0.07) + f.lz * 0.2 });
        plan.hands.push({ side: -1, x: x + f.fx * (d + 0.2) - f.lx * 0.08, y: keys + 0.05, z: z + f.fz * (d + 0.2) - f.lz * 0.08 });
        break;
      }
      for (const side of [1, -1] as const) {
        plan.hands.push({ side, x: x + f.fx * (d + 0.13) + f.lx * side * 0.12, y: keys + 0.025, z: z + f.fz * (d + 0.13) + f.lz * side * 0.12 });
      }
      break;
    }
  }
}

/**
 * A bed (or a lounge) measured for lying on: its long axis from the head end toward the foot, the
 * top of the mattress, the pillow the head goes on, and the long side that is free to get in from.
 */
export type LiePlan = {
  /** Unit, along the bed from the head end toward the foot. */
  ax: number;
  az: number;
  /** Unit, across the bed toward the side the person gets in from. */
  sx: number;
  sz: number;
  /** The lying line's point at the head end, where the back of the head rests (world x, z). */
  headX: number;
  headZ: number;
  /** The mattress (or cushion) top, and the top of what the head rests on (world y). */
  bed: number;
  pillow: number;
  /** From the lying line out to the edge got in from (metres). */
  edge: number;
  /** From the head point to the foot end (metres). */
  length: number;
};

/** Rows in from the head end where pillows are looked for (metres). */
const PILLOW_ROWS = [0.1, 0.17, 0.24, 0.31, 0.38] as const;

export function planLie(object: SimObject, probe: ContactProbe, floor: number, lounge: boolean): LiePlan | null {
  const top = (x: number, z: number, high = 1.6, low = 0.12): number | null => probe(object.id, x, z, floor + high, floor + low);
  let cx = object.x, cz = object.z;
  const len = Math.hypot(object.x - object.useX, object.z - object.useZ) || 1;
  const ux = (object.x - object.useX) / len, uz = (object.z - object.useZ) / len;
  if (lounge) {
    // A lounge's middle is between its seat and its back: lie along the seat, the lowest top across
    // its depth (the middle of that run).
    let low = Infinity;
    const tops: (number | null)[] = [];
    for (let i = 0; i <= 40; i++) {
      const h = top(cx + ux * (i * 0.03 - 0.6), cz + uz * (i * 0.03 - 0.6));
      tops.push(h);
      if (h !== null && h > floor + 0.25 && h < low) low = h;
    }
    let first = -1;
    let last = -1;
    tops.forEach((h, i) => {
      if (h !== null && h <= low + 0.05 && h > floor + 0.25) {
        if (first < 0) first = i;
        if (last < 0 || i === last + 1) last = i;
      }
    });
    if (first >= 0) {
      const mid = ((first + last) / 2) * 0.03 - 0.6;
      cx += ux * mid;
      cz += uz * mid;
    }
  }
  // The surface: the median top round the middle (a lounge's seam and a bed's dip are passed over).
  const offsets: [number, number][] = [[0, 0], [0.15, 0.1], [-0.15, 0.1], [0.15, -0.1], [-0.15, -0.1]];
  const bed = median(offsets.map(([a, b]) => top(cx + ux * a - uz * b, cz + uz * a + ux * b)));
  if (bed === null) return null;
  // Its extent along a direction (from the middle out to where the top falls away).
  const reach = (dx: number, dz: number, ox = 0, oz = 0): number => {
    let d = 0;
    for (let at = 0.05; at <= 1.4; at += 0.03) {
      const h = top(cx + ox + dx * at, cz + oz + dz * at);
      // (A lounge's seat ends at its arm, which stands up from it.)
      if (h === null || h < bed - 0.14 || (lounge && h > bed + 0.12)) break;
      d = at;
    }
    return d;
  };
  const along = [reach(ux, uz), reach(-ux, -uz)];
  const across = [reach(-uz, ux), reach(uz, -ux)];
  // A bed lies along its longer axis; a lounge along its seat, across the way it is sat on.
  const lengthwise = !lounge && along[0] + along[1] >= across[0] + across[1];
  let ax = lengthwise ? ux : -uz;
  let az = lengthwise ? uz : ux;
  let ends = lengthwise ? along : across;
  // The head end: the one with a headboard standing highest above the top (a lounge: either arm).
  const rise = (sign: number): number => {
    let high = -Infinity;
    const out = ends[sign > 0 ? 0 : 1];
    for (let d = out - 0.2; d <= out + 0.25; d += 0.03) high = Math.max(high, top(cx + ax * d * sign, cz + az * d * sign, 1.6, 0.12) ?? -Infinity);
    return high;
  };
  // (ax, az) is turned to run from the head end toward the foot.
  if (!lengthwise || rise(1) >= rise(-1) - 0.02) {
    ax = -ax;
    az = -az;
    ends = [ends[1], ends[0]];
  }
  const footEnd = ends[0];
  const headEnd = ends[1];
  // Across: toward the side nearer the use point, unless that side is crowded with furniture.
  let sx = -az;
  let sz = ax;
  if (sx * (object.useX - cx) + sz * (object.useZ - cz) < 0) {
    sx = -sx;
    sz = -sz;
  }
  let width = [reach(sx, sz), reach(-sx, -sz)];
  const crowd = (sign: number): number => {
    let count = 0;
    const out = width[sign > 0 ? 0 : 1] + 0.4;
    for (const d of [-0.3, 0, 0.3]) {
      if (probe(null, cx + sx * out * sign + ax * d, cz + sz * out * sign + az * d, floor + 1.2, floor + 0.08) !== null) count++;
    }
    return count;
  };
  if (!lounge && crowd(1) > crowd(-1)) {
    sx = -sx;
    sz = -sz;
    width = [width[1], width[0]];
  }
  // Pillows: across the head end, each run of tops standing a little above the mattress.
  const row = headEnd - 0.22;
  let line = 0;
  let pillow = bed;
  let best = Infinity;
  if (!lounge) {
    let start: number | null = null;
    let tallest = -Infinity;
    const last = width[0];
    for (let t = -width[1]; t <= last + 0.001; t += 0.03) {
      // (Across several rows near the head end: a pillow may lie against the headboard or further in.)
      let h: number | null = null;
      for (const r of PILLOW_ROWS) {
        const at = top(cx - ax * (headEnd - r) + sx * t, cz - az * (headEnd - r) + sz * t);
        if (at !== null && at < bed + 0.32 && (h === null || at > h)) h = at;
      }
      const soft = h !== null && h > bed + 0.03 && h < bed + 0.32;
      if (soft && start === null) {
        start = t;
        tallest = -Infinity;
      }
      if (soft) tallest = Math.max(tallest, h as number);
      if ((!soft || t + 0.03 > last + 0.001) && start !== null) {
        const mid = (start + t) / 2;
        // The pillow on the side the person gets in from (or the one in the middle of a narrow bed).
        const score = Math.abs(mid - Math.min(last * 0.5, 0.32));
        if (t - start > 0.12 && score < best) {
          best = score;
          line = mid;
          pillow = tallest;
        }
        start = null;
      }
    }
  }
  // The back of the head on the pillow's middle (or a hand's width in from the end).
  const headAt = lounge ? headEnd - 0.14 : best < Infinity ? row : headEnd - 0.2;
  return {
    ax,
    az,
    sx,
    sz,
    headX: cx - ax * headAt + sx * line,
    headZ: cz - az * headAt + sz * line,
    bed,
    pillow: lounge ? bed : pillow,
    edge: Math.max(0.2, width[0] - line),
    length: headAt + footEnd,
  };
}
