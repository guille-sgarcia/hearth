FIX FIRST

Review of swarm/club at 55efa6a9d611561877d5dde845723acb05ff8c0a against swarm/next 141793cc. MacBook Air M4.

Two faults block. Both are small. The rest of the club holds: nobody was stuck, doubled or uncovered, saves are sound, and the street stays inside the speed limit.

## Faults, worst first

**1. BLOCKS. People stay in training things after the club; sometimes until bed. Seen.**
Nothing changes anybody back. The shower marks the visit as washed, but the clothes only change at the *next* use of some piece, a shift, or bed.

- **Player who has picked an outfit in the last 24 hours:** "Get changed" overrides the choice, then the choice's own lock refuses to change them back. At full autonomy they wore training things for 395 and 431 more minutes, until bed, with and without a shower.
- **Player at autonomy off:** still in them 23 hours later when given nothing to use. Put out at closing time, still in them at 07:50.
- **Everybody else:** walks home in them. Residents average about 18 minutes per visit. Nine times in 24 towns of 14 days it was over 90 minutes.
- "Everyone changes back and goes home" (CLUB.md) is therefore not so. Picture 4: 21:27 in the changing room, 21:52 outside, 22:13 on the lane, same clothes.

Again: pick an everyday outfit by hand, go to the club, Get changed, ride the bike, shower, leave.
Where: `game/core/Sim/Town/Club.cs:540` (change, past the lock), `:556` (shower, no change back), `:606` (`SeeOut`), `:630` (`Left`); the lock is `game/core/Sim/Dress.cs:33`.

**2. BLOCKS. "Exercise" on the club's mats does nothing. Seen.**
It is the first offer on all three mats. It takes 16 minutes and the 3 marks, and gives no fitness, no "Good and stretched" and no set done. The same offer on a mat at home teaches 3 points. Yoga and Stretch beside it should count, as they are in the table.
Again: play anyone, click a club mat, Exercise; fitness stays where it was (+0.00 on each mat).
Where: `game/core/Sim/Work/Crafts.cs:126` returns for club pieces before `case EXERCISE` at `:187`, and "Exercise" is not a row of `Workouts.ALL`. The test `EveryPieceCanBeUsedAndTrainingTiresAndTeaches` skips it (`if (set == null) continue`).

**3. Does not block. When many come at once, most pay and never train. Seen, in a forced crowd.**
Nine sent in together: 4 trained at normal speed and 3 at full speed. The others waited 12 minutes for one of two lockers, gave up and had paid, while machines stood free. The ten-minute patience is meant for machines but is used up at the lockers. In ordinary weeks there are rarely more than three people, so it will seldom show.
Where: `Club.cs:412` and `:420-424`.

**4. Does not block. The street tree stands in front of the door and the sign. Seen.**
From the usual camera the sign cannot be read and the door is half hidden, by day and night (picture 1). From the other side one reads "THE BELL". A newcomer will not know what the building is.

**5. Does not block. Joining with 3 to 9 marks fails without a word. Seen.**
The person walks to the desk, goes through the motions, pays nothing and is no member. No message. Reading the code, a drink or snack that cannot be paid for is just as silent.
Where: `Club.cs:166` only asks for the day price; `:216`.

**6. Does not block. "For those of twelve and up" turns twelve-year-olds away. Seen.**
A child is anyone under 13 (`Life/Moods.cs:14`); the line is `Club.cs:170`.

**7. Does not block. Smaller things.**
- The "draughts table" holds a chess board with chess men. Seen.
- The lamps burn all night after closing. Seen at 22:30.
- From an hour after closing nobody is put out (`Club.cs:601`). Inferred: somebody who walks in at 23:00 may stand there.
- The minder wears the look of one of the passers-by (`TownLife.cs`, `looks[1]`), so a double can walk past. Inferred.
- When the building is cut open the sign's board hangs in the air for under a second while the wall sinks (picture 5). Once it has settled, wall, door, sign and wall lamps are all gone, as claimed. Seen.
- swarm/actions conflicts with this branch in `HomeCopies.cs` and `PeopleView.cs`. Check the towel and the changing back together after that merge.

## Who may do what

| | |
| --- | --- |
| Under 13 | Refused at every piece, the lockers and the shower. They may come in on the free Thursday evening, and did; none trained, changed or showered (8 towns, 14 days, two children each) |
| 13 and up | Everything |
| 70 and 88 | Everything, as anyone else; no difference on the bench press |
| Pregnant | Everything, bench press and punch bag too; nobody says a word. I would leave those two out |
| Ill | The game has no illness |
| No money | Refused below 3 marks, with the reason |

Nobody is ever undressed: people shower in what they have on. With the plain poses this looks odd (jeans, jumper and boots under the water) but does no harm.

## A player's visit

Every piece works from start to end at autonomy off, low and full. One person to a machine held: the second is told "Jonah is using the exercise bike". At closing time everybody leaves from every piece and from the shower. At the fastest speed a person led by hand is still walking to the door at 21:50, but gets out. In one week played at each level of autonomy the player's person never went by themselves (seed 31).

## Does it do anything for the town?

24 towns (seeds 1 to 12 and 31 to 42), 14 days, nine people each, same seeds with and without.

| | Base | Club | Error of the difference |
| --- | --- | --- | --- |
| Visits to the club | - | 17.0 (7 to 32) | 1.2 |
| Visits to the Green | 123.1 | 126.5 (+2.7 %) | 4.2 |
| Minutes on the Green | 5227 | 5434 | 212 |
| Shifts worked / late / missed | 94 / 10.6 / 0 | 94 / 10.5 / 0 | 0.3 (late) |
| Minutes slept | 64466 | 64280 | 160 |
| Meals | 377.6 | 364.4 | 1.9 |
| Minutes very hungry, all nine | 81 | 154 | 49 |
| Mean fun | 66.4 | 66.2 | 0.3 |
| Mean company | 79.6 | 79.4 | 0.5 |
| Mood | 10.7 | 10.5 | 0.2 |
| Mean friendship | 31.9 | 32.6 | 0.6 |
| Fitness, all nine | 127.5 | 150.4 | 3.4 |
| Money earned | 997 | 1001 | 11 |

- **The Green:** the claim holds; it loses nobody.
- **Work, sleep, money:** unchanged.
- **Social life:** no gain I can measure in friendship, company, fun or mood. A visit itself is pleasant (a set gives 21 to 32 fun).
- **Do people gather?** Seldom. Somebody is in for 5 % of the day and night; two or more for about 2 %. Nearly all of it is 16:00 to 21:00. Thursday brings 36 % of the time, Tuesday 27 %, Wednesday none. A player who drops in will mostly find it empty. As a *social* club this is the weak side. Fewer, fuller evenings would help more than more visits.
- **Hunger:** hungry minutes went up, within chance (1.5 errors). Worth watching.
- **Training strength:** about right. Six sets a day for a week gave 55.7 points (level 2) and cost 70 energy a day. A normal set gives 1.5 to 2.6 points and the daily limit holds.

## Saves

- Saved and loaded in the middle of seven uses (running, press, shower, lockers, draughts, yoga, sofa) at three moments each: 21 of 21 went on exactly as without.
- Three towns for a week, saved up to 13 times with somebody in the club: identical to unbroken. Same seed twice: identical.
- 13 saves from the base, four of them with somebody standing where the club now is: all open, nobody in a wall, 2 to 7 visits in the week after, nobody stuck.

## The look (1920x1080, Medium)

**Good:** the machines. Treadmill, bike, bench, dumbbell rack, punch bag and lockers have the detail of The Sims 4, some more. Sizes fit the people; nobody sinks or hovers on the machines. The evening light inside is warm, the building sits well on the lane, and one sees in through the windows.

**Bare or cheap:**
- **The lounge.** A large empty orange floor with a sofa, one small table, a record player and two counters along the edges. No rug, plants, pictures, lamps or bar stools.
- **Walls.** Nothing on them anywhere but the mirror.
- **The mirror.** Reads as a milky whiteboard with light spots; no person in it.
- **The sofa.** Two identical single seats with a seam between, each with the same cushion and throw.
- **The punch bag.** Hangs from a plate in mid-air when the building is open.
- **The middle of the gym.** Empty.
- **Poses.** As agreed not judged, but until the clips come people stand beside the bike and bag waving their arms.

**I would add:** a rug and a second seating group, two or three stools at the counter, hanging lamps, a notice board and framed photographs, two big plants, a wall clock, a water fountain and towel shelf in the gym, a bracket for the bag, a darker mirror with a faked reflection. And move the tree or the door by two metres.

## The code

No resource is loaded on a thread of its own in the diff. What is kept per person is one small entry and is cleaned on load. Each sim minute looks at visitors only, and at everybody for the hour after closing. Each frame the view walks the batches it walked already; the rooms change only when the camera crosses a limit. Nothing there grows badly.
Sim step: median 43.5 to 44.9 microseconds; mean 79 to 88.

## Speed

Base first then club, order turned each pair, four pairs, vsync off, debug build.
At 1920x1080 this Mac sits at its 120 Hz limit (8.3 ms) at nearly every stop, so those pairs say little. I ran them again in a window of 2940x1722, where it does not. Median frame, ms:

| | Medium base | club | | Low base | club | |
| --- | --- | --- | --- | --- | --- | --- |
| Street, noon | 15.14 | 14.80 | -0.7 % | 9.18 | 9.29 | +1.5 % |
| Lane at night | 16.23 | 16.13 | +0.4 % | 12.28 | 12.35 | -1.2 % |
| In front, noon | 15.76 | 16.57 | +7.3 % | 11.22 | 11.34 | +3.3 % |
| In front, evening | 16.83 | 18.21 | +10.7 % | 12.68 | 13.50 | +11.1 % |
| Inside, evening | 14.24 | 16.23 | +15.3 % | 11.79 | 13.60 | +19.2 % |

(The percentage is the median of the four pairs.) The street is inside 3 %. Single pairs scatter by up to 7 %, so the maker's +1.3 and +1.5 % can be neither confirmed nor denied here. In front and inside, the base has only grass, so that is the price of a building.

**Entering:** the first time the camera comes to this spot one frame takes 53, 78 and 107 ms with the club, and 42, 90 and 95 ms on the base's bare grass. Coming back: under 30 ms. So it is long, but not new. (Two further runs were disturbed by other work on the machine and are left out.)

## Not checked

- The full suite was not run here; GitHub run 53064052083 is green at this commit.
- Windows, and any old PC. This Mac gives no separate graphics time.
- The week was played through the simulation and by script, not with the mouse; I did not try every menu.
- Film and pictures at Low. The home machines on the build shelf. Sound.

Pictures: 1 outside, 2 inside, 3 people on the machines, 4 clothes on the way home (and the desk)., 5 the sign in mid-air as the wall goes down.
