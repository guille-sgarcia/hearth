# The trial both sides measure on

**Cases:** `NaturalCases` (game/tests/Sim). `Natural(seed, count)` gives real cases one after another: `Save` (a whole lane at the hour the police were told), `CaseId`, `Kind`, `Doer`, `Victim`, `Way`, `Place`, `Hour`, `Care`, `Cold`, and two bounds at that hour, `Best` against the doer and `Innocent` against the likeliest other. Load a case with `SaveFormat.LoadWorld(real.Save)` once for every way of working it.

**How they come about**
- A lane as a new game makes it, with the setting on "Everyone". Seven days of ordinary life first, then until enough cases or day 45.
- Doer: any grown resident whose nature allows it (temper over 0.3), by lot. Victim: any other grown one, the played person never, no relation, nobody's only carer.
- They get a feud of 12 days, and about one in five of the others remembers having seen them row. One victim in four has a second enemy who did nothing.
- The plan then runs as in the game: steps, being seen, way, place and hour by the game's own rules. Only two things are helped: the waiting days between steps are skipped, and doubt is held down, or most plans would come to nothing.
- One pair at a time; when a case has been taken it is put away and the lane lives on.

**Seeds:** tuning 63001 to 66999. **401001 to 401060 are the police side's blind test** (replacements 401061 to 401120, in order): the first case of each lane, sixty in all. Nobody runs them before that, or tunes on them after.

**Goals:** provable (`Best` ≥ 60) about 80 % of killings and 85 to 90 % of attempts; convicted rightly by a careful player 60 to 75 % of killings, residents or the constable 35 to 50 %, a hasty officer well below; 3 to 10 % of charges against somebody innocent.

**Other sets:** `Pair(seed)` is the police trial's Maren and Hugo, one hard kind: a careful planner, mostly the stairs. `Hard(from, count)` is a staged evening. Neither is tuned for.

**Run:** `HEARTH_TRIAL="natural 63001 6"`, `"pair 709,817"`, `"hard 1 12"` with the test `InvestigationTrial`; `HEARTH_TRIAL_WHY=1` prints only the bounds and what an unprovable case lacks.

## Off, speed and saves (against swarm/next b6927d3a)
- **Off is the lane without crime.** `LaneHashTests` (`HEARTH_HASH="seed days"`) on 12 lanes (61001 to 61012), 84 days each, whole save compared: 12 of 12 identical. For this the police branch's own changes were put back first (pay grades, experience and extra posts at the clinic and the stall, hiring, the station building), and next was given the same `LifeSave.LetGo`. With those changes in, Off differs from next, and that difference is the police branch's.
- **Speed.** `LaneSpeedTests` (`HEARTH_SPEED="seed days mode"`), 3 lanes of 20 days, 5 runs each, medians against next: off -3.3 to -0.9 %, "Only if I start it" -2.2 to +1.3 %, "Everyone" -2.8 to -1.0 %. That is noise around nothing. With the station staffed there are two more people, and it costs 6 to 13 %, with dark stories off just the same.
- **A lane at boiling point** (`HEARTH_CRIME_STRESS`, 12 lanes of 45 days): 23 of 1.64 million ticks over 30 ms, against 17 with it off. The limit of no tick over 30 ms is not met, by next either.
- **Saves.** Saved and read back every day in those 24 lanes: nothing lost, no hard line crossed.

## Small cases
`SmallMeasure` (`HEARTH_SMALL="seed days player|staff|held"`), 12 new games (63001 to 63012) of 28 days, dark stories off. "player": the played person is a constable who takes the next sensible thing off the board on every shift. "held": the station is staffed and none of them happen.

| | a week, a lane | by kind | wrong person |
|---|---|---|---|
| a played officer | 2.3 (1.75 to 3.0) | lost 45, noise 36, theft 19, window 5, blows 4 | 0 |
| nobody played is one | 1.1 (0.75 to 1.25) | noise 25, lost 13, theft 6, window 6, blows 1 | 0 |

- player settled 82 within 24h 42 48h 55 median 24 unanswered 10
- staff settled 35 within 24h 17 48h 25 median 26 unanswered 6
- 145 of 252 shifts (58 %) had a case to work on. The others have the ordinary duties.
- Feuds, friends and needs of the lane are the same with them (0.23, 11.1, 85.3) as with them held back (0.25, 11.0, 85.3).

## After the playthroughs
- **Off** against the accepted `cdaf6ac0`: 12 of 12 lanes of 84 days identical.
- **The crime part of a tick by itself:** 6 to 11 us a sim minute on average; the longest single one 24.9 ms with a garbage collection in it, 19.0 ms without (6 boiling lanes of 45 days, 3 lanes with a played officer).
- **An officer** costs 1.2 to 2.4 ms a game hour, an ordinary resident 2.3 on average.
- The sealed investigation trial was not run again: the rules, thresholds and clues of the dark cases are as they were. What did change for them: residents and the board take dark cases first, and a threat can be reported again.
