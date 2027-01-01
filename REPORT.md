FIX FIRST

Review of swarm/actions 105e36a3 against swarm/next 7a2ee557. Filmed on the exported Mac builds of both (Apple M4, macOS). "Seen" means on film or in a measurement; "inferred" means read in the code only.

Most of this is good, and nobody was ever drawn undressed. Two faults show in ordinary play after nearly every shower, bath and toilet visit, and a third in five of the seven homes. All three look small to mend.

## Faults, worst first

**1. After a shower or a bath people walk and stand back to front. BLOCKS. Seen** (1-walks-backwards.jpg)
- When nobody disturbs them they rub their hair dry, turn on the spot and change. The turn stops half way and is never finished, so they stay turned about by some 160 to 180 degrees.
- They leave the bathroom backwards, take food out of the air with their back to the fridge, and sit on the toilet facing the cistern. They also look at nobody. It lasts until their next shower, bath or workout, or a load.
- Again: `given use mira ash-shower wash-up`, leave her alone until she is dressed, `given walk mira 10.0,9.4`. The same after a bath.
- Cause: `game/src/Play/PeopleView.Costumes.cs:255-256`. Only `Redress` moves `rig.Whirl` on. It calls `Change(rig, Costume.Own)` at 0.45, and line 198 calls `Redress` only while a costume is worn. `PeopleView.cs:711` then adds the unfinished turn to every heading, and `PeopleView.cs:940` stops all looking.
- It does not happen when they are sent to something else before the turn begins, which may be why it was missed.

**2. In five of the seven homes people go through the glass of the shower. BLOCKS. Seen** (2-through-the-glass.jpg)
- Birch, Cedar, Maple, Willow and Orchard have `bathroom/shower-stall`, not the kit's shower. It is one mesh with no `ShowerDoor`, its door fixed half open.
- On the way in hair, shoulder, towel and a foot come out of the pane; on the way out a hand and a leg. The door never shuts, so they wash in view through the gap (in bathing clothes, a child too).
- Again: `perform x mira raised-maple-house/home-18-room-bathroom-shower-stall wash-up from=1.0 n=40 ms=380 yaw=35`, and Jonah at `raised-birch-house/home-17-room-bathroom-shower-stall`.
- Cause: `ShowerWay` has the measures of one shower only; `ShowerFitting` (`Fittings.cs`) quietly does without a door.
- With it: the sim's use point of the Maple and Willow stalls is 0.3 m to one side. `PeopleView.Costumes.cs:202` takes the shower's own direction from that point, so the whole way in, the water and the cabin are 16 degrees askew there.

**3. Getting up from the toilet they drop through it and sit on the floor. BLOCKS. Seen** (3-toilet-to-the-floor.jpg)
- Every visit, man and woman, for 0.2 to 0.3 s: down through the bowl, legs out, bare-legged in their pale shorts, then up.
- Again: `perform x jonah ash-toilet use from=0.5 n=64 ms=90 yaw=-60`, pictures 36 and 37.
- Cause: `PeopleView.Washroom.cs:162`. `InWashroom` makes a new `Placement` without `Seat`, and `PeopleView.cs:687` copies that 0 into `SeatHeight` while the sitting pose is still fading out.
- The maker did not grade the toilet. `next` has no such code (inferred: my film of `next` went wrong, its camera ended behind a wall).

**4. The fridge door flies open by itself. Does not block. Seen** (4-fridge-door.jpg)
- The step "open fridge" is never played, at any speed. Its share is 0.77 s, and steps under 0.85 s are left out (`ActPlayer.cs:22`, `Acts.cs:65`). "Take from fridge" begins with the door wide open, both hands at her sides.
- At the two faster speeds only "nibble" has room, so the bowl comes from nowhere and the door stays shut (worked out from the same rule).

**5. Chores in a towel or bathing clothes. Does not block. Seen once**
- Whoever gets from the water to the washer, dryer, fridge, grill, basin or record player in under 6 s does the whole chore undressed for it. `PeopleView.Costumes.cs:196` skips `Redress` while `rig.Training` is set, and `Train` sets it for all of these.
- Seen at the fastest speed (bath, then washer) in a film that puts people by the piece. On foot in Ash House the washer is far enough away that she had changed.

**6. Water runs with the shower door open. Does not block. Seen**
- If the one before is standing in the door's way, the next one washes for a second or more with the door wide open, and the first stands in the pane. Part of the known fault at the shower door, but more than brushing past.

**7. Small things. Seen**
- The sheet says gym clips cannot be seen yet. They can: Moss has an exercise mat, and a bed offers exercise too. Both look right (clothes changed, yoga, stretch, squats), also for a child.
- At the toilet the shorts are so pale that from a distance they read as skin. Another colour would settle it.
- People leave the bath and walk off in bathing clothes if they have something to do.

## Grades

| Act | Maker | Mine | Why |
|---|---|---|---|
| Shower, Ash House, in to out | A- | A- | Reads at once; arms stay inside; child covered |
| After it (from the mat on) | - | F | Fault 1 |
| Shower, the five other homes | - | C- | Faults 1 and 2 |
| Shower waited for or broken off | B+ | B | Broken off at six points: clean each time. Fault 6 |
| Bath | B+ | A- | Climbing in and out is the best thing here. Fault 1 follows it |
| Washer | A- | A- | |
| Dryer | B+ | B+ | |
| Fridge | B+ | C+ | Fault 4 |
| Grill | B+ | A- | Lid, turner, smoke and hands agree |
| Television | B+ | B+ | Woman filmed from two sides, man from one, child hardly visible |
| Toilet | - | D | Fault 3; the rest is good |
| Basin (hands, teeth) | - | B+ | |
| Clothes changed in the middle of an act | B+ | B+ | A new look and a new drawing style given during a shower: nothing lost |
| Exercise mat, chess | - | B+ | |

## Broken off, saved, sold

Clean: cancelled at six points of a shower, five of a bath, three of a wash; saved and loaded in the middle of a shower, a bath and a toilet visit (covered from the first picture); Build opened and shut; shower and tub sold from under them (they stand there dressed); sent off down the lane in the middle; camera far away and back; the three wall views; Low. Nobody stuck, doubled or invisible. No exception in any log.

## Simulation

- 72 saves made in the middle of six kinds of act and loaded: 0 differ from the day that was never broken.
- Three seeds, seven days: the same twice over, and the same when saved and loaded every morning.
- 18 saves from `next`, in the middle of the same acts, open and run two more days. (Saves of a house the player has rebuilt were not tried.)
- The longer bath costs nothing in the day: late minutes, shifts and mean cleanliness are within 2 % of `next`.

## Kept figures

The claim holds. First start with an empty folder: the residents came ready with the game, the towel and the bathing clothes were cut (471 and 311 ms, beside the game). Four more starts: everything read from disk (20 to 44 ms), no new files.

## Speed

Four pairs, A B B A, Ash House cut away and three people close up. At ordinary settings this Mac runs into its screen's 120 Hz whatever vsync says, and the driver gives no card time. So the picture was drawn at twice the scale, where the card sets the pace.

| Frame time, middle | next | actions | pairs | middle of pairs |
|---|---|---|---|---|
| Medium, house | 30.2 ms | 31.7 ms | +11.4 +0.6 +1.7 -0.5 % | +1.1 % |
| Medium, people | 32.3 ms | 32.9 ms | +4.1 -9.8 +0.8 +0.2 % | +0.5 % |
| Low, house | 19.1 ms | 18.8 ms | +2.3 -0.3 -1.3 -4.3 % | -0.8 % |
| Low, people (four pairs) | 18.2 ms | 18.5 ms | +6.8 +3.2 +2.5 +0.3 % | +2.9 % |
| Low, people (six more pairs, longer) | 15.4 ms | 16.1 ms | -4.3 +4.0 +3.6 +4.7 +9.9 -0.4 % | +3.8 % |

- **Low with people close up is not settled.** Ten pairs together give +3.4 %, just over the limit, but they spread from -4 to +10 %, and draw calls and triangles are the same. I do not block on it. Please measure that one view on the GTX 1050 Ti. One thing to look at: the extra `smoothstep` for every cloth pixel in `Surface/Fabric.cs`.
- Everything else is inside 3 %.

**Does the first shower or bath cause a long frame? The shower does, but not because of this branch.**

| Longest frame, fresh data folder each time | actions | next |
|---|---|---|
| Only walking, 3 x 8 s | 18, 21, 20, 22 ms | - |
| First shower | 37, 40, 40, 34 ms | 35, 41 ms |
| First bath | 22, 20, 26, 25 ms | 21, 19 ms |

One frame, no pipeline compiled and no garbage collection in it, and `next` has it too. An old fault, worth its own job.

## The extra memory

**Only half answered.** The long run (48 acts, memory and object counts after every four, against `next`) waited two hours for the shared Mac and never got its turn. So whether anything is kept for good is **not measured**, only read in the code.

What is measured, with nobody doing anything yet: the process is 18 MB bigger than `next` on Low (middle of six pairs, 1382 to 1400) and 75 MB on Medium (four pairs, 1793 to 1868), with single runs 100 MB apart on either side. Video memory is the same within 1.5 %, and there are 46 more nodes and 20 more materials.

What the code says comes on top once people do things (inferred):
- up to four more whole figures for each person who washes or trains (towel, bathing clothes, sport, lowered trousers), let go of 25 s after the last was worn;
- the things held in the hand, each read once and kept; the code's own note puts all of them together at 130 MB.

Those two together could well be the 100 MB the maker saw.

## The diff

- Resources are loaded, and meshes taken from models, on the main thread only; the lock round `GD.Load` in `Held.cs` is gone. No lock of ours held across an engine call was added.
- Freed nodes: fittings check that their piece still stands; a rig that goes frees its costumes and the clothed figure behind them.
- Kept for good, but bounded: the things held in the hand once used (`Held.cs`), one hidden sample of each fitting's shader, the taps and pieces found.

## Not checked

- Memory, nodes, orphans and resources after 50 acts (see above).
- Somebody dying in the middle of an act (the code frees everything; not run).
- The debug build, where `MainThread.Only` would throw. I read the code and ran the exports only.
- Moving a piece in Build during an act (selling was checked).
- Gym machines, picnic, planting, benches at work, the officer's clips.
- The first 0.1 s after a load on a slow machine; High; Windows; any card but the M4.
- Loads of other agents on this Mac were light but not nil during the speed runs (load 2.2 to 5.5).
- Two slips of mine on the shared Mac: one of my games ran on for about a minute after I had given the lock back (19:34), while another job was starting. And a first set of speed pairs was thrown away because of the 120 Hz limit.
