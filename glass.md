# Brief: the interface in the manner of The Sims 4, in light glass


This replaces design A ("The Thread"), its material rules and its layout. Behaviour, data, commands, refusals, true reasons, accessibility and scripts all stay.

Pictures (the target, 1920x1080, drawn over a real still): `live.png`, `choose.png`; exact values in `build.py` beside them.
Known faults of the pictures, do not copy: the housemates' heads are cropped too low (whole face, centred); sample words, offers and amounts are invented.

## 1. Where things are (as in The Sims 4)
| Place | What |
|---|---|
| Bottom left | The played person: a cut-out bust that stands on the panel and rises over its edge, on a ground coloured by the emotion, the emotion's word beside it. Name, money, housemates' heads (click plays them; ring or mark when a need is low). Causes of the mood as small coloured tiles above it: hover or focus gives the words, click opens why. |
| Above it | What they are doing and what waits: round icons, the first with its word, progress and a stop; the waiting ones can be dropped or moved up. |
| Bottom centre | Pause, play, fast, skip. Under them day, hour, weather. Paused is said in words over it. |
| Bottom right | One row of round buttons: goals and wants, work, skills, people, journal, mood and life, needs. One panel at a time opens over the row; the open one's button is green; pressing again closes it. Same width, same coloured heading, own scroll. A mark shows something new. |
| Top right | Build, homes, walls, floor, camera, menu. Notices and questions stack under it as cards with the person's head and up to two answers. |
| Top left | The first-day guide, or an event under way, as a short list with ticks; folds to its heading. |
| At what was clicked | A ring of pills round the thing or person: name over it, the likeliest offer first and green, at most eight, then "More..." turns to the next ring. For a person: Friendly, Talk about, Romance, Mean ... lead to further rings, with Back. Refused offers are pale and give their reason. Never over either face or outside the window; if a ring will not fit, move it, and only then use a list. |
| Build | The Sims 4 arrangement: money and undo/redo/tools along the top, one glass shelf along the bottom: left, a drawing of a house and of rooms to pick by; middle, kinds and search; right, a scrolling grid of pictures with prices, and a card for the chosen piece. The piece being placed stands on its tiles, green where it fits and red with words where it does not, with small arrows at its front (as in the fourth screenshot, `...-1af15cd5-...png`). |
| Menus, title, creator | The same glass, pills, headings and green. |

Show only what the game has. No dead buttons, no phone or inventory if there is nothing behind it.

## 2. The material: light glass, "slightly"
- White-blue glass, blurred from the picture behind, tint 0.70-0.88 white under words. Bright thin rim on top and left, faint inner light at the bottom, soft shadow. A small bend of the picture (2-6 px) in the last ~10 px at the edge; no rainbow, no heavy distortion.
- Words must read over a white wall at noon, snow, night and a red rug: contrast at least 4.5:1 for words, 3:1 for icons, measured on real stills. The glass gets whiter where the ground needs it.
- One shared blurred copy of the picture per frame, used by every panel. Not one blur per panel. Budget at 1920x1080 on this machine: 0.6 ms GPU for all glass; report before and after. No HUD part may cause a frame over 8 ms by itself.
- A setting "See-through panels: Full / Less / Off". Off is solid and also the automatic choice on the low picture setting. "Less motion" is kept.
- Colours: ink #17324d, icon #1f4a73, green #86dc68 to #4db845 for chosen and the main answer, yellow and orange for middling and low, blue for sad, red only for danger or anger. Never colour alone. White words on green need a darker green or a shadow that passes contrast.
- Typeface: Outfit (already in the game). Nothing under 15 px after scaling at 1280x720.
- Motion: panels grow from their button in 160-200 ms with a small spring, pills fan out in 120 ms, buttons dip when pressed. Nothing loops at rest.

## 3. Ours, not theirs

## 4. Portraits
The renderer, posing, light, cache and refresh-only-on-a-new-look stay. Output: transparent cut-out, no circle, no ink lines, softly lit, with a mild painted finish; bust for the panel, whole head for the small rounds. Age, look and mood must match the person. Not a live camera.

## 5. Order and branches
1. Kit maker: branch `swarm/glass` from the merged HUD branches. First the glass material, pill, round button, panel with heading, bar, head, card, ring; a gallery scene; then the whole live screen. Push the parts early (`swarm/glass`, message to the lead) so others can start.
2. Build and menus: on the pushed parts, branch `swarm/glass-build`.
3. People, journal, why, family, work, goals panels: branch `swarm/glass-panels`.
Remove the cloth parts, pictures and texts in `docs/swarm/hud` that nothing uses any more, last.

## 6. Done means

Follow the machine rules: heavy jobs through the heavy lock, output under `/srv/bulk/artifacts/hearth-swarm/glass`, full suite on GitHub.
