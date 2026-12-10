import type { Action, Agent, BodyChannels, ChannelId, PausedActivity } from "./types";

export type { BodyChannels, ChannelId, PausedActivity };

const IDS: readonly ChannelId[] = ["posture", "hands", "attention"];

export function emptyChannels(): BodyChannels {
  return { posture: null, hands: null, attention: null, paused: [] };
}

/** Which channel an activity occupies. Eating is the hands. Talking is attention. The rest is posture. */
export function channelOf(action: Action): ChannelId {
  if (action.type === "talk") return "attention";
  if (action.type === "use" && action.verb === "eat") return "hands";
  return "posture";
}

/**
 * Sleep, and the walk to it, take the hands and the attention as well as the posture.
 * Nothing else may use those until the sleep is over.
 */
export function blocksOf(action: Action): ChannelId[] {
  if (action.type === "use" && action.verb === "sleep") return ["hands", "attention"];
  if (action.type === "go" && action.next.type === "use" && action.next.verb === "sleep") return ["hands", "attention"];
  return [];
}

export function isBlocked(channels: BodyChannels, channel: ChannelId): boolean {
  for (const id of IDS) {
    const action = channels[id];
    if (action && blocksOf(action).includes(channel)) return true;
  }
  return false;
}

function remember(channels: BodyChannels, channel: ChannelId, action: Action): void {
  if (channels.paused.some((item) => item.action === action)) return;
  channels.paused.push({ channel, action });
}

/**
 * Put `action` on its channel.
 * The activity already there is paused, unless `redirect` replaces one walk with another.
 * A channel this action blocks is paused too.
 * If a running activity blocks this channel, the new one waits on the paused list.
 */
export function place(channels: BodyChannels, action: Action, redirect = false): void {
  const channel = channelOf(action);
  const current = channels[channel];
  if (current && current !== action) {
    const swappedWalk = redirect && current.type === "go" && action.type === "go";
    if (!swappedWalk) remember(channels, channel, current);
    channels[channel] = null;
  }
  for (const blocked of blocksOf(action)) {
    if (blocked === channel) continue;
    const other = channels[blocked];
    if (!other) continue;
    remember(channels, blocked, other);
    channels[blocked] = null;
  }
  if (isBlocked(channels, channel)) {
    remember(channels, channel, action);
    return;
  }
  channels[channel] = action;
}

/** Running activities, posture then hands then attention. */
export function runningActivities(agent: Agent): Action[] {
  const channels = agent.channels;
  if (!channels) return agent.action ? [agent.action] : [];
  const list: Action[] = [];
  for (const id of IDS) {
    const action = channels[id];
    if (action) list.push(action);
  }
  return list;
}

/** Running and paused. A paused sit still holds its seat. */
export function activitiesOf(agent: Agent): Action[] {
  const channels = agent.channels;
  if (!channels) return agent.action ? [agent.action] : [];
  return [...runningActivities(agent), ...channels.paused.map((item) => item.action)];
}

export function talkActivity(agent: Agent): Extract<Action, { type: "talk" }> | null {
  const attention = agent.channels?.attention;
  if (attention?.type === "talk") return attention;
  for (const item of agent.channels?.paused ?? []) {
    if (item.channel === "attention" && item.action.type === "talk") return item.action;
  }
  if (!agent.channels && agent.action?.type === "talk") return agent.action;
  return null;
}

/** The running talk, not one sleep has paused. */
export function liveTalk(agent: Agent): Extract<Action, { type: "talk" }> | null {
  const attention = agent.channels?.attention;
  if (attention?.type === "talk") return attention;
  if (!agent.channels && agent.action?.type === "talk") return agent.action;
  return null;
}

export function sameActivity(a: Action, b: Action): boolean {
  if (a === b) return true;
  if (a.type !== b.type) return false;
  if (a.type === "use" && b.type === "use") return a.objectId === b.objectId && a.verb === b.verb && a.clip === b.clip && a.label === b.label;
  if (a.type === "talk" && b.type === "talk") return a.partnerId === b.partnerId;
  if (a.type === "shift" && b.type === "shift") return a.workplaceId === b.workplaceId;
  if (a.type === "go" && b.type === "go") {
    return a.waypoints.length === b.waypoints.length && a.next.type === b.next.type;
  }
  return false;
}

function known(channels: BodyChannels): Set<Action> {
  const set = new Set<Action>();
  for (const id of IDS) {
    const action = channels[id];
    if (action) set.add(action);
  }
  for (const item of channels.paused) set.add(item.action);
  return set;
}

/**
 * `channels` wins when it already describes `action` (a save stores both, as two copies).
 * A different `action` written from outside is taken onto its channel.
 * Clearing `action` from outside drops the channels.
 */
export function ensureChannels(agent: Agent): BodyChannels {
  if (!agent.channels) {
    agent.channels = emptyChannels();
    if (agent.action) place(agent.channels, agent.action);
    return agent.channels;
  }
  if (!agent.action) {
    if (runningActivities(agent).length > 0) agent.channels = emptyChannels();
    return agent.channels;
  }
  if (!known(agent.channels).has(agent.action)) {
    const current = agent.channels[channelOf(agent.action)];
    if (!(current && sameActivity(current, agent.action))) place(agent.channels, agent.action);
  }
  return agent.channels;
}

/** `action` stays the posture, so a walk or a sit still drives the body when the hands are busy. */
export function mirror(agent: Agent): void {
  const channels = agent.channels;
  if (!channels) return;
  agent.action = channels.posture ?? channels.hands ?? channels.attention ?? null;
  if (!agent.action && channels.paused.length === 0) delete agent.channels;
}

/**
 * What the view should pose. A staged action that is not one of the channel objects
 * (a pose frame, a cleared queue) wins on its own, so a stale mixer is not drawn on top.
 */
export function readChannels(agent: Agent): { posture: Action | null; hands: Action | null; attention: Action | null } {
  const channels = agent.channels;
  if (!channels) {
    const action = agent.action;
    if (action?.type === "talk") return { posture: null, hands: null, attention: action };
    return { posture: action, hands: null, attention: null };
  }
  if (agent.action && !known(channels).has(agent.action)) {
    const channel = channelOf(agent.action);
    return {
      posture: channel === "posture" ? agent.action : null,
      hands: channel === "hands" ? agent.action : null,
      attention: channel === "attention" ? agent.action : null,
    };
  }
  return { posture: channels.posture, hands: channels.hands, attention: channels.attention };
}

export function clearChannels(agent: Agent): void {
  delete agent.channels;
  agent.action = null;
}

/** Drop running and paused activities aimed at these objects. Returns the ones that were running. */
export function dropTargeted(agent: Agent, ids: ReadonlySet<string>): void {
  const channels = agent.channels;
  if (!channels) return;
  const hit = (action: Action): boolean => {
    if (action.type === "use") return ids.has(action.objectId);
    if (action.type === "go" && action.next.type === "use") return ids.has(action.next.objectId);
    return false;
  };
  for (const id of IDS) {
    const action = channels[id];
    if (action && hit(action)) channels[id] = null;
  }
  channels.paused = channels.paused.filter((item) => !hit(item.action));
  mirror(agent);
}

export function holdsObject(agent: Agent, objectId: string): boolean {
  for (const action of activitiesOf(agent)) {
    if (action.type === "use" && action.objectId === objectId) return true;
    if (action.type === "go" && action.next.type === "use" && action.next.objectId === objectId) return true;
  }
  return false;
}

/**
 * Bring paused activities back, newest first, onto channels that are free and not blocked.
 * `drop` is called for a posture use the person has walked away from, unless `wake` (sleep ended).
 */
export function resumePaused(
  channels: BodyChannels,
  wake: boolean,
  far: (action: Action) => boolean,
  drop: (action: Action) => void,
): void {
  const kept: PausedActivity[] = [];
  const dropped: Action[] = [];
  for (let i = channels.paused.length - 1; i >= 0; i--) {
    const item = channels.paused[i];
    if (channels[item.channel] || isBlocked(channels, item.channel)) {
      kept.push(item);
      continue;
    }
    if (!wake && item.channel === "posture" && item.action.type === "use" && far(item.action)) {
      dropped.push(item.action);
      continue;
    }
    channels[item.channel] = item.action;
  }
  channels.paused = kept.reverse();
  // Only once it is off the paused list: while listed, the piece still counted as held and stayed taken.
  for (const action of dropped) drop(action);
}
