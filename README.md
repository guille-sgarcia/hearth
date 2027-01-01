FIX FIRST

Second look at the club: swarm/club-2 at 94a7831c139a2fdaf3a6666c3c26c954c1d520a7, against swarm/next 47e10992, against the first look (55efa6a9), and merged with the present swarm/next 2188ef71. MacBook Air M4.

Two of the conditions set for this look are not met. Both are small. Everything else I would merge: the building reads from the street, the lounge is furnished, the crowd trains, speed is inside the limit on Medium and right at it on Low. With these two mended and a test for each, a third full look is not needed.

## Blocks

**1. The refund makes the lounge and the shower free. Seen.**
At full and low autonomy (full is what a player starts with) somebody pays 3 marks, sits, plays draughts, dances, drinks water or showers, leaves without training, and gets the 3 marks back: 100, inside 97, outside 100. It works again each time. A snack or drink itself stays paid. At autonomy off it does not happen (100, 97, 97).
No money can be gained: one payment, one refund.
Why: whoever acts for themselves is given a goal of sets on entering, and the refund asks only "goal set, no set done, no drink after a set".
Residents on their own do this hardly ever (1 refund in 24 towns of 14 days).
Where: `game/core/Sim/Town/Club.cs`, `Left`: the line `visit is { Done: 0, Goal: > 0, Paid: true, Drank: false }`. Give it back only when nothing there was used.

**2. Somebody expecting still runs and lifts weights at home. Seen.**
In the club it is right: only a walk, the bike, yoga, a stretch (and the plain "Exercise" on the mat), by order and alone (24 towns, 5 days, six people each: nothing else). But the treadmill and weights this branch adds to the build shelf know nothing of it: the order is taken, and people do it by themselves. With everybody expecting and both machines in each home: 165 runs and 146 times lifting weights in 8 towns and 7 days.
Where: `Club.WhyNot` returns at once for a piece that is not the club's; `Work/Crafts.cs`, `Offer`, proposes `tread-run` and `press` without asking.

## Does not block

**3. Plates are only half put down. Seen in the simulation.**
An empty plate goes at the counter for whoever comes in to train or to the evening. Not put down:
- a plate with food still on it: it goes along to the shower, the punch bag and the weights (177 minutes of showers with food in hand in 30 towns of 14 days). One guest in picture 3 holds theirs for about twenty minutes;
- an empty plate of somebody who walks in only to talk to someone.
Together 388 times in those 30 towns, about once a day in each.
Where: `Club.PutDown` takes only `dish`, and is called only from `Enter` and the evening.

**4. Clothes: mended, with two edges. Seen.**
- Left standing out of doors at autonomy off, a person is still in training things 20 hours later, and now also after using something there (the bench on the Green). They change only at home or at the lockers. Once home they change at once. I can live with it: "Change back" is there, and it is the player who left them outside.
- A save from 55efa6a9 made in training things has no note of what was worn: with a chosen outfit they stay in them until bed, at autonomy off longer. That version was never given to anybody, so it does not matter.

**5. Under twelve on the club evening.** They cannot use anything, but children of eight and ten still come in on Thursdays and stand about. If "eleven may not" means the door too, the evening has to ask as well.

**6. The draughts table still has chess men on it.**

## The seven points

| | Result |
| --- | --- |
| 1. Clothes | Whenever they changed, the very same outfit came back (30 ways tried: autonomy off, low and full; chosen or not; walk home, shower, lockers, closing time, the Green), or night things when they went straight to bed. A choice keeps its lock to the minute, and loses it only at bed, as anywhere. 8 saves made in training things went on exactly as without. In towns left to themselves: 0.7 minutes a visit outside in training things (17 before), one case over 90 minutes, none on shift |
| 2. Exercise on the mats | Trains (+3.3) and counts a set, on all three |
| 3. A crowd of nine or ten | All nine who came in trained and reached their goal, in all 16 tries (3 or 4 before). Two of them change, the rest train in what they have on. Where ten were sent, one stayed out. Refund: see fault 1 |
| 4. No money | Joining, drink and snack are grey, and the price shows on pointing at them ("A week at the Bellows costs 10 marks"). Right for every purse from 0 to 13. If the money goes while they walk, nothing is charged |
| 5. Twelve | 12.0 may, 11.9 may not |
| 6. Pregnancy | Right in the club, not at home: fault 2 |
| 7. Tree and mirror | Name and door read from the usual camera by day, at night and in rain, and from further off. Only from the west the tree is in front. No way blocked; cars pass; old saves open, also with somebody where the tree, the cooler, a stool, an armchair or the planter now stands. The mirror now reads as a mirror, by day and at night |

## New things

- **Water cooler:** good. Same shape, colours and bottle from 2 to 34 metres, by day and night; no jump that I could see in stills.
- **Club evening:** looks like a party now. Up to eight inside, two at the draughts table, others on the sofas and at the counter; nobody stood in the players' way, nobody on top of another, all out by 21:54 (8 towns). Left to themselves two to seven come.
- **The lounge:** rugs, armchairs, stools, board, plants, pictures, bunting. No longer bare. The gym floor is still a little empty.

## With the present swarm/next

Merges without conflict. Club, way-out and flora tests: 60 of 60. My own checks give the same results. 24 towns of 14 days: nobody stuck, 11.8 visits a town. In the running game a player crossed the road and walked to the club's lounge; the cars kept to the road.

## Speed

2940x1722, full resolution held, vsync off, the builds in turn with the order turned each round: four rounds on Medium, eight on Low (base in the first four). Median frame in ms; the percentage is the median of the rounds. "Over base" is against 47e10992, which has only grass there.

| | Medium, 55efa6a9 | new | change | over base | Low, 55efa6a9 | new | change | over base |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Street, noon | 50.1 | 50.7 | +0.1 % | -1.3 % | 53.4 | 53.3 | -0.3 % | -0.2 % |
| Lane at night | 49.2 | 49.1 | +0.0 % | +0.5 % | 50.4 | 52.7 | +2.0 % | +2.5 % |
| In front, noon | 54.6 | 56.1 | +1.9 % | +8.3 % | 56.9 | 59.4 | +2.8 % | +11.2 % |
| In front, evening | 51.5 | 52.3 | +1.1 % | +8.7 % | 53.4 | 55.3 | +2.2 % | +9.4 % |
| Inside, noon | 54.7 | 54.9 | +0.6 % | +12.1 % | 55.1 | 58.7 | +2.9 % | +16.8 % |
| Inside, evening | 51.1 | 50.4 | +0.9 % | +11.3 % | 52.1 | 55.0 | +4.0 % | +13.7 % |

- **Medium:** inside the 3 % at every stop, with all the new furniture; draw calls in the open club fell by 11 %.
- **Low:** at the limit, not shown to be over it. Inside in the evening reads +4.0 % over eight rounds, the other stops under 3 %. Two of the eight rounds were disturbed (new slower by 30 to 40 % even in the unchanged street). The first four rounds alone give +3.3 to +4.4 % at the club, the four fresh ones +1.9 to +2.9 %. Measured against the unchanged street of the same round, inside in the evening is +2.9 %. This Mac has no fan and scatters by several per cent, so I do not call it a fault; one run on the slow laptop would settle it.
- The new branch also carries the newer swarm/next (lamps after dark among others), so not all of a difference is the club's.
- At full resolution the graphics alone fill 50 ms here, so this weighs the drawing and hides the processor. Processor time for drawing did not rise clearly either.
- The slowest frames in front in the evening on Medium were longer than before in all four rounds (99th in a hundred: 60 to 76 ms). With 250 frames a stop that is two or three frames; worth an eye, not a fault.

## Not checked

- Windows and an old PC. The full suite here (GitHub run 53102733855 is green).
- The cooler in motion, a played pregnancy on screen, and how a plate looks in the shower: known from the simulation only.
- People on the road and cabs, as asked.

Pictures: second-1 front (last one: merged), second-2 inside and mirror, second-3 club evening, second-4 grey offers and the mat (last one: merged), second-5 cooler from 2 to 34 m and at night. The first look is in first-look.md.
