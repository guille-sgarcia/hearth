/**
 * The ONLY writer of `agent.appearance` (test/look-guard.test.ts checks it). `agent.look` and
 * `agent.wearing` are the saved truth; `agent.appearance` is derived from them and holds a full
 * RenderLook object (the figure reads the keys it knows).
 */
import { CATALOGUE } from "./catalogue";
import { wornLook } from "./project";
import { validateWearing } from "./validate";
import type { Agent } from "../types";
import type { Catalogue, LookV2, Wearing } from "./types";

export function setLook(agent: Agent, look: LookV2, cat: Catalogue = CATALOGUE): void {
  agent.look = look;
  agent.wearing = validateWearing(agent.wearing, look);
  agent.appearance = wornLook(look, agent.wearing, cat);
}

export function setWearing(agent: Agent, wearing: Wearing, cat: Catalogue = CATALOGUE): void {
  agent.wearing = validateWearing(wearing, agent.look);
  agent.appearance = wornLook(agent.look, agent.wearing, cat);
}

/**
 * For debug frames only (stage-frame.ts): lay render-look keys over the derived look until the next
 * setLook or setWearing. Never used in play, and never saved (appearance is not).
 */
export function overlayLook(agent: Agent, patch: Partial<Agent["appearance"]>): void {
  agent.appearance = { ...agent.appearance, ...patch };
}
