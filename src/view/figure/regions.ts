/**
 * Where on a figure a point lies, for sculpting by dragging on the person: the body's regions
 * (upper arm, thigh, belly...) and the face's (nose, brow, jaw...). Regions are symmetric: both
 * arms are "upperArm". The creator's region table (src/creator/regions.ts) maps each of these
 * ids to the shape keys a drag on it moves.
 *
 * Everything is measured in the figure's own rest frame (the frame its geometry is in, before
 * skinning and before the figure's height scale), so a hit is classed by the rest position of the
 * vertex it struck, whatever the pose.
 */
import type * as THREE from "three";
import { BONE } from "./body";
import type { Figure } from "./build";
import { humanAsset } from "./human";

export const BODY_REGIONS = [
  "neck", "shoulders", "chest", "back", "waist", "belly", "hips", "seat",
  "upperArm", "forearm", "hand", "thigh", "calf", "foot",
] as const;
export const FACE_REGIONS = ["skull", "forehead", "brow", "eye", "nose", "cheek", "mouth", "chin", "jaw", "ear"] as const;
export type FigureRegion = (typeof BODY_REGIONS)[number] | (typeof FACE_REGIONS)[number];
export const FIGURE_REGIONS: readonly FigureRegion[] = [...BODY_REGIONS, ...FACE_REGIONS];

type V3 = [number, number, number];

/** What the classifier needs from one figure, measured once. */
type Frame = {
  joints: V3[];
  waistY: number;
  hipHalf: number;
  shoulderHalf: number;
  waistZ: number;
  eye: V3;
  brow: V3;
  mouth: V3;
  mouthHalf: number;
  ear: V3;
  /** Region of each render vertex of the body mesh. */
  body: Uint8Array;
  bodyMesh: THREE.SkinnedMesh;
};
const frames = new WeakMap<Figure, Frame>();

function centroid(list: ArrayLike<number>, at: (v: number) => V3): V3 {
  const c: V3 = [0, 0, 0];
  for (let i = 0; i < list.length; i++) {
    const p = at(list[i]);
    for (let a = 0; a < 3; a++) c[a] += p[a] / list.length;
  }
  return c;
}

function frameOf(figure: Figure): Frame | null {
  const kept = frames.get(figure);
  if (kept) return kept;
  const bodyMesh = figure.group.getObjectByName("body") as THREE.SkinnedMesh | undefined;
  if (!bodyMesh) return null;
  const asset = humanAsset();
  const position = bodyMesh.geometry.getAttribute("position");
  // A welded vertex's rest position: from the first render vertex made from it.
  const first = new Int32Array(asset.header.welded).fill(-1);
  asset.remap.forEach((v, r) => {
    if (first[v] < 0) first[v] = r;
  });
  const at = (v: number): V3 => {
    const r = Math.max(0, first[v]);
    return [position.getX(r), position.getY(r), position.getZ(r)];
  };
  const marks = figure.plan.marks;
  const corners = Array.from(asset.landmarks.mouthCorners, at);
  const frame: Frame = {
    joints: figure.plan.joints as V3[],
    waistY: marks.waistY,
    hipHalf: marks.hipHalf,
    shoulderHalf: Math.abs(marks.shoulder[0]),
    waistZ: figure.plan.joints[BONE.spine][2],
    eye: centroid(asset.landmarks.eyeLoopL, at),
    // (The brow line a little over the eye: the brow landmark is a broad patch reaching well up the forehead.)
    brow: [0, 0, 0],
    mouth: centroid(asset.landmarks.lipLoop, at),
    mouthHalf: corners.length ? Math.max(...corners.map((p) => Math.abs(p[0]))) : 0.025,
    ear: centroid(asset.landmarks.earLobeL, at),
    body: new Uint8Array(position.count),
    bodyMesh,
  };
  frame.brow = [frame.eye[0], frame.eye[1] + 0.026, frame.eye[2]];
  const bones = bodyMesh.geometry.getAttribute("skinIndex");
  for (let r = 0; r < position.count; r++) frame.body[r] = FIGURE_REGIONS.indexOf(classify(frame, position.getX(r), position.getY(r), position.getZ(r), bones.getX(r)));
  frames.set(figure, frame);
  return frame;
}

/** The region of a rest-frame point carried mostly by `bone`. */
function classify(f: Frame, x: number, y: number, z: number, bone: number): FigureRegion {
  const ax = Math.abs(x);
  switch (bone) {
    case BONE.armL: case BONE.armR: return "upperArm";
    case BONE.foreL: case BONE.foreR: return "forearm";
    case BONE.handL: case BONE.handR: return "hand";
    case BONE.legL: case BONE.legR: {
      // (The outside of the top of the thigh, round the hip joint, is the hip.)
      const leg = f.joints[BONE.legL];
      return y > leg[1] - 0.04 && ax > Math.abs(leg[0]) && z > f.joints[BONE.hips][2] - 0.03 ? "hips" : "thigh";
    }
    case BONE.shinL: case BONE.shinR: return "calf";
    case BONE.footL: case BONE.footR: return "foot";
    case BONE.neck: return "neck";
    case BONE.chest: return ax > f.shoulderHalf * 0.6 ? "shoulders" : z > f.waistZ ? "chest" : "back";
    case BONE.spine: return z > f.waistZ + 0.02 && y < f.waistY + 0.03 ? "belly" : z < f.waistZ - 0.02 ? "back" : "waist";
    case BONE.hips: {
      const hip = f.joints[BONE.hips];
      if (z < hip[2] - 0.03) return "seat";
      return ax > f.hipHalf * 0.5 ? "hips" : "belly";
    }
    default: break;
  }
  // The head.
  const ear = f.ear, eye = f.eye;
  if (ax > eye[0] + 0.035 && Math.hypot(ax - ear[0], y - ear[1] - 0.02, z - ear[2]) < 0.045) return "ear";
  const front = z > eye[2] - 0.035;
  if (!front) return y < f.mouth[1] ? "jaw" : "skull";
  if (y > f.brow[1] + 0.014) return y > f.brow[1] + 0.075 ? "skull" : "forehead";
  if (y > f.brow[1] - 0.012 && ax > 0.012) return "brow";
  if (Math.hypot(ax - eye[0], y - eye[1]) < 0.02) return "eye";
  if (ax < 0.021 && y < f.brow[1] && y > f.mouth[1] + 0.012 && z > eye[2] + 0.005) return "nose";
  if (ax < f.mouthHalf * 1.15 && Math.abs(y - f.mouth[1]) < 0.013) return "mouth";
  if (y < f.mouth[1] - 0.013) return ax < 0.028 ? "chin" : "jaw";
  return "cheek";
}

/**
 * The region a ray hit on the figure lies in: on the skin or on anything worn over it (classed by
 * the struck vertex's rest position and the bone that carries it). Null for a miss or for a part
 * not on the body (hair, eyes, jewellery).
 */
export function regionOfHit(figure: Figure, hit: THREE.Intersection): FigureRegion | null {
  const frame = frameOf(figure);
  if (!frame || !hit.face) return null;
  const mesh = hit.object as THREE.Mesh;
  if (mesh === frame.bodyMesh) {
    const code = frame.body[hit.face.a];
    return FIGURE_REGIONS[code] ?? null;
  }
  const geometry = mesh.geometry as THREE.BufferGeometry | undefined;
  const bones = geometry?.getAttribute("skinIndex");
  const position = geometry?.getAttribute("position");
  if (!geometry || !bones || !position || !(mesh as THREE.SkinnedMesh).isSkinnedMesh) return null;
  const v = hit.face.a;
  return classify(frame, position.getX(v), position.getY(v), position.getZ(v), bones.getX(v));
}

/** The body mesh's render vertices in a region (for a highlight). Empty before the figure is built. */
export function regionVertices(figure: Figure, region: FigureRegion): Uint32Array {
  const frame = frameOf(figure);
  if (!frame) return new Uint32Array(0);
  const code = FIGURE_REGIONS.indexOf(region);
  const out: number[] = [];
  for (let r = 0; r < frame.body.length; r++) if (frame.body[r] === code) out.push(r);
  return Uint32Array.from(out);
}

/** The region of a body-mesh render vertex (tests and tools). */
export function regionOfVertex(figure: Figure, r: number): FigureRegion | null {
  const frame = frameOf(figure);
  return frame ? (FIGURE_REGIONS[frame.body[r]] ?? null) : null;
}
