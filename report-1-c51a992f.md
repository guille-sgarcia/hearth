**FIX FIRST**

# Review of swarm/people-touch at c51a992f, merged locally into swarm/next 6fd30b9e

Two faults block. Both sit in the new easing and both are small to mend. At a steady 60 fps the change does what its maker says.

## Blocks

**1. Below about 60 fps the easing takes ordinary movement for a break, and arms hang still.** `game/src/People/Unbroken.cs:56`, the same scheme at 73 (hips) and 87 (height of the feet)

- **Seen in the game at 15 fps** ([`1-shove-hug-15fps.jpg`](pictures/1-shove-hug-15fps.jpg)): a high five misses, the one who is shoved falls back before the other's arms are up, and in a hug the arms stay folded until the two already stand together. On the base all three are right.
- **Measured with my probe** (soren/mira, touches nobody cuts short). How far a hand is at most from where the same touch has it at 240 fps, and for how long it is more than 100 mm away:

| | 60 fps merge | base | 30 fps merge | base | 20 fps merge | base |
|---|---|---|---|---|---|---|
| hug | 312 mm, 0.85 s | 141, 0.12 | 529 mm, 1.57 s | 182, 0.27 | 581 mm, 2.15 s | 140, 0.30 |
| kiss | 372 mm, 0.37 s | 99, 0 | 484 mm, 1.27 s | 99, 0 | 826 mm, 1.80 s | 98, 0 |
| dance | 14 mm, 0 | 14, 0 | 719 mm, 1.10 s | 22, 0 | 843 mm, 2.05 s | 34, 0 |
| cuddle | 12 mm, 0 | 12, 0 | 408 mm, 0.60 s | 21, 0 | 536 mm, 1.75 s | 28, 0 |
| high five | 77 mm, 0 | 17, 0 | 700 mm, 0.93 s | 37, 0 | 688 mm, 1.35 s | 55, 0 |
| shove | 402 mm, 0.32 s | 23, 0 | 633 mm, 0.90 s | 47, 0 | 653 mm, 1.20 s | 100, 0.05 |
| pick up | 136 mm, 0.17 s | 26, 0 | 593 mm, 2.20 s | 57, 0 | 1060 mm, 4.30 s | 86, 0 |

  Nearest the wrists come in a high five: 84 mm at 30 fps on both sides; at 20 fps 275 mm on the merge, 87 on the base.
- **Cause (read):** the limit is a fixed angle per frame (0.05 rad), whatever the length of the frame. After a break the remembered speed is only multiplied by 0.8 and never set to the new one. So a movement that simply goes on breaks again in every frame, and the joint is held where it was until the movement is over.
- **Who meets it:** anybody at 30 fps or less. One frame of 200 ms sets it off as well. Inferred, not filmed: also people more than 22 m away or out of the picture on a fast computer, because `PeopleView.Attend` poses them 30, 15 or 10 times a second. For comparison, High with two hugging pairs runs at about 50 fps on this M4.
- **Direction:** judge the change of speed per second and not per frame, take over the new speed after a break, and scale `Went` when the frame length changes. Test at 15, 20 and 30 fps, with uneven frames, and with one frame of 200 ms.

**2. Loading during a hug is no longer sudden.** `Puppet.Put()`, `game/src/People/Puppet.cs:147`

- **Seen in the game** ([`2-load-in-a-hug.jpg`](pictures/2-load-in-a-hug.jpg)): somebody who sits on the sofa in the save appears over it, in the sitting pose, one arm still out, and sinks into place. On the base she is seated at once.
- **Measured:** the hips start at 0.87 m instead of 0.55 m and need about 0.6 s. Loaded into a bed, the head starts about 1 m off. The same up to 0.2 s after a touch was dropped (tried); by the code, up to 0.5 s.
- **Cause (read):** `Put()` does not reset `_unbroken`, nor a running `_shift`.
- **See it again:** sit down, F5, hug out on the street, F9 in the middle of it.
- Travel and lot change were not run. They go through the same `Begin()`, so the same is to be expected.

## Should be fixed, need not hold the merge

3. **Touches that follow straight on each other are never let go.** `Touch.cs:57`: `_first` is not cut, so each keeps the one before. Run: after 40 in a row 40 are still in memory, on the base 2. They go when a touch starts without a predecessor. Setting `from._first = null` should do it.
4. **A pick-up dropped at 0.9 s, with the order to sit in the same frame:** a foot of the grown-up goes 480 mm in one frame (base 88). Probe only, rare.
5. **Two mends have no test.** Taken out, all 167 of these tests still pass: the slower goal of a step (`Puppet.cs:421`), and the paint of mouth, hair and light.
6. **All new movement tests step at 1/60 s only.** That is why fault 1 got through green.

## Small

- The corners of an open mouth: the lining is redder, but two of the men still have a dark dot at each outer corner ([`4-mouth-corners.jpg`](pictures/4-mouth-corners.jpg)). "No black pits" is not quite so.
- Read, not run: for people posed less often, hands let go too slowly, because `Touch.Reach` counts one frame of the view and not the time since they were last posed (`Touch.cs:418`).
- Read, not run: the creator's stored tile pictures keep the old hair and mouths, as `TilePictures.VERSION` was not raised.
- Older than this change, for whoever works there next: after a touch, `Put()` leaves the feet near the world's origin for some frames (`_treads` survives `Replant`; the probe shows it on the base too).

## What holds

- **60 fps:** a hug, kiss or dance that is dropped now lets the arms sink over several frames; on the base they are down in the next one ([`3-hug-let-go-60fps.jpg`](pictures/3-hug-let-go-60fps.jpg)). In my runs of orders and changes of clothes no hand went further than 109 mm in a frame, where without the easing it was up to 811.
- **Child:** hugged, picked up, and dropped for somebody else: set on the feet properly.
- **Clothes changed in the middle of a touch, and 0.1 s after it was dropped:** no leap (probe).
- **Stairs, walking, sitting down and lying down after a touch:** no sole under the ground, and none off it that was not so on the base (probe).
- **Skirts:** two skirts in a hug, one pulled away to somebody else, sitting on the sofa: nothing explodes, nothing stays behind (films). The maker's own tool, run on the merge: at most 13 mm in the other's leg over 25 pairings, and never into the wearer.
- **Faces:** by day and by lamp on Medium, by moonlight and lamp on Low: no dots, no blocks. Greying fair hair of six colours, aged 42 to 70: no stripes, warmer than before ([`5`](pictures/5-greying-fair-hair.jpg), [`6`](pictures/6-low-moon-and-lamp.jpg)).
- No exception and no NaN in any log of the runs that count.

## Tests

On the merge: 652 of 652 people, anim, view and stair tests pass. I did not run the whole suite. With parts taken out (167 tests each time):

| Taken out | Fail |
|---|---|
| the easing | 10 |
| the skirt going round the other's legs | 7 |
| the way back after a drop | 5 |
| the slower goal of a step | 0 |
| the paint | 0 |

## Speed

Order changed from pair to pair, 1600x900, `--max-people=9`, 700 frames a stop. Median over the pairs of the change in median frame time:

| | street | nine people, three near | nine people, rain | two pairs hugging in skirts |
|---|---|---|---|---|
| Medium | -0.6 % (4 pairs) | -1.7 % (4) | -0.9 % (4) | -1.6 % (5) |
| High | +0.8 % (4) | 0.0 % (4) | -0.9 % (4) | +0.7 % (4) |
| Low | +0.1 % (1) | -1.1 % (1) | -5.4 % (1) | +0.4 % (2) |

- **No slowdown found, and the 3 % limit not proved.** Other makers were working on this Mac, and single pairs differ by up to 25 %. Most of Low and Medium sits at 8.3 ms, the 120 Hz limit of the screen. No card times: the driver reports none.
- **Processor only, without the engine, four rounds:** a hugging pair costs some 10 to 60 microseconds a frame more (best of each run, 114-257 before, 127-282 after).
- **Frames over 30 ms** on both sides, in no pattern; I cannot pin one on the change.
- **Allocation:** in the game the same per frame. In the probe 152 and 168 bytes a frame averaged over 1.5 s; I take the 16 for the small objects made once per touch.

Builds with `--no-incremental` (Debug), sha256:

| | Hearth.dll | Hearth.Core.dll |
|---|---|---|
| base 6fd30b9e | 350fd37afa4b7dc4725ee6fc214221f5440da3e074d85c007f3f9badc6cbe15d | 0031dddb8cce64bc4cd2610eabead9453f0433a3eeb08aa51bbc08bcb042b8b8 |
| merge | d993629e3ba0386c4ea0f9ed84b21b809d3054845d0fc39c28c866d0ec79dfaf | 9040e6119f4cedb9056852325b97905f4ecad1847de541b519c5fb28b9a08fb1 |
| base, timed | 4cb7c6dae1b8d2671df29ccda537a8f82e61371acecc4451b88c5633912258b0 | b5683b4853d6330e232222e21694d189e68343ac1f507a2c6ba2d99758dd21a6 |
| merge, timed | ec856d6632b247ef895240eb4fd95a2b4c6be7afb4a1dbe970225cff512f6de1 | 753774cde5d333835d2861ab58f0b256dec6aee26d11d64cf108ed461162ed2c |

The timed builds have one more stop in the bench, the same on both sides, for the two hugging pairs.

## Not checked

- In the game: a cuddle (the sofa would not take two; probe only), getting into a cab, stairs, a change of clothes in a touch, 3x speed, pause, an order from the sim in the middle of a hug (my script for it did not film the touch on both sides), touches of the elderly, long coats.
- A skirt next to furniture, other than sitting on the sofa.
- Memory over a long game with deaths and people moving away. Read only: what is kept of a partner is dropped after 1.5 s, and no freed node is touched.
