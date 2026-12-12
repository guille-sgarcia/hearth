// Golden traces of the TypeScript sim, for the C# port to replay (game/tests/Sim/GoldenTests.cs).
// Runs createWorld(seed) headless with simulate, one sim hour (40 real seconds at the default pace)
// at a time, and writes a compact trace after every hour: the clock, then each agent's position,
// action, needs (rounded to 1e-6) and money.
// Each run is its own process, so module state (recent uses, the walk field, caches) starts fresh.
// Run from the repository root:
//   npx tsx game/tools/golden.ts 7 1     -> game/tests/fixtures/golden-seed7-1day.json
//   npx tsx game/tools/golden.ts 7 2     -> game/tests/fixtures/golden-seed7-2day.json
// With --time it also reports how long the run took (milliseconds per sim day).
import { writeFileSync } from "node:fs";
import { createWorld } from "../../src/sim/world";
import { simulate } from "../../src/sim/simulate";
import { motiveLevels } from "../../src/sim/needs";
import type { Action, Agent, World } from "../../src/sim/types";

const seed = Number(process.argv[2] ?? 7);
const days = Number(process.argv[3] ?? 1);
const timeIt = process.argv.includes("--time");

const r = (value: number): number => Math.round(value * 1e6) / 1e6;

function targetOf(action: Action | null): string | null {
  if (!action) return null;
  const a = action as Record<string, unknown>;
  const next = a.next as Record<string, unknown> | undefined;
  const aim = a.aim as Record<string, unknown> | undefined;
  const pick = (value: unknown): string | null => (typeof value === "string" ? value : null);
  if (action.type === "go") {
    return `${String(next?.type)}:${pick(next?.objectId) ?? pick(next?.partnerId) ?? pick(next?.workplaceId) ?? pick(next?.hostHouseholdId) ?? pick((next?.aim as Record<string, unknown> | undefined)?.place) ?? ""}`;
  }
  return pick(a.objectId) ?? pick(a.partnerId) ?? pick(a.workplaceId) ?? pick(aim?.place) ?? null;
}

function agentTrace(agent: Agent) {
  const motives = motiveLevels(agent);
  return {
    id: agent.id,
    x: r(agent.x),
    z: r(agent.z),
    story: agent.story ?? 0,
    action: agent.action?.type ?? null,
    target: targetOf(agent.action),
    needs: [r(agent.needs.hunger), r(agent.needs.energy), r(agent.needs.social), r(agent.needs.purpose), r(motives.fun), r(motives.hygiene), r(motives.comfort)],
    money: r(agent.money),
  };
}

function trace(world: World) {
  return { day: world.clock.day, minute: r(world.clock.minute), rng: world.rng, agents: world.agents.map(agentTrace) };
}

const world = createWorld(seed);
const hours = 24 * days;
const frames = [trace(world)];
const started = performance.now();
for (let hour = 0; hour < hours; hour += 1) {
  simulate(world, 40);
  frames.push(trace(world));
}
const elapsed = performance.now() - started;
const out = `game/tests/fixtures/golden-seed${seed}-${days}day.json`;
writeFileSync(out, JSON.stringify({ seed, days, frames }) + "\n");
console.log(`${out}: ${frames.length} frames`);
if (timeIt) console.log(`time: ${(elapsed / days).toFixed(0)} ms per sim day`);
