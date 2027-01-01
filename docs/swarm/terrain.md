# Shaped lawns

Saved rises now draw at their recorded height. The build tool's 1.1 m rise used to appear 2.2 m tall. Existing saves need no conversion. Hollows lower the grass and terraces keep their level top. Overlapping edits add together as they do for walking.

The lawn keeps its paving, weather and grass material. Edited squares start with half-metre cells. The mesh adds vertices where a straight edge would miss the walking profile by more than 11 mm at its midpoint or quarter points. Feet, yard furniture and pointer hits sample the profile directly. The foliage texture uses 12.5 cm samples. The existing 40 cm navigation step limit still applies.

## Doors and existing saves

A wall or floor keeps a level 20 cm apron. Beyond it, the total rise or cut is limited to 0.392 m per 0.5 m walking step. This cap applies after summing overlapping edits. The distance to a foundation can change by at most the distance walked, so the cap cannot turn a previously passable grid edge into a blocked one. A steep outer bank that already exceeded the old step limit can still require a detour.

The lane's paving follows the lawn shader. The adopted-lot check in Build mode includes the whole radius of a terrain edit and refuses new encroachments. The pavilion and public paving review shots deliberately set saved patches across the lot boundary to exercise old saves. They bypass that placement check.

The road and its two pavements stay level, and so does the lawn round what the lane itself stands in a yard: doorsteps, planters, hedges, the garden table, the bird bath, the mailbox, the bin and the hose reel, and the steps drawn before the outside door of a house somebody built on a plot. A hill that an old save has across one of them is cut back there, so none of these is buried and none is left in the air.

## What stands in a yard

- **Furniture** stands level, at the height of the highest grass under it (`YardGround.Under`), on a footing of stone that goes down to the lowest. Nothing is tilted or skewed, and whoever sits on a bench sits as on level ground. Where the ground under it differs by 2 cm or less there is no footing. What stands on a table is as high as that is.
- **Rugs** and other things that lie flat are bent to the ground, their meshes cut into pieces of 15 cm at most, and picked by that shape. On paving, the plot's own front walk or planting they lie on top of it.
- **Fences, rails and hedges** are cut into lengths where the ground bends by more than 4 cm (`YardGround.Cuts`), never shorter than 15 cm.
- **Paths and planting** are laid over the ground in 12.5 cm squares. Over the grass the planting's top is 4.5 cm, a plot's own front walk 4.75 cm and a laid path 5 cm, on level and on shaped ground alike, so a path is never under the planting it crosses. On shaped ground the planting is lower where a path or the front walk (`YardGround.FrontWalk`) runs over it. A test lays one over the other and compares.
- **People** put each foot on its own ground, and the sole takes the slope there. On a bench the body follows the seat and each foot the grass in front of it.

The same rules hold in play, in build mode and for the ghost under the pointer, for houses on a raised foundation too.

## The pointer

The hills have no collision of their own. A click asks the lawn first (`TerrainGrid.Meet`) and takes whichever is nearer, it or the piece, wall or floor the ray hits, so a hill hides what is behind it. The level sheet at the street's height is passed over a hollow, and what stands in there can be picked. In build mode a wall behind a hill takes no door, window or paint either.

## The cost of an edit

The heights, and the corners of the 12.5 m tiles an edit touches, are worked out beside the main thread. The main thread hands the new tiles to the card, a little each frame, and then changes the lawn, the grass and the bushes together (`Land.Shaping.cs`). The ground therefore follows the house by a few frames.

An edit that changes the ground and nothing else (`Model.OnlyGroundDiffers`), or its undoing, leaves the house as it is drawn: the yard is laid anew and the pieces whose ground changed are stood up again (`HouseholdView.SyncGround`).

There is no pond in the game: neither a tool nor a model. A hollow is dry grass.
