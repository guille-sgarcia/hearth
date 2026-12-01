import { ENTER_SECONDS, EXIT_SECONDS } from "../sim/object-actions";
import type { UseStage, UseVerb } from "../sim/types";

type ClipPose = "idle" | "walk" | "sit" | "sleep" | "talk" | "work";

/**
 * Authored poses for using an object. `u` runs 0 (standing at the slot) to 1
 * (settled). Sleep sits on the edge, tips back, and stays. The way out is the
 * same clip reversed. Nothing here is a ragdoll.
 */
type Key = { u: number; pitch: number; onto: number; pose: ClipPose };

const SLEEP: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle" },
  { u: 0.32, pitch: 0.05, onto: 0.42, pose: "sit" },
  { u: 0.58, pitch: 0.72, onto: 0.74, pose: "sit" },
  { u: 1, pitch: 1.45, onto: 1, pose: "sleep" },
];

const SIT: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle" },
  { u: 1, pitch: 0, onto: 0.62, pose: "sit" },
];

const TASK: readonly Key[] = [
  { u: 0, pitch: 0, onto: 0, pose: "idle" },
  { u: 1, pitch: 0, onto: 0, pose: "work" },
];

export type ClipSample = {
  pitch: number;
  onto: number;
  from: ClipPose;
  to: ClipPose;
  mix: number;
  drop: number;
};

export function sampleClip(verb: UseVerb, u: number): ClipSample {
  const keys = verb === "sleep" ? SLEEP : verb === "sit" ? SIT : TASK;
  const t = Math.min(1, Math.max(0, u));
  let index = 0;
  while (index < keys.length - 2 && keys[index + 1].u < t) index += 1;
  const a = keys[index];
  const b = keys[Math.min(keys.length - 1, index + 1)];
  const span = Math.max(1e-4, b.u - a.u);
  const local = Math.min(1, Math.max(0, (t - a.u) / span));
  const smooth = local * local * (3 - 2 * local);
  const dropOf = (pose: ClipPose) => (pose === "sit" ? 1 : 0);
  return {
    pitch: a.pitch + (b.pitch - a.pitch) * smooth,
    onto: a.onto + (b.onto - a.onto) * smooth,
    from: a.pose,
    to: b.pose,
    mix: a.pose === b.pose ? 1 : smooth,
    drop: dropOf(a.pose) + (dropOf(b.pose) - dropOf(a.pose)) * smooth,
  };
}

/** Where the clip is, from the sim's stage clock. Hold is fully settled. */
export function clipAmount(verb: UseVerb, stage: UseStage | undefined, stageTime = 0): number {
  const ease = (value: number) => {
    const x = Math.min(1, Math.max(0, value));
    return x * x * (3 - 2 * x);
  };
  if (stage === "exit") return 1 - ease(stageTime / EXIT_SECONDS[verb]);
  if (stage === "enter") return ease(stageTime / ENTER_SECONDS[verb]);
  return 1;
}
