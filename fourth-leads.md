# swarm/glass follow-up 18f918e0: leads from reading 53cdec8a..18f918e0

Only read, nothing run. No verdict on this hash yet.

## Should be settled before the merge

**A. From the title screen nothing is made ready under the menu, and every start waits the full 4 s.** This is the way every player comes in: with no flags the game opens on the title.
- GameMenus.Title() calls Rest(true), AtRest.Put sets GameHud.Asleep, and that calls SetProcess(false). Settle() awaits Main.Shown() while it is still so; Rest(false) comes only in Enter(), after it.
- GameHud.Prepared needs Painted > 0 and all panels filled. Both happen only in GameHud.Step, called only from _Process. So on the first game of a session Prepared cannot become true, and Opened() ends only by "now - _met > Rests".
- _hud.Unseen is true meanwhile, but nobody asks it.
- Then the first painting, the compiling (also begun in Step) and every panel come after the menu is gone: where the player sees them.
- To mend: let Shown() drive the HUD's getting ready itself, or wake the HUD unseen while _opening.
- StartCover is added only for a day that opens without the title (`--new`, `--load` and the like). Starts timed with `--new`, mine among them, do not show what a player sees.

**B. 4 s are likely too short with an empty folder.** In my five starts of 53cdec8a the last of nine came 1.3, 1.7, 3.4, 3.7 and 4.4 s after Mira and her picture; the long frames came after that. With a household of eight there is more to cut. The cover would then lift in the middle of it. (Filled folder: 0.9 to 1.5 s, enough.) This build may be quicker; to be measured.

## Smaller

**C.** Opened() does not ask for Batches.Done, which Loading() does. "Lane batches: ready" came with frames of 138 and 156 ms in base and new, after everybody was in. Not the HUD's own, but seen.

**D. A day loaded from within the game.** The pause menu stays until Shown() is done, the day stands still. Panels were ready already, so it need not wait 4 s, unless Family or Journal was due again when the game was paused: then it does. The first painting of the new day comes after the menu is gone. The quick load (F9) does not pass through Shown() at all: no cover, as before.

**E. Warm.Compile now runs on a thread of its own, without a catch.** An error there ends the game; in the Task before, it was lost. None known. A try round PrepareMethod is enough.

**F. Keys reach the game under StartCover** (it stops only the mouse, and that also for the 0.3 s it fades). Escape there opens the pause menu beneath it. Only without the title screen.

## Asked and found in order

- Can it stay for ever? No. StartCover: 20 s, or 5 s after the lane is put together if that is later. Shown(): 20 s.
- Is a question or a click lost? From the title and in a load the pace is 0 until Enter(): no question runs out.
- Portraits: I found no way to be left without one or with an old one for good. A look without a name is named in the next frames, and the heads are told when its picture is there. Until then the last picture shows, as before. The played person's is named at once.
- Night clothes: only tops in exactly the colours the game itself painted are changed; other colours stay. Somebody asleep in an old save is drawn in the new ones (SetLook comes after). One narrow case: legs are changed if their colour is the leg colour of any set, not of that person's own, and only if the top was faded too. Those colours are in no list I found that a player picks from.

## My three smaller points: none holds the merge

- 20 (head measured upwards only): only from steeply above. Later.
- 21 (bubbles may jump): looks only; bubbles went round bodies by jumps before. Later.
- 22 (no line where there is no room): the same before this change.
