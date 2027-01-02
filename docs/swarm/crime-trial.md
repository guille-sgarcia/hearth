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

## After the critic
The critic's tests are ours now (`CriticCrimeTests`), with what we changed in them marked "(Ours: ...)". All numbers below are from seeds not used before.

**Sealed trial** (`CRITIC_TRIAL="930001 360"`, seven days for each case): 331 cases from 360 lanes, 113 killings (94 provable) and 218 attempts (208 provable).

| How it is worked | killings solved | attempts solved | wrong arrests | wrong convictions | blocked routes | median days |
|---|---|---|---|---|---|---|
| a careful player | 78 (69 %) | 189 (87 %) | 1 of 284 | 0 | 0 | 2.5 |
| a resident officer | 37 (33 %) | 169 (78 %) | 0 of 228 | 0 | 0 | 2.5 |
| a hasty player | 29 (26 %) | 154 (71 %) | 9 of 306 (3 %) | 0 | 0 | 4.5 |
| the constable from the town | 30 (27 %) | 152 (70 %) | 0 of 265 | 0 | 0 | 5.5 |

The critic's run on `257d0733` had 372 blocked routes for the careful player. After the door steps and stairs were mended a first run (910001 to 910360) still had 271. Two more causes, not in the report: a colleague behind the front desk whom nobody could get past, and "The way there" inside a hedge or wall on open ground. Residents and the constable are still below the 35 to 50 % of killings we aimed at.

**Small cases** (`CRITIC_SMALL="940001 24 player|staff"`, 28 days, half of the lanes with dark stories off): player 214 cases, 103 settled rightly, 79 things given back, 32 open; staff 101 cases, 71, 17, 13. Nobody wrongly settled, no clue untrue.

**Off** against `257d0733`: 12 of 12 lanes of 84 days identical (61001 to 61012).

## How rare it is
New games with nothing staged and "Everyone" (`HEARTH_CAUSES="seed 112"`), 24 lanes (83001 to 83024) of 112 days.

| | before | now | aim |
|---|---|---|---|
| lanes with a sworn enmity | 0 | 11 | most |
| pairs of sworn enemies | 0 | 27 | |
| residents' plans | 0 | 22, on 11 lanes | about 24 |
| plans that have ended | 0 | 21 | |
| of these, reached an attempt or a killing | 0 | 2 (10 %) | a third |
| plans on lanes with no sworn enmity | 0 | 0 | 0 |
| people on a lane at the end | | 10.9 | |

- **What it comes from:** being cheated on 12 of the 21, left 4, ruined 2, an old feud 2, slights 1.
- **How it ends otherwise:** talked out of it by friends 6, too much doubt 4, one of the two left the lane or died 4, a word from the police 2, never the right moment 2, a change of heart at the last 1.
- **What was wrong before:** 368 cheatings and 92 thefts or breakages in those lanes, and half of the grief was gone within a day, because it lived only as long as the memory was fresh. A wrong is a wound now, which heals over weeks.
- **Not met:** attempts. Four settings close to each other gave 5 of 17, 4 of 22, 4 of 22 and 2 of 21; with so few plans that is chance as much as tuning. The seeds are the ones it was tuned on. It wants one more pass when story is merged.

**A player who means to** (`HEARTH_WANT="seed clumsy|careful"`, 24 lanes each, 84001 to 84024, nothing staged, 35 days to do it and 30 to be caught; after three evenings of a locked door this player waits for them out of doors):

| | reached a deed | killings | attempts | not caught in 30 days |
|---|---|---|---|---|
| clumsy | 24 of 24 | 12 | 12 | 8 (7 killings, 1 attempt) |
| careful | 24 of 24 | 9 | 15 | 13 (8 killings, 5 attempts) |

**What a tick costs now** (6 boiling lanes of 45 days, 3 lanes with a played officer): the crime part 7 to 12 us a sim minute, the longest single one 25.9 ms with a garbage collection in it, 21.4 ms without. Nothing lost in the saves, no hard line crossed.

## After next was merged and the pre-check mended
**Sealed trial** once more, seeds 950001 to 950360: 313 cases, 100 killings (85 provable), 213 attempts (200 provable); no route blocked.

| How it is worked | killings solved | attempts solved | wrong arrests | wrong convictions |
|---|---|---|---|---|
| a careful player | 83 % | 90 % | 2 of 287 | 1 |
| a resident officer | 39 % | 82 % | 1 of 226 | 0 |
| a hasty player | 34 % | 65 % | 15 of 297 (5 %) | 0 |
| the constable from the town | 37 % | 73 % | 1 of 265 | 0 |

The one wrong conviction (950189, the stairs) comes out the same on the merge commit without the mends. At the hearing the innocent stood at 63 and the one who did it at 56, though the victim had looked them in the face. The differences to the trial before are the draw of the cases as much as anything: no strength and no threshold was changed.
**Off** is the same on 12 of 12 lanes of 84 days (61001 to 61012) with and without the mends, on the merged code.
**A player who means to:** 24 of 24 reach a deed, clumsy or careful; 7 clumsy and 11 careful ones not caught within 30 days. Cold cases are gone through once more now, so more of them end up open again than cold.

## After the review of e4c9b680
**The lead alone** (the best proven has to be 10 ahead of anybody else, or the victim has seen them; the refusal comes before the arrest), on 1,239 cases that are the same before and after: careful 1,011 right both times, resident officers 798 both times, the town 714 both times, no solved case lost. Wrong convictions 1 → 0. Hasty wrong arrests 45 → 7, right ones 648 → 655.

**Everything together**, with the honest wording, alibis and next merged: 1,285 cases, 432 killings, 853 attempts; one route blocked (hasty).

| How it is worked | killings solved | attempts solved | wrong arrests | wrong convictions | the right one acquitted |
|---|---|---|---|---|---|
| a careful player | 63 % | 87 % | 0 | 0 | 0 |
| a resident officer | 34 % | 77 % | 0 | 0 | 0 |
| a hasty player | 23 % | 61 % | 31 of 1,077 (3 %) | 0 | 333 |
| the constable from the town | 29 % | 72 % | 0 | 0 | 1 |

These shares count every case, also those that cannot be proven. Counted the same way before these mends (1,277 cases, 420 killings, without the lead): careful 67 % and 88 %, resident 36 % and 78 %, hasty 26 % and 65 %, town 28 % and 72 %. On the 1,144 cases that can be compared, the right ones went from 939 to 908 (careful), 734 to 718 (resident), 594 to 552 (hasty) and 658 to 659 (town). Part of that is the merge, which shifts the cases themselves. Residents and the town stay below the aim of 35 to 50 % for killings; nothing was tuned for it. How rare it is has not been measured again.

## After the second review (b06dfc99)
The same 1,277 cases (420 killings, 857 attempts; 801001, 930001, 910001 and 950001, 360 seeds each) before and after its six points, both on next 5ce3e908:

| How it is worked | killings before | now | attempts before | now | wrong arrests now | wrong convictions |
|---|---|---|---|---|---|---|
| a careful player | 255 (61 %) | 275 (65 %) | 739 (86 %) | 756 (88 %) | 0 of 1,040 | 0 |
| a resident officer | 144 (34 %) | 134 (32 %) | 653 (76 %) | 662 (77 %) | 0 of 809 | 0 |
| a hasty player | 92 (22 %) | 88 (21 %) | 539 (63 %) | 535 (62 %) | 19 of 1,111 | 0 |
| the constable from the town | 115 (27 %) | 119 (28 %) | 606 (71 %) | 608 (71 %) | 0 of 794 | 0 |

**Hours** (96 lanes, `HEARTH_HOURS="seed count"`), sightings of the one who did it : of others. Over an hour before 106:137, half an hour to an hour before 127:78, just before 129:105, just after 63:87.

### What stops a resident and the town in a killing
`HEARTH_OPEN="seed,seed,..."` (`WhyOpenTests`), 125 killings from 910001 to 910400, as they stand on the seventh day:

| | resident | town |
|---|---|---|
| solved in 7 days | 43 | 36 |
| open: the proof is there and nobody has gone for it | 55 | 61 |
| open: never enough against the one who did it | 13 | 13 |
| open: enough once, but it has faded, been cleaned or gone | 7 | 8 |
| open: arrested, or proved and about to be | 7 | 7 |
| stopped by the lead of 10 | 0 | 0 |
| stopped by the lab alone | 0 | 0 |
| solved by day 14 / day 21 | 60 / 72 | 59 / 74 |

- **Resident:** asks 4 of 9 people, those at the scene, and is then idle (4 days in the median). In 33 of the 55, what the unasked know would have been enough by itself.
- **Town:** asks 7, once and calmly, and never comes back. In 28 of the 61, what people kept to themselves would have been enough by itself; it never looks at the stall or in a suspect's house (9 and 12).
- Nothing is tuned for it yet.

## After the third review (b8c33f74)
The cases are drawn anew: swarm/next 1305139c changes how people walk. Old seeds: 981001 to 981360, the reviewer's (103 killings, 215 attempts). Fresh: 995001 to 995540 (172 killings, 315 attempts).

| In seven days (the patient player ten) | killings, old | fresh | attempts, old | fresh |
|---|---|---|---|---|
| the reviewer's patient player | 73 % | 63 % | 92 % | 89 % |
| a careful player | 70 % | 59 % | 90 % | 88 % |
| a resident officer | 26 % | 32 % | 78 % | 79 % |
| the constable from the town | 24 % | 28 % | 72 % | 72 % |

| Killings solved by day | 7 | 10 | **14** | 21 |
|---|---|---|---|---|
| a resident officer, old / fresh | 34 / 33 % | 50 / 42 % | **54 / 49 %** | 62 / 55 % |
| the constable, old / fresh | 24 / 28 % | 43 / 41 % | **47 / 48 %** | 54 / 56 % |

(The second table picks another officer than the first, by `WhyOpenTests`.) Nobody innocent was convicted or arrested in 3,220 investigations. In the first run one was, by the constable (995243): on motive and opportunity alone, while what it was done with pointed at another. That is not enough any more (`Law.Tied`). None of the 2,257 right convictions had been of that kind, and all of them are still there.

**Who tells of something** when asked, three hours after it: what they saw, the one who did it 45 %, others 47 % (0 and 48 % before). What they heard, 4 and 10 %: they can only speak of somebody else's quarrel, and there is not always one.

**What a clue weighs** goes by what can be read of it, never by who left it: a hand print 0.5, a shoe print 0.38.

## On the road (swarm/crime-road: 7faf01e9 with swarm/next 2188ef71)
To repeat it: `game/tools/crime-trial.sh OUT FROM COUNT`, then `game/tools/crime-trial.py OUT [ANOTHER]`. Seeds: 981001 and 360 from there ("old"), 995001 and 540 from there ("fresh"). Officers walk until the patrol car is a ride like the others'. The cases are drawn anew again, since people walk differently.

| Killings solved | old: 7faf01e9 | on the road | fresh: 7faf01e9 | on the road |
|---|---|---|---|---|
| resident officer, day 7 | 34 % | 32 % | 33 % | 25 % |
| resident officer, **day 14** | 54 % | 48 % | 49 % | 45 % |
| constable, day 7 | 24 % | 26 % | 28 % | 23 % |
| constable, **day 14** | 47 % | 53 % | 49 % | 49 % |
| patient player, ten days | 73 % | 65 % | 63 % | 62 % |
| careful player, seven days | 70 % | 67 % | 59 % | 64 % |

Attempts: the patient player 92 to 84 % (old) and 89 to 81 % (fresh), the careful one 90 to 85 and 88 to 85 %. Nobody innocent was arrested or convicted in either run.

## After the fourth review (7faf01e9)
The same 956 cases before and after (981001 to 981360, 996001 to 996480, 998001 to 998240; 296 killings, 660 attempts), 14 days each.

| | killings, day 7 | killings, **day 14** | attempts, day 14 |
|---|---|---|---|
| the reviewer's patient player | 57 -> 55 % | 72 -> 72 % | 92 -> 92 % |
| a careful player | 66 -> 66 % | 75 -> 75 % | 91 -> 91 % |
| a resident officer | 29 -> 30 % | **47 -> 47 %** | 79 -> 79 % |
| the constable from the town | 26 -> 26 % | **51 -> 51 %** | 80 -> 80 % |

Nobody innocent was arrested or convicted, before or after. Nothing was tuned for it. On the way the patient player fell to 20 %: the board offered to ask once more in a way they had heard that day, which is refused. It is one press now, in a way they will answer (`OnceMoreIsNeverAWayTheyHaveHeardToday`).

**"Where were you?"** over 96 lanes (`HEARTH_WHERE="seed count"`), the one who did it : others.

| first answer | |
|---|---|
| elsewhere, unsure | 58 : 92 (247 : 15 in the review) |
| elsewhere, sure | 37 : 369 |
| at home, unsure | 49 : 137 |
| at home, sure | 29 : 849 |
| cannot say | 38 : 71 |

Asked once more, both take it back: a sure answer after it 25 : 17, an unsure one 26 : 59. Alone none of them says who it was; whether somebody was with them does.

**What they tell of** three hours after it: saw 36 : 39 %, heard 2 : 8 %. The second still leans: whoever did it has less often a quarrel of others to speak of.

**"Nobody answers"** (`HEARTH_DOORS="seed count"`) is said of somebody living at 56 to 65 % of the tries in every hour of the day, where it can be said at all.

**On the road** (`swarm/crime-road`, officers walk), the same seeds before (d0bb19bd) and after these five points: 950 cases, 294 of them killings, 14 days.

| | killings, day 7 | killings, **day 14** | attempts, day 14 |
|---|---|---|---|
| the reviewer's patient player | 54 -> 51 % | 73 -> 72 % | 88 -> 89 % |
| a careful player | 64 -> 65 % | 77 -> 76 % | 89 -> 89 % |
| a resident officer | 29 -> 29 % | **48 -> 48 %** | 79 -> 79 % |
| the constable from the town | 25 -> 24 % | **55 -> 55 %** | 82 -> 82 % |

Nobody innocent was arrested or convicted, before or after.
