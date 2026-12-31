# Shaped lawns

Saved rises now draw at their recorded height. The build tool's 1.1 m rise used to appear 2.2 m tall. Existing saves need no conversion. Hollows lower the grass and terraces keep their level top. Overlapping edits add together as they do for walking.

The lawn keeps its paving, weather and grass material. Edited squares start with half-metre cells. The mesh adds vertices where a straight edge would lie more than 13 mm below the walking profile, or more than 20 mm above it, at its midpoint or quarter points. (Below it a shoe stands over a gap; above it the grass hides the sole. The looser limit falls on the foot of a bank, where the small triangles crowd.) Feet, yard furniture and pointer hits sample the profile directly. The foliage texture uses 12.5 cm samples. The existing 40 cm navigation step limit still applies.

## Doors and existing saves

A wall or floor keeps a level 20 cm apron. Beyond it, the total rise or cut is limited to 0.392 m per 0.5 m walking step. This cap applies after summing overlapping edits. The distance to a foundation can change by at most the distance walked, so the cap cannot turn a previously passable grid edge into a blocked one. A steep outer bank that already exceeded the old step limit can still require a detour.

The lane's paving follows the lawn shader. The adopted-lot check in Build mode includes the whole radius of a terrain edit and refuses new encroachments. The pavilion and public paving review shots deliberately set saved patches across the lot boundary to exercise old saves. They bypass that placement check.

The lawn also stays level round what the lane itself stands in a yard: doorsteps, planters, hedges, the garden table, the bird bath, the mailbox, the bin and the hose reel. A hill that an old save has across one of them is cut back there, so none of these is buried and none is left in the air.

## What stands in a yard

- **Furniture** stays upright. Its four feet follow the plane through the lawn under them (`YardGround.Under`), with the lowest corner on the grass and none in the air. A chair's legs go at most 10 cm into the 1.1 m hill the tool makes, and that only across its foot. What stands on a table leans with the table.
- **Fences, rails and hedges** are cut into lengths where the ground bends by more than 4 cm (`YardGround.Cuts`), never shorter than 15 cm.
- **Paths and planting** are laid over the ground in 12.5 cm squares. Their top is 2.5 cm over the grass.
- **People** put each foot on its own ground, and the sole takes the slope there. On a bench the body follows the seat and each foot the grass in front of it.

The same rules hold in play, in build mode and for the ghost under the pointer, for houses on a raised foundation too.

There is no pond in the game: neither a tool nor a model. A hollow is dry grass.
