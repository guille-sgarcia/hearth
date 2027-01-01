# Second look at `swarm/terrain`: 19c70bb0 on `swarm/next` 2188ef71

**FIX FIRST**, for two small things and one decision. Nearly all of the first report is mended and the edits are fast.

1. Build mode no longer lets the lane's batches merge after a ground edit: that alone makes the close view over the ten hills more than 3 % slower (blocks).
2. Grass comes up through the stone under ordinary benches behind the ready-made houses (mend with it).
3. The low view is 6 to 8 % slower whatever is done about 1. Most of that is grass being drawn where the base draws plain domes. Accept it or not: that is for the lead.

It also no longer merges by itself with today's `swarm/next` 0f08b27f: conflict in `game/src/People/Puppet.cs`.

## The maker's script on the Air
Run as it is, once, to its end in 4 minutes. Longest frame per edit, in ms (median of the group):

| | base | tree | tree | base |
|---|---|---|---|---|
| edits 4 to 10 | 28.6 | **11.5** | **11.0** | 42.1 |
| undo | 26.0 | 11.4 | 11.3 | 27.1 |
| redo | 24.2 | 11.4 | 15.3 | 29.8 |
| first edit | 90 | 56 | 41 | 41 |

The work itself: edits 21.5 and 33.2 on the base, 2.5 and 2.8 on the branch. Undo 22 to 3, redo 19 to 24 against 3 to 4. Under the aim of 30. **Passed.** Single later edits reached 27 ms on the branch, 70 on the base.

Its two quiet views say nothing on this Mac: every run reads 8.35 to 8.40 ms, which is the 120 Hz limit. So I ran the same hills and views in the largest window (drawn 2940x1658, Medium, the preset's own scale held), five times 230 frames a view and run.

### Close view (decides)
| | pairs | branch against base |
|---|---|---|
| as the tree is | 4 | +4.6, +4.8, +2.6, +2.0 % |
| the lane's batches merged first, both sides | 5 | +1.2, +0.1, +0.5, +0.5, +0.5 % |

- Two of four pairs are over 3 %, so as it stands it fails. Earlier single rounds, with more going on beside them, went from -4.5 to +4.8 %.
- Cause, seen: the branch draws 1690 things in that view, the base 1008. With the batches merged it is 970 against 993 and the difference is gone.
- Where: `DrawGround` in `BuildMode.cs:309` never calls `_lane.Batches.Update`, which `DrawHouse` does. That call also merges the waiting batches, one step a call, and while building nothing else calls it. Calling it after a ground edit, or each frame of build mode, mends it.
- Who meets it: whoever opens Build before the lane has finished merging after a load. In play the lane merges by itself.

### Low view
| | pairs | branch against base |
|---|---|---|
| as the tree is | 4 | +6.9, +2.9, +3.2, +7.9 % |
| batches merged | 5 | +8.1, +9.7, +6.8, +8.0, +5.6 % |

Over 3 %. Where the time goes, switched on and off inside one run (`2-seen-low-view-parts.jpg`; the quietest run, 10.45 ms; two noisier ones agree on the ground's material and scatter on the rest):

| taken away | saves |
|---|---|
| the ground's material (a plain colour instead) | 1.0 ms, 10 % |
| the sun's shadows | 0.45 ms, 4 % |
| the hills (level lawn instead) | 0.2 ms, 2 % |
| what grows asking the lawn's height | 0.1 ms, 1 % |
| the grass blades | 0.03 ms |

- The base with its domes hidden, so that one sees level grass, is itself 3 to 6 % slower than with them (three runs). The domes are plain colour and cover much of this view.
- So most of the difference is the price of grass, not of hills: a shaped lawn costs about what a level one does.

## The first report, one by one
| finding | now |
|---|---|
| 1 path under the planting | mended, level and shaped, walk and path |
| 2 long frame per edit | mended, see above |
| 3 rug under a hill | mended: it bends, in the hollow too, and is picked by that shape |
| 4 steps of a built door buried | mended: level, planters beside it clear |
| 5 pointer through hills, over hollows | mended: see below |
| 6 bushes apart over a dip | mended |
| 7 skewed furniture | mended: level, on a footing |
| 8 pavement hanging over a dip | mended: road and both pavements stay level, by 14 m hills too |
| 9 Ground tool on no shelf | mended: on the yard shelf, with a picture |

## New fault: grass through the flagstone
- Seen: `2-fault-grass-through-footing.jpg`. A strip of lawn lies across the stone under a bench behind Ash House, after nothing but the tool's own rises.
- How often: 2762 benches put at random behind the seven houses, yards filled with rises. The lawn is more than 1 cm over the stone under 990 of them, more than 2 cm under 681, 5.6 cm at most.
- Where: `YardGround.Ask` (`YardGround.cs:38`) looks every 20 cm. Levelling the ground round a house leaves a sharp ridge, and the ridge falls between. The branch's own test allows 5 cm only "on a bank no tool makes", but these are the tool's.
- Test: `ReviewFootings` on `review/terrain-19c70bb0` fails with 3.6 cm.

## In the running game
- **Pointer.** Every 20th pixel, six views. On a yard without clutter: 423 points on hills, all right; 409 in dips, one wrong; 143 on pieces, all right. In a crowded yard 0 to 5 of about 200 a view differ, at the edges of pieces. Build mode: two of some 2000 points fall inside the house instead of on the hill before it. Real clicks on a hilltop, a slope and the floor of a dip land on the spot; a bench in a dip gives its card.
- **Pictures on a wall**, ground raised under the house: they stay on the wall, through undo, redo and play.
- **Dragging** a bench over a hill and into a dip, and a rug off a hill: both follow while held and when dropped. Ghosts too.
- **Limits.** 10 cm nearer the pavement or the neighbour is refused. Three rises stacked against the pavement, the neighbour and the house: no seam, pavement level, the door free.
- **Undo and redo** through six mixed steps, 40 more quick ones, Done, save, load: same ground, same heights. Memory level over those 40 and over 30 loads.
- **Old saves:** look right and play on for two days, nobody stuck.
- **Nobody shut in:** as before. 250 random old saves: the doorstep free in all.
- **The plinth, by eye:** acceptable. It reads as masonry and the bench is usable; whoever sits high lets the feet hang before the stone. On the steepest bank its low end is, by eye, about half a metre high and looks heavy, above all under a lamp or grill. Better than a slanted seat. Not blocking.

## Reading
The ground is worked out on a thread of its own with numbers only; meshes and textures are made on the main thread. Nothing loaded there, no lock held, old tiles given back.

## Not checked
Windows, rain and snow on shaped ground, children on slopes, the full test run here (the six jobs of run 53124526970 are green; the 40 terrain tests pass here), the merge with today's `swarm/next`, since it conflicts.
