/**
 * Creator mode: entering takes the household's members into a draft session, holds the sim,
 * hides the world and the HUD, and puts up the stage and the shell; Done writes the members back
 * (Cancel drops them), and either way the game comes back as it was.
 *
 * The DOM shell is `createShell` from src/creator/ui/shell.ts.
 */
import type * as THREE from "three";
import type { Agent, World } from "../sim/types";
import type { Session, Shell } from "./contracts";
import { commitMembers, membersOf } from "./draft";
import { createSession } from "./session";
import { createStage, type CreatorStage } from "./stage/stage";
import { createShell } from "./ui/shell";

export type CreatorHost = {
  world(): World;
  renderer: THREE.WebGLRenderer;
  /** The sim's pace now (0 = held). */
  pace(): number;
  setPace(scale: number): void;
  /** Hide (true) or show the world's HUD while the creator is open. */
  hideGame(hidden: boolean): void;
  /** New residents made on Done, for the view to draw. */
  agentsAdded(agents: Agent[]): void;
  /** Give the world view its size back after the stage had the canvas. */
  restoreView(): void;
  toast?(text: string): void;
};

export type CreatorMode = {
  active(): boolean;
  /** Open on a household (default: the player's), focused on one member (default: the player). */
  enter(householdId?: string, focusAgentId?: string): void;
  /** False when Done failed: nothing was written and the creator stays open. */
  exit(commit: boolean): boolean;
  session(): Session | null;
  stage(): CreatorStage | null;
};

/**
 * How long a preview (a hover) waits before it is built, when it needs a build. (Shape drags are
 * shown by morphing the skin and built once on release; the shell keeps the stage in step with
 * the session and is the only handler of sculpt drags.)
 */
export const PREVIEW_DEBOUNCE = 250;

function storage(): Storage | null {
  try {
    return typeof localStorage !== "undefined" ? localStorage : null;
  } catch {
    return null;
  }
}

export function createCreatorMode(host: CreatorHost): CreatorMode {
  let open: {
    householdId: string;
    pace: number;
    root: HTMLElement;
    session: Session;
    stage: CreatorStage;
    shell: Shell;
    swallow: (event: KeyboardEvent) => void;
  } | null = null;

  const mode: CreatorMode = {
    active: () => open !== null,
    session: () => open?.session ?? null,
    stage: () => open?.stage ?? null,
    enter(householdId, focusAgentId) {
      if (open) return;
      const world = host.world();
      const player = world.agents.find((a) => a.role === "player") ?? world.agents[0];
      const focusAgent = world.agents.find((a) => a.id === focusAgentId) ?? player;
      const hh = householdId ?? focusAgent?.householdId ?? world.households[0]?.id;
      if (!hh) return;
      const members = membersOf(world, hh);
      if (members.length === 0) return;
      const focus = Math.max(0, members.findIndex((m) => m.agentId === focusAgent?.id));

      const pace = host.pace();
      host.setPace(0);
      host.hideGame(true);

      const root = document.createElement("div");
      root.className = "creator-root";
      root.tabIndex = -1;
      root.setAttribute("role", "application");
      root.setAttribute("aria-label", "Make a person");
      Object.assign(root.style, { position: "fixed", inset: "0", zIndex: "40", overflow: "hidden", background: "#e9e1d6", outline: "none" } satisfies Partial<CSSStyleDeclaration>);
      const stageHost = document.createElement("div");
      stageHost.className = "creator-stage";
      Object.assign(stageHost.style, { position: "absolute", inset: "0" } satisfies Partial<CSSStyleDeclaration>);
      root.appendChild(stageHost);
      document.body.appendChild(root);

      const session = createSession(members, { focus });
      const stage = createStage(host.renderer, stageHost);
      const deps = { session, stage, library: storage(), onExit: (commit: boolean) => mode.exit(commit) };
      const shell = createShell(deps);
      if (!shell.root.isConnected) root.appendChild(shell.root);
      // The figure lives in the shell's stage frame (between the rail and the drawer), not behind
      // the shell: move the stage's host there. Its ResizeObserver resizes the renderer to fit, and
      // the shell's own "fitting…" ring replaces the stage's note.
      const slot = shell.root.querySelector<HTMLElement>(".cr-stage-slot");
      if (slot) {
        slot.appendChild(stageHost);
        shell.root.querySelector(".cr-stage")?.classList.remove("is-behind");
        stageHost.querySelector(".creator-fitting")?.remove();
      }
      // Keys typed in the creator never reach the game.
      const swallow = (event: KeyboardEvent) => event.stopPropagation();
      root.addEventListener("keydown", swallow);
      root.addEventListener("keyup", swallow);
      open = { householdId: hh, pace, root, session, stage, shell, swallow };
      root.focus({ preventScroll: true });
    },
    exit(commit) {
      if (!open) return true;
      const o = open;
      let added: Agent[] = [];
      if (commit) {
        try {
          // (commitMembers prepares every member before writing and puts back what it wrote if a
          // write fails, so a failure leaves the world as it was.)
          added = commitMembers(host.world(), o.householdId, o.session.commit());
        } catch (error) {
          // The creator stays open with the player's changes (the shell says so), so Done can be
          // tried again or Cancel chosen.
          console.error("creator: Done failed", error);
          return false;
        }
      }
      open = null;
      if (added.length) host.agentsAdded(added);
      o.shell.dispose();
      o.stage.dispose();
      o.root.remove();
      host.restoreView();
      host.setPace(o.pace);
      host.hideGame(false);
      return true;
    },
  };
  return mode;
}
