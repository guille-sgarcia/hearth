FIX FIRST

Second look at `swarm/story-next` 3ebb2f0b, against `swarm/next` 2188ef71. Everything below was measured on 3ebb2f0b, not on be62c8b0.

The three blocking faults of the first report are mended in the main, and the stories are clearly better. Two rules still fail in cases a player can meet: Stop does not stop a housemate, and a child can be fetched without a card. Both look like small mends.

"Seen" is a test or a game I ran; "read" is from the code, checked by a second reader, not run. Tests: `review/story-0152e25b` (it now contains 3ebb2f0b), file `ReviewSecondTests.cs`.

## Blocks

**1. Stop on a housemate's card does not stop what the player told them.** Seen. Tell somebody two things, Tab to another, press Stop on the first one's card: within six minutes they are at it again. `HudSimCommands.cs:45` calls plain `StopAction`, and `Consent.SetAside` keeps the list "for after", as if somebody else had broken in.

**2. A child is fetched against the rule "only after the player's own neglect and two warnings".** Seen, two ways, both at `Care.Days.cs:300`:
- At a house nobody plays, `Care.Left` sets the day without a card. If the player comes to that house before it, the child is fetched: nothing neglected, no card ever shown. I set that day by hand; how often neighbours get so far I did not measure.
- The last card says "If it goes on, X comes to me". With no answer, but somebody always at home from then on, the child is fetched all the same.

## Your points

| Point | Result |
|---|---|
| Nobody leaves without a card; no answer means they stay; babies are no crowd | **Holds.** 40 families (8 or 15 days each), no card answered: nobody left. Before, 2 of 5 |
| Orders after Tab | **Holds**, see below |
| Baby with two working parents | Card on the first morning; 30 families with a baby: never more than 8 minutes alone in a day, before 311 to 540 with both in work. Nobody fetched. The exceptions are 2 above |
| Ten "should be fixed" | All my old tests pass, at their old breadth |
| Everybody reaches every seat, bed, stove and door | **Holds**, every house from one person to full, with and without a baby |
| Four in Cedar of a morning | **No jam at the two openings.** In 6 lanes of 4 days somebody stood 11 minutes at one spot 4 times, the same as before the wall |
| Money | Clearing a whole house pays nothing in all seven |
| The roof | Nothing else of the lane goes with it. A thin white strip still hangs over the cut end walls at Ash (`second-ash-strip.jpg`); other houses have such strips too |

**Is the milder count of orders fair? Yes, and my own was too harsh.** Cooking is told at the counter and done at the stove, as the maker says. I wrote a new count that follows each order by the very piece it is carried out at, and ran it on both versions, 12 lanes of 3 days, Tab at home:

| | orders passed by Tab | never begun | begun and left early |
|---|---|---|---|
| 0152e25b | 348 | 65 (19 %) | 60 |
| 3ebb2f0b | 395 | **0** | 63 |

Going round the whole lane by Tab: 243 orders, none lost. Nearly all those "left early" in the cases I read were sleepers who got up rested, or a last moment lost to the step of my clock. My 170 of 512 counted things that were only done elsewhere or paused; the true loss then was about one in five.

## Should be fixed

3. **A kind word to a housemate who is walking on orders doubles the list.** Seen. `Actions.Progress.cs:743` sets the list aside and leaves it standing.
4. **A child who arrives in working hours is alone.** Seen: 196 minutes on end. `Expect.cs:314` gives tomorrow off, and nobody is called from work.
5. **Changing the childcare answer morning and evening pays.** Seen: 336 marks after five days, against 249 with a childminder throughout.
6. **The death of a neighbour the household knows well can give no notice.** Seen. `Passing` removes the feelings before `Life.Concerns` asks.
7. **Bakers on new lanes oversleep.** Seen: of 5,282 shifts in 12 lanes, 79 were opened by somebody still asleep, mostly at the bakery, 140 to 210 minutes late and quite rested. On the classic lanes it is 4 in 2,642. This is the other reason for being late you asked about. I did not find the cause.
8. Read: an order inside one's own workplace after closing sends them back and forth; "Go upstairs" is dropped on Tab; while an order waits for a piece in use, work and school are missed; a supper with a jealous partner is told one way and later the other; the shopping is still "carried home" if the neighbour has gone home meanwhile; the childcare card called up at the cot can say what is not so.

Small: at Maple people stand about 11 minutes at the gap between table and bathroom (44 of my sightings; as often before the addition). A child of five cooks curry.

## Play

I played two sittings in the window, answering by mouse: three friends for 2.4 days, and the family with the baby from its childcare card for 2 days. The cards make sense, and most answers come back within two days: three neighbours asked to look in on Viktor, and on day 3 he thanked Niall. The clock slows for cards at work and goes back after the answer. The childcare card is clear: who stays, what it pays, what happens without an answer, and "Gwen is at home with Wilfred today, for 20 marks of part pay" next morning.

In two weeks a household gets 5 or 6 cards of its own, one every two to three days, and 65, 68 and 103 notices, before 123, 136 and 193. "Is in." is gone.

## Numbers

**Long lives,** 60 days: 12 new lanes and 6 classic on the branch, the same 6 classic on next.
- Nobody was stuck for hours, and no household of children was left alone.
- Four people were on the road for three hours on end by my counter. I traced three: they walk its length to talk to somebody, and stand talking. Nobody was left there overnight in those.
- Nobody stood in the road at night. The few there before five in the morning were walking to work or to bed.
- Classic lanes: 78 of 2,642 shifts late on the branch, 52 of 2,431 on next. Most of them by 10 minutes or less, on foot or in a cab (my clock only looked every ten minutes).
- Babies had nobody grown at home for 2 to 4 % of hours, before about a quarter. None was fetched.

**Saves:** every situation with its own facts in the tests, each answer, in the middle: the same as without saving. Six saves from next 2188ef71 load and play on. 87 saves with something kept for after an order: the same.
The childcare arrangement, saved twice a day for a week in three lanes under each answer: 201 of 210 copies went the same way, and the arrangement itself was never lost. The nine others parted around 12:40 on days 6 and 7, always over what one and the same person was doing, whatever had been answered. I did not find out why, nor whether next does it too. "Ask a friend to have them" was never on offer in those lanes, so that answer is untested.

**Frames over 30 ms, no pictures taken,** same furnished save, medium, 100 s at top speed twice a run:

| run | next: over 30 ms (longest) | branch: over 30 ms (longest) |
|---|---|---|
| 1 | 101, then 9 (97 ms) | 87, then 7 (68 ms) |
| 2 | 51, then 5 (84 ms) | 53, then 6 (111 ms) |
| 3 | 80, then 14 (81 ms) | 36, then 8 (77 ms) |

The 30 ms limit is not met on either side. The branch is no worse. Many of the long frames hold 15 to 30 ms of the garbage collector.

## Not checked

- Gamepad, riding with a card open, giving birth with a card open.
- The rest of the suite by my own run. Its six jobs on 3ebb2f0b are green (53114251467).
- Whether the two leads that did not show in my runs are safe: the childminder's marks spent before work, and "A place of one's own" coming back every few days (one lane: days 2 and 31; in the 40 families once on days 3 and 11).
