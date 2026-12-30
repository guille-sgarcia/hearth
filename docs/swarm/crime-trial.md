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
