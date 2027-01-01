# Review of swarm/glass at 6e70ca69: faults so far

FIX FIRST (not the final report: speed, keyboard, gamepad, night, snow, small window panels, scales and deaths are still to run)

Played: the exported Windows build. "Saw" is on a still or in a log; "infer" is a guess of mine. Pictures lie beside this file, the fault in a red box.

## Blocks

1. **The list of choices covers the person.** Saw at 1920x1080. Jonah stands near the right edge; the list lies over his head and body while the whole left is free. The target says: never over either face, move the ring first.
   Again: `see 5.5,5.4,0.35,0.8,6`, then click Jonah. `01-list-over-person.jpg`
2. **The ring of a thing covers the face of a person beside it.** Saw at 1920x1080. Jonah stands at the larder; "Ash larder" and "Get a snack" lie over his head. In the same picture the refused "A good larder" wraps so that "40" stands alone on a fourth line.
   Again: Jonah at the larder, click the larder. `02-thing-ring-over-face.jpg`
   Whether "either face" also means a third person's is the lead's to say; it looks wrong.
3. **White words on green are at 3.0:1, the target asks 4.5:1.** Measured against the fill of "People", "At the Harbor" and "Yes" at 1920x1080. The dark outline lifts it to 3.0-3.7:1 at best; at 1280x720 1.6-3.1:1. All headings, "Paused", "Yes", chosen pages and the first pill of a ring. Seen in every picture here. A darker green or a stronger outline (Kit.cs, about line 200).
4. **Slow first openings (limit 30 ms).** ONE run, Medium, 1920x1080, no base run beside it yet; repeats are queued, so not yet confirmed. Slowest frame, and of it the HUD's own script:

   | First | Frame | HUD script |
   |---|---|---|
   | Beds in Build | 439.5 ms (then 304, 151, 136) | 0.0 |
   | Pause menu (Escape) | 45.2 ms | 0.0 |
   | People | 42.7 ms | 2.7 |
   | Ring over a person | 39.9 ms | 23.1 |

   Under 30 ms, but over the target's 8 ms for a HUD part: ring of the bed 11.7, Needs 9.2, a person's page 8.1 (HUD script).

## Wrong, does not block alone

5. **The "E Shake out Rug" pill stays stretched.** Saw: it grows to about twice its width, empty on the right, and stays so, also after a load. Seen from the moment the notices and "Tired · go to bed" were up; what starts it I do not know yet. Infer: ReachLabel.cs line 51 takes the size from the smallest size of an earlier, wider text. `04-reach-pill-stretched.jpg`, right: `04-reach-pill-right.jpg`
6. **Lines over people lie across a face.** Saw with a very long name: "Jonah is a little brighter ..." covers Mira's head. `05-lines-over-face.jpg`
7. **Small window, 1100x620:** the Harbor question overlaps the People panel, and covers Mira's and Jonah's heads. At 1280x720 the two just touch. `06-card-over-panel-and-heads-1100x620.jpg`
8. **List where the target has a ring.** Saw: a person's choices are a list at 1280x720 and 1366x768; "Friendly..." and "Talk about..." are lists even at 1920x1080 with much free room, while "Mean..." is a ring. Not checked: whether a ring would have fitted at 1280x720. `07-person-list-1280x720.jpg`, `07-friendly-list-1920x1080.jpg`
9. **The Harbor card looks like the old interface:** no green heading, its own arrows and minus. `08-harbor-card.jpg`
10. **Work and skills:** wider than the other panels (about 540 against 492; the target says same width), and a dense wall of words without cards. `09-skills-panel.jpg`
11. **Family is not in cards** as People is. `10-family-not-cards.jpg`
12. **Title, Settings, New game, Save, Load, Paused:** plain dark heading and a rule, no green heading; Settings is half empty. The target says: the same glass, pills, headings and green. `11-settings.jpg`
13. **"+4" at the housemates opens People on "Everyone", not "Home".** `12-mates-open-everyone.jpg`

## Good so far

- The live screen nearly overlays the target. All seven window sizes from 1280x720 to 3840x2160 and both ultrawides hold; nothing cut off in the live screen.
- "Leave the shift" by mouse worked in every state tried: ordinary, held, rush, with things waiting, pressed twice, housemate played.
- Panels opened and closed fast at 3x, eight in the house, switching persons, save and load with a panel open, and resizing with a panel open: no crash, no script error.
- Dark words on glass: about 5.9-11:1 at noon.

## Timing: no verdict yet

Three Medium runs were made before the power plan was written down. They are thrown away: one glass run fell from about 140 to 90 frames a second in the middle of itself, in a still scene. All pairs are made again with the plan noted at start, end and every 10 s.
