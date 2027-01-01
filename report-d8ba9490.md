MERGE

Third look at `swarm/story-next` d8ba9490, only at the points of the second and at what their mends may have broken. Nothing blocks. One claim does not hold (oversleeping); its cause is found and is older than this branch.

"Seen" is a test or a game I ran. Tests: `review/story-0152e25b`, files `ReviewThirdTests.cs` and `ReviewCounts.cs`. Long counts ran on GitHub: 53148639566, 53148679097, 53148720105, 53148758318. In all four, every test of the branch itself passed (2,906); the 17 that fail are mine.

| | Point | Result |
|---|---|---|
| 1 | Stop on a card | **Held** |
| 2 | Fetched only after both cards, and again or "for the best" | **Held**, one case to decide |
| 3 | A kind word does not double the list | **Held**: three orders, each done once |
| 4 | A birth or adoption waits | **Held** |
| 5 | Part pay and childminder by time used | **Held**: 249 against 249, before 336 |
| 6 | A death is told | **Held**: a friend once, one's own once, a stranger not |
| 7 | Oversleeping | **Not held**: 70 of 5,283, before 79 of 5,282 |
| 8 | Saves that part | **Held**: 210 of 210 the same, before 201 |
| 9 | "Ask a friend" | **Held** |
| 10 | Six mends without a test | Five held, the card at the cot only in part |
| 11 | `Care.StandIn` | **Held**: nothing in the game calls it |

**1. Stop.** The card's button posts `HudCommand.Stop` (`ActionCard.cs:173`), and that calls `Consent.Stop` (`HudSimCommands.cs:46`). The queue strip's x posts the same (`ActionCard.cs:552`). I found no key and no People order that stops anybody. `PlaySession.Stop` still makes the plain call, but nothing uses it. I pressed the card's button in the window and it ended what Mira was at; by then that was her own choice and no longer my order, so the ordered case is from tests: also with a list that an interruption had kept, nothing comes back in 90 minutes.

**2. Fetching.** Seen, with and without a save every five hours:
- Both cards, no answer, and it goes on: fetched.
- Both cards, and it stops, with no answer or with "somebody will be there": not fetched.
- "It may be for the best": fetched.
- Twelve days of neglect in a house nobody plays: no card, no day set, nobody fetched.

To decide: the player has had both cards, goes to another house for twenty hours and leaves the parent standing on the Green with autonomy off. That counts as "again" (`Care.Days.cs`, `Left`), and the child is fetched four hours after the player is back. It is right by the letter.

**4. Arrivals.** With both at work the little one came 4 hours after its hour, when somebody was home. With nobody ever home it came after 24.5 hours and a parent came home: 22 or 23 minutes alone. Once each time, told once, nothing left waiting.

**5. Money** after six days from 100 marks: childminder 249; changed twice a day 249; changed every hour 266; one at home 183. Somebody who stays at home on part pay and is then sent to work by hand gets both, 236. That is small and below the childminder.

**7. Oversleeping.** 12 new lanes of 60 days, the same seeds: 70 times somebody was asleep at opening, nearly always at the bakery, mostly 130 to 180 minutes late. Being taken on at midnight was one cause, not the main one. Seen in three traces: a better bed ends the night early (`HomePurse.SleepLess`), they are up at about three with an hour to go, lie down again, and the new sleep lasts at least 240 minutes: `Math.Max(240, …)` in `Rhythm.cs:114`. `UntilWake` beside it allows 120, and that is overruled. This is why it begins after some weeks, and then to the same people day after day. The line was there before the stories.

**9. The friend.** With the friend: alone 0 minutes. Friend finds work at two at night, or dies then: somebody stays, alone 0. Friend finds work at six: still has them that day.

**10. The six.**
- Order inside one's own workplace after closing: done, then home once. Held.
- "Go upstairs" after Tab: held, also when hungry.
- Work and school while a piece is in use: both are reached. Held. But the child's order was forgotten in class in my test; the worker's was kept. Small.
- Supper with a jealous partner: 60 suppers told the same way later. Held.
- Shopping for somebody already at home: says so, and nothing follows. Held.
- The card at the cot: mended for somebody without work. Still untrue: with a childminder arranged it says "one of them stays at home, and they take turns" if nobody answers, and the childminder goes on coming; and it promises "Half pay for five days" when the five are used up. Small.

**What the mends may have broken.** 40 families again: nobody left, nobody fetched, never more than 8 minutes alone but once 46. Orders passed by Tab: 4 of 591 never begun, before 0 of 638. I did not find out why.

**Were tests made softer?** Only in one way: `StopOnAHousematesCardStopsThem` now calls `Consent.Stop`. That is what the button does, so it is fair, but no test would notice if the button went back to the plain call. `WhoIsTakenOnInTheNightIsUpForWork` looks only at the night of being taken on, and so does not see the oversleeping above. My other tests are as they were at 3ebb2f0b.

**Not checked:** Stop on an order still running, in the window; the queue strip's x in the window; frames and speed; anything else that came in from next; merging with what next has become since 93a1358f.
