import type { ClipId, SimObject } from "../sim/types";
import { fixtureOf } from "../sim/object-actions";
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
  /**
   * A use that would sit, at a piece with nothing measured to sit on (a desk with no chair): it is
   * done standing at the piece instead, the hands on its top. The legs never fold onto air.
   */
  standing?: boolean;
  /** How far behind the hips the backrest stands, when one was measured (metres). */
  back?: number;
  /** How far ahead of the hips a table's or desk's edge stands, when one was measured (metres). */
  front?: number;
};

/** Clips that sit on something with the soles on the floor. */
export const SEATED_CLIPS = new Set<ClipId>(["sit", "toilet", "watch", "work"]);

/** How far the toes keep off the front of the piece at a standing use (metres, ankle to face). */
const STAND_OFF: Partial<Record<ClipId, number>> = {
  rinse: 0.24,
  cook: 0.16,
  eat: 0.32,
  wash: 0.42,
  dry: 0.42,
  tidy: 0.12,
  read: 0.55,
  listen: 0.3,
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
  if (fixtureOf(object) === "lamp") return lampPlan(plan, object, probe, floor, f, len);
  if (seated) {
    seatPlan(plan, clip, top, floor, f, seatBack);
    if (plan.seat !== null || (clip !== "work" && clip !== "sit") || fixtureOf(object) !== "desk") return plan;
    // Nothing under the hips at a desk: stand at it instead.
    plan.standing = true;
  }
  const off = plan.standing ? 0.2 : STAND_OFF[clip];
  if (off === undefined) return plan;
  // Only the piece's own meshes: its front, not a flower bed, a rug or a sill before it.
  const own = (x: number, z: number, high = 1.5, low = 0.06): number | null => probe(object.id, x, z, floor + high, floor + low, true);
  // The piece's front: the first thing above the floor walking from the use point toward it.
  let face: number | null = null;
  for (let d = 0; d <= len + 0.6; d += 0.02) {
    if (own(object.useX + f.ax * d, object.useZ + f.az * d) !== null) {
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
    return own(x, z, high, 0.06);
  };
  if (plan.standing) {
    // Both hands on the top, just in from its front edge.
    const y = surface(face + 0.12);
    if (y === null) return plan;
    plan.work = y;
    goal(1, face + 0.13, 0.13, y + 0.025);
    goal(-1, face + 0.13, -0.13, y + 0.025);
  } else if (clip === "rinse") {
    // Into the basin, in front of the tap: the rim is the front lip; the tap and a splashback stand
    // well above it and are passed over; the hands go a little under the rim's height, over the bowl.
    const rim = surface(face + 0.02);
    if (rim === null) return plan;
    let limit = face + 0.3;
    let bowl: number | null = null;
    for (let d = face + 0.04; d <= face + 0.3; d += 0.02) {
      const h = surface(d);
      if (h !== null && h > rim + 0.12) {
        limit = d - 0.06;
        break;
      }
      if (h !== null && d <= face + 0.2) bowl = bowl === null ? h : Math.min(bowl, h);
    }
    const y = Math.min(rim + 0.02, Math.max((bowl ?? rim - 0.12) + 0.05, rim - 0.07));
    const mid = Math.max(face + 0.06, Math.min(limit, face + 0.12));
    goal(1, mid, 0.075, y);
    goal(-1, mid, -0.075, y);
    plan.work = y;
  } else if (clip === "cook" || clip === "eat" || clip === "dish") {
    let y = surface(face + 0.16, 0, 2.4);
    if (y === null) return plan;
    // (A tall cupboard is reached into at a shelf about the chest's height, not at its top.)
    if (clip === "dish" && y - floor > 1.2) {
      y = floor + 1.1;
      plan.work = y;
      goal(1, face - 0.02, 0.16, y);
      return plan;
    }
    plan.work = y;
    if (clip === "cook") {
      // The tongs held a hand's height over the grate (or the pan on the hob), the other hand by it.
      goal(-1, face + 0.17, -0.09, y + 0.1);
      goal(1, face + 0.12, 0.17, y + 0.06);
    } else {
      // A hand on the table's edge; the other carries food to the mouth.
      goal(1, face + 0.08, 0.17, y + 0.02);
    }
  } else if (clip === "wash" || clip === "dry") {
    const lid = surface(face + 0.12);
    if (lid === null) return plan;
    plan.work = lid;
    // The door low on the front; the other hand steadies on the top's front edge.
    goal(-1, face - 0.01, -0.03, floor + (lid - floor) * 0.55);
    goal(1, face + 0.07, 0.17, lid + 0.015);
  } else if (clip === "tidy") {
    // Smoothing the cover just in from the foot: the body stands close and bends little.
    const cover = surface(face + 0.16);
    if (cover === null) return plan;
    plan.work = cover;
    goal(1, face + 0.15, 0.22, cover + 0.03);
    goal(-1, face + 0.15, -0.22, cover + 0.03);
  } else if (clip === "snack") {
    // The larder door's handle, at the side of its front, about waist to chest high.
    const height = surface(face + 0.1, 0, 2.4);
    if (height === null) return plan;
    plan.work = height;
    goal(-1, face - 0.03, -0.22, floor + Math.min(1.1, (height - floor) * 0.6));
  } else if (clip === "listen") {
    // A hand to the set's knob on its top.
    const y = surface(face + 0.08);
    if (y === null) return plan;
    plan.work = y;
    goal(-1, face + 0.08, -0.05, y + 0.02);
  }
  return plan;
}

/**
 * At a lamp: stood in front of what it stands on (a night table, a sideboard: the lamp's own meshes
 * are only its shade and stem, so the first thing rising off the floor toward it is measured on the
 * whole room), one hand to the switch at the lamp's foot.
 */
function lampPlan(plan: ContactPlan, object: SimObject, probe: ContactProbe, floor: number, f: Frame, len: number): ContactPlan {
  const scene = (x: number, z: number): number | null => probe(null, x, z, floor + 2.2, floor + 0.3);
  let face: number | null = null;
  for (let d = 0; d <= len + 0.4; d += 0.02) {
    if (scene(object.useX + f.ax * d, object.useZ + f.az * d) !== null) {
      face = d;
      break;
    }
  }
  if (face === null) return plan;
  const stand = Math.max(0, face - LAMP_OFF);
  plan.hipX = object.useX + f.ax * stand;
  plan.hipZ = object.useZ + f.az * stand;
  plan.standing = true;
  // What the lamp stands on: its top just inside the front (a floor lamp's own foot, else).
  const under = probe(null, object.useX + f.ax * (face + 0.05), object.useZ + f.az * (face + 0.05), floor + 1.6, floor + 0.3) ?? floor + 0.6;
  plan.work = under;
  // The switch: on the near side of the lamp's foot, a little up its stem.
  const toward = Math.min(0.05, Math.max(0, len - face - 0.02));
  plan.hands.push({ side: -1, x: object.x - f.ax * toward, y: under + 0.1, z: object.z - f.az * toward });
  return plan;
}

/** How far the hips stand back from the front of what a lamp stands on (metres). */
const LAMP_OFF = 0.3;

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
  // (A chair drawn with its seat off its centre, so the authored stop falls on or behind the
  // backrest: the seat is looked for a little further in, the way the person faces.)
  // (The lowest top found there is the seat; a backrest's top on the way is passed over. Only a
  // top at a seat's height counts: a desk's or table's top at the hands' height is no seat.)
  if (seat === null) {
    const found: [number, number][] = [];
    for (let d = 0.04; d <= 0.5; d += 0.04) {
      const ahead = seatAt(x + f.fx * d, z + f.fz * d);
      if (ahead !== null && ahead > floor + 0.25 && ahead < floor + 0.62) found.push([d, ahead]);
    }
    if (found.length > 0) {
      const low = Math.min(...found.map(([, h]) => h));
      const first = found.find(([, h]) => h <= low + 0.04)!;
      x += f.fx * (first[0] + 0.06);
      z += f.fz * (first[0] + 0.06);
      seat = seatAt(x, z) ?? first[1];
    }
  }
  if (seat === null) return;
  // The backrest: the first rise behind the hips well above the seat. The hips go back until the
  // seat of the clothes meets it.
  for (let d = 0.02; d <= 0.5; d += 0.02) {
    let rise = -Infinity;
    // (Across the seat's width: a slatted back shows the rays gaps between its slats.)
    for (const side of [-0.18, -0.1, -0.03, 0.03, 0.1, 0.18]) rise = Math.max(rise, top(x - f.fx * d + f.lx * side, z - f.fz * d + f.lz * side, 1.3, 0.15) ?? -Infinity);
    if (rise > seat + 0.1) {
      const shift = Math.max(-0.15, Math.min(0.3, d - seatBack - 0.012));
      x -= f.fx * shift;
      z -= f.fz * shift;
      plan.back = d - shift;
      break;
    }
  }
  seat = seatAt(x, z) ?? seat;
  plan.hipX = x;
  plan.hipZ = z;
  plan.seat = seat;
  // At a desk: the desk's front edge ahead, and the keys on its top. At a table: a forearm on its
  // edge, and the other hand at the plate (the pose carries it up to the mouth and back).
  // (Past the chair's own seat first: a low table can stand no higher than the chair.)
  let clear = false;
  for (let d = 0.1; d <= 0.9; d += 0.02) {
    const edge = top(x + f.fx * d, z + f.fz * d, 1.3, 0.15);
    if (edge === null || edge < seat - 0.08 || edge > seat + 0.15) clear = true;
    if (clear && edge !== null && (edge > seat + 0.15 || (d > 0.25 && edge > floor + 0.3))) {
      plan.front = d;
      // (Only sat at, not worked at: the edge is kept so getting up does not rise into it.)
      if (clip !== "work" && clip !== "eat") break;
      const keys = median([0.1, 0.14, 0.18].map((ahead) => top(x + f.fx * (d + ahead), z + f.fz * (d + ahead), 1.3, 0.15))) ?? edge;
      plan.work = keys;
      if (clip === "eat") {
        // Drawn up to the table: the hips come forward on the seat (a little) when its edge is far.
        const scoot = Math.max(0, Math.min(0.1, d - 0.3));
        x += f.fx * scoot;
        z += f.fz * scoot;
        plan.hipX = x;
        plan.hipZ = z;
        const near = d - scoot;
        plan.front = near;
        plan.hands.push({ side: 1, x: x + f.fx * (near + 0.07) + f.lx * 0.2, y: keys + 0.03, z: z + f.fz * (near + 0.07) + f.lz * 0.2 });
        plan.hands.push({ side: -1, x: x + f.fx * (near + 0.14) - f.lx * 0.08, y: keys + 0.04, z: z + f.fz * (near + 0.14) - f.lz * 0.08 });
        break;
      }
      for (const side of [1, -1] as const) {
        plan.hands.push({ side, x: x + f.fx * (d + 0.13) + f.lx * side * 0.12, y: keys + 0.025, z: z + f.fz * (d + 0.13) + f.lz * side * 0.12 });
      }
      break;
    }
  }
  if (clip === "eat" && plan.hands.length === 0) {
    // No table in reach: the plate is held in the lap, the other hand eating from it.
    const lap = seat + 0.2;
    plan.hands.push({ side: 1, x: x + f.fx * 0.3 + f.lx * 0.06, y: lap, z: z + f.fz * 0.3 + f.lz * 0.06 });
    plan.hands.push({ side: -1, x: x + f.fx * 0.32 - f.lx * 0.06, y: lap + 0.03, z: z + f.fz * 0.32 - f.lz * 0.06 });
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
  /** From the head point back to the head end (the headboard's or the arm's inner face). */
  headRoom: number;
  /** From the lying line out to the far long edge (metres). */
  far: number;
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
    const tops: (number | null)[] = [];
    for (let i = 0; i <= 40; i++) {
      // (Off the middle to both sides, the higher of the two: a seam between two cushions is no seat.)
      const d = i * 0.03 - 0.6;
      const hs = [-0.22, 0.22].map((b) => top(cx + ux * d - uz * b, cz + uz * d + ux * b));
      tops.push(hs[0] === null ? hs[1] : hs[1] === null ? hs[0] : Math.max(hs[0], hs[1]));
    }
    // The seat is the widest level run across the depth (a cushion's rounded front lip, lower than
    // its top but only a few centimetres deep, is no seat), the lower of two equally wide.
    let first = -1;
    let last = -1;
    let bestLow = Infinity;
    for (let i = 0; i < tops.length; ) {
      const start = tops[i];
      if (start === null || start <= floor + 0.25 || start > floor + 0.8) {
        i++;
        continue;
      }
      let j = i;
      let runLow = start;
      let runHigh = start;
      while (j + 1 < tops.length) {
        const next = tops[j + 1];
        if (next === null || Math.max(runHigh, next) - Math.min(runLow, next) > 0.05) break;
        runLow = Math.min(runLow, next);
        runHigh = Math.max(runHigh, next);
        j++;
      }
      const wider = j - i > last - first;
      if (first < 0 || wider || (j - i === last - first && runLow < bestLow)) {
        first = i;
        last = j;
        bestLow = runLow;
      }
      i = j + 1;
    }
    if (first >= 0) {
      const mid = ((first + last) / 2) * 0.03 - 0.6;
      cx += ux * mid;
      cz += uz * mid;
    }
  }
  // The surface: the median top round the middle (a lounge's seam and a bed's dip are passed over).
  // (Samples standing well above the rest, a pillow or a rolled cover, are dropped first.)
  // (Spread both ways, and the upper part of what is found taken: a seam between cushions, or a dip
  // between a mattress and its frame, is narrow, and the seat is the top the body rests on.)
  const offsets: [number, number][] = [];
  for (const a of [-0.15, 0, 0.15]) for (const b of [-0.36, -0.24, -0.12, 0, 0.12, 0.24, 0.36]) offsets.push([a, b]);
  const middle = offsets.map(([a, b]) => top(cx + ux * a - uz * b, cz + uz * a + ux * b));
  const rough = median(middle);
  if (rough === null) return null;
  const kept = middle.filter((h): h is number => h !== null && h <= rough + 0.1).sort((p, q) => p - q);
  const bed = kept.length ? kept[Math.floor(kept.length * 0.7)] : rough;
  // A bed whose top stands higher than a seat could be climbed onto is not what was measured.
  if (bed - floor > 0.8 || bed - floor < 0.12) return null;
  // Its extent along a direction (from the middle out to where the top falls away).
  const reach = (dx: number, dz: number, ox = 0, oz = 0): number => {
    let d = 0;
    let gap = 0;
    for (let at = 0.05; at <= 1.4; at += 0.03) {
      const h = top(cx + ox + dx * at, cz + oz + dz * at);
      // (A lounge's seat ends at its arm, which stands up from it.)
      if (lounge && h !== null && h > bed + 0.12) break;
      // (A narrow seam between cushions is stepped over; a wider fall is the edge.)
      if (h === null || h < bed - 0.14) {
        if (++gap > 3) break;
        continue;
      }
      // (Past a seam the same seat goes on; anything else beyond a gap is another piece.)
      if (gap > 0 && Math.abs(h - bed) > 0.06) break;
      gap = 0;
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
  // (ax, az) is turned to run from the head end toward the foot. A bed's head end is the one with
  // the taller headboard; when the rays cannot tell (a headboard drawn as a thin panel shows them no
  // top), a placed piece's own facing says it (the kit bed's head is on its local -z side), and else
  // the end away from where it is walked up to.
  let flip: boolean;
  if (lounge) flip = true;
  else {
    const near = rise(1);
    const far = rise(-1);
    if (Math.abs(near - far) > 0.08) flip = near > far;
    else if (object.id.startsWith("raised-") && typeof object.yaw === "number") {
      flip = -Math.sin(object.yaw) * ax - Math.cos(object.yaw) * az > 0;
    } else flip = lengthwise;
  }
  if (flip) {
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
  // (A lounge's depth is measured off its middle as well, either side: a seam between two cushions
  // runs across the seat there, and along it the rays fall through.)
  const deep = (dx: number, dz: number): number =>
    lounge ? Math.max(reach(dx, dz), reach(dx, dz, ax * 0.22, az * 0.22), reach(dx, dz, -ax * 0.22, -az * 0.22)) : reach(dx, dz);
  let width = [deep(sx, sz), deep(-sx, -sz)];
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
    headRoom: Math.max(0.05, headEnd - headAt),
    far: Math.max(0.1, width[1] + line),
  };
}
