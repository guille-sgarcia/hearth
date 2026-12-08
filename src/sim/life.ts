import { placeOpen, weekdayName } from "./calendar";
import { CHUNKS } from "./layout";
import type { Agent, District, World } from "./types";
import { WORK_SITES } from "./workplaces";

const YEAR_DAYS = 365;

const KNOWN_AGE: Record<string, number> = {
  mira: 29,
  jonah: 31,
  adele: 44,
  ren: 27,
};

export type LifeStage = "child" | "youth" | "adult" | "elder";

export function knownAge(id: string): number {
  return KNOWN_AGE[id] ?? 32;
}

export function yearsOf(agent: Pick<Agent, "id" | "ageYears">): number {
  return typeof agent.ageYears === "number" && Number.isFinite(agent.ageYears) ? agent.ageYears : knownAge(agent.id);
}

export function lifeStage(years: number): LifeStage {
  if (years < 13) return "child";
  if (years < 18) return "youth";
  if (years < 65) return "adult";
  return "elder";
}

/** One sim day is one day of age. A birthday that changes a stage is remembered. */
export function ageResidents(world: World, days: number): void {
  if (!Number.isFinite(days) || days <= 0) return;
  for (const agent of world.agents) {
    const beforeYears = yearsOf(agent);
    const before = lifeStage(beforeYears);
    agent.ageYears = beforeYears + days / YEAR_DAYS;
    const after = lifeStage(agent.ageYears);
    if (after === before) continue;
    const first = agent.name.split(" ")[0];
    agent.memory.push({ minute: world.clock.minute, day: world.clock.day, text: `${first} is ${after} now` });
    if (agent.memory.length > 10) agent.memory.shift();
  }
}

function stageWord(stage: string, count: number): string {
  const plural: Record<string, string> = { child: "children", youth: "youths", adult: "adults", elder: "elders" };
  const label = count === 1 ? stage : (plural[stage] ?? `${stage}s`);
  return `${count} ${label}`;
}

function census(world: World): { residents: number; stages: string; homes: string } {
  const byHome = new Map<string, Record<string, number>>();
  for (const agent of world.agents) {
    const id = agent.homeChunkId || "lane";
    const stages = byHome.get(id) ?? {};
    const stage = lifeStage(yearsOf(agent));
    stages[stage] = (stages[stage] ?? 0) + 1;
    byHome.set(id, stages);
  }
  const homes = [...byHome.entries()]
    .sort((a, b) => a[0].localeCompare(b[0]))
    .map(([id, stages]) => {
      const name = CHUNKS.find((chunk) => chunk.id === id)?.name ?? id;
      const bits = Object.entries(stages)
        .sort((a, b) => a[0].localeCompare(b[0]))
        .map(([stage, count]) => stageWord(stage, count));
      return `${name} (${bits.join(", ")})`;
    });
  const stages = [...byHome.entries()]
    .sort((a, b) => a[0].localeCompare(b[0]))
    .map(([id, counts]) => `${id}:${Object.entries(counts).sort().map(([k, n]) => `${k}${n}`).join(",")}`)
    .join("|");
  return { residents: world.agents.length, stages, homes: homes.join("; ") || "nobody on the lane" };
}

function builtOf(world: World): number {
  const model = world.building;
  if (!model) return 0;
  return (
    model.walls.length +
    model.furniture.length +
    model.stairs.length +
    model.roofs.length +
    Object.keys(model.floorFinishes).length +
    (model.foundation ? 1 : 0)
  );
}

function openSummary(day: number, minute: number): string {
  const rows = [
    ...WORK_SITES.map((site) => ({ name: site.name, open: placeOpen(site.id, day, minute) })),
    { name: "Cinder Green", open: placeOpen("cinder-green", day, minute) },
  ];
  const open = rows.filter((row) => row.open);
  if (open.length === 0) return "shops shut";
  if (open.length === rows.length) return "shops open";
  if (open.length <= 2) return `${open.map((row) => row.name).join(" and ")} open`;
  return `${open.length} places open`;
}

const EMPTY: District = { line: "", drift: [], residents: 0, built: 0, stages: "", stamp: "" };

/**
 * The lane's portrait: who lives here, which doors are open, and what has been built.
 * A change in those three is remembered. The clock's open hours rewrite the line
 * without pretending someone moved.
 */
export function refreshDistrict(world: World): void {
  const counted = census(world);
  const built = builtOf(world);
  const prev = world.district ?? EMPTY;
  const drift = Array.isArray(prev.drift) ? [...prev.drift] : [];
  const baseline = prev.stamp !== "";
  if (baseline && prev.residents !== counted.residents) {
    drift.push(counted.residents > prev.residents ? "Someone moved onto the lane" : "Someone left the lane");
  }
  if (baseline && prev.built !== built) {
    drift.push(built > prev.built ? "New building on the lane" : "A building came down");
  }
  if (baseline && prev.stages !== counted.stages) drift.push("Ages on the lane changed");
  const kept = drift.slice(-6);
  const hours = openSummary(world.clock.day, world.clock.minute);
  const day = weekdayName(world.clock.day);
  const latest = kept[kept.length - 1];
  const line = latest ? `${day} · ${counted.homes} · ${hours} · ${latest}` : `${day} · ${counted.homes} · ${hours}`;
  const stamp = `${counted.residents}|${built}|${counted.stages}`;
  if (prev.line === line && prev.stamp === stamp && prev.drift.join("|") === kept.join("|") && prev.built === built) return;
  world.district = {
    line,
    drift: kept,
    residents: counted.residents,
    built,
    stages: counted.stages,
    stamp,
  };
}
