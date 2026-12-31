# Review of swarm/crime at e4c9b680 (against 7a2ee557)

**Verdict: FIX FIRST.** Three faults, each small to mend. Everything else held up well.

How sure: every fault below was run and has a failing test in `game/tests/Review/ReviewFoundTests.cs` on `review/crime-e4c9b680`, unless it says otherwise.
How soon a player meets them: new games start with "Only if I start it", so faults 1 and 3 wait for "Everyone". Fault 2 is live now in thefts, which come with a job at the station.

## Fix before the merge

**1. A hearing convicts somebody although the victim named another.** `Law.cs:257-260`
Known case 950189, read whole (`data/case-950189.txt`). Nia says "It was Ren. I looked Ren in the face". Maren goes to jail with 63: three people remember her rows with Nia, one witness took a shape in the dark for her, and she had left a hand print there. Ren stands at 56.
- Could a player have seen it coming? Yes, easily: the victim's own words are on the board. But the board says "Enough for a hearing as it stands" beside Maren, so it invites the mistake.
- Should so close a conviction be possible? No. The hearing weighs one person and never looks at the rest of the file.
- Rule: not guilty when somebody else in the file is within 10 points, or when the living victim has named another. The board must say so before the arrest.
- Cost on my cases: none. Of 325 right verdicts none was within 15 points of anybody else (closest 19), and in none had the victim named another. The rule rests on one wrong case, the only one known.
- Test: `NobodyIsConvictedWhenTheVictimSawAnother`

**2. The words of a clue say who did it, before any lab.** `Traces.cs:85,121,137,146,262`, `Scrapes.cs:237,242`
Counted over the traces of the whole trial (about 210 cases):

| Words | the one who did it | anybody else |
|---|---:|---:|
| "I saw X not far from there" | 0 | 454 |
| "I saw X by the house / near there / out on the lane" | 486 | 0 |
| "Another hand print" / "Another shoe print" | 0 | 311 |
| "A hand print by the door" / "A clear shoe print" | 156 | 0 |

Anybody who has solved one case can solve the rest by the wording. Use the same sentences for everybody. (Mistaken witnesses say "I took it for", which is fine.)
Test: `APrintDoesNotSayWhoseItIsBeforeTheLab`

**3. The People list points at whoever has a plan.** `Plots.cs:282` through `HudCapture.cs` (Bonds, Activity)
A walk for a plan is queued like a walk the player ordered, so the list reads "Go here" beside that name, with the place. In 46 lanes it stood beside whoever had the plan every time, and beside 3 other people in all. After a deed, in 24 lanes, beside the culprit and nobody else. Give the errand an everyday label.
Test: `TheListOfPeopleDoesNotPointAtWhoeverHasAPlan`

## Should be fixed, need not hold the merge

| Fault | Where | What a player sees | Test |
|---|---|---|---|
| The town constable charges from 50, the hearing wants 60 and adds up the same file | `Casework.cs:15` | A neighbour arrested and let go, up to three times in ten days. In 18 of 207 cases the culprit was acquitted at least once. (That all of those were the constable's is inferred: my players only charge at 60) | `TheConstableDoesNotCharge...` |
| A victim who saw the face, and an old enmity, can reach 56 at most | `Law.cs:52` | "It was Ren. I looked Ren in the face", and Ren walks free. A matter of balance | same |
| "I could not tell you where I was" counts as not asked | `Law.cs:66`, `Detecting.cs:395` | Board: "Nobody has asked where they were", straight after asking. The name can never be cleared | `WhoCannotSay...` |
| Only innocents ever say that sentence | `Detecting.cs:291-298` | A sure sign of innocence | `NotToKnow...` |
| A child gets the memory "Maren killed Hugo" at the verdict | `Jail.cs:369-378` | Breaks the rule kept in `Passing.Mourn` | `AChildIsNotTold...` |
| The victim leaves the People list at once | `HudCapture.cs` Bonds | The list knows up to 14 hours before anybody is found | `TheListOfPeopleDoesNotKnow...` |

## Small

- Lines of a purged small case stay in the feed until the lane is loaded: `Crime.cs:471`. In the long lanes this is the only difference between running on and reading back that crime causes.
- Clues of a plan that ends in a cell or by a departure are never removed: `Plots.cs:309`, `Crime.cs:166`. Seen in 5 of 24 long lanes, a few each.
- "Without an answer by 10:00 tomorrow" is still said the next morning: `After.cs:46`.
- Seen, no test: the station is unlit and dark blue inside at night, though its windows glow from the street and police.md says the desk stays lit (`StationShell.cs` has only the two porch lamps).
- Seen, no test: an officer at the desk holds a white plate. It is the working pose every workplace shares.
- Read, not run: "The lamp was put out, and not by the one who lived here" is also said when the victim lives (`Traces.cs:202`).

## 1. The earlier points
23 tests of mine for 24 of the earlier points, with other people and seeds, letting the lane run where possible. All pass: confession while another is held, put right on parole and long after, charged twice, cold cases, second deed, cleared and named again, hand-over of play, children home again, Off keeps nothing, only carer at the last minute, "mine" ends residents' plans, a no to small cases, prisoners, the baby question, every search spot reachable from the station, hearing seats, scenes gone when solved, whose case it cannot be, marks conserved, the heir and the house, no alibi at the scene, telling the police again.

## 2. Secrets
46 lanes, from the first dark thought to six days after: every panel, card, talk, refusal, pop-up, journal page and notice, collected and compared by whom it was about. **No conscience is spoken aloud any more, not once.** What is left is faults 2 and 3. I read the notices and the lists of telling sentences, not every line by eye.

## 3. Justice
240 new seeds (971001 to 971240). My player reads only the duty board, for ten days. "Patient" asks and searches everything first; "prompt" charges as soon as the board says it is enough. A few cases are missing from the counts because parallel output ran together.

| | cases | killings solved | attempts solved | innocent arrested | wrong convictions |
|---|---:|---:|---:|---:|---:|
| patient | 206 | 48 of 69 (70 %) | 115 of 137 (84 %) | 0 | 0 |
| prompt | 208 | 47 of 71 (66 %) | 119 of 137 (87 %) | 0 | 0 |

No route was blocked.

## 4. Long lives
24 lanes of 112 days, 16 kept at the boil, 12 with the settings turned at random: 21 attempts, 16 killings, 23 jailed, none wrongly. **Nobody lost in jail, no child or baby alone, no shift or order that never ends, nothing dark left after Off, no resident's plan under "mine".**
- Save and load, 120 times, each gone on with for a day: 102 the same. The other 18 differ in one place each: the feed (above), or birthdays, farewells and an empty list of meals, which 7a2ee557 does too.
- No list grows without end by itself. Dark cases are kept for good on purpose, with their clues and whereabouts: at most 14 cases and 159 clues in a lane.
- Better than before: `LifeSave.LetGo` mends a real fault of 7a2ee557. There 20 of 60 days after loading parted from the lane, here 3 of 60.

## 5. Off
30 lanes of 84 days on new seeds (10 lanes and 10 new games with Off, 10 new games with "mine"), the whole save compared every day.
- As it is, every lane parts from 7a2ee557 between day 8 and 15. That comes from changes the documents name: the longer ladders and pay at the clinic and the stall, the station as a building, and `LetGo`.
- With just those taken back (`undo.patch`, five files), 29 of 30 lanes are the same letter for letter for all 84 days. The last (974207) differs on day 51 in one person's comfort, 57.0 against 58.6, and is the same again the day after. I did not find why.
- Life comes to the same: people 13.2 before and 12.9 now, friends 44.9 and 44.7, mood 33.1 and 32.2, jobs 9.1 and 9.0. No police and no small cases started by themselves.

## 6. In the running game (Medium)
Pictures are on this branch. The sheet, the outline and the tape are restrained and clear, at home and in a workplace. Station by day, cells, desk and interview seats are good. On the stairs an officer stands on the tread and walks. The uniform changes in place at the desk from one frame to the next, with no gap.
**The black shadows** are not this branch's. The bounced light (SDFGI) starts empty and takes about 30 frames to fill, so all shade is black at first: darkest quarter of the picture 16 at frame 2, 74 at frame 32. With Low, which has no SDFGI, it is even from frame 2. 7a2ee557 does the same at the clinic. Houses do it too. About 30 frames is one second at 30 a second, more on a slow machine. Keeping the loading picture up for those frames would hide it.

## 7. Tick time
Three lanes (977001 to 977003), 40 days, three rounds turn about on one Mac, other light work going on. Middle of nine runs.

| | median | p99 | longest, middle | longest of all | per person |
|---|---:|---:|---:|---:|---:|
| 7a2ee557, ordinary | 89 us | 3.1 ms | 127 ms | 141 ms | 24.1 us |
| e4c9b680, ordinary | 88 us | 3.0 ms | 121 ms | 127 ms | 23.4 us |
| e4c9b680, Everyone, at the boil | 105 us | 3.7 ms | 108 ms | 158 ms | 23.9 us |

The boiling lane costs more because about 1.4 more people live on it. For each person it is the same. The long single ticks are there before this branch as well.

## Not checked
- Frame times, and High or Low beyond the dark start; Windows; an exported build.
- The cards for plan, danger, after and custody on screen (not built yet).
- How rare residents' deeds are; a hasty player; resident officers in the trial.
- Small cases for wrong settlements in number, and whole weeks of play by hand.
- The scene in a workplace was staged: the rules do not let a killing happen there.
- The full test suite was not run again.
