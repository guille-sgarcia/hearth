MERGE, for exactly 2ff028b4b01a1d3ef01b1cdfeac8218853e879e6

Second look at the actions branch, against swarm/next 2188ef71. Exported Mac builds of both, Apple M4. "Seen" is on film or measured; "inferred" is read in the code. The three faults that blocked 105e36a3 are mended. One new small fault, which does not block: a flicker of one picture as clothes change.

## Point by point

| | Point | Verdict |
|---|---|---|
| 1 | The turn after a wash is always finished | Held |
| 2 | Folding door, nobody through the glass, nobody askew | Held |
| 3 | Nobody drops through the toilet; bed and bath | Held |
| 4 | The hand opens the fridge | Held in Ash House; the other homes' fridges have no door to open |
| 5 | No chore in a towel, nobody out of the house in one | Held |
| 6 | Water only with the door shut | Held |
| 7 | Towel, clothes, towel in the Birch film | The cut of the film. But there is a real flicker, see below |
| 8 | Bright slabs, a blink as a house is redrawn | Not seen in play, on either build |
| 9 | Eating before an evening out | Held, with up to 15 minutes' lateness |
| 10 | The lost memory | Old saves held; the mend itself not met in my runs |
| 11 | Low, people close up | Settled: -0.2 % |
| 12 | The job "Every act at home" fails when it should | Held |

## The one new fault: a flicker as the clothes change. Seen. Does not block

Pictures: 21-flicker-at-the-change.jpg.

- When somebody changes away from the spot where the other figure was last shown, they are drawn in the wrong place, or not at all, for one picture. In Cedar two metres back; at the front door of Birch gone; beside the bed (bathing clothes to night clothes) gone. Three of four such changes that I filmed picture by picture. On the mat by the shower there is nothing to see.
- Again: `given use jonah raised-cedar-house/home-16-room-bathroom-shower-stall wash-up`, send him out as soon as he is done, and film with `strip x jonah n=128 ms=16`.
- Likely cause (inferred): the project has `physics_interpolation=true`, and the hidden figure is moved and shown in the same frame (`PeopleView.Costumes.cs:168-181`, `Change`). The engine then draws it on the way from its old place. Nothing in the game calls `ResetPhysicsInterpolation()`; calling it on the figure after `Appear()` should settle it.
- `next` has no such costumes. One change into night clothes filmed there showed no gap in 110 pictures.
- A player can see it after a wash whenever somebody is sent on at once. Worth doing soon.

## Notes to the points

**1.** Sent off at five moments of drying and turning, after a bath, at the fastest speed, and after saving and loading in the middle of a shower: forwards every time.

**2.** All five homes filmed, Maple from two sides, a man, a woman and a child (covered throughout). In through the opening, shut for the wash. Also a stall at 45 degrees in the yard and one the player put in the kitchen: both right. (At 45 degrees some round garden piece stood in the same spot; I chose the spot, so I do not count it.)

**3.** Toilet (two homes), bath to its end, bath broken off, nap to its end, sleep broken off, at 90 to 170 ms a picture: no body sinks, no jump.

**4.** In Ash House hand and door go together. The fridges of the other six homes are one piece (`fridge-plain`, `-good`, `-fine`, `kitchen/fridge`): people mime the door, and hand and head go into the shut one, in Maple most of all. It was so before; not for this merge. At the faster speeds they stand before the shut fridge for a moment and then have a plate. That looks hurried, not wrong.

**5.** Basin after a shower: dressed before the hands are at the tap. Three walks from shower to street (Birch, Cedar, Ash): dressed before the threshold each time. How it looks: in Ash and Cedar fine, somewhere in the living room. In Birch she crosses the whole room past a housemate and is still in the towel on the doormat with the front door already open, and then the clothes are simply on. It is the one place that looks odd. Better: dress before leaving the bathroom when the way leads out of the house.

**6.** A bystander at the door and one who waits his turn both step aside, in Ash and at the Birch stall; no water before the door is shut. Two people still brush through each other for a moment there, as you accepted.

**7.** The maker's film begins while he still wears the towel of the shower before. He dresses as the new visit begins, and then takes a towel for it. After a wait the same film begins in clothes.

**8.** Looked at picture by picture for anything that is there, or gone, in one picture only: four houses as the camera jumps to them, a load, leaving Build with and without a new bed (both builds), and a shower and a fridge redrawn under somebody's eyes (this branch). None. What the first pictures of a film show is the near wall still sinking as the camera arrives; `next` does the same. In play a house is redrawn only after Build, when somebody moves or is given a bed or a cot, and after a load (read in the code).

**9.** A wedding at six, both partners at home at hunger 15, 25, 34 and 39, called at ten moments from 16:25 to 17:55.
- All 40 were married. With `next` they come hungry (10 to 34 for most); now they come fed (42 to 73) whenever there is time.
- The price: called at 17:05 or 17:15 they come 5 or 15 minutes after the start, where `next` has them there early. "Five minutes to spare" is less than a meal takes (about 20). If you want nobody late, that number should be 20.
- 42 seeds, a fortnight each: 3948 shifts on both, late ones 379 against 381. Nobody starves on either (my count: hunger at nought).
- School ends at 14:30 and the rule begins at 16:00, so they cannot meet (read in the code).
- An order of the player goes first, before the meal and in the middle of the way to it.

**10.** Three saves of `next` after a fortnight: every memory in the file is there after loading (265, 265, 267), and three more days go by. Nobody made up in my 42 fortnights on this branch, so the mended line itself never ran; it only adds a cause that is still at hand. A memory an old save has already lost stays lost.

**11.** Six pairs, twice the scale: -0.2 % (pairs +25.5 -21.5 -0.3 0.0 -0.6 +1.6 %). The first two are noise of a shared machine. With the tower's -0.3 % it is settled.

**12.** I put two old faults back on a branch of my own. The job failed for the right reasons: hips 0.12 m over the floor at the toilet, 2.6 s back to front after the shower, "left turned by a turn on the spot never finished". On 2ff028b4 itself: 29 of 29 things done, nothing wrong. It looks at where the body is, not at the picture, so it cannot see the flicker above.

**Memory.** How it is measured: after each act two full collections, then the process's size, managed heap, objects and resources. That is a fair way to find what is kept for good. Its limits: no screen and no card, so video memory reads 0; one person; the process's size moves by 100 MB either way by itself. In the green run objects go from 18310 to 18472 and resources from 2464 to 2544 over 29 acts, which fits things read once and kept. I did not find the log of the 58 acts, so the 1.81 to 1.84 GB is the maker's word.

## Simulation besides

- 129 saves made while one waits for the bathroom and another is in it: 0 go on differently.
- Seen in passing: with Mira in the bath or shower, Jonah (not played) put the toilet on his list, then ate and walked down the lane, and came back to it over an hour later. The played person waits at the door and goes in after a quarter of an hour. Not a fault of this merge, but a comic sight.

## Not checked

- How often the flicker comes on a slower card, and whether the one line mends it.
- Evenings in the fortnights by themselves: my count of them did not work, so lateness to an evening comes from the 40 set-up cases only.
- Windows, High, the debug build, and everything outside the list.
