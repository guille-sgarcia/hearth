/**
 * What a person wears on the body besides clothes: the necklace, earrings each side, upper-ear
 * pieces, face piercings and glasses. Built against a finished figure's body and bones, and rebuilt on its
 * own (Figure.dress) when only these change.
 */
import type * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { buildEarrings } from "./earrings";
import { buildGlasses } from "./glasses";
import { buildNecklace } from "./necklace";
import { buildPiercings } from "./piercings";
import type { WearContext } from "./pin";

export type { WearContext } from "./pin";

export type Worn = {
  /** The pieces' root objects, each hung on a bone. */
  objects: readonly THREE.Object3D[];
  /** Take every piece off its bone and free its geometry and materials. */
  dispose: () => void;
};

export function buildWear(look: RenderLook, ctx: WearContext): Worn {
  const kit = { owned: [] as { dispose: () => void }[], added: [] as THREE.Object3D[] };
  buildNecklace(look, ctx, kit.owned, kit.added);
  buildEarrings(look, ctx, kit);
  buildPiercings(look, ctx, kit);
  buildGlasses(look, ctx, kit);
  return {
    objects: kit.added,
    dispose: () => {
      for (const object of kit.added) object.removeFromParent();
      for (const item of kit.owned) item.dispose();
      kit.added.length = 0;
      kit.owned.length = 0;
    },
  };
}
