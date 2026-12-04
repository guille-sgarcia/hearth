/**
 * Whole-body presets, about ten per frame, with our own names. Built only over live body keys;
 * applying one resets the body scope to defaults first, then applies the patch.
 */
import type { Frame } from "../../appearance";
import type { ShapePatch, ShapePreset } from "../types";

type Build = { id: string; label: string; fem: ShapePatch; masc: ShapePatch };

const BUILDS: readonly Build[] = [
  { id: "slight", label: "Slight",
    fem: { height: 0.4, weight: 0.2, muscle: 0.3, shoulders: 0.35, chest: 0.35, waist: 0.35, hips: 0.4 },
    masc: { height: 0.42, weight: 0.2, muscle: 0.3, shoulders: 0.35, chest: 0.35, waist: 0.38, hips: 0.42 } },
  { id: "wiry", label: "Wiry",
    fem: { height: 0.55, weight: 0.15, muscle: 0.6, shoulders: 0.45, chest: 0.4, waist: 0.3, hips: 0.4 },
    masc: { height: 0.6, weight: 0.15, muscle: 0.62, shoulders: 0.5, chest: 0.45, waist: 0.32, hips: 0.4 } },
  { id: "even", label: "Even",
    fem: { height: 0.5, weight: 0.4, muscle: 0.4 },
    masc: { height: 0.5, weight: 0.4, muscle: 0.45 } },
  { id: "sturdy", label: "Sturdy",
    fem: { height: 0.45, weight: 0.6, muscle: 0.6, shoulders: 0.6, chest: 0.55, waist: 0.6, hips: 0.6, legs: 0.42 },
    masc: { height: 0.45, weight: 0.6, muscle: 0.65, shoulders: 0.65, chest: 0.62, waist: 0.62, hips: 0.55, legs: 0.42 } },
  { id: "broad", label: "Broad",
    fem: { height: 0.6, weight: 0.5, muscle: 0.6, shoulders: 0.8, chest: 0.65, waist: 0.5 },
    masc: { height: 0.62, weight: 0.5, muscle: 0.65, shoulders: 0.85, chest: 0.72, waist: 0.5 } },
  { id: "soft", label: "Soft",
    fem: { weight: 0.72, muscle: 0.25, chest: 0.6, waist: 0.65, hips: 0.65 },
    masc: { weight: 0.72, muscle: 0.25, chest: 0.6, waist: 0.7, hips: 0.55 } },
  { id: "curvy", label: "Curvy",
    fem: { weight: 0.55, muscle: 0.35, chest: 0.75, waist: 0.38, hips: 0.82 },
    masc: { weight: 0.55, muscle: 0.35, chest: 0.62, waist: 0.45, hips: 0.7 } },
  { id: "athletic", label: "Athletic",
    fem: { height: 0.55, weight: 0.3, muscle: 0.82, shoulders: 0.65, chest: 0.5, waist: 0.38, hips: 0.5, legs: 0.55 },
    masc: { height: 0.58, weight: 0.3, muscle: 0.88, shoulders: 0.72, chest: 0.7, waist: 0.4, hips: 0.45, legs: 0.55 } },
  { id: "heavyset", label: "Heavyset",
    fem: { height: 0.5, weight: 0.9, muscle: 0.45, shoulders: 0.6, chest: 0.72, waist: 0.82, hips: 0.78 },
    masc: { height: 0.52, weight: 0.9, muscle: 0.5, shoulders: 0.65, chest: 0.75, waist: 0.85, hips: 0.65 } },
  { id: "long-limbed", label: "Long-limbed",
    fem: { height: 0.78, weight: 0.3, muscle: 0.4, shoulders: 0.45, waist: 0.4, legs: 0.82 },
    masc: { height: 0.8, weight: 0.3, muscle: 0.45, shoulders: 0.5, waist: 0.42, legs: 0.82 } },
];

function preset(b: Build, frame: Frame): ShapePreset {
  return {
    id: `body.${b.id}.${frame === "feminine" ? "f" : "m"}`,
    label: b.label,
    scope: "body",
    frames: [frame],
    patch: frame === "feminine" ? b.fem : b.masc,
  };
}

export const BODY_PRESETS: readonly ShapePreset[] = Object.freeze(
  BUILDS.flatMap((b) => [preset(b, "feminine"), preset(b, "masculine")]),
);

/** The presets offered on a frame. */
export function bodyPresetsFor(frame: Frame): readonly ShapePreset[] {
  return BODY_PRESETS.filter((p) => !p.frames || p.frames.includes(frame));
}
