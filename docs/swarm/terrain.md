# Shaped lawns

Saved rises now draw at their recorded height. The build tool's 1.1 m rise used to appear 2.2 m tall. Existing saves need no conversion. Hollows lower the grass and terraces keep their level top. Overlapping edits add together as they do for walking.

The lawn keeps its paving, weather and grass material. Edited squares start with half-metre cells. The mesh adds vertices where a straight edge would miss the walking profile by more than 11 mm at its midpoint or quarter points. Feet, yard furniture and pointer hits sample the profile directly. The foliage texture uses 12.5 cm samples. The existing 40 cm navigation step limit still applies.

## Doors and existing saves

A wall or floor keeps a level 20 cm apron. Beyond it, the total rise or cut is limited to 0.392 m per 0.5 m walking step. This cap applies after summing overlapping edits. The distance to a foundation can change by at most the distance walked, so the cap cannot turn a previously passable grid edge into a blocked one. A steep outer bank that already exceeded the old step limit can still require a detour.

The lane's paving follows the lawn shader. The adopted-lot check in Build mode includes the whole radius of a terrain edit and refuses new encroachments. The pavilion and public paving review shots deliberately set saved patches across the lot boundary to exercise old saves. They bypass that placement check.
