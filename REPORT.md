FIX FIRST

Review of `swarm/objects-street` 5af05373 against 8b8aa147. One small fault blocks (1). The rest of the change is sound and a large improvement on the box cab; with (1) mended I would merge it.

# Faults, worst first

**1. Blocks. The cab visibly loses its windows about 12 m from the camera.** Seen.
Between camera distance 12.6 and 13.0 the blue glass vanishes and brown, open window holes appear; the gold wheel rings go, and the headlights shrink and lose their round shape. The camera crosses this distance in ordinary play, and so does every cab that drives past.
Cause: `game/src/Build/HomeCopies.cs:106-111` leaves out every transparent surface except frosted ones; the cab's glass, `Smoke`, has opacity 0.46 (`art/fittings/street.py`). The headlights are thinned by `Fewer()`.
Again: put a cab on the lane, camera pitch 0.35, zoom from 12.6 to 13. Pictures `far-switch-day.jpg` (Medium), `far-switch-dusk.jpg` (High).
The Model standard job passes because its near/far check does not catch this.

**2. Does not block, but decide. No police car can ever appear.** Read; no caller found in the repository.
`StreetRides.SetPolice` (`game/src/View/StreetRides.cs:35`) is never called. The patrol model (0.8 MB) is shipped, and built once at each start (`_Ready`, line 41), for nothing the player can see. I could show it only by calling the method from my own test code; then it works, see `patrol-flashing.jpg`. Both blue lamps flash together and throw no light on the road.

**3. Does not block. The cab drives empty.** Seen.
Clear windows now show empty seats and no driver, while somebody is riding. The rider is hidden (`game/src/Play/Placing.cs:199`). The old cab's opaque cabin hid this. Nobody pokes through the roof, because nobody is drawn. No door opens: the person vanishes and the cab appears, and the reverse at the end (`ride-morning-new.jpg` 02-03 and 19-21).

**4. Does not block. The car is toy-sized.** Seen, `scale-beside-a-person.jpg`.
About 2.5 m long, with the roof at an adult's shoulder. Same footprint as the old box, but a detailed car makes it obvious.

**5. Does not block. First cab after a first start: 33, 35, 37 and 40 ms (limit 30).** Measured.
Only with an empty shader cache. With a filled one 26, 13 and 11 ms in that frame. The old cab took 282-327 ms and about 120 ms, so this is much better than before. One first-start run also had a 105 ms frame 54 frames later; cause not found.

**6. Not from this change, needs its own task. Cabs drive over the kerb to a house door, then along the pavement through the hedge.** Seen on BOTH sides, `kerb-new-old.jpg`, `ride-morning-new.jpg` 08-13, `ride-morning-old.jpg` 08-13.
`Commute.RideStops` (`game/core/Sim/Commute.cs:231-236`) keeps route points down to z = -12, which includes a house door. In four simulated seeds 16-17 % of riding time is off the carriageway. Again: seed 7, day 1, 7.6 h, Mira's ride.

**7. Not from this change. Cabs can stand in each other.** Counted in the simulation, not filmed in an ordinary day: 6.4 s (seed 12), 1.3 s (seed 5), none in seeds 7 and 31, over about a day each. The simulation spaces riders as bodies, not as cars.

**8. Tool, not from this change.** On Windows `art/fittings/check.py` reports "stem does not match model" for every reviewed model: `standard.py` compares a path with backslashes against `/`.

# Beside a Sims 4 car
From play height it holds up: clear silhouette, rounded body, readable TAXI sign, good colours, good lamps at night. Near, it does not quite:
- the grille bars hang below their dark panel like drips;
- dark open gaps between the wheel arches and the door panel;
- doors are hardly drawn: handles, but no clear door outline;
- the paint is one even plastic sheen, with no dirt or variation;
- the chequer band is a few small dark marks in the middle of the side;
- plus faults 3 and 4.
Pictures `near-day.jpg`, `night.jpg`.

# Seen or measured by me
- A whole morning ride, door to work, in 34 stills on both sides; an evening ride of 30 stills until the resident is in the house. Headlamps, tail lamps, sign and road beam are on in the evening.
- Save and load in mid-ride: the cab is there again, the ride goes on and ends properly (`save-load-mid-ride.jpg`).
- No leak: 160 rounds of three cabs, a third of them patrol cars. Nodes, objects, resources and video memory level; no orphans.
- 63 tests on rides, commuting, departures, saving midway, assets and the home shelf pass. The Godot near/far audit passes (342 models). Both models pass the standard (15,900 and 15,540 triangles, 7 materials). Rebuilding from `street.py` gives byte-identical GLBs.
- CI run 53009664254: all six jobs green, on exactly this commit.
- Merge with f66c44c4 is clean.

# From reading only
- No loading on own threads, no lock across an engine call, no new statics with engine objects (the old static materials are gone), one HomeCopies entry a model, sidecars present, legacy.json unchanged.
- Wheels: turning direction is right for +Z forward, speed matches the 0.28 m radius, front wheels steer up to 16 degrees. The stills are too far apart to prove the direction.

# Not checked
- Fps on screen, and true 1920x1080: the screen was locked and the window became 1028x749. I raised the render scale to the pixel count each preset has at 1080p.
- The maker's figure of 0.16 ms for three cabs: I compared old with new, not with an empty lane.
- Rain and snow on the cab, a cab driving through a pedestrian, cutaway beside a cab, macOS, the full test suite here (CI ran it).

# Numbers
GTX 1650 Ti, three moving cabs, Debug build with optimisation, `--no-incremental`, same test code on both sides. Middle GPU ms, old to new.

| preset, order | noon | night |
|---|---|---|
| Medium at 1080p load, ABBA | 4.667 to 4.723 (+1.2 %) | 5.354 to 5.425 (+1.3 %) |
| High at 1080p load, ABBA | 14.026 to 14.164 (+1.0 %) | 13.503 to 13.607 (+0.8 %) |
| Medium at 1028x749, two ABBA sets | +0.6 %, +0.8 % | +1.3 %, +1.5 % |
| High at 1028x749, ABBA | 8.264 to 8.336 (+0.9 %) | 8.732 to 8.457 (-3.2 %) |
| Low at 1028x749, once each | 2.087 to 2.115 (+1.3 %) | 2.733 to 2.799 (+2.4 %) |

Within the 3 % limit. A first single High pair gave +5.9 % at noon; the ABBA repeat did not bear it out. Script time is 1-4 % lower in the 1080p-load runs. About 15 fewer draws, about 10,000 more triangles.

Closing: many runs ended with code 86 ("cut short"), which the docs put down to a driver still making shaders. It also happens on both sides with no cab placed. In like-for-like runs 10 of 21 new and 6 of 21 old: too few to blame this change, and too few to rule out a small part in it.

sha256, before my test code:
- old Hearth.dll d2e93efa9b618df81b79757a64da259740951130b289846e212eee47c8b2c04b
- old Hearth.Core.dll 4e9c82cb7f9b6711416dfd89cb413df5aac703f74197ce1f9290beeeef0c7a06
- new Hearth.dll 22c29083e646ff83ebe17618894060c1cb2bd3ecb97b60a3c36e0dbebfeb49b5
- new Hearth.Core.dll 9f030539fb2c7099752cc437587fbc606e1f91d29b5c1b8c094c023acb7a7baa

as measured, with my test code in Hearth.dll (Core unchanged):
- old Hearth.dll 7e0cda7604478074de70e2406ce4d6aeefae8615a2749cbcf1b3865ecaffaaf9
- new Hearth.dll 2fccc8a4c86a3eb1b2afcec2a803609d259d69c44f0327d2217419a84e6d936a

# Pictures on this branch
far-switch-day.jpg, far-switch-dusk.jpg, kerb-new-old.jpg, near-day.jpg, night.jpg, patrol-flashing.jpg, ride-morning-new.jpg, ride-morning-old.jpg, ride-evening-new.jpg, save-load-mid-ride.jpg, scale-beside-a-person.jpg
