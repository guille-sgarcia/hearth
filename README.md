# The standstill of a cold first game

`cold-games.sh` repeats it on a fast Mac: three cores for .NET, utility priority, six busy threads beside the game.

| Build | Cold first games | Failed, all with `FAIL 12 click hud Page/Save (no such control on screen)` first |
|---|---|---|
| 0c2a17e9, exported, batch 1 | about 36 (stopped by hand) | 3 (games 6, 13, 35) |
| 0c2a17e9, exported, batch 2 | 39 | 2 (games 15, 22) |

`logs/cold-15.log`, `logs/cold-22.log`: two that failed. `*-stacks-20s.txt`, `*-stacks-40s.txt`: what every .NET thread was at, 20 and some 40 seconds into the
wait. The world's thread and the pool's are idle and the main thread is in the script's own search for the control, so nothing is stuck.
`logs/runner-53067135492.log`: the same on the Mac runner.
