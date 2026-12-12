// Writes game/tests/fixtures/look-modules.json: what the TypeScript look modules (random, genetics,
// edit, filter, colour, library) return for fixed inputs, so the C# ports can be checked value for value.
// Run from the repository root: npx tsx game/tools/look-modules-fixture.ts
import { writeFileSync } from "node:fs";
import { CATALOGUE } from "../../src/sim/look/catalogue/index";
import { hslToHex, mix, oklabToHex, rgbToHex, shade } from "../../src/sim/look/colour";
import { newLook } from "../../src/sim/look/defaults";
import { editLook } from "../../src/sim/look/edit";
import { facetCounts, filterItems, type ItemQuery } from "../../src/sim/look/filter";
import { childOf } from "../../src/sim/look/genetics";
import { exportLook, styledFrom } from "../../src/sim/look/library";
import { streamFrom } from "../../src/sim/look/rand";
import { RANDOM_PARTS, randomLook, randomPick, randomize, type RandomPart } from "../../src/sim/look/random";
import type { LookV2 } from "../../src/sim/look/types";

const next = (seed: number) => streamFrom(seed).next;
const AT = { occasion: "everyday" as const, outfit: "everyday-1" };

const randomLooks = [1, 2, 3, 4, 5, 6, 7, 8].map((seed) => randomLook(CATALOGUE, next(seed)));
const masculine = randomLook(CATALOGUE, next(3), "masculine");
const rerolled = RANDOM_PARTS.map((part) => randomize(randomLooks[0], new Set<RandomPart>([part]), AT, CATALOGUE, next(100)));
const everything = randomize(newLook("feminine", CATALOGUE, next(2)), new Set(RANDOM_PARTS), { occasion: "party", outfit: "party-1" }, CATALOGUE, next(9));
const planned = randomize(newLook("masculine", CATALOGUE, next(4)), new Set(RANDOM_PARTS), AT, CATALOGUE, next(4), false);
const kept = randomize(randomLooks[1], new Set<RandomPart>(["face", "outfits", "accessories", "currentOutfit"]), AT, CATALOGUE, next(12), true,
  new Set<RandomPart>(["eyeShape", "currentOutfit"]));
const eyeShape = randomize(randomLooks[2], new Set<RandomPart>(["eyeShape"]), AT, CATALOGUE, next(13));
const child = childOf(randomLooks[0].person, randomLooks[1].person, CATALOGUE, next(4));
const childM = childOf(randomLooks[2].person, randomLooks[3].person, CATALOGUE, next(5), "masculine");
const framed = editLook(newLook("feminine", CATALOGUE, next(5)), { k: "frame", frame: "masculine", touched: new Set(["outfits.party"]) }, CATALOGUE);
const added = editLook(newLook("feminine", CATALOGUE, next(6)), { k: "outfitAdd", occasion: "formal", from: "default", next: next(7) }, CATALOGUE);
const picks = [1, 2, 3, 4, 5].flatMap((seed) => [
  randomPick("top", randomLooks[0].person, "everyday", CATALOGUE, next(seed)),
  randomPick("neck", randomLooks[1].person, "party", CATALOGUE, next(seed)),
  randomPick("hair", randomLooks[2].person, "formal", CATALOGUE, next(seed)),
]);

const queries: ItemQuery[] = [
  { slot: "top", liveOnly: true },
  { slot: "top", occasion: "formal", everything: true, liveOnly: true },
  { slot: "top", occasion: "party", liveOnly: false },
  { slot: "hair", liveOnly: true, text: "hat" },
  { slot: "hair", facets: ["short", "curly"], lean: "masc", liveOnly: true },
  { slot: "bottom", family: "blue", liveOnly: false },
  { slot: "shoes", occasion: "sleep", everything: true, liveOnly: true },
  { slot: "earL", moods: ["bold", "classic"], liveOnly: false },
];
const filters = queries.map((q) => ({ ids: filterItems(CATALOGUE, q).map((i) => i.id), counts: facetCounts(CATALOGUE, q) }));

const colours = {
  rgb: rgbToHex(0.2, 0.55, 0.999),
  hsl: [hslToHex(0, 0.5, 0.5), hslToHex(200, 0.3, 0.7), hslToHex(-30, 1, 0.2), hslToHex(359.9, 0.8, 0.9)],
  oklab: oklabToHex(0.6, 0.1, -0.05),
  mix: [mix("#e2ab85", "#5a3a22", 0.3), mix("#ffffff", "#000000", 0.5), mix("#ff0000", "#00ff00", 2)],
  shade: [shade("#e2ab85", 0.1), shade("#e2ab85", 0.9), shade("#ABCDEF", 0.5), shade("nope", 0.5)],
};

const now = new Date("2026-12-03T10:00:00Z");
const savedPerson = { kind: "person" as const, name: "Zoë Ångström", look: randomLooks[4], id: "person-x", savedAt: now.toISOString() };
const look6: LookV2 = JSON.parse(JSON.stringify(randomLooks[5]));
look6.outfits.party[0].makeup = { blush: null, lips: { id: "makeup.lips", amount: 0.9, c: { primary: "#a8323a" } } };
const library = { exported: exportLook(savedPerson), styled: styledFrom(look6, { occasion: "party", outfit: "party-1" }), look6 };

const data = { randomLooks, masculine, rerolled, everything, planned, kept, eyeShape, child, childM, framed, added, picks, filters, colours, library };
writeFileSync("game/tests/fixtures/look-modules.json", JSON.stringify(data) + "\n");
console.log("look-modules.json written");
