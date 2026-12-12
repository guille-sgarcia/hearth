// Save fixtures of the TypeScript sim, for the C# port's SaveWorld/LoadWorld (game/tests/Sim/SaveTests.cs).
// createWorld(seed), then `hours` sim hours headless (40 real seconds each at the default pace), then:
//   save-seed{seed}-{hours}h.json            serializeWorld(world)
//   save-seed{seed}-{hours}h-reloaded.json   serializeWorld(deserializeWorld(that save))
// Both use a fixed savedAt so the files are reproducible. Run from the repository root:
//   npx tsx game/tools/save-fixture.ts 7 0
//   npx tsx game/tools/save-fixture.ts 7 6
import { writeFileSync } from "node:fs";
import { createWorld } from "../../src/sim/world";
import { simulate } from "../../src/sim/simulate";
import { deserializeWorld, serializeWorld } from "../../src/sim/save";

const seed = Number(process.argv[2] ?? 7);
const hours = Number(process.argv[3] ?? 6);
const savedAt = "2026-01-01T00:00:00.000Z";

const world = createWorld(seed);
for (let hour = 0; hour < hours; hour += 1) simulate(world, 40);
const save = serializeWorld(world, savedAt);
const reloaded = serializeWorld(deserializeWorld(save), savedAt);
const base = `game/tests/fixtures/save-seed${seed}-${hours}h`;
writeFileSync(`${base}.json`, save);
writeFileSync(`${base}-reloaded.json`, reloaded);
console.log(`${base}.json: ${save.length} chars; reload ${save === reloaded ? "identical" : "differs"}`);
