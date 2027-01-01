FIX FIRST

# Third check of swarm/crime at b8c33f74

Five of the six points are met, and the numbers are better. Two small things hold it. One I should have found in my first two rounds: in every case, whoever tells what they saw is innocent. The other is point 6: the household list announces a death in the minute it happens.

Tests: `game/tests/Review/ReviewThirdTests.cs` on `review/crime-b8c33f74`. My older ones all pass there (47 cases, some adapted by the maker, fairly).

## Fix before the merge

**1. Whoever tells what they saw is never the culprit.** `Traces.cs:90`, `AlsoSeen` and the other places that give somebody a sighting
Ask everybody "What did you see?". On 426 cases, three hours after the deed:

| | tells of something |
|---|---:|
| the one who did it | 0 of 426 |
| others | 1,480 of 3,065 (48 %) |

So each such answer strikes out a name for certain, in any case, without the lab. Of about seven innocents, three to four go that way. The culprit can never hold a sighting. Nobody knows this rule at first, but a player learns it after a few cases.
To mend: let the culprit truly have seen somebody that evening now and then, and say so, about as often as others do.
Test: `WhoTellsWhatTheySawMayStillBeTheOne` (40 other seeds: 0 of 32 against 94 of 232). Sure. The code is old, not from this round.

**2. "Not seen since" comes at once.** `HudCapture.cs:158`, `HouseholdMenus.cs:93`
The text is true, and right over midnight. But the People menu puts it in place of "Change look" in the very minute a housemate dies. Nobody living ever gets that line, so it means "dead", and gives the half hour too. The same words come when switching to the home of somebody who lived alone (`HudSimCommands.cs:172`).
To mend: show it only after some hours, or also for living housemates who have been out of sight for as long.
Test: `TheHouseholdListDoesNotAnnounceIt`. Sure. Mostly short (a housemate was found after 7 to 58 minutes last time), up to 14 hours for somebody alone.

## Should be fixed, need not hold the merge

**3. Their job is offered at once.** `Passing.cs:191`, `Careers.cs:428`
In 6 of 8 lanes the Work panel listed a new place the moment the victim died ("Oven hand, Bakery"). From the code, one could apply for it before they are found; I did not try.
In the same moment "Bring Jonah a small gift" leaves the player's wishes (`Passing.cs:240`; 2 of 3 lanes), the housemate's aims and reactions go, and "Gossip about Jonah" becomes gossip about somebody else. Keep the job, and leave the wishes, until they are found.
Test: `NoWordOnAnyScreenChangesWithTheDeed`

**4. A shoe print at a house is always the culprit's.** `Traces.cs:145` against `:156`
On a wet day the culprit leaves one at a house too. Others who were in the house leave only hand prints. At least 34 of 426 cases, never one of somebody else. Let others leave either.
Test: `AShoePrintAtAHouseIsNotAlwaysTheCulprits`

**5. With the hand print:** the shoe print has the same small difference in weight, 0.36 for the culprit and 0.40 for others. Make both the same when you do the other.

## The six points

1. **Lab words: mended.** One sentence for both, 196 culprits and 424 others. What is left is fault 4.
2. **Guilty conscience: mended.** On the same 321 cases the culprit's clue came 221 times with my patient player (110 before) and 161 with the careful one (92).
3. **The hour: mended, and well.** 965 sightings of culprits, 1,020 of others, fresh seeds included. Before, 39 % of the culprit's lay in hours where nobody else was seen; now there is no such quarter of an hour. More than an hour off: 215 against 274.
4. **The housemate's card: good.** It says "Walking", with a Stop. Over 62 lanes that word was seen on 92 % of culprits and 93 % of others at some time. By length it is not equal: in six lanes 827 moments on the one with the plan, 64 on three others together. They really are out that much, so I let it stand.
5. **Handing on: mended.** 29 points and the file stays, 30 and it goes. The patient player lost the file in 59 of 321 cases (131 before).
6. **Screens: not yet.** The homes stay listed and the household keeps its seats. Faults 2 and 3 are left.

## Numbers
The same 321 cases as last time; last time's in brackets:

| | killings, of 104 | attempts, of 217 |
|---|---:|---:|
| patient player | 80, 77 % (65 %) | 195, 90 % (86 %) |
| careful player | 75, 72 % (66 %) | 191, 88 % (86 %) |
| resident officer | 49, 47 % (43 %) | 175, 81 % (82 %) |
| the constable | 41, 39 % (38 %) | 164, 76 % (76 %) |

105 cases on new seeds came out lower: patient 26 of 38 killings and 55 of 67 attempts, careful 24 and 52, resident 13 and 41, constable 11 and 41. With so few killings that can be chance.

**No wrong conviction and no innocent arrested** in 1,704 investigations.

**Other tells:** I read all the sentences of 62 lanes, compared between culprits and others. Nothing else names the culprit; no conscience is spoken aloud.

**Save and load in the middle of a case:** four cases, at 0.4 to 3.3 days, all went on the same. In 8 lanes of 112 days 36 of 40 saves did; the other 4 differ in the list of birthdays, as before this branch. Those lanes had 14 deeds and 12 jailed, none wrongly, and nothing stuck.

## Not checked
No pictures this time: the screens were read as words, not looked at. Applying for the dead person's job. Exported builds, Windows, speed. The full suite is from your CI run.
My staged culprits are all hot-headed and hold grudges. That does not touch fault 1, which the code shows too.
