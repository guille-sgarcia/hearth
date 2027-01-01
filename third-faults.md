# Review of swarm/glass at 53cdec8a: third list

FIX FIRST (not the final report; the mended build has not been played yet)

Base: swarm/next f64c20e3. Builds of the workflow runs 53088011663 and 53084232571.

## Seen: the freeze after the start is still there, blocks

Longest frame after everybody had arrived, 1920x1080, Medium, nine people, a new game at 11:00; limit 30 ms. Three undisturbed starts each:

| User folder | Side | First 5 s | Next 5 s | Third 5 s |
|---|---|---|---|---|
| empty | new | 1098, 1398, 1232 ms | 296, 390, 421 ms | 36, 31, 36 ms |
| empty | base | 465, 465, 413 ms | 131, 51, 86 ms | 16, 18, 24 ms |
| filled | new | 433, 445, 488 ms | 33, 40, 47 ms | 23, 25, 27 ms |
| filled | base | 157, 138, 138 ms | 26, 18, 21 ms | 25, 28, 23 ms |

- Four more starts ran while a file listing of the reviewer used the network; they are left out and say the same (new 1285, 1454, 443; base 180 ms).
- The power plan changed between "Agent host" and "Agent quiet" in several runs. Small differences mean nothing here; these are not small.
- Again: `--new --hour=11 --max-people=9 --passers=off --weather=clear --picture=medium`, script `expect picture mira`, then `smooth 5 30` three times.

Infer, not proven:
- The cover lifts 2 to 6 s before the last neighbour is there, so the player probably sees it.
- GameHud.Step (about line 812) makes the ring's parts and eight panels ready, one a frame, as soon as there is a state. It does not ask whether the lane is still loading, and its 750 us are looked at only before a piece begins. ActionCard.Prepare also has some 25 types compiled beside it. That would fit the many long frames, not the one of over a second. To try: hold it back until the loading is over, or do it under the cover.

## Measured in the workflow's two pictures (about 1028x720)

White words on green against the dark line round them, median (worst tenth): "The first day" 5.4 (4.5), "0 of 8 Skip" 5.0 (4.0), "CONTENT" 4.6 (3.8), "Hearth" 5.4 (3.9). Before: 1.6 to 3.1 at 1280x720. Point 3 looks mended; the big sizes are still to be measured.

## Read in the code, not seen in the game; none blocks as it stands

20. GameHud.Heads() measures a head upwards only. Seen from steeply above (the camera goes to 1.45 rad) that is almost nothing, and a line may lie on hair and face. The ring measures three ways for this (ActionCard.Half).
21. TalkBubbles.Place asks OffHeads from nought on every frame and keeps no place, as PopLines does. A bubble may jump to and fro when a head passes.
22. Where OffHeads finds no place the line is not shown at all: in a crowd, news of the kind "+6 marks" may be missed.

Points 1 to 19 each have a change that answers them in the code. Whether they hold in the game is not checked.

## The old pairs at 6e70ca69, for the record

Resolution fixed at 100 %, Medium, paused, four pairs: card +0.3 % with the live HUD, +1.7 % with Work and skills open; processor about +7 % with the live HUD, with runs of one side as far apart as that.

## Files

| | Hearth.dll | Hearth.Core.dll |
|---|---|---|
| new | d9d3033f779e84b2effa237a06b4b295a892f7c9fb585de59bff189c0fdf4400 | 0ca31db50bcc5a49ac86d5e3b58384dcf25fbb309fa8b62bafa65993d4d973c7 |
| base | 07e0b5cee2378243a355d10e90753a398907877513d62e14f5c74017cf4e89d8 | b93d930341f5270294241c58791b439ce4cb26a45b3bab9962b1216ec1c0d0fe |
