# The standstill of a cold first game

`cold-games.sh` repeats it on a fast Mac: three cores for .NET, utility priority, six busy threads beside the game.

| Build | Cold first games | Failed, all with `FAIL 12 click hud Page/Save (no such control on screen)` first |
|---|---|---|
| 0c2a17e9, exported, batch 1 | about 36 (stopped by hand) | 3 (games 6, 13, 35) |
| 0c2a17e9, exported, batch 2 | 39 | 2 (games 15, 22) |

`logs/cold-15.log`, `logs/cold-22.log`: two that failed. `*-stacks-20s.txt`, `*-stacks-40s.txt`: what every .NET thread was at, 20 and some 40 seconds into the
wait. The world's thread and the pool's are idle and the main thread is in the script's own search for the control, so nothing is stuck.
`logs/runner-53067135492.log`: the same on the Mac runner.

## The lost click, seen

`logs/took-false.log`: 87309286 with lines of its own (`DIAG`), game 18 of 20; the other 19 were good.

| Frame | What | "Save game" on the screen | Pointer |
|---|---|---|---|
| 761 | the menu opens; the list of saves is late (18 ms, six others waiting for a worker) | 332..364 | |
| 765 | the script presses | 332..364 | y 348, inside |
| 765 | the empty list arrives, "Load game" goes, the column is centred again | 352..384 | y 348, outside |
| 767 | `took` False; under the pointer is the column itself. The step says PASS | 352..384 | y 348, outside |

In the 20 games all other clicks that were logged took (145 of 145). The list was late in 17 of the 20 games: late alone does no harm, it must come between
aiming and pressing. During the waits that follow frames go on (some 1,300 in 40 s) and the pace is 0, because the pause menu is open.
