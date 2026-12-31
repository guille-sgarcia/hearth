FIX FIRST

# Re-check of swarm/crime at b06dfc99

Two small things hold it: one sentence that still names the culprit, and one counter that hides a real clue. Everything I had found is mended. The rest below need not wait.

Tests: `game/tests/Review` on `review/crime-b06dfc99`. My 35 earlier test cases pass there (one adapted by the maker, fairly). `ReviewSecondTests` is new; its failing tests are the points below.

## Fix before the merge

**1. The lab names the culprit by its wording.** `Traces.cs:146` against `:158`
The shoe print now looks the same on the ground, but not once it is read:

| What the lab says | the one who did it | anybody else |
|---|---:|---:|
| "It is the size and the tread of X's" | 153 | 0 |
| "It is X's" | 0 | 357 |

321 cases. `TellsTests` counts only what is read before the lab, so it cannot see this. Use one sentence for both, and count the readings too.
Test: `TheLabPutsItTheSameWayForEverybody`

**2. Other people's fright uses up the culprit's clue.** `Traces.cs:386`
"Has not been right since that night" may be left twice. The new frightened neighbours (`Shaken`) count towards those two, so the culprit's own is often never made: 110 of them now, 229 without the neighbours, on the same 321 cases. Count only clues whose `Source` is "guilt".
Test: `OthersFrightDoesNotHideAGuiltyConscience`

## Should be fixed, need not hold the merge

**3. The hour of a sighting tells.** `Traces.cs` `Seen` and `Around`
"I saw X ... at about 22:49": the board gives the hour of the deed. Of 734 sightings of the culprit 284 (39 %) are more than an hour before it or after it. Of 663 sightings of others not one is. Being seen just after it is fair evidence. That nobody else ever is, is not. `TellsTests` turns every number into "#", so it misses this. Let others be seen in the same span.
Test: `TheHourOfASightingDoesNotSayWhoItWas`

**4. A housemate with a plan has a card that says nothing.** `HudCapture.cs` `DoingOf`
Hiding "Go here" left an empty card without "Stop". Over six lanes that was seen 827 times on the one with the plan and 64 times on three others together. Every other walk names where it goes and can be stopped. Give the walk ordinary words, and keep "Stop".
Test: `AHousematesCardOnAWalk`

**5. The officer loses the file too often.** `Crime.cs:276-295`
See point 3 of the questions. Putting one's own relative on the board hands the whole case over, however little there is against them. That now happens in 41 % of cases, before in 29 %. Hand it on only from 30 points (`Law.ARREST`), or warn before the name goes up.

**6. The house of somebody who lived alone leaves the list of homes at once**, up to 14 hours before they are found. `HudCapture.cs:156`. Test: `NothingOnScreenChangesWhenNobodyKnows`

## The questions

### 1. The earlier faults
All mended: 1 to 3, the four, and the small ones. Checked with my old tests and with new ones on other people and seeds: evidence that comes overnight, the player's board, the constable over whole weeks, plans ending in a cell or by leaving, a child from the finding to the release. A child hears nothing of it in 26 days.
**A correction to my first report.** I wrote that the People list shows "Go here". The data for it did, but no panel draws that part, then or now. On screen it could only be seen on a housemate's card. That fault was smaller than I said.

### 2. What is new
- **Lead of 10 and the victim's word: good, no change needed.** With both taken back, none of 848 outcomes on 212 cases changes. No wrong conviction and no innocent arrested in 1,284 investigations. In 6 of 321 cases the refusal "is as likely" stood at the end; in all six there was under 60 against the culprit anyway. So it makes no case unsolvable. Once the lead came up overnight and the right one walked free, and was convicted two days later.
- **The board's sentence** is clear, but says it twice for two suspects: pictures.
- **The panel that opens by itself** works; the case stands above the ordinary duties. Folding was read, not tried by hand.
- **The cordon** is good: posts clear of furniture, open towards the door. The cover no longer goes through the oven. The station is lit at night.
- **"I was at home"** for all: right. It costs hardly anything (killings 47 to 48 of 72, attempts 121 to 119 of 140).
- **Fear and guesses of the guilty** give nothing away: 63 lanes, every panel, talk and notice. No conscience spoken aloud, no sentence kept for the culprit.
- **The two rare motive sentences: fair, leave them.** I take them to be "X told me what to think of V" and "I saw V have a row with X". The first was said of the culprit 16 times and of nobody else this time, but in my first trial of 8 others and 6 culprits. The second: 23 to 3. Both come from something really said or seen, and an enemy who did nothing can cause them too. The trial gives nearly every feud to the culprit, which makes them look worse than they are.

### 3. The numbers: is the drop real?
Yes. 321 cases from 360 fresh seeds (981001 to 981360), 104 killings and 217 attempts:

| | killings | attempts | maker: killings |
|---|---:|---:|---:|
| my patient player, ten days | 65 % | 86 % | |
| the maker's careful player | 66 % | 86 % | 63 % |
| a resident officer | 43 % | 82 % | 34 % |
| the constable | 38 % | 76 % | 29 % |

Mine are higher throughout, by about what 104 killings can vary; the maker's 432 are the better measure of the level. For the drop I took the changes back on the very same cases (patient player, killings solved):

| Taken back | now | taken back | cases |
|---|---:|---:|---:|
| all four | 68 | 76 | 104 |
| the extra witnesses alone | 68 | 76 | 104 |
| the strength of sightings alone | 48 | 50 | 72 |
| "at home" alone | 48 | 47 | 72 |
| lead and victim's word alone | 48 | 48 | 72 |

So about 8 of 100 killings and 2 to 3 of 100 attempts, and nearly all of it from the new innocent witnesses. Of the 15 cases lost to them:
- in 8 the file was taken from the officer because a relative was named (fault 5). My players and the maker's put up every name they get; somebody who leaves a cousin off the board keeps the case;
- in 5 there were fewer "not right since" clues against the culprit (fault 2). The two can overlap.

The evidence is there: the share that can be proven hardly moved (85 against 88 of 104). Mending 2 and 5 should win back much of it without giving anything away. I have not tried that.

### 4. "Go here"
Nothing else shows it. In 63 lanes it did not appear once beside anybody but the player. I also read every place that reads the label: the player's own list, the player's own "late for work" memory, and the debug overlay. What is left is the empty card (fault 4).

### 5. A housemate nobody has found
Mild. The People menu loses their part at the top (name, clothes), and they move to the last line of "Friends and neighbours". Pressing them does nothing. There is no body to be seen and no word. It does not last: killed at home alone in the evening, they were found after 7 to 58 minutes in seven lanes, six times by the player's person. Pictures: `2-board.jpg`. The house of a neighbour who lived alone (fault 6) stays off the list far longer.

## Also
12 lanes of 112 days, eight at the boil and four with the settings turned at random, 19 deeds, 12 jailed and none wrongly: nobody lost in jail, no child alone, nothing stuck, no clue left without a case. Of 60 saves gone on with for a day 55 are the same; the other 5 differ in the list of birthdays, as before this branch. The feed no longer differs.

## Not checked
Off against next, tick times and frame times (not run again); the panel folded by hand; exported builds and Windows; hasty players; how rare deeds are; the full suite (taken from your CI run).
