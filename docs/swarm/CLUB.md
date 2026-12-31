# The Bellows: a gym and a social club

One public building on Cinder Lane that is a gym and a lounge. Nobody lives or is employed there in the career sense, so it is
not a `WorkSite`. It stands only in the played lane (`Worlds.CreateLane`, and any save with `Rhythm` on), never in the parity world.

## Place

The gap between Cinder Green and the harbour, x 41 to 49, z 3.2 to 19.4 (8 by 16.2 m; the eaves reach x 40.7 to 49.3, z 2.9 to 19.7).
The city file draws nothing there but grass, no street or paving is added, and x 43.5 to 46.5 in front of it stays clear.
The door, 1.5 m wide, is in the street wall at x 45, between the tree at 44 and the lamp at 48. The long west wall is glass and looks over the Green.
It is 35 to 90 sim minutes on foot from the homes, and on the way back from every workplace. Past the reading room it would be over
100 m from the nearest home, two hours there and back, and nobody would go.

## Plan (z grows away from the street)

| Part | x | z | What stands there |
| --- | --- | --- | --- |
| Entrance and lounge | 41 to 49 | 3.2 to 9.6 | Desk, drinks and snack counter behind the same attendant, a sofa for two, a draughts table with two chairs, a record player, floor to dance on |
| Gym floor | 41 to 49 | 9.6 to 15.8 | Two treadmills and a bike at the west glass, bench with weights, dumbbells and pull-up bar along the east mirrors, a punch bag |
| Mats | 41 to 44.9 | 15.8 to 19.4 | Three mats, open to the gym |
| Changing room | 44.9 to 49 | 15.8 to 19.4 | Two showers, lockers |

A 2.2 m opening joins lounge and gym. Every doorway is at least 1.2 m, so nobody has to squeeze.

## Hours and prices

| | |
| --- | --- |
| Monday to Saturday | 07:00 to 21:30 |
| Sunday | 09:00 to 18:00 |
| Day entry | 3 marks |
| Membership | 10 marks for seven days |
| Drink | 1 mark (water is free) |
| Snack | 2 marks |
| Club evening | Thursday 18:30 to 21:00, free entry to the lounge |

Someone is at the desk whenever it is open. Nobody is let in for a new visit in the last 45 minutes. At closing time whatever is
going on ends, everyone changes back and goes home. Nobody is charged twice in a day.

## Rules

- A visit is a chain of ordinary choices: arrive, pay, change, two or three sets, a drink, a shower, perhaps the lounge, home. Whoever
  has paid and begun carries it through to the shower. Real hunger or tiredness, a promise or closing time still ends it.
- A resident thinks of going on at most one day in two (hash of seed, person and day; more for those who like it, and more on
  Tuesday, Thursday and Saturday, so that there is company), and only when not hungry or tired, with nothing wilting at home, with no party or
  market they are welcome at about to start, and with time for two hours there and half an hour at home before work or bed.
  Reasons are fitness, company, low spirits, a rainy day, or a friend who asked.
  The reason weighed is the reason recorded.
- Most go straight from the shift. Whoever arrives peckish has a snack at the counter first.
- Once home, character decides the evening: the ambitious, playful, anxious, bookish, outdoorsy, romantic and loners have something of
  their own that comes first (`Club.Pull`).
- One person to a machine. If it is taken they use another, and if all are they wait up to ten minutes.
- A set costs energy and cleanliness, makes them thirsty and practises fitness. The home practice limit for a day covers the club too.
- Two people training side by side get to know each other. That is where new meetings come from.
- Club objects are left out of every general search for food, fun or a sink. Only `Club.Offer` proposes them.
- Every roll is a hash, so the club takes nothing from the world's random numbers.

## Machines

Metres. Origin: middle of the footprint, on the floor. **Forward** is the way the person faces (on the bench: from the feet to the
head). `f` is forward, `s` sideways (each hand or foot is at plus and minus), `h` height above the floor.

| Fixture | Clip ids | Wide x long x high | Walks up to | Body goes to | Feet | Seat or back | Grip |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `treadmill` | `treadmill walk`, `treadmill run` | 0.85 x 1.90 x 1.45 | f -1.42 | f -0.10, h 0.18 | belt top h 0.18, belt 0.50 x 1.45 | | rails s 0.34, f 0.42, h 1.08 |
| `bike` | `bike` | 0.55 x 1.15 x 1.25 | f -1.05 | f -0.22 | pedal axle f 0.08, h 0.30, crank 0.17, s 0.11 | saddle top f -0.22, h 0.92 | s 0.21, f 0.38, h 1.08 |
| `press` | `bench press` | 1.90 x 1.60 x 1.25 | f -1.27 | hips f -0.18 | floor f -0.62, s 0.26 | pad top h 0.44, 0.28 wide, f -0.60 to 0.60, head f 0.42 | bar s 0.40, f 0.42; racked h 0.95, f 0.27; at the chest h 0.68 |
| `dumbbells` | `dumbbells` | 1.60 x 0.50 x 0.95 | f -0.95 | f -0.95 | floor, s 0.14 | | one in each hand, handle 0.032 thick, 0.30 long overall |
| `pullup` | `pull ups` | 1.25 x 0.95 x 2.35 | f -0.95 | f 0 | floor f 0, then hanging | | bar s 0.30, f 0, h 2.20 |
| `punchbag` | `punch bag` | 0.36 x 0.36, h 0.55 to 1.65 | f -0.80 | f -0.62 | floor, left foot leading | | hits at h 1.30 and h 0.95 |
| `mat` (existing) | `yoga`, `stretch down` | 0.66 x 1.80 x 0.02 | f -0.90 | f 0 | on the mat | lies along f, head forward | |

Until a clip exists its id plays the act `exercise` (`Workouts` in `game/core/Sim/Live/Workouts.cs`, one row per id).

## Where it is

| | |
| --- | --- |
| Building, pieces, walls | `game/core/Sim/Town/ClubPlan.cs` (lane only; the layout does not know it) |
| Rules, visits, money | `game/core/Sim/Town/Club.cs`, state in `TownState.Club` |
| Ways of training | `game/core/Sim/Live/Workouts.cs` |
| Drawing | `game/src/View/ClubShell.cs`, pieces through `FurnishProps` |
| Models | `art/fittings/bellows.py` (building), `art/fittings/gym.py` (pieces, the home ones too); each has a `.model.json` beside it |
| Moving parts | Nodes `Belt` (treadmill), `Crank` with `PedalL` and `PedalR` (bike), `Bag` (punch bag), `Bar` (press, on the rack: hide it while the bar is in hand) |

## At home

Treadmill, weights (the `press` above) and mat on the build shelf, each plain, good and fine, with the same body positions.

## Measured

Twenty-four lanes of 28 days, seeds 801 to 824, swarm/next (5bf968e0) alone and with the club, everybody living their own day.
The last column is the standard error of the difference between pairs.

| | Without | With | Error |
| --- | --- | --- | --- |
| Minutes there per person and day | 0 | 10.1 | 0.6 |
| Minutes a day with two or more inside | 0 | 21 | 1.8 |
| Minutes on the Green per person and day | 23.3 | 21.5 | 0.7 |
| Visits to homes per day | 2.01 | 1.94 | 0.10 |
| Conversations per day | 16.5 | 16.1 | 0.6 |
| Pairs who are friends at the end | 14.5 | 16.2 | 0.8 |
| Dates | 4.9 | 4.6 | 0.5 |
| Sleep, hours | 8.92 | 8.88 | 0.02 |
| Late for work, of 195 shifts | 9.6 | 9.7 | 0.2 |
| Hours below 20 hunger, all residents together | 11.0 | 14.4 | 3.0 |
| Hours below 20 cleanliness, all residents together | 76 | 90 | 8 |
| Hours below 20 fun, all residents together | 55 | 73 | 9 |
| Fitness points | 21.0 | 25.3 | 0.7 |
| Two people on one piece | 0 | 0 |  |

Step time, 36 runs each, turn about: 0.173 ms without, 0.177 ms with the club.

A visit to train takes about two hours: two or three sets, a drink and a shower. In one of 24 lanes at a slightly lower rate somebody was inside two hours after closing (seed 821); not looked into yet.

Known and older than the club: a resident can get into the gap between the yard bench and the hedge at Ash House (6.3, 2.1), and
no route leads out of it (seed 702, day 10).
