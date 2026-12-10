// A save with values of the wrong JSON type, for the C# LoadWorld's repairs (game/tests/Sim/SaveTests.cs).
// Takes save-seed7-6h.json, breaks values the TypeScript deserializeWorld repairs, and writes:
//   save-seed7-6h-broken.json            the broken save
//   save-seed7-6h-broken-reloaded.json   serializeWorld(deserializeWorld(that save))
// Run from the repository root after save-fixture.ts 7 6:
//   npx tsx game/tools/save-repair-fixture.ts
import { readFileSync, writeFileSync } from "node:fs";
import { deserializeWorld, serializeWorld } from "../../src/sim/save";

const savedAt = "2026-01-01T00:00:00.000Z";
const base = "game/tests/fixtures/save-seed7-6h";
const save = JSON.parse(readFileSync(`${base}.json`, "utf8"));
const world = save.world;
const [mira, jonah, adele, ren, nia] = world.agents;

// Looks: the validator rebuilds them.
mira.look.outfits = 7;
jonah.look.person.shape.height = "tall";
jonah.look.person.skin.tone = 5;
jonah.look.person.skin.shade = "pale";
jonah.look.person.brows.follow = "no";
jonah.look.person.eyes = [1, 2];
jonah.look.rotate = 9;
jonah.look.outfits.everyday = 7;
jonah.look.outfits.party = [5, jonah.look.outfits.party?.[0] ?? {}, "x"];
adele.look.person.makeup = "none";
adele.look.person.hair = { id: 4 };
adele.look.v = "two";
ren.look = 7;
// The wearing falls back to the first outfit.
adele.wearing = "everyday";
nia.wearing = { occasion: 3, outfit: false };
// Motives, traits, memory, goals, skills, mind.
mira.motives = { fun: "lots", hygiene: null, comfort: "x" };
mira.traits.playfulness = "yes";
mira.traits.neatness = [];
mira.memory = [3, { minute: "a", day: "b", text: 5, participants: ["ren", 4, ""], place: 9, weight: 0.5 }, null];
mira.goals = [{ id: 5 }, { id: "g", horizon: "week", action: "eat", progress: "half", weight: "w", since: {} }];
jonah.memory = "none";
jonah.goals = "none";
jonah.skills = [{ id: "reading", part: "page", tick: "x" }, 4, { id: "reading", part: "page", tick: 12 }];
adele.skills = "reading";
adele.dressLock = "x";
adele.ageYears = "old";
adele.hands = 5;
adele.carried = "food";
adele.emotion = { name: "cheerful", strength: "x" };
adele.needSet = 4;
adele.lastAct = 5;
adele.dawn = { day: "x", kind: "eat", objectId: "a" };
ren.carried = { kind: "food", from: 3 };
ren.hands = { objectId: 4, clip: "sit" };
ren.emotion = { name: 7, strength: 0.4 };
nia.lastWorn = { everyday: 4, work: "work-1" };
nia.dawn = { day: 2.5, kind: 3, objectId: "x" };
// The world's own lists.
world.visits = [5, { guestId: 3, hostHouseholdId: "ash" }, ...(world.visits ?? [])];
world.shiftRun = ["mira", 5, null];
world.shiftBank = { mira: "x", jonah: 3, ren: -1 };
world.moneyMode = 3;
world.shopBank = "x";

const broken = JSON.stringify(save);
const reloaded = serializeWorld(deserializeWorld(broken), savedAt);
writeFileSync(`${base}-broken.json`, broken);
writeFileSync(`${base}-broken-reloaded.json`, reloaded);
console.log(`${base}-broken.json: reload ${reloaded.length} chars`);
