# Review of swarm/glass at 6e70ca69: second list

FIX FIRST (still not the final report: the speed pairs are running)

Adds to first-faults.md and corrects it.

## Corrected

- **People (42.7 ms) and the ring over a person (39.9 ms) did not repeat.** Three more glass runs: People 2.7, 2.9 and 11-25 ms; ring 12.7, 18.1 and 19-30 ms. Not a fault. The base took 93 ms for the ring.
- **The pause menu and Beds in Build repeat, but the base is as slow.** Longest frame:

  | First | Glass | Base (one run) |
  |---|---|---|
  | Pause menu | 45, 52, 46, 81, 63 ms | 88 ms |
  | Build and then Beds | 374, 374, 440, 570 ms | 603 ms, already at Build |

  Over the limit of 30 ms, but not made worse by this branch.

## New, blocks

14. **The evening card "Monday, looking back" is still the old interface:** old typeface, solid white, grey square buttons, no green. Every player gets it every evening. Again: play to 22:00. `14-evening-card-old.jpg`
15. **At 1280x720 a question with a time limit lies hidden.** Jonah asks (45 minutes to answer), the Harbor asks too, and People is open: Jonah's card goes behind the Harbor card, only its edge looks out. His words and both answers cannot be seen. Saw it in two runs, and at 1100x620. Again: both questions up, open People. `15-question-hidden-1280x720.jpg`, edge enlarged: `15-question-hidden-edge.jpg`. Infer: GameHud.cs, about line 417, puts the notices beside the panel without asking whether another card is there.

## New, does not block alone

16. A line over people covers the "Tired · go to bed" pill and the top of Mira's head. `16-line-over-pill.jpg`
17. The week card (N): no green heading, no close button, takes no focus from the keyboard; it covers the people, at 1280x720 Mira entirely. `17-week-card.jpg`
18. With the largest text the mood word is cut off at the top. `18-mood-word-cut.jpg`
19. Opened by key, Family shows no focus ring; in People the ring is cut at the left and top of the first row.

## Found out

- Fault 5, the stretched "E Shake out Rug" pill: it stays as wide as the longest offer before it. Again: be at the Harbor ("E Keep the ledger Harbor"), then go home. `04-reach-pill-after-harbor.jpg`

## Good since then

- All panels at 1280x720, at night and over snow fit; dark words 5.3-12.8:1. The white words on green are 3.0:1 there too.
- 200 % with the largest text fits at 1920x1080. Glass "Less" and "Off" look right.
- 200 openings: video memory 894 to 931 MB, no pile-up.
- The played person dies with Needs open: the game goes on with the partner, and the panel shows the partner's needs.
