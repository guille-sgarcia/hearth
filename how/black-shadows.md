# How the pictures with black shadows were taken
Written afterwards from the record of the commands. **Not run again since.**

## 5-uniform.jpg: all six pictures
| | |
|---|---|
| Command | `"$GODOT" --path game --resolution 1600x900 -- --load=uniform --script=uniform-script.txt --hud=off --passers=off` |
| Script | [uniform-script.txt](uniform-script.txt). `wait N` is N frames |
| Picture setting | **Medium, set by the script's first line (`picture medium`) in the running game.** The command has no `--picture`. The game had a home of its own without any settings, so it came up with whatever it chooses by itself; which one that was is not in the record |
| Game hour | the save is day 2, 07:55 (minute 475), at ordinary pace, so the sun is low. The hour of each picture was not written down |
| Weather | not written down. It is whatever seed 71001 gives on day 2 |
| Place | Cinder Lane police station, seen from above and inside: `see 76.2,-15.8,2.6,0.55,4.5` |
| Commit | the working tree on top of 9e7ed37a, minutes before it was committed as **e4c9b680** (swarm/crime, with swarm/next 7a2ee557). By the record the game's code is that of e4c9b680 |
| Build | Debug, run with the editor binary and `--path game`, not an export |
| Engine | Godot 4.7.2.stable.mono.official.ed1daf0bf, Metal 4.0, Forward+ |
| Machine | Mac16,12: Apple M4, 24 GB, macOS 26.6.2 |
| When | 31 December 2026, about 08:41 Pacific time. The pictures `desk-0` to `desk-2` were taken just before, in the same home |

**"78 frames" counts from the start of the shift, not from the start of the game.** Before the first picture the game had already run 120 frames after the change to medium, and then until she had walked in. The shadows are as black in the first picture as in the last.

## The others
| Picture | What is black | How |
|---|---|---|
| 4-desk.jpg, upper right (`desk-2`) | the back wall and the corner of the passage by the cells. The same place is light in `desk-0` and `desk-1` | `--load=desk-2 --shot=... --picture=medium --hud=off --shot-pace=0 --passers=off --distance=5 --frames=200`; 10:00 and a little later |
| 1-workplace.jpg, right (`shop-outline-inside`) | the whole room of the clinic, roof on | `--load=shop-outline-inside --shot=... --picture=medium --hud=off --shot-pace=0 --passers=off --at=119.2,5.85 --yaw=3.14 --pitch=0.35 --distance=2.6 --frames=900`; 11:40 |
| 2-house, 3-stairs, 6-cordon-cover-night | nothing | with `--shot` and `--picture=medium` |

## What may matter for doing it again (not tested)
- The only run with black shadows everywhere is also the only one that **changed the picture setting while running** instead of starting with `--picture=medium`. I would try that first: the same save once with the script, once with `--picture=medium` and without the script's first line.
- It is also the only one early in the morning, and the only one with a fresh home and no `--shot`.
- The README said the black would go once the indirect light had settled. **That was a guess**, and nothing here shows it.

## Files
[run.sh](run.sh) does it all from the start. [TmpScenes.cs](TmpScenes.cs) makes the staged lanes; it was put together again from an earlier copy and the recorded changes to it, and has not been compiled since. [sheet.py](sheet.py) lays the pictures on a sheet. The save itself is gone.
