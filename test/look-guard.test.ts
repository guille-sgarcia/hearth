import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

const ROOT = join(__dirname, "..");

function files(dir: string): string[] {
  const out: string[] = [];
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) out.push(...files(path));
    else if (/\.tsx?$/.test(name)) out.push(path);
  }
  return out;
}

/** Writers still waiting on another package: none (the old look panel and its writer are gone). */
const PENDING = new Set<string>();

describe("appearance guard", () => {
  it("only look/apply.ts writes agent.appearance", () => {
    const offenders: string[] = [];
    for (const path of files(join(ROOT, "src"))) {
      const rel = relative(ROOT, path).split("\\").join("/");
      if (rel === "src/sim/look/apply.ts" || PENDING.has(rel)) continue;
      const text = readFileSync(path, "utf8");
      if (/\.appearance\s*=(?!=)/.test(text) || /Object\.assign\(\s*[\w.$[\]]*\.appearance\b/.test(text)) offenders.push(rel);
    }
    expect(offenders).toEqual([]);
  });
});
