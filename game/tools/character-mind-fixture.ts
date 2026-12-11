// Writes game/tests/fixtures/character-mind.json: what the TypeScript character-mind package decides and
// where it walks for fixed inputs — whole-day traces on the lane, lane arrivals, and decisions on the
// ash row — so the C# port can be checked number for number.
// Run from the repository root: npx tsx game/tools/character-mind-fixture.ts
import { createHash } from "node:crypto";
import { writeFileSync } from "node:fs";
import {
  advanceMind, createMind, dayActions, dayPeople, decide, formatDay, HOUR_SIM_SECONDS, DAY_SIM_SECONDS,
  laneActions, laneCity, laneResidents, LANE_MORNING, runDay, serializeMind, type MindEvent,
} from "../../character-mind/src/index";
import { ashRow, districtActions, workBlock } from "../../character-mind/test/fixture";

// Every event as one line; the fixture keeps the count, a SHA-256 of the lines joined by "\n", and the
// lines that are not idle re-decisions (so a mismatch can be located without an 8 MB file).
const trace = (events: MindEvent[]) => {
  const lines = events.map((e) => `${e.second} ${e.type} ${e.actionId} ${e.placeId} ${e.x} ${e.z}`);
  return {
    count: lines.length,
    sha256: createHash("sha256").update(lines.join("\n")).digest("hex"),
    moves: lines.filter((line, i) => events[i].type !== "choose" || events[i].actionId !== null),
  };
};

const days = dayPeople().map((person) => {
  const mind = createMind({ personId: person.id, homePlaceId: "house-ash", x: person.x, z: person.z,
    needs: { stamina: 42, appetite: 74, company: 72, purpose: 58, comfort: 64 } });
  const result = advanceMind(mind, 0, DAY_SIM_SECONDS, {
    city: laneCity(),
    actions: dayActions().filter((action) => person.offered.includes(action.id)),
    schedule: person.schedule,
    personality: person.personality,
  });
  return { id: person.id, diary: formatDay(person, runDay(person)), events: trace(result.events), state: serializeMind(result.state) };
});

const lane = laneResidents().map((person) => {
  const result = advanceMind(createMind({ personId: person.id, homePlaceId: person.homePlaceId, x: person.x, z: person.z, needs: person.needs }),
    LANE_MORNING, 600, { city: laneCity(), actions: laneActions(), schedule: person.schedule });
  return { id: person.id, events: trace(result.events), state: serializeMind(result.state) };
});

const ash = [
  { name: "ada-noon", state: createMind({ personId: "ada", homePlaceId: "house-ash", x: 0, z: 6, needs: { appetite: 10 } }), simSecond: 12 * HOUR_SIM_SECONDS, schedule: [], marks: undefined },
  { name: "ada-ten-work", state: createMind({ personId: "ada", homePlaceId: "house-ash", x: 0, z: 6, needs: { appetite: 90, stamina: 90, spark: 90, purpose: 70 } }), simSecond: 10 * HOUR_SIM_SECONDS, schedule: [workBlock()], marks: undefined },
  { name: "bo-ten", state: createMind({ personId: "bo", homePlaceId: "house-birch", x: 40, z: 6, needs: { spark: 20, purpose: 90 } }), simSecond: 10 * HOUR_SIM_SECONDS, schedule: [], marks: undefined },
  { name: "night-purse", state: createMind({ personId: "ada", homePlaceId: "house-ash", x: 0, z: 0, needs: { appetite: 5, stamina: 5 } }), simSecond: 3 * HOUR_SIM_SECONDS, schedule: [], marks: 4 },
  { name: "day-purse", state: createMind({ personId: "ada", homePlaceId: "house-ash", x: 0, z: 0, needs: { appetite: 5, stamina: 5 } }), simSecond: 12 * HOUR_SIM_SECONDS, schedule: [], marks: 4 },
  { name: "bo-late", state: createMind({ personId: "bo", homePlaceId: "house-birch", x: 0, z: 0, needs: { stamina: 5 } }), simSecond: 23 * HOUR_SIM_SECONDS, schedule: [], marks: undefined },
].map((c) => {
  const ctx = { simSecond: c.simSecond, city: ashRow(), actions: districtActions(), schedule: c.schedule, walkMetersPerSecond: 1, ...(c.marks !== undefined ? { marks: c.marks } : {}) };
  const decision = JSON.stringify(decide(c.state, ctx));
  const walked = advanceMind(c.state, c.simSecond, 240, ctx);
  return { name: c.name, decision, events: trace(walked.events), state: serializeMind(walked.state) };
});

writeFileSync("game/tests/fixtures/character-mind.json", JSON.stringify({ days, lane, ash }, null, 1) + "\n");
console.log(`wrote ${days.length} days, ${lane.length} lane walks, ${ash.length} ash decisions`);
