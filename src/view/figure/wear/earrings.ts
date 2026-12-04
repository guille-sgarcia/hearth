/**
 * Earrings, each ear on its own: at the lobe a stud, a hoop, a drop, a huggie or a fine chain;
 * higher up the ear a helix ring, a cuff or a tragus stud. Pinned to the baked ear-lobe landmark
 * and the ear's own rim, so they follow the ear's height, angle and lobe sliders.
 */
import * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { drop, ring, stud, wire } from "./mesh";
import { HOUSE_GOLD, metal, stone } from "./metal";
import { landmarkCentre, pinToHead, pinVertex, vertexAt, type Pin, type V3, type WearContext } from "./pin";

type EarItem = RenderLook["earL"];
type UpperItem = RenderLook["earUpL"];

/**
 * What each ear wears at the lobe, and in what metal. The v1 `earrings` key (both ears the same,
 * in the house gold) still draws when neither side is set, so a look from before sides existed
 * looks as it did.
 */
export function lobeItems(look: RenderLook): { item: EarItem; color: string }[] {
  const v1: EarItem = look.earrings === "studs" ? "stud" : look.earrings === "hoops" ? "hoop" : "none";
  if (look.earL === "none" && look.earR === "none") return [{ item: v1, color: HOUSE_GOLD }, { item: v1, color: HOUSE_GOLD }];
  return [{ item: look.earL, color: look.earLColor }, { item: look.earR, color: look.earRColor }];
}

type Kit = { owned: { dispose: () => void }[]; added: THREE.Object3D[] };

function mesh(kit: Kit, geometry: THREE.BufferGeometry, material: THREE.Material): THREE.Mesh {
  kit.owned.push(geometry);
  const m = new THREE.Mesh(geometry, material);
  m.name = "earring";
  m.castShadow = true;
  return m;
}

/** One lobe piece, made round the lobe's centre (side 1 = the person's left). */
function lobePiece(kit: Kit, item: EarItem, color: string, side: 1 | -1): THREE.Group | null {
  if (item === "none") return null;
  const gold = metal(color);
  kit.owned.push(gold);
  const g = new THREE.Group();
  g.name = "earring";
  // What hangs below the lobe swings from it: the per-frame swing turns this group toward the
  // world's down (see swingDangles), so it hangs whatever the head does.
  const hang = new THREE.Group();
  hang.name = "earring-dangle";
  hang.userData.dangle = { side, reach: item === "chain" ? 0.03 : item === "drop" ? 0.012 : 0.018 };
  if (item === "stud") {
    const s = mesh(kit, stud(0.0034), gold);
    s.position.set(side * 0.001, -0.001, 0);
    g.add(s);
  } else if (item === "hoop") {
    const h = mesh(kit, new THREE.TorusGeometry(0.0095, 0.0011, 8, 24), gold);
    h.position.set(side * 0.001, -0.009, 0);
    h.rotation.y = Math.PI / 2 - side * 0.25;
    hang.add(h);
    g.add(hang);
  } else if (item === "huggie") {
    // A small, thick ring hugging the lobe.
    const h = mesh(kit, ring(0.0042, 0.0014), gold);
    h.position.set(side * 0.0012, -0.003, 0);
    h.rotation.y = Math.PI / 2 - side * 0.2;
    g.add(h);
  } else if (item === "drop") {
    // A short wire and a faceted stone below the lobe.
    const w = mesh(kit, wire(0.008, 0.0005), gold);
    w.position.set(side * 0.001, -0.0015, 0);
    const gem = stone(color === HOUSE_GOLD || !color ? "#3c6e9a" : new THREE.Color(color).multiplyScalar(0.7).getStyle());
    kit.owned.push(gem);
    const d = mesh(kit, drop(0.0042), gem);
    d.position.set(side * 0.001, -0.0095, 0);
    const cap = mesh(kit, stud(0.0018), gold);
    cap.position.set(side * 0.001, -0.001, 0);
    hang.add(w, d);
    g.add(hang, cap);
  } else if (item === "chain") {
    // A fine chain falling a little way, a bead at its end.
    const w = mesh(kit, wire(0.028, 0.00045), gold);
    w.position.set(side * 0.001, -0.001, 0);
    const bead = mesh(kit, stud(0.0019), gold);
    bead.position.set(side * 0.001, -0.03, 0);
    hang.add(w, bead);
    g.add(hang);
  }
  return g;
}

/** The ear's rim points on one side, from the ear's own vertices (the ear weight `person.ear`). */
function earPoints(ctx: WearContext, side: 1 | -1): { top: Pin; outer: Pin; tragus: Pin } | null {
  const { person } = ctx;
  const P = person.human.positions;
  const lobe = landmarkCentre(person, side === 1 ? "earLobeL" : "earLobeR");
  let top = -1, outer = -1, tragus = -1;
  for (let v = 0; v < person.ear.length; v++) {
    if (person.ear[v] < 0.5 || Math.sign(P[v * 3]) !== side) continue;
    const y = P[v * 3 + 1];
    if (top < 0 || y > P[top * 3 + 1]) top = v;
  }
  if (top < 0) return null;
  const topY = P[top * 3 + 1];
  for (let v = 0; v < person.ear.length; v++) {
    if (person.ear[v] < 0.5 || Math.sign(P[v * 3]) !== side) continue;
    const y = P[v * 3 + 1];
    if (y > lobe[1] + 0.015 && y < topY - 0.008 && (outer < 0 || Math.abs(P[v * 3]) > Math.abs(P[outer * 3]))) outer = v;
    if (y > lobe[1] + 0.006 && y < lobe[1] + 0.024 && (tragus < 0 || P[v * 3 + 2] > P[tragus * 3 + 2])) tragus = v;
  }
  return { top: pinVertex(person, top), outer: pinVertex(person, Math.max(0, outer < 0 ? top : outer)), tragus: pinVertex(person, Math.max(0, tragus < 0 ? top : tragus)) };
}

function upperPiece(kit: Kit, item: UpperItem, color: string, side: 1 | -1): THREE.Group | null {
  if (item === "none") return null;
  const silver = metal(color, "#c9ccd2");
  kit.owned.push(silver);
  const g = new THREE.Group();
  g.name = "earring";
  if (item === "helix") {
    // A small ring through the top of the rim, standing in the ear's plane.
    const h = mesh(kit, ring(0.0038, 0.0007), silver);
    h.rotation.y = Math.PI / 2;
    h.position.set(side * 0.0006, -0.002, -0.001);
    g.add(h);
  } else if (item === "cuff") {
    // A band clasping the outer rim halfway up.
    const c = mesh(kit, ring(0.0045, 0.0012, Math.PI * 1.3), silver);
    c.rotation.set(0, 0, Math.PI * 0.85);
    c.position.set(side * -0.001, 0, 0);
    g.add(c);
  } else if (item === "tragus") {
    const s = mesh(kit, stud(0.0019), silver);
    s.position.set(0, 0, 0.0008);
    g.add(s);
  }
  return g;
}

export function buildEarrings(look: RenderLook, ctx: WearContext, kit: Kit): void {
  const lobes = lobeItems(look);
  for (const [k, side, name] of [[0, 1, "earLobeL"], [1, -1, "earLobeR"]] as const) {
    const piece = lobePiece(kit, lobes[k].item, lobes[k].color, side);
    if (!piece) continue;
    const lobe = ctx.person.human.asset.landmarks[name];
    const centre: V3 = landmarkCentre(ctx.person, name);
    const pin: Pin = { ...pinVertex(ctx.person, lobe[0]), at: centre };
    pinToHead(ctx, piece, pin);
    kit.added.push(piece);
  }
  for (const [item, side] of [[look.earUpL, 1], [look.earUpR, -1]] as const) {
    if (item === "none") continue;
    const rim = earPoints(ctx, side);
    const piece = upperPiece(kit, item, look.earUpColor, side);
    if (!rim || !piece) continue;
    const pin = item === "helix" ? rim.top : item === "cuff" ? rim.outer : rim.tragus;
    pinToHead(ctx, piece, pin);
    kit.added.push(piece);
  }
}

/** Where each ear piece sits, rest frame (for tests): the lobes, then the upper-ear pins worn. */
export function earAnchors(look: RenderLook, ctx: WearContext): V3[] {
  const out: V3[] = [];
  const lobes = lobeItems(look);
  if (lobes[0].item !== "none") out.push(landmarkCentre(ctx.person, "earLobeL"));
  if (lobes[1].item !== "none") out.push(landmarkCentre(ctx.person, "earLobeR"));
  for (const [item, side] of [[look.earUpL, 1], [look.earUpR, -1]] as const) {
    const rim = item === "none" ? null : earPoints(ctx, side);
    if (rim) out.push(vertexAt(ctx.person, (item === "helix" ? rim.top : item === "cuff" ? rim.outer : rim.tragus).v));
  }
  return out;
}

type Dangle = { side: 1 | -1; reach: number; dir?: THREE.Vector3; vel?: THREE.Vector3; last?: THREE.Vector3 };

const _down = new THREE.Vector3(0, -1, 0);
const _at = new THREE.Vector3();
const _parentTurn = new THREE.Quaternion();
const _local = new THREE.Vector3();
const _pull = new THREE.Vector3();

/**
 * Swing every hanging earring under `head` toward the world's down: a hoop, a drop or a chain
 * pendulum from its lobe, trailing a little as the head moves and settling back. Lying on the
 * side, the one on the lower ear lies flat against the head rather than through it.
 */
export function swingDangles(head: THREE.Object3D, dt: number): void {
  const step = Math.min(0.05, Math.max(0, dt));
  head.traverse((object) => {
    const state = object.userData.dangle as Dangle | undefined;
    if (!state || !object.parent) return;
    object.parent.updateMatrixWorld(true);
    object.parent.getWorldPosition(_at);
    object.parent.getWorldQuaternion(_parentTurn);
    if (!state.dir || !state.vel || !state.last) {
      state.dir = _down.clone();
      state.vel = new THREE.Vector3();
      state.last = _at.clone();
    }
    // The lobe moving drags the top of the pendulum; the piece below lags behind it.
    _pull.copy(_at).sub(state.last).divideScalar(Math.max(state.reach, 0.005));
    state.last.copy(_at);
    if (step > 0) {
      state.dir.addScaledVector(_pull, -0.6);
      state.vel.addScaledVector(_down.clone().sub(state.dir), 120 * step).multiplyScalar(Math.max(0, 1 - 9 * step));
      state.dir.addScaledVector(state.vel, step);
    }
    state.dir.normalize();
    // In the ear's own frame; never into the head.
    _local.copy(state.dir).applyQuaternion(_parentTurn.invert());
    if (_local.x * state.side < 0) _local.x = 0;
    if (_local.lengthSq() < 1e-8) _local.set(0, -1, 0);
    _local.normalize();
    object.quaternion.setFromUnitVectors(_down, _local);
  });
}
