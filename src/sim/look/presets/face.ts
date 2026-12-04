/**
 * Twelve whole faces, with our own names, over the live face keys. Applying one resets the face
 * scope to defaults first. The randomizer starts a face from one of these.
 */
import type { ShapePreset } from "../types";

export const FACE_PRESETS: readonly ShapePreset[] = Object.freeze([
  { id: "face.bright", label: "Bright", scope: "face", patch: { eyeSize: 0.65, smile: 0.62, cheeks: 0.58, chin: 0.45, browArch: 0.58 } },
  { id: "face.calm", label: "Calm", scope: "face", patch: { eyeSize: 0.45, eyeTilt: 0.45, smile: 0.5, browWeight: 0.45, lips: 0.5 } },
  { id: "face.keen", label: "Keen", scope: "face", patch: { eyeSize: 0.42, eyeTilt: 0.6, jaw: 0.42, chin: 0.58, noseSize: 0.58, browArch: 0.62 } },
  { id: "face.gentle", label: "Gentle", scope: "face", patch: { jaw: 0.4, chin: 0.42, cheeks: 0.6, eyeSize: 0.58, lips: 0.58, browWeight: 0.4 } },
  { id: "face.steady", label: "Steady", scope: "face", patch: { jaw: 0.62, chin: 0.55, browWeight: 0.6, noseWidth: 0.55, mouthWidth: 0.55 } },
  { id: "face.elfin", label: "Elfin", scope: "face", patch: { headSize: 0.45, jaw: 0.3, chin: 0.62, eyeSize: 0.65, eyeTilt: 0.62, ears: 0.62, noseSize: 0.4 } },
  { id: "face.square", label: "Square-set", scope: "face", patch: { jaw: 0.78, chin: 0.6, cheeks: 0.45, browWeight: 0.62, mouthWidth: 0.58 } },
  { id: "face.round", label: "Round", scope: "face", patch: { jaw: 0.55, chin: 0.38, cheeks: 0.75, eyeSize: 0.55, noseSize: 0.42, lips: 0.58 } },
  { id: "face.long", label: "Long", scope: "face", patch: { headSize: 0.55, jaw: 0.42, chin: 0.72, noseSize: 0.65, cheeks: 0.4 } },
  { id: "face.heart", label: "Heart", scope: "face", patch: { jaw: 0.32, chin: 0.4, cheeks: 0.62, eyeSpacing: 0.55, browArch: 0.6, lips: 0.6 } },
  { id: "face.sharp", label: "Sharp", scope: "face", patch: { jaw: 0.6, chin: 0.65, cheeks: 0.35, noseSize: 0.6, noseWidth: 0.4, eyeTilt: 0.58 } },
  { id: "face.wide", label: "Open", scope: "face", patch: { eyeSpacing: 0.65, mouthWidth: 0.62, noseWidth: 0.6, cheeks: 0.55, smile: 0.58 } },
] satisfies ShapePreset[]);
