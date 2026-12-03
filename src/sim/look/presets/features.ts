/**
 * Per-feature presets: eyes 8, nose 10, mouth 8, jaw 3 + chin 3, brows 6, ears 5. Each patch
 * touches only the keys of its own shape group (tested). Built over live keys; extended as more
 * face keys go live.
 */
import type { ShapeGroup } from "../shape-keys";
import type { ShapePatch, ShapePreset } from "../types";

function group(g: ShapeGroup, rows: readonly (readonly [string, string, ShapePatch])[]): ShapePreset[] {
  return rows.map(([id, label, patch]) => ({ id: `feature.${g}.${id}`, label, scope: "feature", group: g, patch }));
}

export const FEATURE_PRESETS: readonly ShapePreset[] = Object.freeze([
  ...group("eyes", [
    ["wide", "Wide open", { eyeSize: 0.72, eyeSpacing: 0.5, eyeTilt: 0.5 }],
    ["narrow", "Narrow", { eyeSize: 0.3, eyeTilt: 0.5 }],
    ["upturned", "Upturned", { eyeSize: 0.55, eyeTilt: 0.72 }],
    ["downturned", "Downturned", { eyeSize: 0.5, eyeTilt: 0.28 }],
    ["close", "Close-set", { eyeSpacing: 0.3, eyeSize: 0.5 }],
    ["far", "Wide-set", { eyeSpacing: 0.72, eyeSize: 0.52 }],
    ["small", "Small and bright", { eyeSize: 0.35, eyeSpacing: 0.45, eyeTilt: 0.58 }],
    ["almond", "Almond", { eyeSize: 0.48, eyeTilt: 0.62, eyeSpacing: 0.52 }],
  ]),
  ...group("nose", [
    ["button", "Button", { noseSize: 0.25, noseWidth: 0.45 }],
    ["small", "Small", { noseSize: 0.35, noseWidth: 0.38 }],
    ["straight", "Straight", { noseSize: 0.5, noseWidth: 0.45 }],
    ["long", "Long", { noseSize: 0.75, noseWidth: 0.45 }],
    ["broad", "Broad", { noseSize: 0.5, noseWidth: 0.75 }],
    ["fine", "Fine", { noseSize: 0.55, noseWidth: 0.25 }],
    ["strong", "Strong", { noseSize: 0.7, noseWidth: 0.65 }],
    ["soft", "Soft", { noseSize: 0.4, noseWidth: 0.6 }],
    ["tall", "Tall and narrow", { noseSize: 0.82, noseWidth: 0.3 }],
    ["short-wide", "Short and wide", { noseSize: 0.3, noseWidth: 0.7 }],
  ]),
  ...group("mouth", [
    ["full", "Full", { lips: 0.78, mouthWidth: 0.5 }],
    ["thin", "Thin", { lips: 0.25, mouthWidth: 0.5 }],
    ["wide", "Wide", { lips: 0.5, mouthWidth: 0.75 }],
    ["small", "Small", { lips: 0.5, mouthWidth: 0.3 }],
    ["smiling", "Smiling", { lips: 0.55, smile: 0.75 }],
    ["serious", "Serious", { lips: 0.45, smile: 0.3 }],
    ["pout", "Pout", { lips: 0.72, mouthWidth: 0.35, smile: 0.45 }],
    ["broad-smile", "Broad smile", { lips: 0.6, mouthWidth: 0.7, smile: 0.7 }],
  ]),
  ...group("jaw", [
    ["soft", "Soft jaw", { jaw: 0.3 }],
    ["even", "Even jaw", { jaw: 0.5 }],
    ["square", "Square jaw", { jaw: 0.8 }],
  ]),
  ...group("chin", [
    ["short", "Short chin", { chin: 0.25 }],
    ["even", "Even chin", { chin: 0.5 }],
    ["strong", "Strong chin", { chin: 0.78 }],
  ]),
  ...group("brow", [
    ["light", "Light", { browWeight: 0.25, browArch: 0.5 }],
    ["heavy", "Heavy", { browWeight: 0.8, browArch: 0.45 }],
    ["arched", "Arched", { browWeight: 0.5, browArch: 0.8 }],
    ["level", "Level", { browWeight: 0.5, browArch: 0.2 }],
    ["fine-arch", "Fine arch", { browWeight: 0.3, browArch: 0.7 }],
    ["low-heavy", "Low and heavy", { browWeight: 0.72, browArch: 0.3 }],
  ]),
  ...group("ears", [
    ["small", "Small", { ears: 0.25 }],
    ["neat", "Neat", { ears: 0.4 }],
    ["even", "Even", { ears: 0.5 }],
    ["large", "Large", { ears: 0.68 }],
    ["prominent", "Prominent", { ears: 0.85 }],
  ]),
]);

/** The feature presets of one shape group. */
export function featurePresetsFor(g: ShapeGroup): readonly ShapePreset[] {
  return FEATURE_PRESETS.filter((p) => p.group === g);
}
