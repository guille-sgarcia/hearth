/**
 * Face piercings: nose studs and rings on either wing, a septum ring, brow bars or rings, and a
 * lip stud, ring or side stud. Each is pinned to the skin near points worked out from the baked
 * landmarks (eyes, lips, nose tip), so it follows the face's sliders, and it rides the face's
 * moves (the jaw opening carries a lip ring with the lower lip).
 */
import * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { barbell, ring, stud } from "./mesh";
import { metal } from "./metal";
import { landmarkCentre, pinFront, pinNear, pinToHead, throughSkin, type Pin, type V3, type WearContext } from "./pin";

type Kit = { owned: { dispose: () => void }[]; added: THREE.Object3D[] };
type Spot = "noseL" | "noseR" | "septum" | "browL" | "browR" | "lip" | "lipSide" | "lipRing";

/** The face's reference points for one person (rest frame). */
function facePoints(ctx: WearContext): { eye: V3; tip: V3; lipLow: V3; mouth: V3 } {
  const { person } = ctx;
  const P = person.human.positions;
  const eye = person.eyes.centre[0] as V3;
  const mouth = landmarkCentre(person, "lipLoop");
  // The nose tip: the most forward skin on the midline between the eyes and the mouth.
  let tip: V3 = [0, (eye[1] + mouth[1]) / 2, eye[2] + 0.03];
  for (let v = 0; v < person.major.length; v++) {
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    if (Math.abs(x) < 0.006 && y < eye[1] - 0.01 && y > mouth[1] + 0.012 && z > tip[2]) tip = [x, y, z];
  }
  // The lower lip's lowest point on the midline.
  const lips = person.human.asset.landmarks.lipLoop;
  let lipLow: V3 = mouth;
  for (let i = 0; i < lips.length; i++) {
    const v = lips[i];
    if (Math.abs(P[v * 3]) < 0.008 && P[v * 3 + 1] < lipLow[1]) lipLow = [P[v * 3], P[v * 3 + 1], P[v * 3 + 2]];
  }
  return { eye, tip, lipLow, mouth };
}

/** Where each spot is pinned. */
export function piercingPin(ctx: WearContext, spot: Spot, side: 1 | -1 = 1): Pin {
  const { person } = ctx;
  const N = person.human.normals;
  const f = facePoints(ctx);
  switch (spot) {
    case "noseL":
    case "noseR": {
      // On the wing, beside and a little above the base of the nose.
      const s = spot === "noseL" ? 1 : -1;
      return pinFront(person, s * 0.0125, f.tip[1] - 0.001, (v) => N[v * 3] * s > 0.3);
    }
    case "septum":
      // The wall between the nostrils, under the tip.
      return pinNear(person, [0, f.tip[1] - 0.011, f.tip[2] - 0.007], (v) => N[v * 3 + 1] < -0.2);
    case "browL":
    case "browR": {
      // The outer third of the brow.
      const s = spot === "browL" ? 1 : -1;
      // (Its height from the brow landmark, a broad patch whose middle stands about 29 mm over the
      // brow's outer third, so the bar rises and falls with the brow's own slider.)
      const brow = landmarkCentre(person, spot === "browL" ? "browL" : "browR");
      return pinFront(person, s * (Math.abs(f.eye[0]) + 0.012), brow[1] - 0.029);
    }
    case "lip":
      // Under the middle of the lower lip, where the lip meets the chin.
      return pinFront(person, 0, f.mouth[1] - 0.015);
    case "lipSide":
      return pinFront(person, side * 0.014, f.mouth[1] - 0.012);
    case "lipRing":
      // Round the lower lip's edge, a little off the middle.
      return pinFront(person, side * 0.008, f.mouth[1] - 0.011);
  }
}

function piece(kit: Kit, geometry: THREE.BufferGeometry, material: THREE.Material): THREE.Mesh {
  kit.owned.push(geometry);
  const m = new THREE.Mesh(geometry, material);
  m.name = "piercing";
  return m;
}

/** A stud sitting on the skin at a pin. */
function studAt(kit: Kit, material: THREE.Material, pin: Pin, r = 0.0017): THREE.Group {
  const g = new THREE.Group();
  const s = piece(kit, stud(r), material);
  s.position.set(pin.normal[0] * r * 0.4, pin.normal[1] * r * 0.4, pin.normal[2] * r * 0.4);
  s.scale.set(1, 1, 1);
  g.add(s);
  return g;
}

/** A ring through the skin at a pin, hanging along `along`. */
function ringAt(kit: Kit, material: THREE.Material, pin: Pin, r: number, along: V3 = [0, -1, 0], normal: V3 = pin.normal): THREE.Group {
  const g = new THREE.Group();
  const q = throughSkin(normal, along);
  const m = piece(kit, ring(r, 0.0007), material);
  m.quaternion.copy(q);
  // (The ring's centre a little short of its radius along the hang, so its top passes through the skin.)
  const a = new THREE.Vector3(0, 1, 0).applyQuaternion(q);
  m.position.copy(a.multiplyScalar(r * 0.8));
  g.add(m);
  return g;
}

function lipSpot(look: RenderLook): Spot {
  return look.lipPierce === "side" ? "lipSide" : look.lipPierce === "ring" ? "lipRing" : "lip";
}

export function buildPiercings(look: RenderLook, ctx: WearContext, kit: Kit): void {
  const worn: [Spot, string, 1 | -1][] = [];
  if (look.noseL !== "none") worn.push(["noseL", look.noseL, 1]);
  if (look.noseR !== "none") worn.push(["noseR", look.noseR, -1]);
  if (look.septum !== "none") worn.push(["septum", look.septum, 1]);
  if (look.browPierceL !== "none") worn.push(["browL", look.browPierceL, 1]);
  if (look.browPierceR !== "none") worn.push(["browR", look.browPierceR, -1]);
  if (look.lipPierce !== "none") worn.push([lipSpot(look), look.lipPierce, 1]);
  if (!worn.length) return;
  const silver = metal(look.facePierceColor, "#c9ccd2");
  kit.owned.push(silver);
  for (const [spot, kind, side] of worn) {
    const pin = piercingPin(ctx, spot, side);
    let g: THREE.Group;
    if (spot === "septum") g = kind === "ring" ? ringAt(kit, silver, pin, 0.0042, [0, -1, 0.35], [0, 0, 1]) : studAt(kit, silver, pin, 0.0014);
    else if (spot === "browL" || spot === "browR") {
      if (kind === "ring") g = ringAt(kit, silver, pin, 0.0045, [0, -1, 0]);
      else {
        // A short bar standing through the brow, its balls showing above and below.
        g = new THREE.Group();
        const bar = piece(kit, barbell(0.009, 0.0005, 0.0015), silver);
        bar.position.set(pin.normal[0] * 0.0012, pin.normal[1] * 0.0012, pin.normal[2] * 0.0012);
        bar.rotation.z = side * 0.25;
        g.add(bar);
      }
    } else if (kind === "ring") g = spot === "lipRing" ? ringAt(kit, silver, pin, 0.0048, [0, 1, -0.6]) : ringAt(kit, silver, pin, 0.0042, [0, -1, 0]);
    else g = studAt(kit, silver, pin);
    g.name = "piercing";
    pinToHead(ctx, g, pin);
    kit.added.push(g);
  }
}

/** Every worn piercing's pin (tests). */
export function piercingPins(look: RenderLook, ctx: WearContext): Pin[] {
  const out: Pin[] = [];
  if (look.noseL !== "none") out.push(piercingPin(ctx, "noseL"));
  if (look.noseR !== "none") out.push(piercingPin(ctx, "noseR"));
  if (look.septum !== "none") out.push(piercingPin(ctx, "septum"));
  if (look.browPierceL !== "none") out.push(piercingPin(ctx, "browL"));
  if (look.browPierceR !== "none") out.push(piercingPin(ctx, "browR"));
  if (look.lipPierce !== "none") out.push(piercingPin(ctx, lipSpot(look)));
  return out;
}
