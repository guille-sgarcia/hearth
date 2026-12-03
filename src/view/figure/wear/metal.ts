/**
 * The metals jewellery and piercings are made of. A colour of "" means the piece's own default
 * (the gold every piece wore before colours could be chosen).
 */
import * as THREE from "three";
import { metalMaterial, pearlMaterial } from "../materials";

/** Today's gold: every necklace and earring was this before colours could be chosen. */
export const HOUSE_GOLD = "#e2b64e";

/** A metal of a colour (or the house gold for ""). Owned by the caller: dispose it with the piece. */
export function metal(color: string, fallback = HOUSE_GOLD): THREE.MeshStandardMaterial {
  return metalMaterial(color || fallback);
}

/** Pearls keep their own lustre whatever the metal of the clasp. */
export function pearl(): THREE.MeshPhysicalMaterial {
  return pearlMaterial();
}

/** A dark, glossy bead or gem set in a piece (a drop's stone). */
export function stone(color: string): THREE.MeshPhysicalMaterial {
  return new THREE.MeshPhysicalMaterial({ color, roughness: 0.12, metalness: 0, clearcoat: 1, clearcoatRoughness: 0.05 });
}
