MERGE

Review of `swarm/speed-household` 707b36af against 8b8aa147, by building and running it. I found nothing that blocks. A house updated in part came out the same as one drawn from nothing in every case I tried, and the long frames are much shorter.

`swarm/next` has since moved to 6fd30b9e. The branch merges into it without conflicts (tried with git only; the merged result was neither built nor run). Both sides changed `Occupy.cs`, `WayOut.cs` and `builds.yml`, so let CI pass on the merge.

# Faults, worst first

**1. Does not block, not from this branch. The game sometimes does not end by itself (exit 86).** Seen.
"Way out: cut short ... still there after 4 s", after a run with household changes in a window on Medium: branch 4 of 8, base 2 of 8, all six in the first four pairs, none in the last four. Two longer branch runs did it as well. After only a new game and a save: 0 of 6 on each side. Everything was saved each time.
The difference between the sides is too small to mean anything at these counts. `sheets/laptop-86` has the same end on f66c44c4, which does not contain this change; its dump shows a thread inside the NVIDIA shader compiler. That this is also the cause in my runs is inferred. The place is `game/src/WayOut.cs:122`.

**2. Does not block. One claim is not confirmed: frames over 30 ms on the way back from Build.** Seen.
The maker says 3 -> 1. On Medium I count 2 -> 2 (median of 4 pairs); Low 2.5 -> 1, High 2.5 -> 3 (2 pairs each). The longest frame there does get shorter, by 27 to 34 %, but it is still 71 to 86 ms and can be noticed.

**3. Does not block, not from this branch. One C# test fails on this laptop, on the base too:** `AFolderThatCannotBeListedIsSaidAndStopsNothing`, `game/tests/Menu/SaveCheckTests.cs:282`. It is green in CI.

# What I saw

"Same" means: every node, place, material, collision shape, lamp, television and wall index of the drawn houses (about 2,200 to 2,570 rows) equals that of the same world drawn from nothing in the same run. The one difference that keeps turning up, on the base too, is how far a door stands open at that moment. In my first runs a lamp on a hidden floor also differed in its stored strength; the game only sets lamps that can be seen.

| Step | Result |
|---|---|
| Couple, child, move-in, leaving, child leaving, death | same, `household.jpg` |
| Buy, move, turn, sell, undo, redo, cancel in Build; also by real clicks | same, `build.jpg` |
| Wall painted, door taken out | same (drawn anew, as intended) |
| Table moved, carried, swapped or sold under a vase and lamp; things on a television | same, `stacked.jpg` |
| Larder, pantry and fridge filled and emptied; furniture upstairs; order reversed | same |
| Evening: lamps, television, walls up, down and cut, far view | same, `evening.jpg` |
| Another house changed while away, then seen, open and with its roof closed | same |
| Furniture added, bed recoloured, moved and sold while somebody is in bed | same as base, `bed-in-use.jpg`, `bed-cover.jpg` |
| 399 random edits, 1 to 4 at once | same |
| Saved and opened again in a new process | same, but for walls lowered for another view |
| Change while the house opens, while Build opens, twice in one go, around an autosave, 30 in a burst, after a load | same for the changed house |
| Closing right after a change, one frame later, during an autosave, while Build opens | 8 of 8 end with 0 (without a window) |
| Save written by the base, with an added bed, opened by the branch | loads, same; a child added afterwards too |

In the pictures the third column marks differing pixels: moving grass, trees, edges and people. In `evening.jpg`, row 2, a bed has its cover in one picture and not in the other: somebody went to bed between the two. The base does exactly the same.
In `bed-cover.jpg` the base's cut walls jump up for a moment after a change ("a1-soon"); the branch's stay down. That is an improvement.

**Leaks, 100 changes (50 in, 50 out), exit 0 on both sides:** none seen.

| | Nodes | Orphans | Resources | Process memory |
|---|---|---|---|---|
| Branch | 7110 -> 7143 | 0 | 2288 -> 2290 | 2478 -> 2423 MB |
| Base | 7110 -> 7167 | 0 | 2239 -> 2296 | 2515 -> 2382 MB |

**C# suite on the branch:** 2,150 passed, 1 failed (fault 3). The determinism tests pass. CI run 53013645362 is on 707b36af, all six jobs green.

# Speed

GTX 1650 Ti (the maker used a 1050 Ti), 1280x720, vsync off, order ABBA, all 16 runs ended with 0. Median of the longest frame in ms, from frame to frame, base -> branch:

| | Medium, 4 pairs | Low, 2 pairs | High, 2 pairs | Maker, Medium |
|---|---|---|---|---|
| Couple | 64 -> 17 | 64 -> 13 | 74 -> 20 | 108 -> 28 |
| Child | 133 -> 34 | 113 -> 34 | 120 -> 28 | 164 -> 37 |
| Move-in | 51 -> 13 | 73 -> 32 | 84 -> 15 | 61 -> 22 |
| Back from Build | 118 -> 86 | 107 -> 71 | 129 -> 86 | 147 -> 121 |

Total time over the usual frame, Medium: couple 73 -> 27, child 416 -> 266, move-in 78 -> 18, back 199 -> 135 ms.
Two of the six branch runs on Medium and Low still had one frame of 52 to 54 ms at the move-in, as long as on the base.

Ordinary frame in the furnished house, mean in ms (limit: 3 % slower):

| | Base | Branch | |
|---|---|---|---|
| Medium, 4 pairs | 4.92 | 4.68 | -4.8 % |
| High, 4 pairs | 8.39 | 8.35 | -0.4 % |
| Low, 6 pairs | 4.95 | 4.74 | -4.2 % |

No slowdown. I do not claim a gain: on Low one slow base run makes most of the difference. Two more Low pairs are left out, because something else was loading the laptop (4.8 to 10.9 ms on both sides); with them in, the mean on Low would be about 5 % worse for the branch, all of it from one run. An earlier, shorter measurement had the branch 2.7 % (Low) and 3.7 % (High) slower with 2 pairs each; the longer one above does not bear that out.

# Inferred

- Shared collision shapes and prepared furniture are safe to share, because nothing changes them after they are made (read, and agrees with the comparisons).
- The walk field's new index cannot go stale, because its lists are always replaced as a whole (read).

# Not checked

- The last commit by itself, and the maker's own 1050 Ti.
- 30 minutes of play on an old save. Only loading, comparing and one change were done.
- A person opening a cupboard while the house changes; lamps switched by hand.
- The played house with its roof closed, in a picture. Another house's closed roof was compared by list.
- Linux and Mac, except through CI.

# Builds

Windows exports by GitHub (runs 53013645362 and 53003732023), with `Hearth.dll` and `Hearth.Core.dll` replaced by my own `--no-incremental` release builds. `Hearth.dll` has my measuring steps added to the script player on both sides; `Hearth.Core.dll` is unchanged source.

| SHA-256 | Hearth.dll | Hearth.Core.dll |
|---|---|---|
| Branch, as measured | d478b310ba16de79a98189401ee904a68cee8352f9ccfe2ec3b7b279d8eaef75 | deba1d4ba1e2aed8dd3ca9e9f00e719cf9a561899f7caacc166d34a50aed0c46 |
| Base, as measured | eb54de37338323b502290c5f00a1fdf1790bb7644c2e5c011af34091305c5420 | 54fe6c29b64b207701254a39a5dc317352b7f8796ecfc4483f28eba82da52645 |
| Branch, GitHub export | c4e6c73529599a607248c4da68a3ea4d070e9a5167e98675da108405ba6a6d21 | ad39c0c174571a1fb9445ab5c6418edce625207d3fab02148c837a3081f96f90 |
| Base, GitHub export | e0876ca94f091f36e94f99aca15752debee6d2a4fb5d3318b197a9a5a2e1f65e | 083dfb7105246cc65279c972d83d9dae65a4c5ba48d06892614bf41262c60d83 |
