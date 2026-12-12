/**
 * Interfaces between the creator's packages: the session (WP3, src/creator/session.ts), the stage
 * (WP3, src/creator/stage/stage.ts) and the DOM shell (WP4, src/creator/ui/shell.ts).
 * Types only: the factory functions are declared here as types (`CreateSession`, `CreateStage`,
 * `CreateShell`) and implemented, under the names `createSession`, `createStage` and
 * `createShell`, in the files above.
 */
import type * as THREE from "three";
import type { Framing, LookV2, Occasion, RandomPart, Wearing } from "../sim/look/types";
import type { LookEdit } from "../sim/look/edit";
import type { RenderLook } from "../sim/look/render";
import type { ShapeKey } from "../sim/look/shape-keys";

export type Zone = "body" | "face" | "hair" | "skin" | "makeup" | "clothes" | "extras" | "looks";
export const ZONES: readonly Zone[] = ["body", "face", "hair", "skin", "makeup", "clothes", "extras", "looks"];

export type Member = {
  agentId: string | null /* null = new */; first: string; family: string; look: LookV2; wearing: Wearing;
  /**
   * What the player changed of this member in the session: shape keys, slot paths and
   * `occasion:<o>` marks (a frame switch keeps those occasions' outfits). Part of the draft, so
   * undo puts them back; dropped on commit.
   */
  touched?: readonly string[];
};
export type View = {
  member: number; zone: Zone; tab: string;            // tab = slot or shape group
  occasion: Occasion; outfit: string;                 // the outfit being edited and shown
  scope: "person" | "outfit";                         // hair/makeup edits: base or this-outfit override
  sculpt: boolean; framing: Framing; profile: boolean;
};
export type Draft = { members: Member[]; view: View };

export type Op =
  | { t: "edit"; edit: LookEdit }                                  // on the current member
  | { t: "randomize"; parts: readonly RandomPart[]; seed: number; keep?: readonly RandomPart[] } // seed ⇒ redo is exact; keep = padlocked parts
  | { t: "member"; op: "add" | "remove" | "duplicate"; index?: number; look?: LookV2 }
  | { t: "name"; first?: string; family?: string }
  | { t: "view"; view: Partial<View> };                            // never an undo step

export type Session = {
  draft(): Draft;
  dispatch(op: Op, group?: string): void;     // same group as the last step ⇒ replaces it (one drag = one step)
  endGroup(): void;
  preview(look: LookV2 | null): void;         // hover/drag preview of the current member; never in history
  undo(): void; redo(): void; canUndo(): boolean; canRedo(): boolean;
  undoLabel(): string | null; redoLabel(): string | null;
  dirty(): boolean;
  touched(): ReadonlySet<string>;             // the current member's marks (Member.touched)
  current(): { look: LookV2; wearing: Wearing; render: RenderLook };   // what the stage shows (preview wins)
  subscribe(fn: (d: Draft) => void): () => void;
  commit(): Member[];                         // validated members for exitCreator
};
export type CreateSession = (members: Member[], opts?: { focus?: number; limit?: number }) => Session;

export type RegionId = string;                // keys of REGIONS in src/creator/regions.ts
export type HotRegion = "head" | "ear" | "face" | "torso" | "wrist" | "hand" | "legs" | "feet";
export type Pose = "stand" | "walk" | "sit" | "lie";
export type Stage = {
  canvas: HTMLCanvasElement;
  show(render: RenderLook, hint?: "fit" | "instant"): void;   // newest wins; old figure stays until swap
  previewShape(render: RenderLook | null): void;              // live morph during drag (no-op until WP5 ships it)
  frame(f: Framing, profile?: boolean): void;                 // eased 0.35 s
  turn(deltaYaw: number): void;
  pose(p: Pose): void;
  fitting(): boolean;
  setSculpt(on: boolean, scope: "body" | "face"): void;
  onSculpt: ((region: RegionId, d: { h: number; v: number }, phase: "start" | "move" | "end") => void) | null;
  onHover: ((region: RegionId | null, axes: { h?: ShapeKey; v?: ShapeKey } | null) => void) | null;
  onHotspot: ((hot: HotRegion, at: { x: number; y: number }) => void) | null;
  dispose(): void;
};
export type CreateStage = (renderer: THREE.WebGLRenderer, host: HTMLElement) => Stage;

/** What the DOM shell receives (WP4 implements createShell). */
/** `onExit` returns false when it could not close (a failed Done: the creator stays open). */
export type ShellDeps = { session: Session; stage: Stage; library: Storage | null; onExit(commit: boolean): void | boolean };
export type Shell = { root: HTMLElement; dispose(): void };
export type CreateShell = (deps: ShellDeps) => Shell;
