# swarm/glass 4bb4c8ee: leads from reading 18f918e0..4bb4c8ee

Only read, nothing run. No verdict on this hash yet. None of these is a proven fault; none looks to me like a reason to hold the merge.

## Mended as far as the code shows (A to F of the last list)

The HUD gets ready under the title and under the opening; the cover waits for people, picture, lane parts, flora and HUD, then for four short frames (3 s at most); Warm.Compile catches; no key passes StartCover. The second load while the first opens is refused (menu busy, play's input at rest). A figure that cannot be cut counts as in, so it holds nothing up.

## Leads

**G. A day with nobody to play waits the full 90 s, each time.** Main.Met() gives (false, false) while ControlledId is null, and Readiness then has only "Broken" to end it. Before: 20 s at most. Whether a save can be in that state (the whole first household dead) I have not tried. Cheap to mend: nobody to play counts as there.

**H. Alt+F4 or the window's X while a day opens gives no sign.** It is remembered and asked once the day is open. Right in itself; in a start that hangs on a condition the game seems not to close for up to 90 s. Log-off is not held up by it.

**I. Log-off while a day opens from the title.** LeaveTitle() now comes before Shown(), so onTitle is false; SaveNow asks only `opening`, which a pause sets, not an opening from the title. The day just put in is then autosaved, and as the newest save: Continue opens it next time. It takes the oldest of that game's three autosaves, never the newest. So little is lost, but an older save opened by mistake becomes the one Continue opens. Same for LeaveTold, unless it is held back by the busy menu.

**J. If Shown() throws after LeaveTitle(),** the title menu stays with onTitle false and the camera on the played person. Narrow; no cause known.

**K. F9 (quick load) still has no cover** and does not pass Another(), as before.

## To be measured from 16:00 UTC

Empty folder and New game, Continue 15 s and 2 s after the title, Load from the pause menu: three each, against 93a1358f, in ABBA order; the long frame 4 to 6 s into an empty start; the time to the title itself.
