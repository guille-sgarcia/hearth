# The Bellows: a gym and a social club

One public building on Cinder Lane that is a gym and a lounge. Nobody lives or is employed there in the career sense, so it is
not a `WorkSite`. It stands only in the played lane (`Worlds.CreateLane`, and any save with `Rhythm` on), never in the parity world.

## Place

The gap between Cinder Green and the harbour, x 41 to 49, z 3.2 to 19.4 (8 by 16.2 m; the eaves reach x 40.7 to 49.3, z 2.9 to 19.7).
The city file draws nothing there but grass. A path like those of the houses leads from the pavement to the door (x 44.3 to 45.7, the last front path in `Land.Paved`),
and x 43.5 to 46.5 in front of it stays clear (`FloraGround`).
The door, 1.5 m wide, is in the street wall at x 45, beside the lamp at 48. The street tree that stood before it at 44 stands at 39.4
on the played lane (`Layout.MOVED_TO`; the parity world keeps it where it was), so that the sign can be read. The long west wall is glass and looks over the Green.
It is 35 to 90 sim minutes on foot from the homes, and on the way back from every workplace. Past the reading room it would be over
100 m from the nearest home, two hours there and back, and nobody would go.

## Plan (z grows away from the street)

| Part | x | z | What stands there |
| --- | --- | --- | --- |
| Entrance and lounge | 41 to 49 | 3.2 to 9.6 | Desk, drinks and snack counter behind the same attendant with two stools before it, two sofas and two armchairs round a low table, a chess table with two chairs, a record player, floor to dance on, a notice board; rugs, plants, pictures and pennants |
| Gym floor | 41 to 49 | 9.6 to 15.8 | Two treadmills and a bike at the west glass, bench with weights, dumbbells and pull-up bar along the east mirrors, a punch bag, a water cooler; a towel shelf, a clock and two posters on the walls |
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
going on ends and everyone goes home; for the first minutes of that nobody stops to think again or to chat, or two
friends hold each other there. Nobody is charged twice in a day.

## Rules

- Whoever changed there gets back into exactly what they came in (`ClubState.Kit`): at the lockers, or, called away or put out at closing
  time, as they leave (`Club.Tick`). A choice the player made is the same one, held as long.
- With both lockers taken people train in what they have on. Whoever paid to train and used nothing at all there has the day's marks back
  (`ClubVisit.Used`: the lockers, the lounge, the water and the showers count as used, also for a moment).
- A plate brought along, empty or full, is left at the counter on coming in.
- What is not for somebody now is greyed in the offer with the reason (`Club.WhyNot`): the week, a drink or a snack they cannot pay, or, with
  a baby on the way, all but a walk, the bike, yoga and a stretch. That last rule is `Workouts.WhyNot` and holds at home as well, for the order and for what
  they choose themselves (`Crafts.Offer`: a walk instead of a run, no weights).
- Twelve-year-olds may train. Younger children come in on the club evening only, and have the lounge: sit, eat, chess, dance, the board.
- A visit is a chain of ordinary choices: arrive, pay, change, two or three sets, a drink, a shower, change back, perhaps the lounge, home. Whoever
  has paid and begun carries it through to the shower. Real hunger or tiredness, a promise or closing time still ends it.
- A resident thinks of going on at most one day in two (hash of seed, person and day; more for those who like it, and more on
  Tuesday, Thursday and Saturday, so that there is company), and only when not hungry or tired, with nothing wilting at home, with no party or
  market they are welcome at about to start, and with time for two hours there and half an hour at home before work or bed.
  Reasons are fitness, company, low spirits, a rainy day, or a friend who asked.
  The reason weighed is the reason recorded.
- Whoever has never trained there is curious: any day will do, a little less spare time and rest are enough, and one set makes the visit.
- A session carried to its goal lifts the spirits (`Club.GOOD_SESSION`).
- Most go straight from the shift. Whoever arrives peckish has a snack at the counter first.
- Once home, character decides the evening: the ambitious, playful, anxious, bookish, outdoorsy, romantic and loners have something of
  their own that comes first (`Club.Pull`).
- One person to a machine. If it is taken they use another, and if all are they wait up to ten minutes.
- A set costs energy and cleanliness, makes them thirsty and practises fitness. The home practice limit for a day covers the club too.
- Two people training side by side get to know each other. That is where new meetings come from.
- Club objects are left out of every general search for food, fun or a sink. Only `Club.Offer` proposes them.
- Every roll is a hash, so the club takes nothing from the world's random numbers.

## What one can do in the lounge

| Piece (`Fixture`) | Offer | Body |
| --- | --- | --- |
| sofas, armchairs (`lounge`) | Sit, Nap | as on any sofa |
| `clubchair` | Play chess | seated at the table |
| `clubstool` | Sit at the counter | seat at 0.82, feet on the ring, facing the counter |
| `clubfloor` | Dance to the records | dancing |
| `clubbar` | Drink some water, Have a drink, Have a snack | standing with a cup |
| `clubcooler` (gym) | Drink some water | the same, free |
| `clubboard` | Read the notice board | standing; the player is told up to three things on in the next seven days that are open to them |

There is no darts or other standing game: no model and no act for one exists yet. A save from before a piece was added gets it on
loading (`Club.Ensure`), and whoever stood where it is now starts from the door.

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
| `punchbag` | `punch bag` | 0.36 x 0.36, h 0.55 to 1.65 | f -0.80 | f -0.80 | floor, left foot leading | | hits at h 1.30 and h 0.95 |
| `mat` (existing) | `yoga`, `stretch down` | 0.66 x 1.80 x 0.02 | f -0.90 | f 0 | on the mat | lies along f, head forward | |

Until a clip exists its id plays the act `exercise` (`Workouts` in `game/core/Sim/Live/Workouts.cs`, one row per id).

**What the clips plug into.** The id of the act is the only name both sides share: once `Acts` has it, `Workouts.ActOf` hands it out for
the offer and for the machine alone (`Acts.ForUse("exercise", "press")`), and nothing else changes here. The names of the pieces are the club's own:

| Piece (`Fixture`) | Offer | Act |
| --- | --- | --- |
| `treadmill` | Walk on the treadmill | `treadmill walk` |
| `treadmill` | Run on the treadmill | `treadmill run` |
| `bike` | Ride the exercise bike | `bike` |
| `press` | Lift weights | `bench press` |
| `dumbbells` | Train with dumbbells | `dumbbells` |
| `pullup` | Do pull-ups | `pull ups` |
| `punchbag` | Hit the punch bag | `punch bag` |
| `mat` | Do yoga | `yoga` |
| `mat` | Stretch out | `stretch down` |

## Where it is

| | |
| --- | --- |
| Building, pieces, walls | `game/core/Sim/Town/ClubPlan.cs` (lane only; the layout does not know it) |
| Rules, visits, money | `game/core/Sim/Town/Club.cs`, state in `TownState.Club` |
| Ways of training | `game/core/Sim/Live/Workouts.cs` |
| Drawing | `game/src/View/ClubShell.cs`, pieces through `FurnishProps`; joined room by room and wall by wall in `LaneBatches.Club.cs` |
| Models | `art/fittings/bellows.py` (building; what hangs on its walls is painted in `bellows_sheet.py`, one texture, and goes with its wall), `art/fittings/gym.py` (pieces, the home ones too); each has a `.model.json` beside it |
| Moving parts | Nodes `Belt` (treadmill), `Crank` with `PedalL` and `PedalR` (bike), `Bag` (punch bag), `Bar` (press, on the rack: hide it while the bar is in hand) |

## At home

Treadmill, weights (the `press` above) and mat on the build shelf, each plain, good and fine, with the same body positions.

## Measured

Ninety-six lanes of 28 days, seeds 1001 to 1096, swarm/next (7a2ee557) alone and with the club, everybody living their own day.
The last column is the standard error of the difference between pairs. (With the club: also with talks that no longer make anybody late for work, `Chatter.MakesLate`.)

| | Without | With | Error |
| --- | --- | --- | --- |
| Minutes there per person and day | 0 | 10.5 | 0.3 |
| Minutes on the Green per person and day | 22.2 | 22.1 | 0.4 |
| Visits to homes per day | 1.83 | 1.77 | 0.04 |
| Conversations per day | 16.1 | 16.0 | 0.2 |
| Pairs who are friends at the end | 14.7 | 14.8 | 0.4 |
| Dates | 4.8 | 4.8 | 0.2 |
| Late for work, of 194 shifts | 9.4 | 9.4 | 0.1 |
| Hours below 20 hunger, all residents together | 11.1 | 11.6 | 1.3 |
| Hours below 20 cleanliness, all residents together | 84.3 | 84.6 | 4.1 |
| Hours below 20 company, all residents together | 28.7 | 27.2 | 3.0 |
| Hours below 20 fun, all residents together | 72.2 | 77.7 | 4.5 |
| Fitness points | 21.4 | 24.5 | 0.3 |
| Two people on one piece | 0 | 0 | |

Nobody stays after closing; on two evenings of 2,688 somebody came to the door late and was turned back within two minutes.
Low fun was 55 hours without the club in an earlier set of 24 lanes; that set was a lucky one. In the first week (seeds 31 to 36)
there are 3, 6, 8, 4, 6 and 5 visits.

Drawing, 1920x1080 on a GTX 1650 Ti (laptop), milliseconds of GPU on the empty lot (swarm/next 6fd30b9e) and with the club, taken in
turn; the median of four runs each on Medium, two on Low.

| | Medium | Low |
| --- | --- | --- |
| The street, noon | 5.33, 5.37 (+0.8 %) | 4.29, 4.29 |
| The lane at night | 5.91, 5.99 (+1.4 %) | 5.28, 5.26 |
| In front of it, noon | 5.39, 5.80 | 3.76, 4.06 |
| In front of it, evening | 5.87, 6.56 | 4.80, 5.45 |
| Looking into it, noon | 4.70, 5.31 | 3.60, 4.19 |
| Looking into it, evening | 4.91, 6.06 | 4.28, 5.44 |

Ash House in the evening takes 7.2 on Medium. What keeps it there: two room lamps that end at the walls, one with a shadow (the lounge)
and one wide one without (the gym). Closed up and further than 38 m off, only its shell is drawn: no pieces, no floors, nobody at
the desk. Nearer by the rooms are drawn, since they show through the panes, but their pieces throw no shadow until it stands open.
Step time before the last changes: 0.173 ms without, 0.177 ms with the club.

Then it was furnished. The same laptop, in pairs on one power plan: before (55acf7f7) and after. Two runs each on Medium (four for the last row); on Low
only where given.

| | Medium | Low |
| --- | --- | --- |
| The street, noon | 5.37, 5.37 | |
| The lane at night | 5.92, 5.95 | |
| In front of it, noon | 5.81, 5.74 | |
| In front of it, evening | 6.51, 6.45 | 5.52, 5.45 |
| Looking into it, noon | 5.39, 5.37 | 4.25, 4.26 |
| Looking into it, evening | 6.07, 6.09 | 5.61, 5.63 |

What paid for the furniture: further off, all that nobody can move in a room is one mesh that also throws the shadow (looking in: draws
149 to 134, shadow draws 202 to 146), the boards and what hangs on the walls throw none beside the plaster's, and the clear shower
glass is drawn only close by.

A visit to train takes about two hours: two or three sets, a drink and a shower.

Known and older than the club: in a save from before the furnished houses a resident can get into the gap between the yard bench and
the hedge at Ash House (6.3, 2.1), and no route leads out of it (seed 702, day 10). `swarm/ash-gap` mends it.
