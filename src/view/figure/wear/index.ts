/**
 * What a person wears on the body besides clothes: the necklace, earrings each side, upper-ear
 * pieces, face piercings and glasses. Built against a finished figure's body and bones, and rebuilt on its
 * own (Figure.dress) when only these change.
 */
import type * as THREE from "three";
import type { RenderLook } from "../../../sim/look/render";
import { buildBuckles } from "./buckle";
import { buildEarrings } from "./earrings";
import { buildGlasses } from "./glasses";
import { hangAll, type Hanger } from "./hang";
import { buildNecklace } from "./necklace";
import { buildPiercings } from "./piercings";
import type { WearContext } from "./pin";

export type { WearContext } from "./pin";

export type Worn = {
  /** The pieces' root objects, each hung on a bone. */
  objects: readonly THREE.Object3D[];
  /** The pieces that hang and swing (hoops, drops, chains, a pendant). */
  hangers: readonly Hanger[];
  /**
   * Let the hanging pieces swing on for `dt` seconds, down along gravity from where their bones
   * are now (0 only re-aims them to the pose as it stands).
   */
  hang: (dt: number) => void;
  /** Take every piece off its bone and free its geometry and materials. */
  dispose: () => void;
};

export function buildWear(look: RenderLook, ctx: WearContext): Worn {
  const kit = { owned: [] as { dispose: () => void }[], added: [] as THREE.Object3D[], hangers: [] as Hanger[] };
  buildNecklace(look, ctx, kit);
  buildEarrings(look, ctx, kit);
  buildPiercings(look, ctx, kit);
  buildGlasses(look, ctx, kit);
  buildBuckles(ctx.buckles ?? [], ctx, kit);
  return {
    objects: kit.added,
    hangers: kit.hangers,
    hang: (dt) => {
      if (kit.hangers.length) hangAll(kit.hangers, dt);
    },
    dispose: () => {
      for (const object of kit.added) object.removeFromParent();
      for (const item of kit.owned) item.dispose();
      kit.added.length = 0;
      kit.owned.length = 0;
      kit.hangers.length = 0;
    },
  };
}
