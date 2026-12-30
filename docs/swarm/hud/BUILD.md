# Building the new HUD

The owner hates the old HUD. "The Thread" replaces all of it. Specification: `final/design.md`; pictures: `final/pictures/`; textures: `final/assets/` (`ASSETS.md`). The pictures are the target: put your own still beside the picture and close the gap. Where the specification and the real game disagree, keep the player's need and say what you changed.

Work from `origin/swarm/next` (free will, causes, homes merged), not `swarm/base`.

## Order
1. **Kit and rest** (`swarm/hud-kit`): the shared parts, the resting HUD, portraits. Everything else builds on it.
2. Then three streams at once, each from the finished kit:
   - `swarm/hud-people`: person pressed, trouble, mood sheet, queue, talk bubbles.
   - `swarm/hud-why`: why, journal, recap, people board, family, playing a housemate.
   - `swarm/hud-build`: build shelf, homes and moving, purse, work, title screen, menus, settings, save slots.

## Decisions on the designer's objections
- Menu names stay visible.
- The closed "Not now" line shows one refused offer with its reason when there is room.
- The people board stays a board.

## Rules
- Old panels go when their replacement works. No third visual language, no leftovers, nothing lost: see section 15 of the specification.
- Red only for why. Text at least 15 px on screen at 1280x720. Never colour alone.
- No work per frame when nothing changes. Measure the HUD's own cost and report it.
- `HudPreview` with `--fit` passes at 1920x1080 and 1280x720. `game/scripts/first-day.txt` clicks real buttons: keep their node names, or update the script and pass it.
- Look at real play with a moving camera, two people close together, someone at each screen edge, a player-made person, a child, long names, a bright street and snow.
