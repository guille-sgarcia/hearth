import { ENTER_SECONDS, EXIT_SECONDS, clipFor } from "../sim/object-actions";
import type { ClipId, UseStage, UseVerb } from "../sim/types";

type ClipPose = "idle" | "sit" | "sleep" | "curl" | "work" | "recline" | "sweep" | "chop" | "bite" | "reach" | "rinse" | "type" | "call" | "answer" | "read" | "listen";

/**
 * Authored poses. `u` runs from 0 (standing at the use point) to 1 (settled on
 * the object). Leaving plays the same keys backward, so the get-up is the
 * get-in in reverse. Nothing here is a ragdoll.
 */
type Key = {
  u: number;
  /** Positive tips back onto the object. Negative leans over it. */
  pitch: number;
  /** 0 at the use point, 1 at the contact point on the object. */
  onto: number;
  pose: ClipPose;
  /** 1 lowers the hips onto a cushion. 0 keeps the standing hip. */
  drop: number;
};

const SLEEP: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.3, pitch: 0.06, onto: 0.72, pose: "sit", drop: 1 },
  { u: 0.58, pitch: 0.72, onto: 0.9, pose: "sit", drop: 0.35 },
  { u: 1, pitch: 1.44, onto: 1, pose: "sleep", drop: 0 },
];

const NAP: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.32, pitch: 0.06, onto: 0.4, pose: "sit", drop: 1 },
  { u: 1, pitch: 1.4, onto: 1, pose: "curl", drop: 0 },
];

const TIDY: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: -0.2, onto: 1, pose: "sweep", drop: 0 },
];

const SIT: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: 0, onto: 1, pose: "sit", drop: 1 },
];

const RECLINE: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.4, pitch: 0, onto: 0.7, pose: "sit", drop: 1 },
  { u: 1, pitch: 0.16, onto: 1, pose: "recline", drop: 1 },
];

const EAT: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: -0.18, onto: 1, pose: "bite", drop: 0 },
];

const WORK: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: 0.04, onto: 1, pose: "type", drop: 1 },
];

const SNACK: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.45, pitch: 0, onto: 0.6, pose: "reach", drop: 0 },
  { u: 1, pitch: 0, onto: 1, pose: "bite", drop: 0 },
];

const COOK: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: -0.22, onto: 1, pose: "chop", drop: 0 },
];

const DISH: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.55, pitch: 0.02, onto: 0.7, pose: "reach", drop: 0 },
  { u: 1, pitch: 0, onto: 1, pose: "bite", drop: 0 },
];

/** Standing at the machine. Drop stays 0 so the feet remain on the floor. */
const WASH: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.45, pitch: 0.02, onto: 0.65, pose: "reach", drop: 0 },
  { u: 1, pitch: -0.08, onto: 1, pose: "reach", drop: 0 },
];

const DRY: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: -0.1, onto: 1, pose: "chop", drop: 0 },
];

const TOILET: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: 0.02, onto: 1, pose: "sit", drop: 1 },
];

/** At the basin: lean in over the sink. */
const RINSE: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: -0.12, onto: 1, pose: "rinse", drop: 0 },
];

const BATHE: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: 0.08, onto: 1, pose: "reach", drop: 0 },
];

const SOAK: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.4, pitch: 0.04, onto: 0.65, pose: "sit", drop: 1 },
  { u: 1, pitch: 0.32, onto: 1, pose: "recline", drop: 1 },
];

const WATCH: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: 0.06, onto: 1, pose: "sit", drop: 1 },
];

const CALL: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: 0, onto: 1, pose: "call", drop: 0 },
];

const ANSWER: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: 0, onto: 0, pose: "answer", drop: 0 },
];

/** Walk up, take a book off the shelf, then hold it open. */
const READ: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 0.42, pitch: 0.06, onto: 1, pose: "reach", drop: 0 },
  { u: 1, pitch: -0.08, onto: 0.72, pose: "read", drop: 0 },
];

/** Walk up, then lean in and keep time. Feet stay on the floor. */
const LISTEN: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle", drop: 0 },
  { u: 1, pitch: -0.1, onto: 1, pose: "listen", drop: 0 },
];

const CLIPS: Record<ClipId, readonly Key[]> = {
  sleep: SLEEP,
  nap: NAP,
  tidy: TIDY,
  sit: SIT,
  recline: RECLINE,
  eat: EAT,
  work: WORK,
  snack: SNACK,
  cook: COOK,
  dish: DISH,
  wash: WASH,
  dry: DRY,
  toilet: TOILET,
  rinse: RINSE,
  bathe: BATHE,
  soak: SOAK,
  watch: WATCH,
  call: CALL,
  answer: ANSWER,
  read: READ,
  listen: LISTEN,
};

export type ClipSample = {
  pitch: number;
  onto: number;
  from: ClipPose;
  to: ClipPose;
  mix: number;
  drop: number;
  /** Lie keeps the body on the mattress. The others keep the feet on the floor. */
  lie: boolean;
};

export function sampleClip(id: ClipId, u: number): ClipSample {
  const keys = CLIPS[id];
  const t = Math.min(1, Math.max(0, u));
  let index = 0;
  while (index < keys.length - 2 && keys[index + 1].u < t) index += 1;
  const a = keys[index];
  const b = keys[Math.min(keys.length - 1, index + 1)];
  const span = Math.max(1e-4, b.u - a.u);
  const local = Math.min(1, Math.max(0, (t - a.u) / span));
  const ease = (x: number) => {
    const c = Math.min(1, Math.max(0, x));
    return c * c * (3 - 2 * c);
  };
  const smooth = ease(local);
  // Sitting down, the body comes over the seat first and only then lowers onto it (getting up, it
  // rises first and then steps away): the hips never sink in front of the seat as onto a chair of air.
  const lowers = b.drop > a.drop + 0.5 && !(id === "sleep" || id === "nap");
  const onto = lowers ? ease(local / 0.72) : smooth;
  const drop = lowers ? ease((local - 0.42) / 0.58) : smooth;
  return {
    pitch: a.pitch + (b.pitch - a.pitch) * smooth,
    onto: a.onto + (b.onto - a.onto) * onto,
    from: a.pose,
    to: b.pose,
    mix: a.pose === b.pose ? 1 : lowers ? drop : smooth,
    drop: a.drop + (b.drop - a.drop) * drop,
    lie: id === "sleep" || id === "nap",
  };
}

/** Where the clip is, from the sim's stage clock. Hold is fully settled. */
export function clipAmount(id: ClipId, stage: UseStage | undefined, stageTime = 0): number {
  const ease = (value: number) => {
    const x = Math.min(1, Math.max(0, value));
    return x * x * (3 - 2 * x);
  };
  if (stage === "exit") return 1 - ease(stageTime / EXIT_SECONDS[id]);
  if (stage === "enter") return ease(stageTime / ENTER_SECONDS[id]);
  return 1;
}

export function resolveClip(clip: ClipId | undefined, verb: UseVerb): ClipId {
  return clip ?? clipFor(verb);
}
