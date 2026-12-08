import { motiveLevels, needSetOf, traitAxis } from "./needs";
import type { Agent, Goal, GoalAction, GoalHorizon, World } from "./types";

/** Sim-minutes before a horizon starts its next period. A life goal does not turn over. */
export const HORIZON_MINUTES: Record<GoalHorizon, number> = {
  now: 30,
  today: 1440,
  week: 1440 * 7,
  month: 1440 * 30,
  year: 1440 * 365,
  life: Number.POSITIVE_INFINITY,
};

const HORIZONS: readonly GoalHorizon[] = ["now", "today", "week", "month", "year", "life"];

const WEIGHT: Record<GoalHorizon, number> = {
  now: 12,
  today: 9,
  week: 8,
  month: 6,
  year: 5,
  life: 4,
};

/** How hard a full, unfinished goal pulls. Near goals pull harder than a life aim. */
const PULL: Record<GoalHorizon, number> = {
  now: 0.85,
  today: 0.7,
  week: 0.55,
  month: 0.4,
  year: 0.3,
  life: 0.2,
};

/** Added utility is capped so a stack of goals cannot shout down a critical need. */
export const GOAL_CAP = 12;

export function clockMinute(world: World): number {
  return world.clock.day * 1440 + world.clock.minute;
}

function leans(agent: Agent): GoalAction[] {
  const ranked: { action: GoalAction; value: number }[] = [
    { action: "social", value: traitAxis(agent.traits.sociability, 0.5) },
    { action: "work", value: traitAxis(agent.traits.diligence, 0.5) },
    { action: "fun", value: traitAxis(agent.traits.playfulness, 0.5) },
    { action: "wash", value: traitAxis(agent.traits.neatness, 0.5) },
  ];
  ranked.sort((a, b) => b.value - a.value || (a.action < b.action ? -1 : 1));
  return ranked.map((item) => item.action);
}

/** The need that is clearly worst, or this person's leaning when several are close. */
export function pressingAction(agent: Agent): GoalAction {
  const levels = motiveLevels(agent);
  const rows: { action: GoalAction; urge: number }[] = [
    { action: "eat", urge: 100 - agent.needs.hunger },
    { action: "sleep", urge: 100 - agent.needs.energy },
    { action: "fun", urge: 100 - levels.fun },
    { action: "wash", urge: 100 - levels.hygiene },
  ];
  if (needSetOf(agent) === "wellbeing") {
    rows.push(
      { action: "social", urge: 100 - agent.needs.social },
      { action: "work", urge: 100 - agent.needs.purpose },
      { action: "comfort", urge: 100 - levels.comfort },
    );
  }
  rows.sort((a, b) => b.urge - a.urge);
  const top = rows[0];
  const next = rows[1];
  if (top && (!next || top.urge - next.urge > 12)) return top.action;
  return leans(agent)[0] ?? "fun";
}

/**
 * One goal at each horizon, taken from who they are and what is low right now.
 * No language model writes these. The character works on them without a click.
 */
export function seedGoals(agent: Agent, now: number): Goal[] {
  const preference = leans(agent);
  const chosen: Record<GoalHorizon, GoalAction> = {
    now: pressingAction(agent),
    today: preference[0] ?? "eat",
    week: preference[1] ?? "fun",
    month: preference[2] ?? "wash",
    year: preference[3] ?? "sleep",
    life: preference[0] ?? "fun",
  };
  return HORIZONS.map((horizon) => ({
    id: `${agent.id}:${horizon}`,
    horizon,
    action: chosen[horizon],
    progress: 0,
    weight: WEIGHT[horizon],
    since: now,
  }));
}

export function maintainGoals(world: World): void {
  const now = clockMinute(world);
  for (const agent of world.agents) {
    if (!agent.goals || agent.goals.length === 0) {
      agent.goals = seedGoals(agent, now);
      continue;
    }
    for (const goal of agent.goals) {
      const span = HORIZON_MINUTES[goal.horizon];
      const expired = Number.isFinite(span) && now - goal.since >= span;
      const done = goal.horizon === "now" && goal.progress >= 1;
      if (!expired && !done) continue;
      goal.progress = 0;
      goal.since = now;
      if (goal.horizon === "now") goal.action = pressingAction(agent);
    }
  }
}

function matches(goal: GoalAction, kind: string): boolean {
  if (goal === kind) return true;
  return goal === "social" && kind === "seek";
}

/** Utility this person's unfinished goals add to an action kind. */
export function goalBias(agent: Agent, kind: string): number {
  if (!agent.goals || agent.goals.length === 0) return 0;
  let sum = 0;
  for (const goal of agent.goals) {
    if (!matches(goal.action, kind)) continue;
    const progress = Math.max(0, Math.min(1, goal.progress));
    sum += goal.weight * (1 - progress) * PULL[goal.horizon];
  }
  return Math.min(GOAL_CAP, sum);
}

/** Doing the thing moves every matching goal forward. A life aim moves slowly. */
export function creditGoal(agent: Agent, kind: string): void {
  for (const goal of agent.goals ?? []) {
    if (!matches(goal.action, kind)) continue;
    const step = goal.horizon === "life" ? 0.08 : goal.horizon === "now" ? 1 : goal.horizon === "year" ? 0.12 : 0.35;
    goal.progress = Math.min(1, goal.progress + step);
  }
}
