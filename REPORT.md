FIX FIRST

Review of `swarm/road` f488efa9 against `swarm/next` 6fd30b9e. The cars themselves are right: on the road, apart from each other, on time. One fault blocks, and its mend is a few lines: whoever gets out of a cab for a chat is thrown into another car. Tests that show each fault: branch `review/road-f488efa9`, `game/tests/Sim/RoadReviewTests.cs` (11 of 16 fail on purpose; do not merge that file before the mends).

## Faults, worst first

**1. BLOCKS. Out for a chat, then thrown into a car up to 24 m away.** Seen.
A rider is asked to chat, or the played person clicks somebody from the cab and picks Chat, and has to walk a few steps for it. They stand on the pavement or in a garden or house, and in the next step they sit in a cab on the driving line.
- See it: `WhoGotOutForAChatIsNotThrownIntoAnotherCar` (3.5 m after 2.9 s), `ARideBrokenOffForAChatDoesNotStartAgainInTheMiddleOfTheRoad`. In play with orders during rides: 276 throws of more than 3.2 m in 3360 orders, the longest 24.1 m; about two in five chat orders. Without any order from me: at least 3 in 32 storm runs (4.2, 11.9 and 14.7 m). In 7594 rides of ordinary days: none.
- Why: `StepOut` clears `Along` (`Road/Actions.Rides.cs:236`), the ride stays put by, and `Drive` (`:114-118`) takes it for a ride out of an old save and calls `JoinRoad`, which puts the person there without looking how far it is. The branch "they need another car" (`:121-128`) cannot be reached any more.
- Before: no throw, but the person slid off in a straight line through everything. So this is another fault in the same place, not a worse one in every respect.
- Small mend (read, not built): in `Drive`, for `Along == null`, `Commit` and `Depart` as in `:124-127`, and leave `JoinRoad` to `JoinRoads` on load. To tell a ride left by the new code from an old one, use `Speed != null`, not the number of waypoints. `JoinRoads` needs the same test.

**2. Should go with it, one condition. Everybody behind a played person's car crawls.** Seen.
At paces 2 and 3 the ride home of somebody you Tab to while they ride goes in real time, 3 or 6 times slower than the residents. Cars now keep behind, so the others crawl too: 177 game minutes instead of 40 (`NobodyIsHeldUpForHoursBehindThePlayedPersonsCar`). In the same 8 seeds with orders, 27 rides of people who were never played took over 90 minutes; before: 0. Only after a Tab in the evening at a fast pace. `Simulate.cs:143-145`: treat every ride like a trip to work.

**3. Does not block. A walker still goes through a moving car, at the normal pace too.** Seen.
12 touches in 3765 rides at normal pace, 7 of them with the walker's middle in the car or nearly so; 7 and 2 at the fastest. Before: 177 touches at the normal pace (133 as deep), 204 at the fastest (157). The maker names only about 0.1 m at the fastest pace.
- See it: seed 101 (bare lane), day 10 18:25; seed 116, day 13 16:30; seed 122, day 13 16:32.
- Why (read, fits the traces): `StepFree` (`Actions.Progress.cs:44`) lets a step through if it leads away from the car's middle. Beside the bonnet, a step forward and into the car does.

**4. Does not block. Two cars that turn round opposite each other stand for 20 s, then one passenger has to walk.** Seen in a test.
`TwoWhoTurnRoundOppositeEachOtherDoNotWaitForEachOther`: fails at -3.6, -2, 0 and 2 m apart, passes at 3 and 5. Each half circle touches the other standing car. 20 s are 30 game minutes. Never happened in ordinary days; possible when many ride at once.

**5. Does not block. A car is made on top of another.** Seen in a test.
With five cars standing at one kerb the sixth is put into the first and both stand 20 s (`ACarIsNeverMadeWhereAnotherStands`). `Board` (`Actions.Rides.cs:253-261`) keeps its first place when all are taken. Never in ordinary days.

**6. Does not block. People chatting in the road hold a car up to 20 s.** Seen once in 7594 rides.
Seed 112, fastest pace, day 10 18:26-18:56: Nia and Hugo talk in the lane, Ren's car waits behind them, then Ren has to walk. `MakeWay` does not ask people aside who are talking.

**7. Does not block. Hugo now comes to work on the dot, or up to 1.8 minutes after it.** Seen.
After opening: 132 of 216 days at the fastest pace, 105 of 216 at the normal; before: 0. However early he leaves (70 to 90 minutes), he is there between 0.0 and -0.5 minutes. `Workday.LastStop` (`Work/Workday.cs:69-72`) does not count the walk on the pavement to the last door. The game calls only more than 6 minutes late.

**8. Does not block. Saves.**
- An old ride less than about 3 m before its door drives past, turns and comes back (6.6 s more). Seen in `AnOldRideNearItsDoorGoesOnToTheDoor`.
- `Along` = NaN in an edited or damaged save puts the person nowhere. Seen in `AWrongNumberInASaveDoesNotReachThePerson`.

**9. Small things in the picture.** A new cab stands across the kerb and swings round for about half a second (known, mended on objects-street; seen in the track of the day film). Read only: with the larger cars of objects-street the bumper comes about 5 cm over the kerb in a turn, and mirrors overlap by about 5 cm in passing a standing car. `Road.HALF_WIDTH` and `HALF_LENGTH` should follow the models.

## Does the loosened limit hide something?

No. Days 2-14, 24 seeds, 2040 arrivals per side and pace. Day 1 is left out: the game starts at 09:00 and all are late on both sides.

| | base, normal | road, normal | base, fastest | road, fastest |
|---|---|---|---|---|
| more than 6 min late | 6 | 1 | 30 | 5 |
| more than 15 min late | 6 | 0 | 2 | 1 |
| worst | 132 min | 8.6 min | 25 min | 17.9 min |
| any time after opening | 12 | 118 | 94 | 168 |
| missed work | 0 | 0 | 0 | 0 |

Late by more than 6 minutes on the road side: normal pace Mira (the played one) once; fastest Jonah three times (17.9, 10.7, 8.9), Mira twice (13.4, 8.4). The last row is Hugo, fault 7. The new limit allows any one person; better to allow the played one only.

## Numbers

Ordinary days, seeds 101-124, 14 days, both paces, both sides (96 runs, all ended with 0):

| | base, normal | road, normal | base, fastest | road, fastest |
|---|---|---|---|---|
| rides | 3751 | 3765 | 3762 | 3829 |
| riding time off the road | 13.8 % | 0 | 14.5 % | 0 |
| cars in each other | 198 | 0 | 403 | 0 |
| ride, mean / longest (min) | 27.5 / 48 | 29.5 / 51 | 29.1 / 47 | 29.5 / 63 |
| whole trip by car (min) | 67.5 | 65.8 | 69.5 | 65.9 |
| rides that stood 5 s / 15 s | 0 / 0 | 2 / 0 | 0 / 0 | 19 / 1 |

No ride without an end, no rider lost, appointments all kept in time, up to 8 cars at once. People still stand in the road for a long time to talk, as before.

Storms, everybody sent at once, up to 9 cars, 32 runs per side: 3268 of 3271 had arrived when my limit of 240 s per round ended (base 3264 of 3267; the last 3 were still on the way on each side). Cars in each other 3 times for a moment (base 2629). 65 of 3780 rides stood 15 s or more (base 0). That is the price of cars that wait for each other.

Odd states, 3360 orders during rides (stop, Tab, walk, use, chat, household switched, house moved, death, save and open): nothing stuck, nobody lost, apart from faults 1 and 2. My watcher also counted 30 meetings of cars there. Most of them are a walker who counts as a car for one step before fault 1 throws them, not two cars driving into each other.

Saves: 8 seeds, 3 days, saved and opened again at 1183 moments (getting in, riding, getting out): the world at the end is the same to the last number as without saving, and the same twice in a row. 48 saves made in mid-ride by the old version and 48 by the new one (210 riders), opened in the new version: nobody off the road or in another car, all there within 46 minutes. The old fixture too.

Timing. All runs below were on mains and on the power plan "Agent host", written down before and after each run. An earlier set of the same size had no plan written down; I give it only where it says something.

Speed of a step (8 runs in turn, base road road base twice, 46080 steps each):

| | base | road | |
|---|---|---|---|
| median | 83.9 us | 81.2 us | -3.3 % |
| median with two or more cars | 109.3 us | 71.2 us | -34.8 % |
| p99 | 1.41 ms | 1.40 ms | -0.7 % |
| longest | 55-66 ms | 58-70 ms | on both sides |

Frames, street with three cabs, Medium, 1280x720, no vsync, four pairs (base road road base, twice), three parts of 2500 frames in each run:

| part | base median | road median | | base p99 | road p99 | graphics time, base / road | over 30 ms, base / road | earlier set |
|---|---|---|---|---|---|---|---|---|
| a | 3.96 ms | 4.20 ms | +6.1 % | 10.7 | 11.0 | 2.98 / 2.96 | 4 / 10 | +4.9 % |
| b | 4.29 ms | 4.41 ms | +2.8 % | 7.1 | 7.2 | 4.00 / 4.16 | 0 / 0 | +6.3 % |
| c | 4.78 ms | 4.84 ms | +1.2 % | 7.6 | 7.3 | 4.65 / 4.75 | 1 / 1 | +0.9 % |

- Steps keep the limit of 3 %.
- Frames: part c, where the graphics time is level, keeps it. Part a does not: about 0.2 ms more per frame in both sets, though single pairs go either way (road slower in 5 of 8). Part a is the one where the processor, not the graphics card, sets the pace. I do not know the cause; the cars also stand in other places on the two sides, so the picture is not the same. So the 3 % are not proved kept there. It does not block, at 4 ms a frame.
- Frames over 30 ms come on both sides: 5 of 30000 on base, 11 on road; longest 67.5 and 71.7 ms. "No hitch over 30 ms" is not met by either.

sha256, built by me the same way for both sides:
- road `Hearth.dll` 34ccc003846825b8faa228582e85a8e36e8f856adc7ab58099fba36c61220e09, `Hearth.Core.dll` 8a6d58db148459b11142bf80c42b4dfba5731b938419711e791a1c7553d53121
- base `Hearth.dll` 150886b9b69dcdb94ae717aaab3991e0de6bf6d392393b80b27f24b5b45fc60b, `Hearth.Core.dll` 496bb858b1cd24abae6db4985258aba4ff6ab7e106a2d7eff6af8110573c51d3
- frames and films ran with the same `Hearth.Core.dll` files and a `Hearth.dll` that has one more script step for filming and timing.

CI run 53035962621 is green for this commit, at the second attempt.

## The films

Four whole rides, two by day and two in the evening, each once near and once from play height (`pictures/`). People walk to the kerb, the cab is there when they get in, it turns round on the asphalt, keeps right, pulls in at the kerb, and they get out on the pavement and walk to the door. Nothing wrong seen except the half second in fault 9. The cab appears and vanishes; it does not come or drive off (as before).

## Would the new tests fail without the mend?

Yes. All 8 seeds of `CabRideTests` fail against the old core. I broke the new code in 12 ways; the tests catch 8. Not caught:
- a car looking for another place at the kerb
- people on foot planning their way round standing cars
- people on foot keeping out of cars
- a car asking somebody to step aside

Also not covered: a chat or another order during a ride, the played person's pace, two cars turning opposite each other, a full kerb.

## Police cars (part 3)

`DriveTo` and `TakeAway` are good names for the border, but not as a `ride` of today. Read, not run:
- A `ride` pushes the officer's `shift` aside; the lane then drops the shift, and with it the `PoliceOrder` and the pay.
- A ride knows only home and work as its aim.
- A prisoner set at the car's place is a body in its way: the car brakes for its own passenger.
- `Jail.Minute` sends the prisoner off on foot during the drive.
- As the two branches stand, police cars drive along z = -4.2 both ways, through where cabs stand, and no cab sees them as a car.

Cheapest cut that holds: keep the officer's `shift` and let it carry the drive (route, `Along`, `Speed`), read by `RideOf` and `RouteOf`, with the stepping shared; a "rides with" mark on the prisoner; an "escorted by" mark on the custody that `Jail.Minute` respects. A saved list of cars in the world is only needed once a car is to stand empty.

## Not checked
- A child as rider, an arrest in mid-ride (by reading it ends well: on the pavement), building at the kerb, a market or happening on the street. Rain came only as the days brought it; snow was not looked for.
- "Steered by hand": the game has no steering by keys at present, so Tab and clicked orders only.
- Three cabs meeting on film. Fault 1 on film.
- Merged with swarm/crime or swarm/objects-street: the texts merge cleanly, nothing was run.

All runs that did not end with 0 are explained: the tests above, my own batch limit of 10 minutes once (run again in parts), and the game's exit 86 ("way out cut short") after every script, on both sides.
