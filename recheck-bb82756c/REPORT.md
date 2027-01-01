MERGE

# Town cab and patrol car, re-check of bb82756c (swarm/objects-street) against 6fd30b9e

My blocking fault is mended: glass, lamps, plates and wheel rings stay through the 12 to 14 m switch. No fault below blocks.
GTX 1650 Ti laptop, Windows 11, Vulkan, on mains. The pictures were taken in a window of 1028x720, because the screen was locked.

## Faults, worst first

1. **On Low the headlights shrink from about 24 m and are only dots at 30 to 34 m; the wheel rings break up too.** Seen: pictures 8 and 9. At 22 m both are whole. On Medium the lamps hold to 32 m and are dots at 40 m.
   See it again: hour 23, Low, a parked cab seen from the front quarter at 22, 24, 28 and 34 m.
   Inferred: this is the engine's own thinning by size on the screen (`PictureRecipe.cs:140`), not the 12 m copy. My window was 720 pixels high, so at 1080 it should begin about one and a half times as far away. Does not block.
2. **The windows change from clear to a dark solid pane at the switch.** Seen on all presets, in all lights (pictures 2 to 6): the seats vanish and the side windows darken in one step at about 12.6 m. The glass itself stays. On High the glow of the taxi sign on the roof goes at the same moment. `HomeCopies.cs`, `Pane`. Does not block.
3. **First cab with an empty shader cache: three frames over 35 ms that I cannot fully clear the cab of.** See "First cab". Does not block.
4. **The patrol car still cannot appear in play.** Read: `SetPolice` (`StreetRides.cs:38`) has no caller. Does not block.
5. **The cab still drives empty and no door opens.** Read: nothing in the game uses the new seat markers yet. Does not block.
6. **Left and right are named against each other.** Read: wheels `FrontL`/`RearL` are at -X, seats `SeatDriver`/`SeatRearL` at +X. +X is the true left of a car that faces +Z, so the seats are right. Worth knowing before somebody is seated. Does not block.

## My first report, one by one

| Fault then | Now |
|---|---|
| Windows gone, rings lost, lamps smaller at 12.6 to 13 m (blocked) | Mended (seen). Milder leftover much farther off, fault 1 |
| Patrol car never appears | Not mended (read) |
| Cab empty, doors stay shut | Not mended; seat markers are in place for it (read) |
| Too small beside a person | Partly: 8 % larger, roof top now 1.42 m. Still a small car |
| First cab 33 to 40 ms with an empty cache | Mended (measured) |
| Cabs mount the kerb to reach a door (`Commute.cs`, not from this branch) | Unchanged: the file is the same |
| Cabs drive through each other (not from this branch) | Nothing in the change addresses it; not run again |
| `check.py` fails on Windows paths | Mended (run) |
| Grille like drips, gaps at the wheel arches, hardly any door lines, flat paint, few chequers | Mended (seen, picture 1) |

## What you asked

**1. Every distance.** Seen parked by day, in dusk (18:00 and 18:36) and at night on Low, Medium and High: cab from 7 to 34 m (dusk only 11.8 to 14 m), patrol car from 7 to 20 m by day and at night. Driving through the switch: cab, Medium, day and night (picture 7). Nothing goes missing between 11 and 20 m.

**3. New in this hash.**
- table-good, vase-flowers, brick-grill: near and far copy forced at the same spot, at 3 m and 12.5 m: no visible difference (picture 10).
- The change also touches record-player, which you did not name. Its far copy has no clear lid; the rest is the same.
- No other model of the kit has glass dense enough to fall under the new pane rule.
- Seats: in both files, at the same four places. I put block figures of about 1.7 m in the cab: inside, facing forward, driver behind the wheel, crown at 1.20 m under a roof lining at about 1.25 m (picture 11). Hips and legs are inside the solid body and cannot be seen. A much taller person or a hat would touch the roof. In the patrol car my figure step failed through a fault of my script, so there I only read the places.

**4. First cab.** Medium, fresh start each time. "Appears" is the frame in which the cab is put in.

| | first report, appears | now, appears | now, longest in the next 90 to 120 frames |
|---|---|---|---|
| empty cache, 9 starts | 34.6, 33.2, 40.0 ms | 7.9 to 21.1 ms | 56.0, 36.4, 33.4 / 32.2, 34.3, 12.0 / 48.7, 44.7, 26.7 ms |
| full cache, 9 starts | 26, 12.7, 11.2 ms | 7.4 to 18.6 ms | 20.1, 21.2, 18.6 / 10.6, 37.5, 14.4 / 11.8, 12.6, 28.3 ms |
| empty cache, never a cab, 3 starts | | | 66.9, 26.1, 31.3 ms |
| full cache, never a cab, 3 starts | | | 11.9, 14.1, 26.8 ms |

- The cab's own frame is well under your 35 ms, and it no longer makes the driver build anything in that frame (first report: 15 to 16 pipelines; now 0 in six empty-cache starts, and 6 in the other three, the same as in a start without a cab).
- The later long frames also come in starts that never get a cab, so the game has them anyway.
- What I cannot clear: in three of the nine empty-cache starts a frame of 56.0, 36.4 or 48.7 ms came 6 to 9 frames after the cab. In the first of them a frame of 50 ms had also come before any cab.
- Part of these starts ran while the power plan changed.

**5. Graphics time**, three cabs in view, 1080p load, order new, base, base, new. Limit 3 %.

| | noon | night |
|---|---|---|
| Medium, all four runs | +2.0 % | +1.3 % |
| Medium, the pair on the same plan at start and end | +1.2 % | +0.7 % |
| Low, first set, paired by plan | +1.3, +2.0 % | +0.5, +2.3 % |
| Low, second set, paired by plan | +1.1, +2.4 % | +0.8, +1.6 % |

The plan switched by itself during most Low runs, so those pairs are close but not clean. All values are under the limit.

**6. `check.py --all` on Windows:** ends with 0, no "does not match", both cars listed (19,112 and 18,272 triangles). `street.py` rebuilds both files byte for byte.

CI run 53046909665: all six jobs green on exactly this hash.

## Not checked
- The patrol car driving, and the patrol car in dusk.
- A real window of 1920x1080 (graphics times used a matching render scale instead).
- Real rides door to door, saving and loading, leaks: passed in the first review, not repeated.
- The near/far audit on this laptop; I rely on CI for it.
- 20 of 44 game runs ended with exit 86 (the driver was still building shaders at the end). It also happens on the base and without a cab.
