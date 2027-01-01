FIX FIRST

Review of `swarm/story-next` at 0152e25b against `swarm/next` f66c44c4. The simulation is sound over long lives, saves and speed. What fails is the maker's own first claim: the player's orders and people are not safe. One fault the furnished houses brought in sends members of the player's household away.

"Seen" means I ran it. "Inferred" means read in the code, not run; a second reader checked each, except the damaged rows. Tests are on `review/story-0152e25b` (`game/tests/Sim/ReviewStoryTests.cs` and tools beside it); pictures are beside this report.

## Blocks

**1. A grown member of the player's own household moves out by themselves, though the house has beds to spare.** Seen. New on this branch.
Own household on a new lane: a couple with two little ones, and a friend or a brother or sister. In the first week somebody had gone in 2 of 5 lanes (seeds 1 and 2); nobody asks. The menu had only said "Two little ones share one cot". `LaneInteriors.Live` sets down only as many beds as people, and `Lodging.BedRoom` (Family/Lodging.cs:29) then counts one more place for a house with walls, less the babies: -1, so "crowded", and they leave at up to 60 % a night with up to 30 marks (:103-114). Before the fitting-out the spare places counted.
Test: `AHouseWithBedsToSpareKeepsItsPeople` (two houses, both fail).

**2. Tab loses the player's orders.** Seen. `Consent.Control` (Story/Consent.cs:23) cancels the walk of whoever is taken up again, and `CancelAction` empties their whole list.
Order two things, Tab to a housemate, Tab back while the first is still walking: both are gone, with no word. Going past somebody on the way to a third does the same. In 12 lanes of 3 days a player who uses Tab at home lost 170 of 512 orders (33 %); one who never does lost 38 of 690 (6 %). Next cancels such walks too, so this is not a regression, but docs/story.md says orders are finished "also after Tab".
Three more ways the same rule breaks:
- `Hunger.Tick` (Live/Hunger.cs:187-202) breaks off a housemate's order and empties the list at hunger 40 of an evening, far from starving. Seen.
- The end of a work errand throws away what was queued behind it once the player has gone on to somebody else (Story/Errands.cs:278 puts the list back only for `Role == "player"`). Seen.
- Getting ready for a neighbours' wedding cancels a running order (Social/Appointments.cs:104). Inferred.
Tests: `OrdersOutliveTabToAHousemateAndBack`, `AHousemateALittleHungryFinishesWhatThePlayerSaid`, `WhatWasOrderedBehindAnErrandIsStillToBeDoneAfterTab`.

**3. A baby in the player's own family is alone all day and is taken away in the first week.** Seen, in all 3 lanes I ran with two parents in work, a child and a baby: alone 311 to 540 minutes on most working days, and sent to a neighbour "for a day" on day 3 or 5 (in one lane on day 6 again). No card, no warning. With one parent in work it was alone up to 392 minutes a day, but never taken.
`Care.NewDay` (Family/Care.cs:426) lets one parent stay home only if all work, and `Commute.LaneJob` (Commute.cs:38) is null for the played person, so they count as being at home. On day 1 nobody stays home in any family, because the rule runs only at midnight: 8 of 8 neighbour families with a baby left it alone 389 to 532 minutes. The rule is older; this branch makes it the start of the game.
Test: `NoLittleOneIsLeftByThemselvesOnTheFirstDay`.

## Should be fixed

**4. A neighbour's story says the played person did what they never did.** Seen: "Tess found Edie's brass compass, and left it at Mira's door"; Tess is played and was never asked. `Consent.Settles` looks only at an answer's first errand, not at what its result begins (Situations.Home.cs:153, :187-194). The love note and the letter to a lost friend do the same (Heart.cs:28-29, :54; Neighbours.cs:139). Inferred.

**5. Somebody set to do nothing is still walked off by stories once another household is played.** Seen. Consent.cs:51 says yes before autonomy is asked. Old fault 4 is mended only for the household being played.

**6. With autonomy off, a new order waits until the errand's walk is over.** Seen. Autonomy.cs:54 turns back before the walk is cancelled.

**7. Shift+Tab does not undo Tab, and the card is then lost quickly.** Seen in the game: Piers, Tab, Dougal, Shift+Tab, Gwen. The order of people starts anew from whoever is controlled (PlaySession.cs:331). Piers's card is settled without the player after 60 sim minutes, which is under 7 seconds at top speed.

**8. Neighbours' work is told without its beginning.** Seen, 12 lines in two weeks in each of three households: "The shy person has been back, with another poem", "The bride has been in. It leaned toward her in every one of the pictures". The player never saw the first half. Lines also repeat: Odile told the starter's name, "which is not told to everybody", to two people in three days.

**9. What a talk came to is turned round days later.** Seen: "it turned into another one", then "are on better terms again" (Situations.Lane.cs:729, :756). The quarrel at home has the same form (Home.cs:263).

**10. Two people of one first name.** Seen: the family got an Ulla and a Gwen where neighbours are called Ulla and Gwen. Notices say only "Ulla and Farid have a daughter", and the journal has two buttons of each name.

**11. The death or leaving of somebody only named on a card ends what the player chose.** Seen: "Ask the agent to cut the rent debt" was dropped because Nia, who was never asked, had gone (Director.cs:177).

**12. A save changes the order of errands.** Seen: a paid one comes first after loading (StoryTypes.cs:129), so somebody with two goes to the other one first.

**13. An older neighbour's shopping is carried home while they sit at home.** Seen: the choice is offered (Everyday.cs:189). That nothing is carried is inferred.

## Small

Seen:
- A goal's turning can still be answered after the household has changed (Director.cs:355).
- The list of past situations grows beyond its 110 (Director.cs:219).
- The cot stays when the last little one is five (Furnish.cs:268).
- One lane in 1,500 (714) begins with an aunt and nephew or niece as exes (Casts.cs:217).
- A neighbour of 69 is taken on and retires a day later (lane 21, and 5 of 22 long lanes).
- Tab goes round 15 places of the HUD and never reaches the card; the Up arrow does, and Enter then answers.
- Cedar House cannot reach two plants once there are three or more beds, and Cedar and Birch have 3 seats for 4 or more people.
- In Cedar House a small blue bottle stands on the second bed. It is in no list of furniture, so I do not know where it comes from.

Inferred:
- "box of letters" is now treated as plural (Situations.cs:203).
- The false weight: "Bram has paid two marks", out of the worker's own purse (WorkTrades.cs:193).
- Answers for a school test can be had after the lesson and still count (Heart.cs:436).
- "An evening alone" stays up after an invitation has come (Everyday.cs:63).
- "Came to nothing" is said of illness, quarrels and broken things that go on (Situations.cs:69).
- Some damaged story rows pass the load check and throw later (StoryTypes.cs:117-128).
- A double click on an answer may land on a goal's turning, which cannot be undone (StoryCardView.cs:76).
- Fog, rain or blossom at work that is not there (WorkTrades.cs:132).

## The 33 old faults

27 mended, 6 partly, none untouched. Partly: autonomy off (5 above); a shared purse (mend and lesson still "owed"); false closing reasons (rent, baby); an evening alone; the fine day's errand; plural keepsakes. All by reading; I undid 15 mends, see Tests.

## Would make the stories better

1. More of the player's own: 4, 5 and 4 cards in two weeks, against 123 to 193 notices, 25 to 34 of them about who is friends now.
2. Say what the quarrel was about. "Nathaniel and Ulla are at odds" on the first evening has no cause a player saw.
3. Tell neighbours' work only to those who heard it begin, or tell both halves.
4. Let the clock slow or stop for a card at top speed; "Loud music" gives 44 minutes, which is 5 seconds.
5. Make the first card depend on the household: both the one and the couple got the same letter at 19:31.
6. Ask the player before anybody of theirs leaves, or a child is taken.
7. Work cards are the best writing here. Name the worker instead of "them": "looking at Pim, and then, longer, at them" is hard to follow.
8. Drop "Ulla is in." (54 times in two weeks for the family).

## Numbers

**Long lives:** 22 new lanes and 6 classic ones of 100 days on the branch, 6 classic on next. Two in three cards answered by dice. Nobody stuck or idle and no household of children alone on the branch; next had one person stuck in 2 of 6 lanes.

| | next, classic | branch, classic | branch, new lanes |
|---|---|---|---|
| People at the end (median, range) | 13.5 (10-17) | 13.5 (9-15) | 15.5 (11-17) |
| All marks on the lane | 1,115 (1,071-1,307) | 1,097 (920-1,283) | 1,336 (868-2,130) |
| Couples | 2 | 2 | 2.5 |
| Mean friendship | 58 | 66 | 62 |
| Save, KB | 1,199 | 1,232 | 1,496 |

Babies had nobody grown at home for about a quarter of all hours on both sides, so that is older than this branch.

**Saves:** all 47 situations, each answer, saved with the card up, just answered, under way and with the result to come, then played on: the same as without saving. (With two errands at once it is not: 12 above.) Six saves made by f66c44c4 (days 1, 9 and 30) load, play on for three days, and go the same way when saved again half way. The fixtures of old versions pass (29 tests).

**Furnished houses:** every house from one person to full, with and without a baby: no door blocked, nobody standing in anything, no piece outside. Clearing a whole house, walls and all, pays nothing in all seven. They look plain and tidy; big rooms are empty in the middle, and extra beds end up in the kitchen (Maple, Willow) or by the front door (Cedar).

**Speed:**
- Ticks, 20 days, one process at a time, three runs a side in turn: median 0.084 ms on next, 0.082 on the branch; p99 3.1 and 3.3. Longest 149-161 ms on next, 207-219 on the branch, in every run. That is the simulation's own thread, but it is over 30 ms on both sides and worse here; I did not find which tick.
- New game: new lane furnished 81 ms against 13 bare, so 68 ms slower; the first one 613 ms, one later one 505. Classic 78 ms, next 127.
- Frames, same furnished save, order turned each pair, median change of the median frame:

| | street | Ash House | people | rain |
|---|---|---|---|---|
| High, 6 pairs (17 to 21 ms) | -0.4 % | +0.8 % | +0.2 % | +1.2 % |
| Medium, 10 pairs | +0.0 % | +0.1 % | +0.0 % | +0.2 % |
| Low, 1 pair | +0 % | -1 % | -2 % | -10 % |

  High is the one to trust. On Medium the screen's own rate held six of the ten pairs (vertical sync could not be turned off). The four it did not hold ran while the machine was busiest and went from -2 to +7 %, rain +1 to +21 %. So: inside 3 %, with single pairs swinging more, as the maker says.
- I did not show the 30 ms limit for frames to be met. Playing at top speed the longest frame was 131 to 354 ms, but the script was taking pictures in it, and I have no such figure for next.
- sha256 next: Hearth.dll 9759805a…, Hearth.Core.dll d018968b…; branch: ac84b36e…, a812ef8d… (whole in `numbers.txt`).

**Tests:** I undid 15 mends one at a time. 13 made a test fail. Two did not: asking whether the evening is free, and the false weight's line. No test covers the card's view, the new-game page (only a script), a save in the middle of a situation step by step, or `Consent.Told` outside Errands.
Slowest of the changed classes here (469 tests, 391 s): `WantTests.NobodyGoesWithoutForLong` 107 s (7 houses for 7 days; 3 or 4 days would do), `SituationsTests.SomethingComesUpEveryFewDays…` 90 s (three lanes of 28 days; two would do), `SituationsTests.EachComesOfItsFacts…` 46 s, `LivedInLaneTests.AHouseholdOfOnesOwn…` 31 s, `EveryHouseSomebodyLivesIn…` 20 s (24 lanes; 8 would do). I did not time the rest of the suite; CI's Tests job took 43 minutes.

**Scripts:** `menus` fails at the same four steps (47, 50, 57, 58) on both, 59 passed. `stories` fails at the same four (41, 42, 43, 48) on both, 44 passed. The maker's claim holds at this hash.

## Not checked

- **Two whole weeks in the window.** I played about five game days there, in four sittings; the two weeks of each household are from the simulation, written down as a player reads them, once answering and once ignoring. They are in `weeks/`.
- Giving birth with a card open, riding, build mode changes during an errand, and a gamepad.
- The loft of Ash House in pictures.
- The branch merged with next's newer 6fd30b9e.
- The machine was shared and busy (load 4 to 15), and two of my job queues were stopped at their two-hour limit; what they had left was run again one by one.
