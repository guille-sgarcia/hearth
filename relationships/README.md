# Relationships

Earlier TypeScript package. The Godot game in `godot/` stores one affinity number per pair in `sim/Hearth.Sim` (a talk adds 7; below 8 with company above 55 declines). This folder is the directed graph (affection, trust, attraction, and the rest). It is still TypeScript, and it is not what the Godot tick runs.

City-wide relationship graph for Hearth. One save covers every household in one city (Cinder Reach and anywhere else on that same plane). People from different homes meet at a workplace, shop, or park. A visit to a residence is still the same graph. Going home does not unload a lot, because there is no lot switch.

Feelings on each directed bond:

- affection
- trust
- attraction
- respect
- familiarity
- resentment
- compatibility

Pairs also keep shared memories of what they did and where in the city it happened. Later decisions read `influenceOn`. A talk, a meal, or a broken promise changes whether someone accepts, seeks company, or avoids the other person after they have gone back to different homes.

## Run the tests

Requires Node 22 or newer. The module is plain TypeScript with no native addons, so the same sources run on macOS Apple Silicon and Windows.

```bash
cd relationships
npm test
```

`npm test` typechecks and runs the headless Vitest suite (relationship updates, cross-household meetings, save/load).

## Integration

Other systems should not keep their own affinity counter per house.

1. `createCity`, then `addPerson` (with a home `householdId`) and `addPlace`. A `workplace`, `shop`, or `park` belongs to the city. A `residence` names the household that lives there. Place ids can match the economy map (`kiln-market`, `harbor-desk`); this module does not import that module.
2. `arrive` as people move, using the city sim-second clock. A person is in one place at a time.
3. `applyInteraction` only when both people are already in that place.
4. `influenceOn` when choosing whether to greet, accept, seek, or avoid. This still works after they go back to different homes.
5. `advanceCity` as sim seconds pass (3600 seconds is one hour). Resentment and memory intensity fade. Trust does not, unless something they do restores it.
6. `arrangeNeighborhood` when the city view needs to show who visits, who avoids, and who sits together. Pass a map of places, homes, and seats. The same bonds decide all three. Affection and trust send someone to a home. Respect can seat colleagues at a workplace without a home visit. A betrayal scar keeps them apart. A welcome `romance` (after some warmth and a flirt) sends the pair to a house as well, and the scene says they are romantic. A `marry` at a residence moves both people into that household, so the neighborhood shows them living in one home instead of visiting. A `breakup` leaves resentment on both sides, more of it on the person who was left, and those visits stop. A romance that happens while an existing partner is in the room cuts that partner's trust and keeps the two of them off the same seat. `reassure` gives that trust back and the seat with it. `introduce`, with a friend of the speaker also in the room, lets the new pair be invited to a gathering before they are close. `snub` stops a visit and keeps the person off a guest list without making them someone to avoid. `distance` keeps a romance but stops the home visit until `reach_out`. Set `map.gathering` to host one gathering: `planGathering` invites from the bonds (affection, respect, or an ongoing romance) and leaves out strangers, people someone avoids, and people carrying a grudge. `describeScene` is the sentence list. `renderNeighborhoodSvg` is a flat picture of that arrangement (`preview/neighborhood.svg` is one example). This module does not draw the playable lot.
7. `saveCity` / `loadCity` persist the whole city. Schema version is `1`.

Household id is where someone lives. `setHomeHousehold` changes that without clearing bonds. `peopleInHousehold` is only a directory. `bondsCrossingHouseholds` lists feelings that cross those homes.
