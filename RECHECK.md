MERGE

Second look at `swarm/road` 94ca2fd0, merged with `swarm/next` 47e10992 (no conflict). Everything below ran on that merged tree, on GitHub; "before" is 47e10992 without the road. Nothing found blocks. The blocking fault of the first look (thrown into another car after a chat) is gone, and so are its others, apart from the remainders named below.

Run by hand with `godot.yml` on `review/road-94ca2fd0` (full suite and Godot project: green) (run 53096787818). My measurements ran on temporary `review/` branches, removed since, which ended red on purpose because only then is their output shown; what they ran is in `recheck/`, the runs are in `recheck/runs.txt`.

## Faults, worst first. None blocks.

**1. People moved to the kerb still hold the car up.** Seen once in 7350 rides of ordinary days; the cause is read and fits the numbers.
Seed 219, fastest pace, day 10 19:00: Maren and Tess chat at the kerb (z -2.73) beside Ren's stop. His car stands 2 m before its place for 19.8 s, then he gets out and walks. So the longest stand is not 4.9 s.
Why: `ToTheKerb` (`Road/Actions.Rides.cs:230`) sends people to `WaitZ`, 0.45 m behind the kerb line, but a car keeps `BODY_GAP` = 0.54 m from people (`:21`, `:77`), and its nose comes close to the kerb when it pulls in. Small mend: `WAIT` in `Road.cs:27` about 0.1 m further back, or the gap for people behind the kerb line smaller.

**2. A car can appear on top of somebody who stands in its place at the kerb.** Seen only under load.
21 touches (14 with the person's middle inside) in 8756 rides of storms and odd orders, 18 of them exactly where the car is made; most last under 3 s, the longest 8.3 s. Before: 672 touches in a quarter as many runs. In 7350 ordinary rides and 1841 winter rides: none. `Board` (`:371`) asks `StandClear` (`:300`), which looks at cars only.
See it: storm seed 208, normal pace, day 1 16:13 (Adele's car at 82.0, Tess in it).

**3. The mirrors of the new cabs go through each other by 5 cm.** Measured in the models, not seen in a picture.
The body is 0.62 to 0.68 m to each side (wheel arches), the mirrors 0.75; the road counts 0.58, and a passing car is 1.45 m from a standing one. Arch past arch leaves 9 cm, mirror past arch 2 cm, mirror past mirror -5 cm, for a moment. In every ride a corner of the bumper, counted as a square one, comes up to 5 cm over the kerb when the car turns. Bodies never overlapped in 3677 rides watched with the new size.
Do not just raise `Road.HALF_WIDTH` and `HALF_LENGTH`: with 0.62 x 1.42 eleven tests fail, with 0.752 x 1.42 thirteen (the turn round no longer fits). Mirrors 3 cm shorter on each side is the easy way.

**4. No test for a wrong number in a saved ride.** With `OnItsWay` (`:268`) switched off, all 236 road, car and walking tests pass. Every other of 17 deliberate breakages is caught, among them the four that were missed the first time.

**5. Later, with crime:** the patrol car on `swarm/crime` (`Work/PoliceTravel.cs:65`) drives along the middle of the lane inside a `shift`, not a `ride`. Cabs do not see it, and it does not see them. Read, not run.

## What the maker asked to be doubted

| Claim | What I found |
|---|---|
| no touches | True for ordinary days: 0 in 7350 rides (before: 391), also 0 cars in each other and 0 off the road. Not under load, see 2. |
| longest stand 4.9 s | No: 19.8 s once (see 1). On day 1, when all set out at 10:00, 11.7 and 9.6 s, and 5.1 s in every run at the fastest pace. |
| nobody who rode came late except the played person | Nearly. Fastest pace: 6 of 1289 by up to 1.65 min (before: 2, one by 10.2). In winter 4 of 263, one by 9.3 min (Soren, seed 303, day 23; cause not traced). Normal pace: nobody. |
| old rides end at their door | 211 riders in 96 saves made by 47e10992: all got out, no touch, no jump, no car off the road afterwards. |
| leftover speed, way round a standing car | Both mends are real: taking either out fails 3 and 4 tests. |
| frame time within 0.7 % | Simulation only: a step costs 3 % less than before on average (8 alternating pairs on one GitHub machine), a fifth less while cars are out. The picture: not measured, see Open. |

The played person was late 32 times of 216 on both sides at the fastest pace, more than 6 minutes 5 times (before: 32). Once 24.6 minutes, because she only set out at 08:18; the ride itself was as long as ever.

## The loosened talk test is fair

41 seeds, 14 days each, counted as the test counts, with and without the road:

| per 14 days | before | with the road | change (95 %) |
|---|---|---|---|
| chats | 180 | 185 | +2.5 % ± 3.0 |
| exchanges in them | 1040 | 1066 | +2.5 % ± 3.9 |
| minutes in company | 7317 | 7497 | +2.5 % ± 3.7 |
| awkward moments | 8.6 | 7.8 | -9 % ± 17 |

People do not talk less. Awkward moments are few: single weeks without one happen on both sides (2 and 5 of 82), and no seed went two weeks without. The fall is within chance; a true fall of up to a quarter cannot be ruled out. Two extra weeks are ample, and the test's other demands stay as they were.

## What they had not checked

- **Snow:** 12 seeds in winter, both paces, 1841 rides, 343 of them in snow: no touch, no overlap, never off the road.
- **Arrest in mid-ride:** read only. `Jail.Taken` calls `CancelAction`, which goes through `StepOut`: out on the pavement beside the car, then on foot to the cell. 
- **Car size:** see 3.

## Numbers

Seeds 201-224, 14 days, both sides, 96 runs, all ended with 0. Lateness without day 1.

| | before, normal | road, normal | before, fastest | road, fastest |
|---|---|---|---|---|
| rides | 3690 | 3654 | 3691 | 3696 |
| touches (middle inside) | 186 (139) | 0 | 205 (166) | 0 |
| cars in each other | 92 | 0 | 197 | 0 |
| ride, mean minutes | 27.8 | 30.4 | 29.2 | 30.6 |
| stood 5 s or more / 15 s or more | 0 / 0 | 1 / 0 | 0 / 0 | 28 / 1 |
| residents who rode and came late | 1 | 0 | 2 | 6 |
| anyone more than 6 min late | 2 | 0 | 33 | 5 |
| missed work | 0 | 0 | 0 | 0 |

Storms (16 seeds, both paces): 4081 people sent, all arrived; rides that stood 15 s or more 30 of 4418 (first look: 65 of 3780), none over 20.1 s.
Odd orders in mid-ride (3840 orders): nobody thrown into another car (first look: 276), no ride over 90 minutes (first look: 27). After "stop" at normal pace some people change at once into a new car 1.45 m beside the old one (98 times); only a small hop.
Saves: 227 saved at every stage of a ride and played on beside the unsaved game for 500 steps: no difference. Eight seeds of two days saved and opened at every start and end of a ride end exactly like the unsaved day, and two runs of the same seed are the same. (An empty list of waiting meals is left out on opening, `Life/LifeSave.cs:161`; that is in `next` already and changes nothing.)

## Open

Frame times of the whole picture with the new cabs: not measured by me. The laptop was busy until its quiet hours began; it can be done after 16:00 UTC and need not hold the merge.
