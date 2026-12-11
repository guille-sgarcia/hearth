// Writes game/tests/fixtures/relationships.json: scripted city scenarios (as op lists) with what the
// TypeScript relationships package says about them — the saved city text, the influence each way,
// the neighborhood scene lines and SVG — so the C# port can replay the same ops and match exactly.
// Run from the repository root: npx tsx game/tools/relationships-fixture.ts
import { writeFileSync } from "node:fs";
import {
  addPerson, addPlace, advanceCity, applyInteraction, arrangeNeighborhood, arrive, createCity, influenceOn,
  renderNeighborhoodSvg, serializeCity, setHomeHousehold, type CityRelationships, type InteractionKind,
} from "../../relationships/src/index";
import { renderShowcaseSvg, showcaseMap } from "../../relationships/src/showcase";

type Op = (string | number)[];
const blank: Op[] = [
  ["city", "cinder-reach"],
  ["person", "ada", "north-walk"],
  ["person", "beck", "cinder-court"],
  ["place", "kiln-market", "Kiln market", "shop"],
  ["place", "ada-home", "North Walk house", "residence", "north-walk"],
  ["place", "beck-home", "Cinder Court house", "residence", "cinder-court"],
];
const extra: Op[] = [
  ["person", "cho", "east-lane"],
  ["place", "cho-home", "East Lane house", "residence", "east-lane"],
  ["place", "cinder-park", "Cinder Park", "park"],
];
const at = (place: string, people: string[], t: number): Op[] => people.map((p) => ["arrive", p, place, t]);
const meet = (a: string, b: string, kind: string, t: number, place = "kiln-market"): Op => ["meet", place, a, b, kind, t];
const talks = (a: string, b: string, t: number): Op[] => [...at("kiln-market", [a, b], t), meet(a, b, "pleasant_talk", t + 20), meet(a, b, "pleasant_talk", t + 80)];
const court = (a: string, b: string, t: number): Op[] => [...talks(a, b, t), meet(a, b, "flirt", t + 140), meet(a, b, "romance", t + 180)];

function run(ops: Op[]): CityRelationships {
  let city = createCity("x");
  for (const op of ops) {
    const [k, ...a] = op;
    if (k === "city") city = createCity(a[0] as string);
    else if (k === "person") city = addPerson(city, { id: a[0] as string, householdId: a[1] as string, ...(a[2] !== undefined ? { traits: { sociability: a[2] as number } } : {}) });
    else if (k === "place") city = addPlace(city, { id: a[0] as string, name: a[1] as string, kind: a[2] as never, ...(a[3] ? { householdId: a[3] as string } : {}) });
    else if (k === "arrive") city = arrive(city, a[0] as string, a[1] as string, a[2] as number);
    else if (k === "meet") city = applyInteraction(city, { placeId: a[0] as string, actorId: a[1] as string, targetId: a[2] as string, kind: a[3] as InteractionKind, simSeconds: a[4] as number }).city;
    else if (k === "advance") city = advanceCity(city, a[0] as number);
    else if (k === "home") city = setHomeHousehold(city, a[0] as string, a[1] as string);
    else throw new Error(String(k));
  }
  return city;
}

const scenarios: { name: string; ops: Op[]; people: string[]; gathering?: { hostId: string; placeId: string } }[] = [
  { name: "talk", ops: [...blank, ...at("kiln-market", ["ada", "beck"], 100), meet("ada", "beck", "pleasant_talk", 110)], people: ["ada", "beck"] },
  { name: "greet-help", ops: [...blank, ...at("kiln-market", ["ada", "beck"], 90), meet("ada", "beck", "greet", 100), ...at("ada-home", ["ada", "beck"], 180), meet("beck", "ada", "help", 190, "ada-home")], people: ["ada", "beck"] },
  { name: "betrayal-fade", ops: [...blank, ...talks("ada", "beck", 100), meet("ada", "beck", "betray", 400), ["arrive", "ada", "ada-home", 420], ["arrive", "beck", "beck-home", 420], ["advance", 40 * 3600]], people: ["ada", "beck"] },
  { name: "insult-apology", ops: [...blank, ...at("kiln-market", ["ada", "beck"], 100), meet("ada", "beck", "insult", 110), meet("ada", "beck", "apologize", 130), meet("ada", "beck", "deep_talk", 150), meet("beck", "ada", "gift", 160), meet("ada", "beck", "shared_meal", 170)], people: ["ada", "beck"] },
  { name: "flirts", ops: [...blank, ...at("kiln-market", ["ada", "beck"], 100), meet("ada", "beck", "flirt", 110), meet("ada", "beck", "pleasant_talk", 120), meet("ada", "beck", "pleasant_talk", 150), meet("ada", "beck", "flirt", 180), ["advance", 7200]], people: ["ada", "beck"] },
  { name: "compliments", ops: [...blank, ...at("kiln-market", ["ada", "beck"], 10), ...Array.from({ length: 30 }, (_, i) => meet("ada", "beck", "compliment", 20 + i))], people: ["ada", "beck"] },
  { name: "romance", ops: [...blank, ...court("ada", "beck", 100)], people: ["ada", "beck"] },
  { name: "breakup", ops: [...blank, ...court("ada", "beck", 100), meet("ada", "beck", "breakup", 400)], people: ["ada", "beck"] },
  { name: "distance", ops: [...blank, ...court("ada", "beck", 100), ...at("kiln-market", ["ada", "beck"], 400), meet("ada", "beck", "distance", 440)], people: ["ada", "beck"] },
  { name: "marriage", ops: [...blank, ...court("ada", "beck", 100), ...at("beck-home", ["ada", "beck"], 400), meet("ada", "beck", "marry", 430, "beck-home"), ["home", "beck", "cinder-court"]], people: ["ada", "beck"] },
  { name: "snub", ops: [...blank, ...talks("ada", "beck", 100), ["place", "cinder-park", "Cinder Park", "park"], ...at("kiln-market", ["ada", "beck"], 400), meet("ada", "beck", "snub", 440)], people: ["ada", "beck"], gathering: { hostId: "ada", placeId: "cinder-park" } },
  { name: "jealousy", ops: [...blank, ...court("ada", "beck", 100), ...extra, ["arrive", "beck", "beck-home", 400], ...talks("ada", "cho", 500), meet("ada", "cho", "flirt", 700), ["arrive", "beck", "kiln-market", 800], meet("ada", "cho", "romance", 840)], people: ["ada", "beck", "cho"], gathering: { hostId: "ada", placeId: "cinder-park" } },
  { name: "reassured", ops: [...blank, ...court("ada", "beck", 100), ...extra, ["arrive", "beck", "beck-home", 400], ...talks("ada", "cho", 500), meet("ada", "cho", "flirt", 700), ["arrive", "beck", "kiln-market", 800], meet("ada", "cho", "romance", 840), meet("ada", "beck", "reassure", 940)], people: ["ada", "beck", "cho"], gathering: { hostId: "ada", placeId: "cinder-park" } },
  { name: "introduce", ops: [...blank, ...talks("ada", "beck", 100), ...extra, ["arrive", "beck", "beck-home", 300], ...talks("ada", "cho", 400), ...at("kiln-market", ["ada", "beck", "cho"], 700), meet("ada", "beck", "introduce", 740)], people: ["ada", "beck", "cho"], gathering: { hostId: "beck", placeId: "cinder-park" } },
  { name: "work", ops: [...blank, ["person", "cho", "east-lane", 0.7], ["place", "harbor-desk", "Harbor desk", "workplace"], ["place", "cinder-park", "Cinder Park", "park"],
    ...[0, 1, 2, 3, 4].flatMap((s) => [...at("harbor-desk", ["ada", "cho"], 2000 + s * 400), meet("ada", "cho", "shared_work", 2030 + s * 400, "harbor-desk")]),
    ...at("cinder-park", ["beck", "cho"], 5000), meet("cho", "beck", "insult", 5100, "cinder-park"), meet("cho", "beck", "insult", 5300, "cinder-park"), meet("beck", "cho", "argument", 5400, "cinder-park")],
    people: ["ada", "beck", "cho"], gathering: { hostId: "ada", placeId: "cinder-park" } },
];

const out = scenarios.map((s) => {
  const city = run(s.ops);
  const map = { ...showcaseMap(s.people), ...(s.gathering ? { gathering: s.gathering } : {}) };
  const scene = arrangeNeighborhood(city, map);
  const pairs = s.people.flatMap((a) => s.people.filter((b) => b !== a).map((b) => [a, b]));
  return {
    name: s.name,
    ops: s.ops,
    people: s.people,
    gathering: s.gathering ?? null,
    saved: serializeCity(city),
    influence: pairs.map(([a, b]) => ({ a, b, social: influenceOn(city, a, b, { situation: "social" }), meal: influenceOn(city, a, b, { situation: "meal", placeId: "kiln-market" }) })),
    lines: scene.lines,
    svg: renderNeighborhoodSvg(scene, map, s.name),
  };
});

writeFileSync("game/tests/fixtures/relationships.json", JSON.stringify({ scenarios: out, showcase: renderShowcaseSvg() }, null, 1) + "\n");
console.log(`wrote ${out.length} scenarios`);
